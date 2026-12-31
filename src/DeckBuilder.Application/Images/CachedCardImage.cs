using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Application.Images;

public sealed record CachedCardImage(
    CardFaceId FaceId,
    CardImageVariant Variant,
    long SizeInBytes,
    DateTimeOffset CachedAtUtc,
    string? CardName,
    string? FaceName,
    int FaceCount = 0,
    string? TypeLine = null,
    string? OracleText = null,
    IReadOnlyList<string>? Supertypes = null);
