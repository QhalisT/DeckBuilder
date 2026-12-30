using System.Net.Http.Headers;
using DeckBuilder.Application.Cards;
using DeckBuilder.Application.Decklists;
using DeckBuilder.Application.Decks;
using DeckBuilder.Application.Images;
using DeckBuilder.Application.Pdf;
using DeckBuilder.Infrastructure.Cards;
using DeckBuilder.Infrastructure.Decks;
using DeckBuilder.Infrastructure.Images;
using DeckBuilder.Infrastructure.Pdf;
using DeckBuilder.Infrastructure.Settings;

namespace DeckBuilder.Desktop.Services;

public sealed class DesktopServices
{
    private DesktopServices(
        ICardCatalog cardCatalog,
        IDeckRepository deckRepository,
        DeckService deckService,
        ICardImageSource imageSource,
        ICardImageCacheInventory imageCacheInventory,
        JsonFileWindowPlacementStore windowSettingsStore,
        DecklistDeckImportService decklistImport,
        DecklistExportService decklistExport,
        IDeckPdfExporter pdfExporter)
    {
        CardCatalog = cardCatalog;
        DeckRepository = deckRepository;
        DeckService = deckService;
        ImageSource = imageSource;
        ImageCacheInventory = imageCacheInventory;
        WindowSettingsStore = windowSettingsStore;
        DecklistImport = decklistImport;
        DecklistExport = decklistExport;
        PdfExporter = pdfExporter;
    }

    public ICardCatalog CardCatalog { get; }

    public IDeckRepository DeckRepository { get; }

    public DeckService DeckService { get; }

    public ICardImageSource ImageSource { get; }

    public ICardImageCacheInventory ImageCacheInventory { get; }

    public JsonFileWindowPlacementStore WindowSettingsStore { get; }

    public DecklistDeckImportService DecklistImport { get; }

    public DecklistExportService DecklistExport { get; }

    public IDeckPdfExporter PdfExporter { get; }

    public static DesktopServices Create()
    {
        var applicationDataDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(applicationDataDirectory))
        {
            applicationDataDirectory = AppContext.BaseDirectory;
        }

        var dataDirectory = Path.Combine(applicationDataDirectory, "DeckBuilder");
        var windowSettingsStore = new JsonFileWindowPlacementStore(Path.Combine(dataDirectory, "window.json"));
        var cardHttpClient = CreateScryfallClient();
        var imageHttpClient = CreateScryfallClient();
        imageHttpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));

        ICardCatalog cardCatalog = new ScryfallCardCatalog(cardHttpClient);
        IDeckRepository deckRepository = new JsonFileDeckRepository(Path.Combine(dataDirectory, "decks"));
        var imageSource = new FileSystemCardImageSource(
            Path.Combine(dataDirectory, "images"),
            cardCatalog,
            imageHttpClient);
        var formats = new IDecklistFormat[]
        {
            new OneNamePerLineDecklistFormat(),
            new QuantityNameDecklistFormat(),
            new DeckstatsDecklistFormat()
        };
        var formatRegistry = new DecklistFormatRegistry(formats);
        var importService = new DecklistImportService(formatRegistry);
        var deckService = new DeckService(deckRepository);

        return new DesktopServices(
            cardCatalog,
            deckRepository,
            deckService,
            imageSource,
            imageSource,
            windowSettingsStore,
            new DecklistDeckImportService(importService, cardCatalog),
            new DecklistExportService(formatRegistry),
            new PdfSharpDeckPdfExporter(imageSource));
    }

    private static HttpClient CreateScryfallClient()
    {
        var client = new HttpClient
        {
            BaseAddress = new Uri("https://api.scryfall.com/")
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeckBuilder/1.0");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }
}
