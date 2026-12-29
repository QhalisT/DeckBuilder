namespace DeckBuilder.Domain.Cards;

public sealed record CardFaceId
{
    public CardFaceId(CardId cardId, int index)
    {
        ArgumentNullException.ThrowIfNull(cardId);
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        CardId = cardId;
        Index = index;
    }

    public CardId CardId { get; }

    public int Index { get; }
}
