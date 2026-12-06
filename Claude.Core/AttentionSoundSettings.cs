using System.Text.Json;

namespace Claude.Core;

// Persists the single "play a sound when a session needs me" toggle. Neither
// front end had a settings store for persistent toggles (MinimizeToTray is
// in-memory, autostart lives in the OS), so both share this one small file and
// the choice carries across the MAUI and Avalonia apps. Off by default.
public sealed class AttentionSoundSettings(string path)
{
    sealed record Document(bool PlaySound);

    public static string DefaultPath { get; } =
        Path.Combine(Paths.AppDataDirectory, "attention-sound.json");

    public static AttentionSoundSettings CreateDefault() => new(DefaultPath);

    public bool Load()
    {
        try
        {
            return File.Exists(path)
                && JsonSerializer.Deserialize<Document>(File.ReadAllText(path))?.PlaySound == true;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Logger.Log($"AttentionSoundSettings.Load failed: {exception.Message}");
            return false;
        }
    }

    public void Save(bool playSound)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
            File.WriteAllText(path, JsonSerializer.Serialize(new Document(playSound)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Logger.Log($"AttentionSoundSettings.Save failed: {exception.Message}");
        }
    }
}
