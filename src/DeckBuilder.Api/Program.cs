using DeckBuilder.Application.Cards;
using DeckBuilder.Api.Cards;
using DeckBuilder.Application.Decklists;
using DeckBuilder.Application.Decks;
using DeckBuilder.Application.Images;
using DeckBuilder.Application.Pdf;
using DeckBuilder.Application.Search;
using DeckBuilder.Domain.Search;
using DeckBuilder.Domain.Cards;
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
    CardLegalityFormat? legality,
    CardType? type,
    ICardCatalog cardCatalog,
    HttpRequest request,
    CancellationToken cancellationToken) =>
{
    if (request.Query.ContainsKey("combination"))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["combination"] = ["The combination option is no longer supported; all search terms must match."]
        });
    }

    if (type is not null && !Enum.IsDefined(type.Value))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["type"] = ["The card type is not supported."]
        });
    }

    var inputs = name ?? [];
    if (inputs.All(string.IsNullOrWhiteSpace))
    {
        inputs = [];
    }

    if (inputs.Any(string.IsNullOrWhiteSpace))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["name"] = ["Search values cannot be empty."]
        });
    }

    string[] terms;
    try
    {
        terms = inputs.SelectMany(CardSearchTermParser.Parse).ToArray();
    }
    catch (ArgumentException exception)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["name"] = [exception.Message]
        });
    }

    if (terms.Length == 0 && (type is null || type == CardType.Any))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["name"] = ["Enter a non-empty search term or select a specific card type."]
        });
    }

    var criteria = new CardSearchCriteria(
        terms,
        field ?? CardSearchField.CardName,
        legality,
        type ?? CardType.Any);

    var cards = await cardCatalog.SearchAsync(criteria, cancellationToken);
    return Results.Ok(cards.Select(CardSearchResponse.FromDomain));
});

app.Run();

public partial class Program
{
}
