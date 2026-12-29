using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Images;
using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Infrastructure.Images;

public sealed class FileSystemCardImageSource : ICardImageSource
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
            return OpenRead(path);
        }

        await DownloadAndCacheAsync(faceId, variant, path, cancellationToken);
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
        await DownloadAndCacheAsync(faceId, variant, path, cancellationToken);
        return OpenRead(path);
    }

    private async Task DownloadAndCacheAsync(
        CardFaceId faceId,
        CardImageVariant variant,
        string path,
        CancellationToken cancellationToken)
    {
        var card = await _cardCatalog.GetByIdAsync(faceId.CardId, cancellationToken)
            ?? throw new InvalidDataException($"Card '{faceId.CardId}' was not found in the card catalog.");
        if (card.Faces.All(face => face.Id.Index != faceId.Index))
        {
            throw new InvalidDataException(
                $"Card '{faceId.CardId}' has no face with index {faceId.Index}.");
        }

        var printing = card.Printings.FirstOrDefault()
            ?? throw new InvalidDataException($"Card '{faceId.CardId}' has no Scryfall printing.");
        var imageUri = await GetImageUriAsync(printing.Id, faceId.Index, variant, cancellationToken);

        using var response = await _httpClient.GetAsync(
            imageUri,
            HttpCompletionOption.ResponseHeadersRead,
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
        using var response = await _httpClient.GetAsync(
            $"https://api.scryfall.com/cards/{Uri.EscapeDataString(printingId.Value)}",
            HttpCompletionOption.ResponseHeadersRead,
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

            var face = faces[faceIndex];
            if (!face.TryGetProperty("image_uris", out imageUris))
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

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);

    private static void ValidateVariant(CardImageVariant variant)
    {
        if (!Enum.IsDefined(variant))
        {
            throw new ArgumentOutOfRangeException(nameof(variant));
        }
    }
}
