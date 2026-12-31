using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using DeckBuilder.Application.Decklists;
using DeckBuilder.Application.Decks;
using DeckBuilder.Application.Images;
using DeckBuilder.Application.Pdf;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Domain.Search;
using DeckBuilder.Application.Search;
using DeckBuilder.Desktop.Services;
using DeckBuilder.Infrastructure.Settings;

namespace DeckBuilder.Desktop.Views;

public sealed partial class MainWindow : Window
{
    private readonly DesktopServices _services;
    private readonly JsonFileWindowPlacementStore _windowSettingsStore;
    private readonly Dictionary<CardId, Card> _cardCache = [];
    private Deck? _currentDeck;
    private WindowPlacementSettings? _lastNormalWindowPlacement;
    private DeckListItem? _renamingDeck;
    private bool _isRefreshingDeckList;
    private bool _isRestoringWindowPlacement;
    private bool _isDeckOperationInProgress;
    private bool _isSearchInProgress;
    private CancellationTokenSource? _deckOperationCancellation;
    private CancellationTokenSource? _previewLoadCancellation;
    private CancellationTokenSource? _deckTooltipLoadCancellation;
    private readonly List<Bitmap> _selectedCardPreviewBitmaps = [];
    private readonly List<Bitmap> _deckTooltipBitmaps = [];

    public MainWindow() : this(DesktopServices.Create())
    {
    }

    public MainWindow(DesktopServices services)
    {
        _services = services;
        _windowSettingsStore = services.WindowSettingsStore;
        InitializeComponent();
        Opened += async (_, _) =>
        {
            RestoreWindowPlacement();
            await RunUiActionAsync(async () =>
            {
                await LoadCachedCardMetadataAsync();
                await LoadDecksAsync();
            });
        };
        PositionChanged += (_, _) => RememberNormalWindowPlacement();
        SizeChanged += (_, _) => RememberNormalWindowPlacement();
        Closing += (_, _) => SaveWindowPlacement();
        Closed += (_, _) =>
        {
            _deckOperationCancellation?.Cancel();
            _previewLoadCancellation?.Cancel();
            _deckTooltipLoadCancellation?.Cancel();
            _deckTooltipLoadCancellation?.Dispose();
            _previewLoadCancellation = null;
            _deckTooltipLoadCancellation = null;
            DisposePreviewBitmaps();
            DisposeDeckTooltipBitmaps();
        };
    }

    private void RestoreWindowPlacement()
    {
        try
        {
            var settings = _windowSettingsStore.Load();
            if (settings is null)
            {
                return;
            }

            var position = new PixelPoint(settings.X, settings.Y);
            var screens = Screens.All;
            if (screens.Count > 0 && !screens.Any(screen => screen.WorkingArea.Contains(position)))
            {
                SetStatus("Saved window position is no longer on a connected screen; using the default position.");
                return;
            }

            _isRestoringWindowPlacement = true;
            Width = settings.Width;
            Height = settings.Height;
            Position = position;
            _lastNormalWindowPlacement = settings with { IsMaximized = false };
            if (settings.IsMaximized)
            {
                WindowState = WindowState.Maximized;
            }
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            InvalidDataException or
            JsonException)
        {
            SetStatus($"Could not restore window settings: {exception.Message}", isError: true);
        }
        finally
        {
            _isRestoringWindowPlacement = false;
        }
    }

    private void RememberNormalWindowPlacement()
    {
        if (_isRestoringWindowPlacement || WindowState != WindowState.Normal)
        {
            return;
        }

        var bounds = Bounds;
        var settings = new WindowPlacementSettings(
            Position.X,
            Position.Y,
            bounds.Width,
            bounds.Height,
            IsMaximized: false);
        if (settings.HasValidBounds)
        {
            _lastNormalWindowPlacement = settings;
        }
    }

    private void SaveWindowPlacement()
    {
        try
        {
            RememberNormalWindowPlacement();
            var settings = _lastNormalWindowPlacement
                ?? new WindowPlacementSettings(Position.X, Position.Y, Bounds.Width, Bounds.Height, false);
            _windowSettingsStore.Save(settings with { IsMaximized = WindowState == WindowState.Maximized });
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            InvalidDataException or
            ArgumentException)
        {
            SetStatus($"Could not save window settings: {exception.Message}", isError: true);
        }
    }

    private async void CreateDeck_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            var name = await RequestDeckNameAsync("New deck", "Create");
            if (name is null)
            {
                return;
            }

            var deck = await _services.DeckService.CreateAsync(name);
            await LoadDecksAsync(deck.Id);
            SetStatus($"Created deck '{deck.Name}'.");
        });

    private async void RenameDeck_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() =>
        {
            BeginDeckRename(RequiredSelectedDeckListItem());
            return Task.CompletedTask;
        });

    private async void DeleteDeck_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() => DeleteDeckAsync(RequiredCurrentDeck()));

    private async void DeckContextRename_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() =>
        {
            BeginDeckRename(RequiredSelectedDeckListItem());
            return Task.CompletedTask;
        });

    private async void DeckContextDelete_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() => DeleteDeckAsync(RequiredSelectedDeckListItem().Deck));

    private void DeckRow_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control control &&
            e.GetCurrentPoint(control).Properties.IsRightButtonPressed &&
            control.DataContext is DeckListItem item)
        {
            DeckList.SelectedItem = item;
        }
    }

    private async void DeckNameEditor_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox editor || editor.DataContext is not DeckListItem item)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await CommitDeckRenameAsync(item);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelDeckRename(item);
        }
    }

    private void DeckNameEditor_AttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox editor && editor.DataContext is DeckListItem item)
        {
            item.NameEditor = editor;
            if (item.IsRenaming)
            {
                FocusDeckNameEditor(item);
            }
        }
    }

    private void DeckNameEditor_DetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox editor &&
            editor.DataContext is DeckListItem item &&
            ReferenceEquals(item.NameEditor, editor))
        {
            item.NameEditor = null;
        }
    }

    private async Task DeleteDeckAsync(Deck deck)
    {
        if (!await ConfirmAsync($"Delete '{deck.Name}'? This cannot be undone."))
        {
            return;
        }

        if (_renamingDeck is not null)
        {
            CancelDeckRename(_renamingDeck);
        }

        await _services.DeckService.DeleteAsync(deck.Id);
        _currentDeck = null;
        await LoadDecksAsync();
        SetStatus($"Deleted deck '{deck.Name}'.");
    }

    private void BeginDeckRename(DeckListItem item)
    {
        if (_renamingDeck is not null && !ReferenceEquals(_renamingDeck, item))
        {
            CancelDeckRename(_renamingDeck);
        }

        item.EditName = item.Deck.Name;
        item.IsRenaming = true;
        _renamingDeck = item;
        Dispatcher.UIThread.Post(() => FocusDeckNameEditor(item));
    }

    private void FocusDeckNameEditor(DeckListItem item)
    {
        if (!item.IsRenaming || item.NameEditor is not { } editor)
        {
            return;
        }

        editor.Focus();
        editor.SelectAll();
    }

    private void CancelDeckRename(DeckListItem item)
    {
        item.EditName = item.Deck.Name;
        item.IsRenaming = false;
        if (ReferenceEquals(_renamingDeck, item))
        {
            _renamingDeck = null;
        }
    }

    private async Task CommitDeckRenameAsync(DeckListItem item) =>
        await RunUiActionAsync(async () =>
        {
            var name = RequiredDeckName(item.EditName);
            var updated = await _services.DeckService.RenameAsync(item.Deck.Id, name);
            _renamingDeck = null;
            await LoadDecksAsync(updated.Id);
            SetStatus($"Renamed deck to '{updated.Name}'.");
        });

    private async void DeckList_SelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            if (_isRefreshingDeckList)
            {
                return;
            }

            if (_renamingDeck is not null &&
                !ReferenceEquals(DeckList.SelectedItem, _renamingDeck))
            {
                CancelDeckRename(_renamingDeck);
            }

            _currentDeck = (DeckList.SelectedItem as DeckListItem)?.Deck;
            await RenderDeckAsync();
        });

    private async void Search_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            if (_isSearchInProgress)
            {
                return;
            }

            _isSearchInProgress = true;
            SearchButton.IsEnabled = false;
            ClearSearchButton.IsEnabled = false;
            SearchTermsBox.IsEnabled = false;
            SearchFieldBox.IsEnabled = false;
            CombinationBox.IsEnabled = false;
            LegalityBox.IsEnabled = false;
            CardTypeBox.IsEnabled = false;
            try
            {
                ClearSearchPreview();
                var terms = CardSearchTermParser.Parse(SearchTermsBox.Text ?? string.Empty);
                var criteria = new CardSearchCriteria(
                    terms,
                    Enum.Parse<CardSearchField>(SelectedTag(SearchFieldBox), ignoreCase: true),
                    Enum.Parse<SearchTermCombination>(SelectedTag(CombinationBox), ignoreCase: true),
                    Enum.Parse<CardLegalityFormat>(SelectedTag(LegalityBox), ignoreCase: true),
                    Enum.Parse<CardType>(SelectedTag(CardTypeBox), ignoreCase: true));
                var searchTask = _services.CardCatalog.SearchAsync(criteria);
                if (await Task.WhenAny(searchTask, Task.Delay(TimeSpan.FromMilliseconds(200))) != searchTask)
                {
                    SearchProgressBar.IsVisible = true;
                    SearchProgressText.IsVisible = true;
                }

                var cards = await searchTask;
                SearchResults.ItemsSource = cards;
                ClearSearchPreview();
                SetStatus($"Found {cards.Count} card(s).");
            }
            finally
            {
                SearchProgressBar.IsVisible = false;
                SearchProgressText.IsVisible = false;
                SearchButton.IsEnabled = true;
                ClearSearchButton.IsEnabled = true;
                SearchTermsBox.IsEnabled = true;
                SearchFieldBox.IsEnabled = true;
                CombinationBox.IsEnabled = true;
                LegalityBox.IsEnabled = true;
                CardTypeBox.IsEnabled = true;
                _isSearchInProgress = false;
            }
        });

    private void SearchTermsBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        if (_isSearchInProgress)
        {
            return;
        }

        if (ShouldClearEmptySearch())
        {
            ClearSearch_Click(sender, e);
            return;
        }

        Search_Click(sender, e);
    }

    private bool ShouldClearEmptySearch() =>
        string.IsNullOrWhiteSpace(SearchTermsBox.Text) &&
        Enum.Parse<CardType>(SelectedTag(CardTypeBox), ignoreCase: true) == CardType.Any;

    private async void ClearSearch_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() =>
        {
            SearchResults.ItemsSource = null;
            ClearSearchPreview();
            SetStatus("Search results cleared.");
            return Task.CompletedTask;
        });

    private async void AddCard_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            var deck = RequiredCurrentDeck();
            var cards = SearchResults.SelectedItems?.OfType<Card>().ToArray() ?? [];
            if (cards.Length == 0)
            {
                throw new InvalidOperationException("Select one or more search results to add.");
            }

            await AddCardsToDeckAsync(deck, cards);
        });

    private async void SearchResultContextMenu_Opened(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() =>
        {
            var menu = sender as ContextMenu
                ?? throw new InvalidOperationException("The search result menu is unavailable.");
            var item = menu.Items.OfType<MenuItem>().Single();
            item.IsEnabled = false;
            item.Tag = null;
            var card = item.DataContext as Card
                ?? throw new InvalidOperationException("The selected search result is unavailable.");
            var selectedCards = SearchResults.SelectedItems?.OfType<Card>().ToArray() ?? [];
            var cards = SearchResultSelection.ForContextMenu(card, selectedCards);
            item.Tag = cards;
            item.Header = cards.Length > 1 ? "Add Cards to deck" : "Add Card to deck";
            item.IsEnabled = true;
            return Task.CompletedTask;
        });

    private async void SearchResultAddToDeck_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            var deck = RequiredCurrentDeck();
            var cards = (sender as MenuItem)?.Tag as Card[]
                ?? throw new InvalidOperationException("The selected search result is unavailable.");
            await AddCardsToDeckAsync(deck, cards);
        });

    private async Task AddCardsToDeckAsync(Deck deck, Card[] cards)
    {
        var cancellation = BeginDeckOperation("Adding cards to deck");
        try
        {
            var imageFaces = cards
                .SelectMany(card => card.Faces.Select(face => (Card: card, Face: face)))
                .ToArray();
            UpdateDeckImportProgress(new DeckImportProgress("Caching card images", 0, imageFaces.Length));
            for (var index = 0; index < imageFaces.Length; index++)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                await using var image = await _services.ImageSource.GetImageAsync(
                    imageFaces[index].Card,
                    imageFaces[index].Face,
                    CardImageVariant.HighResolution,
                    cancellation.Token);
                UpdateDeckImportProgress(new DeckImportProgress(
                    "Caching card images",
                    index + 1,
                    imageFaces.Length));
            }

            var updatedDeck = deck;
            foreach (var card in cards)
            {
                updatedDeck = updatedDeck.AddCard(card);
                _cardCache[card.Id] = card;
            }

            cancellation.Token.ThrowIfCancellationRequested();
            await _services.DeckRepository.SaveAsync(updatedDeck, cancellation.Token);
            _currentDeck = updatedDeck;
            await LoadDecksAsync(_currentDeck.Id);
            SetStatus($"Added {cards.Length} card(s) to '{_currentDeck.Name}'.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            SetStatus("Adding cards canceled.");
        }
        finally
        {
            EndDeckOperation(cancellation);
        }
    }

    private async void SearchResults_SelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        await LoadSelectedCardPreviewAsync();

    private async void ImportDeck_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            var selectedFiles = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import decklist",
                AllowMultiple = false
            });
            if (selectedFiles.Count == 0)
            {
                return;
            }

            var selectedFile = selectedFiles[0];
            var proposedDeckName = Path.GetFileNameWithoutExtension(selectedFile.Name);
            if (string.IsNullOrWhiteSpace(proposedDeckName))
            {
                throw new InvalidDataException("The selected file name cannot be used as a deck name.");
            }

            await using var stream = await selectedFile.OpenReadAsync();
            using var reader = new StreamReader(stream);
            var text = await reader.ReadToEndAsync();
            var cancellation = BeginDeckOperation("Importing decklist");
            var progress = new Progress<DeckImportProgress>(UpdateDeckImportProgress);
            try
            {
                var deckName = await _services.DeckService.GetUniqueDeckNameAsync(
                    proposedDeckName,
                    cancellation.Token);
                var deck = new Deck(new DeckId(Guid.NewGuid().ToString("N")), deckName);
                var importResult = await _services.DecklistImport.ImportIntoAsync(
                    deck,
                    text,
                    SelectedImportFormat(),
                    cancellation.Token,
                    progress,
                    _cardCache.Values.ToArray());
                if (importResult.ImportedDeck is null)
                {
                    SetStatus(string.Join(" | ", importResult.Errors.Select(issue =>
                        $"Line {issue.Line}: {issue.Message}")), isError: true);
                    return;
                }

                var importedCards = importResult.ResolvedCards
                    .GroupBy(card => card.Id)
                    .Select(group => group.First())
                    .ToArray();
                var imageFaces = importedCards
                    .SelectMany(card => card.Faces.Select(face => (Card: card, Face: face)))
                    .ToArray();
                UpdateDeckImportProgress(new DeckImportProgress(
                    "Downloading images",
                    0,
                    imageFaces.Length));
                for (var index = 0; index < imageFaces.Length; index++)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    await using var image = await _services.ImageSource.GetImageAsync(
                        imageFaces[index].Card,
                        imageFaces[index].Face,
                        CardImageVariant.HighResolution,
                        cancellation.Token);
                    UpdateDeckImportProgress(new DeckImportProgress(
                        "Downloading images",
                        index + 1,
                        imageFaces.Length));
                }

                cancellation.Token.ThrowIfCancellationRequested();
                _currentDeck = importResult.ImportedDeck!;
                foreach (var card in importedCards)
                {
                    _cardCache[card.Id] = card;
                }

                await _services.DeckRepository.SaveAsync(_currentDeck, cancellation.Token);
                await LoadDecksAsync(_currentDeck.Id);
                var status = $"Imported {_currentDeck.Entries.Count} distinct card(s) into '{_currentDeck.Name}'.";
                if (importResult.Errors.Count > 0)
                {
                    status += " Some entries were skipped: " + string.Join(" | ", importResult.Errors.Select(issue =>
                        $"Line {issue.Line}: {issue.Message}"));
                }

                SetStatus(status, isError: importResult.Errors.Count > 0);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                SetStatus("Deck import canceled.");
            }
            finally
            {
                EndDeckOperation(cancellation);
            }
        });

    private void CancelDeckOperation_Click(object? sender, RoutedEventArgs e) =>
        _deckOperationCancellation?.Cancel();

    private async void ExportDeck_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            var deck = RequiredCurrentDeck();
            var formatId = SelectedImportFormat() ?? QuantityNameDecklistFormat.Id;
            var content = await _services.DecklistExport.ExportAsync(OrderDeckForDisplay(deck), formatId);
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export decklist",
                SuggestedFileName = $"{deck.Name}.txt",
                DefaultExtension = "txt"
            });
            if (file is null)
            {
                return;
            }

            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(content);
            SetStatus($"Exported '{deck.Name}' as {formatId}.");
        });

    private async void ExportPdf_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            var deck = RequiredCurrentDeck();
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export printable PDF",
                SuggestedFileName = $"{deck.Name}.pdf",
                DefaultExtension = "pdf",
                FileTypeChoices = [new FilePickerFileType("PDF document") { Patterns = ["*.pdf"] }]
            });
            if (file is null)
            {
                return;
            }

            await using (var pdf = await _services.PdfExporter.ExportAsync(
                DeckWithCachedPrintMetadata(OrderDeckForDisplay(deck))))
            await using (var output = await file.OpenWriteAsync())
            {
                await pdf.CopyToAsync(output);
                await output.FlushAsync();
            }

            if (!file.Path.IsFile)
            {
                throw new InvalidOperationException("The exported PDF is not available as a local file.");
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = file.Path.LocalPath,
                UseShellExecute = true
            });
            SetStatus($"Exported and opened '{deck.Name}.pdf'.");
        });

    private async void OpenImageCache_Click(object? sender, RoutedEventArgs e) =>
        await RunUiActionAsync(async () =>
        {
            var window = new ImageCacheWindow(_services.ImageCacheInventory, _services.ImageSource);
            await window.ShowDialog(this);
            SetStatus("Closed image cache.");
        });

    private async Task LoadDecksAsync(
        DeckId? selectDeckId = null,
        CancellationToken cancellationToken = default)
    {
        var decks = await _services.DeckService.ListAsync(cancellationToken);
        _isRefreshingDeckList = true;
        try
        {
            var items = decks.Select(deck => new DeckListItem(deck)).ToArray();
            DeckList.ItemsSource = items;
            if (selectDeckId is not null)
            {
                DeckList.SelectedItem = items.SingleOrDefault(item => item.Deck.Id == selectDeckId);
            }
            else if (_currentDeck is not null)
            {
                DeckList.SelectedItem = items.SingleOrDefault(item => item.Deck.Id == _currentDeck.Id);
            }
            else if (items.Length > 0)
            {
                DeckList.SelectedIndex = 0;
            }
        }
        finally
        {
            _isRefreshingDeckList = false;
        }

        _currentDeck = (DeckList.SelectedItem as DeckListItem)?.Deck;
        await RenderDeckAsync(cancellationToken);
    }

    private async Task LoadCachedCardMetadataAsync(CancellationToken cancellationToken = default)
    {
        var images = await _services.ImageCacheInventory.GetCachedImagesAsync(cancellationToken);
        foreach (var cardImages in images.GroupBy(image => image.FaceId.CardId))
        {
            var highResolutionImages = cardImages
                .Where(image => image.Variant == CardImageVariant.HighResolution && image.FaceCount > 0)
                .Where(image => !string.IsNullOrWhiteSpace(image.CardName) &&
                    !string.IsNullOrWhiteSpace(image.FaceName))
                .ToArray();
            if (highResolutionImages.Length == 0)
            {
                continue;
            }

            var faceImages = highResolutionImages
                .GroupBy(image => image.FaceId.Index)
                .Select(group => group.First())
                .OrderBy(image => image.FaceId.Index)
                .ToArray();
            var faceCount = highResolutionImages.Max(image => image.FaceCount);
            if (faceImages.Length != faceCount ||
                faceImages.Where((image, index) => image.FaceId.Index != index).Any())
            {
                continue;
            }

            var faces = faceImages
                .Select(image => new CardFace(image.FaceId, image.FaceName!))
                .ToArray();

            var cardImage = faceImages[0];
            var typeLine = cardImages.Select(image => image.TypeLine)
                .FirstOrDefault(type => !string.IsNullOrWhiteSpace(type));
            var oracleText = cardImages.Select(image => image.OracleText)
                .FirstOrDefault(text => text is not null);
            _cardCache[cardImages.Key] = new Card(
                cardImages.Key, cardImage.CardName!, faces, oracleText: oracleText, typeLine: typeLine);
        }
    }

    private async Task RenderDeckAsync(CancellationToken cancellationToken = default)
    {
        _deckTooltipLoadCancellation?.Cancel();
        _deckTooltipLoadCancellation?.Dispose();
        _deckTooltipLoadCancellation = new CancellationTokenSource();
        DisposeDeckTooltipBitmaps();
        DeckEntriesPanel.Children.Clear();
        if (_currentDeck is null)
        {
            CurrentDeckTitle.Text = "Current deck";
            DeckSummary.Text = "Create or select a deck.";
            return;
        }

        CurrentDeckTitle.Text = _currentDeck.Name;
        var totalCards = _currentDeck.Entries.Sum(entry => entry.Quantity);
        var printPlan = DeckPrintPlan.Create(DeckWithCachedPrintMetadata(_currentDeck));
        var imageCount = printPlan.ImageCount is { } count
            ? $"{count} image(s) to print"
            : "image count unavailable (missing card metadata)";
        DeckSummary.Text = $"{totalCards} card(s) · {_currentDeck.Entries.Count} distinct · {imageCount}";
        DeckEntryGroup? previousGroup = null;
        foreach (var entry in OrderDeckForDisplay(_currentDeck).Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _cardCache.TryGetValue(entry.CardId, out var card);
            var group = DeckEntryGrouping.GetGroup(entry, EntryTypeLine(entry));
            if (group != previousGroup)
            {
                DeckEntriesPanel.Children.Add(new TextBlock
                {
                    Text = group == DeckEntryGroup.Other ? "Other cards" : group.ToString(),
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.DarkSlateGray,
                    Margin = new Thickness(4, 8, 4, 2)
                });
                previousGroup = group;
            }

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Margin = new Thickness(0, 0, 0, 2)
            };
            var foreground = entry.IsCommander ? Brushes.Red : Brushes.DarkSlateGray;
            var cardName = new TextBlock
            {
                Text = EntryName(entry),
                Foreground = foreground,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4)
            };
            ConfigureDeckCardTooltip(cardName, card, _deckTooltipLoadCancellation.Token);
            row.Children.Add(cardName);

            var quantityText = new TextBlock
            {
                Text = entry.Quantity.ToString(),
                Foreground = foreground,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Width = 28,
                TextAlignment = TextAlignment.Center
            };
            Grid.SetColumn(quantityText, 1);
            row.Children.Add(quantityText);
            var commanderMenuItem = new MenuItem
            {
                Header = "Commander",
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = entry.IsCommander
            };
            commanderMenuItem.Click += async (_, _) =>
            {
                commanderMenuItem.IsEnabled = false;
                try
                {
                    if (!await SetCommanderAsync(entry, !entry.IsCommander))
                    {
                        commanderMenuItem.IsChecked = entry.IsCommander;
                    }
                }
                finally
                {
                    commanderMenuItem.IsEnabled = true;
                }
            };
            var increaseMenuItem = new MenuItem
            {
                Header = "Increase Count",
                IsEnabled = entry.Quantity < int.MaxValue
            };
            increaseMenuItem.Click += async (_, _) => await ChangeQuantityAsync(entry, checked(entry.Quantity + 1));
            var decreaseMenuItem = new MenuItem
            {
                Header = "Decrease Count",
                IsEnabled = entry.Quantity > 1
            };
            decreaseMenuItem.Click += async (_, _) => await ChangeQuantityAsync(entry, entry.Quantity - 1);
            var removeMenuItem = new MenuItem { Header = "Remove Card" };
            removeMenuItem.Click += async (_, _) => await RemoveCardAsync(entry);
            DeckEntriesPanel.Children.Add(new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = row,
                ContextMenu = new ContextMenu
                {
                    Items =
                    {
                        commanderMenuItem,
                        new Separator(),
                        increaseMenuItem,
                        decreaseMenuItem,
                        new Separator(),
                        removeMenuItem
                    }
                }
            });
        }
    }

    private string EntryName(DeckEntry entry) =>
        _cardCache.TryGetValue(entry.CardId, out var cached)
            ? cached.Name
            : entry.Snapshot?.Name ?? entry.CardId.Value;

    private string? EntryTypeLine(DeckEntry entry) =>
        _cardCache.TryGetValue(entry.CardId, out var cached)
            ? cached.TypeLine ?? entry.Snapshot?.TypeLine
            : entry.Snapshot?.TypeLine;

    private Deck OrderDeckForDisplay(Deck deck) =>
        DeckEntryGrouping.OrderDeck(deck, EntryName, EntryTypeLine);

    private Deck DeckWithCachedPrintMetadata(Deck deck)
    {
        var entries = deck.Entries.Select(entry =>
        {
            if (!_cardCache.TryGetValue(entry.CardId, out var card))
            {
                return entry;
            }

            var snapshot = entry.Snapshot;
            if (snapshot is null)
            {
                snapshot = CardSnapshot.FromCard(card);
            }
            else if (snapshot.TypeLine is null && card.TypeLine is not null)
            {
                snapshot = new CardSnapshot(snapshot.Name, snapshot.FaceNames, card.TypeLine);
            }

            return new DeckEntry(entry.CardId, entry.Quantity, entry.PrintingId, snapshot, entry.IsCommander);
        });
        return new Deck(deck.Id, deck.Name, entries);
    }

    private void ConfigureDeckCardTooltip(
        TextBlock cardName,
        Card? card,
        CancellationToken cancellationToken)
    {
        if (card is null)
        {
            ToolTip.SetTip(cardName, new TextBlock { Text = "No cached image available." });
            return;
        }

        ToolTip.SetTip(cardName, new TextBlock { Text = "Loading saved image..." });
        var isLoaded = false;
        var isLoading = false;
        cardName.PointerEntered += async (_, _) =>
        {
            if (isLoaded || isLoading || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            isLoading = true;
            var loadedFaces = new List<(string Name, Bitmap Image)>();
            try
            {
                foreach (var face in card.Faces)
                {
                    await using var imageStream = await _services.ImageSource.TryGetCachedImageAsync(
                        face.Id,
                        CardImageVariant.HighResolution,
                        cancellationToken);
                    if (imageStream is null)
                    {
                        continue;
                    }

                    using var buffer = new MemoryStream();
                    await imageStream.CopyToAsync(buffer, cancellationToken);
                    buffer.Position = 0;
                    loadedFaces.Add((face.Name, new Bitmap(buffer)));
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                isLoaded = true;
                if (loadedFaces.Count == 0)
                {
                    ToolTip.SetTip(cardName, new TextBlock { Text = "No cached image available." });
                    return;
                }

                _deckTooltipBitmaps.AddRange(loadedFaces.Select(face => face.Image));
                ToolTip.SetTip(cardName, CreateDeckCardTooltipContent(card.Name, loadedFaces));
                loadedFaces.Clear();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception exception) when (exception is
                IOException or
                UnauthorizedAccessException or
                InvalidDataException or
                ArgumentException)
            {
                isLoaded = true;
                ToolTip.SetTip(cardName, new TextBlock { Text = "Cached image could not be displayed." });
                SetStatus(exception.Message, isError: true);
            }
            finally
            {
                foreach (var face in loadedFaces)
                {
                    face.Image.Dispose();
                }

                isLoading = false;
            }
        };
    }

    private static Control CreateDeckCardTooltipContent(
        string cardName,
        IReadOnlyList<(string Name, Bitmap Image)> faces)
    {
        var faceWidth = faces.Count > 1 ? 125 : 190;
        var faceHeight = faces.Count > 1 ? 175 : 265;
        var contentWidth = faces.Count * (faceWidth + 10) + ((faces.Count - 1) * 8);
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(new TextBlock
        {
            Text = cardName,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Width = contentWidth
        });

        var facePanel = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8
        };
        foreach (var face in faces)
        {
            facePanel.Children.Add(new Border
            {
                Background = Brushes.White,
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = face.Name,
                            TextWrapping = TextWrapping.Wrap,
                            Width = faceWidth
                        },
                        new Image
                        {
                            Source = face.Image,
                            Width = faceWidth,
                            Height = faceHeight,
                            Stretch = Stretch.Uniform
                        }
                    }
                }
            });
        }

        content.Children.Add(facePanel);
        return content;
    }

    private void DisposeDeckTooltipBitmaps()
    {
        foreach (var bitmap in _deckTooltipBitmaps)
        {
            bitmap.Dispose();
        }

        _deckTooltipBitmaps.Clear();
    }

    private async Task LoadSelectedCardPreviewAsync()
    {
        if (_isDeckOperationInProgress)
        {
            return;
        }

        var selectedCards = SearchResults.SelectedItems?.OfType<Card>().ToArray() ?? [];
        if (selectedCards.Length != 1)
        {
            _previewLoadCancellation?.Cancel();
            _previewLoadCancellation = null;
            ClearSelectedCardPreview(
                selectedCards.Length > 1
                    ? "Select one card to preview an image."
                    : "Select exactly one card to preview.");
            return;
        }

        var card = selectedCards[0];
        var cancellation = new CancellationTokenSource();
        var previousCancellation = _previewLoadCancellation;
        _previewLoadCancellation = cancellation;
        previousCancellation?.Cancel();
        ClearSelectedCardPreview($"Loading {card.Name}...");

        var loadedBitmaps = new List<Bitmap>();
        try
        {
            foreach (var face in card.Faces)
            {
                await using var imageStream = await _services.ImageSource.GetImageAsync(
                    card,
                    face,
                    CardImageVariant.Thumbnail,
                    cancellation.Token);
                using var buffer = new MemoryStream();
                await imageStream.CopyToAsync(buffer, cancellation.Token);
                buffer.Position = 0;
                loadedBitmaps.Add(new Bitmap(buffer));
            }

            if (!ReferenceEquals(_previewLoadCancellation, cancellation))
            {
                return;
            }

            SetSelectedCardPreviewBitmaps(loadedBitmaps);
            loadedBitmaps.Clear();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (OperationCanceledException exception)
        {
            if (ReferenceEquals(_previewLoadCancellation, cancellation))
            {
                ClearSelectedCardPreview($"Image preview unavailable: {exception.Message}");
                SetStatus(exception.Message, isError: true);
            }
        }
        catch (InvalidDataException exception)
        {
            if (ReferenceEquals(_previewLoadCancellation, cancellation))
            {
                SetSelectedCardPreviewBitmaps(
                    Enumerable.Range(0, card.Faces.Count)
                        .Select(_ => CardImagePlaceholder.CreateBitmap())
                        .ToList());
                SetStatus($"No image is available for '{card.Name}': {exception.Message}", isError: true);
            }
        }
        catch (Exception exception) when (exception is
            IOException or
            UnauthorizedAccessException or
            Win32Exception or
            HttpRequestException or
            ArgumentException or
            InvalidOperationException)
        {
            if (ReferenceEquals(_previewLoadCancellation, cancellation))
            {
                ClearSelectedCardPreview($"Image preview unavailable: {exception.Message}");
                SetStatus(exception.Message, isError: true);
            }
        }
        finally
        {
            foreach (var bitmap in loadedBitmaps)
            {
                bitmap.Dispose();
            }

            if (ReferenceEquals(_previewLoadCancellation, cancellation))
            {
                _previewLoadCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private void ClearSelectedCardPreview(string message)
    {
        DisposePreviewBitmaps();
        SelectedCardPreviewPanel.Children.Clear();
        SelectedCardPreviewPanel.IsVisible = false;
        SelectedCardPreviewMessage.Text = message;
        SelectedCardPreviewMessage.IsVisible = true;
    }

    private void ClearSearchPreview()
    {
        _previewLoadCancellation?.Cancel();
        _previewLoadCancellation = null;
        ClearSelectedCardPreview("Select exactly one card to preview.");
    }

    private void SetSelectedCardPreviewBitmaps(IReadOnlyList<Bitmap> bitmaps)
    {
        DisposePreviewBitmaps();
        SelectedCardPreviewPanel.Children.Clear();
        SelectedCardPreviewPanel.ColumnDefinitions = new ColumnDefinitions(
            string.Join(",", Enumerable.Repeat("*", bitmaps.Count)));
        for (var index = 0; index < bitmaps.Count; index++)
        {
            var image = new Image
            {
                Source = bitmaps[index],
                Stretch = Stretch.Uniform,
                Margin = new Thickness(2)
            };
            Grid.SetColumn(image, index);
            SelectedCardPreviewPanel.Children.Add(image);
            _selectedCardPreviewBitmaps.Add(bitmaps[index]);
        }

        SelectedCardPreviewPanel.IsVisible = bitmaps.Count > 0;
        SelectedCardPreviewMessage.IsVisible = bitmaps.Count == 0;
    }

    private void DisposePreviewBitmaps()
    {
        foreach (var bitmap in _selectedCardPreviewBitmaps)
        {
            bitmap.Dispose();
        }

        _selectedCardPreviewBitmaps.Clear();
    }

    private async Task ChangeQuantityAsync(DeckEntry entry, int quantity) =>
        await RunUiActionAsync(async () =>
        {
            _currentDeck = await _services.DeckService.SetQuantityAsync(
                RequiredCurrentDeck().Id,
                entry.CardId,
                quantity,
                entry.PrintingId);
            await LoadDecksAsync(_currentDeck.Id);
        });

    private Task<bool> SetCommanderAsync(DeckEntry entry, bool isCommander) =>
        RunUiActionAsync(async () =>
        {
            _currentDeck = await _services.DeckService.SetCommanderAsync(
                RequiredCurrentDeck().Id,
                entry.CardId,
                isCommander,
                entry.PrintingId);
            await LoadDecksAsync(_currentDeck.Id);
            return true;
        });

    private async Task RemoveCardAsync(DeckEntry entry) =>
        await RunUiActionAsync(async () =>
        {
            _currentDeck = await _services.DeckService.RemoveCardAsync(
                RequiredCurrentDeck().Id,
                entry.CardId,
                entry.PrintingId);
            await LoadDecksAsync(_currentDeck.Id);
        });

    private string? SelectedImportFormat()
    {
        var value = SelectedTag(FormatBox);
        return value.Equals("Auto", StringComparison.OrdinalIgnoreCase) ? null : value;
    }

    private static string RequiredDeckName(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Enter a deck name.")
            : name.Trim();

    private Deck RequiredCurrentDeck() =>
        _currentDeck ?? throw new InvalidOperationException("Create or select a deck first.");

    private DeckListItem RequiredSelectedDeckListItem() =>
        DeckList.SelectedItem as DeckListItem
        ?? throw new InvalidOperationException("Create or select a deck first.");

    private static string SelectedTag(ComboBox comboBox) =>
        (comboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString()
        ?? throw new InvalidOperationException("Select a value from the list.");

    private async Task<string?> RequestDeckNameAsync(string title, string actionLabel, string initialName = "")
    {
        var nameBox = new TextBox
        {
            PlaceholderText = "Deck name",
            Text = initialName
        };
        var validationMessage = new TextBlock
        {
            Text = "Enter a deck name.",
            Foreground = Brushes.DarkRed,
            IsVisible = false
        };
        var dialog = new Window
        {
            Title = title,
            Width = 380,
            Height = 190,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Deck name" },
                    nameBox,
                    validationMessage,
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Spacing = 8,
                        Children =
                        {
                            new Button { Content = "Cancel", IsCancel = true },
                            new Button { Content = actionLabel, IsDefault = true }
                        }
                    }
                }
            }
        };

        string? result = null;
        var buttons = ((StackPanel)((StackPanel)dialog.Content!).Children[3]).Children;
        ((Button)buttons[1]).Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nameBox.Text))
            {
                validationMessage.IsVisible = true;
                nameBox.Focus();
                return;
            }

            result = RequiredDeckName(nameBox.Text);
            dialog.Close();
        };
        dialog.Opened += (_, _) => nameBox.Focus();
        await dialog.ShowDialog(this);
        return result;
    }

    private async Task<bool> ConfirmAsync(string message)
    {
        var dialog = new Window
        {
            Title = "Confirm",
            Width = 360,
            Height = 150,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Spacing = 8,
                        Children =
                        {
                            new Button { Content = "Cancel", IsCancel = true },
                            new Button { Content = "Delete", IsDefault = true, Tag = "confirm" }
                        }
                    }
                }
            }
        };
        var confirmed = false;
        var buttons = ((StackPanel)((StackPanel)dialog.Content!).Children[1]).Children;
        ((Button)buttons[1]).Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };
        await dialog.ShowDialog(this);
        return confirmed;
    }

    private Task RunUiActionAsync(Func<Task> action) => RunUiActionAsync(async () =>
    {
        await action();
        return true;
    });

    private async Task<T> RunUiActionAsync<T>(Func<Task<T>> action)
    {
        if (_isDeckOperationInProgress)
        {
            return default!;
        }

        try
        {
            return await action();
        }
        catch (Exception exception) when (exception is
            InvalidDataException or
            IOException or
            UnauthorizedAccessException or
            HttpRequestException or
            ArgumentException or
            InvalidOperationException or
            KeyNotFoundException or
            OverflowException or
            System.Text.Json.JsonException or
            OperationCanceledException)
        {
            SetStatus(exception.Message, isError: true);
            return default!;
        }
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusText.Text = message;
        StatusText.Foreground = isError ? Brushes.DarkRed : Brushes.DarkSlateGray;
    }

    private CancellationTokenSource BeginDeckOperation(string operation)
    {
        var cancellation = new CancellationTokenSource();
        _deckOperationCancellation = cancellation;
        _isDeckOperationInProgress = true;
        _previewLoadCancellation?.Cancel();
        _previewLoadCancellation = null;
        MainContentPanel.IsEnabled = false;
        ImportProgressBar.IsVisible = true;
        ImportProgressBar.IsIndeterminate = true;
        ImportProgressControls.IsVisible = true;
        ImportProgressText.Text = "Preparing import...";
        SetStatus($"{operation}...");
        return cancellation;
    }

    private void UpdateDeckImportProgress(DeckImportProgress progress)
    {
        if (!_isDeckOperationInProgress)
        {
            return;
        }

        ImportProgressBar.Maximum = Math.Max(progress.Total, 1);
        ImportProgressBar.Value = progress.Completed;
        ImportProgressBar.IsIndeterminate = progress.Total == 0;
        ImportProgressText.Text = progress.Total == 0
            ? $"{progress.Stage}..."
            : $"{progress.Stage}: {progress.Completed} / {progress.Total}";
    }

    private void EndDeckOperation(CancellationTokenSource cancellation)
    {
        if (ReferenceEquals(_deckOperationCancellation, cancellation))
        {
            _deckOperationCancellation = null;
        }

        _isDeckOperationInProgress = false;
        MainContentPanel.IsEnabled = true;
        ImportProgressBar.IsVisible = false;
        ImportProgressControls.IsVisible = false;
        cancellation.Dispose();
    }

    private static void DeckAction_PointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Button button)
        {
            button.Background = new SolidColorBrush(Color.Parse("#C0C0C0"));
            button.Foreground = Brushes.White;
            button.BorderBrush = new SolidColorBrush(Color.Parse("#334155"));
            button.BorderThickness = new Thickness(2);
        }
    }

    private static void DeckAction_PointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is Button button)
        {
            button.Background = new SolidColorBrush(Color.Parse("#C0C0C0"));
            button.Foreground = new SolidColorBrush(Color.Parse("#111827"));
            button.BorderBrush = new SolidColorBrush(Color.Parse("#6B7280"));
            button.BorderThickness = new Thickness(1);
        }
    }

    private void InitializeComponent()
    {
        Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(this);
        FormatBox = GetNamedControl<ComboBox>("FormatBox");
        SearchFieldBox = GetNamedControl<ComboBox>("SearchFieldBox");
        CombinationBox = GetNamedControl<ComboBox>("CombinationBox");
        LegalityBox = GetNamedControl<ComboBox>("LegalityBox");
        CardTypeBox = GetNamedControl<ComboBox>("CardTypeBox");
        SearchTermsBox = GetNamedControl<TextBox>("SearchTermsBox");
        SearchButton = GetNamedControl<Button>("SearchButton");
        ClearSearchButton = GetNamedControl<Button>("ClearSearchButton");
        SearchProgressBar = GetNamedControl<ProgressBar>("SearchProgressBar");
        SearchProgressText = GetNamedControl<TextBlock>("SearchProgressText");
        DeckList = GetNamedControl<ListBox>("DeckList");
        SearchResults = GetNamedControl<ListBox>("SearchResults");
        MainContentPanel = GetNamedControl<Grid>("MainContentPanel");
        ImportProgressBar = GetNamedControl<ProgressBar>("ImportProgressBar");
        ImportProgressControls = GetNamedControl<StackPanel>("ImportProgressControls");
        ImportProgressText = GetNamedControl<TextBlock>("ImportProgressText");
        SelectedCardPreviewPanel = GetNamedControl<Grid>("SelectedCardPreviewPanel");
        SelectedCardPreviewMessage = GetNamedControl<TextBlock>("SelectedCardPreviewMessage");
        CurrentDeckTitle = GetNamedControl<TextBlock>("CurrentDeckTitle");
        DeckSummary = GetNamedControl<TextBlock>("DeckSummary");
        StatusText = GetNamedControl<TextBlock>("StatusText");
        DeckEntriesPanel = GetNamedControl<StackPanel>("DeckEntriesPanel");
    }

    private T GetNamedControl<T>(string name) where T : Control =>
        this.FindControl<T>(name)
        ?? throw new InvalidOperationException($"Desktop view is missing the '{name}' control.");

    private sealed class DeckListItem(Deck deck) : INotifyPropertyChanged
    {
        private bool _isRenaming;
        private string _editName = deck.Name;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Deck Deck { get; } = deck;

        public string EditName
        {
            get => _editName;
            set
            {
                if (_editName == value)
                {
                    return;
                }

                _editName = value;
                OnPropertyChanged();
            }
        }

        public bool IsRenaming
        {
            get => _isRenaming;
            set
            {
                if (_isRenaming == value)
                {
                    return;
                }

                _isRenaming = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsNameVisible));
            }
        }

        public bool IsNameVisible => !IsRenaming;

        public TextBox? NameEditor { get; set; }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
