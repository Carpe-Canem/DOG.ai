namespace DogAI.Core.Images;

/// <summary>
/// The kind of picture model a picture is drawn with (M33). <see cref="Sdxl"/> is every checkpoint DOG.ai drew with
/// before M33, and nothing about it is in the table below: its start switches, request body and kept pictures are as
/// they were. Every other kind is one entry in <see cref="PictureKinds"/>. Saved by name in a kept picture's row, so
/// keep the names; new kinds go last.
/// </summary>
public enum PictureModelKind
{
    /// <summary>An SDXL checkpoint (one .safetensors file): Illustrious, NoobAI, Pony, plain SDXL.</summary>
    Sdxl,

    /// <summary>Qwen-Image-2512: a diffusion model, the Qwen2.5-VL 7B text encoder and its own VAE (M33 step 1's choice).</summary>
    QwenImage,
}

/// <summary>What one of a kind's files is for.</summary>
public enum PictureFileRole
{
    /// <summary>The diffusion model: what draws.</summary>
    Model,

    /// <summary>The language model that reads the prompt.</summary>
    TextEncoder,

    /// <summary>The part that turns the drawing into a picture.</summary>
    Vae,
}

/// <summary>How a kind wants its prompt: SDXL's tag lists, or plain sentences with the words to show in quotes.</summary>
public enum PicturePromptStyle
{
    Tags,
    Prose,
}

/// <summary>How a file of a kind is told by its header. A GGUF by its architecture (and width); a safetensors file by one tensor's shape.</summary>
/// <param name="Architecture">A GGUF's <c>general.architecture</c>.</param>
/// <param name="EmbeddingLength">A GGUF's width (<c>&lt;architecture&gt;.embedding_length</c>), when it must be this.</param>
/// <param name="Tensor">A safetensors tensor that must be there with <paramref name="Shape"/>.</param>
/// <param name="Prefixes">The only tensor name prefixes a safetensors file may have (before the first dot).</param>
/// <param name="PinnedOnly">
/// The header alone cannot tell this file from another model's, so only the pinned file itself (size and SHA-256) is
/// taken. Qwen-Image's VAE has the shape of Wan 2.1's (M33: its header has nothing else that differs).
/// </param>
public sealed record PictureFileSign(
    string? Architecture = null,
    int? EmbeddingLength = null,
    string? Tensor = null,
    long[]? Shape = null,
    IReadOnlyList<string>? Prefixes = null,
    bool PinnedOnly = false);

/// <summary>One file of a kind: where it comes from (pinned), how it is told by its header, and the switch that hands it to the engine.</summary>
/// <param name="FileName">The name it is downloaded as, at the top of the kind's folder.</param>
/// <param name="Bytes">Its size as published.</param>
/// <param name="Sha256">Its SHA-256 as published (lower case hex).</param>
/// <param name="Repo">The Hugging Face repository it comes from.</param>
/// <param name="RepoPath">Its path inside that repository.</param>
/// <param name="Licence">The licence it is published under, as its page names it.</param>
/// <param name="Switch">The engine's start switch that takes it.</param>
/// <param name="Extensions">The file extensions DOG.ai lets the engine open for this role.</param>
public sealed record PictureKindFile(
    PictureFileRole Role,
    string FileName,
    long Bytes,
    string Sha256,
    string Repo,
    string RepoPath,
    string Licence,
    string Switch,
    IReadOnlyList<string> Extensions,
    PictureFileSign Sign);

/// <summary>A kind's own sampling settings: the ones its page gives, which the M33 trial drew with.</summary>
/// <param name="FlowShift">Sent as <c>sample_params.flow_shift</c>; null for a kind that takes none.</param>
public sealed record PictureKindSampling(int Steps, string Sampler, string? Scheduler, double Guidance, double? FlowShift, string Negative);

/// <summary>Which of DOG.ai's SDXL controls a kind takes. A control it does not take is refused before anything is sent.</summary>
/// <param name="ChosenVae">A separate VAE chosen by the owner (the kind's own VAE is one of its files either way).</param>
/// <param name="Small">The Small sizes (and so Make larger, which is a hires fix).</param>
/// <param name="Enlarge">Upscale's Enlarge only (an ESRGAN file; nothing is drawn).</param>
public sealed record PictureKindTakes(bool Loras, bool Hires, bool ClipSkip, bool RatingWords, bool ChosenVae, bool Small, bool Enlarge);

/// <summary>What a kind needs of the card and of the PC's memory (measured in M33 step 2).</summary>
/// <param name="FillsCard">
/// A picture takes the card as a video does: the chat model is set aside, every guest leaves (a busy one after what it
/// is doing) and none comes on until the picture is drawn. Qwen-Image failed beside a loaded chat model.
/// </param>
/// <param name="PlanSwitch">
/// The engine's switch for how much of the card it may use (<c>--max-vram</c>), or null for a kind started without one.
/// The engine's own measure does not see what other programs hold, so DOG.ai tells it.
/// </param>
/// <param name="ReserveBytes">What the engine keeps back of the card when it measures it itself (<c>--max-vram -3</c>), and what DOG.ai keeps back of a plan.</param>
/// <param name="WholeCardFreeBytes">From this much free after DOG.ai made way the engine measures for itself (the reserve alone, as the trial ran it).</param>
/// <param name="LeastPlanBytes">The smallest plan DOG.ai gives; with less free a picture is refused in words.</param>
/// <param name="LeastFreeRamBytes">The PC's free memory with the whole card, below which a picture is refused in words (the engine failed under it).</param>
/// <param name="PlanRamBytes">
/// The free memory a picture with a plan needs; with less it is refused in words. With a plan the engine keeps more of
/// the model in RAM, and short of it it read the model from the disk at every step (over ten minutes a picture) or
/// failed (M33 step 2).
/// </param>
public sealed record PictureKindMemory(
    bool FillsCard,
    string? PlanSwitch,
    long ReserveBytes,
    long WholeCardFreeBytes,
    long LeastPlanBytes,
    long LeastFreeRamBytes,
    long PlanRamBytes)
{
    private const double GiB = 1L << 30;

    /// <summary>
    /// The plan the engine is started with when <paramref name="roomBytes"/> of the card is free once DOG.ai made way:
    /// null from <see cref="WholeCardFreeBytes"/> on (the engine measures for itself and keeps <see cref="ReserveBytes"/>
    /// back, exactly as the trial ran it), else what is free less the reserve, in GiB rounded down to a tenth. The same
    /// seed draws the same picture at every plan (M33 step 2: plans of 12 to 19.5 GiB beside another program).
    /// </summary>
    public double? PlanFor(long roomBytes) =>
        PlanSwitch is null || roomBytes >= WholeCardFreeBytes ? null : Math.Floor((roomBytes - ReserveBytes) / GiB * 10) / 10;

    /// <summary>True when <paramref name="roomBytes"/> free is enough to draw at all: the whole card, or a plan of at least <see cref="LeastPlanBytes"/>.</summary>
    public bool RoomEnough(long roomBytes) => PlanFor(roomBytes) is not { } plan || plan * GiB >= LeastPlanBytes - GiB / 20;

    /// <summary>The least the card must have free for a picture: the smallest plan and the reserve.</summary>
    public long LeastRoomBytes => PlanSwitch is null ? WholeCardFreeBytes : LeastPlanBytes + ReserveBytes;

    /// <summary>The PC's free memory a picture with this plan needs (null: the whole card).</summary>
    public long RamNeedFor(double? plan) => plan is null ? LeastFreeRamBytes : Math.Max(LeastFreeRamBytes, PlanRamBytes);

    /// <summary>The plan as the engine's switch takes it: "-3" for the reserve alone, else "12.4".</summary>
    public string PlanText(double? plan) => plan is { } p
        ? p.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
        : "-" + (ReserveBytes / GiB).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// One kind of picture model, as data: its files, how they are recognised, how the engine is started for it, its
/// sampling defaults and sizes, what it takes, how it wants its prompt and what it needs. Adding a kind (Qwen Image 2.1,
/// Z-Image Turbo, FLUX.2 klein) is one more of these, never another code path.
/// </summary>
/// <param name="Id">Short name for folders and the log.</param>
/// <param name="Name">The model's name as the owner sees it.</param>
/// <param name="Folder">Its folder inside the image models folder; every file of the kind is at its top.</param>
/// <param name="Switches">Start switches after its files', in order.</param>
/// <param name="Previews">The engine can show this kind's picture forming ("proj" previews).</param>
public sealed record PictureKind(
    PictureModelKind Kind,
    string Id,
    string Name,
    string Folder,
    IReadOnlyList<PictureKindFile> Files,
    IReadOnlyList<string> Switches,
    PictureKindSampling Sampling,
    PictureKindTakes Takes,
    PicturePromptStyle PromptStyle,
    PictureKindMemory Memory,
    bool Previews)
{
    /// <summary>The file of a role.</summary>
    public PictureKindFile File(PictureFileRole role) => Files.First(f => f.Role == role);

    /// <summary>The kind's size for a shape: today's Normal sizes (832 × 1216, 1024 × 1024, 1216 × 832).</summary>
    public (int Width, int Height) Size(PictureShape shape) => PictureLevels.Size(shape, PictureSize.Normal);

    /// <summary>A request at the kind's own settings: its sampling, its size for the shape, its negative words.</summary>
    public ImageRequest Request(string prompt, PictureShape shape, long seed = -1, string? negative = null)
    {
        var (width, height) = Size(shape);
        return new ImageRequest(prompt, negative ?? Sampling.Negative, width, height, seed, Sampling.Steps, Sampling.Sampler,
            Sampling.Scheduler, Sampling.Guidance, FlowShift: Sampling.FlowShift);
    }

    /// <summary>
    /// What this kind cannot draw in the request, in plain words, or nothing. Checked before anything is moved or sent
    /// (the coordinator, the engine and a kept picture all ask).
    /// </summary>
    public IReadOnlyList<string> Problems(ImageRequest request)
    {
        var problems = new List<string>();
        if (!Takes.Loras && request.Loras is { Count: > 0 }) problems.Add($"{Name} doesn’t take LoRAs. Remove them first.");
        if (!Takes.Hires && request.Hires is not null) problems.Add($"{Name} doesn’t take the hires fix.");
        if (!Takes.ClipSkip && request.ClipSkip is not null) problems.Add($"{Name} doesn’t take clip skip.");
        if (Sampling.FlowShift is null && request.FlowShift is not null) problems.Add($"{Name} doesn’t take a flow shift.");
        return problems;
    }
}

/// <summary>
/// The picture model kinds besides SDXL, and what is the same for all of them. SDXL is not an entry: its paths through
/// <c>ImageServer.Arguments</c> and <c>SdApi.Body</c> are the code as it was before M33, pinned by tests.
/// </summary>
public static class PictureKinds
{
    private const long Gb = 1L << 30;

    /// <summary>
    /// Qwen-Image-2512 at Q6_K with the Qwen2.5-VL 7B encoder at Q8_0 and Qwen-Image's VAE: the files, settings and
    /// licence the M33 trial chose (titles 20/20, speech bubbles 20/20, one character with a line 19/20, two characters
    /// 16/20; 26 s a picture once loaded). The engine is started with 3 GB of the card kept back (<c>--max-vram -3</c>):
    /// without it the engine's own fit kept 17 GB of weights on the card and every picture failed.
    /// </summary>
    public static PictureKind QwenImage { get; } = new(
        PictureModelKind.QwenImage,
        "qwen-image",
        "Qwen-Image-2512",
        "qwen-image",
        [
            new(PictureFileRole.Model, "qwen-image-2512-Q6_K.gguf", 17_948_936_736,
                "05f541bf5c61590fe59cc0e9d9dfa7f75fa8042ab1ff47f22323f782e056d3d9",
                "unsloth/Qwen-Image-2512-GGUF", "qwen-image-2512-Q6_K.gguf", "Apache 2.0",
                "--diffusion-model", [".gguf"], new PictureFileSign(Architecture: "qwen_image")),
            new(PictureFileRole.TextEncoder, "Qwen2.5-VL-7B-Instruct.Q8_0.gguf", 8_098_524_160,
                "577bfb3e41f93f00414e594c56a38bbe91207b3b636ab7faf343e34a20aa73ca",
                "mradermacher/Qwen2.5-VL-7B-Instruct-GGUF", "Qwen2.5-VL-7B-Instruct.Q8_0.gguf", "Apache 2.0",
                "--llm", [".gguf"], new PictureFileSign(Architecture: "qwen2vl", EmbeddingLength: 3584)),
            new(PictureFileRole.Vae, "qwen_image_vae.safetensors", 253_806_246,
                "a70580f0213e67967ee9c95f05bb400e8fb08307e017a924bf3441223e023d1f",
                "Comfy-Org/Qwen-Image_ComfyUI", "split_files/vae/qwen_image_vae.safetensors", "Apache 2.0",
                "--vae", [".safetensors"],
                new PictureFileSign(Tensor: "decoder.conv1.weight", Shape: [384, 16, 3, 3, 3], Prefixes: ["conv1", "conv2", "decoder", "encoder"], PinnedOnly: true)),
        ],
        [],
        new PictureKindSampling(Steps: 20, Sampler: "euler", Scheduler: null, Guidance: 2.5, FlowShift: 3.0, Negative: ""),
        new PictureKindTakes(Loras: false, Hires: false, ClipSkip: false, RatingWords: false, ChosenVae: false, Small: false, Enlarge: false),
        PicturePromptStyle.Prose,
        new PictureKindMemory(FillsCard: true, PlanSwitch: "--max-vram", ReserveBytes: 3 * Gb, WholeCardFreeBytes: 21 * Gb,
            LeastPlanBytes: 12 * Gb, LeastFreeRamBytes: 29 * Gb / 2, PlanRamBytes: 63 * Gb / 2),
        Previews: true);

    /// <summary>Every kind besides SDXL, in the order they were added.</summary>
    public static IReadOnlyList<PictureKind> All { get; } = [QwenImage];

    /// <summary>The entry of a kind; null for SDXL, which has none.</summary>
    public static PictureKind? Of(PictureModelKind kind) => All.FirstOrDefault(k => k.Kind == kind);

    /// <summary>
    /// The model the engine loads for a kind: each file is a path inside the kind's folder, <paramref name="imageRoot"/>
    /// the image models folder as it is now.
    /// </summary>
    public static ImageModel ModelFor(string imageRoot, PictureKind kind, string model, string textEncoder, string vae)
    {
        string In(string relative) => Path.Combine(imageRoot, kind.Folder, relative.Replace('/', Path.DirectorySeparatorChar));
        return new ImageModel(In(model), VaePath: In(vae), Kind: kind.Kind, TextEncoderPath: In(textEncoder));
    }

    /// <summary>The model with the kind's own files as the table names them.</summary>
    public static ImageModel ModelFor(string imageRoot, PictureKind kind) =>
        ModelFor(imageRoot, kind, kind.File(PictureFileRole.Model).FileName, kind.File(PictureFileRole.TextEncoder).FileName, kind.File(PictureFileRole.Vae).FileName);

    /// <summary>What a kind's GGUF file is for this role, by its header: null when it is the right file, else why not.</summary>
    public static string? GgufProblem(PictureKindFile file, string? architecture, int? embeddingLength)
    {
        var sign = file.Sign;
        if (sign.Architecture is null) return "This file isn’t a GGUF file for this part.";
        if (!string.Equals(architecture, sign.Architecture, StringComparison.OrdinalIgnoreCase))
            return architecture is null ? "DOG.ai couldn’t read this file’s header." : $"A {architecture} model, not {RoleName(file.Role)}.";
        if (sign.EmbeddingLength is { } width && embeddingLength != width)
            return $"A {architecture} model of another size ({embeddingLength?.ToString() ?? "unknown"} wide, not {width}).";
        return null;
    }

    /// <summary>What a kind's safetensors file is for this role, by its header: null when its header is right, else why not.</summary>
    public static string? SafetensorsProblem(PictureKindFile file, SafetensorsHeader header)
    {
        var sign = file.Sign;
        if (sign.Tensor is null) return "This file isn’t a safetensors file for this part.";
        if (!header.Tensors.TryGetValue(sign.Tensor, out var shape) || (sign.Shape is { } want && !shape.SequenceEqual(want)))
            return $"This isn’t {RoleName(file.Role)}.";
        if (sign.Prefixes is { } prefixes && header.Tensors.Keys.Any(k => !prefixes.Contains(k.Split('.')[0], StringComparer.Ordinal)))
            return $"This isn’t {RoleName(file.Role)}.";
        return null;
    }

    /// <summary>True when a file is the one the table pins: its size and SHA-256 as published.</summary>
    public static bool IsPinned(PictureKindFile file, long bytes, string? sha256) =>
        bytes == file.Bytes && string.Equals(sha256, file.Sha256, StringComparison.OrdinalIgnoreCase);

    private static string RoleName(PictureFileRole role) => role switch
    {
        PictureFileRole.Model => "the diffusion model",
        PictureFileRole.TextEncoder => "the text encoder",
        _ => "the VAE",
    };
}

/// <summary>Where one file of a kind stands in its folder.</summary>
public enum PictureKindFileState
{
    /// <summary>Not there.</summary>
    Missing,

    /// <summary>There, and its header (and, for a file the header cannot tell, its size and SHA-256) says it is the right one.</summary>
    Ready,

    /// <summary>A file of that name is there but is not the right one (the note says why).</summary>
    Wrong,
}

/// <summary>One file of a kind as found on this PC.</summary>
/// <param name="Unusual">The right kind of file at another size than the one DOG.ai pins (another quantization): it was not tried.</param>
public sealed record PictureKindFileFound(PictureFileRole Role, string FullPath, PictureKindFileState State, long Size, string Note, bool Unusual = false);

/// <summary>What is in a kind's folder.</summary>
public sealed record PictureKindLook(PictureKind Kind, string? Root, IReadOnlyList<PictureKindFileFound> Files)
{
    /// <summary>Every file there and right: pictures can be drawn with the kind.</summary>
    public bool Ready => Files.Count > 0 && Files.All(f => f.State == PictureKindFileState.Ready);

    /// <summary>The files that are missing or wrong.</summary>
    public IReadOnlyList<PictureKindFileFound> NotReady => [.. Files.Where(f => f.State != PictureKindFileState.Ready)];
}
