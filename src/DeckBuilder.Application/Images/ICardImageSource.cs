using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Application.Images;

public interface ICardImageSource
{
    Task<Stream> GetImageAsync(
        CardFaceId faceId,
        CardImageVariant variant,
        CancellationToken cancellationToken = default);
}
