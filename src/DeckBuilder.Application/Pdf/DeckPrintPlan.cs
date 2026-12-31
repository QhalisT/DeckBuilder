using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Pdf;

public sealed record DeckPrintPlan(
    IReadOnlyList<DeckEntry> Entries,
    long? ImageCount,
    IReadOnlyList<DeckEntry> MissingMetadata)
{
    public static DeckPrintPlan Create(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var entries = new List<DeckEntry>();
        var missingMetadata = new List<DeckEntry>();
        long imageCount = 0;
        foreach (var entry in deck.Entries)
        {
            var snapshot = entry.Snapshot;
            if (snapshot?.TypeLine is null)
            {
                missingMetadata.Add(entry);
                continue;
            }

            var isBasicLand = snapshot.TypeLine.Split("//", StringSplitOptions.TrimEntries)
                .Any(face =>
                    CardTypeLine.ContainsCardType(face, CardType.Land) &&
                    CardTypeLine.GetSupertypes(face)?.Contains("Basic") == true);
            if (isBasicLand)
            {
                continue;
            }

            entries.Add(entry);
            imageCount = checked(imageCount + (long)entry.Quantity * snapshot.FaceNames.Count);
        }

        return new DeckPrintPlan(
            entries.AsReadOnly(),
            missingMetadata.Count == 0 ? imageCount : null,
            missingMetadata.AsReadOnly());
    }
}
