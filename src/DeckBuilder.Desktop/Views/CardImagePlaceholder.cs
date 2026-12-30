using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DeckBuilder.Desktop.Views;

internal static class CardImagePlaceholder
{
    private static readonly Uri AssetUri =
        new("avares://DeckBuilder.Desktop/Assets/card-image-unavailable.png");

    public static Bitmap CreateBitmap()
    {
        using var stream = AssetLoader.Open(AssetUri);
        return new Bitmap(stream);
    }
}
