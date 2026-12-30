# MTG Deck Builder

A C# application for creating and editing Magic: The Gathering decks, with desktop, web, and command-line clients. The desktop client will store decks locally. The web client will keep its working deck in the browser tab and offer downloads without persisting user decks.

## Development

- .NET 10 SDK
- Build: `dotnet build DeckBuilder.sln`
- Unit tests: `dotnet test DeckBuilder.sln --configuration Release`
- Smoke test (after building): `pwsh -File scripts/smoke-test-api.ps1`
- Run the API: `dotnet run --project src/DeckBuilder.Api`
- Run the desktop client: `dotnet run --project src/DeckBuilder.Desktop`
- API health check: `GET /health`
- Search cards: `GET /api/cards/search?name=Seal&name=Edict`

Card search defaults to case-insensitive `Contains` matching on card names with `Any` term combination. Set `field=RulesText` to search Oracle rules text, or `combination=All` to require every term. Results include card identity, face names, and the printing returned by Scryfall for each unique card.

## Decklists

The application supports `one-name-per-line`, `quantity-name`, and `deckstats` decklist formats. Deckstats files accept a leading quantity, ignore blank lines, and ignore lines beginning with `//`. Format tags such as `[deckstats]` can identify a format; untagged legacy files are detected when possible or can be parsed with an explicitly selected format. Decks are stored as JSON files under the current user's local application data directory.

## Desktop client

Run `dotnet run --project src/DeckBuilder.Desktop` to start the Avalonia
desktop application. Create or select a local deck, search by one or more card
names or rules-text terms, select multiple results to add them together, and
preview an image when exactly one result is selected. If a card image is
unavailable, the desktop shows a 672 × 936 placeholder. Deck edits are saved immediately. The toolbar
also provides decklist import/export and PDF generation. Use **Image cache...**
for the secondary cache inventory, preview, and selected-image refresh
workflow.

## Card image cache

Card-face images are cached as files under the current user's local application data directory. Cache lookup is by card, face, and image size; `ICardImageSource.RefreshAsync` explicitly replaces a cached image. The high-resolution variant uses Scryfall's `large` image.

The desktop client provides a secondary image-cache window to browse cached
faces, preview images, and explicitly refresh a selected image. Cache
enumeration is exposed through the application-layer
`ICardImageCacheInventory` contract.

## Solution structure

- `DeckBuilder.Domain`: domain types and rules; no infrastructure dependencies.
- `DeckBuilder.Application`: use cases and ports; depends on Domain.
- `DeckBuilder.Infrastructure`: external providers, persistence, image cache, and PDF implementation; depends on Application.
- `DeckBuilder.Api`: HTTP boundary; composes Application and Infrastructure.
- `DeckBuilder.Desktop`: Avalonia desktop client; composes Application and Infrastructure.
- `DeckBuilder.Tests`: unit tests for domain rules and application contracts.
- The web and CLI clients will use the shared application capabilities through the API or application layer, as appropriate to their runtime.

See [architecture decisions](docs/architecture.md) for current technology choices.
