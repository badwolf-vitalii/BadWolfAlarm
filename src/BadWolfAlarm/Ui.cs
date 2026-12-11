using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BadWolfAlarm;

internal static class Ui
{
    public static Button Button(string text, Action action)
    {
        var b = new Button { Content = text, Padding = new Thickness(14,7,14,7), Margin = new Thickness(3), MinHeight = 33 };
        b.Click += (_, _) => action(); return b;
    }
    public static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0,8,0,4), TextWrapping = TextWrapping.Wrap };
    public static TextBox Field(string text) => new() { Text = text, Padding = new Thickness(6), MinHeight = 30 };
    public static string Days(Core.AlarmDefinition a) => a.Days == 0 ? a.Date.ToString("yyyy-MM-dd") :
        a.Days == 127 ? "Every day" : string.Join(" ", Enumerable.Range(0,7).Where(i => (a.Days & (1 << i)) != 0)
            .Select(i => ((DayOfWeek)i).ToString()[..3]));
    private static SolidColorBrush Brush(string value) => (SolidColorBrush)new BrushConverter().ConvertFromString(value)!;
    public static void Theme(Window w, bool dark)
    {
        var fg = Brush(dark ? "#E9EDF3" : "#182335");
        var bg = Brush(dark ? "#171C25" : "#F2F5FA");
        var input = Brush(dark ? "#293240" : "#FFFFFF");
        var border = Brush(dark ? "#465366" : "#B9C4D3");
        w.Background = bg; w.Foreground = fg;
        foreach (var type in new[] { typeof(Button), typeof(TextBox), typeof(PasswordBox), typeof(ListBox), typeof(ComboBox), typeof(CheckBox), typeof(DatePicker), typeof(Slider) })
        {
            var style = new Style(type);
            style.Setters.Add(new Setter(Control.ForegroundProperty, fg));
            if (type != typeof(CheckBox) && type != typeof(Slider))
            {
                style.Setters.Add(new Setter(Control.BackgroundProperty, input));
                style.Setters.Add(new Setter(Control.BorderBrushProperty, border));
            }
            w.Resources[type] = style;
        }
        w.Resources[SystemColors.WindowBrushKey] = input;
        w.Resources[SystemColors.WindowTextBrushKey] = fg;
        w.Resources[SystemColors.ControlBrushKey] = input;
        w.Resources[SystemColors.ControlTextBrushKey] = fg;
    }
}
