namespace BadWolfAlarm.Core;

public sealed record ApplicationNotification(string AppId, string AppName, uint Id, DateTimeOffset CreatedUtc);

// Read metadata only. Older notifications, removals and repeated snapshots never ring.
// Keep a small overlap so a notification published during a scan can be picked up later.
public sealed class NotificationCursor(DateTimeOffset armedUtc)
{
    private readonly Dictionary<(string AppId, uint Id, DateTimeOffset Created), DateTimeOffset> _seen = new();
    private DateTimeOffset _lastScan = armedUtc;

    public IReadOnlyList<string> Observe(DateTimeOffset scanStartedUtc, IEnumerable<ApplicationNotification> snapshot)
    {
        var since = _lastScan.AddMinutes(-2);
        if (since < armedUtc) since = armedUtc;
        var apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in snapshot)
        {
            if (string.IsNullOrWhiteSpace(n.AppId) || n.CreatedUtc <= since) continue;
            var key = (n.AppId.ToUpperInvariant(), n.Id, n.CreatedUtc);
            if (_seen.TryAdd(key, n.CreatedUtc)) apps.Add(n.AppId);
        }
        foreach (var key in _seen.Where(x => x.Value <= since).Select(x => x.Key).ToArray())
            _seen.Remove(key);
        if (scanStartedUtc > _lastScan) _lastScan = scanStartedUtc;
        return apps.ToArray();
    }
}
