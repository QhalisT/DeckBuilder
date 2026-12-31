using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Domain.Decks;

public sealed record DeckEntry
{
    public DeckEntry(
        CardId cardId,
        int quantity,
        CardPrintingId? printingId = null,
        CardSnapshot? snapshot = null,
        bool isCommander = false)
    {
        ArgumentNullException.ThrowIfNull(cardId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (printingId is not null && printingId.CardId != cardId)
        {
            throw new ArgumentException("The selected printing must belong to the card.", nameof(printingId));
        }

        CardId = cardId;
        Quantity = quantity;
        PrintingId = printingId;
        Snapshot = snapshot;
        IsCommander = isCommander;
    }

    public CardId CardId { get; }

    public int Quantity { get; }

    public CardPrintingId? PrintingId { get; }

    public CardSnapshot? Snapshot { get; }

    public bool IsCommander { get; }
}
