using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Threading;
using BadWolfAlarm.Core;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace BadWolfAlarm;

internal static class WindowsNotificationAccess
{
    public static bool HasPackageIdentity
    {
        get
        {
            try { return !string.IsNullOrEmpty(Windows.ApplicationModel.Package.Current.Id.Name); }
            catch { return false; }
        }
    }

    public static UserNotificationListenerAccessStatus Status()
    {
        if (!HasPackageIdentity) return UserNotificationListenerAccessStatus.Denied;
        return UserNotificationListener.Current.GetAccessStatus();
    }

    // Only call from a visible UI, following an explicit user action.
    public static async Task<UserNotificationListenerAccessStatus> RequestAsync()
    {
        if (!HasPackageIdentity) return UserNotificationListenerAccessStatus.Denied;
        return await UserNotificationListener.Current.RequestAccessAsync();
    }

    public static string Describe(UserNotificationListenerAccessStatus status) =>
        !HasPackageIdentity ? "Windows notifications: launch the MSIX-packaged BadWolfAlarm (see README)." :
        status == UserNotificationListenerAccessStatus.Allowed ? "Windows notification access allowed." :
        "Windows notification access is not granted. Request access or check Windows privacy settings and organization policy.";

    public static async Task<IReadOnlyList<ApplicationNotification>> ReadAsync()
    {
        if (Status() != UserNotificationListenerAccessStatus.Allowed)
            throw new UnauthorizedAccessException("Notification access is not granted.");
        var notifications = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
        if (Status() != UserNotificationListenerAccessStatus.Allowed)
            throw new UnauthorizedAccessException("Notification access was revoked.");
        var result = new List<ApplicationNotification>();
        foreach (var notification in notifications)
        {
            try
            {
                var app = notification.AppInfo;
                string id = app.AppUserModelId;
                if (string.IsNullOrWhiteSpace(id)) continue;
                string name;
                try { name = app.DisplayInfo.DisplayName; }
                catch { name = id; }
                result.Add(new(id, string.IsNullOrWhiteSpace(name) ? id : name, notification.Id, notification.CreationTime));
            }
            catch { /* One inaccessible notification must not prevent processing the others. */ }
        }
        // Never access Notification.Visual, toast text, or message bodies.
        return result;
    }
}

internal sealed class WindowsNotificationMonitor : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _timer;
    private readonly Action<IReadOnlyList<string>> _onApps;
    private readonly Action<string> _status;
    private NotificationCursor? _cursor;
    private UserNotificationListener? _listener;
    private bool _subscriptionAttempted;
    private bool _busy;
    private bool _disposed;

    public WindowsNotificationMonitor(Dispatcher dispatcher, Action<IReadOnlyList<string>> onApps, Action<string> status)
    {
        _dispatcher = dispatcher;
        _onApps = onApps;
        _status = status;
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += Tick;
        _timer.Start();
        _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _ = PollAsync()));
    }

    private async void Tick(object? sender, EventArgs e) => await PollAsync();

    private void Changed(UserNotificationListener sender, UserNotificationChangedEventArgs args)
    {
        // Notifications can arrive on a WinRT callback thread. All alarm operations run on the WPF dispatcher.
        if (_dispatcher.HasShutdownStarted) return;
        _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _ = PollAsync()));
    }

    private void Unsubscribe()
    {
        if (_listener != null)
        {
            try { _listener.NotificationChanged -= Changed; }
            catch { }
            _listener = null;
        }
        _subscriptionAttempted = false;
    }

    private async Task PollAsync()
    {
        if (_disposed || _busy) return;
        _busy = true;
        try
        {
            var access = WindowsNotificationAccess.Status();
            if (access != UserNotificationListenerAccessStatus.Allowed)
            {
                _cursor = null;
                Unsubscribe();
                _status(WindowsNotificationAccess.Describe(access));
                return;
            }
            var scanStarted = DateTimeOffset.UtcNow;
            _cursor ??= new NotificationCursor(scanStarted);
            if (!_subscriptionAttempted)
            {
                _subscriptionAttempted = true;
                try
                {
                    _listener = UserNotificationListener.Current;
                    _listener.NotificationChanged += Changed;
                }
                catch { _listener = null; } // Periodic snapshots remain available if events are unsupported.
            }
            var snapshot = await WindowsNotificationAccess.ReadAsync();
            if (_disposed) return;
            var apps = _cursor.Observe(scanStarted, snapshot);
            if (apps.Count > 0) _onApps(apps);
            _status("Windows notifications: monitoring");
        }
        catch (UnauthorizedAccessException)
        {
            if (_disposed) return;
            _cursor = null;
            Unsubscribe();
            _status("Windows notifications: access denied or revoked.");
        }
        catch
        {
            if (!_disposed) _status("Windows notifications: unavailable; retrying.");
        }
        finally { _busy = false; }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= Tick;
        Unsubscribe();
    }
}
