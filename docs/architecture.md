# Architecture decisions

## Runtime and project boundaries

Use .NET 10 LTS. Keep card/deck rules in `DeckBuilder.Domain`, use cases and provider contracts in `DeckBuilder.Application`, and external integrations in `DeckBuilder.Infrastructure`. `DeckBuilder.Api` is the HTTP composition boundary. Client-specific projects are added in their delivery stages and must reuse the shared contracts rather than duplicate deck behavior.

The desktop product is single-user and local-first, with deck persistence on the user's computer. The web product is session-oriented: its current deck survives a page refresh through browser tab storage, but the server does not persist user decks. Persistent card-image caching is separate from deck persistence.

## Domain and application contracts

Card identity is distinct from a printing identity. A face is identified by its owning card and face index. Deck entries refer to a card and optionally one of its printings; entries with the same card and printing combine quantities.

Name-search criteria explicitly define a match mode (`Contains`, `Equals`, or `StartsWith`) and whether multiple terms combine with `Any` or `All`. `ICardCatalog`, `IDeckRepository`, and `ICardImageSource` are application-owned ports. The repository is for persistent clients such as desktop; the web client keeps its deck in browser tab storage instead of persisting it through that repository.

## External card data

Use Scryfall as the initial card data and image source, behind an application-owned provider interface. The API exposes name search at `GET /api/cards/search`; it accepts repeated `name` parameters and optional `matchMode` (`Contains`, `Equals`, `StartsWith`) and `combination` (`Any`, `All`) parameters. Keep Scryfall-specific request/response handling in Infrastructure. Requests identify the application, pagination is paced, and external provider failures are surfaced rather than converted to successful empty results.

## PDF generation

Use PDFsharp 6 for PDF generation, subject to confirming the exact package and license terms during the PDF-export stage. Keep PDFsharp behind an Infrastructure implementation so the rest of the application does not depend on its APIs.

## Client choices

The desktop client is planned with Avalonia for cross-platform .NET UI. The web client is planned with Blazor. The CLI will be a .NET console application. Client projects and their dependencies are introduced with the corresponding implementation stages.

## CI contract

GitHub Actions restores and builds the solution, runs domain unit tests, and smoke-tests the API health endpoint using the .NET 10 SDK for pushes and pull requests.
