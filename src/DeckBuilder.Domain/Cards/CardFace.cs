namespace DeckBuilder.Domain.Cards;

public sealed record CardFace
{
    public CardFace(CardFaceId id, string name)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Id = id;
        Name = name.Trim();
    }

    public CardFaceId Id { get; }

    public string Name { get; }
}
