using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BadWolfAlarm.Core;

namespace BadWolfAlarm;

internal sealed class AlarmEditor : Window
{
    private sealed record AudioDeviceChoice(string Label, string Value);
    public AlarmDefinition? Result { get; private set; }

    public AlarmEditor(AlarmDefinition? original)
    {
        var a = original ?? new AlarmDefinition { Date = DateOnly.FromDateTime(DateTime.Now.AddMinutes(2)), Time = TimeOnly.FromDateTime(DateTime.Now.AddMinutes(2)) };
        Title = original is null ? "Add alarm" : "Edit alarm";
        Width = 600; Height = 780; MinWidth = 480; MinHeight = 440;
        MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Ui.CancelOnEscape(this);
        var root = new DockPanel { Margin = new Thickness(20) };
        Content = root;

        var header = new StackPanel { Margin = new Thickness(0,0,0,10) };
        header.Children.Add(Ui.Heading(Title, 26));
        header.Children.Add(Ui.Label("Choose when the alarm rings and how it sounds."));
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,10,0,0) };
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var p = new StackPanel { Margin = new Thickness(0,0,6,0) };
        root.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });

        void Add(Panel section, string label, UIElement field)
        {
            section.Children.Add(Ui.Label(label));
            section.Children.Add(field);
        }
        var schedule = Ui.Section(p, "Trigger");
        var name = Ui.Field(a.Name); Add(schedule, "Name", name);
        var teams = new CheckBox { Name = "OnTeamsMessage", Content = "Microsoft Teams message (Graph API)", IsChecked = a.OnTeamsMessage && !a.OnApplicationNotification, Margin = new Thickness(0,8,0,8) };
        schedule.Children.Add(teams);
        var teamsHelp = Ui.Label("Connect your work or school account in Settings (F10). This alarm stays enabled after Stop.");
        schedule.Children.Add(teamsHelp);
        var appTrigger = new CheckBox { Name = "OnApplicationNotification", Content = "Application notification (Windows)", IsChecked = a.OnApplicationNotification, Margin = new Thickness(0,8,0,8) };
        schedule.Children.Add(appTrigger);
        var appId = a.NotificationAppId;
        var appName = a.NotificationAppName;
        var appSelection = new StackPanel();
        var appLabel = Ui.Label(string.IsNullOrWhiteSpace(appId) ? "No application selected." :
            (string.IsNullOrWhiteSpace(appName) ? appId : appName));
        appLabel.Name = "NotificationApplication";
        appSelection.Children.Add(appLabel);
        appSelection.Children.Add(Ui.Button("Choose application…", () =>
        {
            var picker = new NotificationAppPicker(appId, appName) { Owner = this };
            Ui.Theme(picker, Resources["WindowBrush"] is System.Windows.Media.SolidColorBrush brush && brush.Color.R < 100);
            if (picker.ShowDialog() != true || picker.Result is not { } choice) return;
            appId = choice.Id; appName = choice.Name; appLabel.Text = appName;
        }));
        appSelection.Children.Add(Ui.Label("Select the source of a Windows notification. No Microsoft account or chat access is required. Any notification from that source can ring the alarm."));
        schedule.Children.Add(appSelection);
        var time = Ui.Field(a.Time.ToString("HH:mm")); time.FontSize = 26; time.FontWeight = FontWeights.SemiBold;
        var date = new DatePicker { SelectedDate = a.Date.ToDateTime(TimeOnly.MinValue), VerticalAlignment = VerticalAlignment.Center };
        var when = new Grid();
        when.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        when.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        when.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var timeCol = new StackPanel(); Add(timeCol, "Time (HH:mm)", time); when.Children.Add(timeCol);
        var dateCol = new StackPanel(); Add(dateCol, "Date (one-time)", date); Grid.SetColumn(dateCol,2); when.Children.Add(dateCol);
        schedule.Children.Add(when);
        var days = new WrapPanel();
        var dayChecks = new CheckBox[7];
        foreach (int i in new[] { 1,2,3,4,5,6,0 })
        {
            dayChecks[i] = new CheckBox { Content = ((DayOfWeek)i).ToString()[..3], IsChecked = (a.Days & (1 << i)) != 0, Margin = new Thickness(0,6,12,6) };
            days.Children.Add(dayChecks[i]);
        }
        var repeat = new StackPanel();
        Add(repeat, "Repeat days (none = one-time)", days);
        schedule.Children.Add(repeat);
        void UpdateTrigger()
        {
            bool isTeams = teams.IsChecked == true;
            bool isApp = appTrigger.IsChecked == true;
            when.Visibility = repeat.Visibility = isTeams || isApp ? Visibility.Collapsed : Visibility.Visible;
            teamsHelp.Visibility = isTeams ? Visibility.Visible : Visibility.Collapsed;
            appSelection.Visibility = isApp ? Visibility.Visible : Visibility.Collapsed;
        }
        teams.Checked += (_, _) => { appTrigger.IsChecked = false; UpdateTrigger(); };
        teams.Unchecked += (_, _) => UpdateTrigger();
        appTrigger.Checked += (_, _) => { teams.IsChecked = false; UpdateTrigger(); };
        appTrigger.Unchecked += (_, _) => UpdateTrigger();
        UpdateTrigger();
        var enabled = new CheckBox { Content = "Alarm enabled", IsChecked = a.Enabled, Margin = new Thickness(0,10,0,0) };
        schedule.Children.Add(enabled);

        var audio = Ui.Section(p, "Sound & playback");
        var sound = Ui.Field(a.SoundPath);
        var soundRow = new DockPanel { LastChildFill = true };
        var browse = Ui.Button("Browse…", () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Audio files|*.wav;*.mp3;*.wma;*.aiff;*.aac;*.m4a|All files|*.*" };
            if (dlg.ShowDialog(this) == true) sound.Text = dlg.FileName;
        });
        DockPanel.SetDock(browse, Dock.Right); soundRow.Children.Add(browse); soundRow.Children.Add(sound);
        Add(audio, "Sound file (empty = built-in tone)", soundRow);
        var choices = AlarmAudio.Devices().Where(x => !string.IsNullOrEmpty(x))
            .Select(x => new AudioDeviceChoice(x, x)).Prepend(new AudioDeviceChoice("Windows default", "")).ToList();
        if (!choices.Any(x => x.Value == a.OutputDevice))
            choices.Add(new AudioDeviceChoice(a.OutputDevice + " (unavailable)", a.OutputDevice));
        var devices = new ComboBox
        {
            IsEditable = false, ItemsSource = choices, DisplayMemberPath = nameof(AudioDeviceChoice.Label),
            SelectedValuePath = nameof(AudioDeviceChoice.Value), SelectedValue = a.OutputDevice
        };
        Add(audio, "Audio output", devices);
        var volume = new Slider { Minimum = 0, Maximum = 100, Value = a.Volume, IsSnapToTickEnabled = true, TickFrequency = 1 };
        var volLabel = Ui.Label("Volume: " + a.Volume + "%");
        audio.Children.Add(volLabel); audio.Children.Add(volume);
        volume.ValueChanged += (_, _) => volLabel.Text = "Volume: " + (int)volume.Value + "%";
        var fade = new CheckBox { Content = "Gradually increase volume over 20 seconds", IsChecked = a.FadeIn, Margin = new Thickness(0,8,0,0) };
        audio.Children.Add(fade);

        var behavior = Ui.Section(p, "Alarm behavior");
        var snooze = Ui.Field(a.SnoozeMinutes.ToString(CultureInfo.InvariantCulture)); Add(behavior, "Local snooze (minutes)", snooze);
        var telegram = new CheckBox { Content = "Send Telegram notifications", IsChecked = a.Telegram, Margin = new Thickness(0,10,0,0) };
        behavior.Children.Add(telegram);
        var telegramSilence = Ui.Field(TelegramSilence.MinutesFor(a).ToString(CultureInfo.InvariantCulture));
        telegramSilence.Name = "TelegramSilenceMinutes";
        Add(behavior, "Telegram silence (minutes)", telegramSilence);
        behavior.Children.Add(Ui.Label("Default: 2 minutes. Stop on the PC to finish the alarm."));

        actions.Children.Add(Ui.Button("Cancel (Esc)", () => DialogResult = false));
        var save = Ui.Button("Save alarm", () =>
        {
            bool onApp = appTrigger.IsChecked == true;
            bool onTeams = teams.IsChecked == true && !onApp;
            bool eventTriggered = onTeams || onApp;
            if (onApp && string.IsNullOrWhiteSpace(appId))
            { MessageBox.Show(this, "Choose a Windows notification application first."); return; }
            var t = a.Time;
            if ((!eventTriggered && (!TimeOnly.TryParseExact(time.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || date.SelectedDate is null)) ||
                !int.TryParse(snooze.Text, out int m) || m < 1 || m > 120 || string.IsNullOrWhiteSpace(name.Text))
            { MessageBox.Show(this, "Enter a name, valid date/time for a scheduled alarm, and snooze between 1 and 120 minutes."); return; }
            if (!int.TryParse(telegramSilence.Text, out int remoteMinutes) || !TelegramSilence.IsValid(remoteMinutes))
            {
                MessageBox.Show(this, $"Enter a Telegram silence between {TelegramSilence.MinMinutes} and {TelegramSilence.MaxMinutes} minutes.");
                telegramSilence.Focus(); telegramSilence.SelectAll(); return;
            }
            int mask = Enumerable.Range(0,7).Where(i => dayChecks[i].IsChecked == true).Sum(i => 1 << i);
            var result = a with { Name = name.Text.Trim(), OnTeamsMessage = onTeams, NotificationAppId = onApp ? appId : "", NotificationAppName = onApp ? appName : "",
                Time = t, Date = eventTriggered ? a.Date : DateOnly.FromDateTime(date.SelectedDate!.Value), Days = mask,
                SoundPath = sound.Text.Trim(), OutputDevice = devices.SelectedValue as string ?? "", Volume = (int)volume.Value, FadeIn = fade.IsChecked == true,
                SnoozeMinutes = m, Telegram = telegram.IsChecked == true, TelegramSilenceMinutes = remoteMinutes, Enabled = enabled.IsChecked == true };
            if (result.Enabled && !result.IsEventTriggered && AlarmSchedule.Next(result, DateTimeOffset.UtcNow, TimeZoneInfo.Local) is null)
            { MessageBox.Show(this, "Select a future time."); return; }
            Result = result; DialogResult = true;
        }, "PrimaryButton");
        save.IsDefault = true; actions.Children.Add(save);
        Loaded += (_, _) => name.Focus();
    }
}
