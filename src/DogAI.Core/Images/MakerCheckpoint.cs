namespace DogAI.Core.Images;

/// <summary>
/// The checkpoint picked in the picture maker's header (M27), held in memory for the rest of the run: every maker opened
/// afterwards (story passages, chat replies, portraits) starts on it. A singleton with no store: nothing of it is written
/// anywhere, so it is gone when DOG.ai closes or locks. Settings › Pictures and the Pictures default
/// (<see cref="ImageModelCatalog.Chosen"/>) are never changed by it.
/// </summary>
public sealed class MakerCheckpoint
{
    private volatile string? _held;

    /// <summary>The checkpoint held (a path inside the checkpoints folder, with forward slashes), or null: none picked.</summary>
    public string? Held => _held;

    /// <summary>
    /// Holds the checkpoint picked in a maker. Picking the one Settings › Pictures names lets the hold go, so the maker
    /// follows Settings again (a later change there then shows in the next maker).
    /// </summary>
    public void Hold(string checkpoint, IReadOnlyList<string> installed, ImageModelCatalog catalog) =>
        _held = DiffersFromSettings(checkpoint, installed, catalog) ? ImageModelCatalog.Normalise(checkpoint) : null;

    /// <summary>
    /// The checkpoint a maker starts on among those installed: the one held, else (none held, or its file gone) the
    /// Settings › Pictures checkpoint as <see cref="ImageModelCatalog.ChosenAmong"/> picks it. A held checkpoint whose file
    /// is gone stays held, so it is used again if the file comes back.
    /// </summary>
    public string? Among(IReadOnlyList<string> installed, ImageModelCatalog catalog) =>
        _held is { } held && installed.FirstOrDefault(c => string.Equals(ImageModelCatalog.Normalise(c), held, StringComparison.OrdinalIgnoreCase)) is { } found
            ? found
            : catalog.ChosenAmong(installed);

    /// <summary>True when the checkpoint is not the one Settings › Pictures would give (the maker says so under its list).</summary>
    public static bool DiffersFromSettings(string checkpoint, IReadOnlyList<string> installed, ImageModelCatalog catalog) =>
        catalog.ChosenAmong(installed) is not { } settings
        || !string.Equals(ImageModelCatalog.Normalise(settings), ImageModelCatalog.Normalise(checkpoint), StringComparison.OrdinalIgnoreCase);
}
