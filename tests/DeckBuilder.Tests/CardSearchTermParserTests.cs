using DeckBuilder.Application.Search;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class CardSearchTermParserTests
{
    [Fact]
    public void Parse_keeps_quoted_multiword_terms_together()
    {
        var terms = CardSearchTermParser.Parse("Seal, \"Seal of Fire\" | Lightning\nBolt");

        Assert.Equal(["Seal", "Seal of Fire", "Lightning", "Bolt"], terms);
    }

    [Fact]
    public void Parse_splits_unquoted_whitespace_but_preserves_quoted_phrases_and_escaped_quotes()
    {
        var terms = CardSearchTermParser.Parse("seal\tof fire \"Seal of Fire\" \"say \"\"hello\"\"\"");

        Assert.Equal(["seal", "of", "fire", "Seal of Fire", "say \"hello\""], terms);
    }

    [Fact]
    public void Parse_keeps_separators_inside_quotes_as_part_of_the_term()
    {
        var terms = CardSearchTermParser.Parse("\"Name, with | separators\"");

        Assert.Equal(["Name, with | separators"], terms);
    }

    [Fact]
    public void Parse_rejects_unmatched_quotes()
    {
        Assert.Throws<ArgumentException>(() => CardSearchTermParser.Parse("\"Seal of Fire"));
    }
}
