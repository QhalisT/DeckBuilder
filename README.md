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
- Search cards: `GET /api/cards/search?name=seal%20of%20fire`

Card search uses case-insensitive `Contains` matching and requires every term
to match. Whitespace, commas, and `|` separate terms; double quotes keep a
phrase together. For example, `seal of fire` is three terms, while
`"seal of fire"` is one phrase. In an API URL, encode the quotes, for example
`name=%22seal%20of%20fire%22`. Repeated `name` parameters are supported and
all their terms must match. The former `combination` parameter is rejected.
Set `field=RulesText` to search Oracle rules text. Add `type=Creature` (or
another card type) to filter by type; omit it or use `type=Any` for all types.
A card matches if either face has the selected type. Results include the card's
type line, identity, face names, and the printing returned by Scryfall.

For a type-only search, omit the text, for example
`GET /api/cards/search?type=Creature&legality=Modern`. At least one search term
is still required when the type is `Any`. Large type-only searches may take
longer because all result pages are fetched.

## Decklists

The application supports `one-name-per-line`, `quantity-name`, and `deckstats` decklist formats. Deckstats files accept a leading quantity, ignore blank lines, and ignore lines beginning with `//`. Format tags such as `[deckstats]` can identify a format; untagged legacy files are detected when possible or can be parsed with an explicitly selected format. Decks are stored as JSON files under the current user's local application data directory.

## Desktop client

Run `dotnet run --project src/DeckBuilder.Desktop` to start the Avalonia
desktop application. Create or select a local deck, search by one or more card
names or rules-text terms, select multiple results to add them together, or
right-click a selected result to add the selection. Right-clicking an unselected
result adds only that card. Optionally filter by card type; **Any** leaves types
unrestricted. Press Search
or Enter to run a search; changing filters does not search automatically. Hover
over a result to see its rules text, or select exactly one to preview its image.
With a specific type selected, an empty search finds all cards of that type in
the selected legality format. If a card image is unavailable, the desktop
shows a 672 × 936 placeholder. Deck edits are saved immediately. The toolbar
also provides decklist import/export and PDF generation. Use **Image cache...**
for the secondary cache inventory, preview, and selected-image refresh
workflow.

Right-click a deck entry to toggle commander status, remove the card, or change
its count. The Commander menu item is enabled for cards with a Creature or
Planeswalker type on either face; unknown types are disabled. Existing
commander selections are not changed automatically. Commanders are shown in
red. A deck can have up to two distinct commanders; other Commander-format
rules are not validated. Commander selections are saved with the deck, but the
supported text decklist formats export only names and quantities.

Deck entries are grouped as commanders, planeswalkers, creatures, artifacts,
enchantments, instants, sorceries, other cards, and lands, with names sorted
within each group. A card with any land type is grouped with lands unless it is
a commander. Other multi-type cards use the first applicable group; cards with
unknown types appear under Other cards. Desktop text and PDF exports follow
this same order; PDF export omits basic lands.

The deck summary includes the number of images for PDF printing, counting each
face and copy and excluding basic lands. PDF export also excludes basic lands.
If card type or face metadata is unavailable, the count is unavailable and PDF
export reports the missing metadata instead of guessing.

Deck snapshots and image-cache metadata retain the full card type line when
known, including multiple types and faces. Image-cache metadata also retains
the card's complete rules text and its supertypes when known. Multiple faces
contribute their supertypes; an empty list means the card has none, while a
missing value means the type line is unknown or predates this metadata.
Existing saved data remains usable;
older cache entries have unknown rules text and possibly an unknown type until
the card is obtained from the catalog and its cached image is accessed again.
Older deck snapshots retain an unknown type until the card is added again. No
automatic migration or network connection is required when opening a deck.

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
