using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Images;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Infrastructure;

namespace DeckBuilder.Infrastructure.Images;

public sealed class FileSystemCardImageSource : ICardImageSource, ICardImageCacheInventory
{
    private readonly string _cacheDirectory;
    private readonly ICardCatalog _cardCatalog;
    private readonly HttpClient _httpClient;

    public FileSystemCardImageSource(string cacheDirectory, ICardCatalog cardCatalog, HttpClient httpClient)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDirectory);
        ArgumentNullException.ThrowIfNull(cardCatalog);
        ArgumentNullException.ThrowIfNull(httpClient);

        _cacheDirectory = Path.GetFullPath(cacheDirectory);
        _cardCatalog = cardCatalog;
        _httpClient = httpClient;
        Directory.CreateDirectory(_cacheDirectory);
    }

    public async Task<Stream> GetImageAsync(
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(faceId);
        ValidateVariant(variant);

        var path = GetCachePath(faceId, variant);
        if (File.Exists(path) && new FileInfo(path).Length > 0)
        {
            await EnsureMetadataAsync(path, faceId, variant, cancellationToken);
            return OpenRead(path);
        }

        await DownloadAndCacheAsync(path, faceId, variant, cancellationToken);
        await EnsureMetadataAsync(path, faceId, variant, cancellationToken);
        return OpenRead(path);
    }

    public Task<Stream?> TryGetCachedImageAsync(
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(faceId);
        ValidateVariant(variant);
        cancellationToken.ThrowIfCancellationRequested();

        var path = GetCachePath(faceId, variant);
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
        {
            return Task.FromResult<Stream?>(null);
        }

        return Task.FromResult<Stream?>(OpenRead(path));
    }

    public async Task<Stream> GetImageAsync(
        Card card,
        CardFace face,
        CardImageVariant variant,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(face);
        ValidateVariant(variant);

        var cardFace = card.Faces.SingleOrDefault(candidate => candidate.Id == face.Id)
            ?? throw new ArgumentException("The face does not belong to the supplied card.", nameof(face));
        var path = GetCachePath(cardFace.Id, variant);
        if (File.Exists(path) && new FileInfo(path).Length > 0)
        {
            await WriteMetadataAsync(
                path,
                cardFace.Id,
                variant,
                card.Name,
                cardFace.Name,
                card.Faces.Count,
                card.TypeLine,
                card.HasOracleText ? card.OracleText : null,
                cancellationToken);
            return OpenRead(path);
        }

        await DownloadAndCacheAsync(path, cardFace.Id, variant, cancellationToken, card, cardFace);
        return OpenRead(path);
    }

    public async Task<Stream> RefreshAsync(
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(faceId);
        ValidateVariant(variant);

        var path = GetCachePath(faceId, variant);
        await DownloadAndCacheAsync(path, faceId, variant, cancellationToken);
        await EnsureMetadataAsync(path, faceId, variant, cancellationToken);
        return OpenRead(path);
    }

    public async Task<IReadOnlyList<CachedCardImage>> GetCachedImagesAsync(
        CancellationToken cancellationToken = default)
    {
        var images = new List<CachedCardImage>();
        foreach (var metadataPath in Directory.EnumerateFiles(_cacheDirectory, "*.img.meta.json"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var imagePath = metadataPath[..^".meta.json".Length];
            if (!File.Exists(imagePath))
            {
                continue;
            }

            var json = await File.ReadAllTextAsync(metadataPath, cancellationToken);
            var metadata = JsonSerializer.Deserialize<CacheMetadata>(json)
                ?? throw new InvalidDataException($"Image cache metadata '{metadataPath}' is empty.");
            if (string.IsNullOrWhiteSpace(metadata.CardId) ||
                metadata.FaceIndex < 0 ||
                metadata.FaceCount < 0 ||
                (metadata.FaceCount > 0 && metadata.FaceIndex >= metadata.FaceCount) ||
                !Enum.IsDefined(metadata.Variant))
            {
                throw new InvalidDataException($"Image cache metadata '{metadataPath}' is invalid.");
            }

            var faceId = new CardFaceId(new CardId(metadata.CardId), metadata.FaceIndex);
            var pathComparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!Path.GetFullPath(imagePath).Equals(
                Path.GetFullPath(GetCachePath(faceId, metadata.Variant)),
                pathComparison))
            {
                throw new InvalidDataException($"Image cache metadata '{metadataPath}' does not match its image.");
            }

            var file = new FileInfo(imagePath);
            if (file.Length == 0)
            {
                continue;
            }

            images.Add(new CachedCardImage(
                faceId,
                metadata.Variant,
                file.Length,
                file.LastWriteTimeUtc,
                metadata.CardName,
                metadata.FaceName,
                metadata.FaceCount,
                metadata.TypeLine,
                metadata.OracleText,
                metadata.Supertypes));
        }

        return images
            .OrderBy(image => image.FaceId.CardId.Value, StringComparer.OrdinalIgnoreCase)
            .ThenBy(image => image.FaceId.Index)
            .ThenBy(image => image.Variant)
            .ToArray();
    }

    private async Task DownloadAndCacheAsync(
        string path,
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken,
        Card? knownCard = null,
        CardFace? knownFace = null)
    {
        var card = knownCard ?? await _cardCatalog.GetByIdAsync(faceId.CardId, cancellationToken)
            ?? throw new InvalidDataException($"Card '{faceId.CardId}' was not found in the card catalog.");
        var face = knownFace ?? card.Faces.SingleOrDefault(candidate => candidate.Id.Index == faceId.Index);
        if (face is null)
        {
            throw new InvalidDataException(
                $"Card '{faceId.CardId}' has no face with index {faceId.Index}.");
        }

        var printing = card.Printings.FirstOrDefault()
            ?? throw new InvalidDataException($"Card '{faceId.CardId}' has no Scryfall printing.");
        var imageUri = await GetImageUriAsync(printing.Id, faceId.Index, variant, cancellationToken);

        using var response = await ScryfallRequestThrottle.SendAsync(
            () => _httpClient.GetAsync(
                imageUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken),
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is null || !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Scryfall returned a response that was not an image.");
        }

        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var destination = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                FileOptions.Asynchronous))
            {
                await source.CopyToAsync(destination, cancellationToken);
                await destination.FlushAsync(cancellationToken);
                if (destination.Length == 0)
                {
                    throw new InvalidDataException("Scryfall returned an empty image.");
                }
            }

            File.Move(temporaryPath, path, overwrite: true);
            await WriteMetadataAsync(
                path,
                faceId,
                variant,
                card.Name,
                face.Name,
                card.Faces.Count,
                card.TypeLine,
                card.HasOracleText ? card.OracleText : null,
                cancellationToken);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private async Task<Uri> GetImageUriAsync(
        CardPrintingId printingId,
        int faceIndex,
        CardImageVariant variant,
        CancellationToken cancellationToken)
    {
        using var response = await ScryfallRequestThrottle.SendAsync(
            () => _httpClient.GetAsync(
                $"https://api.scryfall.com/cards/{Uri.EscapeDataString(printingId.Value)}",
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken),
            cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        JsonElement imageUris;

        if (root.TryGetProperty("card_faces", out var faces) && faces.ValueKind == JsonValueKind.Array)
        {
            if (faceIndex >= faces.GetArrayLength())
            {
                throw new InvalidDataException($"Scryfall printing '{printingId}' has no face {faceIndex}.");
            }

            // for some cards, Emeritus of XXX, although the card_faces array has multiple faces, the image_uris are only on the root object, not on each face object. So we check both.
            var face = faces[faceIndex];
            if (!face.TryGetProperty("image_uris", out imageUris) && !root.TryGetProperty("image_uris", out imageUris))
            {
                throw new InvalidDataException(
                    $"Scryfall printing '{printingId}' has no image URI for face {faceIndex}.");
            }
        }
        else
        {
            if (faceIndex != 0 || !root.TryGetProperty("image_uris", out imageUris))
            {
                throw new InvalidDataException(
                    $"Scryfall printing '{printingId}' has no image URI for face {faceIndex}.");
            }
        }

        var size = variant switch
        {
            CardImageVariant.Thumbnail => "small",
            CardImageVariant.Standard => "normal",
            CardImageVariant.HighResolution => "large",
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };

        if (!imageUris.TryGetProperty(size, out var imageValue) ||
            imageValue.ValueKind != JsonValueKind.String ||
            !Uri.TryCreate(imageValue.GetString(), UriKind.Absolute, out var imageUri) ||
            imageUri.Scheme != Uri.UriSchemeHttps ||
            !imageUri.Host.Equals("cards.scryfall.io", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Scryfall printing '{printingId}' has no valid '{size}' image URI for face {faceIndex}.");
        }

        return imageUri;
    }

    private string GetCachePath(CardFaceId faceId, CardImageVariant variant)
    {
        var identity = $"{faceId.CardId.Value}\n{faceId.Index}\n{variant}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))).ToLowerInvariant();
        return Path.Combine(_cacheDirectory, $"{hash}.img");
    }

    private static async Task EnsureMetadataAsync(
        string imagePath,
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken)
    {
        var metadataPath = $"{imagePath}.meta.json";
        if (File.Exists(metadataPath))
        {
            return;
        }

        await WriteMetadataAsync(
            imagePath,
            faceId,
            variant,
            cardName: null,
            faceName: null,
            faceCount: 0,
            typeLine: null,
            oracleText: null,
            cancellationToken);
    }

    private static async Task WriteMetadataAsync(
        string imagePath,
        CardFaceId faceId,
        CardImageVariant variant,
        string? cardName,
        string? faceName,
        int faceCount,
        string? typeLine,
        string? oracleText,
        CancellationToken cancellationToken)
    {
        var metadataPath = $"{imagePath}.meta.json";
        var temporaryPath = $"{metadataPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            if ((string.IsNullOrWhiteSpace(typeLine) || oracleText is null) && File.Exists(metadataPath))
            {
                var existingJson = await File.ReadAllTextAsync(metadataPath, cancellationToken);
                var existingMetadata = JsonSerializer.Deserialize<CacheMetadata>(existingJson)
                    ?? throw new InvalidDataException($"Image cache metadata '{metadataPath}' is empty.");
                if (string.IsNullOrWhiteSpace(typeLine))
                {
                    typeLine = existingMetadata.TypeLine;
                }

                oracleText ??= existingMetadata.OracleText;
            }

            var json = JsonSerializer.Serialize(
                new CacheMetadata(
                    faceId.CardId.Value, faceId.Index, variant, cardName, faceName, faceCount, typeLine, oracleText,
                    CardTypeLine.GetSupertypes(typeLine)));
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken);
            File.Move(temporaryPath, metadataPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);

    private static void ValidateVariant(CardImageVariant variant)
    {
        if (!Enum.IsDefined(variant))
        {
            throw new ArgumentOutOfRangeException(nameof(variant));
        }
    }

    private sealed record CacheMetadata(
        string CardId,
        int FaceIndex,
        CardImageVariant Variant,
        string? CardName,
        string? FaceName,
        int FaceCount = 0,
        string? TypeLine = null,
        string? OracleText = null,
        IReadOnlyList<string>? Supertypes = null);
}
