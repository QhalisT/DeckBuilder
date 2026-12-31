using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Domain.Decks;

public sealed record CardSnapshot
{
    public CardSnapshot(string name, IReadOnlyList<string> faceNames, string? typeLine = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(faceNames);
        if (faceNames.Count == 0 || faceNames.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A card snapshot must contain at least one named face.", nameof(faceNames));
        }

        Name = name.Trim();
        FaceNames = Array.AsReadOnly(faceNames.Select(faceName => faceName.Trim()).ToArray());
        TypeLine = string.IsNullOrWhiteSpace(typeLine) ? null : typeLine.Trim();
    }

    public string Name { get; }

    public IReadOnlyList<string> FaceNames { get; }

    public string? TypeLine { get; }

    public static CardSnapshot FromCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new CardSnapshot(card.Name, card.Faces.Select(face => face.Name).ToArray(), card.TypeLine);
    }
}
