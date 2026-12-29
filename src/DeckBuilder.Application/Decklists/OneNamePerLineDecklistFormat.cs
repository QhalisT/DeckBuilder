using System.Text;

namespace DeckBuilder.Application.Decklists;

public sealed class OneNamePerLineDecklistFormat : IDecklistFormat
{
    public const string Id = "one-name-per-line";

    public string FormatId => Id;

    public bool IncludeFormatTagOnExport => false;

    public DecklistParseResult Parse(IReadOnlyList<DecklistLine> lines)
    {
        var entries = new List<DecklistEntry>();
        foreach (var line in lines)
        {
            var name = line.Text.Trim();
            if (name.Length > 0)
            {
                entries.Add(new DecklistEntry(name, 1, line.Number));
            }
        }

        return new DecklistParseResult(FormatId, entries, []);
    }

    public string Format(IReadOnlyList<DecklistExportEntry> entries)
    {
        var output = new StringBuilder();
        foreach (var entry in entries)
        {
            for (var copy = 0; copy < entry.Quantity; copy++)
            {
                output.AppendLine(entry.CardName);
            }
        }

        return output.ToString();
    }
}
