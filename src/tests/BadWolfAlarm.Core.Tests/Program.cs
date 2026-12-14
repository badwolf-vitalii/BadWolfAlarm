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
var teamAlarm = alarm with { Id = Guid.NewGuid(), OnTeamsMessage = true };
var teamsEngine = new AlarmEngine(new());
teamsEngine.Upsert(teamAlarm, start, zone);
Check(!legacy.OnTeamsMessage && AlarmSchedule.Next(teamAlarm, start, zone) is null && teamsEngine.NextWakeUtc is null,
    "Teams alarm is opt-in and has no timed schedule");
Check(teamsEngine.Tick(due, zone, out _).Count == 0, "Teams alarm does not ring on its old scheduled time");
var teamSession = teamsEngine.TriggerTeamsMessage(due).Single().Session;
Check(teamsEngine.TriggerTeamsMessage(due).Count == 0, "new message cannot duplicate active session");
teamsEngine.SilenceFromTelegram(teamSession.RingToken, due);
Check(teamsEngine.TriggerTeamsMessage(due.AddSeconds(1)).Count == 0, "new message cannot cancel remote silence");
teamsEngine = new AlarmEngine(JsonSerializer.Deserialize<AlarmState>(JsonSerializer.Serialize(teamsEngine.State))!);
var teamResume = teamsEngine.Tick(due.AddMinutes(2), zone, out _).Single().Session;
Check(teamResume.Id == teamSession.Id && teamResume.Alarm.OnTeamsMessage, "Teams alarm snooze persists and repeats");
teamsEngine.StopLocally(teamResume.Id);
Check(teamsEngine.State.Alarms.Single().Definition.Enabled &&
    teamsEngine.TriggerTeamsMessage(due.AddMinutes(3)).Count == 1, "local Stop rearms Teams alarm for the next new message");
teamsEngine.StopLocally(teamsEngine.State.Sessions.Single().Id);
teamsEngine.Upsert(teamAlarm with { Enabled = false }, due, zone);
Check(teamsEngine.TriggerTeamsMessage(due).Count == 0, "disabled Teams alarm never rings");

var cursor = new TeamsMessageCursor(start);
JsonElement Message(string sender, DateTimeOffset at, string id = "1", string type = "message", bool deleted = false) =>
    JsonSerializer.SerializeToElement(new { id, messageType = type, createdDateTime = at,
        deletedDateTime = deleted ? (DateTimeOffset?)at : null, from = new { user = new { id = sender } } });
Check(TeamsMessageCursor.IncludesChat("oneOnOne", false) && !TeamsMessageCursor.IncludesChat("group", false) &&
    TeamsMessageCursor.IncludesChat("group", true) && !TeamsMessageCursor.IncludesChat("meeting", true), "chat scope");
Check(cursor.Read("chat", Message("self", due), "self") is null &&
    cursor.Read("chat", Message("other", start), "self") is null &&
    cursor.Read("chat", Message("other", due, type: "systemEventMessage"), "self") is null &&
    cursor.Read("chat", Message("other", due, deleted: true), "self") is null,
    "self, historical, system and deleted messages ignored");
var incoming = cursor.Read("chat", Message("other", due), "self")!;
Check(incoming.Id == "1", "new incoming message accepted");
cursor.Complete(due, [incoming]);
Check(cursor.Read("chat", Message("other", due), "self") is null &&
    cursor.Read("different-chat", Message("other", due), "self") is not null,
    "message IDs deduplicated per chat");
cursor.Complete(due.AddMinutes(1), []);
Check(cursor.Read("chat", Message("other", due.AddSeconds(2), "2"), "self") is not null,
    "overlap catches late-arriving messages");
var notificationAlarm = alarm with { Id = Guid.NewGuid(), NotificationAppId = "MSTeams!App", NotificationAppName = "Microsoft Teams" };
var notificationEngine = new AlarmEngine(new());
notificationEngine.Upsert(notificationAlarm, start, zone);
notificationEngine.Upsert(teamAlarm, start, zone);
Check(notificationAlarm.IsEventTriggered && notificationAlarm.TriggerLabel == "Microsoft Teams" && notificationEngine.NextWakeUtc is null,
    "application trigger has no scheduled time");
Check(notificationEngine.TriggerApplicationNotification("different-app", due).Count == 0,
    "notifications match exact application identity");
var notifSession = notificationEngine.TriggerApplicationNotification("msteams!app", due).Single().Session;
Check(notifSession.Alarm.Id == notificationAlarm.Id, "only matching notification alarm rings");
notificationEngine.SnoozeLocally(notifSession.Id, due);
Check(notificationEngine.TriggerApplicationNotification("MSTeams!App", due).Count == 0,
    "notifications do not interrupt snooze");
notificationEngine.StopLocally(notifSession.Id);
Check(notificationEngine.TriggerApplicationNotification("MSTeams!App", due.AddMinutes(1)).Count == 1,
    "Stop rearms notification alarm");
Check(notificationEngine.TriggerTeamsMessage(due).Single().Session.Alarm.Id == teamAlarm.Id,
    "Graph and Windows notification triggers are independent");
var restoredNotification = JsonSerializer.Deserialize<AlarmDefinition>(JsonSerializer.Serialize(notificationAlarm))!;
Check(restoredNotification.NotificationAppId == notificationAlarm.NotificationAppId && restoredNotification.OnApplicationNotification,
    "application identity survives serialization");
Check(!legacy.IsEventTriggered, "legacy scheduled alarms unchanged");

var notificationCursor = new NotificationCursor(start);
var oldNotification = new ApplicationNotification("MSTeams!App", "Microsoft Teams", 1, start.AddSeconds(-1));
var newNotification = oldNotification with { Id = 2, CreatedUtc = due };
var otherNotification = newNotification with { AppId = "Discord", Id = 2 };
Check(notificationCursor.Observe(due, [oldNotification, newNotification, otherNotification, newNotification]).Count == 2,
    "only newly observed applications are emitted");
Check(notificationCursor.Observe(due.AddSeconds(1), [oldNotification, newNotification]).Count == 0,
    "repeated snapshots and dismissals do not trigger");
Check(notificationCursor.Observe(due.AddSeconds(2), [newNotification with { CreatedUtc = due.AddSeconds(2) }]).Count == 1,
    "reused notification ID with new creation time is detected");
Console.WriteLine("All scheduler checks passed.");
