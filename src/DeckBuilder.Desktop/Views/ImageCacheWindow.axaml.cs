using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using DeckBuilder.Application.Images;
using DeckBuilder.Desktop.Services;

namespace DeckBuilder.Desktop.Views;

public sealed partial class ImageCacheWindow : Window
{
    private readonly ICardImageCacheInventory _inventory;
    private readonly ICardImageSource _imageSource;
    private Bitmap? _previewBitmap;

    public ImageCacheWindow() : this(DesktopServices.Create())
    {
    }

    private ImageCacheWindow(DesktopServices services)
        : this(services.ImageCacheInventory, services.ImageSource)
    {
    }

    public ImageCacheWindow(ICardImageCacheInventory inventory, ICardImageSource imageSource)
    {
        _inventory = inventory;
        _imageSource = imageSource;
        InitializeComponent();
        Opened += async (_, _) => await RunUiActionAsync(() => LoadInventoryAsync());
        Closed += (_, _) => _previewBitmap?.Dispose();
    }

    private async void CachedImagesList_SelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        await RunUiActionAsync(ShowPreviewAsync);

    private async void RefreshSelected_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            var item = RequiredSelectedImage();
            try
            {
                await using var refreshed = await _imageSource.RefreshAsync(
                    item.Image.FaceId,
                    item.Image.Variant);
                await ShowPreviewAsync(refreshed, item);
                await LoadInventoryAsync(item);
                SetStatus($"Refreshed {item.DisplayName}.");
            }
            catch (InvalidDataException exception)
            {
                ShowUnavailablePreview(item, exception);
            }
        });

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();

    private async Task LoadInventoryAsync(CachedImageRow? selected = null)
    {
        var images = await _inventory.GetCachedImagesAsync();
        var rows = images.Select(image => new CachedImageRow(
            image,
            $"{image.CardName ?? image.FaceId.CardId.Value} · face {image.FaceId.Index + 1} · " +
            $"{image.Variant} · {FormatBytes(image.SizeInBytes)}"))
            .ToArray();
        CachedImagesList.ItemsSource = rows;
        InventorySummary.Text = $"{rows.Length} cached image(s).";
        if (selected is not null)
        {
            CachedImagesList.SelectedItem = rows.SingleOrDefault(row =>
                row.Image.FaceId == selected.Image.FaceId && row.Image.Variant == selected.Image.Variant);
        }
    }

    private async Task ShowPreviewAsync()
    {
        if (CachedImagesList.SelectedItem is CachedImageRow selected)
        {
            try
            {
                await using var stream = await _imageSource.GetImageAsync(
                    selected.Image.FaceId,
                    selected.Image.Variant);
                await ShowPreviewAsync(stream, selected);
            }
            catch (InvalidDataException exception)
            {
                ShowUnavailablePreview(selected, exception);
            }
        }
    }

    private void ShowUnavailablePreview(CachedImageRow selected, InvalidDataException exception)
    {
        _previewBitmap?.Dispose();
        _previewBitmap = CardImagePlaceholder.CreateBitmap();
        PreviewImage.Source = _previewBitmap;
        var cardName = selected.Image.CardName ?? selected.Image.FaceId.CardId.Value;
        PreviewDescription.Text = $"{cardName} · Image unavailable";
        SetStatus(exception.Message, isError: true);
    }

    private async Task ShowPreviewAsync(Stream stream, CachedImageRow selected)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        buffer.Position = 0;
        var newBitmap = new Bitmap(buffer);
        _previewBitmap?.Dispose();
        _previewBitmap = newBitmap;
        PreviewImage.Source = _previewBitmap;
        var cardName = selected.Image.CardName ?? selected.Image.FaceId.CardId.Value;
        var faceName = selected.Image.FaceName ?? $"face {selected.Image.FaceId.Index + 1}";
        PreviewDescription.Text =
            $"{cardName}, {faceName} · " +
            $"{selected.Image.Variant} · {selected.Image.CachedAtUtc.LocalDateTime:g}";
    }

    private CachedImageRow RequiredSelectedImage() =>
        CachedImagesList.SelectedItem as CachedImageRow
        ?? throw new InvalidOperationException("Select a cached image first.");

    private async Task RunUiActionAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception) when (exception is
            InvalidDataException or
            IOException or
            UnauthorizedAccessException or
            HttpRequestException or
            ArgumentException or
            InvalidOperationException or
            System.Text.Json.JsonException or
            OperationCanceledException)
        {
            SetStatus(exception.Message, isError: true);
        }
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusText.Text = message;
        StatusText.Foreground = isError ? Avalonia.Media.Brushes.DarkRed : Avalonia.Media.Brushes.DarkSlateGray;
    }

    private static string FormatBytes(long bytes) =>
        bytes < 1024 ? $"{bytes} B" :
        bytes < 1024 * 1024 ? $"{bytes / 1024d:0.#} KB" :
        $"{bytes / (1024d * 1024):0.#} MB";

    private sealed record CachedImageRow(CachedCardImage Image, string DisplayName);

    private void InitializeComponent()
    {
        Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(this);
        InventorySummary = GetNamedControl<TextBlock>("InventorySummary");
        PreviewDescription = GetNamedControl<TextBlock>("PreviewDescription");
        StatusText = GetNamedControl<TextBlock>("StatusText");
        CachedImagesList = GetNamedControl<ListBox>("CachedImagesList");
        PreviewImage = GetNamedControl<Image>("PreviewImage");
    }

    private T GetNamedControl<T>(string name) where T : Control =>
        this.FindControl<T>(name)
        ?? throw new InvalidOperationException($"Image cache view is missing the '{name}' control.");
}
