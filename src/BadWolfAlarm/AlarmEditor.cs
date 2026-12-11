using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BadWolfAlarm.Core;

namespace BadWolfAlarm;

internal sealed class AlarmEditor : Window
{
    public AlarmDefinition? Result { get; private set; }
    public AlarmEditor(AlarmDefinition? original)
    {
        var a = original ?? new AlarmDefinition { Date = DateOnly.FromDateTime(DateTime.Now.AddMinutes(2)), Time = TimeOnly.FromDateTime(DateTime.Now.AddMinutes(2)) };
        Title = original is null ? "Add alarm" : "Edit alarm";
        Width = 520; Height = 700; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var p = new StackPanel { Margin = new Thickness(18) };
        Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        void Add(string label, UIElement field) { p.Children.Add(Ui.Label(label)); p.Children.Add(field); }
        var name = Ui.Field(a.Name); Add("Name", name);
        var time = Ui.Field(a.Time.ToString("HH:mm")); Add("Time (24-hour HH:mm)", time);
        var date = new DatePicker { SelectedDate = a.Date.ToDateTime(TimeOnly.MinValue) }; Add("Date (one-time alarm)", date);
        var days = new WrapPanel();
        var dayChecks = new CheckBox[7];
        foreach (int i in new[] { 1,2,3,4,5,6,0 })
        {
            dayChecks[i] = new CheckBox { Content = ((DayOfWeek)i).ToString()[..3], IsChecked = (a.Days & (1 << i)) != 0, Margin = new Thickness(4) };
            days.Children.Add(dayChecks[i]);
        }
        Add("Repeat days (none = one-time)", days);
        var sound = Ui.Field(a.SoundPath);
        var soundRow = new DockPanel();
        var browse = Ui.Button("Browse", () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Audio files|*.wav;*.mp3;*.wma;*.aiff;*.aac;*.m4a|All files|*.*" };
            if (dlg.ShowDialog(this) == true) sound.Text = dlg.FileName;
        });
        DockPanel.SetDock(browse, Dock.Right); soundRow.Children.Add(browse); soundRow.Children.Add(sound);
        Add("Sound file (empty = built-in tone)", soundRow);
        var devices = new ComboBox { IsEditable = true, ItemsSource = AlarmAudio.Devices(), Text = a.OutputDevice, MinHeight = 32 };
        Add("Audio output (empty = Windows default)", devices);
        var volume = new Slider { Minimum = 0, Maximum = 100, Value = a.Volume, IsSnapToTickEnabled = true, TickFrequency = 1 };
        var volLabel = Ui.Label("Volume: " + a.Volume + "%");
        p.Children.Add(volLabel); p.Children.Add(volume);
        volume.ValueChanged += (_, _) => volLabel.Text = "Volume: " + (int)volume.Value + "%";
        var fade = new CheckBox { Content = "Gradually increase volume over 20 seconds", IsChecked = a.FadeIn, Margin = new Thickness(0,8,0,0) };
        p.Children.Add(fade);
        var snooze = Ui.Field(a.SnoozeMinutes.ToString(CultureInfo.InvariantCulture)); Add("Local snooze (minutes)", snooze);
        var telegram = new CheckBox { Content = "Send Telegram notifications", IsChecked = a.Telegram, Margin = new Thickness(0,10,0,0) };
        p.Children.Add(telegram);
        var enabled = new CheckBox { Content = "Enabled", IsChecked = a.Enabled, Margin = new Thickness(0,10,0,0) };
        p.Children.Add(enabled);
        var actions = new WrapPanel { Margin = new Thickness(0,12,0,0) };
        actions.Children.Add(Ui.Button("Save", () =>
        {
            if (!TimeOnly.TryParseExact(time.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ||
                !int.TryParse(snooze.Text, out int m) || m < 1 || m > 120 || date.SelectedDate is null || string.IsNullOrWhiteSpace(name.Text))
            { MessageBox.Show(this, "Enter a name, valid date/time (HH:mm), and snooze between 1 and 120 minutes."); return; }
            int mask = Enumerable.Range(0,7).Where(i => dayChecks[i].IsChecked == true).Sum(i => 1 << i);
            var result = a with { Name = name.Text.Trim(), Time = t, Date = DateOnly.FromDateTime(date.SelectedDate.Value), Days = mask,
                SoundPath = sound.Text.Trim(), OutputDevice = devices.Text.Trim(), Volume = (int)volume.Value, FadeIn = fade.IsChecked == true,
                SnoozeMinutes = m, Telegram = telegram.IsChecked == true, Enabled = enabled.IsChecked == true };
            if (result.Enabled && AlarmSchedule.Next(result, DateTimeOffset.UtcNow, TimeZoneInfo.Local) is null)
            { MessageBox.Show(this, "Select a future time."); return; }
            Result = result; DialogResult = true;
        }));
        actions.Children.Add(Ui.Button("Cancel", () => DialogResult = false));
        p.Children.Add(actions);
        Loaded += (_, _) => name.Focus();
    }
}
