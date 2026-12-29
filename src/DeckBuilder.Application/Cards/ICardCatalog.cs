using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Search;

namespace DeckBuilder.Application.Cards;

public interface ICardCatalog
{
    Task<IReadOnlyList<Card>> SearchAsync(
        CardSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<Card?> GetByIdAsync(CardId id, CancellationToken cancellationToken = default);
}
