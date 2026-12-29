# MTG Deck Builder

A C# application for creating and editing Magic: The Gathering decks, with desktop, web, and command-line clients. The desktop client will store decks locally. The web client will keep its working deck in the browser tab and offer downloads without persisting user decks.

## Development

- .NET 10 SDK
- Build: `dotnet build DeckBuilder.sln`
- Smoke test (after building): `pwsh -File scripts/smoke-test-api.ps1`
- Run the API: `dotnet run --project src/DeckBuilder.Api`
- API health check: `GET /health`

## Solution structure

- `DeckBuilder.Domain`: domain types and rules; no infrastructure dependencies.
- `DeckBuilder.Application`: use cases and ports; depends on Domain.
- `DeckBuilder.Infrastructure`: external providers, persistence, image cache, and PDF implementation; depends on Application.
- `DeckBuilder.Api`: HTTP boundary; composes Application and Infrastructure.
- Desktop, web, and CLI clients will use the shared application capabilities through the API or application layer, as appropriate to their runtime. Their frameworks are introduced with their respective client stages.

See [architecture decisions](docs/architecture.md) for current technology choices.
