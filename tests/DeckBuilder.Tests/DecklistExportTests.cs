using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Decklists;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Domain.Search;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class DecklistExportTests
{
    [Fact]
    public async Task Deckstats_export_writes_a_tag_and_quantity_name_lines()
    {
        var cardId = new CardId("card-1");
        var card = new Card(cardId, "Lightning Bolt", [new CardFace(new CardFaceId(cardId, 0), "Lightning Bolt")]);
        var registry = new DecklistFormatRegistry(
        [
            new OneNamePerLineDecklistFormat(),
            new QuantityNameDecklistFormat(),
            new DeckstatsDecklistFormat()
        ]);
        var exporter = new DecklistExportService(registry, new FakeCardCatalog(card));
        var deck = new Deck(new DeckId("deck-1"), "Test deck").AddCard(cardId, 4);

        var result = await exporter.ExportAsync(deck, DeckstatsDecklistFormat.Id);

        Assert.Equal($"[deckstats]{Environment.NewLine}4 Lightning Bolt{Environment.NewLine}", result);
    }

    [Fact]
    public async Task Export_reports_a_missing_card_instead_of_emitting_incomplete_output()
    {
        var registry = new DecklistFormatRegistry([new QuantityNameDecklistFormat()]);
        var exporter = new DecklistExportService(registry, new FakeCardCatalog());
        var deck = new Deck(new DeckId("deck-1"), "Test deck").AddCard(new CardId("missing"), 1);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            exporter.ExportAsync(deck, QuantityNameDecklistFormat.Id));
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
}
