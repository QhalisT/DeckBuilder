using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Images;
using DeckBuilder.Application.Pdf;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Domain.Search;
using DeckBuilder.Infrastructure.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class DeckPdfExportTests
{
    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task Export_creates_portrait_a4_pages_with_nine_slots_per_page()
    {
        var cards = Enumerable.Range(1, 10)
            .Select(index => CreateCard($"card-{index}", $"Card {index}", faceCount: 1))
            .ToArray();
        var deck = new Deck(new DeckId("deck-1"), "Ten cards");
        foreach (var card in cards)
        {
            deck = deck.AddCard(card.Id, 1);
        }

        var imageSource = new FakeCardImageSource();
        var exporter = CreateExporter(cards, imageSource);

        using var pdfStream = await exporter.ExportAsync(deck);
        using var document = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);

        Assert.Equal(2, document.Pages.Count);
        Assert.Equal(210 * 72 / 25.4, document.Pages[0].Width.Point, precision: 2);
        Assert.Equal(297 * 72 / 25.4, document.Pages[0].Height.Point, precision: 2);
        Assert.Equal(10, imageSource.Requests.Count);
        Assert.All(imageSource.Requests, request =>
            Assert.Equal(CardImageVariant.HighResolution, request.Variant));
    }

    [Fact]
    public async Task Export_places_both_faces_as_individual_images()
    {
        var card = CreateCard("card-1", "Two-faced card", faceCount: 2);
        var deck = new Deck(new DeckId("deck-1"), "Two faces").AddCard(card.Id);
        var imageSource = new FakeCardImageSource();
        var exporter = CreateExporter([card], imageSource);

        using var pdfStream = await exporter.ExportAsync(deck);
        using var document = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);

        Assert.Single(document.Pages);
        Assert.Equal(
            [new CardFaceId(card.Id, 0), new CardFaceId(card.Id, 1)],
            imageSource.Requests.Select(request => request.FaceId));
    }

    [Fact]
    public async Task Export_repeats_images_for_the_card_quantity()
    {
        var card = CreateCard("card-1", "Lightning Bolt", faceCount: 1);
        var deck = new Deck(new DeckId("deck-1"), "Copies").AddCard(card.Id, 4);
        var imageSource = new FakeCardImageSource();
        var exporter = CreateExporter([card], imageSource);

        using var pdfStream = await exporter.ExportAsync(deck);
        using var document = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);

        Assert.Single(document.Pages);
        Assert.Equal(4, imageSource.Requests.Count);
    }

    [Fact]
    public async Task Export_rejects_an_empty_deck()
    {
        var exporter = CreateExporter([], new FakeCardImageSource());
        var deck = new Deck(new DeckId("deck-1"), "Empty");

        await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(deck));
    }

    [Fact]
    public async Task Export_reports_a_missing_card_instead_of_skipping_it()
    {
        var exporter = CreateExporter([], new FakeCardImageSource());
        var deck = new Deck(new DeckId("deck-1"), "Missing")
            .AddCard(new CardId("missing"), 1);

        await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(deck));
    }

    private static IDeckPdfExporter CreateExporter(Card[] cards, FakeCardImageSource imageSource) =>
        new PdfSharpDeckPdfExporter(new FakeCardCatalog(cards), imageSource);

    private static Card CreateCard(string id, string name, int faceCount)
    {
        var cardId = new CardId(id);
        var faces = Enumerable.Range(0, faceCount)
            .Select(index => new CardFace(new CardFaceId(cardId, index), $"{name} face {index + 1}"))
            .ToArray();
        return new Card(cardId, name, faces);
    }

    private sealed class FakeCardCatalog(params Card[] cards) : ICardCatalog
    {
        public Task<IReadOnlyList<Card>> SearchAsync(
            CardSearchCriteria criteria,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<Card> results = cards.Where(card => criteria.MatchesName(card.Name)).ToArray();
            return Task.FromResult(results);
        }

        public Task<Card?> GetByIdAsync(CardId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(cards.SingleOrDefault(card => card.Id == id));
        }
    }

    private sealed class FakeCardImageSource : ICardImageSource
    {
        public List<(CardFaceId FaceId, CardImageVariant Variant)> Requests { get; } = [];

        public Task<Stream> GetImageAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add((faceId, variant));
            return Task.FromResult<Stream>(new MemoryStream(OnePixelPng, writable: false));
        }

        public Task<Stream> RefreshAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default) =>
            GetImageAsync(faceId, variant, cancellationToken);
    }
}
