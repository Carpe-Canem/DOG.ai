using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DogAI.Core.Images;

namespace DogAI.Core.Video;

/// <summary>What an LTX-2.3 checkpoint is, by its header (M38).</summary>
/// <param name="Usable">True for a checkpoint DOG.ai runs (after making its copy).</param>
/// <param name="Note">A line for the owner: what it is, or why it is not used.</param>
/// <param name="HasSound">True when it holds sound parts (its audio decoder and vocoder), which DOG.ai's copy leaves out.</param>
public sealed record LtxCheckpointVerdict(bool Usable, string Note, bool HasSound = false);

/// <summary>Where DOG.ai's copy of a checkpoint stands.</summary>
public enum LtxCopyState
{
    /// <summary>No copy, or one cut short.</summary>
    Missing,

    /// <summary>A copy made from the checkpoint as it was: its size or date has changed since.</summary>
    Stale,

    /// <summary>Made from the checkpoint as it is now, and checked.</summary>
    Ready,
}

/// <summary>
/// What DOG.ai writes beside its copy of a checkpoint once the copy is made and checked: the checkpoint's size and
/// date then, and the copy's size. Nothing of the checkpoint's name: the copy is named by <see cref="LtxCheckpoints.CopyName"/>.
/// </summary>
public sealed record LtxCopyStamp(int Format, long CheckpointBytes, long CheckpointWrittenTicks, long CopyBytes)
{
    public const int CurrentFormat = 1;
}

/// <summary>
/// LTX-2.3 checkpoints (M38): told by their header, and the copy DOG.ai runs. The owner drops a checkpoint into
/// <c>&lt;models&gt;\video\checkpoints</c>; DOG.ai makes one copy of it without its sound parts (the pinned engine cannot
/// write sound, and DOG.ai's clips are silent) in <see cref="RunningFolder"/>, named by a hash of the checkpoint's
/// path, so the engine is never given the owner's file name and none of its lines can carry it. Pure but for reading
/// a copy's stamp: the Engine reads headers and makes the copies (<c>LtxCheckpointLibrary</c>).
/// </summary>
public static class LtxCheckpoints
{
    /// <summary>DOG.ai's copies, inside the checkpoints folder. A folder whose name starts with a dot is never listed as checkpoints.</summary>
    public const string RunningFolder = ".running";

    /// <summary>The transformer's width.</summary>
    public const int Width = 4096;

    /// <summary>Its blocks.</summary>
    public const int Blocks = 48;

    private const string Model = "model.diffusion_model.";

    /// <summary>The prefixes of a checkpoint's sound parts: its audio decoder and its vocoder. Every tensor under them is left out of DOG.ai's copy.</summary>
    public static readonly IReadOnlyList<string> SoundPrefixes = ["audio_vae.", "vocoder."];

    public static bool IsSound(string tensor) => SoundPrefixes.Any(p => tensor.StartsWith(p, StringComparison.Ordinal));

    /// <summary>The tensor types DOG.ai has run an LTX-2.3 checkpoint with (the trial's file: BF16, F32, and fp8 with its scales and ComfyUI's notes as U8).</summary>
    public static readonly IReadOnlySet<string> TriedTypes = new HashSet<string>(["BF16", "F16", "F32", "F8_E4M3", "U8"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The one quantized form tried: ComfyUI's float8_e4m3fn with a scale per weight.</summary>
    public const string TriedQuantization = "float8_e4m3fn";

    /// <summary>
    /// What the header is: null for a file that is not an LTX model at all; else a verdict. The tensors decide (the
    /// transformer is 4,096 wide with 48 blocks and its gated attention, LTX-2.3's; the file holds its video decoder
    /// and text projection); the metadata only corroborates (a <c>model_version</c> or a config that says another
    /// model refuses it). Nothing in the header tells a distilled checkpoint from a dev one.
    /// </summary>
    public static LtxCheckpointVerdict? Classify(SafetensorsHeader header)
    {
        var t = header.Tensors;
        if (!t.TryGetValue(Model + "patchify_proj.weight", out var patch) || patch.Length != 2) return null;
        var blocks = t.Keys.Where(k => k.StartsWith(Model + "transformer_blocks.", StringComparison.Ordinal))
            .Select(k => BlockOf(k)).DefaultIfEmpty(-1).Max() + 1;
        if (blocks == 0) return null;
        if (patch[0] != Width || blocks != Blocks)
            return new(false, $"An LTX model of another size ({patch[0]:N0} wide, {blocks} blocks). DOG.ai takes LTX-2.3, which is {Width:N0} wide with {Blocks} blocks.");
        if (!t.ContainsKey(Model + "transformer_blocks.0.attn1.to_gate_logits.weight"))
            return new(false, "An LTX checkpoint of an earlier version. DOG.ai takes LTX-2.3.");
        if (header.Metadata.TryGetValue("model_version", out var version) && !version.StartsWith("2.3", StringComparison.Ordinal))
            return new(false, $"An LTX checkpoint of version {Shown(version)}. DOG.ai takes LTX-2.3.");
        if (header.Metadata.TryGetValue("config", out var config) && ClassOf(config) is { } name && name != "AVTransformer3DModel")
            return new(false, "Its settings name another kind of model than LTX-2.3.");
        if (!t.Keys.Any(k => k.StartsWith("vae.", StringComparison.Ordinal)))
            return new(false, "An LTX-2.3 model without its video decoder. DOG.ai takes whole checkpoints, which hold it.");
        if (!t.Keys.Any(k => k.StartsWith("text_embedding_projection.", StringComparison.Ordinal)))
            return new(false, "An LTX-2.3 model without its text projection. DOG.ai takes whole checkpoints, which hold it.");
        if (header.Types is { } types && types.FirstOrDefault(type => !TriedTypes.Contains(type)) is { } other)
            return new(false, $"An LTX-2.3 checkpoint stored as {Shown(other)}, a form DOG.ai hasn’t tried.");
        if (header.Types is { } quantized && (quantized.Contains("F8_E4M3") || quantized.Contains("U8")) && !TriedQuantizationOnly(header))
            return new(false, "An LTX-2.3 checkpoint repacked in a form DOG.ai hasn’t tried.");
        // Both parts, or none: with one alone no sound can be made.
        var sound = SoundPrefixes.All(p => t.Keys.Any(k => k.StartsWith(p, StringComparison.Ordinal)));
        return new(true, sound ? "An LTX-2.3 checkpoint. DOG.ai runs a copy of it without its sound parts." : "An LTX-2.3 checkpoint.", sound);
    }

    private static int BlockOf(string key)
    {
        var rest = key.AsSpan(Model.Length + "transformer_blocks.".Length);
        var dot = rest.IndexOf('.');
        return dot > 0 && int.TryParse(rest[..dot], out var n) && n is >= 0 and < 1000 ? n : -1;
    }

    /// <summary>The config's model class (<c>transformer._class_name</c>), or null when it does not say.</summary>
    private static string? ClassOf(string config)
    {
        try
        {
            using var doc = JsonDocument.Parse(config, new JsonDocumentOptions { MaxDepth = 16 });
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("transformer", out var tr) && tr.ValueKind == JsonValueKind.Object
                && tr.TryGetProperty("_class_name", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>True when ComfyUI's quantization notes say every quantized layer is the tried form.</summary>
    private static bool TriedQuantizationOnly(SafetensorsHeader header)
    {
        if (!header.Metadata.TryGetValue("_quantization_metadata", out var notes)) return false;
        try
        {
            using var doc = JsonDocument.Parse(notes, new JsonDocumentOptions { MaxDepth = 16 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("layers", out var layers) || layers.ValueKind != JsonValueKind.Object) return false;
            var any = false;
            foreach (var layer in layers.EnumerateObject())
            {
                if (layer.Value.ValueKind != JsonValueKind.Object || !layer.Value.TryGetProperty("format", out var f) || f.GetString() != TriedQuantization) return false;
                any = true;
            }
            return any;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>A short value from a file's header, for a sentence: letters, digits and a few signs only, else nothing of it.</summary>
    private static string Shown(string value) =>
        value.Length is > 0 and <= 16 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') ? value : "another kind";

    // ---- DOG.ai's copy ----

    /// <summary>
    /// The copy's file name for a checkpoint named by its path inside the checkpoints folder: a hash of that path in
    /// small letters (one spelling, any case), so two checkpoints never share a copy and the owner's file name is in
    /// no path the engine is given.
    /// </summary>
    public static string CopyName(string checkpoint)
    {
        var normal = ImageModelCatalog.Normalise(checkpoint).ToLowerInvariant();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normal)))[..16] + ".safetensors";
    }

    /// <summary>The copy's full path under the video models folder <paramref name="root"/>.</summary>
    public static string CopyPath(string root, string checkpoint) => Path.Combine(VideoFolders.CheckpointFolder(root), RunningFolder, CopyName(checkpoint));

    /// <summary>Where the copy's sound file is (M40): beside it, with the same name.</summary>
    public static string SoundFileOf(string copyPath) => Path.ChangeExtension(copyPath, ".sound.safetensors");

    /// <summary>Where the copy's stamp is: beside it, with the same name.</summary>
    public static string StampPath(string copyPath) => Path.ChangeExtension(copyPath, ".json");

    private static readonly JsonSerializerOptions Json = new();

    public static string StampJson(LtxCopyStamp stamp) => JsonSerializer.Serialize(stamp, Json);

    /// <summary>A stamp read back, or null for none or one that is not DOG.ai's.</summary>
    public static LtxCopyStamp? ReadStamp(string copyPath)
    {
        try
        {
            var path = StampPath(copyPath);
            if (!File.Exists(path) || new FileInfo(path).Length > 4096) return null;
            var stamp = JsonSerializer.Deserialize<LtxCopyStamp>(File.ReadAllText(path), Json);
            return stamp is { Format: LtxCopyStamp.CurrentFormat } ? stamp : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Where the copy of <paramref name="checkpointPath"/> at <paramref name="copyPath"/> stands, by its stamp and the two files' sizes and dates.</summary>
    public static LtxCopyState StateOf(string checkpointPath, string copyPath)
    {
        var copy = new FileInfo(copyPath);
        var checkpoint = new FileInfo(checkpointPath);
        if (!copy.Exists || !checkpoint.Exists || ReadStamp(copyPath) is not { } stamp) return LtxCopyState.Missing;
        if (stamp.CopyBytes != copy.Length) return LtxCopyState.Missing;
        return stamp.CheckpointBytes == checkpoint.Length && stamp.CheckpointWrittenTicks == checkpoint.LastWriteTimeUtc.Ticks ? LtxCopyState.Ready : LtxCopyState.Stale;
    }

    /// <summary>What stops the model's copy from being run, in words, or null when it is made and current.</summary>
    public static string? CopyProblem(VideoModel model) => model.CheckpointPath is not { } checkpoint
        ? Gone
        : StateOf(checkpoint, model.DiffusionPath) switch
        {
            LtxCopyState.Missing => NotCopied,
            LtxCopyState.Stale => Stale,
            _ => null,
        };

    /// <summary>
    /// What stops the model's sound file from being used, in words, or null when it is made and current (M40). Asked of a
    /// clip with sound, after <see cref="CopyProblem"/>; DOG.ai makes a missing one by itself first.
    /// </summary>
    public static string? SoundProblem(VideoModel model) => model.CheckpointPath is { } checkpoint && model.SoundPath is { } sound && StateOf(checkpoint, sound) == LtxCopyState.Ready
        ? null
        : "DOG.ai hasn’t made the sound file of this checkpoint yet.";

    /// <summary>Said of a checkpoint without sound parts when a clip with sound is asked of it.</summary>
    public const string NoSound = "This checkpoint has no sound parts, so its clips are silent.";

    /// <summary>
    /// Said when a checkpoint's sound file can't be made while a clip is asked for, whatever the reason: Windows' own
    /// words would name the checkpoint by its full path on the Video page.
    /// </summary>
    public const string SoundNotMade = "DOG.ai couldn’t make this checkpoint’s sound file. Another program may be using the checkpoint. Try again in a moment.";

    /// <summary>Said when the disk has too little room for a checkpoint's sound file.</summary>
    public static string TooLittleDiskForSound(long bytes, long free) =>
        $"This checkpoint’s sound file needs about {Models.Sizes.Gb(bytes)} on the disk, and only {Models.Sizes.Gb(free)} is free there.";

    /// <summary>Said when the checkpoint is not there (by no name: the screen that lists checkpoints names them).</summary>
    public const string Gone = "The checkpoint isn’t in the video checkpoints folder anymore.";

    public const string NotCopied = "DOG.ai hasn’t made its copy of this checkpoint yet. It makes one without the sound parts before the checkpoint can be used.";

    public const string Stale = "The checkpoint has changed since DOG.ai made its copy of it, so the copy has to be made again first.";

    /// <summary>What the disk must have free beside a copy's own size before DOG.ai starts one.</summary>
    public const long DiskMargin = 1L << 30;

    /// <summary>Said when the disk has too little room for a copy.</summary>
    public static string TooLittleDisk(long needs, long free) =>
        $"DOG.ai’s copy of this checkpoint needs about {Models.Sizes.Gb(needs)} on the disk, and only {Models.Sizes.Gb(free)} is free there.";
}
