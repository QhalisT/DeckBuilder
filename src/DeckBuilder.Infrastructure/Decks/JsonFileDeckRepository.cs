using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeckBuilder.Application.Decks;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Infrastructure.Decks;

public sealed class JsonFileDeckRepository : IDeckRepository
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _directory;

    public JsonFileDeckRepository(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(_directory);
    }

    public async Task<IReadOnlyList<Deck>> ListAsync(CancellationToken cancellationToken = default)
    {
        var paths = Directory.EnumerateFiles(_directory, "*.json")
            .Order(StringComparer.Ordinal)
            .ToArray();
        var decks = new List<Deck>(paths.Length);
        foreach (var path in paths)
        {
            decks.Add(await ReadAsync(path, cancellationToken));
        }

        return decks.AsReadOnly();
    }

    public async Task<Deck?> GetByIdAsync(DeckId id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        var path = GetPath(id);
        return File.Exists(path) ? await ReadAsync(path, cancellationToken) : null;
    }

    public async Task SaveAsync(Deck deck, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var path = GetPath(deck.Id);
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        var document = StoredDeck.FromDomain(deck);

        try
        {
            var json = JsonSerializer.Serialize(document, SerializerOptions);
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public Task DeleteAsync(DeckId id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        cancellationToken.ThrowIfCancellationRequested();
        var path = GetPath(id);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string GetPath(DeckId id)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(id.Value));
        var fileName = Convert.ToHexString(bytes).ToLowerInvariant();
        return Path.Combine(_directory, $"{fileName}.json");
    }

    private static async Task<Deck> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var json = await File.ReadAllTextAsync(path, cancellationToken);
        var document = JsonSerializer.Deserialize<StoredDeck>(json, SerializerOptions)
            ?? throw new InvalidDataException($"Deck file '{path}' contains an empty document.");
        return document.ToDomain();
    }

    private sealed record StoredDeck(string Id, string Name, StoredDeckEntry[] Entries)
    {
        public static StoredDeck FromDomain(Deck deck) =>
            new(
                deck.Id.Value,
                deck.Name,
                deck.Entries
                    .Select(entry => new StoredDeckEntry(
                        entry.CardId.Value,
                        entry.Quantity,
                        entry.PrintingId?.Value,
                        entry.Snapshot,
                        entry.IsCommander))
                    .ToArray());

        public Deck ToDomain()
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(Id);
            ArgumentException.ThrowIfNullOrWhiteSpace(Name);
            ArgumentNullException.ThrowIfNull(Entries);

            var entries = Entries.Select(entry =>
            {
                ArgumentNullException.ThrowIfNull(entry);
                var cardId = new CardId(entry.CardId);
                var printingId = entry.PrintingId is null
                    ? null
                    : new CardPrintingId(cardId, entry.PrintingId);
                return new DeckEntry(cardId, entry.Quantity, printingId, entry.Snapshot, entry.IsCommander);
            });

            return new Deck(new DeckId(Id), Name, entries);
        }
    }

    private sealed record StoredDeckEntry(
        string CardId,
        int Quantity,
        string? PrintingId,
        CardSnapshot? Snapshot = null,
        bool IsCommander = false);
}
