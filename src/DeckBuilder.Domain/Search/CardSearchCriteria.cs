namespace DeckBuilder.Domain.Search;

public sealed class CardSearchCriteria
{
    private readonly IReadOnlyList<string> _nameTerms;

    public CardSearchCriteria(
        IEnumerable<string> nameTerms,
        CardNameMatchMode nameMatchMode = CardNameMatchMode.Contains,
        SearchTermCombination nameTermCombination = SearchTermCombination.Any)
    {
        ArgumentNullException.ThrowIfNull(nameTerms);
        if (!Enum.IsDefined(nameMatchMode))
        {
            throw new ArgumentOutOfRangeException(nameof(nameMatchMode));
        }

        if (!Enum.IsDefined(nameTermCombination))
        {
            throw new ArgumentOutOfRangeException(nameof(nameTermCombination));
        }

        var terms = nameTerms
            .Select(term => string.IsNullOrWhiteSpace(term)
                ? throw new ArgumentException("Search terms cannot be empty.", nameof(nameTerms))
                : term.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (terms.Length == 0)
        {
            throw new ArgumentException("At least one name search term is required.", nameof(nameTerms));
        }

        _nameTerms = Array.AsReadOnly(terms);
        NameMatchMode = nameMatchMode;
        NameTermCombination = nameTermCombination;
    }

    public IReadOnlyList<string> NameTerms => _nameTerms;

    public CardNameMatchMode NameMatchMode { get; }

    public SearchTermCombination NameTermCombination { get; }

    public bool MatchesName(string cardName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardName);

        bool Matches(string term) => NameMatchMode switch
        {
            CardNameMatchMode.Contains => cardName.Contains(term, StringComparison.OrdinalIgnoreCase),
            CardNameMatchMode.Equals => cardName.Equals(term, StringComparison.OrdinalIgnoreCase),
            CardNameMatchMode.StartsWith => cardName.StartsWith(term, StringComparison.OrdinalIgnoreCase),
            _ => throw new InvalidOperationException("The search criteria contain an unknown name match mode.")
        };

        return NameTermCombination switch
        {
            SearchTermCombination.Any => _nameTerms.Any(Matches),
            SearchTermCombination.All => _nameTerms.All(Matches),
            _ => throw new InvalidOperationException("The search criteria contain an unknown term combination.")
        };
    }
}
