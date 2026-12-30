using System.Text.Json;

namespace DeckBuilder.Infrastructure.Settings;

public sealed class JsonFileWindowPlacementStore
{
    private readonly string _settingsPath;

    public JsonFileWindowPlacementStore(string settingsPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        _settingsPath = Path.GetFullPath(settingsPath);
    }

    public WindowPlacementSettings? Load()
    {
        if (!File.Exists(_settingsPath))
        {
            return null;
        }

        var settings = JsonSerializer.Deserialize<WindowPlacementSettings>(
            File.ReadAllText(_settingsPath));
        if (settings is null || !settings.HasValidBounds)
        {
            throw new InvalidDataException("Saved main-window settings are invalid.");
        }

        return settings;
    }

    public void Save(WindowPlacementSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.HasValidBounds)
        {
            throw new ArgumentException("Main-window bounds are invalid.", nameof(settings));
        }

        var directory = Path.GetDirectoryName(_settingsPath)
            ?? throw new InvalidOperationException("The window-settings path has no parent directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = $"{_settingsPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings));
            File.Move(temporaryPath, _settingsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}

public sealed record WindowPlacementSettings(
    int X,
    int Y,
    double Width,
    double Height,
    bool IsMaximized)
{
    public bool HasValidBounds =>
        Math.Abs((long)X) <= 100_000 &&
        Math.Abs((long)Y) <= 100_000 &&
        double.IsFinite(Width) &&
        double.IsFinite(Height) &&
        Width is >= 1100 and <= 10000 &&
        Height is >= 700 and <= 10000;
}
