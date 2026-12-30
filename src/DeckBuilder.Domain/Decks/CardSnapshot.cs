using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Domain.Decks;

public sealed record CardSnapshot
{
    public CardSnapshot(string name, IReadOnlyList<string> faceNames)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(faceNames);
        if (faceNames.Count == 0 || faceNames.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A card snapshot must contain at least one named face.", nameof(faceNames));
        }

        Name = name.Trim();
        FaceNames = Array.AsReadOnly(faceNames.Select(faceName => faceName.Trim()).ToArray());
    }

    public string Name { get; }

    public IReadOnlyList<string> FaceNames { get; }

    public static CardSnapshot FromCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new CardSnapshot(card.Name, card.Faces.Select(face => face.Name).ToArray());
    }
}
