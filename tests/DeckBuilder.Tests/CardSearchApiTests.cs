using System.Net;
using System.Text.Json;
using DeckBuilder.Application.Cards;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Search;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class CardSearchApiTests
{
    [Fact]
    public async Task Search_returns_cards_matching_repeated_name_terms()
    {
        var catalog = new FakeCardCatalog(
            CreateCard("card-1", "Seal of the Edict"),
            CreateCard("card-2", "Seal of Fire"));
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/cards/search?name=Seal&name=Edict");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var cards = document.RootElement.EnumerateArray().ToArray();
        Assert.Single(cards);
        Assert.Equal(JsonValueKind.String, cards[0].GetProperty("id").ValueKind);
        Assert.Equal("Seal of the Edict", cards[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Search_splits_words_but_treats_quoted_phrases_as_single_terms()
    {
        var catalog = new FakeCardCatalog(
            CreateCard("card-1", "Seal of Fire"),
            CreateCard("card-2", "Fire of Seal"),
            CreateCard("card-3", "Seal of Ice"));
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var wordsResponse = await client.GetAsync("/api/cards/search?name=seal%20of%20fire");
        Assert.Equal(HttpStatusCode.OK, wordsResponse.StatusCode);
        Assert.Equal(["seal", "of", "fire"], catalog.SearchCalls[0].SearchTerms);
        using var words = JsonDocument.Parse(await wordsResponse.Content.ReadAsStringAsync());
        Assert.Equal(2, words.RootElement.GetArrayLength());

        using var phraseResponse = await client.GetAsync("/api/cards/search?name=%22Seal%20of%20Fire%22");
        Assert.Equal(HttpStatusCode.OK, phraseResponse.StatusCode);
        Assert.Equal(["Seal of Fire"], catalog.SearchCalls[1].SearchTerms);
        using var phrase = JsonDocument.Parse(await phraseResponse.Content.ReadAsStringAsync());
        Assert.Equal("Seal of Fire", Assert.Single(phrase.RootElement.EnumerateArray()).GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("/api/cards/search?name=%22Seal%20of%20Fire")]
    [InlineData("/api/cards/search?name=Seal&combination=Any")]
    [InlineData("/api/cards/search?name=Seal&combination=All")]
    public async Task Search_rejects_unmatched_quotes_and_removed_combination_parameter(string url)
    {
        var catalog = new FakeCardCatalog();
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(catalog.SearchCalls);
    }

    [Fact]
    public async Task Search_passes_optional_legality_format_to_card_catalog()
    {
        var catalog = new FakeCardCatalog(CreateCard("card-1", "Seal of Fire"));
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/cards/search?name=Seal&legality=Modern");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(CardLegalityFormat.Modern, Assert.Single(catalog.SearchCalls).LegalityFormat);
    }

    [Fact]
    public async Task Search_passes_the_selected_search_field_to_card_catalog()
    {
        var catalog = new FakeCardCatalog(
            CreateCard("card-1", "Seal of Fire", "Deals 2 damage to any target."));
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/cards/search?name=damage&field=RulesText");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(CardSearchField.RulesText, Assert.Single(catalog.SearchCalls).SearchField);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Seal of Fire", Assert.Single(document.RootElement.EnumerateArray()).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Search_requires_at_least_one_non_empty_name_term()
    {
        var catalog = new FakeCardCatalog();
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/cards/search?name=%20");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(catalog.SearchCalls);
    }

    [Fact]
    public async Task Search_filters_by_type_and_returns_the_type_line()
    {
        var id = new CardId("card-1");
        var catalog = new FakeCardCatalog(
            new Card(id, "Example", [new CardFace(new CardFaceId(id, 0), "Example")],
                typeLine: "Artifact Creature — Golem"),
            CreateCard("card-2", "Example land"));
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/cards/search?name=Example&type=Creature");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(CardType.Creature, Assert.Single(catalog.SearchCalls).CardType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Artifact Creature — Golem",
            Assert.Single(document.RootElement.EnumerateArray()).GetProperty("typeLine").GetString());
    }

    [Theory]
    [InlineData("/api/cards/search?type=Creature&legality=Modern")]
    [InlineData("/api/cards/search?name=%20&type=Creature&legality=Modern")]
    public async Task Search_accepts_empty_text_with_a_specific_type(string url)
    {
        var id = new CardId("card-1");
        var catalog = new FakeCardCatalog(
            new Card(id, "Example", [new CardFace(new CardFaceId(id, 0), "Example")],
                typeLine: "Creature — Wizard"));
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var criteria = Assert.Single(catalog.SearchCalls);
        Assert.Empty(criteria.SearchTerms);
        Assert.Equal(CardType.Creature, criteria.CardType);
        Assert.Equal(CardLegalityFormat.Modern, criteria.LegalityFormat);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Example", Assert.Single(document.RootElement.EnumerateArray()).GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("/api/cards/search?type=Any&legality=Modern")]
    [InlineData("/api/cards/search?name=Example&name=%20&type=Creature")]
    public async Task Search_rejects_unrestricted_or_malformed_empty_text(string url)
    {
        var catalog = new FakeCardCatalog();
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(catalog.SearchCalls);
    }

    [Fact]
    public async Task Search_rejects_unknown_numeric_card_type()
    {
        var catalog = new FakeCardCatalog();
        using var factory = CreateFactory(catalog);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/cards/search?name=Example&type=999");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(catalog.SearchCalls);
    }

    private static WebApplicationFactory<Program> CreateFactory(FakeCardCatalog catalog) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ICardCatalog>();
                services.AddSingleton<ICardCatalog>(catalog);
            }));

    private static Card CreateCard(string id, string name, string? oracleText = null)
    {
        var cardId = new CardId(id);
        return new Card(cardId, name, [new CardFace(new CardFaceId(cardId, 0), name)], oracleText: oracleText);
    }

    private sealed class FakeCardCatalog(params Card[] cards) : ICardCatalog
    {
        public List<CardSearchCriteria> SearchCalls { get; } = [];

        public Task<IReadOnlyList<Card>> SearchAsync(
            CardSearchCriteria criteria,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SearchCalls.Add(criteria);
            IReadOnlyList<Card> results = cards.Where(criteria.Matches).ToArray();
            return Task.FromResult(results);
        }

        public Task<Card?> GetByIdAsync(CardId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(cards.SingleOrDefault(card => card.Id == id));
        }
    }
}
