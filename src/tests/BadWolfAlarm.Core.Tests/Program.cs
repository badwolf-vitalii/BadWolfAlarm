using BadWolfAlarm.Core;
using System.Text.Json;

var zone = TimeZoneInfo.Utc;
var start = new DateTimeOffset(2026, 12, 11, 6, 59, 0, TimeSpan.Zero);
var alarm = new AlarmDefinition { Name = "Wake up", Date = new(2026, 12, 11), Time = new(7, 0) };
var engine = new AlarmEngine(new());
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS: " + message);
}
var due = start.AddMinutes(1);
engine.Upsert(alarm, start, zone);
Check(engine.NextWakeUtc == due, "next scheduled instant");
Check(engine.Tick(start, zone, out _).Count == 0, "does not ring early");
var first = engine.Tick(due, zone, out var changed).Single().Session;
Check(changed && first.IsRinging, "rings at scheduled time");
Check(!engine.State.Alarms.Single().Definition.Enabled, "one-time schedule consumed");
Check(engine.SilenceFromTelegram(Guid.NewGuid(), due) is null, "unknown callback rejected");
var remote = engine.SilenceFromTelegram(first.RingToken, due)!.Session;
Check(remote.ResumeUtc == due.AddMinutes(2) && !remote.IsRinging, "Telegram silences for exactly two minutes");
Check(engine.SilenceFromTelegram(first.RingToken, due.AddSeconds(30)) is null, "duplicate cannot extend silence");
Check(engine.Tick(due.AddSeconds(119), zone, out _).Count == 0, "not before two minutes");
var second = engine.Tick(due.AddMinutes(2), zone, out _).Single().Session;
Check(second.IsRinging && second.Id == first.Id && second.RingToken != first.RingToken, "rings again with new callback");
Check(engine.SilenceFromTelegram(first.RingToken, due.AddMinutes(2)) is null, "old callback rejected");
engine.SilenceFromTelegram(second.RingToken, due.AddMinutes(2));
var persisted = JsonSerializer.Deserialize<AlarmState>(JsonSerializer.Serialize(engine.State))!;
engine = new AlarmEngine(persisted);
Check(engine.Tick(due.AddMinutes(3), zone, out _).Count == 0, "silence survives restart");
var third = engine.Tick(due.AddMinutes(4), zone, out _).Single().Session;
Check(third.IsRinging, "second remote silence also repeats");
engine.SilenceFromTelegram(third.RingToken, due.AddMinutes(4));
Check(engine.StopLocally(third.Id) is not null, "local stop while muted");
Check(engine.Tick(due.AddMinutes(10), zone, out _).Count == 0 && engine.State.Sessions.Count == 0, "local stop cancels repeat");

var daily = alarm with { Id = Guid.NewGuid(), Days = 127 };
engine.Upsert(daily, start, zone);
var a = engine.Tick(due, zone, out _).Single().Session;
Check(engine.State.Alarms.Single(x => x.Definition.Id == daily.Id).NextUtc == due.AddDays(1), "daily schedule advances");
Check(engine.SnoozeLocally(a.Id, due)!.Session.ResumeUtc == due.AddMinutes(5), "local snooze is independent");
a = engine.Tick(due.AddMinutes(5), zone, out _).Single().Session;
var restored = engine.RestoreRinging(due.AddMinutes(6)).Single().Session;
Check(restored.Id == a.Id && restored.RingToken != a.RingToken, "restart rotates live callback");
engine.StopLocally(restored.Id);
Check(engine.NextWakeUtc == due.AddDays(1), "local stop preserves recurring schedule");
var missed = new AlarmEngine(new());
missed.Upsert(alarm, start, zone);
Check(missed.Tick(due.AddHours(2), zone, out _).Count == 1, "recent missed alarm recovered");
var expired = new AlarmEngine(new());
expired.Upsert(alarm, start, zone);
Check(expired.Tick(due.AddHours(25), zone, out _).Count == 0 && expired.NextWakeUtc is null, "expired one-time alarm consumed");

var isolated = new AlarmEngine(new());
isolated.Upsert(alarm, start, zone);
isolated.Upsert(alarm with { Id = Guid.NewGuid(), Telegram = false }, start, zone);
var pair = isolated.Tick(due, zone, out _).Select(e => e.Session).ToArray();
Check(pair.Length == 2, "simultaneous alarms are independent");
var off = pair.Single(s => !s.Alarm.Telegram);
Check(isolated.SilenceFromTelegram(off.RingToken, due) is null, "Telegram-disabled alarm cannot be muted");
isolated.SilenceFromTelegram(pair.Single(s => s.Alarm.Telegram).RingToken, due);
Check(isolated.State.Sessions.Single(s => s.Id == off.Id).IsRinging, "remote mute does not stop another alarm");

var rome = TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome");
var spring = alarm with { Date = new(2026, 3, 29), Time = new(2, 30) };
Check(AlarmSchedule.Next(spring, new DateTimeOffset(2026, 3, 28, 0, 0, 0, TimeSpan.Zero), rome) ==
    new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), "spring-forward resolves to first valid minute");
var fall = alarm with { Date = new(2026, 10, 25), Time = new(2, 30) };
Check(AlarmSchedule.Next(fall, new DateTimeOffset(2026, 10, 24, 0, 0, 0, TimeSpan.Zero), rome) ==
    new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), "fall-back rings at earlier instant");
// Compatibility with JSON written before the remote duration was configurable.
var legacy = JsonSerializer.Deserialize<AlarmDefinition>("{}")!;
Check(legacy.TelegramSilenceMinutes == 2, "legacy JSON gets two-minute default");
Check(alarm.TelegramSilenceMinutes == 2, "new alarm gets two-minute default");
Check(TelegramSilence.Describe(alarm with { TelegramSilenceMinutes = 1 }) == "1 minute", "singular Telegram label");
Check(TelegramSilence.Describe(alarm with { TelegramSilenceMinutes = 7 }) == "7 minutes", "custom Telegram label");
Check(TelegramSilence.IsValid(1) && TelegramSilence.IsValid(120) && !TelegramSilence.IsValid(0) && !TelegramSilence.IsValid(121),
    "duration limits");
Check(TelegramSilence.MinutesFor(alarm with { TelegramSilenceMinutes = 0 }) == 2, "invalid persisted duration falls back safely");

var custom = new AlarmEngine(new());
custom.Upsert(alarm with { TelegramSilenceMinutes = 7, SnoozeMinutes = 3 }, start, zone);
var customFirst = custom.Tick(due, zone, out _).Single().Session;
var customMuted = custom.SilenceFromTelegram(customFirst.RingToken, due)!.Session;
Check(customMuted.ResumeUtc == due.AddMinutes(7), "custom remote silence lasts seven minutes");
Check(custom.SilenceFromTelegram(customFirst.RingToken, due.AddMinutes(1)) is null, "duplicate cannot extend custom duration");
custom = new AlarmEngine(JsonSerializer.Deserialize<AlarmState>(JsonSerializer.Serialize(custom.State))!);
Check(custom.State.Sessions.Single().Alarm.TelegramSilenceMinutes == 7, "custom duration persists across restart");
Check(custom.Tick(due.AddMinutes(7).AddSeconds(-1), zone, out _).Count == 0, "custom remote silence does not end early");
var customSecond = custom.Tick(due.AddMinutes(7), zone, out _).Single().Session;
Check(customSecond.Id == customFirst.Id && customSecond.RingToken != customFirst.RingToken, "custom remote silence re-rings");
Check(custom.SilenceFromTelegram(customFirst.RingToken, due.AddMinutes(7)) is null, "old custom callback rejected");
Check(custom.SnoozeLocally(customSecond.Id, due.AddMinutes(7))!.Session.ResumeUtc == due.AddMinutes(10),
    "local snooze remains three minutes independently");
var customThird = custom.Tick(due.AddMinutes(10), zone, out _).Single().Session;
Check(custom.SilenceFromTelegram(customThird.RingToken, due.AddMinutes(10))!.Session.ResumeUtc == due.AddMinutes(17),
    "subsequent remote silence keeps custom duration");
Check(custom.StopLocally(customThird.Id) is not null && custom.Tick(due.AddMinutes(17), zone, out _).Count == 0,
    "local stop cancels custom remote repeat");

var independent = new AlarmEngine(new());
independent.Upsert(alarm with { TelegramSilenceMinutes = 1 }, start, zone);
independent.Upsert(alarm with { Id = Guid.NewGuid(), TelegramSilenceMinutes = 9 }, start, zone);
foreach (var ev in independent.Tick(due, zone, out _))
    Check(independent.SilenceFromTelegram(ev.Session.RingToken, due)!.Session.ResumeUtc ==
        due.AddMinutes(ev.Session.Alarm.TelegramSilenceMinutes), "each simultaneous alarm uses its own duration");
Console.WriteLine("All scheduler checks passed.");
