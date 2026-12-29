using DeckBuilder.Application.Cards;
using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Decklists;

public sealed class DecklistExportService(
    DecklistFormatRegistry registry,
    ICardCatalog cardCatalog)
{
    public async Task<string> ExportAsync(
        Deck deck,
        string formatId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var format = registry.GetRequired(formatId);
        var entries = new List<DecklistExportEntry>(deck.Entries.Count);
        foreach (var deckEntry in deck.Entries)
        {
            var card = await cardCatalog.GetByIdAsync(deckEntry.CardId, cancellationToken)
                ?? throw new InvalidDataException(
                    $"Card '{deckEntry.CardId}' could not be resolved for decklist export.");
            entries.Add(new DecklistExportEntry(card.Name, deckEntry.Quantity));
        }

        var content = format.Format(entries);
        return format.IncludeFormatTagOnExport
            ? $"[{format.FormatId}]{Environment.NewLine}{content}"
            : content;
    }
}
