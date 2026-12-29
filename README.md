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

## Solution structure

- `DeckBuilder.Domain`: domain types and rules; no infrastructure dependencies.
- `DeckBuilder.Application`: use cases and ports; depends on Domain.
- `DeckBuilder.Infrastructure`: external providers, persistence, image cache, and PDF implementation; depends on Application.
- `DeckBuilder.Api`: HTTP boundary; composes Application and Infrastructure.
- `DeckBuilder.Tests`: unit tests for domain rules and application contracts.
- Desktop, web, and CLI clients will use the shared application capabilities through the API or application layer, as appropriate to their runtime. Their frameworks are introduced with their respective client stages.

See [architecture decisions](docs/architecture.md) for current technology choices.
