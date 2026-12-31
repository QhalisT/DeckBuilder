using DeckBuilder.Domain.Cards;

namespace DeckBuilder.Api.Cards;

public sealed record CardSearchResponse(
    string Id,
    string Name,
    IReadOnlyList<CardFaceSearchResponse> Faces,
    IReadOnlyList<CardPrintingSearchResponse> Printings,
    string? TypeLine)
{
    public static CardSearchResponse FromDomain(Card card) =>
        new(
            card.Id.Value,
            card.Name,
            card.Faces
                .Select(face => new CardFaceSearchResponse(face.Id.Index, face.Name))
                .ToArray(),
            card.Printings
                .Select(printing => new CardPrintingSearchResponse(
                    printing.Id.Value,
                    printing.SetCode,
                    printing.CollectorNumber,
                    printing.Language))
                .ToArray(),
            card.TypeLine);
}

public sealed record CardFaceSearchResponse(int Index, string Name);

public sealed record CardPrintingSearchResponse(
    string Id,
    string SetCode,
    string CollectorNumber,
    string Language);
