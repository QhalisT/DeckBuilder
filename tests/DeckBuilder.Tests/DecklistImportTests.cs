using DeckBuilder.Application.Decklists;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class DecklistImportTests
{
    [Fact]
    public void Deskstats_tag_routes_to_importer_and_ignores_blank_and_comment_lines()
    {
        var result = CreateService().Parse(
            "[deskstats]\r\n// Example deck\r\n\r\n2 Lightning Bolt\r\n  // Side note\r\n1 Seal of Fire");

        Assert.True(result.IsSuccess);
        Assert.Equal(DeskstatsDecklistFormat.Id, result.FormatId);
        Assert.Collection(
            result.Entries,
            entry =>
            {
                Assert.Equal("Lightning Bolt", entry.CardName);
                Assert.Equal(2, entry.Quantity);
                Assert.Equal(4, entry.SourceLine);
            },
            entry =>
            {
                Assert.Equal("Seal of Fire", entry.CardName);
                Assert.Equal(1, entry.Quantity);
                Assert.Equal(6, entry.SourceLine);
            });
    }

    [Fact]
    public void Deskstats_can_be_selected_for_an_untagged_file()
    {
        var result = CreateService().Parse("// Deckstats export\n3 Counterspell", DeskstatsDecklistFormat.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(DeskstatsDecklistFormat.Id, result.FormatId);
        Assert.Equal(3, Assert.Single(result.Entries).Quantity);
    }

    [Fact]
    public void Untagged_comment_lines_detect_deskstats_format()
    {
        var result = CreateService().Parse("// Deck\n1 Island\n");

        Assert.True(result.IsSuccess);
        Assert.Equal(DeskstatsDecklistFormat.Id, result.FormatId);
        Assert.Equal("Island", Assert.Single(result.Entries).CardName);
    }

    [Fact]
    public void Untagged_quantity_name_format_is_detected()
    {
        var result = CreateService().Parse("4 Lightning Bolt\n1 Seal of Fire");

        Assert.True(result.IsSuccess);
        Assert.Equal(QuantityNameDecklistFormat.Id, result.FormatId);
        Assert.Equal([4, 1], result.Entries.Select(entry => entry.Quantity));
    }

    [Fact]
    public void Untagged_one_name_per_line_format_is_detected()
    {
        var result = CreateService().Parse("Lightning Bolt\nSeal of Fire");

        Assert.True(result.IsSuccess);
        Assert.Equal(OneNamePerLineDecklistFormat.Id, result.FormatId);
        Assert.All(result.Entries, entry => Assert.Equal(1, entry.Quantity));
    }

    [Fact]
    public void Mixed_untagged_syntax_requires_explicit_format_selection()
    {
        var result = CreateService().Parse("4 Lightning Bolt\nSeal of Fire");

        Assert.False(result.IsSuccess);
        var error = Assert.Single(result.Errors);
        Assert.Equal(2, error.Line);
        Assert.Contains("Select a format explicitly", error.Message);
    }

    [Fact]
    public void Unknown_tag_returns_a_line_specific_error_without_falling_back()
    {
        var result = CreateService().Parse("[future-format]\n2 Lightning Bolt");

        Assert.False(result.IsSuccess);
        Assert.Equal(1, Assert.Single(result.Errors).Line);
    }

    [Fact]
    public void Explicit_format_must_match_a_present_tag()
    {
        var result = CreateService().Parse("[deskstats]\n1 Island", QuantityNameDecklistFormat.Id);

        Assert.False(result.IsSuccess);
        Assert.Contains("not 'quantity-name'", Assert.Single(result.Errors).Message);
    }

    [Fact]
    public void Invalid_deskstats_card_lines_are_reported_with_their_line_number()
    {
        var result = CreateService().Parse("[deskstats]\n// comment\nIsland");

        Assert.False(result.IsSuccess);
        Assert.Equal(3, Assert.Single(result.Errors).Line);
    }

    [Fact]
    public void Deskstats_export_includes_a_format_tag_and_round_trips()
    {
        var registry = CreateRegistry();
        var format = registry.GetRequired(DeskstatsDecklistFormat.Id);
        var entries = new[] { new DecklistExportEntry("Lightning Bolt", 4) };
        var text = $"[{format.FormatId}]{Environment.NewLine}{format.Format(entries)}";

        var parsed = new DecklistImportService(registry).Parse(text);

        Assert.True(parsed.IsSuccess);
        Assert.Equal(entries[0].CardName, Assert.Single(parsed.Entries).CardName);
        Assert.Equal(4, parsed.Entries[0].Quantity);
    }

    private static DecklistImportService CreateService() => new(CreateRegistry());

    private static DecklistFormatRegistry CreateRegistry() =>
        new([
            new OneNamePerLineDecklistFormat(),
            new QuantityNameDecklistFormat(),
            new DeskstatsDecklistFormat()
        ]);
}
