using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Application.Images;

public interface ICardImageSource
{
    Task<Stream?> TryGetCachedImageAsync(
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream?>(null);

    Task<Stream> GetImageAsync(
        Card card,
        CardFace face,
        CardImageVariant variant,
        CancellationToken cancellationToken = default) =>
        GetImageAsync(face.Id, variant, cancellationToken);

    Task<Stream> GetImageAsync(
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken = default);

    Task<Stream> RefreshAsync(
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken = default);
}
