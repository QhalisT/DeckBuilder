namespace DeckBuilder.Application.Decklists;

public sealed record DeckImportProgress(string Stage, int Completed, int Total);
