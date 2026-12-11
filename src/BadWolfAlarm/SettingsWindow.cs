using System;
using System.Linq;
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
        actions.Children.Add(Ui.Button("Cancel (Esc)", () => DialogResult = false));
        actions.Children.Add(Ui.Button("Save settings", () =>
        {
            try
            {
                var ids = ParseUsers();
                if (enable.IsChecked == true && !TelegramService.ValidToken(token.Password.Trim()))
                    throw new ArgumentException("Telegram requires a valid token. An empty user list permits ID discovery only.");
                Result = original with { StartWithWindows = startup.IsChecked == true, StartMinimized = minimized.IsChecked == true,
                    WakeComputer = wake.IsChecked == true, DismissScreenSaver = saver.IsChecked == true,
                    TelegramEnabled = enable.IsChecked == true,
                    TelegramUsers = ids, ProtectedToken = Settings.Protect(token.Password) };
                DialogResult = true;
            }
            catch (Exception ex) { status.Text = ex.Message; }
        }, "PrimaryButton"));
    }
}
