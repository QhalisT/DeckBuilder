namespace DeckBuilder.Domain.Cards;

public static class CardTypeLine
{
    private static readonly string[] Supertypes = ["Basic", "Legendary", "Ongoing", "Snow", "World"];

    public static bool ContainsCardType(string? typeLine, CardType cardType)
    {
        if (typeLine is null)
        {
            return false;
        }

        return typeLine.Split("//", StringSplitOptions.TrimEntries)
            .SelectMany(face => face.Split('—', 2)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Any(type => type.Equals(cardType.ToString(), StringComparison.OrdinalIgnoreCase) ||
                (cardType == CardType.Kindred && type.Equals("Tribal", StringComparison.OrdinalIgnoreCase)));
    }

    public static IReadOnlyList<string>? GetSupertypes(string? typeLine)
    {
        if (string.IsNullOrWhiteSpace(typeLine))
        {
            return null;
        }

        var result = new List<string>();
        foreach (var face in typeLine.Split("//", StringSplitOptions.TrimEntries))
        {
            foreach (var word in face.Split('—', 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var supertype = Supertypes.FirstOrDefault(value =>
                    value.Equals(word, StringComparison.OrdinalIgnoreCase));
                if (supertype is not null && !result.Contains(supertype))
                {
                    result.Add(supertype);
                }
            }
        }

        return result.AsReadOnly();
    }
}
