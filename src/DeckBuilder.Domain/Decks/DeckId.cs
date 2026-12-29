namespace DeckBuilder.Domain.Decks;

public sealed record DeckId
{
    public DeckId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    public string Value { get; }

    public override string ToString() => Value;
}
