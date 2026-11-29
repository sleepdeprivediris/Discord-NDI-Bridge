using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// Saved in %APPDATA%\DiscordNdiBridge\settings.json. The bot token is encrypted with
// Windows DPAPI, so only your Windows account on this PC can read it back.
sealed class Settings
{
    public string? TokenProtected { get; set; }
    public ulong GuildId { get; set; }
    public ulong ChannelId { get; set; }

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DiscordNdiBridge", "settings.json");

    public string? GetToken()
    {
        if (string.IsNullOrEmpty(TokenProtected)) return null;
        try
        {
            var raw = ProtectedData.Unprotect(Convert.FromBase64String(TokenProtected), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(raw);
        }
        catch { return null; }
    }

    public void SetToken(string token)
    {
        var raw = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);
        TokenProtected = Convert.ToBase64String(raw);
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* corrupt file: start fresh */ }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
