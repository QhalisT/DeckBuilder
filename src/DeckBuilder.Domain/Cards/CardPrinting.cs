namespace DeckBuilder.Domain.Cards;

public sealed record CardPrinting
{
    public CardPrinting(CardPrintingId id, string setCode, string collectorNumber, string language)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(setCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(collectorNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);

        Id = id;
        SetCode = setCode.Trim().ToUpperInvariant();
        CollectorNumber = collectorNumber.Trim();
        Language = language.Trim();
    }

    public CardPrintingId Id { get; }

    public CardId CardId => Id.CardId;

    public string SetCode { get; }

    public string CollectorNumber { get; }

    public string Language { get; }
}
