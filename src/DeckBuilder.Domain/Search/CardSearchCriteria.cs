using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Domain.Search;

public sealed class CardSearchCriteria
{
    private readonly IReadOnlyList<string> _searchTerms;

    public CardSearchCriteria(
        IEnumerable<string> searchTerms,
        CardSearchField searchField = CardSearchField.CardName,
        SearchTermCombination termCombination = SearchTermCombination.Any,
        CardLegalityFormat? legalityFormat = null)
    {
        ArgumentNullException.ThrowIfNull(searchTerms);
        if (!Enum.IsDefined(searchField))
        {
            throw new ArgumentOutOfRangeException(nameof(searchField));
        }

        if (!Enum.IsDefined(termCombination))
        {
            throw new ArgumentOutOfRangeException(nameof(termCombination));
        }

        if (legalityFormat is not null && !Enum.IsDefined(legalityFormat.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(legalityFormat));
        }

        var terms = searchTerms
            .Select(term => string.IsNullOrWhiteSpace(term)
                ? throw new ArgumentException("Search terms cannot be empty.", nameof(searchTerms))
                : term.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (terms.Length == 0)
        {
            throw new ArgumentException("At least one search term is required.", nameof(searchTerms));
        }

        _searchTerms = Array.AsReadOnly(terms);
        SearchField = searchField;
        TermCombination = termCombination;
        LegalityFormat = legalityFormat;
    }

    public IReadOnlyList<string> SearchTerms => _searchTerms;

    public CardSearchField SearchField { get; }

    public SearchTermCombination TermCombination { get; }

    public CardLegalityFormat? LegalityFormat { get; }

    public bool MatchesName(string cardName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardName);
        return SearchField == CardSearchField.CardName && MatchesText(cardName);
    }

    public bool Matches(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var searchableText = SearchField switch
        {
            CardSearchField.CardName => card.Name,
            CardSearchField.RulesText => card.OracleText,
            _ => throw new InvalidOperationException("The search criteria contain an unknown search field.")
        };
        return MatchesText(searchableText);
    }

    private bool MatchesText(string text)
    {
        bool Matches(string term) => text.Contains(term, StringComparison.OrdinalIgnoreCase);

        return TermCombination switch
        {
            SearchTermCombination.Any => _searchTerms.Any(Matches),
            SearchTermCombination.All => _searchTerms.All(Matches),
            _ => throw new InvalidOperationException("The search criteria contain an unknown term combination.")
        };
    }
}
