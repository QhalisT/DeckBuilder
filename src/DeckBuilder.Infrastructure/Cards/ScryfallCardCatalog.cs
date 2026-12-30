using System.Net;
using System.Text.Json;
using DeckBuilder.Application.Cards;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Search;
using DeckBuilder.Infrastructure;

namespace DeckBuilder.Infrastructure.Cards;

public sealed class ScryfallCardCatalog(HttpClient httpClient) : ICardCatalog
{
    private const string SearchEndpoint = "cards/search";

    public async Task<IReadOnlyList<Card>> SearchAsync(
        CardSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = BuildNameQuery(criteria);
        var cards = new List<Card>();
        var page = 1;
        bool hasMore;

        do
        {
            using var response = await ScryfallRequestThrottle.SendAsync(
                () => httpClient.GetAsync(
                    $"{SearchEndpoint}?q={Uri.EscapeDataString(query)}&unique=cards&page={page}",
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken),
                cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return cards.AsReadOnly();
            }

            if (!response.IsSuccessStatusCode)
            {
                throw await CreateProviderExceptionAsync(response, cancellationToken);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;
            hasMore = GetRequiredBoolean(root, "has_more");
            var data = GetRequiredArray(root, "data");

            foreach (var item in data.EnumerateArray())
            {
                var card = ReadCard(item);
                if (criteria.MatchesName(card.Name))
                {
                    cards.Add(card);
                }
            }

            page++;
        }
        while (hasMore);

        return cards.AsReadOnly();
    }

    public async Task<Card?> GetByIdAsync(CardId id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        using var response = await ScryfallRequestThrottle.SendAsync(
            () => httpClient.GetAsync(
                $"cards/{Uri.EscapeDataString(id.Value)}",
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken),
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return await FindByOracleIdAsync(id, cancellationToken);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await CreateProviderExceptionAsync(response, cancellationToken);
        }
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return ReadCard(document.RootElement);
    }

    private async Task<Card?> FindByOracleIdAsync(CardId id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id.Value, out _))
        {
            return null;
        }

        var query = $"oracleid:{id.Value}";
        using var response = await ScryfallRequestThrottle.SendAsync(
            () => httpClient.GetAsync(
                $"{SearchEndpoint}?q={Uri.EscapeDataString(query)}&unique=cards&page=1",
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken),
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await CreateProviderExceptionAsync(response, cancellationToken);
        }
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var data = GetRequiredArray(document.RootElement, "data");

        return data.GetArrayLength() == 0 ? null : ReadCard(data[0]);
    }

    private static string BuildNameQuery(CardSearchCriteria criteria)
    {
        var separator = criteria.NameTermCombination switch
        {
            SearchTermCombination.Any => " or ",
            SearchTermCombination.All => " and ",
            _ => throw new ArgumentOutOfRangeException(nameof(criteria))
        };

        var terms = criteria.NameTerms.Select(term =>
            $"name:\"{term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"");

        return string.Join(separator, terms);
    }

    private static async Task<HttpRequestException> CreateProviderExceptionAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        var details = responseBody.Length <= 1024 ? responseBody : responseBody[..1024];
        return new HttpRequestException(
            $"Scryfall returned {(int)response.StatusCode} ({response.StatusCode}): {details}",
            null,
            response.StatusCode);
    }

    private static Card ReadCard(JsonElement item)
    {
        var printingValue = GetRequiredString(item, "id");
        var cardIdValue = item.TryGetProperty("oracle_id", out var oracleId) &&
            oracleId.ValueKind == JsonValueKind.String
                ? oracleId.GetString()!
                : printingValue;
        var cardId = new CardId(cardIdValue);
        var name = GetRequiredString(item, "name");
        var faceNames = ReadFaceNames(item, name);
        var faces = faceNames
            .Select((faceName, index) => new CardFace(new CardFaceId(cardId, index), faceName))
            .ToArray();
        var printing = new CardPrinting(
            new CardPrintingId(cardId, printingValue),
            GetRequiredString(item, "set"),
            GetRequiredString(item, "collector_number"),
            GetRequiredString(item, "lang"));

        return new Card(cardId, name, faces, [printing]);
    }

    private static IReadOnlyList<string> ReadFaceNames(JsonElement item, string cardName)
    {
        if (item.TryGetProperty("card_faces", out var faceElements) &&
            faceElements.ValueKind == JsonValueKind.Array &&
            faceElements.GetArrayLength() > 0)
        {
            return faceElements
                .EnumerateArray()
                .Select(face => GetRequiredString(face, "name"))
                .ToArray();
        }

        return [cardName];
    }

    private static string GetRequiredString(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(property.GetString()))
        {
            return property.GetString()!;
        }

        throw new InvalidDataException($"Scryfall response is missing a non-empty '{propertyName}' value.");
    }

    private static bool GetRequiredBoolean(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var property) &&
            (property.ValueKind == JsonValueKind.True || property.ValueKind == JsonValueKind.False))
        {
            return property.GetBoolean();
        }

        throw new InvalidDataException($"Scryfall response is missing a Boolean '{propertyName}' value.");
    }

    private static JsonElement GetRequiredArray(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.Array)
        {
            return property;
        }

        throw new InvalidDataException($"Scryfall response is missing an array '{propertyName}' value.");
    }
}
