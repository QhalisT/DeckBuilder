using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Decklists;

public sealed record DeckImportResult(Deck? ImportedDeck, IReadOnlyList<DecklistIssue> Errors)
{
    public bool IsSuccess => ImportedDeck is not null && Errors.Count == 0;
}
