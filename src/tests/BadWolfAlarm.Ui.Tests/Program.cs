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
        var settings = new SettingsWindow(new Settings());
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
