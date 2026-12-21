using System.IO;
using System.Text.Json;
using CypherOverlay.Models;

namespace CypherOverlay.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string AppDataDirectory { get; }
    public string SettingsPath { get; }

    public SettingsService()
    {
        AppDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CypherOverlay");
        SettingsPath = Path.Combine(AppDataDirectory, "settings.json");
        Directory.CreateDirectory(AppDataDirectory);
    }

    public AppSettings Load()
    {
        if (!File.Exists(SettingsPath))
            return new AppSettings();

        try
        {
            string json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(AppDataDirectory);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsPath, json);
    }

    public static string GetDecryptedApiKey(AppSettings settings) =>
        DpapiService.Unprotect(settings.EncryptedApiKey);

    public static void SetPlainApiKey(AppSettings settings, string plainApiKey) =>
        settings.EncryptedApiKey = DpapiService.Protect(plainApiKey.Trim());
}
