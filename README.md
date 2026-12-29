# MTG Deck Builder

A C# application for creating and editing Magic: The Gathering decks, with desktop, web, and command-line clients. The desktop client will store decks locally. The web client will keep its working deck in the browser tab and offer downloads without persisting user decks.

## Development

- .NET 10 SDK
- Build: `dotnet build DeckBuilder.sln`
- Unit tests: `dotnet test DeckBuilder.sln --configuration Release`
- Smoke test (after building): `pwsh -File scripts/smoke-test-api.ps1`
- Run the API: `dotnet run --project src/DeckBuilder.Api`
- API health check: `GET /health`
- Search cards: `GET /api/cards/search?name=Seal&name=Edict`

Card search defaults to case-insensitive `Contains` matching with `Any` term combination. Set `matchMode` to `Equals` or `StartsWith`, and `combination` to `All` when every name term must match. Results include card identity, face names, and the printing returned by Scryfall for each unique card.

## Decklists

The application supports `one-name-per-line`, `quantity-name`, and `deskstats` decklist formats. Deskstats files accept a leading quantity, ignore blank lines, and ignore lines beginning with `//`. Format tags such as `[deskstats]` can identify a format; untagged legacy files are detected when possible or can be parsed with an explicitly selected format. Decks are stored as JSON files under the current user's local application data directory.

## Card image cache

Card-face images are cached as files under the current user's local application data directory. Cache lookup is by card, face, and image size; `ICardImageSource.RefreshAsync` explicitly replaces a cached image. The high-resolution variant uses Scryfall's `large` image.

## Solution structure

- `DeckBuilder.Domain`: domain types and rules; no infrastructure dependencies.
- `DeckBuilder.Application`: use cases and ports; depends on Domain.
- `DeckBuilder.Infrastructure`: external providers, persistence, image cache, and PDF implementation; depends on Application.
- `DeckBuilder.Api`: HTTP boundary; composes Application and Infrastructure.
- `DeckBuilder.Tests`: unit tests for domain rules and application contracts.
- Desktop, web, and CLI clients will use the shared application capabilities through the API or application layer, as appropriate to their runtime. Their frameworks are introduced with their respective client stages.

See [architecture decisions](docs/architecture.md) for current technology choices.
