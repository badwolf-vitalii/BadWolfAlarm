using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using BadWolfAlarm.Core;

namespace BadWolfAlarm;

internal sealed class TelegramService : IDisposable
{
    private readonly string _token;
    private readonly HashSet<long> _users;
    private readonly Func<Guid, Task<string>> _silence;
    private readonly Func<string, DateTimeOffset, Task<string>> _command;
    private readonly Action<string> _status;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(40) };
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<AlarmEvent> _queue = Channel.CreateUnbounded<AlarmEvent>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private readonly Dictionary<Guid, List<(long Chat, int Message)>> _messages = new();
    private readonly Task _poll;
    private readonly Task _notify;

    public TelegramService(string token, IEnumerable<long> users, Func<Guid, Task<string>> silence,
        Func<string, DateTimeOffset, Task<string>> command, Action<string> status)
    {
        _token = token; _users = users.ToHashSet(); _silence = silence; _command = command; _status = status;
        _poll = Task.Run(Poll);
        _notify = Task.Run(Notify);
    }

    public void Publish(AlarmEvent e)
    {
        if (e.Session.Alarm.Telegram) _queue.Writer.TryWrite(e);
    }

    public static bool ValidToken(string token) =>
        token.Length <= 200 && token.Split(':') is [var id, var secret] &&
        id.Length > 0 && id.All(char.IsAsciiDigit) && secret.Length > 0 &&
        secret.All(c => char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-');

    private static async Task<JsonElement> Call(HttpClient http, string token, string method, object body,
        CancellationToken ct, int timeout = 8)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(timeout));
        using var response = await http.PostAsJsonAsync("https://api.telegram.org/bot" + token + "/" + method, body, limit.Token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Telegram request failed: HTTP " + (int)response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
        if (!json.RootElement.GetProperty("ok").GetBoolean()) throw new InvalidOperationException("Telegram rejected the request.");
        return json.RootElement.GetProperty("result").Clone();
    }
    private Task<JsonElement> Api(string method, object body, int timeout = 8) =>
        Call(_http, _token, method, body, _stop.Token, timeout);

    public static async Task<string> TestAsync(string token, IEnumerable<long> users)
    {
        if (!ValidToken(token)) throw new ArgumentException("Invalid bot token format.");
        using var http = new HttpClient();
        var bot = await Call(http, token, "getMe", new { }, CancellationToken.None);
        int sent = 0, failed = 0;
        foreach (long user in users.Distinct())
        {
            try
            {
                await Call(http, token, "sendMessage", new { chat_id = user, text = "BadWolfAlarm connection test." }, CancellationToken.None);
                sent++;
            }
            catch { failed++; }
        }
        return "Connected to @" + bot.GetProperty("username").GetString() +
            ". Test messages: " + sent + " sent, " + failed + " failed.";
    }

    private async Task Poll()
    {
        long offset = 0;
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    var updates = await Api("getUpdates", new { offset, timeout = 25,
                        allowed_updates = new[] { "message", "callback_query" } }, 35);
                    _status("Telegram connected");
                    foreach (var update in updates.EnumerateArray())
                    {
                        offset = update.GetProperty("update_id").GetInt64() + 1;
                        try { await Handle(update); }
                        catch when (!_stop.IsCancellationRequested) { _status("Telegram response failed; local alarms remain active"); }
                    }
                }
                catch when (!_stop.IsCancellationRequested)
                {
                    _status("Telegram unavailable; local alarms remain active");
                    await Task.Delay(TimeSpan.FromSeconds(3), _stop.Token);
                }
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch when (_stop.IsCancellationRequested) { }
    }

    private static bool PrivateChat(JsonElement message, long user) =>
        message.TryGetProperty("chat", out var chat) &&
        chat.GetProperty("type").GetString() == "private" && chat.GetProperty("id").GetInt64() == user;

    private async Task Handle(JsonElement update)
    {
        if (update.TryGetProperty("callback_query", out var callback))
        {
            var id = callback.GetProperty("id").GetString();
            long user = callback.GetProperty("from").GetProperty("id").GetInt64();
            string answer = "Not authorized.";
            if (_users.Contains(user) && callback.TryGetProperty("message", out var message) && PrivateChat(message, user))
            {
                string data = callback.TryGetProperty("data", out var d) ? d.GetString() ?? "" : "";
                answer = data.StartsWith("mute:", StringComparison.Ordinal) &&
                    Guid.TryParseExact(data[5..], "N", out var ringToken)
                    ? await _silence(ringToken) : "Unknown action.";
            }
            await Api("answerCallbackQuery", new { callback_query_id = id, text = answer });
            return;
        }

        if (!update.TryGetProperty("message", out var msg) ||
            !msg.TryGetProperty("from", out var sender) ||
            !msg.TryGetProperty("text", out var messageText)) return;
        long from = sender.GetProperty("id").GetInt64();
        if (!PrivateChat(msg, from)) return;
        string text = messageText.GetString() ?? "";
        string command = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Split('@')[0].ToLowerInvariant() ?? "";
        if (!command.StartsWith('/')) return;
        var sentAt = DateTimeOffset.FromUnixTimeSeconds(msg.GetProperty("date").GetInt64());
        // Ignore queued old commands after connectivity loss or application restart.
        if (DateTimeOffset.UtcNow - sentAt > TimeSpan.FromMinutes(2)) return;
        string reply;
        if (command == "/start")
            reply = _users.Contains(from) ? "BadWolfAlarm connected. /alarms /next /status /stop /snooze. Remote stop temporarily silences the alarm for its configured duration. Stop on the PC to finish."
                : "Your Telegram user ID: " + from + ". Add it to BadWolfAlarm settings on your PC.";
        else if (!_users.Contains(from)) reply = "Not authorized.";
        else reply = await _command(command, sentAt);
        await Api("sendMessage", new { chat_id = from, text = reply });
    }

    private async Task Notify()
    {
        try
        {
            await foreach (var e in _queue.Reader.ReadAllAsync(_stop.Token))
            {
                var s = e.Session;
                if (e.Kind == AlarmEventKind.Ringing)
                {
                    var sent = new List<(long, int)>();
                    _messages[s.Id] = sent;
                    foreach (long user in _users)
                    {
                        try
                        {
                            var response = await Api("sendMessage", new
                            {
                                chat_id = user,
                                text = "Alarm: " + s.Alarm.Name + "\n" + (s.Alarm.OnTeamsMessage ? "New Microsoft Teams message" : s.Alarm.Time.ToString("HH:mm")) +
                                    "\nRinging. Remote silence lasts " + TelegramSilence.Describe(s.Alarm) + ". Stop on the PC to finish.",
                                reply_markup = new { inline_keyboard = new[] { new[] {
                                    new { text = "Silence for " + TelegramSilence.Describe(s.Alarm), callback_data = "mute:" + s.RingToken.ToString("N") }
                                } } }
                            });
                            sent.Add((user, response.GetProperty("message_id").GetInt32()));
                        }
                        catch when (!_stop.IsCancellationRequested) { _status("Telegram alarm message failed"); }
                    }
                }
                else if (_messages.TryGetValue(s.Id, out var messages))
                {
                    string state = e.Kind switch
                    {
                        AlarmEventKind.RemoteSilenced => "Silenced via Telegram. Rings again at " +
                            s.ResumeUtc!.Value.ToLocalTime().ToString("HH:mm:ss") + ". Stop on the PC to finish.",
                        AlarmEventKind.LocalSnoozed => "Snoozed on PC until " + s.ResumeUtc!.Value.ToLocalTime().ToString("HH:mm:ss"),
                        _ => "Stopped on PC."
                    };
                    foreach (var m in messages)
                    {
                        try
                        {
                            await Api("editMessageText", new { chat_id = m.Chat, message_id = m.Message,
                                text = "Alarm: " + s.Alarm.Name + "\n" + state,
                                reply_markup = new { inline_keyboard = Array.Empty<object>() } });
                        }
                        catch when (!_stop.IsCancellationRequested) { _status("Telegram message could not be updated"); }
                    }
                    if (e.Kind == AlarmEventKind.Stopped) _messages.Remove(s.Id);
                }
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch when (_stop.IsCancellationRequested) { }
    }
    public void Dispose()
    {
        _queue.Writer.TryComplete();
        _stop.Cancel();
        _ = Task.WhenAll(_poll, _notify).ContinueWith(_ => { _http.Dispose(); _stop.Dispose(); }, TaskScheduler.Default);
    }
}
