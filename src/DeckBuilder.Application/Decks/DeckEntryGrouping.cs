using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Decks;

public enum DeckEntryGroup
{
    Commanders,
    Planeswalkers,
    Creatures,
    Artifacts,
    Enchantments,
    Instants,
    Sorceries,
    Other,
    Lands
}

public static class DeckEntryGrouping
{
    public static DeckEntryGroup GetGroup(DeckEntry entry, string? typeLine)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsCommander)
        {
            return DeckEntryGroup.Commanders;
        }

        if (CardTypeLine.ContainsCardType(typeLine, CardType.Land))
        {
            return DeckEntryGroup.Lands;
        }

        foreach (var (type, group) in OrderedTypes)
        {
            if (CardTypeLine.ContainsCardType(typeLine, type))
            {
                return group;
            }
        }

        return DeckEntryGroup.Other;
    }

    public static IEnumerable<DeckEntry> Order(
        IEnumerable<DeckEntry> entries,
        Func<DeckEntry, string> getName,
        Func<DeckEntry, string?> getTypeLine)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(getName);
        ArgumentNullException.ThrowIfNull(getTypeLine);
        return entries
            .OrderBy(entry => GetGroup(entry, getTypeLine(entry)))
            .ThenBy(getName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(getName, StringComparer.Ordinal);
    }

    public static Deck OrderDeck(
        Deck deck,
        Func<DeckEntry, string> getName,
        Func<DeckEntry, string?> getTypeLine)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return new Deck(deck.Id, deck.Name, Order(deck.Entries, getName, getTypeLine));
    }

    private static readonly (CardType Type, DeckEntryGroup Group)[] OrderedTypes =
    [
        (CardType.Planeswalker, DeckEntryGroup.Planeswalkers),
        (CardType.Creature, DeckEntryGroup.Creatures),
        (CardType.Artifact, DeckEntryGroup.Artifacts),
        (CardType.Enchantment, DeckEntryGroup.Enchantments),
        (CardType.Instant, DeckEntryGroup.Instants),
        (CardType.Sorcery, DeckEntryGroup.Sorceries)
    ];
}
