using DeckBuilder.Application.Cards;
using DeckBuilder.Domain.Cards;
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
        CancellationToken cancellationToken = default,
        IProgress<DeckImportProgress>? progress = null,
        IReadOnlyCollection<Card>? cachedCards = null)
    {
        ArgumentNullException.ThrowIfNull(deck);
        cancellationToken.ThrowIfCancellationRequested();

        var parsed = importService.Parse(text, selectedFormatId);
        if (!parsed.IsSuccess)
        {
            return new DeckImportResult(null, parsed.Errors);
        }

        var updatedDeck = deck;
        var errors = new List<DecklistIssue>();
        var resolvedCards = new List<Card>();
        for (var index = 0; index < parsed.Entries.Count; index++)
        {
            var entry = parsed.Entries[index];
            var matches = cachedCards?
                .Where(card => card.Name.Equals(entry.CardName, StringComparison.OrdinalIgnoreCase))
                .ToArray() ?? [];
            if (matches.Length == 0)
            {
                var criteria = new CardSearchCriteria([entry.CardName]);
                matches = (await cardCatalog.SearchAsync(criteria, cancellationToken))
                    .Where(card => card.Name.Equals(entry.CardName, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
            }

            if (matches.Length == 0)
            {
                errors.Add(new DecklistIssue(entry.SourceLine, $"Card '{entry.CardName}' was not found."));
            }
            else if (matches.Length > 1)
            {
                errors.Add(new DecklistIssue(
                    entry.SourceLine,
                    $"Card name '{entry.CardName}' matched multiple cards."));
            }
            else
            {
                var card = matches[0];
                resolvedCards.Add(card);
                updatedDeck = updatedDeck.AddCard(card, entry.Quantity);
            }

            progress?.Report(new DeckImportProgress(
                "Checking cache and resolving card names",
                index + 1,
                parsed.Entries.Count));
        }

        return new DeckImportResult(resolvedCards.Count > 0 || parsed.Entries.Count == 0 ? updatedDeck : null, errors)
        {
            ResolvedCards = resolvedCards.AsReadOnly()
        };
    }
}
