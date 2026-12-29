using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Decks;

public interface IDeckRepository
{
    Task<IReadOnlyList<Deck>> ListAsync(CancellationToken cancellationToken = default);

    Task<Deck?> GetByIdAsync(DeckId id, CancellationToken cancellationToken = default);

    Task SaveAsync(Deck deck, CancellationToken cancellationToken = default);

    Task DeleteAsync(DeckId id, CancellationToken cancellationToken = default);
}
