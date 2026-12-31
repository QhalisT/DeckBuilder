using DeckBuilder.Domain.Cards;
using DeckBuilder.Domain.Decks;

namespace DeckBuilder.Application.Decks;

public sealed class DeckService(IDeckRepository repository)
{
    public async Task<Deck> CreateAsync(string name, CancellationToken cancellationToken = default)
    {
        var deck = new Deck(new DeckId(Guid.NewGuid().ToString("N")), name);
        await repository.SaveAsync(deck, cancellationToken);
        return deck;
    }

    public Task<IReadOnlyList<Deck>> ListAsync(CancellationToken cancellationToken = default) =>
        repository.ListAsync(cancellationToken);

    public async Task<string> GetUniqueDeckNameAsync(
        string proposedName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(proposedName);
        cancellationToken.ThrowIfCancellationRequested();

        var name = proposedName.Trim();
        var existingNames = (await repository.ListAsync(cancellationToken))
            .Select(deck => deck.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!existingNames.Contains(name))
        {
            return name;
        }

        var suffix = 2;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = $"{name} ({suffix})";
            if (!existingNames.Contains(candidate))
            {
                return candidate;
            }

            suffix = checked(suffix + 1);
        }
    }

    public Task<Deck?> GetAsync(DeckId id, CancellationToken cancellationToken = default) =>
        repository.GetByIdAsync(id, cancellationToken);

    public async Task<Deck> RenameAsync(
        DeckId id,
        string name,
        CancellationToken cancellationToken = default)
    {
        var deck = await GetRequiredAsync(id, cancellationToken);
        var updatedDeck = deck.Rename(name);
        await repository.SaveAsync(updatedDeck, cancellationToken);
        return updatedDeck;
    }

    public async Task<Deck> AddCardAsync(
        DeckId id,
        Card card,
        int quantity = 1,
        CardPrintingId? printingId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(card);
        var deck = await GetRequiredAsync(id, cancellationToken);
        var updatedDeck = deck.AddCard(card, quantity, printingId);
        await repository.SaveAsync(updatedDeck, cancellationToken);
        return updatedDeck;
    }

    public async Task<Deck> SetQuantityAsync(
        DeckId id,
        CardId cardId,
        int quantity,
        CardPrintingId? printingId = null,
        CancellationToken cancellationToken = default)
    {
        var deck = await GetRequiredAsync(id, cancellationToken);
        var updatedDeck = deck.SetQuantity(cardId, quantity, printingId);
        await repository.SaveAsync(updatedDeck, cancellationToken);
        return updatedDeck;
    }

    public async Task<Deck> SetCommanderAsync(
        DeckId id,
        CardId cardId,
        bool isCommander,
        CardPrintingId? printingId = null,
        CancellationToken cancellationToken = default)
    {
        var deck = await GetRequiredAsync(id, cancellationToken);
        var updatedDeck = deck.SetCommander(cardId, isCommander, printingId);
        await repository.SaveAsync(updatedDeck, cancellationToken);
        return updatedDeck;
    }

    public async Task<Deck> RemoveCardAsync(
        DeckId id,
        CardId cardId,
        CardPrintingId? printingId = null,
        CancellationToken cancellationToken = default)
    {
        var deck = await GetRequiredAsync(id, cancellationToken);
        var updatedDeck = deck.RemoveCard(cardId, printingId);
        await repository.SaveAsync(updatedDeck, cancellationToken);
        return updatedDeck;
    }

    public Task DeleteAsync(DeckId id, CancellationToken cancellationToken = default) =>
        repository.DeleteAsync(id, cancellationToken);

    private async Task<Deck> GetRequiredAsync(DeckId id, CancellationToken cancellationToken) =>
        await repository.GetByIdAsync(id, cancellationToken)
        ?? throw new KeyNotFoundException($"Deck '{id}' was not found.");
}
