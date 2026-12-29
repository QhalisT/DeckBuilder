# Architecture decisions

## Runtime and project boundaries

Use .NET 10 LTS. Keep card/deck rules in `DeckBuilder.Domain`, use cases and provider contracts in `DeckBuilder.Application`, and external integrations in `DeckBuilder.Infrastructure`. `DeckBuilder.Api` is the HTTP composition boundary. Client-specific projects are added in their delivery stages and must reuse the shared contracts rather than duplicate deck behavior.

The desktop product is single-user and local-first, with deck persistence on the user's computer. The web product is session-oriented: its current deck survives a page refresh through browser tab storage, but the server does not persist user decks. Persistent card-image caching is separate from deck persistence.

## External card data

Use Scryfall as the initial card data and image source, behind an application-owned provider interface. Keep Scryfall-specific request/response models in Infrastructure. Respect Scryfall API usage guidance, identify the application in requests, and avoid unnecessary repeated requests through caching.

## PDF generation

Use PDFsharp 6 for PDF generation, subject to confirming the exact package and license terms during the PDF-export stage. Keep PDFsharp behind an Infrastructure implementation so the rest of the application does not depend on its APIs.

## Client choices

The desktop client is planned with Avalonia for cross-platform .NET UI. The web client is planned with Blazor. The CLI will be a .NET console application. Client projects and their dependencies are introduced with the corresponding implementation stages.

## Initial CI contract

GitHub Actions restores, builds, and tests the solution using the .NET 10 SDK for pushes and pull requests. The foundation includes a minimal API health endpoint so a later smoke-test stage can verify API startup.
