using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using BadWolfAlarm.Core;

namespace BadWolfAlarm;

internal sealed record Settings
{
    public bool Dark { get; init; } = true;
    public bool StartWithWindows { get; init; }
    public bool StartMinimized { get; init; }
    public bool WakeComputer { get; init; } = true;
    public bool DismissScreenSaver { get; init; } = true;
    public bool TeamsEnabled { get; init; }
    public bool TeamsIncludeGroupChats { get; init; }
    public string TeamsClientId { get; init; } = "";
    public string TeamsTenantId { get; init; } = "";
    public string TeamsAccountId { get; init; } = "";
    public string TeamsAccountName { get; init; } = "";
    public bool TelegramEnabled { get; init; }
    public string ProtectedToken { get; init; } = "";
    public long[] TelegramUsers { get; init; } = [];
    public string Token() => string.IsNullOrEmpty(ProtectedToken) ? "" :
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedToken), null,
            DataProtectionScope.CurrentUser));
    public static string Protect(string token) => string.IsNullOrWhiteSpace(token) ? "" :
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token.Trim()), null,
            DataProtectionScope.CurrentUser));
}
internal sealed class AppData
{
    public Settings Settings { get; set; } = new();
    public AlarmState State { get; set; } = new();
}
internal static class Storage
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BadWolfAlarm");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static AppData Load() => File.Exists(FilePath)
        ? JsonSerializer.Deserialize<AppData>(File.ReadAllText(FilePath), Options)
            ?? throw new InvalidDataException("Empty settings file.")
        : new();
    public static void Save(AppData data)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temp = FilePath + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, data, Options);
            stream.Flush(true);
        }
        File.Move(temp, FilePath, true);
    }
}
