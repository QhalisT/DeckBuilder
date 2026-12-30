using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Pdf;

public interface IDeckPdfExporter
{
    Task<Stream> ExportAsync(Deck deck, CancellationToken cancellationToken = default);
}
