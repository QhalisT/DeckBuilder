using DeckBuilder.Application.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Domain.Search;

namespace DeckBuilder.Application.Decklists;

public sealed class DecklistDeckImportService(
    DecklistImportService importService,
    ICardCatalog cardCatalog)
{
    public async Task<DeckImportResult> ImportIntoAsync(
        Deck deck,
        string text,
        string? selectedFormatId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deck);

        var parsed = importService.Parse(text, selectedFormatId);
        if (!parsed.IsSuccess)
        {
            return new DeckImportResult(null, parsed.Errors);
        }

        var updatedDeck = deck;
        var errors = new List<DecklistIssue>();
        foreach (var entry in parsed.Entries)
        {
            var matches = await cardCatalog.SearchAsync(
                new CardSearchCriteria([entry.CardName], CardNameMatchMode.Equals),
                cancellationToken);

            if (matches.Count == 0)
            {
                errors.Add(new DecklistIssue(entry.SourceLine, $"Card '{entry.CardName}' was not found."));
                continue;
            }

            if (matches.Count > 1)
            {
                errors.Add(new DecklistIssue(
                    entry.SourceLine,
                    $"Card name '{entry.CardName}' matched multiple cards."));
                continue;
            }

            updatedDeck = updatedDeck.AddCard(matches[0].Id, entry.Quantity);
        }

        return errors.Count == 0
            ? new DeckImportResult(updatedDeck, [])
            : new DeckImportResult(null, errors);
    }
}
