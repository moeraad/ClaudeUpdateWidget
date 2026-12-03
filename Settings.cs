using System.IO;
using System.Text.Json;

namespace ClaudeUpdateWidget;

public sealed class Settings
{
    public static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeUpdateWidget");

    private static readonly string FilePath = Path.Combine(DataDir, "settings.json");

    public bool AutoUpdate { get; set; } = true;
    /// <summary>Set by --no-auto for this run only; never saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CheckOnly { get; set; }

    public int CheckIntervalMinutes { get; set; } = 30;
    public double? Left { get; set; }
    public double? Top { get; set; }

    /// <summary>Desktop version already staged and waiting for the app to restart.</summary>
    public string? StagedDesktopVersion { get; set; }

    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Settings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
