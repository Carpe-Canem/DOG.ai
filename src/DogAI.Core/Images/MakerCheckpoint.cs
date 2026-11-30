namespace DogAI.Core.Images;

/// <summary>
/// The checkpoint or picture model kind picked in the picture maker's header (M27; kinds since M33 step 5), held in
/// memory for the rest of the run: every maker opened afterwards (story passages, chat replies, portraits) starts on it.
/// A singleton with no store: nothing of it is written anywhere, so it is gone when DOG.ai closes or locks. Settings ›
/// Pictures and the Pictures default (<see cref="ImageModelCatalog.Chosen"/>, <see cref="ImageModelCatalog.ChosenKind"/>)
/// are never changed by it.
/// </summary>
/// <remarks>
/// Kinds are offered only where a story or chat picture is made (<c>withKinds</c>): portraits stay on SDXL checkpoints
/// (M33 step 5; the owner's choice names Images and story and chat pictures, and portraits were never tried).
/// </remarks>
public sealed class MakerCheckpoint
{
    private const string KindMark = "kind:";
    private volatile string? _held;

    /// <summary>The checkpoint held (a path inside the checkpoints folder, with forward slashes), or null: none picked or a kind picked.</summary>
    public string? Held => _held is { } held && !held.StartsWith(KindMark, StringComparison.Ordinal) ? held : null;

    /// <summary>The kind held, or null.</summary>
    public PictureKind? HeldKind => _held is { } held && held.StartsWith(KindMark, StringComparison.Ordinal) ? PictureKinds.ById(held[KindMark.Length..]) : null;

    /// <summary>
    /// Holds the checkpoint picked in a maker. Picking what Settings › Pictures gives lets the hold go, so the maker
    /// follows Settings again (a later change there then shows in the next maker).
    /// </summary>
    public void Hold(string checkpoint, IReadOnlyList<string> installed, ImageModelCatalog catalog,
        IReadOnlyCollection<PictureModelKind>? ready = null, bool withKinds = false) =>
        _held = DiffersFromSettings(checkpoint, installed, catalog, ready, withKinds) ? ImageModelCatalog.Normalise(checkpoint) : null;

    /// <summary>Holds a kind picked in a story or chat maker; picking the one Settings › Pictures chose lets the hold go.</summary>
    public void HoldKind(PictureKind kind, IReadOnlyList<string> installed, ImageModelCatalog catalog, IReadOnlyCollection<PictureModelKind> ready) =>
        _held = Settings(installed, catalog, ready, withKinds: true).Kind == kind ? null : KindMark + kind.Id;

    /// <summary>
    /// The checkpoint a maker starts on among those installed: the one held, else (none held, or its file gone) the
    /// Settings › Pictures checkpoint as <see cref="ImageModelCatalog.ChosenAmong"/> picks it. A held checkpoint whose file
    /// is gone stays held, so it is used again if the file comes back.
    /// </summary>
    public string? Among(IReadOnlyList<string> installed, ImageModelCatalog catalog) =>
        Held is { } held && installed.FirstOrDefault(c => string.Equals(ImageModelCatalog.Normalise(c), held, StringComparison.OrdinalIgnoreCase)) is { } found
            ? found
            : catalog.ChosenAmong(installed);

    /// <summary>
    /// What a maker draws with (M33 step 5), as <c>ImagesMemory.Pick</c> decides for Images: the kind held while its files
    /// are ready; else the checkpoint held while installed; else what Settings › Pictures chose (its kind while ready, else
    /// its checkpoint). Without <paramref name="withKinds"/> (portraits) no kind is ever given.
    /// </summary>
    public (PictureKind? Kind, string? Checkpoint) Pick(IReadOnlyList<string> installed, ImageModelCatalog catalog,
        IReadOnlyCollection<PictureModelKind> ready, bool withKinds)
    {
        if (withKinds && HeldKind is { } kind && ready.Contains(kind.Kind)) return (kind, null);
        if (Held is { } held && installed.FirstOrDefault(c => string.Equals(ImageModelCatalog.Normalise(c), held, StringComparison.OrdinalIgnoreCase)) is { } found)
            return (null, found);
        return Settings(installed, catalog, ready, withKinds);
    }

    /// <summary>What Settings › Pictures gives a maker: its kind while ready (story and chat makers only), else its checkpoint.</summary>
    public static (PictureKind? Kind, string? Checkpoint) Settings(IReadOnlyList<string> installed, ImageModelCatalog catalog,
        IReadOnlyCollection<PictureModelKind>? ready, bool withKinds) =>
        withKinds && ready is not null && catalog.ChosenKindAmong(ready) is { } kind ? (kind, null) : (null, catalog.ChosenAmong(installed));

    /// <summary>True when the checkpoint is not what Settings › Pictures would give (the maker says so under its list).</summary>
    public static bool DiffersFromSettings(string checkpoint, IReadOnlyList<string> installed, ImageModelCatalog catalog,
        IReadOnlyCollection<PictureModelKind>? ready = null, bool withKinds = false) =>
        Settings(installed, catalog, ready, withKinds) is not (null, { } settings)
        || !string.Equals(ImageModelCatalog.Normalise(settings), ImageModelCatalog.Normalise(checkpoint), StringComparison.OrdinalIgnoreCase);
}
