using System.Text;

namespace DeckBuilder.Application.Search;

public static class CardSearchTermParser
{
    public static IReadOnlyList<string> Parse(string searchText)
    {
        ArgumentNullException.ThrowIfNull(searchText);

        var terms = new List<string>();
        var currentTerm = new StringBuilder();
        var insideQuotes = false;

        void AddTerm()
        {
            var term = currentTerm.ToString().Trim();
            if (term.Length > 0)
            {
                terms.Add(term);
            }

            currentTerm.Clear();
        }

        for (var index = 0; index < searchText.Length; index++)
        {
            var character = searchText[index];
            if (character == '"')
            {
                if (insideQuotes && index + 1 < searchText.Length && searchText[index + 1] == '"')
                {
                    currentTerm.Append('"');
                    index++;
                }
                else
                {
                    insideQuotes = !insideQuotes;
                }

                continue;
            }

            if (!insideQuotes && (char.IsWhiteSpace(character) || character is ',' or '|'))
            {
                AddTerm();
                continue;
            }

            currentTerm.Append(character);
        }

        if (insideQuotes)
        {
            throw new ArgumentException("Search terms must have matching quotation marks.", nameof(searchText));
        }

        AddTerm();
        return terms;
    }
}
