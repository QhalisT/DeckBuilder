namespace DeckBuilder.Application.Decklists;

public sealed class DecklistFormatRegistry
{
    private readonly IReadOnlyDictionary<string, IDecklistFormat> _formats;

    public DecklistFormatRegistry(IEnumerable<IDecklistFormat> formats)
    {
        ArgumentNullException.ThrowIfNull(formats);

        var formatMap = new Dictionary<string, IDecklistFormat>(StringComparer.OrdinalIgnoreCase);
        foreach (var format in formats)
        {
            ArgumentNullException.ThrowIfNull(format);
            ArgumentException.ThrowIfNullOrWhiteSpace(format.FormatId);
            if (!formatMap.TryAdd(format.FormatId, format))
            {
                throw new ArgumentException($"Duplicate decklist format ID '{format.FormatId}'.", nameof(formats));
            }
        }

        _formats = formatMap;
    }

    public bool TryGet(string formatId, out IDecklistFormat? format) =>
        _formats.TryGetValue(formatId, out format);

    public IDecklistFormat GetRequired(string formatId) =>
        TryGet(formatId, out var format)
            ? format!
            : throw new KeyNotFoundException($"Decklist format '{formatId}' is not registered.");
}
