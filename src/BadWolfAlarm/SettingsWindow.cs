using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace BadWolfAlarm;

internal sealed class SettingsWindow : Window
{
    public Settings? Result { get; private set; }
    public SettingsWindow(Settings original)
    {
        Title = "Settings"; Width = 580; Height = 660; MinWidth = 460; MinHeight = 420;
        MaxHeight = SystemParameters.WorkArea.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Ui.CancelOnEscape(this);
        var root = new DockPanel { Margin = new Thickness(20) };
        Content = root;
        var header = Ui.Heading("Settings", 26);
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,10,0,0) };
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var p = new StackPanel { Margin = new Thickness(0,0,6,0) };
        root.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        CheckBox Check(Panel section, string label, bool value)
        {
            var c = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0,8,0,8) };
            section.Children.Add(c); return c;
        }
        var general = Ui.Section(p, "Windows & startup");
        var startup = Check(general, "Start with Windows", original.StartWithWindows);
        var minimized = Check(general, "Start in system tray", original.StartMinimized);
        var wake = Check(general, "Wake computer for alarms (if Windows supports it)", original.WakeComputer);
        var saver = Check(general, "Dismiss screen saver when an alarm rings", original.DismissScreenSaver);
        saver.Name = "DismissScreenSaver";
        var notifications = Ui.Section(p, "Windows notifications", "Application notification alarms use Windows notification access, without a Microsoft account registration.");
        var notificationStatus = Ui.Label(WindowsNotificationAccess.HasPackageIdentity
            ? "Packaged installation detected. Request permission when choosing an application."
            : "This is the unpackaged EXE. See README for the notification-enabled MSIX installation.");
        notifications.Children.Add(notificationStatus);
        if (WindowsNotificationAccess.HasPackageIdentity)
            notifications.Children.Add(Ui.Button("Request notification access", async () =>
            {
                try { notificationStatus.Text = WindowsNotificationAccess.Describe(await WindowsNotificationAccess.RequestAsync()); }
                catch { notificationStatus.Text = "Unable to request access. Check Windows privacy settings and organization policy."; }
            }));
        var bot = Ui.Section(p, "Telegram", "Control the current sound from Telegram. Set the remote silence duration in each alarm (default: 2 minutes).");
        var enable = Check(bot, "Enable Telegram bot", original.TelegramEnabled);
        bot.Children.Add(Ui.Label("Bot token (from @BotFather)"));
        var token = new PasswordBox();
        try { token.Password = original.Token(); } catch { }
        bot.Children.Add(token);
        bot.Children.Add(Ui.Label("Authorized Telegram user IDs (comma-separated)"));
        var users = Ui.Field(string.Join(", ", original.TelegramUsers)); bot.Children.Add(users);
        bot.Children.Add(Ui.Label("Save an enabled bot with an empty list, then send /start to your bot to find your ID."));
        var status = Ui.Label(""); bot.Children.Add(status);
        long[] ParseUsers() => users.Text.Split(new[] { ',', ';', ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => long.TryParse(x, out long n) && n > 0 ? n : throw new ArgumentException("Enter valid numeric user IDs.")).Distinct().ToArray();
        Button? test = null;
        test = Ui.Button("Test connection", async () =>
        {
            test!.IsEnabled = false;
            status.Text = "Testing connection…";
            try { status.Text = await TelegramService.TestAsync(token.Password.Trim(), ParseUsers()); }
            catch { status.Text = "Connection failed. Check token, user IDs and internet access."; }
            finally { test.IsEnabled = true; }
        });
        test.HorizontalAlignment = HorizontalAlignment.Left;
        bot.Children.Add(test);
        var teams = Ui.Section(p, "Microsoft Teams", "Connect your work or school account, then create a Teams message alarm. An approved Entra desktop app registration is required.");
        var teamsEnable = Check(teams, "Enable Microsoft Teams monitoring", original.TeamsEnabled);
        teamsEnable.Name = "TeamsEnabled";
        var teamsGroups = Check(teams, "Include group chats", original.TeamsIncludeGroupChats);
        teamsGroups.Name = "TeamsIncludeGroupChats";
        teams.Children.Add(Ui.Label("Application (client) ID"));
        var client = Ui.Field(original.TeamsClientId); client.Name = "TeamsClientId"; teams.Children.Add(client);
        teams.Children.Add(Ui.Label("Directory (tenant) ID"));
        var tenant = Ui.Field(original.TeamsTenantId); tenant.Name = "TeamsTenantId"; teams.Children.Add(tenant);
        var accountId = original.TeamsAccountId;
        var accountName = original.TeamsAccountName;
        var teamsStatus = Ui.Label(string.IsNullOrEmpty(accountId) ? "Not signed in." : "Account: " + accountName);
        teams.Children.Add(teamsStatus);
        var signInCancellation = new CancellationTokenSource();
        bool signingIn = false;
        Closed += (_, _) => { signInCancellation.Cancel(); signInCancellation.Dispose(); };
        void ResetAccount()
        {
            accountId = ""; accountName = ""; teamsStatus.Text = "Sign in with the new application settings.";
        }
        client.TextChanged += (_, _) => ResetAccount();
        tenant.TextChanged += (_, _) => ResetAccount();
        var connect = Ui.Button("Sign in to Microsoft Teams", async () =>
        {
            if (signingIn) return;
            if (!TeamsMonitor.ValidIds(client.Text, tenant.Text))
            { teamsStatus.Text = "Enter valid application and tenant IDs."; return; }
            signingIn = true; client.IsEnabled = tenant.IsEnabled = false;
            teamsStatus.Text = "Complete Microsoft sign-in in your browser.";
            try
            {
                var account = await TeamsMonitor.ConnectAsync(client.Text.Trim(), tenant.Text.Trim(), signInCancellation.Token);
                accountId = account.Id; accountName = account.Name;
                teamsStatus.Text = "Connected: " + accountName + ". Save settings to use this account.";
            }
            catch (OperationCanceledException) { teamsStatus.Text = "Sign-in cancelled."; }
            catch (Exception ex) { teamsStatus.Text = TeamsMonitor.DescribeError(ex); }
            finally { signingIn = false; client.IsEnabled = tenant.IsEnabled = true; }
        });
        teams.Children.Add(connect);
        var disconnect = Ui.Button("Disconnect account", () =>
        {
            if (signingIn) return;
            ResetAccount(); teamsEnable.IsChecked = false;
            teamsStatus.Text = "Disconnected when settings are saved.";
        });
        teams.Children.Add(disconnect);
        teams.Children.Add(Ui.Label("Messages are checked approximately every 15 seconds while an enabled Teams alarm exists. Old messages, your own messages and system events are ignored."));
        actions.Children.Add(Ui.Button("Cancel (Esc)", () => DialogResult = false));
        actions.Children.Add(Ui.Button("Save settings", () =>
        {
            try
            {
                if (signingIn) { teamsStatus.Text = "Finish or cancel sign-in first."; return; }
                if (teamsEnable.IsChecked == true && (!TeamsMonitor.ValidIds(client.Text, tenant.Text) || string.IsNullOrEmpty(accountId)))
                { MessageBox.Show(this, "Enter the Teams application and tenant IDs, then sign in before enabling monitoring."); return; }
                var ids = ParseUsers();
                if (enable.IsChecked == true && !TelegramService.ValidToken(token.Password.Trim()))
                    throw new ArgumentException("Telegram requires a valid token. An empty user list permits ID discovery only.");
                Result = original with { StartWithWindows = startup.IsChecked == true, StartMinimized = minimized.IsChecked == true,
                    WakeComputer = wake.IsChecked == true, DismissScreenSaver = saver.IsChecked == true,
                    TelegramEnabled = enable.IsChecked == true,
                    TelegramUsers = ids, ProtectedToken = Settings.Protect(token.Password),
                    TeamsEnabled = teamsEnable.IsChecked == true, TeamsIncludeGroupChats = teamsGroups.IsChecked == true,
                    TeamsClientId = client.Text.Trim(), TeamsTenantId = tenant.Text.Trim(), TeamsAccountId = accountId, TeamsAccountName = accountName };
                DialogResult = true;
            }
            catch (Exception ex) { status.Text = ex.Message; }
        }, "PrimaryButton"));
    }
}
