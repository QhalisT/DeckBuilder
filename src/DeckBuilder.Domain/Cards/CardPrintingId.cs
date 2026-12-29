namespace DeckBuilder.Domain.Cards;

public sealed record CardPrintingId
{
    public CardPrintingId(CardId cardId, string value)
    {
        ArgumentNullException.ThrowIfNull(cardId);
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        CardId = cardId;
        Value = value.Trim();
    }

    public CardId CardId { get; }

    public string Value { get; }

    public override string ToString() => Value;
}
