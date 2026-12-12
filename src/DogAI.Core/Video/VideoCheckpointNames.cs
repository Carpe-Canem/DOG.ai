using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Core.Video;

/// <summary>
/// The owner's own names for video checkpoints (M38 step 5: LTX-2.3), as picture and video LoRAs have them: the
/// settings document <see cref="Key"/>, a checkpoint's path inside <c>&lt;models&gt;\video\checkpoints</c> to a name.
/// A checkpoint without one goes by its file's name. Never in a request, a prompt or the log: the screens that list
/// checkpoints, the Video page's Model group and a clip's facts name them. A singleton, loaded at start. A name stays
/// when its checkpoint is deleted, as a LoRA's notes do, so kept clips still say it.
/// </summary>
public sealed class VideoCheckpointNames(IDocumentStore? documents = null)
{
    public const string Key = "video-checkpoints";

    /// <summary>The longest name, as for LoRAs.</summary>
    public const int MaxName = LoraNotes.MaxName;

    /// <summary>Handed out as it is and replaced on every change, never changed in place.</summary>
    private IReadOnlyDictionary<string, string> _names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raised when a name changes.</summary>
    public event Action? Changed;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (documents is null) return;
        var read = await documents.LoadAsync<VideoCheckpointDocument>(Key, ct);
        var clean = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Read defensively: only checkpoint names inside the folder, each name as this class would have written it.
        foreach (var (path, name) in read?.Names ?? [])
            if (VideoKind.IsCheckpointName(path) && Cleaned(name) is { } kept) clean[ImageModelCatalog.Normalise(path)] = kept;
        _names = clean;
        Changed?.Invoke();
    }

    /// <summary>The owner's own name for a checkpoint, or null.</summary>
    public string? Own(string? checkpoint) =>
        checkpoint is null ? null : _names.GetValueOrDefault(ImageModelCatalog.Normalise(checkpoint));

    /// <summary>What a checkpoint is called: the owner's name, else its file's name without ".safetensors".</summary>
    public string NameOf(string checkpoint) => Own(checkpoint) ?? FileTitle(checkpoint);

    /// <summary>A checkpoint's file name without its folder and ".safetensors".</summary>
    public static string FileTitle(string checkpoint)
    {
        var path = ImageModelCatalog.Normalise(checkpoint);
        var name = path[(path.LastIndexOf('/') + 1)..];
        return name.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase) ? name[..^".safetensors".Length] : name;
    }

    /// <summary>What is wrong with a name the owner typed, or null.</summary>
    public static string? NameProblem(string? name) =>
        LoraNotes.Clean(name) is { Length: > MaxName } ? $"A checkpoint’s name can be at most {MaxName} characters." : null;

    /// <summary>Names a checkpoint; an empty name goes back to the file's.</summary>
    /// <exception cref="InvalidOperationException"><see cref="NameProblem"/>'s words, or a path outside the folder.</exception>
    public async Task SetAsync(string checkpoint, string? name, CancellationToken ct = default)
    {
        if (NameProblem(name) is { } problem) throw new InvalidOperationException(problem);
        if (!VideoKind.IsCheckpointName(checkpoint)) throw new InvalidOperationException("That isn’t a checkpoint in the video checkpoints folder.");
        var key = ImageModelCatalog.Normalise(checkpoint);
        var clean = LoraNotes.Clean(name);
        // The file's own name is no name of the owner's: kept as none.
        if (clean is not null && string.Equals(clean, FileTitle(key), StringComparison.Ordinal)) clean = null;
        if (string.Equals(Own(key), clean, StringComparison.Ordinal)) return;
        var next = new Dictionary<string, string>(_names, StringComparer.OrdinalIgnoreCase);
        if (clean is null) next.Remove(key);
        else next[key] = clean;
        _names = next;
        if (documents is not null) await documents.SaveAsync(Key, new VideoCheckpointDocument { Names = new(next) }, ct);
        Changed?.Invoke();
    }

    private static string? Cleaned(string? name) => LoraNotes.Clean(name) is { Length: > 0 and <= MaxName } clean ? clean : null;

    /// <summary>What is saved: names by checkpoint, nothing else.</summary>
    public sealed class VideoCheckpointDocument
    {
        public Dictionary<string, string>? Names { get; set; }
    }
}
