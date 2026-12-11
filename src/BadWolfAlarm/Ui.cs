using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BadWolfAlarm;

internal static class Ui
{
    private static readonly Uri ThemeUri = new("pack://application:,,,/BadWolfAlarm;component/Themes/Controls.xaml");
    private static readonly Uri IconUri = new("pack://application:,,,/BadWolfAlarm;component/Assets/Alarm.ico");

    public static Button Button(string text, Action action, string? style = null)
    {
        var b = new Button { Content = text, Margin = new Thickness(3) };
        if (style != null) b.SetResourceReference(FrameworkElement.StyleProperty, style);
        b.Click += (_, _) => action(); return b;
    }
    public static TextBlock Label(string text)
    {
        var label = new TextBlock { Text = text, Margin = new Thickness(0,8,0,6), TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return label;
    }
    public static TextBlock Heading(string text, double size = 20) =>
        new() { Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,6), TextWrapping = TextWrapping.Wrap };
    public static TextBox Field(string text) => new() { Text = text };
    public static Border Card(UIElement child, Thickness? margin = null, double padding = 16)
    {
        var card = new Border { Child = child, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
            Padding = new Thickness(padding), Margin = margin ?? new Thickness(0,0,0,10) };
        card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return card;
    }
    public static StackPanel Section(Panel parent, string title, string? subtitle = null)
    {
        var content = new StackPanel();
        content.Children.Add(Heading(title, 17));
        if (subtitle != null) content.Children.Add(Label(subtitle));
        parent.Children.Add(Card(content));
        return content;
    }
    public static void CancelOnEscape(Window window)
    {
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            window.DialogResult = false;
        };
    }
    public static string Days(Core.AlarmDefinition a) => a.Days == 0 ? a.Date.ToString("yyyy-MM-dd") :
        a.Days == 127 ? "Every day" : string.Join(" ", Enumerable.Range(1,7).Select(i => i % 7)
            .Where(i => (a.Days & (1 << i)) != 0).Select(i => ((DayOfWeek)i).ToString()[..3]));
    private static SolidColorBrush Brush(string value)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(value)!;
        b.Freeze();
        return b;
    }
    public static BitmapFrame AlarmImage()
    {
        var decoder = new IconBitmapDecoder(IconUri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return decoder.Frames.OrderBy(f => Math.Abs(f.PixelWidth - 48)).First();
    }
    public static System.Drawing.Icon TrayIcon()
    {
        using var stream = Application.GetResourceStream(IconUri).Stream;
        using var icon = new System.Drawing.Icon(stream, new System.Drawing.Size(32,32));
        return (System.Drawing.Icon)icon.Clone();
    }
    public static void Theme(Window w, bool dark)
    {
        void Color(string name, string d, string l) => w.Resources[name] = Brush(dark ? d : l);
        Color("WindowBrush", "#101722", "#F1F4F8");
        Color("SurfaceBrush", "#192331", "#FFFFFF");
        Color("FieldBrush", "#222F3F", "#F7F9FC");
        Color("BorderBrush", "#38485B", "#CCD5E0");
        Color("TextBrush", "#F1F5F9", "#182335");
        Color("MutedBrush", "#ACBBCD", "#526277");
        Color("HoverBrush", "#2B3C4F", "#E6EDF5");
        Color("SelectedBrush", "#244752", "#D7F1EB");
        Color("AccentBrush", "#5EE0C0", "#087E70");
        Color("AccentTextBrush", "#102820", "#FFFFFF");
        Color("DangerBrush", "#B83C48", "#B32A3C");
        w.SetResourceReference(Control.BackgroundProperty, "WindowBrush");
        w.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        w.FontFamily = new FontFamily("Segoe UI");
        w.FontSize = 14;
        w.UseLayoutRounding = true;
        w.SnapsToDevicePixels = true;
        w.Resources[SystemColors.WindowBrushKey] = w.Resources["FieldBrush"];
        w.Resources[SystemColors.WindowTextBrushKey] = w.Resources["TextBrush"];
        w.Resources[SystemColors.ControlBrushKey] = w.Resources["FieldBrush"];
        w.Resources[SystemColors.ControlTextBrushKey] = w.Resources["TextBrush"];
        if (!w.Resources.MergedDictionaries.Any(d => d.Source == ThemeUri))
            w.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = ThemeUri });
        w.Icon ??= AlarmImage();
    }
}
