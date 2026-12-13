using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Core.Video;

/// <summary>Which of a video model's four files a file is meant to be.</summary>
public enum VideoFileRole
{
    /// <summary>The model itself, in <see cref="VideoFolders.DiffusionModels"/>.</summary>
    Model,

    /// <summary>The model's own decoder, in <see cref="VideoFolders.Vae"/>.</summary>
    Vae,

    /// <summary>The text encoder that reads the sentence, in <see cref="VideoFolders.TextEncoders"/>.</summary>
    TextEncoder,

    /// <summary>The fast decoder, in <see cref="VideoFolders.Vae"/>.</summary>
    FastDecoder,

    /// <summary>
    /// A two-expert kind's high-noise expert, in <see cref="VideoFolders.DiffusionModels"/> (M37; added last). Its
    /// low-noise expert is the kind's <see cref="Model"/>: the file the engine takes as its diffusion model.
    /// </summary>
    HighNoiseModel,
}

/// <summary>
/// One file of the recommended video model: where it goes, where it comes from, and the bytes it must have. A part of a
/// download is checked against <see cref="Sha256"/> before it is moved into place; a part without one would not be
/// checked at all, so every file here carries one.
/// </summary>
/// <param name="Role">Which file of the four it is.</param>
/// <param name="Folder">Its folder under <c>&lt;models&gt;\video</c>.</param>
/// <param name="FileName">Its name there (the name <see cref="VideoFiles.Wan22"/> gives).</param>
/// <param name="Repo">The Hugging Face repository, or the GitHub repository for the fast decoder.</param>
/// <param name="SourcePath">The file's path inside that repository.</param>
/// <param name="Url">For a file from GitHub, the address pinned to one commit; null for Hugging Face (its address is made from the repository and path).</param>
/// <param name="HeadSha256">
/// For a file whose header cannot say which file it is (M37: a two-expert kind's experts have the same header): the
/// SHA-256 of its first <see cref="HeadLength"/> bytes, read on every look. Null for a file its header tells.
/// </param>
/// <param name="Shared">True in a kind's list for a file that is another kind's too (the text encoder): deleting one set keeps it while the other is there.</param>
public sealed record VideoDownload(VideoFileRole Role, string Folder, string FileName, string Repo, string SourcePath, string? Url,
    long Bytes, string Sha256, string Licence, string? HeadSha256 = null, bool Shared = false)
{
    /// <summary>How much of a file <see cref="HeadSha256"/> covers: 4 MiB, the header and the first weights.</summary>
    public const int HeadLength = 4 << 20;

    /// <summary>The part's name inside the video models folder, with its subfolder ("vae\taew2_2.safetensors").</summary>
    public string PartName => Path.Combine(Folder, FileName);

    public bool FromGitHub => Url is not null;

    /// <summary>What the file is, in a few words.</summary>
    public string Title => VideoDownloads.TitleOf(Role);
}

/// <summary>
/// The video model DOG.ai recommends (M20; the owner's decision, 2026-11-16: one family, Wan 2.2 TI2V-5B): four files
/// downloaded together into <c>&lt;models&gt;\video</c>. Checked on 2026-11-17: the three Hugging Face files' sizes and
/// SHA-256 are the ones their repositories publish, and match the files the M20 trial downloaded. The fast decoder comes
/// from GitHub at commit <see cref="TaehvCommit"/>, where its git object id (<c>9d0ef195…</c>) is that of the trial's
/// file; GitHub publishes no SHA-256, so the trial's is pinned.
/// </summary>
public static class VideoDownloads
{
    /// <summary>The use case video downloads carry, so they never become chat-model records.</summary>
    public const string UseCase = "video";

    public const string Title = "Wan 2.2 TI2V-5B";
    public const string Blurb = "Clips of 2 to 5 seconds from a sentence, or a sentence and a first frame. Reads sentences, not tags.";

    public const string TaehvRepo = "madebyollin/taehv";
    public const string TaehvCommit = "fa579a9a726b0a55951998d73e309bfdf0abd342";

    /// <summary>The model first: the download's main file, by which the downloads list and the button find the job.</summary>
    public static IReadOnlyList<VideoDownload> Wan22 { get; } =
    [
        new(VideoFileRole.Model, VideoFolders.DiffusionModels, VideoFiles.Wan22.Model, "Comfy-Org/Wan_2.2_ComfyUI_Repackaged",
            "split_files/diffusion_models/wan2.2_ti2v_5B_fp16.safetensors", null, 9_999_658_848,
            "456f901338bd9eadbded3828b819109a9b68e8a525ca5cf8d0049a69fcfeca1e", "Apache 2.0"),
        new(VideoFileRole.TextEncoder, VideoFolders.TextEncoders, VideoFiles.Wan22.TextEncoder, "city96/umt5-xxl-encoder-gguf",
            "umt5-xxl-encoder-Q8_0.gguf", null, 6_043_068_256,
            "2521d4de0bf9e1cc6549866463ceae85e4ec3239bc6063f7488810be39033bbc", "Apache 2.0"),
        new(VideoFileRole.Vae, VideoFolders.Vae, VideoFiles.Wan22.Vae, "Comfy-Org/Wan_2.2_ComfyUI_Repackaged",
            "split_files/vae/wan2.2_vae.safetensors", null, 1_409_400_960,
            "e40321bd36b9709991dae2530eb4ac303dd168276980d3e9bc4b6e2b75fed156", "Apache 2.0"),
        new(VideoFileRole.FastDecoder, VideoFolders.Vae, VideoFiles.Wan22.FastDecoder, TaehvRepo,
            "safetensors/taew2_2.safetensors", $"https://raw.githubusercontent.com/{TaehvRepo}/{TaehvCommit}/safetensors/taew2_2.safetensors", 22_848_048,
            "b84609b2a133d48434bd9636bfcb44bf05168dc436e2d3cecf26256faa1f5325", "MIT"),
    ];

    public static long TotalBytes => Wan22.Sum(d => d.Bytes);

    public static VideoDownload For(VideoFileRole role) => Wan22.First(d => d.Role == role);

    /// <summary>A kind's files (M37): the 5B's four, or the kind's own list.</summary>
    public static IReadOnlyList<VideoDownload> FilesOf(VideoModelKind kind) => VideoKinds.Of(kind)?.Files ?? Wan22;

    public static VideoDownload For(VideoFileRole role, VideoModelKind kind) => FilesOf(kind).First(d => d.Role == role);

    public static string TitleOf(VideoFileRole role) => role switch
    {
        VideoFileRole.Model => "The model",
        VideoFileRole.Vae => "Its decoder",
        VideoFileRole.TextEncoder => "Its text encoder",
        VideoFileRole.HighNoiseModel => "The high-noise model",
        _ => "The fast decoder",
    };

    /// <summary>The same for a kind's file: a two-expert kind's <see cref="VideoFileRole.Model"/> is its low-noise expert.</summary>
    public static string TitleOf(VideoFileRole role, VideoModelKind kind) =>
        role == VideoFileRole.Model && VideoKinds.TwoExperts(kind) ? "The low-noise model"
        : role == VideoFileRole.Model && VideoKinds.Of(kind) is { FromCheckpoint: true } ? "The checkpoint"
        : TitleOf(role);

    /// <summary>What each file does, in one line.</summary>
    public static string AboutOf(VideoFileRole role) => role switch
    {
        VideoFileRole.Model => "Draws the clip.",
        VideoFileRole.Vae => "Turns a **Better** clip into frames, and reads a first frame.",
        VideoFileRole.TextEncoder => "Reads the sentence.",
        _ => "Turns a **Quick** clip into frames in a second or two, and shows the clip while it’s made.",
    };

    /// <summary>A card is taken as 16 GB when it is within this of it (<see cref="VideoMemory.CardSizeSlack"/>).</summary>
    public const long CardSizeSlack = VideoMemory.CardSizeSlack;

    /// <summary>
    /// Whether this PC is offered the video model: a graphics card that can make a Quick clip, which is one of
    /// <see cref="VideoMemory.SmallestCard"/> (8 GB) or more since M21 (the page's own rule,
    /// <see cref="VideoMemory.CardCanMake(long?, VideoQuality)"/>, asked of a card that was found). Cards under 16 GB
    /// get Quick only, and every card under 24 GB is told it was not tried for real (<see cref="VideoMemory.UntriedCardNote"/>).
    /// </summary>
    public static bool Offered(long? cardBytes) => cardBytes is { } total && VideoMemory.CardCanMake(total, VideoQuality.Quick);

    /// <summary>The line beside the download that says whether it fits, in words.</summary>
    public static string FitText(long? cardBytes) => cardBytes is not { } total
        ? $"Requires an NVIDIA graphics card with {VideoMemory.SmallestCard >> 30} GB or more. No graphics card was found on this PC, so it isn’t offered."
        : !Offered(total)
            ? $"Requires a graphics card with {VideoMemory.SmallestCard >> 30} GB or more. This one has {Sizes.Gb(total)}."
            : VideoMemory.IsSmallCard(total)
                ? $"Fits this PC for **Quick** clips. This card has {Sizes.Gb(total)}, and a **Quick** clip can be made with {Sizes.Gb(VideoMemory.QuickPlannedNeed)} of it free. **Better** needs {Sizes.Gb(VideoMemory.LeastNeed(VideoQuality.Better))} free and isn’t offered here. {VideoMemory.UntriedCardNote(total)}"
                : VideoMemory.IsUntriedCard(total)
                    ? $"Fits this PC. This card has {Sizes.Gb(total)}, and a clip can be made with {Sizes.Gb(VideoMemory.QuickPlannedNeed)} of it free ({Sizes.Gb(VideoMemory.LeastNeed(VideoQuality.Better))} for **Better**). DOG.ai sets the chat model aside while a clip is made. {VideoMemory.UntriedCardNote(total)}"
                    : $"Fits this PC. A clip needs about {Sizes.Gb(NeedAt(VideoQuality.Quick))} of graphics memory ({Sizes.Gb(NeedAt(VideoQuality.Better))} for **Better**), and this card has {Sizes.Gb(total)}. DOG.ai sets the chat model aside while a clip is made.";

    private static long NeedAt(VideoQuality quality) => VideoMemory.Need(VideoRequest.For("-", quality, PictureShape.Wide));

    /// <summary>The line said where a clip would need the model and it is not all there.</summary>
    public static PlaceLine Missing(IReadOnlyCollection<VideoFileRole> missing) => new(
        missing.Count == Wan22.Count
            ? "Making clips requires the video model (four files, " + Sizes.Gb(TotalBytes) + "). Get it in"
            : $"The video model is missing {Join(missing.Select(r => TitleOf(r).ToLowerInvariant()))}. Get it in",
        ModelsPlaces.GetVideoName, ModelsPlaces.Address(ModelsPlaces.GetVideo));

    /// <summary>"a, b and c".</summary>
    public static string Join(IEnumerable<string> words)
    {
        var list = words.ToList();
        return list.Count <= 1 ? string.Concat(list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }
}

/// <summary>What a file in the video models folder is, by its header.</summary>
public enum VideoFileKind
{
    /// <summary>Not a file DOG.ai knows for video.</summary>
    Unknown,

    /// <summary>The Wan 2.2 TI2V-5B model (48 latent channels, 3,072 wide).</summary>
    Wan22Model,

    /// <summary>The Wan 2.2 decoder (48 latent channels).</summary>
    Wan22Vae,

    /// <summary>The UMT5-XXL text encoder Wan reads sentences with.</summary>
    Umt5Encoder,

    /// <summary>The fast decoder for Wan 2.2 (TAEHV, 48 latent channels).</summary>
    Wan22FastDecoder,

    /// <summary>A Wan file of another version or size (Wan 2.1, the 14B models, their decoders): DOG.ai does not use it.</summary>
    OtherWan,

    /// <summary>A format that can carry program code (.ckpt, .pt, .pth, .bin): listed, never opened.</summary>
    Refused,

    /// <summary>
    /// An expert of Wan 2.2 I2V 14B (M37; added last): 5,120 wide, 40 blocks, 36 input channels, without Wan 2.1's
    /// image attention. Its header does not say whether it is the high-noise or the low-noise one.
    /// </summary>
    Wan22I2vExpert,

    /// <summary>The fast decoder for 16 latent channels (taew2_1: Wan 2.1 and the Wan 2.2 14B models).</summary>
    Wan21FastDecoder,

    /// <summary>Gemma 3 12B, the text encoder LTX-2.3 reads sentences with (M38; added last).</summary>
    Gemma3Encoder,

    /// <summary>An LTX-2.3 checkpoint (M38): the owner's file, kept in <see cref="VideoFolders.Checkpoints"/>.</summary>
    LtxCheckpoint,
}

/// <summary>What a video file is and a line about it for the owner.</summary>
public sealed record VideoFileVerdict(VideoFileKind Kind, string Note)
{
    /// <summary>The kind of file each role must be.</summary>
    public static VideoFileKind KindFor(VideoFileRole role) => role switch
    {
        VideoFileRole.Model => VideoFileKind.Wan22Model,
        VideoFileRole.Vae => VideoFileKind.Wan22Vae,
        VideoFileRole.TextEncoder => VideoFileKind.Umt5Encoder,
        VideoFileRole.HighNoiseModel => VideoFileKind.Wan22I2vExpert,
        _ => VideoFileKind.Wan22FastDecoder,
    };

    /// <summary>The same for a kind's file (M37).</summary>
    public static VideoFileKind KindFor(VideoFileRole role, VideoModelKind kind) => VideoKinds.Of(kind) switch
    {
        null => KindFor(role),
        { FromCheckpoint: true } => role switch
        {
            VideoFileRole.Model => VideoFileKind.LtxCheckpoint,
            VideoFileRole.TextEncoder => VideoFileKind.Gemma3Encoder,
            _ => VideoFileKind.Unknown,
        },
        _ => KindForExperts(role),
    };

    private static VideoFileKind KindForExperts(VideoFileRole role) => role switch
    {
        VideoFileRole.Model or VideoFileRole.HighNoiseModel => VideoFileKind.Wan22I2vExpert,
        VideoFileRole.TextEncoder => VideoFileKind.Umt5Encoder,
        VideoFileRole.FastDecoder => VideoFileKind.Wan21FastDecoder,
        _ => VideoFileKind.Unknown,
    };
}

/// <summary>
/// Tells the four video files from anything else by their headers alone, in the way <see cref="ImageFileRecognizer"/>
/// tells checkpoints from LoRAs: tensor names and shapes for the three .safetensors files, the GGUF header's keys for the
/// text encoder. Pure: the Engine opens the files (read only) and hands over what it read.
/// </summary>
public static class VideoFileRecognizer
{
    /// <summary>Wan 2.2's latent channels (Wan 2.1 has 16).</summary>
    public const int Wan22Channels = 48;

    /// <summary>The 5B model's width (the 14B models are 5,120 wide).</summary>
    public const int Wan5BWidth = 3072;

    /// <summary>What a .safetensors header is. A diffusion model may carry ComfyUI's "model.diffusion_model." prefix.</summary>
    public static VideoFileVerdict Classify(SafetensorsHeader header)
    {
        var t = header.Tensors;
        // An LTX-2.3 checkpoint (M38) wherever it is found; it is used only from the checkpoints folder.
        if (LtxCheckpoints.Classify(header) is { } ltx)
            return ltx.Usable ? new(VideoFileKind.LtxCheckpoint, ltx.Note) : new(VideoFileKind.Unknown, ltx.Note);
        long[]? Shape(string name) => t.TryGetValue(name, out var s) ? s : t.TryGetValue("model.diffusion_model." + name, out s) ? s : null;

        if (Shape("patch_embedding.weight") is { } patch && (Shape("head.head.weight") is not null || t.Keys.Any(k => k.Contains("blocks.0.cross_attn.", StringComparison.Ordinal))))
        {
            return patch is [Wan5BWidth, Wan22Channels, 1, 2, 2]
                ? new(VideoFileKind.Wan22Model, "Wan 2.2 TI2V-5B, the model.")
                : new(VideoFileKind.OtherWan, $"A Wan model of another version or size ({Describe(patch)}). DOG.ai uses only Wan 2.2 TI2V-5B.");
        }

        var encoderDecoderOnly = t.Count > 0 && t.Keys.All(k => k.StartsWith("encoder.", StringComparison.Ordinal) || k.StartsWith("decoder.", StringComparison.Ordinal) ||
                                                                k.StartsWith("conv1.", StringComparison.Ordinal) || k.StartsWith("conv2.", StringComparison.Ordinal));
        if (encoderDecoderOnly && t.TryGetValue("decoder.conv1.weight", out var conv) && conv.Length == 5)
        {
            return conv[1] == Wan22Channels
                ? new(VideoFileKind.Wan22Vae, "Wan 2.2's own decoder.")
                : new(VideoFileKind.OtherWan, $"A video decoder for {conv[1]} channels (Wan 2.1's, by the look of it). Wan 2.2 needs its own.");
        }

        // TAEHV: numbered layers only, 2-D convolutions; the decoder's first takes the latent channels.
        if (encoderDecoderOnly && t.TryGetValue("decoder.1.weight", out var first) && first.Length == 4 && t.Keys.Any(k => k.StartsWith("encoder.", StringComparison.Ordinal)))
        {
            return first[1] == Wan22Channels
                ? new(VideoFileKind.Wan22FastDecoder, "The fast decoder for Wan 2.2.")
                : first[1] == Wan21Channels
                    ? new(VideoFileKind.Wan21FastDecoder, Wan21FastDecoderNote)
                    : new(VideoFileKind.OtherWan, $"A fast decoder for {first[1]} channels (another model's). Wan 2.2 needs taew2_2.");
        }

        return new(VideoFileKind.Unknown, "Not a video model file DOG.ai knows.");
    }

    /// <summary>The latent channels of Wan 2.1 and of the Wan 2.2 14B models.</summary>
    public const int Wan21Channels = 16;

    /// <summary>The 14B models' width.</summary>
    public const int Wan14BWidth = 5120;

    /// <summary>The 14B models' blocks.</summary>
    public const int Wan14BBlocks = 40;

    /// <summary>What an image-to-video 14B model takes in: 16 latent channels, 4 of a mask and 16 of the first frame.</summary>
    public const int I2vChannels = 36;

    /// <summary>Gemma 3 12B's width, which is LTX-2.3's caption width.</summary>
    public const int GemmaWidth = 3840;

    public const string Wan21FastDecoderNote = "The fast decoder for 16 channels (taew2_1), which Wan 2.2 I2V 14B uses.";

    /// <summary>
    /// What a GGUF file with the architecture "wan" is, by its tensors (their dimensions as the file lists them, the
    /// width last): an expert of Wan 2.2 I2V 14B is 5,120 wide with 36 input channels and 40 blocks, and has none of
    /// the image attention only Wan 2.1's image-to-video model has (<c>img_emb</c>, <c>k_img</c>). Nothing in it says
    /// high noise or low noise (M37 step 1: the two files' headers are the same).
    /// </summary>
    public static VideoFileVerdict ClassifyWanGguf(IReadOnlyDictionary<string, long[]> tensors)
    {
        if (!tensors.TryGetValue("patch_embedding.weight", out var patch) || patch.Length != 5)
            return new(VideoFileKind.Unknown, "A Wan model file DOG.ai can’t read the size of.");
        var (width, channels) = (patch[^1], patch[^2]);
        var blocks = tensors.Keys.Where(k => k.StartsWith("blocks.", StringComparison.Ordinal))
            .Select(k => k.AsSpan(7).IndexOf('.') is > 0 and var dot && int.TryParse(k.AsSpan(7, dot), out var n) ? n : -1).DefaultIfEmpty(-1).Max() + 1;
        var wan21Image = tensors.Keys.Any(k => k.StartsWith("img_emb.", StringComparison.Ordinal) || k.Contains(".cross_attn.k_img.", StringComparison.Ordinal));
        if (width == Wan14BWidth && channels == I2vChannels && blocks == Wan14BBlocks && !wan21Image)
            return new(VideoFileKind.Wan22I2vExpert, "A model of Wan 2.2 I2V 14B. Its file doesn’t say whether it’s the high-noise or the low-noise one.");
        return new(VideoFileKind.OtherWan, $"A Wan model of another version or size ({width:N0} wide, {channels} channels, {blocks} blocks). DOG.ai doesn’t use it.");
    }

    /// <summary>
    /// What a GGUF file is, by its header: the UMT5-XXL encoder says architecture "t5encoder", width 4,096 and "umt5" in
    /// its name (the T5-XXL encoder of other models has the same width and another vocabulary, so the name decides).
    /// </summary>
    public static VideoFileVerdict ClassifyGguf(string? architecture, int? embeddingLength, string? name, string? baseName, string fileName)
    {
        // Gemma 3 12B (M38): what LTX-2.3 reads sentences with. 3,840 wide (the checkpoint's caption width); 4B and 27B are not.
        if (string.Equals(architecture, "gemma3", StringComparison.OrdinalIgnoreCase))
            return embeddingLength == GemmaWidth
                ? new(VideoFileKind.Gemma3Encoder, "Gemma 3 12B, the text encoder LTX-2.3 reads sentences with.")
                : new(VideoFileKind.Unknown, $"A Gemma 3 model of another size ({embeddingLength?.ToString() ?? "unknown"} wide). LTX-2.3 reads sentences with Gemma 3 12B.");
        if (!string.Equals(architecture, "t5encoder", StringComparison.OrdinalIgnoreCase))
            return new(VideoFileKind.Unknown, architecture is null ? "Not a model file DOG.ai can read." : $"A {architecture} model, not a text encoder for video.");
        var umt5 = new[] { name, baseName, fileName }.Any(s => s?.Contains("umt5", StringComparison.OrdinalIgnoreCase) == true);
        if (!umt5) return new(VideoFileKind.OtherWan, "A T5 text encoder of another model. Wan reads sentences with UMT5-XXL.");
        return embeddingLength == 4096
            ? new(VideoFileKind.Umt5Encoder, "UMT5-XXL, the text encoder.")
            : new(VideoFileKind.OtherWan, $"A UMT5 encoder of another size ({embeddingLength?.ToString() ?? "unknown"} wide). Wan needs UMT5-XXL.");
    }

    private static string Describe(long[] shape) =>
        shape.Length >= 2 ? $"{shape[0]:N0} wide, {shape[1]} channels" : "an unusual shape";
}

/// <summary>Where one of the four files stands.</summary>
public enum VideoFileStatus
{
    /// <summary>Not there.</summary>
    Missing,

    /// <summary>Being downloaded (in the download list and not finished).</summary>
    Arriving,

    /// <summary>There, and its header says it is the right file.</summary>
    Ready,

    /// <summary>A file of that name is there but is not the right one (the note says what it is).</summary>
    Wrong,
}

/// <summary>One of the four files as found on this PC.</summary>
/// <param name="Size">Its size, or 0 when it is missing.</param>
/// <param name="Note">What it is, or why it cannot be used.</param>
/// <param name="Unusual">A right file whose size is not the recommended one's: it may work; DOG.ai has not tried it.</param>
/// <param name="Lent">
/// True for a file another model names too (the text encoder) while that model has files of its own on this PC (M37
/// step 3): the file then counts as that model's. It is still needed for this one to be ready, but it does not make
/// this set "partly here", is not counted in its size, and stays when this set is deleted.
/// </param>
public sealed record VideoFileFound(VideoFileRole Role, string FullPath, VideoFileStatus Status, long Size, string Note, bool Unusual = false,
    VideoModelKind Kind = VideoModelKind.Wan22Ti2v5B, bool Lent = false)
{
    public VideoDownload Download => VideoDownloads.For(Role, Kind);

    /// <summary>On disk under its name, right or not.</summary>
    public bool There => Status is VideoFileStatus.Ready or VideoFileStatus.Wrong;
}

/// <summary>A file in the video folders that is not one of the four (another model's, a refused format, anything else).</summary>
public sealed record VideoOtherFile(string Folder, string RelativePath, string FullPath, long Size, VideoFileVerdict Verdict);

/// <summary>What is in the video models folder, as the Models section shows it.</summary>
/// <param name="Kind">Which model's files were looked for (M37): the 5B's four, or a kind's.</param>
public sealed record VideoLook(string? Root, IReadOnlyList<VideoFileFound> Files, IReadOnlyList<VideoOtherFile> Others,
    VideoModelKind Kind = VideoModelKind.Wan22Ti2v5B)
{
    public static VideoLook Nothing(string? root) => new(root, [], []);

    public static VideoLook Nothing(string? root, VideoModelKind kind) => new(root, [], [], kind);

    private IReadOnlyList<VideoDownload> Set => VideoDownloads.FilesOf(Kind);

    /// <summary>All of the model's files are there and right: clips can be made (given the picture engine).</summary>
    public bool Ready => Files.Count == Set.Count && Files.All(f => f.Status == VideoFileStatus.Ready);

    /// <summary>The files' roles that are not ready (missing, still arriving, or wrong).</summary>
    public IReadOnlyList<VideoFileRole> NotReady =>
        Files.Count == 0 ? [.. Set.Select(d => d.Role)] : [.. Files.Where(f => f.Status != VideoFileStatus.Ready).Select(f => f.Role)];

    /// <summary>Files to download: the ones not there at all. A wrong one is deleted first (On this PC › Video).</summary>
    public IReadOnlyList<VideoFileRole> ToDownload =>
        Files.Count == 0 ? [.. Set.Select(d => d.Role)] : [.. Files.Where(f => f.Status == VideoFileStatus.Missing).Select(f => f.Role)];

    /// <summary>Files there and wrong: a download cannot put the right one in their place.</summary>
    public IReadOnlyList<VideoFileFound> Wrong => [.. Files.Where(f => f.Status == VideoFileStatus.Wrong)];

    /// <summary>
    /// The files that count as this set's (M37 step 3): all of them, but one another model's set keeps here
    /// (<see cref="VideoFileFound.Lent"/>). With one model installed, the other's set is "not on this PC", although the
    /// text encoder both read sentences with is there.
    /// </summary>
    public IReadOnlyList<VideoFileFound> Own => [.. Files.Where(f => !f.Lent)];

    /// <summary>The files here that stay when this set is deleted, because another model's set uses them.</summary>
    public IReadOnlyList<VideoFileFound> Stays => [.. Files.Where(f => f.Lent && f.There)];

    /// <summary>Any of the set's own files is on disk (ready, wrong or not).</summary>
    public bool AnyThere => Own.Any(f => f.There);

    /// <summary>The size of what deleting the set removes.</summary>
    public long BytesThere => Own.Where(f => f.There).Sum(f => f.Size);

    /// <summary>The state in one word, for the page and for checks: ready, incomplete, arriving or none.</summary>
    public string State =>
        Ready ? "ready"
        : Own.Any(f => f.Status == VideoFileStatus.Arriving) ? "arriving"
        : AnyThere ? "incomplete"
        : "none";
}
