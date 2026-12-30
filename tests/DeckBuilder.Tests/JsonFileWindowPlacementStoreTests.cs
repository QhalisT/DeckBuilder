using DeckBuilder.Infrastructure.Settings;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class JsonFileWindowPlacementStoreTests
{
    [Fact]
    public void Save_and_load_round_trip_window_placement()
    {
        var directory = CreateTestDirectory();
        try
        {
            var store = new JsonFileWindowPlacementStore(Path.Combine(directory, "settings", "window.json"));
            var expected = new WindowPlacementSettings(120, 80, 1450, 900, IsMaximized: true);

            Assert.Null(store.Load());
            store.Save(expected);

            Assert.Equal(expected, store.Load());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Load_rejects_invalid_saved_bounds()
    {
        var directory = CreateTestDirectory();
        try
        {
            var settingsPath = Path.Combine(directory, "window.json");
            File.WriteAllText(settingsPath, """{"X":0,"Y":0,"Width":0,"Height":0,"IsMaximized":false}""");
            var store = new JsonFileWindowPlacementStore(settingsPath);

            Assert.Throws<InvalidDataException>(() => store.Load());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTestDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeckBuilder.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
