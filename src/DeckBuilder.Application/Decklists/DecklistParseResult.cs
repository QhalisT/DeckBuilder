namespace DeckBuilder.Application.Decklists;

public sealed record DecklistParseResult(
    string FormatId,
    IReadOnlyList<DecklistEntry> Entries,
    IReadOnlyList<DecklistIssue> Errors)
{
    public bool IsSuccess => Errors.Count == 0;
}
