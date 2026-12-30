using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Decklists;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Domain.Search;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class DecklistDeckImportTests
{
    [Fact]
    public async Task Import_resolves_names_and_merges_duplicate_cards()
    {
        var card = CreateCard("lightning-bolt", "Lightning Bolt");
        var importer = CreateImporter(new FakeCardCatalog(card));
        var deck = new Deck(new DeckId("deck-1"), "Test deck");

        var result = await importer.ImportIntoAsync(
            deck,
            "[deckstats]\n2 Lightning Bolt\n3 Lightning Bolt");

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(result.ImportedDeck!.Entries);
        Assert.Equal(card.Id, entry.CardId);
        Assert.Equal(5, entry.Quantity);
        Assert.Empty(deck.Entries);
    }

    [Fact]
    public async Task Import_reports_progress_and_returns_resolved_cards()
    {
        var firstCard = CreateCard("lightning-bolt", "Lightning Bolt");
        var secondCard = CreateCard("counterspell", "Counterspell");
        var importer = CreateImporter(new FakeCardCatalog(firstCard, secondCard));
        var deck = new Deck(new DeckId("deck-1"), "Test deck");
        var progress = new RecordingProgress<DeckImportProgress>();

        var result = await importer.ImportIntoAsync(
            deck,
            "1 Lightning Bolt\n1 Counterspell",
            progress: progress);

        Assert.True(result.IsSuccess);
        Assert.Equal([firstCard, secondCard], result.ResolvedCards);
        Assert.Equal(
            [
                new DeckImportProgress("Checking cache and resolving card names", 1, 2),
                new DeckImportProgress("Checking cache and resolving card names", 2, 2)
            ],
            progress.Values);
    }

    [Fact]
    public async Task Import_uses_a_cached_card_before_searching_the_catalog()
    {
        var card = CreateCard("lightning-bolt", "Lightning Bolt");
        var catalog = new FakeCardCatalog();
        var importer = CreateImporter(catalog);
        var deck = new Deck(new DeckId("deck-1"), "Test deck");

        var result = await importer.ImportIntoAsync(
            deck,
            "2 Lightning Bolt",
            cachedCards: [card]);

        Assert.True(result.IsSuccess);
        Assert.Equal(card.Id, Assert.Single(result.ImportedDeck!.Entries).CardId);
        Assert.Empty(catalog.SearchCalls);
    }

    [Fact]
    public async Task Import_honors_cancellation_before_card_lookup()
    {
        var catalog = new FakeCardCatalog();
        var importer = CreateImporter(catalog);
        var deck = new Deck(new DeckId("deck-1"), "Test deck");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            importer.ImportIntoAsync(
                deck,
                "1 Lightning Bolt",
                cancellationToken: cancellation.Token));

        Assert.Empty(catalog.SearchCalls);
    }

    [Fact]
    public async Task Import_keeps_resolved_cards_when_another_name_is_unresolved()
    {
        var card = CreateCard("lightning-bolt", "Lightning Bolt");
        var importer = CreateImporter(new FakeCardCatalog(card));
        var deck = new Deck(new DeckId("deck-1"), "Test deck");

        var result = await importer.ImportIntoAsync(
            deck,
            "[deckstats]\n2 Lightning Bolt\n1 Unknown Card");

        Assert.False(result.IsSuccess);
        var importedEntry = Assert.Single(result.ImportedDeck!.Entries);
        Assert.Equal(card.Id, importedEntry.CardId);
        Assert.Equal(2, importedEntry.Quantity);
        Assert.Contains("Unknown Card", Assert.Single(result.Errors).Message);
        Assert.Empty(deck.Entries);
    }

    [Fact]
    public async Task Import_does_not_resolve_any_cards_if_parsing_has_errors()
    {
        var catalog = new FakeCardCatalog();
        var importer = CreateImporter(catalog);
        var deck = new Deck(new DeckId("deck-1"), "Test deck");

        var result = await importer.ImportIntoAsync(deck, "[deckstats]\ninvalid");

        Assert.False(result.IsSuccess);
        Assert.Empty(catalog.SearchCalls);
        Assert.Null(result.ImportedDeck);
    }

    private static DecklistDeckImportService CreateImporter(FakeCardCatalog catalog)
    {
        var registry = new DecklistFormatRegistry(
        [
            new OneNamePerLineDecklistFormat(),
            new QuantityNameDecklistFormat(),
            new DeckstatsDecklistFormat()
        ]);
        return new DecklistDeckImportService(new DecklistImportService(registry), catalog);
    }

    private static Card CreateCard(string id, string name)
    {
        var cardId = new CardId(id);
        return new Card(cardId, name, [new CardFace(new CardFaceId(cardId, 0), name)]);
    }

    private sealed class RecordingProgress<T> : IProgress<T>
    {
        public List<T> Values { get; } = [];

        public void Report(T value) => Values.Add(value);
    }

    private sealed class FakeCardCatalog(params Card[] cards) : ICardCatalog
    {
        public List<CardSearchCriteria> SearchCalls { get; } = [];

        public Task<IReadOnlyList<Card>> SearchAsync(
            CardSearchCriteria criteria,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SearchCalls.Add(criteria);
            IReadOnlyList<Card> results = cards.Where(card => criteria.MatchesName(card.Name)).ToArray();
            return Task.FromResult(results);
        }

        public Task<Card?> GetByIdAsync(CardId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(cards.SingleOrDefault(card => card.Id == id));
        }
    }
}
