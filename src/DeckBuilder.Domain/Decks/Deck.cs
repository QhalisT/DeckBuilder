using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Domain.Decks;

public sealed class Deck
{
    private readonly IReadOnlyList<DeckEntry> _entries;

    public Deck(DeckId id, string name, IEnumerable<DeckEntry>? entries = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var entryList = entries?.ToArray() ?? [];
        if (entryList.Any(entry => entry is null))
        {
            throw new ArgumentException("Deck entries cannot contain null values.", nameof(entries));
        }

        var keys = entryList.Select(entry => (entry.CardId, entry.PrintingId)).ToArray();
        if (keys.Distinct().Count() != keys.Length)
        {
            throw new ArgumentException("A deck cannot contain duplicate card and printing entries.", nameof(entries));
        }

        var commanders = entryList.Where(entry => entry.IsCommander).ToArray();
        if (commanders.Length > 2)
        {
            throw new ArgumentException("A deck may have at most two commanders.", nameof(entries));
        }

        if (commanders.Select(entry => entry.CardId).Distinct().Count() != commanders.Length)
        {
            throw new ArgumentException("The same card cannot be selected as commander more than once.", nameof(entries));
        }

        Id = id;
        Name = name.Trim();
        _entries = Array.AsReadOnly(entryList);
    }

    public DeckId Id { get; }

    public string Name { get; }

    public IReadOnlyList<DeckEntry> Entries => _entries;

    public Deck Rename(string name) => new(Id, name, _entries);

    public Deck AddCard(Card card, int quantity = 1, CardPrintingId? printingId = null)
    {
        ArgumentNullException.ThrowIfNull(card);
        return AddCard(card.Id, quantity, printingId, CardSnapshot.FromCard(card));
    }

    public Deck AddCard(CardId cardId, int quantity = 1, CardPrintingId? printingId = null) =>
        AddCard(cardId, quantity, printingId, snapshot: null);

    private Deck AddCard(
        CardId cardId,
        int quantity,
        CardPrintingId? printingId,
        CardSnapshot? snapshot)
    {
        var addedEntry = new DeckEntry(cardId, quantity, printingId, snapshot);
        var updatedEntries = _entries.ToList();
        var index = updatedEntries.FindIndex(entry =>
            entry.CardId == addedEntry.CardId && entry.PrintingId == addedEntry.PrintingId);

        if (index < 0)
        {
            updatedEntries.Add(addedEntry);
        }
        else
        {
            var existingEntry = updatedEntries[index];
            var updatedSnapshot = addedEntry.Snapshot ?? existingEntry.Snapshot;
            if (updatedSnapshot is not null && updatedSnapshot.TypeLine is null &&
                existingEntry.Snapshot?.TypeLine is { } existingTypeLine)
            {
                updatedSnapshot = new CardSnapshot(
                    updatedSnapshot.Name, updatedSnapshot.FaceNames, existingTypeLine);
            }

            updatedEntries[index] = new DeckEntry(
                existingEntry.CardId,
                checked(existingEntry.Quantity + addedEntry.Quantity),
                existingEntry.PrintingId,
                updatedSnapshot,
                existingEntry.IsCommander);
        }

        return new Deck(Id, Name, updatedEntries);
    }

    public Deck SetQuantity(CardId cardId, int quantity, CardPrintingId? printingId = null)
    {
        var replacement = new DeckEntry(cardId, quantity, printingId);
        var index = _entries.ToList().FindIndex(entry =>
            entry.CardId == replacement.CardId && entry.PrintingId == replacement.PrintingId);

        if (index < 0)
        {
            throw new KeyNotFoundException("The card is not in this deck.");
        }

        var updatedEntries = _entries.ToList();
        updatedEntries[index] = new DeckEntry(
            replacement.CardId,
            replacement.Quantity,
            replacement.PrintingId,
            updatedEntries[index].Snapshot,
            updatedEntries[index].IsCommander);
        return new Deck(Id, Name, updatedEntries);
    }

    public Deck SetCommander(CardId cardId, bool isCommander, CardPrintingId? printingId = null)
    {
        ArgumentNullException.ThrowIfNull(cardId);
        var updatedEntries = _entries.ToList();
        var index = updatedEntries.FindIndex(entry =>
            entry.CardId == cardId && entry.PrintingId == printingId);
        if (index < 0)
        {
            throw new KeyNotFoundException("The card is not in this deck.");
        }

        var entry = updatedEntries[index];
        updatedEntries[index] = new DeckEntry(
            entry.CardId, entry.Quantity, entry.PrintingId, entry.Snapshot, isCommander);
        return new Deck(Id, Name, updatedEntries);
    }

    public Deck RemoveCard(CardId cardId, CardPrintingId? printingId = null)
    {
        ArgumentNullException.ThrowIfNull(cardId);
        var updatedEntries = _entries
            .Where(entry => entry.CardId != cardId || entry.PrintingId != printingId)
            .ToArray();

        if (updatedEntries.Length == _entries.Count)
        {
            throw new KeyNotFoundException("The card is not in this deck.");
        }

        return new Deck(Id, Name, updatedEntries);
    }
}
