using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BadWolfAlarm.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace BadWolfAlarm;

internal sealed class MainWindow : Window
{
    private readonly AppData _data;
    private readonly AlarmEngine _engine;
    private readonly DispatcherTimer _timer;
    private readonly WakeTimer _wake = new();
    private readonly Dictionary<Guid, AlarmAudio> _audio = new();
    private readonly Forms.NotifyIcon _tray;
    private readonly System.Drawing.Icon _trayIcon;
    private readonly TextBlock _empty = new() { Text = "No alarms yet. Add your first alarm to get started.", TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18), IsHitTestVisible = false };
    private readonly ListBox _list = new();
    private readonly TextBlock _clock = new() { FontSize = 42, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _date = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,0,0,8) };
    private readonly TextBlock _next = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _wakeStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _sessions = new();
    private TelegramService? _telegram;
    private TeamsMonitor? _teams;
    private WindowsNotificationMonitor? _notificationMonitor;
    private string _notificationStatus = "";
    private int _teamsGeneration;
    private string _teamsStatus = "";
    private Window? _ringWindow;
    private StackPanel? _ringContent;
    private bool _exit;
    private bool _closingPopup;
    private string _zone = TimeZoneInfo.Local.Id;
    private string _telegramStatus = "";
    private string _storageStatus = "";
    private bool _dirty;
    public bool StartMinimized => _data.Settings.StartMinimized;

    public MainWindow(AppData data)
    {
        _data = data; _engine = new(data.State);
        Title = "BadWolfAlarm " + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "unknown");
        Width = 820; Height = 720; MinWidth = 580; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ApplyTheme(this);
        var root = new DockPanel { Margin = new Thickness(22) };
        Content = root;
        var header = new DockPanel { Margin = new Thickness(0,0,0,16) };
        var headerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var theme = new Button { Content = _data.Settings.Dark ? "Light theme" : "Dark theme", Margin = new Thickness(3) };
        theme.Click += (_, _) =>
        {
            _data.Settings = _data.Settings with { Dark = !_data.Settings.Dark };
            ApplyTheme(this);
            if (_ringWindow != null) ApplyTheme(_ringWindow);
            theme.Content = _data.Settings.Dark ? "Light theme" : "Dark theme";
            Save();
        };
        headerActions.Children.Add(theme);
        headerActions.Children.Add(Ui.Button("Settings (F10)", OpenSettings));
        DockPanel.SetDock(headerActions, Dock.Right); header.Children.Add(headerActions);
        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Image { Source = Ui.AlarmImage(), Width = 42, Height = 42, Margin = new Thickness(0,0,12,0) });
        var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        brandText.Children.Add(Ui.Heading("BadWolfAlarm", 22));
        brandText.Children.Add(Ui.Label("Version " + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "unknown")));
        brand.Children.Add(brandText); header.Children.Add(brand);
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);

        var top = new StackPanel();
        _clock.FontSize = 58;
        _clock.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        top.Children.Add(_clock);
        _date.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        top.Children.Add(_date);
        _next.Margin = new Thickness(0,0,0,6); _next.TextWrapping = TextWrapping.Wrap;
        top.Children.Add(_next);
        var clockCard = Ui.Card(top, new Thickness(0,0,0,12), 14);
        DockPanel.SetDock(clockCard, Dock.Top); root.Children.Add(clockCard);
        DockPanel.SetDock(_sessions, Dock.Top); root.Children.Add(_sessions);

        var toolbar = new WrapPanel { Margin = new Thickness(0,0,0,10) };
        toolbar.Children.Add(Ui.Button("+ Add alarm", () => Edit(null), "PrimaryButton"));
        toolbar.Children.Add(Ui.Button("Edit (F2)", () => { if (Selected() is { } selected) Edit(selected); }));
        toolbar.Children.Add(Ui.Button("Enable / disable", Toggle));
        toolbar.Children.Add(Ui.Button("Delete (Del)", Delete));
        var heading = Ui.Heading("Your alarms", 20);
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar);

        var footer = new StackPanel { Margin = new Thickness(0,8,0,0) };
        foreach (var label in new[] { _wakeStatus, _status })
        {
            label.FontSize = 12;
            label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            footer.Children.Add(label);
        }
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        _list.Margin = new Thickness(0,2,0,0);
        _list.ItemTemplate = (DataTemplate)FindResource("AlarmRowTemplate");
        _list.MouseDoubleClick += (_, _) => { if (Selected() is { } a) Edit(a); };
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var alarmArea = new Grid();
        alarmArea.Children.Add(_list);
        alarmArea.Children.Add(_empty);
        root.Children.Add(alarmArea);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F10) OpenSettings();
            else if (e.Key == Key.F2 && Selected() is { } a) Edit(a);
            else if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) Edit(null);
            else if (e.Key == Key.Delete) Delete();
            else if (e.Key == Key.Escape) Hide();
            else return;
            e.Handled = true;
        };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => Dispatcher.Invoke(ShowMain));
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(Exit));
        _trayIcon = Ui.TrayIcon();
        _tray = new Forms.NotifyIcon { Icon = _trayIcon, Text = "BadWolfAlarm", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowMain);
        Closing += (_, e) => { if (!_exit) { e.Cancel = true; Hide(); } };
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Tick();
        StartTelegram();
        UpdateTeamsMonitor();
        UpdateNotificationMonitor();
        Process(_engine.RestoreRinging(DateTimeOffset.UtcNow));
        Save();
        RefreshList();
        Tick();
        _timer.Start();
    }

    private void ShowMain()
    {
        Show(); WindowState = WindowState.Normal; Activate();
    }
    private void Save()
    {
        try { Storage.Save(_data); _storageStatus = ""; _dirty = false; }
        catch { _dirty = true; _storageStatus = "Settings could not be saved. Alarms still operate in memory."; }
    }
    private void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        TimeZoneInfo.ClearCachedData();
        var zone = TimeZoneInfo.Local;
        bool rebase = zone.Id != _zone;
        if (rebase) { _zone = zone.Id; _engine.Rebase(now, zone); }
        var events = _engine.Tick(now, zone, out bool changed);
        if (changed || rebase) { Save(); RefreshList(); }
        Process(events);
        foreach (var audio in _audio.Values) audio.Tick(now);
        _wake.Schedule(_engine.NextWakeUtc, _data.Settings.WakeComputer);
        WakeTimer.KeepAwake(_engine.State.Sessions.Count != 0);
        _clock.Text = DateTime.Now.ToString("HH:mm:ss");
        _date.Text = DateTime.Now.ToString("dddd, dd MMMM yyyy");
        var next = _engine.NextWakeUtc;
        _next.Text = next is null ? "No upcoming alarm" : "Next: " + next.Value.ToLocalTime().ToString("ddd, dd MMM HH:mm:ss") +
            " (" + FormatRemaining(next.Value - now) + ")";
        _wakeStatus.Text = _wake.Status;
        _status.Text = string.Join("  |  ", new[] { _storageStatus, _telegramStatus, _teamsStatus, _notificationStatus }.Where(s => s.Length > 0));
        if (_dirty && now.Second % 5 == 0) Save();
    }
    private static string FormatRemaining(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        return ((int)span.TotalHours).ToString("00") + ":" + span.Minutes.ToString("00") + ":" + span.Seconds.ToString("00");
    }
    private void Process(IEnumerable<AlarmEvent> events)
    {
        bool changed = false, ringing = false;
        foreach (var e in events)
        {
            changed = true;
            if (_audio.Remove(e.Session.Id, out var previous)) previous.Dispose();
            if (e.Kind == AlarmEventKind.Ringing)
            {
                _audio[e.Session.Id] = new AlarmAudio(e.Session.Alarm, DateTimeOffset.UtcNow);
                ringing = true;
            }
            _telegram?.Publish(e);
        }
        if (ringing)
        {
            WakeTimer.KeepAwake(true);
            ScreenSaver.TryDismiss(_data.Settings.DismissScreenSaver);
        }
        if (changed) UpdateSessions();
    }
    private void LocalStop(Guid id)
    {
        if (_engine.StopLocally(id) is not { } e) return;
        Save(); Process([e]); RefreshList();
    }
    private void LocalSnooze(Guid id)
    {
        if (_engine.SnoozeLocally(id, DateTimeOffset.UtcNow) is not { } e) return;
        Save(); Process([e]); RefreshList();
    }
    private string RemoteSilence(Guid token)
    {
        if (_engine.SilenceFromTelegram(token, DateTimeOffset.UtcNow) is not { } e)
            return "This ringing cycle is no longer active.";
        Save(); Process([e]); RefreshList();
        return "Silenced for " + TelegramSilence.Describe(e.Session.Alarm) + ". Stop on your PC to finish.";
    }
    private string Command(string command, DateTimeOffset sent)
    {
        switch (command)
        {
            case "/alarms":
                return _engine.State.Alarms.Count == 0 ? "No alarms." : string.Join("\n", _engine.State.Alarms.Take(30).Select(a =>
                    a.Definition.TriggerLabel + " " + a.Definition.Name + (a.Definition.Enabled ? " (enabled)" : " (disabled)")));
            case "/next":
                return _engine.NextWakeUtc is { } n ? n.ToLocalTime().ToString("ddd, dd MMM HH:mm:ss") : "No upcoming alarm.";
            case "/status":
                return "BadWolfAlarm running. Active alarms: " + _engine.State.Sessions.Count;
            case "/stop":
            case "/snooze":
                var active = _engine.State.Sessions.Where(s => s.IsRinging && s.Alarm.Telegram &&
                    s.RingSinceUtc.ToUnixTimeSeconds() <= sent.ToUnixTimeSeconds()).ToArray();
                if (active.Length == 0) return "No active ringing alarm.";
                if (active.Length != 1) return "Multiple alarms are ringing. Use the individual alarm buttons.";
                return RemoteSilence(active[0].RingToken);
            default: return "/alarms /next /status /stop /snooze";
        }
    }
    private void StartTelegram()
    {
        _telegram?.Dispose(); _telegram = null;
        _telegramStatus = "Telegram disabled";
        if (!_data.Settings.TelegramEnabled) return;
        try
        {
            string token = _data.Settings.Token();
            if (!TelegramService.ValidToken(token)) throw new InvalidOperationException();
            _telegramStatus = "Connecting to Telegram";
            _telegram = new TelegramService(token, _data.Settings.TelegramUsers,
                tokenId => Dispatcher.InvokeAsync(() => RemoteSilence(tokenId)).Task,
                (cmd, sent) => Dispatcher.InvokeAsync(() => Command(cmd, sent)).Task,
                s => Dispatcher.BeginInvoke(new Action(() => _telegramStatus = s)));
            foreach (var active in _engine.State.Sessions.Where(s => s.IsRinging))
                _telegram.Publish(new(AlarmEventKind.Ringing, active));
        }
        catch { _telegramStatus = "Invalid Telegram settings"; }
    }

    private void UpdateTeamsMonitor(bool restart = false)
    {
        bool armed = _engine.State.Alarms.Any(a => a.Definition.Enabled && a.Definition.OnTeamsMessage && !a.Definition.OnApplicationNotification);
        if (!restart && _teams != null && armed && _data.Settings.TeamsEnabled) return;
        ++_teamsGeneration;
        _teams?.Dispose(); _teams = null;
        if (!_data.Settings.TeamsEnabled) { _teamsStatus = "Teams disabled"; return; }
        if (!armed) { _teamsStatus = "Teams: no enabled message alarm"; return; }
        var generation = _teamsGeneration;
        _teamsStatus = "Teams: connecting";
        _teams = new TeamsMonitor(_data.Settings,
            () => Dispatcher.InvokeAsync(() =>
            {
                if (_exit || generation != _teamsGeneration) return;
                var events = _engine.TriggerTeamsMessage(DateTimeOffset.UtcNow);
                if (events.Count == 0) return;
                Save(); Process(events); RefreshList();
            }).Task,
            status => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_exit && generation == _teamsGeneration) _teamsStatus = status;
            })));
    }

    private void UpdateNotificationMonitor()
    {
        _notificationMonitor?.Dispose(); _notificationMonitor = null;
        _notificationStatus = "";
        if (!_engine.State.Alarms.Any(a => a.Definition.Enabled && a.Definition.OnApplicationNotification)) return;
        _notificationMonitor = new WindowsNotificationMonitor(Dispatcher, apps =>
        {
            var events = apps.SelectMany(app => _engine.TriggerApplicationNotification(app, DateTimeOffset.UtcNow)).ToArray();
            if (events.Length == 0) return;
            Save(); Process(events); RefreshList();
        }, status => _notificationStatus = status);
    }

    private void UpdateSessions()
    {
        _sessions.Children.Clear();
        foreach (var s in _engine.State.Sessions)
            _sessions.Children.Add(Ui.Card(SessionRow(s, false), new Thickness(0,0,0,8), 12));
        if (_engine.State.Sessions.Count == 0)
        {
            if (_ringWindow != null)
            {
                _closingPopup = true; _ringWindow.Close(); _closingPopup = false;
                _ringWindow = null; _ringContent = null;
            }
            return;
        }
        if (_ringWindow == null)
        {
            _ringContent = new StackPanel { Margin = new Thickness(20) };
            _ringWindow = new Window
            {
                Title = "BadWolfAlarm — Active alarms", Width = 560, SizeToContent = SizeToContent.Height,
                MaxHeight = SystemParameters.WorkArea.Height, Topmost = true, ShowInTaskbar = true,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer { Content = _ringContent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            };
            _ringWindow.Closing += (_, e) => { if (!_closingPopup && !_exit) { e.Cancel = true; } };
            ApplyTheme(_ringWindow);
            _ringWindow.Show();
        }
        _ringContent!.Children.Clear();
        foreach (var s in _engine.State.Sessions) _ringContent.Children.Add(Ui.Card(SessionRow(s, true)));
        if (_engine.State.Sessions.Any(s => s.IsRinging))
        {
            _ringWindow.WindowState = WindowState.Normal; _ringWindow.Activate();
        }
    }
    private UIElement SessionRow(AlarmSession s, bool large)
    {
        var panel = new StackPanel { Margin = new Thickness(0,6,0,6) };
        panel.Children.Add(new TextBlock { Text = s.Alarm.Name + " — " + s.Alarm.TriggerLabel,
            FontSize = large ? 28 : 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = s.IsRinging ? "Ringing" :
            "Silenced until " + s.ResumeUtc!.Value.ToLocalTime().ToString("HH:mm:ss") + " — stop on PC to finish",
            TextWrapping = TextWrapping.Wrap });
        var buttons = new WrapPanel();
        var stop = Ui.Button("Stop", () => LocalStop(s.Id), "DangerButton"); stop.FontSize = large ? 22 : 14; buttons.Children.Add(stop);
        if (s.IsRinging) buttons.Children.Add(Ui.Button("Snooze (" + s.Alarm.SnoozeMinutes + " min)", () => LocalSnooze(s.Id)));
        panel.Children.Add(buttons); return panel;
    }
    public sealed record AlarmRow(AlarmDefinition Alarm, string TimeLabel, string Detail, string Status);
    private AlarmDefinition? Selected() => (_list.SelectedItem as AlarmRow)?.Alarm;
    private void RefreshList()
    {
        var selected = Selected()?.Id;
        var rows = _engine.State.Alarms.OrderBy(a => a.NextUtc ?? DateTimeOffset.MaxValue).Select(a =>
            new AlarmRow(a.Definition, a.Definition.OnApplicationNotification ? "App" : a.Definition.OnTeamsMessage ? "Teams" : a.Definition.Time.ToString("HH:mm"), a.Definition.OnApplicationNotification ? a.Definition.TriggerLabel : a.Definition.OnTeamsMessage ? "New message" : Ui.Days(a.Definition),
                _engine.State.Sessions.Any(s => s.Alarm.Id == a.Definition.Id) ? "Active" :
                    a.Definition.Enabled ? "Enabled" : "Disabled")).ToArray();
        _list.ItemsSource = rows;
        _empty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _list.SelectedItem = rows.FirstOrDefault(x => x.Alarm.Id == selected);
    }
    private void Edit(AlarmDefinition? alarm)
    {
        if (alarm is not null && _engine.State.Sessions.Any(s => s.Alarm.Id == alarm.Id))
        { MessageBox.Show(this, "Stop the active alarm first."); return; }
        var dlg = new AlarmEditor(alarm) { Owner = this };
        ApplyTheme(dlg);
        if (dlg.ShowDialog() != true || dlg.Result == null) return;
        Change(dlg.Result);
    }
    private void Change(AlarmDefinition a)
    {
        try { _engine.Upsert(a, DateTimeOffset.UtcNow, TimeZoneInfo.Local); Save(); RefreshList(); UpdateTeamsMonitor(); UpdateNotificationMonitor(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
    private void Toggle()
    {
        if (Selected() is { } a) Change(a with { Enabled = !a.Enabled });
    }
    private void Delete()
    {
        if (Selected() is not { } a) return;
        if (MessageBox.Show(this, "Delete " + a.Name + "?", Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if (!_engine.Remove(a.Id)) { MessageBox.Show(this, "Stop the active alarm first."); return; }
        Save(); RefreshList(); UpdateTeamsMonitor(); UpdateNotificationMonitor();
    }
    private async void OpenSettings()
    {
        var dlg = new SettingsWindow(_data.Settings) { Owner = this };
        ApplyTheme(dlg);
        if (dlg.ShowDialog() != true || dlg.Result is null) return;
        try
        {
            if (WindowsNotificationAccess.HasPackageIdentity)
            {
                var startup = await Windows.ApplicationModel.StartupTask.GetAsync("BadWolfAlarmStartup");
                if (dlg.Result.StartWithWindows)
                {
                    if (await startup.RequestEnableAsync() is not Windows.ApplicationModel.StartupTaskState.Enabled)
                        throw new InvalidOperationException("Startup is disabled by Windows or organization policy.");
                }
                else startup.Disable();
            }
            else
            {
                using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (dlg.Result.StartWithWindows)
                    key.SetValue("BadWolfAlarm", "\"" + Environment.ProcessPath + "\" --tray");
                else key.DeleteValue("BadWolfAlarm", false);
            }
        }
        catch { MessageBox.Show(this, "Windows startup setting could not be updated."); return; }
        var old = _data.Settings;
        _data.Settings = dlg.Result;
        Save(); ApplyTheme(this); if (_ringWindow != null) ApplyTheme(_ringWindow);
        StartTelegram();
        UpdateTeamsMonitor(old.TeamsEnabled != dlg.Result.TeamsEnabled ||
            old.TeamsIncludeGroupChats != dlg.Result.TeamsIncludeGroupChats ||
            old.TeamsClientId != dlg.Result.TeamsClientId || old.TeamsTenantId != dlg.Result.TeamsTenantId ||
            old.TeamsAccountId != dlg.Result.TeamsAccountId);
        UpdateNotificationMonitor();
    }
    private void Exit()
    {
        if (_engine.State.Sessions.Count > 0 && MessageBox.Show(
            "An alarm is still active. Exit anyway? It will resume when the application is restarted.",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Save(); _exit = true; _timer.Stop(); _telegram?.Dispose(); ++_teamsGeneration; _teams?.Dispose(); _notificationMonitor?.Dispose();
        foreach (var audio in _audio.Values) audio.Dispose();
        _wake.Dispose(); WakeTimer.KeepAwake(false);
        _tray.Visible = false; _tray.Dispose(); _trayIcon.Dispose();
        _ringWindow?.Close();
        Application.Current.Shutdown();
    }
    private void ApplyTheme(Window w) => Ui.Theme(w, _data.Settings.Dark);
}
