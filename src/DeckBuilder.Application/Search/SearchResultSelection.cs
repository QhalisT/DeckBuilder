using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Application.Search;

public static class SearchResultSelection
{
    public static Card[] ForContextMenu(Card clickedCard, IReadOnlyList<Card> selectedCards)
    {
        ArgumentNullException.ThrowIfNull(clickedCard);
        ArgumentNullException.ThrowIfNull(selectedCards);
        return selectedCards.Contains(clickedCard) ? selectedCards.ToArray() : [clickedCard];
    }
}
