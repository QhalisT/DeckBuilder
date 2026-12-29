using DeckBuilder.Application.Cards;
using DeckBuilder.Api.Cards;
using DeckBuilder.Domain.Search;
using DeckBuilder.Infrastructure.Cards;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient<ICardCatalog, ScryfallCardCatalog>(client =>
{
    client.BaseAddress = new Uri("https://api.scryfall.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("DeckBuilder/1.0");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/cards/search", async (
    string[]? name,
    CardNameMatchMode? matchMode,
    SearchTermCombination? combination,
    ICardCatalog cardCatalog,
    CancellationToken cancellationToken) =>
{
    if (name is null || name.Length == 0 || name.Any(string.IsNullOrWhiteSpace))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["name"] = ["At least one non-empty name search term is required."]
        });
    }

    var criteria = new CardSearchCriteria(
        name,
        matchMode ?? CardNameMatchMode.Contains,
        combination ?? SearchTermCombination.Any);

    var cards = await cardCatalog.SearchAsync(criteria, cancellationToken);
    return Results.Ok(cards.Select(CardSearchResponse.FromDomain));
});

app.Run();

public partial class Program
{
}
