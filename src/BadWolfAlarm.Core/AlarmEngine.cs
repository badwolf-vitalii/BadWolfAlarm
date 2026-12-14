namespace BadWolfAlarm.Core;

public sealed record AlarmDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public bool OnTeamsMessage { get; init; }
    public string NotificationAppId { get; init; } = "";
    public string NotificationAppName { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool OnApplicationNotification => !string.IsNullOrWhiteSpace(NotificationAppId);
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEventTriggered => OnTeamsMessage || OnApplicationNotification;
    [System.Text.Json.Serialization.JsonIgnore]
    public string TriggerLabel => OnApplicationNotification
        ? (string.IsNullOrWhiteSpace(NotificationAppName) ? NotificationAppId : NotificationAppName)
        : OnTeamsMessage ? "Teams message" : Time.ToString("HH:mm");
    public string Name { get; init; } = "Alarm";
    public TimeOnly Time { get; init; } = new(7, 0);
    public DateOnly Date { get; init; } = DateOnly.FromDateTime(DateTime.Today);
    // Bit 0 = Sunday, bit 6 = Saturday. Zero = one-time.
    public int Days { get; init; }
    public bool Enabled { get; init; } = true;
    public string SoundPath { get; init; } = "";
    public string OutputDevice { get; init; } = "";
    public int Volume { get; init; } = 80;
    public bool FadeIn { get; init; } = true;
    public int SnoozeMinutes { get; init; } = 5;
    public bool Telegram { get; init; } = true;
    public int TelegramSilenceMinutes { get; init; } = TelegramSilence.DefaultMinutes;
}
// One policy shared by the scheduler, editor and Telegram messages.
public static class TelegramSilence
{
    public const int DefaultMinutes = 2;
    public const int MinMinutes = 1;
    public const int MaxMinutes = 120;

    public static bool IsValid(int minutes) => minutes >= MinMinutes && minutes <= MaxMinutes;

    public static int MinutesFor(AlarmDefinition alarm) =>
        IsValid(alarm.TelegramSilenceMinutes) ? alarm.TelegramSilenceMinutes : DefaultMinutes;

    public static string Describe(AlarmDefinition alarm)
    {
        int minutes = MinutesFor(alarm);
        return minutes + (minutes == 1 ? " minute" : " minutes");
    }
}
public sealed record ScheduledAlarm(AlarmDefinition Definition, DateTimeOffset? NextUtc);
public sealed record AlarmSession(Guid Id, AlarmDefinition Alarm, Guid RingToken,
    DateTimeOffset RingSinceUtc, DateTimeOffset? ResumeUtc)
{
    public bool IsRinging => ResumeUtc is null;
}
public enum AlarmEventKind { Ringing, RemoteSilenced, LocalSnoozed, Stopped }
public sealed record AlarmEvent(AlarmEventKind Kind, AlarmSession Session);
public sealed class AlarmState
{
    public List<ScheduledAlarm> Alarms { get; set; } = [];
    public List<AlarmSession> Sessions { get; set; } = [];
}

public static class AlarmSchedule
{
    public static DateTimeOffset? Next(AlarmDefinition alarm, DateTimeOffset after, TimeZoneInfo zone)
    {
        if (!alarm.Enabled || alarm.IsEventTriggered) return null;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(after, zone).DateTime);
        if (alarm.Days == 0)
        {
            var candidate = Resolve(alarm.Date, alarm.Time, zone);
            return candidate > after ? candidate : null;
        }
        for (int i = 0; i <= 7; i++)
        {
            var date = today.AddDays(i);
            if ((alarm.Days & (1 << (int)date.DayOfWeek)) == 0) continue;
            var candidate = Resolve(date, alarm.Time, zone);
            if (candidate > after) return candidate;
        }
        return null;
    }

    private static DateTimeOffset Resolve(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        // A nonexistent spring-forward time rings at the first valid minute.
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
        // Fall-back: ring once, at the earlier of the two instants.
        var offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}

/// <summary>Single-threaded state machine. All callers must serialize access.</summary>
public sealed class AlarmEngine(AlarmState state)
{
    public static readonly TimeSpan MissedWindow = TimeSpan.FromHours(24);
    public AlarmState State { get; } = state;

    public void Upsert(AlarmDefinition definition, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (State.Sessions.Any(s => s.Alarm.Id == definition.Id))
            throw new InvalidOperationException("Stop the active alarm first.");
        var next = AlarmSchedule.Next(definition, now, zone);
        if (definition.Enabled && !definition.IsEventTriggered && next is null)
            throw new ArgumentException("Choose a future date/time or repeat days.");
        State.Alarms.RemoveAll(a => a.Definition.Id == definition.Id);
        State.Alarms.Add(new(definition, next));
    }
    public bool Remove(Guid id)
    {
        if (State.Sessions.Any(s => s.Alarm.Id == id)) return false;
        return State.Alarms.RemoveAll(a => a.Definition.Id == id) != 0;
    }

    // Recalculate future schedules after a local time-zone change. Preserve due
    // occurrences and active snoozes, which are absolute instants.
    public bool Rebase(DateTimeOffset now, TimeZoneInfo zone)
    {
        bool changed = false;
        for (int i = 0; i < State.Alarms.Count; i++)
        {
            var a = State.Alarms[i];
            if (!a.Definition.Enabled || a.Definition.IsEventTriggered || (a.NextUtc is { } due && due <= now)) continue;
            var next = AlarmSchedule.Next(a.Definition, now, zone);
            if (a.NextUtc != next) { State.Alarms[i] = a with { NextUtc = next }; changed = true; }
        }
        return changed;
    }

    public IReadOnlyList<AlarmEvent> Tick(DateTimeOffset now, TimeZoneInfo zone, out bool changed)
    {
        var events = new List<AlarmEvent>();
        changed = false;
        for (int i = 0; i < State.Sessions.Count; i++)
        {
            var s = State.Sessions[i];
            if (s.ResumeUtc is not { } resume || resume > now) continue;
            s = s with { ResumeUtc = null, RingSinceUtc = now, RingToken = Guid.NewGuid() };
            State.Sessions[i] = s;
            events.Add(new(AlarmEventKind.Ringing, s));
            changed = true;
        }
        for (int i = 0; i < State.Alarms.Count; i++)
        {
            var item = State.Alarms[i];
            if (!item.Definition.Enabled || item.Definition.IsEventTriggered || item.NextUtc is not { } due || due > now) continue;
            var alarm = item.Definition;
            // Do not start a second session for the same alarm while it awaits confirmation.
            if (now - due <= MissedWindow && !State.Sessions.Any(s => s.Alarm.Id == alarm.Id))
            {
                var s = new AlarmSession(Guid.NewGuid(), alarm, Guid.NewGuid(), now, null);
                State.Sessions.Add(s);
                events.Add(new(AlarmEventKind.Ringing, s));
            }
            var next = AlarmSchedule.Next(alarm, now, zone);
            State.Alarms[i] = new(alarm with { Enabled = next is not null }, next);
            changed = true;
        }
        return events;
    }

    // Event-triggered alarms remain enabled after Stop and never interrupt snooze.
    public IReadOnlyList<AlarmEvent> TriggerTeamsMessage(DateTimeOffset now) =>
        TriggerEvent(now, a => a.OnTeamsMessage && !a.OnApplicationNotification);

    public IReadOnlyList<AlarmEvent> TriggerApplicationNotification(string appId, DateTimeOffset now) =>
        TriggerEvent(now, a => a.OnApplicationNotification &&
            string.Equals(a.NotificationAppId, appId, StringComparison.OrdinalIgnoreCase));

    private IReadOnlyList<AlarmEvent> TriggerEvent(DateTimeOffset now, Func<AlarmDefinition, bool> matches)
    {
        var events = new List<AlarmEvent>();
        foreach (var item in State.Alarms)
        {
            var alarm = item.Definition;
            if (!alarm.Enabled || !matches(alarm) || State.Sessions.Any(s => s.Alarm.Id == alarm.Id))
                continue;
            var session = new AlarmSession(Guid.NewGuid(), alarm, Guid.NewGuid(), now, null);
            State.Sessions.Add(session);
            events.Add(new(AlarmEventKind.Ringing, session));
        }
        return events;
    }

    public IReadOnlyList<AlarmEvent> RestoreRinging(DateTimeOffset now)
    {
        var events = new List<AlarmEvent>();
        for (int i = 0; i < State.Sessions.Count; i++)
        {
            var s = State.Sessions[i];
            if (!s.IsRinging) continue;
            s = s with { RingSinceUtc = now, RingToken = Guid.NewGuid() };
            State.Sessions[i] = s;
            events.Add(new(AlarmEventKind.Ringing, s));
        }
        return events;
    }

    // The token is valid only for the current ringing cycle. Remote actions
    // can never complete a session or extend a snooze already in progress.
    public AlarmEvent? SilenceFromTelegram(Guid ringToken, DateTimeOffset now)
    {
        int i = State.Sessions.FindIndex(s => s.IsRinging && s.Alarm.Telegram && s.RingToken == ringToken);
        if (i < 0) return null;
        var s = State.Sessions[i];
        s = s with { ResumeUtc = now.AddMinutes(TelegramSilence.MinutesFor(s.Alarm)) };
        State.Sessions[i] = s;
        return new(AlarmEventKind.RemoteSilenced, s);
    }
    public AlarmEvent? SnoozeLocally(Guid id, DateTimeOffset now)
    {
        int i = State.Sessions.FindIndex(s => s.Id == id && s.IsRinging);
        if (i < 0) return null;
        var s = State.Sessions[i];
        s = s with { ResumeUtc = now.AddMinutes(Math.Clamp(s.Alarm.SnoozeMinutes, 1, 120)) };
        State.Sessions[i] = s;
        return new(AlarmEventKind.LocalSnoozed, s);
    }
    public AlarmEvent? StopLocally(Guid id)
    {
        int i = State.Sessions.FindIndex(s => s.Id == id);
        if (i < 0) return null;
        var s = State.Sessions[i];
        State.Sessions.RemoveAt(i);
        return new(AlarmEventKind.Stopped, s);
    }
    public DateTimeOffset? NextWakeUtc => State.Alarms.Where(a => a.Definition.Enabled && !a.Definition.IsEventTriggered)
        .Select(a => a.NextUtc).Concat(State.Sessions.Select(s => s.ResumeUtc)).Min();
}
