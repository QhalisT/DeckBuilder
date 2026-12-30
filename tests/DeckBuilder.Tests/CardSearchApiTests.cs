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

        using var response = await client.GetAsync("/api/cards/search?name=Seal&name=Edict&combination=All");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var cards = document.RootElement.EnumerateArray().ToArray();
        Assert.Single(cards);
        Assert.Equal(JsonValueKind.String, cards[0].GetProperty("id").ValueKind);
        Assert.Equal("Seal of the Edict", cards[0].GetProperty("name").GetString());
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
