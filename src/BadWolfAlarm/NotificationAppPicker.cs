using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Windows.UI.Notifications.Management;

namespace BadWolfAlarm;

internal sealed class NotificationAppPicker : Window
{
    internal sealed record Choice(string Id, string Name)
    {
        public string Label => Name + " — " + Id;
    }

    public Choice? Result { get; private set; }

    public NotificationAppPicker(string previousId)
    {
        Title = "Choose notification application";
        Width = 690; Height = 500; MinWidth = 460; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Ui.CancelOnEscape(this);
        var root = new DockPanel { Margin = new Thickness(20) };
        Content = root;
        var top = new StackPanel();
        top.Children.Add(Ui.Heading("Notification applications", 22));
        top.Children.Add(Ui.Label("Receive a notification from the application you want (for example Teams), leave it in Windows Notification Center, then refresh. Only the application identity is used, not notification text."));
        var status = Ui.Label("");
        top.Children.Add(status);
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

        var actions = new WrapPanel { Margin = new Thickness(0,10,0,0) };
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var list = new ListBox { DisplayMemberPath = nameof(Choice.Label) };
        root.Children.Add(list);
        bool busy = false, closed = false;
        Closed += (_, _) => closed = true;

        async Task RefreshAsync(bool request)
        {
            if (busy || closed) return;
            busy = true;
            try
            {
                var access = request ? await WindowsNotificationAccess.RequestAsync() : WindowsNotificationAccess.Status();
                if (closed) return;
                status.Text = WindowsNotificationAccess.Describe(access);
                if (access != UserNotificationListenerAccessStatus.Allowed)
                { list.ItemsSource = null; return; }
                string? selected = (list.SelectedItem as Choice)?.Id ?? previousId;
                var snapshot = await WindowsNotificationAccess.ReadAsync();
                if (closed) return;
                var choices = snapshot.GroupBy(n => n.AppId, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new Choice(g.Key, g.First().AppName))
                    .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                list.ItemsSource = choices;
                list.SelectedItem = choices.FirstOrDefault(c => string.Equals(c.Id, selected, StringComparison.OrdinalIgnoreCase));
                status.Text = choices.Length == 0 ? "No current notifications. Receive one and refresh." :
                    "Select an application. Every new Windows notification from it can trigger this alarm.";
            }
            catch
            {
                if (!closed) status.Text = "Unable to read notifications. Check package installation, permission and organization policy.";
            }
            finally { busy = false; }
        }

        actions.Children.Add(Ui.Button("Request access", async () => await RefreshAsync(true)));
        actions.Children.Add(Ui.Button("Refresh", async () => await RefreshAsync(false)));
        actions.Children.Add(Ui.Button("Cancel (Esc)", () => DialogResult = false));
        void Accept()
        {
            if (busy || list.SelectedItem is not Choice choice) return;
            Result = choice; DialogResult = true;
        }
        actions.Children.Add(Ui.Button("Select", Accept, "PrimaryButton"));
        list.MouseDoubleClick += (_, _) => Accept();
        Loaded += async (_, _) => await RefreshAsync(false);
    }
}
