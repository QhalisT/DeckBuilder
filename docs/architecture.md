# Architecture decisions

## Runtime and project boundaries

Use .NET 10 LTS. Keep card/deck rules in `DeckBuilder.Domain`, use cases and provider contracts in `DeckBuilder.Application`, and external integrations in `DeckBuilder.Infrastructure`. `DeckBuilder.Api` is the HTTP composition boundary. Client-specific projects are added in their delivery stages and must reuse the shared contracts rather than duplicate deck behavior.

The desktop product is single-user and local-first, with deck persistence on the user's computer. The web product is session-oriented: its current deck survives a page refresh through browser tab storage, but the server does not persist user decks. Persistent card-image caching is separate from deck persistence.

## Deck persistence and text formats

Desktop deck persistence is implemented by `JsonFileDeckRepository`, which stores one atomic JSON file per deck under the user's local application data directory. `DeckService` owns create, list, rename, card-add, quantity-update, remove, and delete operations.

Each persisted deck entry includes a card metadata snapshot containing its name
and face names, in addition to its card ID, quantity, and optional printing ID.
Search additions and imports save this snapshot together with high-resolution
images for every face. This makes complete saved decks self-contained for
offline text and PDF export.

Decklist formats implement the application-owned `IDecklistFormat` contract. The registry routes a first-line tag such as `[deckstats]` to its parser. Untagged legacy formats are detected conservatively; ambiguous mixed syntax returns a line-specific error, and callers can explicitly select a format. Future formats should use a tag to avoid adding ambiguous heuristics. Parsing errors block import, while card lookup errors are reported per entry and successfully resolved cards can still be imported. The desktop importer checks complete local card/image metadata before querying Scryfall, caches images for resolved faces, shows progress, supports cancellation, and disables other main-window actions until complete.

The initial formats are `one-name-per-line`, `quantity-name`, and `deckstats`. Deckstats lines contain a positive count followed by a card name; blank lines and `//` comment lines are ignored. Export uses the selected format, with format tags included for formats that opt in.

## Card image cache

`FileSystemCardImageSource` stores one file per card face and requested image variant under the user's local application data directory. It uses the printing selected by Scryfall's unique-card lookup, requests the matching face image, and writes downloads to a temporary file before replacing the cache entry. Cached images stay until `RefreshAsync` is explicitly called. The `HighResolution` variant maps to Scryfall's `large` image.

`ICardImageCacheInventory` enumerates cached card-face images, variants, file
sizes, and cache timestamps. `FileSystemCardImageSource` implements the
inventory contract and writes sidecar metadata for cache entries as they are
read or refreshed. The desktop image-cache maintenance screen uses this
inventory for browsing and previews; selected images can be explicitly
refreshed. This is a secondary maintenance workflow, not part of the main deck
editing screen. Image files from before inventory metadata was added are
preserved; they become enumerable when the corresponding face is read or
refreshed, since the existing hashed filenames do not reveal card identity.

## Domain and application contracts

Card identity is distinct from a printing identity. A face is identified by its owning card and face index. Deck entries refer to a card and optionally one of its printings; entries with the same card and printing combine quantities.

Card searches select either card name or rules text and always use case-insensitive contains matching. Multiple terms combine with `Any` or `All`. Searches can optionally constrain results to cards legal in Commander, Modern, or Standard. `ICardCatalog`, `IDeckRepository`, and `ICardImageSource` are application-owned ports. The repository is for persistent clients such as desktop; the web client keeps its deck in browser tab storage instead of persisting it through that repository.

## External card data

Use Scryfall as the initial card data and image source, behind an application-owned provider interface. The API exposes search at `GET /api/cards/search`; it accepts repeated `name` parameters as search terms and optional `field` (`CardName`, `RulesText`), `combination` (`Any`, `All`), and `legality` (`Commander`, `Modern`, `Standard`) parameters. Matching always uses case-insensitive contains semantics. The desktop search defaults to card name and Commander legality. Keep Scryfall-specific request/response handling in Infrastructure. Requests identify the application, pagination is paced, and external provider failures are surfaced rather than converted to successful empty results.

## PDF generation

`IDeckPdfExporter` is the application-owned export contract, implemented by
`PdfSharpDeckPdfExporter` in Infrastructure and registered in the API's
dependency-injection container. It generates exact A4 portrait pages
(210 mm by 297 mm) with a centered three-by-three grid. Each 63 mm by 88 mm
slot contains a high-resolution card-face image fitted without cropping;
images repeat by deck quantity, and every face is a separate slot rather than
a duplex side. The current stage provides the exporter through dependency
injection; it does not add an HTTP download route.

An empty deck, missing card snapshot, or missing cached image fails with
`InvalidDataException`. PDF-generation exceptions propagate to the caller
rather than being hidden.

Decklist export formats names and quantities from the saved card snapshots and
does not query the card catalog. PDF export likewise uses the saved face names
and only reads cached high-resolution images; a missing snapshot or image
causes an explicit `InvalidDataException` instead of a network request. Images
are loaded once per face and reused for repeated copies. Older deck entries
without snapshots remain loadable but must be enriched before they can be
exported offline.

The Infrastructure project uses the PDFsharp Core NuGet package, version
6.1.1, whose package metadata declares the MIT license. Version 6.5.1 instead
declares AGPL-3.0-only and enforces license validation when a PDF document is
created, so the MIT-licensed 6.1.1 release line is selected. Review the
license terms before changing PDFsharp release lines.

## Desktop client

`DeckBuilder.Desktop` is the Avalonia single-user local-first client. It
composes the application and infrastructure services directly, uses the local
JSON deck repository, and saves each deck edit immediately. Its main window
provides deck selection/editing, multi-term card search, decklist import and
export, and PDF generation. The infrequently used image-cache inventory and
preview workflow is in a separate window.

## Other client choices

The web client is planned with Blazor. The CLI will be a .NET console
application. Client projects and their dependencies are introduced with the
corresponding implementation stages.

## CI contract

GitHub Actions restores and builds the solution, runs domain unit tests, and smoke-tests the API health endpoint using the .NET 10 SDK for pushes and pull requests.
