using System.IO;
using System.Text.Json;

namespace Speicherlupe.App;

public sealed class Settings
{
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;
    public bool AutomaticUpdates { get; set; } = true;

    /// <summary>Bis zu dieser Version hat der Mensch die Neuigkeiten gesehen.</summary>
    public string? LastSeenVersion { get; set; }

    /// <summary>Gab es beim Start schon Daten der App? Dann ist das keine frische Installation.</summary>
    public static bool UsedBefore { get; private set; }
    public static Settings Current { get; private set; } = new();

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Speicherlupe");
    private static string FilePath => Path.Combine(Folder, "einstellungen.json");

    public static void Load()
    {
        UsedBefore = Directory.Exists(Folder);
        try { Current = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
