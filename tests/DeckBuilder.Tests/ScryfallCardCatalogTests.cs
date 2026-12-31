using System.Diagnostics;
using System.Net;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Search;
using DeckBuilder.Infrastructure.Cards;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class ScryfallCardCatalogTests
{
    [Fact]
    public async Task Search_maps_card_faces_and_printing_identity()
    {
        const string responseBody = """
            {
              "has_more": false,
              "data": [
                {
                  "id": "printing-1",
                  "oracle_id": "oracle-1",
                  "name": "Front // Back",
                  "set": "tst",
                  "collector_number": "12",
                  "lang": "en",
                  "card_faces": [
                    { "name": "Front" },
                    { "name": "Back" }
                  ]
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse(responseBody)));
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        var cards = await catalog.SearchAsync(new CardSearchCriteria(["Front"]));

        var card = Assert.Single(cards);
        Assert.Equal(new CardId("oracle-1"), card.Id);
        Assert.Equal(["Front", "Back"], card.Faces.Select(face => face.Name));
        var printing = Assert.Single(card.Printings);
        Assert.Equal("printing-1", printing.Id.Value);
        Assert.Equal("TST", printing.SetCode);
        Assert.Equal("12", printing.CollectorNumber);
    }

    [Fact]
    public async Task Search_reads_all_pages_and_applies_name_criteria_locally()
    {
        const string pageOne = """
            {
              "has_more": true,
              "data": [
                {
                  "id": "printing-1",
                  "oracle_id": "oracle-1",
                  "name": "Seal of Fire",
                  "set": "tst",
                  "collector_number": "1",
                  "lang": "en"
                }
              ]
            }
            """;
        const string pageTwo = """
            {
              "has_more": false,
              "data": [
                {
                  "id": "printing-2",
                  "oracle_id": "oracle-2",
                  "name": "Seal of the Edict",
                  "set": "tst",
                  "collector_number": "2",
                  "lang": "en"
                }
              ]
            }
            """;
        var requests = new List<Uri>();
        var requestTimes = new List<long>();
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            requests.Add(request.RequestUri!);
            requestTimes.Add(Stopwatch.GetTimestamp());
            return Task.FromResult(JsonResponse(request.RequestUri!.Query.Contains("page=1", StringComparison.Ordinal)
                ? pageOne
                : pageTwo));
        });
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        var cards = await catalog.SearchAsync(
            new CardSearchCriteria(["Seal", "Edict"]));

        var card = Assert.Single(cards);
        Assert.Equal("Seal of the Edict", card.Name);
        Assert.Equal(2, requests.Count);
        Assert.True(Stopwatch.GetElapsedTime(requestTimes[0], requestTimes[1]) >= TimeSpan.FromMilliseconds(500));
        Assert.Contains("name%3A%22Seal%22", requests[0].AbsoluteUri, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("and", Uri.UnescapeDataString(requests[0].Query), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_combines_name_terms_with_a_format_legality_filter()
    {
        var requests = new List<Uri>();
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            requests.Add(request.RequestUri!);
            return Task.FromResult(JsonResponse("""{"has_more":false,"data":[]}"""));
        });
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        await catalog.SearchAsync(new CardSearchCriteria(
            ["Seal", "Edict"],
            legalityFormat: CardLegalityFormat.Modern));

        var query = Uri.UnescapeDataString(Assert.Single(requests).Query);
        Assert.Contains("(name:\"Seal\" and name:\"Edict\") legal:modern", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_preserves_multiword_phrases_in_provider_query()
    {
        Uri? requestUri = null;
        using var httpClient = CreateClient(new StubHttpMessageHandler((request, _) =>
        {
            requestUri = request.RequestUri;
            return Task.FromResult(JsonResponse("""{"has_more":false,"data":[]}"""));
        }));
        var catalog = new ScryfallCardCatalog(httpClient);

        await catalog.SearchAsync(new CardSearchCriteria(
            ["Seal of Fire", "test"], legalityFormat: CardLegalityFormat.Modern, cardType: CardType.Creature));

        Assert.Contains("(name:\"Seal of Fire\" and name:\"test\") legal:modern type:creature",
            Uri.UnescapeDataString(requestUri!.Query), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Type_only_search_fetches_every_page_with_selected_legality()
    {
        const string pageOne = """
            {"has_more":true,"data":[
              {"id":"p1","name":"First","set":"tst","collector_number":"1","lang":"en","type_line":"Creature — Human"}
            ]}
            """;
        const string pageTwo = """
            {"has_more":false,"data":[
              {"id":"p2","name":"Second","set":"tst","collector_number":"2","lang":"en","type_line":"Artifact Creature — Golem"},
              {"id":"p3","name":"Not a creature","set":"tst","collector_number":"3","lang":"en","type_line":"Land"}
            ]}
            """;
        var requests = new List<Uri>();
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            requests.Add(request.RequestUri!);
            return Task.FromResult(JsonResponse(request.RequestUri!.Query.Contains("page=1", StringComparison.Ordinal)
                ? pageOne : pageTwo));
        });
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        var cards = await catalog.SearchAsync(new CardSearchCriteria(
            [], CardSearchField.RulesText,
            CardLegalityFormat.Standard, CardType.Creature));

        Assert.Equal(["First", "Second"], cards.Select(card => card.Name));
        Assert.Equal(2, requests.Count);
        Assert.All(requests, uri => Assert.StartsWith(
            "?q=legal:standard type:creature&unique=cards&page=", Uri.UnescapeDataString(uri.Query)));
    }

    [Fact]
    public async Task Type_only_search_does_not_return_partial_results_if_a_later_page_is_missing()
    {
        var handler = new StubHttpMessageHandler((request, _) =>
            Task.FromResult(request.RequestUri!.Query.Contains("page=1", StringComparison.Ordinal)
                ? JsonResponse("""
                    {"has_more":true,"data":[
                      {"id":"p1","name":"First","set":"tst","collector_number":"1","lang":"en","type_line":"Creature"}
                    ]}
                    """)
                : new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        await Assert.ThrowsAsync<HttpRequestException>(() => catalog.SearchAsync(
            new CardSearchCriteria([], legalityFormat: CardLegalityFormat.Standard, cardType: CardType.Creature)));
    }

    [Fact]
    public async Task Search_filters_by_card_type_and_reads_multiface_type_line()
    {
        const string body = """
            {"has_more":false,"data":[
              {"id":"p1","oracle_id":"o1","name":"Example // Other","set":"tst","collector_number":"1","lang":"en",
               "type_line":"Artifact Creature — Wizard // Land — Forest",
               "card_faces":[{"name":"Example"},{"name":"Other"}]},
              {"id":"p2","oracle_id":"o2","name":"Example Land","set":"tst","collector_number":"2","lang":"en",
               "type_line":"Land — Forest"}
            ]}
            """;
        Uri? requestUri = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            requestUri = request.RequestUri;
            return Task.FromResult(JsonResponse(body));
        });
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        var results = await catalog.SearchAsync(new CardSearchCriteria(
            ["Example", "Other"],
            legalityFormat: CardLegalityFormat.Modern, cardType: CardType.Creature));

        Assert.Equal("Artifact Creature — Wizard // Land — Forest", Assert.Single(results).TypeLine);
        Assert.Contains("(name:\"Example\" and name:\"Other\") legal:modern type:creature",
            Uri.UnescapeDataString(requestUri!.Query), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_reads_face_type_lines_when_root_type_line_is_missing()
    {
        const string body = """
            {"has_more":false,"data":[
              {"id":"p1","name":"Example","set":"tst","collector_number":"1","lang":"en",
               "card_faces":[{"name":"Example","type_line":"Creature — Wizard"},{"name":"Other","type_line":"Land"}]}
            ]}
            """;
        using var httpClient = CreateClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse(body))));
        var catalog = new ScryfallCardCatalog(httpClient);

        var card = Assert.Single(await catalog.SearchAsync(
            new CardSearchCriteria(["Example"], cardType: CardType.Land)));

        Assert.Equal("Creature — Wizard // Land", card.TypeLine);
    }

    [Fact]
    public async Task Type_search_reports_missing_type_line()
    {
        const string body = """
            {"has_more":false,"data":[
              {"id":"p1","name":"Example","set":"tst","collector_number":"1","lang":"en"}
            ]}
            """;
        using var httpClient = CreateClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse(body))));
        var catalog = new ScryfallCardCatalog(httpClient);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            catalog.SearchAsync(new CardSearchCriteria(["Example"], cardType: CardType.Creature)));
    }

    [Fact]
    public async Task Search_uses_rules_text_query_and_combines_face_oracle_text()
    {
        const string responseBody = """
            {
              "has_more": false,
              "data": [
                {
                  "id": "printing-1",
                  "oracle_id": "oracle-1",
                  "name": "Front // Back",
                  "set": "tst",
                  "collector_number": "12",
                  "lang": "en",
                  "card_faces": [
                    { "name": "Front", "oracle_text": "When this enters, sacrifice a creature." },
                    { "name": "Back", "oracle_text": "Flying" }
                  ]
                }
              ]
            }
            """;
        var requests = new List<Uri>();
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            requests.Add(request.RequestUri!);
            return Task.FromResult(JsonResponse(responseBody));
        });
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        var card = Assert.Single(await catalog.SearchAsync(new CardSearchCriteria(
            ["sacrifice", "flying"],
            CardSearchField.RulesText)));

        Assert.Contains("sacrifice", card.OracleText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("flying", card.OracleText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("oracle%3A%22sacrifice%22", Assert.Single(requests).AbsoluteUri, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Search_propagates_provider_failures()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            catalog.SearchAsync(new CardSearchCriteria(["Seal"])));
    }

    [Fact]
    public async Task Search_treats_scryfall_not_found_as_an_empty_result()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var httpClient = CreateClient(handler);
        var catalog = new ScryfallCardCatalog(httpClient);

        var cards = await catalog.SearchAsync(new CardSearchCriteria(["No Such Card"]));

        Assert.Empty(cards);
    }

    private static HttpClient CreateClient(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("https://api.scryfall.com/") };

    private static HttpResponseMessage JsonResponse(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
