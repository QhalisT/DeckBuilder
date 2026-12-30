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
    }

    [Fact]
    public void Search_rejects_an_unknown_legality_format()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CardSearchCriteria(["Seal"], legalityFormat: (CardLegalityFormat)999));
    }
}
