using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Windows.UI.Notifications.Management;

namespace BadWolfAlarm;

internal sealed class NotificationAppPicker : Window
{
    internal sealed record Choice(string Id, string Name, bool Confirmed = false)
    {
        public string Label => Name + " — " + Id + (Confirmed ? " (notification detected)" : "");
    }

    // A real notification is authoritative if the same AUMID occurs in the Start menu.
    internal static Choice[] Merge(IEnumerable<Choice> installed, IEnumerable<Choice> observed, Choice? previous)
    {
        var choices = new Dictionary<string, Choice>(StringComparer.OrdinalIgnoreCase);
        if (previous != null && !string.IsNullOrWhiteSpace(previous.Id)) choices[previous.Id] = previous;
        foreach (var item in installed.Concat(observed))
            if (!string.IsNullOrWhiteSpace(item.Id)) choices[item.Id] = item;
        return choices.Values.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.Id, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static bool Matches(Choice choice, string query) =>
        choice.Name.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase) ||
        choice.Id.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);

    public Choice? Result { get; private set; }

    public NotificationAppPicker(string previousId, string previousName = "")
    {
        Title = "Choose notification application";
        Width = 740; Height = 580; MinWidth = 460; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Ui.CancelOnEscape(this);
        var root = new DockPanel { Margin = new Thickness(20) };
        Content = root;
        var top = new StackPanel();
        top.Children.Add(Ui.Heading("Notification applications", 22));
        top.Children.Add(Ui.Label("Choose an installed application, even if it has no current notifications. Applications with a detected notification are marked."));
        top.Children.Add(Ui.Label("Filter by application name or App ID"));
        var filter = Ui.Field(""); filter.Name = "NotificationApplicationFilter";
        top.Children.Add(filter);
        var status = Ui.Label("");
        top.Children.Add(status);
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

        var actions = new WrapPanel { Margin = new Thickness(0,10,0,0) };
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var list = new ListBox { DisplayMemberPath = nameof(Choice.Label) };
        root.Children.Add(list);
        bool busy = false, closed = false;
        Closed += (_, _) => closed = true;
        Choice[] choices = [];
        string? selected = previousId;
        var saved = string.IsNullOrWhiteSpace(previousId) ? null :
            new Choice(previousId, string.IsNullOrWhiteSpace(previousName) ? previousId : previousName);

        void ApplyFilter()
        {
            if (list.SelectedItem is Choice current) selected = current.Id;
            var visible = choices.Where(c => Matches(c, filter.Text)).ToArray();
            list.ItemsSource = visible;
            list.SelectedItem = visible.FirstOrDefault(c => string.Equals(c.Id, selected, StringComparison.OrdinalIgnoreCase));
            if (list.SelectedItem == null && visible.Length == 1) list.SelectedIndex = 0;
        }
        filter.TextChanged += (_, _) => ApplyFilter();

        async Task RefreshAsync(bool request)
        {
            if (busy || closed) return;
            busy = true;
            try
            {
                status.Text = "Loading installed applications...";
                var installed = InstalledNotificationApps.Read();
                var observed = new List<Choice>();
                string accessStatus;
                try
                {
                    var access = request ? await WindowsNotificationAccess.RequestAsync() : WindowsNotificationAccess.Status();
                    if (closed) return;
                    accessStatus = WindowsNotificationAccess.Describe(access);
                    if (access == UserNotificationListenerAccessStatus.Allowed)
                    {
                        var snapshot = await WindowsNotificationAccess.ReadAsync();
                        if (closed) return;
                        observed.AddRange(snapshot.Select(n => new Choice(n.AppId, n.AppName, true)));
                    }
                }
                catch
                {
                    accessStatus = "Unable to read notifications. Check package installation, permission and organization policy.";
                }
                if (closed) return;
                choices = Merge(installed, observed, saved);
                ApplyFilter();
                status.Text = choices.Length + " applications. " + accessStatus +
                    " Installed apps may use a different notification App ID; a detected notification confirms the exact source.";
            }
            catch
            {
                if (!closed) status.Text = "Unable to load installed applications. Refresh to try again.";
            }
            finally { busy = false; }
        }

        var requestButton = Ui.Button("Request access", async () => await RefreshAsync(true));
        requestButton.IsEnabled = WindowsNotificationAccess.HasPackageIdentity;
        actions.Children.Add(requestButton);
        actions.Children.Add(Ui.Button("Refresh", async () => await RefreshAsync(false)));
        actions.Children.Add(Ui.Button("Cancel (Esc)", () => DialogResult = false));
        void Accept()
        {
            if (busy || list.SelectedItem is not Choice choice) return;
            Result = choice; DialogResult = true;
        }
        actions.Children.Add(Ui.Button("Select", Accept, "PrimaryButton"));
        list.MouseDoubleClick += (_, _) => Accept();
        Loaded += async (_, _) => { await RefreshAsync(false); if (!closed) filter.Focus(); };
    }
}
