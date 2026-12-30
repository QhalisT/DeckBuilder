using DeckBuilder.Application.Cards;
using DeckBuilder.Api.Cards;
using DeckBuilder.Application.Decklists;
using DeckBuilder.Application.Decks;
using DeckBuilder.Application.Images;
using DeckBuilder.Application.Pdf;
using DeckBuilder.Domain.Search;
using DeckBuilder.Infrastructure.Cards;
using DeckBuilder.Infrastructure.Decks;
using DeckBuilder.Infrastructure.Images;
using DeckBuilder.Infrastructure.Pdf;

var builder = WebApplication.CreateBuilder(args);
var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
if (string.IsNullOrWhiteSpace(localApplicationData))
{
    localApplicationData = AppContext.BaseDirectory;
}

var deckBuilderDataDirectory = Path.Combine(localApplicationData, "DeckBuilder");
builder.Services.AddHttpClient<ICardCatalog, ScryfallCardCatalog>(client =>
{
    client.BaseAddress = new Uri("https://api.scryfall.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("DeckBuilder/1.0");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddHttpClient("ScryfallCardImages", client =>
{
    client.BaseAddress = new Uri("https://api.scryfall.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("DeckBuilder/1.0");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    client.DefaultRequestHeaders.Accept.ParseAdd("image/*");
});
builder.Services.AddSingleton<IDeckRepository>(
    _ => new JsonFileDeckRepository(Path.Combine(deckBuilderDataDirectory, "decks")));
builder.Services.AddTransient<ICardImageSource>(services =>
    new FileSystemCardImageSource(
        Path.Combine(deckBuilderDataDirectory, "images"),
        services.GetRequiredService<ICardCatalog>(),
        services.GetRequiredService<IHttpClientFactory>().CreateClient("ScryfallCardImages")));
builder.Services.AddTransient<IDeckPdfExporter, PdfSharpDeckPdfExporter>();
builder.Services.AddSingleton<DeckService>();
builder.Services.AddSingleton<IDecklistFormat, OneNamePerLineDecklistFormat>();
builder.Services.AddSingleton<IDecklistFormat, QuantityNameDecklistFormat>();
builder.Services.AddSingleton<IDecklistFormat, DeckstatsDecklistFormat>();
builder.Services.AddSingleton<DecklistFormatRegistry>();
builder.Services.AddSingleton<DecklistImportService>();
builder.Services.AddTransient<DecklistDeckImportService>();
builder.Services.AddTransient<DecklistExportService>();

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/cards/search", async (
    string[]? name,
    CardSearchField? field,
    SearchTermCombination? combination,
    CardLegalityFormat? legality,
    ICardCatalog cardCatalog,
    CancellationToken cancellationToken) =>
{
    if (name is null || name.Length == 0 || name.Any(string.IsNullOrWhiteSpace))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["name"] = ["At least one non-empty search term is required."]
        });
    }

    var criteria = new CardSearchCriteria(
        name,
        field ?? CardSearchField.CardName,
        combination ?? SearchTermCombination.Any,
        legality);

    var cards = await cardCatalog.SearchAsync(criteria, cancellationToken);
    return Results.Ok(cards.Select(CardSearchResponse.FromDomain));
});

app.Run();

public partial class Program
{
}
