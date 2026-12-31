using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Domain.Search;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class DomainModelTests
{
    [Fact]
    public void Card_requires_at_least_one_face()
    {
        var cardId = new CardId("card-1");

        Assert.Throws<ArgumentException>(() => new Card(cardId, "Example", []));
    }

    [Fact]
    public void Card_rejects_a_face_that_belongs_to_another_card()
    {
        var cardId = new CardId("card-1");
        var otherCardId = new CardId("card-2");
        var face = new CardFace(new CardFaceId(otherCardId, 0), "Other Face");

        Assert.Throws<ArgumentException>(() => new Card(cardId, "Example", [face]));
    }

    [Theory]
    [InlineData("Basic Land — Forest", new[] { "Basic" })]
    [InlineData("Basic Snow Land — Island", new[] { "Basic", "Snow" })]
    [InlineData("Legendary Artifact Creature — Elf", new[] { "Legendary" })]
    [InlineData("Land — Mountain Forest", new string[0])]
    [InlineData("Creature — Legendary Snow", new string[0])]
    [InlineData("Legendary Creature — Elf // legendary Snow Land", new[] { "Legendary", "Snow" })]
    public void Type_line_extracts_supertypes_from_all_faces(string typeLine, string[] expected)
    {
        Assert.Equal(expected, CardTypeLine.GetSupertypes(typeLine));
    }

    [Fact]
    public void Unknown_type_line_has_unknown_supertypes()
    {
        Assert.Null(CardTypeLine.GetSupertypes(null));
        Assert.Null(CardTypeLine.GetSupertypes(" "));
    }

    [Fact]
    public void Card_rejects_a_printing_that_belongs_to_another_card()
    {
        var cardId = new CardId("card-1");
        var otherCardId = new CardId("card-2");
        var printing = new CardPrinting(
            new CardPrintingId(otherCardId, "printing-1"),
            "tst",
            "1",
            "en");

        Assert.Throws<ArgumentException>(() => new Card(
            cardId,
            "Example",
            [new CardFace(new CardFaceId(cardId, 0), "Example")],
            [printing]));
    }

    [Fact]
    public void Face_identity_includes_card_id_and_face_index()
    {
        var cardId = new CardId("card-1");
        var otherCardId = new CardId("card-2");

        Assert.NotEqual(new CardFaceId(cardId, 0), new CardFaceId(cardId, 1));
        Assert.NotEqual(new CardFaceId(cardId, 0), new CardFaceId(otherCardId, 0));
    }

    [Fact]
    public void Deck_entry_requires_a_positive_quantity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeckEntry(new CardId("card-1"), 0));
    }

    [Fact]
    public void Deck_add_merges_matching_entries_but_keeps_printings_separate()
    {
        var cardId = new CardId("card-1");
        var firstPrinting = new CardPrintingId(cardId, "printing-1");
        var secondPrinting = new CardPrintingId(cardId, "printing-2");
        var deck = new Deck(new DeckId("deck-1"), "Test deck")
            .AddCard(cardId, 2, firstPrinting)
            .AddCard(cardId, 3, firstPrinting)
            .AddCard(cardId, 1, secondPrinting);

        Assert.Collection(
            deck.Entries,
            entry =>
            {
                Assert.Equal(firstPrinting, entry.PrintingId);
                Assert.Equal(5, entry.Quantity);
            },
            entry =>
            {
                Assert.Equal(secondPrinting, entry.PrintingId);
                Assert.Equal(1, entry.Quantity);
            });
    }

    [Fact]
    public void Deck_card_metadata_is_preserved_when_quantities_change()
    {
        var cardId = new CardId("card-1");
        var card = new Card(
            cardId,
            "Transforming card",
            [
                new CardFace(new CardFaceId(cardId, 0), "Front face"),
                new CardFace(new CardFaceId(cardId, 1), "Back face")
            ]);

        var deck = new Deck(new DeckId("deck-1"), "Test deck")
            .AddCard(card, 2)
            .AddCard(card, 1)
            .SetQuantity(cardId, 3);

        var entry = Assert.Single(deck.Entries);
        Assert.Equal(3, entry.Quantity);
        Assert.Equal("Transforming card", entry.Snapshot?.Name);
        Assert.Equal(["Front face", "Back face"], entry.Snapshot?.FaceNames);
    }

    [Fact]
    public void Deck_tracks_at_most_two_distinct_commanders_through_edits()
    {
        var first = new CardId("card-1");
        var second = new CardId("card-2");
        var third = new CardId("card-3");
        var printing = new CardPrintingId(first, "printing-1");
        var deck = new Deck(new DeckId("deck-1"), "Deck")
            .AddCard(first)
            .AddCard(first, printingId: printing)
            .AddCard(second)
            .AddCard(third)
            .SetCommander(first, true, printing)
            .SetCommander(second, true)
            .Rename("Renamed")
            .AddCard(first, printingId: printing)
            .SetQuantity(first, 3, printing);

        Assert.Equal(2, deck.Entries.Count(entry => entry.IsCommander));
        Assert.True(deck.Entries.Single(entry => entry.PrintingId == printing).IsCommander);
        Assert.Throws<ArgumentException>(() => deck.SetCommander(third, true));
        Assert.Throws<ArgumentException>(() => deck.SetCommander(first, true));
        Assert.Throws<KeyNotFoundException>(() => deck.SetCommander(new CardId("missing"), true));

        var changed = deck.SetCommander(second, false).SetCommander(third, true).RemoveCard(first, printing);
        Assert.Single(changed.Entries, entry => entry.IsCommander);
        Assert.True(changed.Entries.Single(entry => entry.CardId == third).IsCommander);
        Assert.Equal(2, deck.Entries.Count(entry => entry.IsCommander));
    }

    [Fact]
    public void Deck_constructor_rejects_invalid_commander_selections()
    {
        var first = new CardId("card-1");
        var duplicate = new CardPrintingId(first, "printing-1");
        Assert.Throws<ArgumentException>(() => new Deck(new DeckId("deck-1"), "Deck",
        [
            new DeckEntry(first, 1, isCommander: true),
            new DeckEntry(first, 1, duplicate, isCommander: true)
        ]));
        Assert.Throws<ArgumentException>(() => new Deck(new DeckId("deck-1"), "Deck",
        [
            new DeckEntry(first, 1, isCommander: true),
            new DeckEntry(new CardId("card-2"), 1, isCommander: true),
            new DeckEntry(new CardId("card-3"), 1, isCommander: true)
        ]));
    }

    [Fact]
    public void Search_matches_any_name_term_by_default_case_insensitively()
    {
        var criteria = new CardSearchCriteria(["Seal", "Edict"]);

        Assert.True(criteria.MatchesName("Seal of Fire"));
        Assert.True(criteria.MatchesName("Chainer's Edict"));
        Assert.False(criteria.MatchesName("Counterspell"));
    }

    [Fact]
    public void Search_can_require_all_name_terms()
    {
        var criteria = new CardSearchCriteria(["Seal", "Order"], termCombination: SearchTermCombination.All);

        Assert.True(criteria.MatchesName("Seal of the New Order"));
        Assert.False(criteria.MatchesName("Seal of Fire"));
    }

    [Fact]
    public void Search_matches_rules_text_instead_of_card_name()
    {
        var cardId = new CardId("card-1");
        var card = new Card(
            cardId,
            "Seal of Fire",
            [new CardFace(new CardFaceId(cardId, 0), "Seal of Fire")],
            oracleText: "Deals 2 damage to any target.");
        var criteria = new CardSearchCriteria(["damage"], CardSearchField.RulesText);

        Assert.True(criteria.Matches(card));
        Assert.False(new CardSearchCriteria(["damage"]).Matches(card));
        Assert.False(new CardSearchCriteria(["Seal of Fire"], CardSearchField.RulesText).Matches(card));
    }

    [Fact]
    public void Search_rejects_empty_terms()
    {
        Assert.Throws<ArgumentException>(() => new CardSearchCriteria(["Seal", " "]));
        Assert.Throws<ArgumentException>(() => new CardSearchCriteria([]));
        Assert.Throws<ArgumentException>(() => new CardSearchCriteria(
            [" "], cardType: CardType.Creature));
    }

    [Theory]
    [InlineData(SearchTermCombination.Any, CardSearchField.CardName)]
    [InlineData(SearchTermCombination.All, CardSearchField.RulesText)]
    public void Search_with_only_a_type_matches_all_cards_of_that_type(
        SearchTermCombination combination, CardSearchField field)
    {
        var id = new CardId("card-1");
        var face = new CardFace(new CardFaceId(id, 0), "Example");
        var creature = new Card(id, "Example", [face], typeLine: "Artifact Creature — Golem");
        var land = new Card(id, "Example", [face], typeLine: "Land");
        var criteria = new CardSearchCriteria([], field, combination,
            CardLegalityFormat.Modern, CardType.Creature);

        Assert.True(criteria.Matches(creature));
        Assert.False(criteria.Matches(land));
        Assert.False(criteria.Matches(new Card(id, "Example", [face])));
    }

    [Fact]
    public void Search_rejects_an_unknown_legality_format()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CardSearchCriteria(["Seal"], legalityFormat: (CardLegalityFormat)999));
    }

    [Theory]
    [InlineData(CardType.Artifact, true)]
    [InlineData(CardType.Creature, true)]
    [InlineData(CardType.Land, true)]
    [InlineData(CardType.Plane, false)]
    [InlineData(CardType.Enchantment, false)]
    [InlineData(CardType.Any, true)]
    public void Search_matches_card_types_on_either_face_but_not_subtypes(CardType type, bool expected)
    {
        var id = new CardId("card-1");
        var card = new Card(id, "Example",
            [new CardFace(new CardFaceId(id, 0), "Example")],
            typeLine: "Artifact Creature — Enchantment Plane // Land — Forest");

        Assert.Equal(expected, new CardSearchCriteria(["Example"], cardType: type).Matches(card));
    }

    [Fact]
    public void Unknown_type_matches_any_but_not_a_specific_type_and_tribal_matches_kindred()
    {
        var id = new CardId("card-1");
        var face = new CardFace(new CardFaceId(id, 0), "Example");
        var unknown = new Card(id, "Example", [face]);
        var tribal = new Card(id, "Example", [face], typeLine: "Tribal Instant — Faerie");

        Assert.True(new CardSearchCriteria(["Example"]).Matches(unknown));
        Assert.False(new CardSearchCriteria(["Example"], cardType: CardType.Creature).Matches(unknown));
        Assert.True(new CardSearchCriteria(["Example"], cardType: CardType.Kindred).Matches(tribal));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CardSearchCriteria(["Example"], cardType: (CardType)999));
    }

    [Fact]
    public void Adding_card_with_unknown_type_preserves_existing_snapshot_type()
    {
        var id = new CardId("card-1");
        var face = new CardFace(new CardFaceId(id, 0), "Example");
        var deck = new Deck(new DeckId("deck-1"), "Deck")
            .AddCard(new Card(id, "Example", [face], typeLine: "Creature — Wizard"))
            .AddCard(new Card(id, "Example", [face]));

        Assert.Equal("Creature — Wizard", Assert.Single(deck.Entries).Snapshot?.TypeLine);
    }
}
