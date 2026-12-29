namespace DeckBuilder.Application.Decklists;

public interface IDecklistFormat
{
    string FormatId { get; }

    bool IncludeFormatTagOnExport { get; }

    DecklistParseResult Parse(IReadOnlyList<DecklistLine> lines);

    string Format(IReadOnlyList<DecklistExportEntry> entries);
}
