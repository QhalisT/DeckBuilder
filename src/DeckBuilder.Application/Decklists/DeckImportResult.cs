using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Decklists;

public sealed record DeckImportResult(Deck? ImportedDeck, IReadOnlyList<DecklistIssue> Errors)
{
    public IReadOnlyList<Card> ResolvedCards { get; init; } = [];

    public bool IsSuccess => ImportedDeck is not null && Errors.Count == 0;
}
