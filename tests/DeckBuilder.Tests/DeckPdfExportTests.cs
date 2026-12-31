using DeckBuilder.Application.Images;
using DeckBuilder.Application.Pdf;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Infrastructure.Pdf;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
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
            deck = deck.AddCard(card, 1);
        }

        var imageSource = new FakeCardImageSource();
        var exporter = CreateExporter(imageSource);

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
        var deck = new Deck(new DeckId("deck-1"), "Two faces").AddCard(card);
        var imageSource = new FakeCardImageSource();
        var exporter = CreateExporter(imageSource);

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
        var deck = new Deck(new DeckId("deck-1"), "Copies").AddCard(card, 4);
        var imageSource = new FakeCardImageSource();
        var exporter = CreateExporter(imageSource);

        using var pdfStream = await exporter.ExportAsync(deck);
        using var document = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);

        Assert.Single(document.Pages);
        Assert.Single(imageSource.Requests);
    }

    [Fact]
    public async Task Print_count_and_pdf_exclude_basic_lands_and_include_each_face_and_copy()
    {
        var basic = CreateCard("basic", "Forest", 1, "Basic Land — Forest");
        var snow = CreateCard("snow", "Snow-Covered Island", 1, "Basic Snow Land — Island");
        var dual = CreateCard("dual", "Taiga", 1, "Land — Mountain Forest");
        var twoFaced = CreateCard("two", "Two-faced card", 2, "Creature // Sorcery");
        var deck = new Deck(new DeckId("deck-1"), "Printable")
            .AddCard(basic, 10)
            .AddCard(snow, 5)
            .AddCard(dual, 2)
            .AddCard(twoFaced, 5);
        var imageSource = new FakeCardImageSource();

        var plan = DeckPrintPlan.Create(deck);
        Assert.Equal(12, plan.ImageCount);
        Assert.Empty(plan.MissingMetadata);
        using var pdfStream = await CreateExporter(imageSource).ExportAsync(deck);
        using var document = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);

        Assert.Equal(2, document.Pages.Count);
        Assert.Equal(plan.ImageCount, document.Pages.Cast<PdfPage>().Sum(page =>
            ContentReader.ReadContent(page).OfType<COperator>().Count(operation => operation.Name == "Do")));
        Assert.Equal(
            [dual.Id, twoFaced.Id, twoFaced.Id],
            imageSource.Requests.Select(request => request.FaceId.CardId));
    }

    [Fact]
    public async Task Export_reports_a_deck_with_only_basic_lands()
    {
        var deck = new Deck(new DeckId("deck-1"), "Basic lands")
            .AddCard(CreateCard("basic", "Plains", 1, "Basic Land — Plains"));

        Assert.Equal(0, DeckPrintPlan.Create(deck).ImageCount);
        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            CreateExporter(new FakeCardImageSource()).ExportAsync(deck));
        Assert.Contains("no printable images", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unknown_type_or_missing_snapshot_makes_the_count_and_export_unavailable()
    {
        var unknown = CreateCard("unknown", "Unknown", 1, null);
        var deck = new Deck(new DeckId("deck-1"), "Unknown")
            .AddCard(unknown)
            .AddCard(new CardId("no-snapshot"));
        var plan = DeckPrintPlan.Create(deck);

        Assert.Null(plan.ImageCount);
        Assert.Equal(2, plan.MissingMetadata.Count);
        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            CreateExporter(new FakeCardImageSource()).ExportAsync(deck));
        Assert.Contains("incomplete", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Export_rejects_an_empty_deck()
    {
        var exporter = CreateExporter(new FakeCardImageSource());
        var deck = new Deck(new DeckId("deck-1"), "Empty");

        await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(deck));
    }

    [Fact]
    public async Task Export_reports_a_missing_card_instead_of_skipping_it()
    {
        var exporter = CreateExporter(new FakeCardImageSource());
        var deck = new Deck(new DeckId("deck-1"), "Missing")
            .AddCard(new CardId("missing"), 1);

        await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(deck));
    }

    [Fact]
    public async Task Export_fails_when_a_face_image_is_not_in_the_local_cache()
    {
        var card = CreateCard("card-1", "Lightning Bolt", faceCount: 1);
        var deck = new Deck(new DeckId("deck-1"), "Missing image").AddCard(card);
        var exporter = CreateExporter(new FakeCardImageSource(hasImages: false));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => exporter.ExportAsync(deck));

        Assert.Contains("No cached high-resolution image", exception.Message, StringComparison.Ordinal);
    }

    private static IDeckPdfExporter CreateExporter(FakeCardImageSource imageSource) =>
        new PdfSharpDeckPdfExporter(imageSource);

    private static Card CreateCard(string id, string name, int faceCount, string? typeLine = "Instant")
    {
        var cardId = new CardId(id);
        var faces = Enumerable.Range(0, faceCount)
            .Select(index => new CardFace(new CardFaceId(cardId, index), $"{name} face {index + 1}"))
            .ToArray();
        return new Card(cardId, name, faces, typeLine: typeLine);
    }

    private sealed class FakeCardImageSource(bool hasImages = true) : ICardImageSource
    {
        public List<(CardFaceId FaceId, CardImageVariant Variant)> Requests { get; } = [];

        public Task<Stream?> TryGetCachedImageAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add((faceId, variant));
            Stream? image = hasImages
                ? new MemoryStream(OnePixelPng, writable: false)
                : null;
            return Task.FromResult(image);
        }

        public Task<Stream> GetImageAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("PDF export must not request uncached images.");
        }

        public Task<Stream> RefreshAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default) =>
            GetImageAsync(faceId, variant, cancellationToken);
    }
}
