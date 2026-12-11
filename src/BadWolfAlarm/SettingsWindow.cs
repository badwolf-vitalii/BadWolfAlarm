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
        Title = "Settings"; Width = 540; Height = 520; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var p = new StackPanel { Margin = new Thickness(18) };
        Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        CheckBox Check(string label, bool value)
        {
            var c = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0,6,0,6) };
            p.Children.Add(c); return c;
        }
        var startup = Check("Start with Windows", original.StartWithWindows);
        var minimized = Check("Start in system tray", original.StartMinimized);
        var wake = Check("Wake computer for alarms (if Windows supports it)", original.WakeComputer);
        var enable = Check("Enable Telegram bot", original.TelegramEnabled);
        p.Children.Add(Ui.Label("Bot token (from @BotFather)"));
        var token = new PasswordBox { MinHeight = 32 };
        try { token.Password = original.Token(); } catch { }
        p.Children.Add(token);
        p.Children.Add(Ui.Label("Authorized Telegram user IDs (comma-separated). Send /start to your bot to find your ID."));
        var users = Ui.Field(string.Join(", ", original.TelegramUsers)); p.Children.Add(users);
        var status = Ui.Label(""); p.Children.Add(status);
        long[] ParseUsers() => users.Text.Split(new[] { ',', ';', ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => long.TryParse(x, out long n) && n > 0 ? n : throw new ArgumentException("Enter valid numeric user IDs.")).Distinct().ToArray();
        var actions = new WrapPanel();
        Button? test = null;
        test = Ui.Button("Test connection", async () =>
        {
            test!.IsEnabled = false;
            try { status.Text = await TelegramService.TestAsync(token.Password.Trim(), ParseUsers()); }
            catch { status.Text = "Connection failed. Check token, user IDs and internet access."; }
            finally { test.IsEnabled = true; }
        });
        actions.Children.Add(test);
        actions.Children.Add(Ui.Button("Save", () =>
        {
            try
            {
                var ids = ParseUsers();
                if (enable.IsChecked == true && !TelegramService.ValidToken(token.Password.Trim()))
                    throw new ArgumentException("Telegram requires a valid token. An empty user list permits ID discovery only.");
                Result = original with { StartWithWindows = startup.IsChecked == true, StartMinimized = minimized.IsChecked == true,
                    WakeComputer = wake.IsChecked == true, TelegramEnabled = enable.IsChecked == true,
                    TelegramUsers = ids, ProtectedToken = Settings.Protect(token.Password) };
                DialogResult = true;
            }
            catch (Exception ex) { status.Text = ex.Message; }
        }));
        actions.Children.Add(Ui.Button("Cancel", () => DialogResult = false));
        p.Children.Add(actions);
    }
}
