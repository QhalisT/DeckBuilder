using DeckBuilder.Application.Decks;
using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;
using DeckBuilder.Infrastructure.Decks;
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
            var card = new Card(cardId, "Lightning Bolt", [new CardFace(new CardFaceId(cardId, 0), "Lightning Bolt")]);

            var updated = await service.AddCardAsync(deck.Id, card, 4);
            var reloaded = await repository.GetByIdAsync(deck.Id);

            Assert.NotNull(reloaded);
            Assert.Equal(updated.Name, reloaded.Name);
            Assert.Equal(4, Assert.Single(reloaded.Entries).Quantity);
            Assert.Equal("Lightning Bolt", Assert.Single(reloaded.Entries).Snapshot?.Name);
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
