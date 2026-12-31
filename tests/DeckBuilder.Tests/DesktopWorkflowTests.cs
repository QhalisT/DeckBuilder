using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Decklists;
using DeckBuilder.Application.Decks;
using DeckBuilder.Application.Images;
using DeckBuilder.Application.Search;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Domain.Search;
using DeckBuilder.Infrastructure.Decks;
using DeckBuilder.Infrastructure.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class DesktopWorkflowTests
{
    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
    private static readonly byte[][] DistinctImages =
    [
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOQY2AAAABeAB91SmopAAAAAElFTkSuQmCC"),
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOwYWAAAAC4AD3NkQIBAAAAAElFTkSuQmCC"),
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOIYmAAAAESAFsedRyWAAAAAElFTkSuQmCC"),
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOoYGAAAAFsAHlVrp32AAAAAElFTkSuQmCC"),
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGOYxsAAAAHGAJfDS3eIAAAAAElFTkSuQmCC"),
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGPYwsAAAAIgALXzKThtAAAAAElFTkSuQmCC")
    ];

    [Fact]
    public void Search_context_menu_targets_the_selection_only_when_it_contains_the_clicked_card()
    {
        static Card MakeCard(string name)
        {
            var id = new CardId(name);
            return new Card(id, name, [new CardFace(new CardFaceId(id, 0), name)]);
        }

        var first = MakeCard("first");
        var second = MakeCard("second");
        var unselected = MakeCard("unselected");
        Card[] selected = [first, second];

        Assert.Equal(selected, SearchResultSelection.ForContextMenu(second, selected));
        Assert.Equal([unselected], SearchResultSelection.ForContextMenu(unselected, selected));
        Assert.Equal([first], SearchResultSelection.ForContextMenu(first, [first]));
        Assert.Equal([first], SearchResultSelection.ForContextMenu(first, []));
    }

    [Fact]
    public void Deck_entries_are_grouped_and_sorted_by_name()
    {
        static DeckEntry Entry(string name, string? typeLine, bool commander = false) =>
            new(new CardId(name), 1, snapshot: new CardSnapshot(name, [name], typeLine), isCommander: commander);

        DeckEntry[] entries =
        [
            Entry("Wooded", "Land"),
            Entry("Spell", "Sorcery"),
            Entry("unknown", null),
            Entry("Zed", "Creature"),
            Entry("Alpha", "Artifact Creature — Golem"),
            Entry("Wizard", "Planeswalker"),
            Entry("Creature Land", "Creature // Land"),
            Entry("Equipment", "Artifact"),
            Entry("Aura", "Enchantment"),
            Entry("Trick", "Instant"),
            Entry("Battle", "Battle"),
            Entry("chief", "Land", commander: true),
            Entry("Boss", "Creature", commander: true),
            Entry("Artifact Land", "Artifact Land"),
            Entry("Land subtype", "Creature — Land")
        ];

        var ordered = DeckEntryGrouping.Order(
            entries, entry => entry.Snapshot!.Name, entry => entry.Snapshot!.TypeLine).ToArray();

        Assert.Equal(
            ["Boss", "chief", "Wizard", "Alpha", "Land subtype", "Zed", "Equipment",
                "Aura", "Trick", "Spell", "Battle", "unknown", "Artifact Land", "Creature Land", "Wooded"],
            ordered.Select(entry => entry.Snapshot!.Name));
        Assert.Equal(DeckEntryGroup.Other, DeckEntryGrouping.GetGroup(entries[2], null));
        Assert.Equal(DeckEntryGroup.Lands, DeckEntryGrouping.GetGroup(entries[6], entries[6].Snapshot!.TypeLine));
    }

    [Fact]
    public async Task Desktop_order_is_preserved_in_text_and_pdf_exports()
    {
        static Card MakeCard(string name, string typeLine, int faceCount = 1)
        {
            var id = new CardId(name);
            return new Card(id, name,
                Enumerable.Range(0, faceCount).Select(index => new CardFace(new CardFaceId(id, index), name)),
                typeLine: typeLine);
        }

        var land = MakeCard("Taiga", "Land — Mountain Forest");
        var basic = MakeCard("Forest", "Basic Land — Forest");
        var creature = MakeCard("Zulu", "Creature // Sorcery", 2);
        var instant = MakeCard("Spark", "Instant");
        var commander = MakeCard("Leader", "Creature");
        var artifact = MakeCard("Metal", "Artifact");
        var deck = new Deck(new DeckId("deck-1"), "Deck")
            .AddCard(land).AddCard(basic).AddCard(creature, 2).AddCard(instant)
            .AddCard(commander).AddCard(artifact).SetCommander(commander.Id, true);

        string DisplayName(DeckEntry entry) => entry.CardId == artifact.Id ? "Alpha" : entry.Snapshot!.Name;
        string? DisplayType(DeckEntry entry) => entry.CardId == artifact.Id ? "Artifact Creature" : entry.Snapshot!.TypeLine;
        var ordered = DeckEntryGrouping.OrderDeck(deck, DisplayName, DisplayType);
        Assert.Equal(
            [commander.Id, artifact.Id, creature.Id, instant.Id, basic.Id, land.Id],
            ordered.Entries.Select(entry => entry.CardId));
        Assert.Equal(land.Id, deck.Entries[0].CardId);

        var textExporter = new DecklistExportService(
            new DecklistFormatRegistry([new QuantityNameDecklistFormat()]));
        var text = await textExporter.ExportAsync(ordered, QuantityNameDecklistFormat.Id);
        Assert.Equal(
            string.Join(Environment.NewLine, "1 Leader", "1 Metal", "2 Zulu", "1 Spark", "1 Forest", "1 Taiga", ""),
            text);

        var images = new FakeCardImageSource(useDistinctImages: true);
        using var pdfStream = await new PdfSharpDeckPdfExporter(images).ExportAsync(ordered);
        using var pdf = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);
        Assert.Single(pdf.Pages);
        Assert.Equal(
            [commander.Id, artifact.Id, creature.Id, creature.Id, instant.Id, land.Id],
            images.Requests.Select(id => id.CardId));
        var draws = ContentReader.ReadContent(pdf.Pages[0]).OfType<COperator>()
            .Where(operation => operation.Name == "Do")
            .Select(operation => operation.Operands[0].ToString())
            .ToArray();
        Assert.Equal(8, draws.Length);
        Assert.Equal(6, draws.Distinct().Count());
        Assert.Equal(draws[2], draws[4]);
        Assert.Equal(draws[3], draws[5]);
    }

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
                [new CardFace(new CardFaceId(cardId, 0), "Lightning Bolt")],
                typeLine: "Instant");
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

    private sealed class FakeCardImageSource(bool useDistinctImages = false) : ICardImageSource
    {
        public List<CardFaceId> Requests { get; } = [];

        public Task<Stream?> TryGetCachedImageAsync(
            CardFaceId faceId,
            CardImageVariant variant,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add(faceId);
            var data = useDistinctImages ? DistinctImages[Requests.Count - 1] : OnePixelPng;
            return Task.FromResult<Stream?>(new MemoryStream(data, writable: false));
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
