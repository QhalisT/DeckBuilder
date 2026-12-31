namespace DeckBuilder.Domain.Cards;

public sealed class Card
{
    private readonly IReadOnlyList<CardFace> _faces;
    private readonly IReadOnlyList<CardPrinting> _printings;

    public Card(
        CardId id,
        string name,
        IEnumerable<CardFace> faces,
        IEnumerable<CardPrinting>? printings = null,
        string? oracleText = null,
        string? typeLine = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(faces);

        var faceList = faces.ToArray();
        if (faceList.Length == 0)
        {
            throw new ArgumentException("A card must have at least one face.", nameof(faces));
        }

        if (faceList.Any(face => face is null || face.Id.CardId != id))
        {
            throw new ArgumentException("Every face must belong to this card.", nameof(faces));
        }

        if (faceList.Select(face => face.Id.Index).Distinct().Count() != faceList.Length)
        {
            throw new ArgumentException("Face indexes must be unique within a card.", nameof(faces));
        }

        var printingList = printings?.ToArray() ?? [];
        if (printingList.Any(printing => printing is null || printing.CardId != id))
        {
            throw new ArgumentException("Every printing must belong to this card.", nameof(printings));
        }

        if (printingList.Select(printing => printing.Id).Distinct().Count() != printingList.Length)
        {
            throw new ArgumentException("Printing IDs must be unique within a card.", nameof(printings));
        }

        Id = id;
        Name = name.Trim();
        OracleText = oracleText?.Trim() ?? string.Empty;
        HasOracleText = oracleText is not null;
        TypeLine = string.IsNullOrWhiteSpace(typeLine) ? null : typeLine.Trim();
        _faces = Array.AsReadOnly(faceList);
        _printings = Array.AsReadOnly(printingList);
    }

    public CardId Id { get; }

    public string Name { get; }

    public string OracleText { get; }

    public bool HasOracleText { get; }

    public string? TypeLine { get; }

    public IReadOnlyList<CardFace> Faces => _faces;

    public IReadOnlyList<CardPrinting> Printings => _printings;
}
