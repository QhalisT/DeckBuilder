namespace DeckBuilder.Application.Images;

public interface ICardImageCacheInventory
{
    Task<IReadOnlyList<CachedCardImage>> GetCachedImagesAsync(
        CancellationToken cancellationToken = default);
}
