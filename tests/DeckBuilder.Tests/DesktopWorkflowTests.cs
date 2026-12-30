using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Decklists;
using DeckBuilder.Application.Decks;
using DeckBuilder.Application.Images;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Domain.Search;
using DeckBuilder.Infrastructure.Decks;
using DeckBuilder.Infrastructure.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class DesktopWorkflowTests
{
    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task Local_deck_can_be_imported_reopened_exported_and_printed()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeckBuilder.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var cardId = new CardId("card-1");
            var card = new Card(
                cardId,
                "Lightning Bolt",
                [new CardFace(new CardFaceId(cardId, 0), "Lightning Bolt")]);
            var cardCatalog = new FakeCardCatalog(card);
            var repository = new JsonFileDeckRepository(Path.Combine(directory, "decks"));
            var deckService = new DeckService(repository);
            var deck = await deckService.CreateAsync("Test deck");
            var formatRegistry = new DecklistFormatRegistry(
            [
                new OneNamePerLineDecklistFormat(),
                new QuantityNameDecklistFormat(),
                new DeckstatsDecklistFormat()
            ]);
            var importer = new DecklistDeckImportService(
                new DecklistImportService(formatRegistry),
                cardCatalog);
            var result = await importer.ImportIntoAsync(deck, "[quantity-name]\n3 Lightning Bolt");

            Assert.True(result.IsSuccess);
            await repository.SaveAsync(result.ImportedDeck!);

            var reopened = await deckService.GetAsync(deck.Id);
            Assert.NotNull(reopened);
            var reopenedEntry = Assert.Single(reopened.Entries);
            Assert.Equal(3, reopenedEntry.Quantity);
            Assert.Equal("Lightning Bolt", reopenedEntry.Snapshot?.Name);
            Assert.Equal(["Lightning Bolt"], reopenedEntry.Snapshot?.FaceNames);

            var exportService = new DecklistExportService(formatRegistry);
            var decklist = await exportService.ExportAsync(reopened, QuantityNameDecklistFormat.Id);
            Assert.Contains("3 Lightning Bolt", decklist, StringComparison.Ordinal);

            var exporter = new PdfSharpDeckPdfExporter(new FakeCardImageSource());
            using var pdfStream = await exporter.ExportAsync(reopened);
            using var pdf = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);
            Assert.Single(pdf.Pages);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class FakeCardCatalog(Card card) : ICardCatalog
    {
        public Task<IReadOnlyList<Card>> SearchAsync(
            CardSearchCriteria criteria,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<Card> results = criteria.Matches(card) ? [card] : [];
            return Task.FromResult(results);
        }

        public Task<Card?> GetByIdAsync(CardId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<Card?>(card.Id == id ? card : null);
        }
    }

    private sealed class FakeCardImageSource : ICardImageSource
    {
        public Task<Stream?> TryGetCachedImageAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<Stream?>(new MemoryStream(OnePixelPng, writable: false));
        }

        public Task<Stream> GetImageAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<Stream>(new MemoryStream(OnePixelPng, writable: false));
        }

        public Task<Stream> RefreshAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default) =>
            GetImageAsync(faceId, variant, cancellationToken);
    }
}
