using System.Text.Json;

namespace BadWolfAlarm.Core;

public sealed record TeamsIncomingMessage(string ChatId, string Id, DateTimeOffset CreatedUtc);

// Store identifiers and timestamps only, not chat content. The overlap tolerates
// indexing delays. A successful scan consumes messages even during snooze.
public sealed class TeamsMessageCursor(DateTimeOffset startedUtc)
{
    private static readonly TimeSpan Overlap = TimeSpan.FromMinutes(2);
    private readonly Dictionary<(string ChatId, string Id), DateTimeOffset> _seen = new();
    private DateTimeOffset _lastScan = startedUtc;
    public DateTimeOffset Since => _lastScan - Overlap > startedUtc ? _lastScan - Overlap : startedUtc;

    public static bool IncludesChat(string? type, bool groups) =>
        type == "oneOnOne" || (groups && type == "group");

    public TeamsIncomingMessage? Read(string chatId, JsonElement message, string selfId)
    {
        if (Text(message, "messageType") != "message" ||
            (message.TryGetProperty("deletedDateTime", out var deleted) && deleted.ValueKind != JsonValueKind.Null))
            return null;
        if (!message.TryGetProperty("from", out var from) || from.ValueKind != JsonValueKind.Object ||
            !from.TryGetProperty("user", out var user) || user.ValueKind != JsonValueKind.Object)
            return null;
        var sender = Text(user, "id");
        var id = Text(message, "id");
        var created = Date(message, "createdDateTime");
        if (string.IsNullOrEmpty(sender) || string.IsNullOrEmpty(id) ||
            string.Equals(sender, selfId, StringComparison.OrdinalIgnoreCase) ||
            created is not { } time || time <= Since || _seen.ContainsKey((chatId, id)))
            return null;
        return new(chatId, id, time);
    }

    public void Complete(DateTimeOffset scanStartedUtc, IEnumerable<TeamsIncomingMessage> messages)
    {
        foreach (var message in messages) _seen[(message.ChatId, message.Id)] = message.CreatedUtc;
        if (scanStartedUtc > _lastScan) _lastScan = scanStartedUtc;
        foreach (var key in _seen.Where(x => x.Value <= Since).Select(x => x.Key).ToArray())
            _seen.Remove(key);
    }

    public static string? Text(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static DateTimeOffset? Date(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var date) ? date : null;
}
