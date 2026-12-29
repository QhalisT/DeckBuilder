using System.Text;

namespace DeckBuilder.Application.Decklists;

public sealed class DeskstatsDecklistFormat : IDecklistFormat
{
    public const string Id = "deskstats";

    public string FormatId => Id;

    public bool IncludeFormatTagOnExport => true;

    public DecklistParseResult Parse(IReadOnlyList<DecklistLine> lines)
    {
        var entries = new List<DecklistEntry>();
        var errors = new List<DecklistIssue>();
        foreach (var line in lines)
        {
            var content = line.Text.Trim();
            if (content.Length == 0 || content.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            if (!QuantityNameDecklistFormat.TryParseQuantityAndName(content, out var quantity, out var cardName))
            {
                errors.Add(new DecklistIssue(
                    line.Number,
                    "Expected a positive card quantity, a space, and a card name."));
                continue;
            }

            entries.Add(new DecklistEntry(cardName, quantity, line.Number));
        }

        return new DecklistParseResult(FormatId, entries, errors);
    }

    public string Format(IReadOnlyList<DecklistExportEntry> entries)
    {
        var output = new StringBuilder();
        foreach (var entry in entries)
        {
            output.Append(entry.Quantity).Append(' ').AppendLine(entry.CardName);
        }

        return output.ToString();
    }
}
