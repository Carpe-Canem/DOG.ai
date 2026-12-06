namespace DogAI.Core.Images;

/// <summary>
/// The checkpoint or picture model kind picked in the picture maker's header (M27; kinds since M33 step 5), held in
/// memory for the rest of the run, so every maker opened afterwards starts on it. A singleton with no store: nothing of
/// it is written anywhere, so it is gone when DOG.ai closes or locks. Settings › Pictures and the Pictures default
/// (<see cref="ImageModelCatalog.Chosen"/>, <see cref="ImageModelCatalog.ChosenKind"/>) are never changed by it.
/// </summary>
/// <remarks>
/// Two holds since M33 step 5: one for story and chat makers (<c>withKinds</c>: a kind or a checkpoint) and one for
/// portraits (a checkpoint; portraits keep to SDXL checkpoints, the owner's choice named Images and story and chat
/// pictures). A pick in one never moves the other: a checkpoint picked for a portrait must not take story pictures off
/// the picture model chosen for them. Before M33 one checkpoint held for every maker.
/// </remarks>
public sealed class MakerCheckpoint
{
    private const string KindMark = "kind:";
    private volatile string? _portrait;
    private volatile string? _story;

    /// <summary>The checkpoint held for portraits (a path inside the checkpoints folder, with forward slashes), or null.</summary>
    public string? Held => _portrait;

    /// <summary>What story and chat makers hold: a checkpoint (its path), or null when a kind or nothing is held.</summary>
    public string? HeldForStories => _story is { } held && !held.StartsWith(KindMark, StringComparison.Ordinal) ? held : null;

    /// <summary>The kind held for story and chat makers, or null.</summary>
    public PictureKind? HeldKind => _story is { } held && held.StartsWith(KindMark, StringComparison.Ordinal) ? PictureKinds.ById(held[KindMark.Length..]) : null;

    /// <summary>
    /// Holds the checkpoint picked in a maker (a story or chat maker with <paramref name="withKinds"/>, else a portrait's).
    /// Picking what Settings › Pictures gives that maker lets the hold go, so it follows Settings again.
    /// </summary>
    /// <param name="isAnima">Which of <paramref name="installed"/> are Anima checkpoints, by their files' headers (M35); null when none is.</param>
    public void Hold(string checkpoint, IReadOnlyList<string> installed, ImageModelCatalog catalog,
        IReadOnlyCollection<PictureModelKind>? ready = null, bool withKinds = false, Func<string, bool>? isAnima = null)
    {
        var held = DiffersFromSettings(checkpoint, installed, catalog, ready, withKinds, isAnima) ? ImageModelCatalog.Normalise(checkpoint) : null;
        if (withKinds) _story = held;
        else _portrait = held;
    }

    /// <summary>Holds a kind picked in a story or chat maker; picking the one Settings › Pictures chose lets the hold go.</summary>
    public void HoldKind(PictureKind kind, IReadOnlyList<string> installed, ImageModelCatalog catalog, IReadOnlyCollection<PictureModelKind> ready,
        Func<string, bool>? isAnima = null) =>
        _story = Settings(installed, catalog, ready, withKinds: true, isAnima).Kind == kind ? null : KindMark + kind.Id;

    /// <summary>
    /// The checkpoint a portrait's maker starts on among those installed: the one held for portraits, else (none held, or
    /// its file gone) the Settings › Pictures checkpoint as <see cref="ImageModelCatalog.ChosenAmong"/> picks it. A held
    /// checkpoint whose file is gone stays held, so it is used again if the file comes back.
    /// </summary>
    /// <param name="installed">
    /// The checkpoints a maker offers (<c>CheckpointChoices.Paths</c>: an Anima one only while Anima's shared files are here).
    /// </param>
    public string? Among(IReadOnlyList<string> installed, ImageModelCatalog catalog, Func<string, bool>? isAnima = null) =>
        Find(_portrait, installed) ?? Chosen(installed, catalog, isAnima);

    /// <summary>Settings' checkpoint among those a maker offers: <see cref="ImageModelCatalog.ChosenAmong"/>, which keeps Pick automatically on SDXL checkpoints.</summary>
    private static string? Chosen(IReadOnlyList<string> installed, ImageModelCatalog catalog, Func<string, bool>? isAnima) =>
        catalog.ChosenAmong(installed, isAnima ?? (_ => false), sharedReady: true);

    /// <summary>
    /// What a maker draws with (M33 step 5), as <c>ImagesMemory.Pick</c> decides for Images. A story or chat maker
    /// (<paramref name="withKinds"/>): the kind it holds while its files are ready, else the checkpoint it holds while
    /// installed, else what Settings › Pictures chose (its kind while ready, else its checkpoint). A portrait's: its own
    /// held checkpoint, else Settings' checkpoint; never a kind.
    /// </summary>
    public (PictureKind? Kind, string? Checkpoint) Pick(IReadOnlyList<string> installed, ImageModelCatalog catalog,
        IReadOnlyCollection<PictureModelKind> ready, bool withKinds, Func<string, bool>? isAnima = null)
    {
        if (!withKinds) return (null, Among(installed, catalog, isAnima));
        if (HeldKind is { } kind && ready.Contains(kind.Kind)) return (kind, null);
        if (Find(HeldForStories, installed) is { } found) return (null, found);
        return Settings(installed, catalog, ready, withKinds: true, isAnima);
    }

    private static string? Find(string? held, IReadOnlyList<string> installed) =>
        held is null ? null : installed.FirstOrDefault(c => string.Equals(ImageModelCatalog.Normalise(c), held, StringComparison.OrdinalIgnoreCase));

    /// <summary>What Settings › Pictures gives a maker: its kind while ready (story and chat makers only), else its checkpoint.</summary>
    public static (PictureKind? Kind, string? Checkpoint) Settings(IReadOnlyList<string> installed, ImageModelCatalog catalog,
        IReadOnlyCollection<PictureModelKind>? ready, bool withKinds, Func<string, bool>? isAnima = null) =>
        withKinds && ready is not null && catalog.ChosenKindAmong(ready) is { } kind ? (kind, null) : (null, Chosen(installed, catalog, isAnima));

    /// <summary>True when the checkpoint is not what Settings › Pictures would give (the maker says so under its list).</summary>
    public static bool DiffersFromSettings(string checkpoint, IReadOnlyList<string> installed, ImageModelCatalog catalog,
        IReadOnlyCollection<PictureModelKind>? ready = null, bool withKinds = false, Func<string, bool>? isAnima = null) =>
        Settings(installed, catalog, ready, withKinds, isAnima) is not (null, { } settings)
        || !string.Equals(ImageModelCatalog.Normalise(settings), ImageModelCatalog.Normalise(checkpoint), StringComparison.OrdinalIgnoreCase);
}
