using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Decklists;

public sealed class DecklistExportService(DecklistFormatRegistry registry)
{
    public Task<string> ExportAsync(
        Deck deck,
        string formatId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deck);
        cancellationToken.ThrowIfCancellationRequested();
        var format = registry.GetRequired(formatId);
        var entries = new List<DecklistExportEntry>(deck.Entries.Count);
        foreach (var deckEntry in deck.Entries)
        {
            var snapshot = deckEntry.Snapshot
                ?? throw new InvalidDataException(
                    $"Card '{deckEntry.CardId}' has no saved card metadata for offline decklist export.");
            entries.Add(new DecklistExportEntry(snapshot.Name, deckEntry.Quantity));
        }

        var content = format.Format(entries);
        var export = format.IncludeFormatTagOnExport
            ? $"[{format.FormatId}]{Environment.NewLine}{content}"
            : content;
        return Task.FromResult(export);
    }
}
