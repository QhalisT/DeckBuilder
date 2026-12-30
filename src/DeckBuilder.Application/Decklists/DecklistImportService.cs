namespace DeckBuilder.Application.Decklists;

public sealed class DecklistImportService(DecklistFormatRegistry registry)
{
    public DecklistParseResult Parse(string text, string? selectedFormatId = null)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        var lines = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select((line, index) => new DecklistLine(index + 1, line))
            .ToArray();

        var tag = ReadFormatTag(lines[0].Text);
        if (tag is not null)
        {
            if (selectedFormatId is not null &&
                !tag.Equals(selectedFormatId, StringComparison.OrdinalIgnoreCase))
            {
                return Failure(selectedFormatId, 1, $"The file declares '{tag}', not '{selectedFormatId}'.");
            }

            if (!registry.TryGet(tag, out var taggedFormat))
            {
                return Failure(tag, 1, $"Decklist format '{tag}' is not registered.");
            }

            return taggedFormat!.Parse(lines[1..]);
        }

        if (selectedFormatId is not null)
        {
            if (!registry.TryGet(selectedFormatId, out var selectedFormat))
            {
                return Failure(selectedFormatId, 1, $"Decklist format '{selectedFormatId}' is not registered.");
            }

            return selectedFormat!.Parse(lines);
        }

        var formatId = DetectLegacyFormat(lines);
        if (formatId is null)
        {
            var conflictingLine = lines.First(line =>
                !string.IsNullOrWhiteSpace(line.Text) &&
                !QuantityNameDecklistFormat.HasQuantityAndName(line));
            return Failure(
                "undetermined",
                conflictingLine.Number,
                "The untagged file mixes quantity-prefixed and plain card-name lines. Select a format explicitly.");
        }

        return registry.GetRequired(formatId).Parse(lines);
    }

    private static string? ReadFormatTag(string firstLine)
    {
        var candidate = firstLine.Trim();
        if (candidate.Length < 3 || candidate[0] != '[' || candidate[^1] != ']')
        {
            return null;
        }

        var formatId = candidate[1..^1];
        return formatId.Length > 0 && formatId.All(character =>
            char.IsAsciiLetterOrDigit(character) || character == '-')
            ? formatId
            : null;
    }

    private static string? DetectLegacyFormat(IReadOnlyList<DecklistLine> lines)
    {
        if (lines.Any(line => line.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)))
        {
            return DeckstatsDecklistFormat.Id;
        }

        var contentLines = lines.Where(line => !string.IsNullOrWhiteSpace(line.Text)).ToArray();
        if (contentLines.Length > 0 && contentLines.All(QuantityNameDecklistFormat.HasQuantityAndName))
        {
            return QuantityNameDecklistFormat.Id;
        }

        if (contentLines.Any(QuantityNameDecklistFormat.HasQuantityAndName))
        {
            return null;
        }

        return OneNamePerLineDecklistFormat.Id;
    }

    private static DecklistParseResult Failure(string formatId, int line, string message) =>
        new(formatId, [], [new DecklistIssue(line, message)]);
}
