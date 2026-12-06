using DogAI.Core.Images;

namespace DogAI.Engine.Images;

/// <summary>
/// The checkpoints a place may draw with (M35 step 3): every usable checkpoint in the checkpoints folder, SDXL and
/// Anima alike, except that an Anima checkpoint is offered only while Anima's two shared files are on this PC
/// (<see cref="AnimaLibrary.Look"/>). Every list of checkpoints on screen is built from this, so "not offered while the
/// shared files are missing" and "Pick automatically stays on SDXL checkpoints" hold everywhere by one rule.
/// What a checkpoint is comes from its file's header (<see cref="ImageFile.Verdict"/>), never from its settings card.
/// </summary>
/// <param name="Offered">The checkpoints to list, in the folder's order.</param>
/// <param name="Waiting">Anima checkpoints that are here but cannot draw yet: the shared files are missing.</param>
/// <param name="Anima">The look at the shared files; null when no Anima checkpoint is here (nothing was read for it).</param>
public sealed record CheckpointChoices(IReadOnlyList<ImageFile> Offered, IReadOnlyList<ImageFile> Waiting, AnimaLook? Anima)
{
    public static CheckpointChoices None { get; } = new([], [], null);

    /// <summary>
    /// From a scan of the image models folder. With an Anima checkpoint among them it looks at the shared files, which
    /// reads the VAE's checksum once per size and date: call it off the page's thread.
    /// </summary>
    /// <param name="arriving">The shared files a download in the list is still bringing (<c>AnimaDownloadJobs.Arriving</c>).</param>
    public static CheckpointChoices Of(string? imageRoot, IReadOnlyList<ImageFile> scanned, IReadOnlyCollection<PictureFileRole>? arriving = null)
    {
        var all = scanned.Where(f => f.Usable && f.Kind == ImageFileKind.Checkpoint).ToList();
        if (!all.Any(f => LoraKinds.IsAnima(f.Verdict))) return new(all, [], null);
        var look = AnimaLibrary.Look(imageRoot, arriving);
        return look.Ready
            ? new(all, [], look)
            : new([.. all.Where(f => !LoraKinds.IsAnima(f.Verdict))], [.. all.Where(f => LoraKinds.IsAnima(f.Verdict))], look);
    }

    /// <summary>Scans the folder and reads the choices in one go (off the page's thread).</summary>
    public static (IReadOnlyList<ImageFile> Files, CheckpointChoices Choices) Read(string? imageRoot)
    {
        var files = ImageLibrary.Scan(imageRoot);
        return (files, Of(imageRoot, files));
    }

    private IReadOnlyList<string>? _paths;

    /// <summary>The offered checkpoints as their paths inside the checkpoints folder.</summary>
    public IReadOnlyList<string> Paths => _paths ??= [.. Offered.Select(f => f.RelativePath)];

    /// <summary>The offered checkpoint with this path, or null (one that is waiting or gone is not found).</summary>
    public ImageFile? Find(string? checkpoint) => checkpoint is null ? null
        : Offered.FirstOrDefault(f => string.Equals(ImageModelCatalog.Normalise(f.RelativePath), ImageModelCatalog.Normalise(checkpoint), StringComparison.OrdinalIgnoreCase));

    /// <summary>True for an offered Anima checkpoint, by its file's header.</summary>
    public bool IsAnima(string checkpoint) => Find(checkpoint) is { } file && LoraKinds.IsAnima(file.Verdict);

    /// <summary>
    /// What Settings › Pictures draws with among those offered: the checkpoint chosen there, else the first SDXL
    /// checkpoint, else the first Anima one (<see cref="ImageModelCatalog.ChosenAmong"/>).
    /// </summary>
    public string? Chosen(ImageModelCatalog catalog) => catalog.ChosenAmong(Paths, IsAnima, sharedReady: true);

    /// <summary>
    /// What a checkpoint takes of the card for the memory count: its own size, or for an Anima checkpoint its three
    /// files together (<see cref="AnimaFiles.ModelBytes"/>, with the shared files as they are on this PC).
    /// </summary>
    public long ModelBytes(ImageFile checkpoint)
    {
        if (!LoraKinds.IsAnima(checkpoint.Verdict)) return checkpoint.SizeBytes;
        long Size(PictureFileRole role) => Anima?.Files.FirstOrDefault(f => f.Role == role)?.Size ?? 0;
        return AnimaFiles.ModelBytes(checkpoint.SizeBytes, Size(PictureFileRole.TextEncoder), Size(PictureFileRole.Vae));
    }
}
