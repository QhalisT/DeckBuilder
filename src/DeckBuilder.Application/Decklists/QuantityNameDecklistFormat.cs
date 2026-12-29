using System.Globalization;
using System.Text;

namespace DeckBuilder.Application.Decklists;

public sealed class QuantityNameDecklistFormat : IDecklistFormat
{
    public const string Id = "quantity-name";

    public string FormatId => Id;

    public bool IncludeFormatTagOnExport => false;

    public DecklistParseResult Parse(IReadOnlyList<DecklistLine> lines)
    {
        var entries = new List<DecklistEntry>();
        var errors = new List<DecklistIssue>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line.Text))
            {
                continue;
            }

            if (!TryParseQuantityAndName(line.Text, out var quantity, out var cardName))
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
            output.Append(entry.Quantity.ToString(CultureInfo.InvariantCulture))
                .Append(' ')
                .AppendLine(entry.CardName);
        }

        return output.ToString();
    }

    internal static bool HasQuantityAndName(DecklistLine line) =>
        TryParseQuantityAndName(line.Text, out _, out _);

    internal static bool TryParseQuantityAndName(string line, out int quantity, out string cardName)
    {
        quantity = 0;
        cardName = string.Empty;
        var content = line.Trim();
        var separator = content.IndexOfAny([' ', '\t']);
        if (separator <= 0 ||
            !int.TryParse(content.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out quantity) ||
            quantity <= 0)
        {
            return false;
        }

        cardName = content[(separator + 1)..].Trim();
        return cardName.Length > 0;
    }
}
