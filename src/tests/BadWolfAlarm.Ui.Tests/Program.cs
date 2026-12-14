using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BadWolfAlarm;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var editor = new AlarmEditor(null);
        var silence = Descendants(editor).OfType<TextBox>().Single(t => t.Name == "TelegramSilenceMinutes");
        Check(silence.Text == "2", "Telegram silence editor defaults to two minutes");
        var customEditor = new AlarmEditor(new BadWolfAlarm.Core.AlarmDefinition { TelegramSilenceMinutes = 12 });
        Check(Descendants(customEditor).OfType<TextBox>().Single(t => t.Name == "TelegramSilenceMinutes").Text == "12",
            "editing an alarm displays its saved Telegram silence");
        customEditor.Close();
        Check(Descendants(editor).OfType<CheckBox>().Single(x => x.Name == "OnTeamsMessage").IsChecked == false,
            "scheduled alarms remain the default");
        var teamsEditor = new AlarmEditor(new BadWolfAlarm.Core.AlarmDefinition { OnTeamsMessage = true });
        Check(Descendants(teamsEditor).OfType<CheckBox>().Single(x => x.Name == "OnTeamsMessage").IsChecked == true,
            "Teams trigger restored when editing");
        teamsEditor.Close();
        var appEditor = new AlarmEditor(new BadWolfAlarm.Core.AlarmDefinition { NotificationAppId = "Teams!App", NotificationAppName = "Microsoft Teams" });
        var appTrigger = Descendants(appEditor).OfType<CheckBox>().Single(x => x.Name == "OnApplicationNotification");
        var graphTrigger = Descendants(appEditor).OfType<CheckBox>().Single(x => x.Name == "OnTeamsMessage");
        Check(appTrigger.IsChecked == true && graphTrigger.IsChecked == false,
            "application notification trigger restored independently of Graph");
        Check(Descendants(appEditor).OfType<TextBlock>().Single(x => x.Name == "NotificationApplication").Text == "Microsoft Teams",
            "selected notification app restored");
        graphTrigger.IsChecked = true;
        Check(appTrigger.IsChecked == false, "Graph and application triggers are mutually exclusive");
        appTrigger.IsChecked = true;
        Check(graphTrigger.IsChecked == false, "application trigger excludes Graph");
        appEditor.Close();
        Check(!WindowsNotificationAccess.HasPackageIdentity, "unpackaged smoke tests do not require notification permission");
        var installedTeams = new NotificationAppPicker.Choice("MSTeams!App", "Teams");
        var confirmedTeams = new NotificationAppPicker.Choice("msteams!app", "Microsoft Teams", true);
        var installedDiscord = new NotificationAppPicker.Choice("Discord", "Discord");
        var previousChoice = new NotificationAppPicker.Choice("OldApp", "Previously selected");
        var merged = NotificationAppPicker.Merge([installedTeams, installedDiscord], [confirmedTeams], previousChoice);
        Check(merged.Length == 3 && merged.Single(c => c.Confirmed).Name == "Microsoft Teams",
            "installed and observed applications are merged by exact case-insensitive ID");
        Check(merged.Any(c => c.Id == "Discord") && merged.Any(c => c.Id == "OldApp"),
            "apps without notifications and saved selection remain available");
        Check(NotificationAppPicker.Merge([installedTeams], [], null).Single().Id == "MSTeams!App",
            "Teams selectable without receiving any notifications");
        Check(NotificationAppPicker.Matches(confirmedTeams, " TEAMS ") &&
            NotificationAppPicker.Matches(confirmedTeams, "!App") &&
            !NotificationAppPicker.Matches(confirmedTeams, "Discord"), "search by name or application identity");
        var picker = new NotificationAppPicker("");
        Check(Descendants(picker).OfType<TextBox>().Any(x => x.Name == "NotificationApplicationFilter"),
            "notification application picker includes search");
        picker.Close();
        var combo = Descendants(editor).OfType<ComboBox>().Single();
        Check(!combo.IsEditable, "audio output is a selection-only field");
        Check(combo.SelectedValue as string == "", "Windows default is a real selection");
        foreach (bool dark in new[] { true, false, true })
        {
            Ui.Theme(editor, dark);
            var expected = (SolidColorBrush)editor.FindResource("TextBrush");
            Check(((SolidColorBrush)combo.Foreground).Color == expected.Color, "combo foreground follows theme");
            combo.ApplyTemplate();
            Check(combo.Template.FindName("Chrome", combo) is Border, "custom combo field template");
            Check(combo.Template.FindName("PART_Popup", combo) is Popup, "combo popup template");
            Check(combo.ItemContainerStyle == editor.FindResource(typeof(ComboBoxItem)), "explicit dropdown item style");
            Check(editor.Icon != null, "window icon loaded");
        }
        Check(editor.Resources.MergedDictionaries.Count == 1, "theme switches reuse dictionary");
        using var icon = Ui.TrayIcon();
        Check(icon.Width > 0 && icon.Height > 0, "tray icon decodes");
        Check(new Settings().DismissScreenSaver, "screen saver dismissal enabled by default");
        Check(System.Text.Json.JsonSerializer.Deserialize<Settings>("{}")!.DismissScreenSaver,
            "legacy settings enable screen saver dismissal");
        Check(!ScreenSaver.CanRequestDismissal(false, true, false, "Default"), "disabled setting prevents dismissal");
        Check(!ScreenSaver.CanRequestDismissal(true, false, false, "Default"), "no input if no saver is running");
        Check(!ScreenSaver.CanRequestDismissal(true, true, true, "Default"), "Windows blocked-input policy respected");
        Check(!ScreenSaver.CanRequestDismissal(true, true, null, "Default"), "unknown input policy fails closed");
        Check(!ScreenSaver.CanRequestDismissal(true, true, false, "Winlogon"), "secure desktop is not targeted");
        Check(!ScreenSaver.CanRequestDismissal(true, true, false, null), "unknown desktop fails closed");
        Check(ScreenSaver.CanRequestDismissal(true, true, false, "Default"), "active saver on normal desktop eligible");
        Check(ScreenSaver.CanRequestDismissal(true, true, false, "Screen-saver"), "active saver desktop eligible");
        Check(!ScreenSaver.CanCloseWindow(true, true, "Saver.scr"), "password-protected saver never receives close request");
        Check(!ScreenSaver.CanCloseWindow(null, true, "Saver.scr"), "unknown security never receives close request");
        Check(!ScreenSaver.CanCloseWindow(false, false, "Saver.scr"), "other Windows sessions not targeted");
        Check(!ScreenSaver.CanCloseWindow(false, true, "Application.exe"), "ordinary applications not targeted");
        Check(ScreenSaver.CanCloseWindow(false, true, "Saver.SCR"), "non-secure saver in current session eligible");
        ScreenSaver.TryDismiss(false); // No actual input injection during automated tests.
        var settings = new SettingsWindow(new Settings());
        Check(Descendants(settings).OfType<CheckBox>().Single(x => x.Name == "DismissScreenSaver").IsChecked == true,
            "screen saver checkbox defaults to enabled");
        var disabledSettings = new SettingsWindow(new Settings { DismissScreenSaver = false });
        Check(Descendants(disabledSettings).OfType<CheckBox>().Single(x => x.Name == "DismissScreenSaver").IsChecked == false,
            "saved disabled screen saver checkbox restored");
        disabledSettings.Close();
        Check(Descendants(settings).OfType<CheckBox>().Single(x => x.Name == "TeamsEnabled").IsChecked == false,
            "Teams monitoring disabled by default");
        Check(Descendants(settings).OfType<CheckBox>().Single(x => x.Name == "TeamsIncludeGroupChats").IsChecked == false,
            "group chats are opt-in");
        Check(!TeamsMonitor.ValidIds("invalid", "invalid") &&
            TeamsMonitor.ValidIds(Guid.NewGuid().ToString(), Guid.NewGuid().ToString()), "Teams registration validation");
        Ui.Theme(settings, true);
        Check(Descendants(settings).OfType<PasswordBox>().Count() == 1, "settings token field");
        Check(editor.Result == null && settings.Result == null, "dialogs do not save until confirmed");
        editor.Close();
        settings.Close();
        app.Shutdown();
        Console.WriteLine("All WPF theme and icon smoke checks passed.");
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        Console.WriteLine("PASS: " + name);
    }
}
