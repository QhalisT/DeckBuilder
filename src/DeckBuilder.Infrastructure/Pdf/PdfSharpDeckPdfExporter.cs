using DeckBuilder.Application.Images;
using DeckBuilder.Application.Pdf;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace DeckBuilder.Infrastructure.Pdf;

public sealed class PdfSharpDeckPdfExporter(ICardImageSource imageSource) : IDeckPdfExporter
{
    private const int ImagesPerRow = 3;
    private const int ImagesPerColumn = 3;
    private const int ImagesPerPage = ImagesPerRow * ImagesPerColumn;
    private const double PageWidthMillimeters = 210;
    private const double PageHeightMillimeters = 297;
    private const double CardWidthMillimeters = 63;
    private const double CardHeightMillimeters = 88;
    private const double GutterMillimeters = 4;

    public async Task<Stream> ExportAsync(Deck deck, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deck);
        if (deck.Entries.Count == 0)
        {
            throw new InvalidDataException("An empty deck cannot be exported to PDF.");
        }

        var plan = DeckPrintPlan.Create(deck);
        if (plan.MissingMetadata.Count > 0)
        {
            var entry = plan.MissingMetadata[0];
            throw new InvalidDataException(
                $"Card '{entry.Snapshot?.Name ?? entry.CardId.Value}' has incomplete saved card metadata " +
                "needed to determine printable images.");
        }

        if (plan.ImageCount == 0)
        {
            throw new InvalidDataException("The deck has no printable images after excluding basic lands.");
        }

        using var document = new PdfDocument();
        document.Info.Title = deck.Name;
        var images = new List<XImage>();
        var imageStreams = new List<MemoryStream>();
        var graphics = new List<XGraphics>();
        var imagesByFace = new Dictionary<CardFaceId, XImage>();

        try
        {
            var slotIndex = 0;
            foreach (var entry in plan.Entries)
            {
                var snapshot = entry.Snapshot
                    ?? throw new InvalidDataException(
                        $"Card '{entry.CardId}' has no saved card metadata for offline PDF export.");

                for (var faceIndex = 0; faceIndex < snapshot.FaceNames.Count; faceIndex++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var faceId = new CardFaceId(entry.CardId, faceIndex);
                    if (imagesByFace.ContainsKey(faceId))
                    {
                        continue;
                    }

                    await using var imageStream = await imageSource.TryGetCachedImageAsync(
                        faceId,
                        CardImageVariant.HighResolution,
                        cancellationToken);
                    if (imageStream is null)
                    {
                        throw new InvalidDataException(
                            $"No cached high-resolution image is available for '{snapshot.Name}' face " +
                            $"'{snapshot.FaceNames[faceIndex]}'. Add the card while online before exporting.");
                    }

                    var imageData = await ReadImageAsync(imageStream, cancellationToken);
                    var pdfImageStream = new MemoryStream(
                        imageData,
                        0,
                        imageData.Length,
                        writable: false,
                        publiclyVisible: true);
                    imageStreams.Add(pdfImageStream);
                    var image = XImage.FromStream(pdfImageStream);
                    images.Add(image);
                    imagesByFace.Add(faceId, image);
                }

                for (var copy = 0; copy < entry.Quantity; copy++)
                {
                    for (var faceIndex = 0; faceIndex < snapshot.FaceNames.Count; faceIndex++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (slotIndex % ImagesPerPage == 0)
                        {
                            var page = document.AddPage();
                            page.Width = XUnit.FromMillimeter(PageWidthMillimeters);
                            page.Height = XUnit.FromMillimeter(PageHeightMillimeters);
                            graphics.Add(XGraphics.FromPdfPage(page));
                        }

                        var faceId = new CardFaceId(entry.CardId, faceIndex);
                        DrawImageInSlot(graphics[^1], imagesByFace[faceId], slotIndex % ImagesPerPage);
                        slotIndex++;
                    }
                }
            }

            var output = new MemoryStream();
            document.Save(output, closeStream: false);
            output.Position = 0;
            return output;
        }
        finally
        {
            foreach (var context in graphics)
            {
                context.Dispose();
            }

            foreach (var image in images)
            {
                image.Dispose();
            }

            foreach (var imageStream in imageStreams)
            {
                imageStream.Dispose();
            }
        }
    }

    private static async Task<byte[]> ReadImageAsync(Stream imageStream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(imageStream);
        using var buffer = new MemoryStream();
        await imageStream.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0)
        {
            throw new InvalidDataException("The card image source returned an empty image.");
        }

        return buffer.ToArray();
    }

    private static void DrawImageInSlot(XGraphics graphics, XImage image, int slotIndex)
    {
        var row = slotIndex / ImagesPerRow;
        var column = slotIndex % ImagesPerRow;
        var gridWidth = ImagesPerRow * CardWidthMillimeters + (ImagesPerRow - 1) * GutterMillimeters;
        var gridHeight = ImagesPerColumn * CardHeightMillimeters + (ImagesPerColumn - 1) * GutterMillimeters;
        var leftMargin = (PageWidthMillimeters - gridWidth) / 2;
        var topMargin = (PageHeightMillimeters - gridHeight) / 2;
        var slotX = leftMargin + column * (CardWidthMillimeters + GutterMillimeters);
        var slotY = topMargin + row * (CardHeightMillimeters + GutterMillimeters);

        var imageAspectRatio = (double)image.PixelWidth / image.PixelHeight;
        var slotAspectRatio = CardWidthMillimeters / CardHeightMillimeters;
        var drawWidth = imageAspectRatio > slotAspectRatio
            ? CardWidthMillimeters
            : CardHeightMillimeters * imageAspectRatio;
        var drawHeight = imageAspectRatio > slotAspectRatio
            ? CardWidthMillimeters / imageAspectRatio
            : CardHeightMillimeters;
        var drawX = slotX + (CardWidthMillimeters - drawWidth) / 2;
        var drawY = slotY + (CardHeightMillimeters - drawHeight) / 2;

        graphics.DrawImage(
            image,
            ToPoints(drawX),
            ToPoints(drawY),
            ToPoints(drawWidth),
            ToPoints(drawHeight));
    }

    private static double ToPoints(double millimeters) => millimeters * 72 / 25.4;
}
