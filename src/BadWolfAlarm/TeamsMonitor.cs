using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BadWolfAlarm.Core;
using Microsoft.Identity.Client;

namespace BadWolfAlarm;

internal sealed class TeamsMonitor : IDisposable
{
    private static readonly string[] Scopes = ["https://graph.microsoft.com/User.Read", "https://graph.microsoft.com/Chat.Read"];
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly SemaphoreSlim AuthGate = new(1, 1);
    private static readonly object CacheLock = new();
    private const string Graph = "https://graph.microsoft.com/v1.0";
    private readonly CancellationTokenSource _stop = new();

    public TeamsMonitor(Settings settings, Func<Task> onMessage, Action<string> status)
    {
        var started = DateTimeOffset.UtcNow;
        var token = _stop.Token;
        _ = Task.Run(() => MonitorAsync(settings, started, onMessage, status, token));
    }

    public static bool ValidIds(string client, string tenant) =>
        Guid.TryParse(client, out var c) && c != Guid.Empty &&
        Guid.TryParse(tenant, out var t) && t != Guid.Empty;

    private static IPublicClientApplication Client(string clientId, string tenantId)
    {
        if (!ValidIds(clientId, tenantId)) throw new InvalidOperationException("Invalid Teams registration.");
        var client = Guid.Parse(clientId).ToString("D");
        var tenant = Guid.Parse(tenantId).ToString("D");
        var app = PublicClientApplicationBuilder.Create(client)
            .WithAuthority("https://login.microsoftonline.com/" + tenant)
            .WithRedirectUri("http://localhost")
            .Build();
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BadWolfAlarm", "Teams");
        var path = Path.Combine(folder, client + "-" + tenant + ".cache");
        app.UserTokenCache.SetBeforeAccess(args =>
        {
            lock (CacheLock)
            {
                if (File.Exists(path))
                    args.TokenCache.DeserializeMsalV3(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
            }
        });
        app.UserTokenCache.SetAfterAccess(args =>
        {
            if (!args.HasStateChanged) return;
            lock (CacheLock)
            {
                Directory.CreateDirectory(folder);
                var encrypted = ProtectedData.Protect(args.TokenCache.SerializeMsalV3(), null, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(path + ".tmp", encrypted);
                File.Move(path + ".tmp", path, true);
            }
        });
        return app;
    }

    internal sealed record ConnectedAccount(string Id, string Name);

    public static async Task<ConnectedAccount> ConnectAsync(string clientId, string tenantId, CancellationToken ct)
    {
        var app = Client(clientId, tenantId);
        AuthenticationResult auth;
        await AuthGate.WaitAsync(ct);
        try
        {
            auth = await app.AcquireTokenInteractive(Scopes).WithPrompt(Prompt.SelectAccount)
                .WithUseEmbeddedWebView(false).ExecuteAsync(ct);
        }
        finally { AuthGate.Release(); }
        var me = await Get(Graph + "/me?$select=id", auth.AccessToken, ct);
        if (string.IsNullOrWhiteSpace(TeamsMessageCursor.Text(me, "id")))
            throw new InvalidOperationException("Missing Teams user ID.");
        await Get(Graph + "/me/chats?$top=1", auth.AccessToken, ct);
        return new(auth.Account.HomeAccountId.Identifier, auth.Account.Username);
    }

    private static async Task<AuthenticationResult> Silent(IPublicClientApplication app, string id, CancellationToken ct)
    {
        await AuthGate.WaitAsync(ct);
        try
        {
            var account = (await app.GetAccountsAsync()).FirstOrDefault(a => a.HomeAccountId.Identifier == id);
            if (account == null) throw new InvalidOperationException("Teams account not connected.");
            return await app.AcquireTokenSilent(Scopes, account).ExecuteAsync(ct);
        }
        finally { AuthGate.Release(); }
    }

    private static async Task MonitorAsync(Settings settings, DateTimeOffset started, Func<Task> onMessage,
        Action<string> status, CancellationToken ct)
    {
        var cursor = new TeamsMessageCursor(started);
        IPublicClientApplication app;
        try { app = Client(settings.TeamsClientId, settings.TeamsTenantId); }
        catch (Exception ex) { status(DescribeError(ex)); return; }
        string? selfId = null;
        while (!ct.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(15);
            try
            {
                var auth = await Silent(app, settings.TeamsAccountId, ct);
                if (selfId == null)
                {
                    var me = await Get(Graph + "/me?$select=id", auth.AccessToken, ct);
                    selfId = TeamsMessageCursor.Text(me, "id");
                    if (string.IsNullOrWhiteSpace(selfId)) throw new InvalidOperationException("Missing Teams user ID.");
                }
                var scanStarted = DateTimeOffset.UtcNow;
                var messages = await Scan(auth.AccessToken, selfId, cursor, settings.TeamsIncludeGroupChats, ct);
                ct.ThrowIfCancellationRequested();
                if (messages.Count > 0) await onMessage();
                cursor.Complete(scanStarted, messages);
                status("Teams: monitoring " + (settings.TeamsIncludeGroupChats ? "personal and group chats" : "personal chats") +
                    " · last check " + DateTime.Now.ToString("HH:mm:ss"));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                status(DescribeError(ex));
                delay = ex is GraphFailure failure && failure.RetryAfter > TimeSpan.FromSeconds(30)
                    ? failure.RetryAfter : TimeSpan.FromSeconds(30);
            }
            try { await Task.Delay(delay, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private static async Task<List<TeamsIncomingMessage>> Scan(string token, string selfId, TeamsMessageCursor cursor,
        bool groups, CancellationToken ct)
    {
        var matches = new List<TeamsIncomingMessage>();
        string? url = Graph + "/me/chats?$top=50&$expand=lastMessagePreview";
        string filter = Uri.EscapeDataString("lastModifiedDateTime gt " + cursor.Since.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
        while (url != null)
        {
            var page = await Get(url, token, ct);
            foreach (var chat in page.GetProperty("value").EnumerateArray())
            {
                if (!TeamsMessageCursor.IncludesChat(TeamsMessageCursor.Text(chat, "chatType"), groups)) continue;
                if (chat.TryGetProperty("lastMessagePreview", out var preview) &&
                    TeamsMessageCursor.Date(preview, "createdDateTime") is { } last && last <= cursor.Since)
                    continue;
                var chatId = TeamsMessageCursor.Text(chat, "id");
                if (string.IsNullOrEmpty(chatId)) continue;
                string? messagesUrl = Graph + "/me/chats/" + Uri.EscapeDataString(chatId) +
                    "/messages?$top=50&$orderby=lastModifiedDateTime%20desc&$filter=" + filter;
                while (messagesUrl != null)
                {
                    var messages = await Get(messagesUrl, token, ct);
                    foreach (var message in messages.GetProperty("value").EnumerateArray())
                        if (cursor.Read(chatId, message, selfId) is { } incoming) matches.Add(incoming);
                    messagesUrl = TeamsMessageCursor.Text(messages, "@odata.nextLink");
                }
            }
            url = TeamsMessageCursor.Text(page, "@odata.nextLink");
        }
        return matches;
    }

    private static async Task<JsonElement> Get(string url, string token, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || !uri.Host.Equals("graph.microsoft.com", StringComparison.OrdinalIgnoreCase) ||
            uri.UserInfo.Length != 0 || !uri.AbsolutePath.StartsWith("/v1.0/", StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid Microsoft Graph URL.");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await Http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var retry = response.Headers.RetryAfter;
            throw new GraphFailure(response.StatusCode, retry?.Delta ?? (retry?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.Zero));
        }
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return json.RootElement.Clone();
    }

    private sealed class GraphFailure(HttpStatusCode code, TimeSpan retryAfter) : Exception
    {
        public HttpStatusCode Code { get; } = code;
        public TimeSpan RetryAfter { get; } = retryAfter;
    }

    public static string DescribeError(Exception ex) => ex switch
    {
        MsalUiRequiredException => "Teams: sign in again in Settings.",
        MsalException msal => "Teams sign-in failed (" + msal.ErrorCode + "). Check registration and organization policy.",
        GraphFailure { Code: HttpStatusCode.Forbidden } => "Teams: access denied. Check Chat.Read and User.Read consent.",
        GraphFailure { Code: HttpStatusCode.Unauthorized } => "Teams: authorization failed. Sign in again in Settings.",
        GraphFailure { Code: HttpStatusCode.TooManyRequests } => "Teams: Microsoft Graph throttled requests. Retrying.",
        GraphFailure failure => "Teams: Microsoft Graph returned HTTP " + (int)failure.Code + ". Retrying.",
        CryptographicException or IOException => "Teams: encrypted account cache unavailable.",
        HttpRequestException or OperationCanceledException => "Teams: connection unavailable. Retrying.",
        InvalidOperationException => "Teams: check registration or sign in again in Settings.",
        _ => "Teams: monitoring unavailable. Check connection and settings."
    };

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
