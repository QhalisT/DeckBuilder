using DeckBuilder.Application.Decks;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Infrastructure.Decks;
using System.Text.Json.Nodes;
using Xunit;

namespace DeckBuilder.Tests;

public sealed class JsonFileDeckRepositoryTests
{
    [Fact]
    public async Task Deck_service_persists_created_and_edited_decks()
    {
        var directory = CreateTestDirectory();
        try
        {
            var repository = new JsonFileDeckRepository(directory);
            var service = new DeckService(repository);
            var deck = await service.CreateAsync("Test deck");
            var cardId = new CardId("card-1");
            var card = new Card(cardId, "Lightning Bolt",
                [new CardFace(new CardFaceId(cardId, 0), "Lightning Bolt")], typeLine: "Instant");

            var updated = await service.AddCardAsync(deck.Id, card, 4);
            var reloaded = await repository.GetByIdAsync(deck.Id);

            Assert.NotNull(reloaded);
            Assert.Equal(updated.Name, reloaded.Name);
            Assert.Equal(4, Assert.Single(reloaded.Entries).Quantity);
            Assert.Equal("Lightning Bolt", Assert.Single(reloaded.Entries).Snapshot?.Name);
            Assert.Equal("Instant", Assert.Single(reloaded.Entries).Snapshot?.TypeLine);
            Assert.Single(await repository.ListAsync());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Repository_loads_legacy_snapshots_without_type_line()
    {
        var directory = CreateTestDirectory();
        try
        {
            var repository = new JsonFileDeckRepository(directory);
            var id = new CardId("card-1");
            var card = new Card(id, "Example", [new CardFace(new CardFaceId(id, 0), "Example")]);
            var deck = new Deck(new DeckId("deck-1"), "Deck").AddCard(card);
            await repository.SaveAsync(deck);
            var path = Assert.Single(Directory.GetFiles(directory, "*.json"));
            var json = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
            json["Entries"]![0]!["Snapshot"]!.AsObject().Remove("TypeLine");
            json["Entries"]![0]!.AsObject().Remove("IsCommander");
            await File.WriteAllTextAsync(path, json.ToJsonString());

            var reloaded = await repository.GetByIdAsync(deck.Id);

            var snapshot = Assert.Single(Assert.IsType<Deck>(reloaded).Entries).Snapshot;
            Assert.NotNull(snapshot);
            Assert.Equal("Example", snapshot.Name);
            Assert.Null(snapshot.TypeLine);
            Assert.False(Assert.Single(reloaded.Entries).IsCommander);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Commander_changes_are_persisted_and_invalid_changes_do_not_replace_the_deck()
    {
        var directory = CreateTestDirectory();
        try
        {
            var repository = new JsonFileDeckRepository(directory);
            var service = new DeckService(repository);
            var first = new CardId("card-1");
            var second = new CardId("card-2");
            var third = new CardId("card-3");
            var deck = new Deck(new DeckId("deck-1"), "Deck")
                .AddCard(first).AddCard(second).AddCard(third);
            await repository.SaveAsync(deck);

            await service.SetCommanderAsync(deck.Id, first, true);
            await service.SetCommanderAsync(deck.Id, second, true);
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.SetCommanderAsync(deck.Id, third, true));
            var reloaded = Assert.IsType<Deck>(await repository.GetByIdAsync(deck.Id));
            Assert.Equal(new[] { first, second },
                reloaded.Entries.Where(entry => entry.IsCommander).Select(entry => entry.CardId));

            await service.SetCommanderAsync(deck.Id, first, false);
            await service.SetCommanderAsync(deck.Id, third, true);
            reloaded = Assert.IsType<Deck>(await repository.GetByIdAsync(deck.Id));
            Assert.Equal(new[] { second, third },
                reloaded.Entries.Where(entry => entry.IsCommander).Select(entry => entry.CardId));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Repository_preserves_selected_printings_and_deletes_decks()
    {
        var directory = CreateTestDirectory();
        try
        {
            var repository = new JsonFileDeckRepository(directory);
            var cardId = new CardId("card-1");
            var printingId = new CardPrintingId(cardId, "printing-1");
            var deck = new Deck(new DeckId("deck-1"), "Test deck")
                .AddCard(cardId, 2, printingId);

            await repository.SaveAsync(deck);
            var reloaded = await repository.GetByIdAsync(deck.Id);

            Assert.Equal(printingId, Assert.Single(Assert.IsType<Deck>(reloaded).Entries).PrintingId);
            await repository.DeleteAsync(deck.Id);
            Assert.Null(await repository.GetByIdAsync(deck.Id));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Deck_service_adds_a_suffix_to_duplicate_names_case_insensitively()
    {
        var directory = CreateTestDirectory();
        try
        {
            var repository = new JsonFileDeckRepository(directory);
            var service = new DeckService(repository);
            await repository.SaveAsync(new Deck(new DeckId("deck-1"), "My Deck"));
            await repository.SaveAsync(new Deck(new DeckId("deck-2"), "My Deck (2)"));
            await repository.SaveAsync(new Deck(new DeckId("deck-3"), "MY DECK (3)"));

            var uniqueName = await service.GetUniqueDeckNameAsync("my deck");

            Assert.Equal("my deck (4)", uniqueName);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static string CreateTestDirectory() =>
        Path.Combine(Path.GetTempPath(), "DeckBuilder.Tests", Guid.NewGuid().ToString("N"));
}
