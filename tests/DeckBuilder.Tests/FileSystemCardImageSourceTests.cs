using System.Net;
using System.Text;
using System.Text.Json;
using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Images;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Search;
using DeckBuilder.Infrastructure.Images;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class FileSystemCardImageSourceTests
{
    [Fact]
    public async Task Cache_miss_downloads_image_and_next_request_uses_local_file()
    {
        var directory = CreateTestDirectory();
        try
        {
            var card = CreateCard("card-1", "printing-1", "https://cards.scryfall.io/large/front/one.jpg");
            var handler = new FakeScryfallImageHandler(
                ["https://cards.scryfall.io/large/front/one.jpg"],
                [1, 2, 3]);
            using var httpClient = new HttpClient(handler);
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);
            var faceId = new CardFaceId(card.Id, 0);

            var first = await ReadBytesAsync(await source.GetImageAsync(faceId, CardImageVariant.HighResolution));
            var second = await ReadBytesAsync(await source.GetImageAsync(faceId, CardImageVariant.HighResolution));

            Assert.Equal(new byte[] { 1, 2, 3 }, first);
            Assert.Equal(first, second);
            Assert.Equal(2, handler.Requests.Count);
            Assert.Single(Directory.GetFiles(directory, "*.img"));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Cache_only_lookup_reads_saved_image_and_does_not_download_on_miss()
    {
        var directory = CreateTestDirectory();
        try
        {
            var card = CreateCard("card-1", "printing-1", "https://cards.scryfall.io/large/front/one.jpg");
            var handler = new FakeScryfallImageHandler(
                ["https://cards.scryfall.io/large/front/one.jpg"],
                [1, 2, 3]);
            using var httpClient = new HttpClient(handler);
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);
            var faceId = new CardFaceId(card.Id, 0);

            await using (var downloaded = await source.GetImageAsync(faceId, CardImageVariant.HighResolution))
            {
            }

            await using var cached = await source.TryGetCachedImageAsync(faceId, CardImageVariant.HighResolution);
            Assert.NotNull(cached);
            Assert.Equal(new byte[] { 1, 2, 3 }, await ReadBytesAsync(cached));

            Assert.Null(await source.TryGetCachedImageAsync(faceId, CardImageVariant.Thumbnail));
            Assert.Equal(2, handler.Requests.Count);
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Known_card_face_download_avoids_reloading_card_metadata()
    {
        var directory = CreateTestDirectory();
        try
        {
            var card = CreateCard(
                "card-1",
                "printing-1",
                "https://cards.scryfall.io/large/front/front.jpg",
                "https://cards.scryfall.io/large/back/back.jpg");
            var catalog = new FakeCardCatalog(card);
            var handler = new FakeScryfallImageHandler(
                [
                    "https://cards.scryfall.io/large/front/front.jpg",
                    "https://cards.scryfall.io/large/back/back.jpg"
                ],
                [1, 2, 3]);
            using var httpClient = new HttpClient(handler);
            var source = new FileSystemCardImageSource(directory, catalog, httpClient);

            await using var image = await source.GetImageAsync(
                card,
                card.Faces[0],
                CardImageVariant.HighResolution);

            Assert.Equal(0, catalog.GetByIdCalls);
            Assert.Equal(2, handler.Requests.Count);
            Assert.Contains(handler.Requests, uri => uri.AbsoluteUri.EndsWith("/front.jpg", StringComparison.Ordinal));
            var cachedImage = Assert.Single(await source.GetCachedImagesAsync());
            Assert.Equal(2, cachedImage.FaceCount);
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Cache_inventory_preserves_known_metadata_and_reads_legacy_entries()
    {
        var directory = CreateTestDirectory();
        try
        {
            var original = CreateCard("card-1", "printing-1", "https://cards.scryfall.io/large/front/one.jpg");
            var card = new Card(original.Id, original.Name, original.Faces, original.Printings,
                oracleText: "Flying\nDraw a card.",
                typeLine: "Artifact Creature — Golem");
            using var httpClient = new HttpClient(new FakeScryfallImageHandler(
                ["https://cards.scryfall.io/large/front/one.jpg"], [1, 2, 3]));
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);
            await using (var stream = await source.GetImageAsync(card, card.Faces[0], CardImageVariant.HighResolution))
            {
            }

            var cached = Assert.Single(await source.GetCachedImagesAsync());
            Assert.Equal("Artifact Creature — Golem", cached.TypeLine);
            Assert.Equal("Flying\nDraw a card.", cached.OracleText);
            Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<string>>(cached.Supertypes));
            await using (var stream = await source.GetImageAsync(
                original, original.Faces[0], CardImageVariant.HighResolution))
            {
            }
            cached = Assert.Single(await source.GetCachedImagesAsync());
            Assert.Equal("Artifact Creature — Golem", cached.TypeLine);
            Assert.Equal("Flying\nDraw a card.", cached.OracleText);
            var metadataPath = Assert.Single(Directory.GetFiles(directory, "*.meta.json"));
            var json = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(metadataPath))!;
            json.AsObject().Remove("TypeLine");
            json.AsObject().Remove("OracleText");
            json.AsObject().Remove("Supertypes");
            await File.WriteAllTextAsync(metadataPath, json.ToJsonString());

            cached = Assert.Single(await source.GetCachedImagesAsync());
            Assert.Null(cached.TypeLine);
            Assert.Null(cached.OracleText);
            Assert.Null(cached.Supertypes);
            await using (var stream = await source.GetImageAsync(card, card.Faces[0], CardImageVariant.HighResolution))
            {
            }
            cached = Assert.Single(await source.GetCachedImagesAsync());
            Assert.Equal("Artifact Creature — Golem", cached.TypeLine);
            Assert.Equal("Flying\nDraw a card.", cached.OracleText);
            Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<string>>(cached.Supertypes));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Cache_distinguishes_empty_rules_from_unknown_rules()
    {
        var directory = CreateTestDirectory();
        try
        {
            var original = CreateCard("card-1", "printing-1", "https://cards.scryfall.io/large/front/one.jpg");
            var withRules = new Card(original.Id, original.Name, original.Faces, original.Printings,
                oracleText: "Flying", typeLine: "Creature");
            var withoutRules = new Card(original.Id, original.Name, original.Faces, original.Printings,
                oracleText: string.Empty, typeLine: "Creature");
            using var httpClient = new HttpClient(new FakeScryfallImageHandler(
                ["https://cards.scryfall.io/large/front/one.jpg"], [1, 2, 3]));
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(withRules), httpClient);
            await using (var stream = await source.GetImageAsync(withRules, withRules.Faces[0], CardImageVariant.HighResolution))
            {
            }
            await using (var stream = await source.GetImageAsync(withoutRules, withoutRules.Faces[0], CardImageVariant.HighResolution))
            {
            }
            await using (var stream = await source.GetImageAsync(original, original.Faces[0], CardImageVariant.HighResolution))
            {
            }

            var cached = Assert.Single(await source.GetCachedImagesAsync());
            Assert.Equal(string.Empty, cached.OracleText);
            Assert.Equal("Creature", cached.TypeLine);
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Cache_saves_full_type_and_rules_for_each_face()
    {
        var directory = CreateTestDirectory();
        try
        {
            var original = CreateCard("card-1", "printing-1",
                "https://cards.scryfall.io/large/front/front.jpg",
                "https://cards.scryfall.io/large/back/back.jpg");
            var card = new Card(original.Id, original.Name, original.Faces, original.Printings,
                oracleText: "Front text\nBack text", typeLine: "Legendary Creature // Basic Snow Land");
            using var httpClient = new HttpClient(new FakeScryfallImageHandler(
                ["https://cards.scryfall.io/large/front/front.jpg", "https://cards.scryfall.io/large/back/back.jpg"],
                [1, 2, 3]));
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);
            foreach (var face in card.Faces)
            {
                await using var stream = await source.GetImageAsync(card, face, CardImageVariant.HighResolution);
            }

            var reloaded = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);
            var images = await reloaded.GetCachedImagesAsync();
            Assert.Equal(2, images.Count);
            Assert.All(images, image =>
            {
                Assert.Equal("Legendary Creature // Basic Snow Land", image.TypeLine);
                Assert.Equal("Front text\nBack text", image.OracleText);
                Assert.Equal(["Legendary", "Basic", "Snow"], image.Supertypes);
            });
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Two_card_faces_use_separate_cached_images()
    {
        var directory = CreateTestDirectory();
        try
        {
            var card = CreateCard(
                "card-1",
                "printing-1",
                "https://cards.scryfall.io/large/front/front.jpg",
                "https://cards.scryfall.io/large/back/back.jpg");
            var handler = new FakeScryfallImageHandler(
                [
                    "https://cards.scryfall.io/large/front/front.jpg",
                    "https://cards.scryfall.io/large/back/back.jpg"
                ],
                [4, 5]);
            using var httpClient = new HttpClient(handler);
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);

            var front = await ReadBytesAsync(
                await source.GetImageAsync(new CardFaceId(card.Id, 0), CardImageVariant.HighResolution));
            var back = await ReadBytesAsync(
                await source.GetImageAsync(new CardFaceId(card.Id, 1), CardImageVariant.HighResolution));

            Assert.Equal(new byte[] { 4, 5 }, front);
            Assert.Equal(new byte[] { 4, 5 }, back);
            Assert.Equal(4, handler.Requests.Count);
            Assert.Equal(2, Directory.GetFiles(directory, "*.img").Length);
            Assert.Contains(handler.Requests, uri => uri.AbsoluteUri.EndsWith("/front.jpg", StringComparison.Ordinal));
            Assert.Contains(handler.Requests, uri => uri.AbsoluteUri.EndsWith("/back.jpg", StringComparison.Ordinal));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Refresh_replaces_the_cached_image()
    {
        var directory = CreateTestDirectory();
        try
        {
            var card = CreateCard("card-1", "printing-1", "https://cards.scryfall.io/large/front/one.jpg");
            var handler = new FakeScryfallImageHandler(
                ["https://cards.scryfall.io/large/front/one.jpg"],
                [1],
                [9]);
            using var httpClient = new HttpClient(handler);
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);
            var faceId = new CardFaceId(card.Id, 0);

            Assert.Equal(new byte[] { 1 }, await ReadBytesAsync(
                await source.GetImageAsync(faceId, CardImageVariant.HighResolution)));
            Assert.Equal(new byte[] { 9 }, await ReadBytesAsync(
                await source.RefreshAsync(faceId, CardImageVariant.HighResolution)));
            Assert.Equal(new byte[] { 9 }, await ReadBytesAsync(
                await source.GetImageAsync(faceId, CardImageVariant.HighResolution)));
            Assert.Equal(4, handler.Requests.Count);
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Inventory_lists_cached_card_face_and_variant()
    {
        var directory = CreateTestDirectory();
        try
        {
            var card = CreateCard("card-1", "printing-1", "https://cards.scryfall.io/large/front/one.jpg");
            var handler = new FakeScryfallImageHandler(
                ["https://cards.scryfall.io/large/front/one.jpg"],
                [1, 2, 3]);
            using var httpClient = new HttpClient(handler);
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);
            var faceId = new CardFaceId(card.Id, 0);

            await using (var imageStream = await source.GetImageAsync(faceId, CardImageVariant.HighResolution))
            {
            }

            var inventory = await source.GetCachedImagesAsync();

            var cachedImage = Assert.Single(inventory);
            Assert.Equal(faceId, cachedImage.FaceId);
            Assert.Equal(CardImageVariant.HighResolution, cachedImage.Variant);
            Assert.Equal(3, cachedImage.SizeInBytes);
            Assert.Equal("Test card", cachedImage.CardName);
            Assert.Equal("Face 1", cachedImage.FaceName);
            Assert.Equal(1, cachedImage.FaceCount);
            Assert.True(cachedImage.CachedAtUtc <= DateTimeOffset.UtcNow);
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Failed_download_does_not_create_a_cache_entry()
    {
        var directory = CreateTestDirectory();
        try
        {
            var card = CreateCard("card-1", "printing-1", "https://cards.scryfall.io/large/front/one.jpg");
            var handler = new FakeScryfallImageHandler(
                ["https://cards.scryfall.io/large/front/one.jpg"],
                [1],
                imageStatusCode: HttpStatusCode.ServiceUnavailable);
            using var httpClient = new HttpClient(handler);
            var source = new FileSystemCardImageSource(directory, new FakeCardCatalog(card), httpClient);

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                source.GetImageAsync(new CardFaceId(card.Id, 0), CardImageVariant.HighResolution));

            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    private static Card CreateCard(string cardId, string printingId, params string[] imageUris)
    {
        var id = new CardId(cardId);
        var printing = new CardPrintingId(id, printingId);
        var faces = imageUris
            .Select((_, index) => new CardFace(new CardFaceId(id, index), $"Face {index + 1}"))
            .ToArray();
        return new Card(
            id,
            "Test card",
            faces,
            [new CardPrinting(printing, "tst", "1", "en")]);
    }

    private static async Task<byte[]> ReadBytesAsync(Stream stream)
    {
        await using (stream)
        using (var buffer = new MemoryStream())
        {
            await stream.CopyToAsync(buffer);
            return buffer.ToArray();
        }
    }

    private static string CreateTestDirectory() =>
        Path.Combine(Path.GetTempPath(), "DeckBuilder.Tests", Guid.NewGuid().ToString("N"));

    private static void DeleteTestDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class FakeCardCatalog(Card card) : ICardCatalog
    {
        public int GetByIdCalls { get; private set; }

        public Task<IReadOnlyList<Card>> SearchAsync(
            CardSearchCriteria criteria,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<Card> results = criteria.Matches(card) ? [card] : [];
            return Task.FromResult(results);
        }

        public Task<Card?> GetByIdAsync(CardId id, CancellationToken cancellationToken = default)
        {
            GetByIdCalls++;
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<Card?>(card.Id == id ? card : null);
        }
    }

    private sealed class FakeScryfallImageHandler : HttpMessageHandler
    {
        private readonly IReadOnlyList<string> _faceUris;
        private readonly IReadOnlyList<byte[]> _imageResponses;
        private readonly HttpStatusCode _imageStatusCode;
        private int _imageRequestCount;

        public FakeScryfallImageHandler(
            IReadOnlyList<string> faceUris,
            byte[] firstImage,
            byte[]? secondImage = null,
            HttpStatusCode imageStatusCode = HttpStatusCode.OK)
        {
            _faceUris = faceUris;
            _imageResponses = secondImage is null ? [firstImage] : [firstImage, secondImage];
            _imageStatusCode = imageStatusCode;
        }

        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var uri = request.RequestUri ?? throw new InvalidOperationException("Request URI is missing.");
            Requests.Add(uri);
            if (uri.Host.Equals("api.scryfall.com", StringComparison.OrdinalIgnoreCase))
            {
                var json = _faceUris.Count == 1
                    ? JsonSerializer.Serialize(new { image_uris = new { large = _faceUris[0] } })
                    : JsonSerializer.Serialize(new
                    {
                        card_faces = _faceUris
                            .Select(imageUri => new { image_uris = new { large = imageUri } })
                            .ToArray()
                    });
                return Task.FromResult(JsonResponse(json));
            }

            if (_imageStatusCode != HttpStatusCode.OK)
            {
                return Task.FromResult(new HttpResponseMessage(_imageStatusCode));
            }

            var responseIndex = Math.Min(_imageRequestCount, _imageResponses.Count - 1);
            _imageRequestCount++;
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(_imageResponses[responseIndex])
            };
            response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            return Task.FromResult(response);
        }

        private static HttpResponseMessage JsonResponse(string json) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
    }
}
