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

    /// <summary>Z-Image Turbo: an optional download (M33 step 3; failed M33's bar for titles).</summary>
    ZImageTurbo,

    /// <summary>Qwen Image 2.1: an optional download (M33 step 3; research or evaluation only).</summary>
    QwenImage21,

    /// <summary>FLUX.2 klein 4B: an optional download (M33 step 3; not counted in M33's trial).</summary>
    Flux2Klein4B,

    /// <summary>FLUX.2 klein 9B: an optional download (M33 step 3; FLUX Non-Commercial, gated on Hugging Face).</summary>
    Flux2Klein9B,

    /// <summary>
    /// An Anima checkpoint (M35): a diffusion model in the checkpoints folder, drawn with the two shared files of
    /// <see cref="AnimaFiles"/>. **It has no entry in <see cref="PictureKinds"/> on purpose**: to the request, the card
    /// coordinator and every "is a kind chosen?" question it is a checkpoint like an SDXL one. Only the engine's start
    /// list, the files it needs and its memory count differ.
    /// </summary>
    Anima,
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
/// <param name="GgufTensor">
/// A GGUF tensor that must be there with <paramref name="GgufShape"/> (its dimensions as the file lists them). For a
/// GGUF that names no architecture: leejet's Z-Image, Qwen Image 2.1 and FLUX.2 klein files have no metadata at all.
/// </param>
public sealed record PictureFileSign(
    string? Architecture = null,
    int? EmbeddingLength = null,
    string? Tensor = null,
    long[]? Shape = null,
    IReadOnlyList<string>? Prefixes = null,
    bool PinnedOnly = false,
    string? GgufTensor = null,
    long[]? GgufShape = null);

/// <summary>One file of a kind: where it comes from (pinned), how it is told by its header, and the switch that hands it to the engine.</summary>
/// <param name="FileName">The name it is downloaded as, at the top of the kind's folder.</param>
/// <param name="Bytes">Its size as published.</param>
/// <param name="Sha256">Its SHA-256 as published (lower case hex).</param>
/// <param name="Repo">The Hugging Face repository it comes from.</param>
/// <param name="RepoPath">Its path inside that repository.</param>
/// <param name="Licence">The licence it is published under, as its page names it.</param>
/// <param name="Switch">The engine's start switch that takes it.</param>
/// <param name="Extensions">The file extensions DOG.ai lets the engine open for this role.</param>
/// <param name="Gated">
/// The repository is gated on Hugging Face: the owner accepts its terms there and gives DOG.ai their own token. Its
/// listing then hides the checksum, so only the size is compared before the download; the pinned SHA-256 is still
/// checked once the file has arrived (M33 step 3: FLUX.2 klein 9B).
/// </param>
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
    PictureFileSign Sign,
    bool Gated = false);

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
/// <param name="Blurb">One line on what it is, for Get models › Pictures.</param>
/// <param name="Optional">
/// Offered under the default as an optional download (the owner, 2026-11-29: "even if they don't pass the bars").
/// Qwen-Image-2512 is the default and is not optional.
/// </param>
/// <param name="Counts">What M33's trial counted for it, in words; null for a kind the trial did not count.</param>
/// <param name="LicenceWarning">A licence that limits what the owner may do with the pictures, said beside the button (never behind an ⓘ).</param>
/// <param name="Tried">What its short run on this PC found (M33 step 3), in words.</param>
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
    bool Previews,
    string Blurb = "",
    bool Optional = false,
    string? Counts = null,
    string? LicenceWarning = null,
    string? Tried = null)
{
    /// <summary>The file of a role.</summary>
    public PictureKindFile File(PictureFileRole role) => Files.First(f => f.Role == role);

    /// <summary>Every file's size as published.</summary>
    public long TotalBytes => Files.Sum(f => f.Bytes);

    /// <summary>The licences of its files, each once, in the files' order.</summary>
    public string Licences => string.Join(" and ", Files.Select(f => f.Licence).Distinct(StringComparer.Ordinal));

    /// <summary>True when one of its files is in a gated repository (the owner's token is needed).</summary>
    public bool Gated => Files.Any(f => f.Gated);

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
        TakesNone,
        PicturePromptStyle.Prose,
        Filling,
        Previews: true,
        Blurb: "Writes titles, signs and speech bubbles into the picture. Prompts in sentences.",
        Counts: "In DOG.ai’s trial: titles right in 20 of 20 pictures, speech bubbles 20 of 20, one character with a line 19 of 20, two characters 16 of 20.");

    /// <summary>
    /// What a kind needs of the card and of the PC's memory: Qwen-Image-2512's lines, measured in M33 step 2. The
    /// optional kinds take the same lines (not measured for each; their files are smaller, so they are on the safe side):
    /// each was drawn on this PC with the whole card and with a plan before it was offered (M33 step 3).
    /// </summary>
    private static PictureKindMemory Filling => new(FillsCard: true, PlanSwitch: "--max-vram", ReserveBytes: 3 * Gb, WholeCardFreeBytes: 21 * Gb,
        LeastPlanBytes: 12 * Gb, LeastFreeRamBytes: 29 * Gb / 2, PlanRamBytes: 63 * Gb / 2);

    /// <summary>
    /// What every kind so far takes of DOG.ai's SDXL controls: none. Not Upscale's Enlarge only either: the installed
    /// engine (master-1127) has no route that enlarges a picture without drawing it (M33 step 4: HTTP 404 for every
    /// model, SDXL too), so it could not be tried.
    /// </summary>
    private static PictureKindTakes TakesNone => new(Loras: false, Hires: false, ClipSkip: false, RatingWords: false, ChosenVae: false, Small: false, Enlarge: false);

    /// <summary>
    /// Z-Image Turbo at Q8_0 with the Qwen3 4B Instruct 2507 encoder and the FLUX.1 VAE: the files M33's trial ran. Fast
    /// (3.9 s a picture), but it misspelled doubled letters and put Chinese characters into story lines.
    /// </summary>
    public static PictureKind ZImageTurbo { get; } = new(
        PictureModelKind.ZImageTurbo,
        "z-image-turbo",
        "Z-Image Turbo",
        "z-image-turbo",
        [
            new(PictureFileRole.Model, "z_image_turbo-Q8_0.gguf", 6_577_440_704,
                "df1c5baa86d1398c979495a6072dbcee79444fdb884a2445582ba0769c44e9a1",
                "leejet/Z-Image-Turbo-GGUF", "z_image_turbo-Q8_0.gguf", "Apache 2.0",
                "--diffusion-model", [".gguf"], new PictureFileSign(GgufTensor: "cap_embedder.1.weight", GgufShape: [2560, 3840])),
            new(PictureFileRole.TextEncoder, "Qwen3-4B-Instruct-2507-Q8_0.gguf", 4_280_405_600,
                "391c1e410fd9f4cf2de2b510273b56a84c19ce18f4fa3bfb3774031dac4ef068",
                "unsloth/Qwen3-4B-Instruct-2507-GGUF", "Qwen3-4B-Instruct-2507-Q8_0.gguf", "Apache 2.0",
                "--llm", [".gguf"], new PictureFileSign(Architecture: "qwen3", EmbeddingLength: 2560)),
            new(PictureFileRole.Vae, "ae.safetensors", 335_304_388,
                "afc8e28272cd15db3919bacdb6918ce9c1ed22e96cb12c4d5ed0fba823529e38",
                "Comfy-Org/Z-Image-Turbo", "split_files/vae/ae.safetensors", "Apache 2.0",
                "--vae", [".safetensors"],
                new PictureFileSign(Tensor: "decoder.conv_in.weight", Shape: [512, 16, 3, 3], Prefixes: ["decoder", "encoder"], PinnedOnly: true)),
        ],
        [],
        new PictureKindSampling(Steps: 8, Sampler: "euler", Scheduler: null, Guidance: 1.0, FlowShift: null, Negative: ""),
        TakesNone,
        PicturePromptStyle.Prose,
        Filling,
        Previews: true,
        Blurb: "Very fast. Often misspells words, and can put Chinese characters into a line.",
        Optional: true,
        Counts: "In DOG.ai’s trial: titles right in 3 of 20 pictures, speech bubbles 16 of 20, one character with a line 0 of 20, two characters 11 of 20.");

    /// <summary>
    /// Qwen Image 2.1 at Q8_0 with the Qwen3-VL 8B encoder and its own VAE: the files M33's trial ran. It counted as well
    /// as Qwen-Image-2512 and is faster, but its licence allows research or evaluation only.
    /// </summary>
    public static PictureKind QwenImage21 { get; } = new(
        PictureModelKind.QwenImage21,
        "qwen-image-2-1",
        "Qwen Image 2.1",
        "qwen-image-2.1",
        [
            new(PictureFileRole.Model, "qwen_image_2.1-Q8_0.gguf", 7_687_155_744,
                "f8b244b00937f0e444a40dbf7866460871b89b30142594973b6012d1b471dc0a",
                "leejet/Qwen-Image-2.1-GGUF", "qwen_image_2.1-Q8_0.gguf", "Qwen Research License",
                "--diffusion-model", [".gguf"], new PictureFileSign(GgufTensor: "img_in.weight", GgufShape: [64, 4096])),
            new(PictureFileRole.TextEncoder, "Qwen3VL-8B-Instruct-Q8_0.gguf", 8_709_519_456,
                "0d264b3941185d00a74f75c4245521dae088ff1efc90ab8d1754e83f5844adb0",
                "Qwen/Qwen3-VL-8B-Instruct-GGUF", "Qwen3VL-8B-Instruct-Q8_0.gguf", "Apache 2.0",
                "--llm", [".gguf"], new PictureFileSign(Architecture: "qwen3vl", EmbeddingLength: 4096)),
            new(PictureFileRole.Vae, "qwen_image_2.1_vae_bf16.safetensors", 675_509_688,
                "bb21f7473051e1ac368515dd3f2e15cd44d7a11748ee8823e1ddca3e4876b7c9",
                "Comfy-Org/Qwen-Image-2.1", "vae/qwen_image_2.1_vae_bf16.safetensors", "Qwen Research License",
                "--vae", [".safetensors"],
                new PictureFileSign(Tensor: "decoder.conv1.weight", Shape: [1152, 64, 1, 3, 3], Prefixes: ["conv1", "conv2", "decoder", "encoder"], PinnedOnly: true)),
        ],
        [],
        new PictureKindSampling(Steps: 20, Sampler: "euler", Scheduler: null, Guidance: 6.0, FlowShift: null, Negative: ""),
        TakesNone,
        PicturePromptStyle.Prose,
        Filling,
        Previews: true,
        Blurb: "Writes as well as Qwen-Image-2512 and is faster.",
        Optional: true,
        Counts: "In DOG.ai’s trial: titles right in 20 of 20 pictures, speech bubbles 20 of 20, one character with a line 19 of 20, two characters 15 of 20.",
        LicenceWarning: "Its license allows research or evaluation only, so the pictures can’t be used for anything else.");

    /// <summary>FLUX.2 klein 4B at Q8_0 with the Qwen3 4B encoder its page names and the FLUX.2 VAE. Not counted in M33's trial.</summary>
    public static PictureKind Flux2Klein4B { get; } = new(
        PictureModelKind.Flux2Klein4B,
        "flux2-klein-4b",
        "FLUX.2 klein 4B",
        "flux2-klein-4b",
        [
            new(PictureFileRole.Model, "flux-2-klein-4b-Q8_0.gguf", 4_300_629_440,
                "0bba6951258ec8f92d51114a8fa13e66828297bfff58a738f52729b3ef66fa28",
                "leejet/FLUX.2-klein-4B-GGUF", "flux-2-klein-4b-Q8_0.gguf", "Apache 2.0",
                "--diffusion-model", [".gguf"], new PictureFileSign(GgufTensor: "txt_in.weight", GgufShape: [7680, 3072])),
            new(PictureFileRole.TextEncoder, "Qwen3-4B-Q8_0.gguf", 4_280_405_792,
                "eed555233267a33c7e8ee31682762cc7751b3f6d224039086e0e846f05fffa5d",
                "unsloth/Qwen3-4B-GGUF", "Qwen3-4B-Q8_0.gguf", "Apache 2.0",
                "--llm", [".gguf"], new PictureFileSign(Architecture: "qwen3", EmbeddingLength: 2560)),
            Flux2Vae("Comfy-Org/Flux-2-Klein-4B"),
        ],
        [],
        new PictureKindSampling(Steps: 4, Sampler: "euler", Scheduler: null, Guidance: 1.0, FlowShift: null, Negative: ""),
        TakesNone,
        PicturePromptStyle.Prose,
        Filling,
        Previews: true,
        Blurb: "Small and fast. Its makers say written words may come out wrong.",
        Optional: true,
        Tried: "Not counted in DOG.ai’s trial. On this PC it draws a picture in about 2 seconds.");

    /// <summary>
    /// FLUX.2 klein 9B in bf16 (the official single file, gated on Hugging Face) with the Qwen3 8B encoder its page names
    /// and the FLUX.2 VAE. Not counted in M33's trial.
    /// </summary>
    public static PictureKind Flux2Klein9B { get; } = new(
        PictureModelKind.Flux2Klein9B,
        "flux2-klein-9b",
        "FLUX.2 klein 9B",
        "flux2-klein-9b",
        [
            new(PictureFileRole.Model, "flux-2-klein-9b.safetensors", 18_157_185_168,
                Klein9BSha,
                "black-forest-labs/FLUX.2-klein-9B", "flux-2-klein-9b.safetensors", "FLUX Non-Commercial License",
                "--diffusion-model", [".safetensors"],
                new PictureFileSign(Tensor: "txt_in.weight", Shape: [4096, 12288],
                    Prefixes: ["double_blocks", "double_stream_modulation_img", "double_stream_modulation_txt", "final_layer", "img_in", "single_blocks", "single_stream_modulation", "time_in", "txt_in"]),
                Gated: true),
            new(PictureFileRole.TextEncoder, "Qwen3-8B-Q8_0.gguf", 8_709_519_168,
                "0cfbf745760f07a76ddeb358dd025a27f2e11d1ca9c9a4169a373d52990fe86e",
                "unsloth/Qwen3-8B-GGUF", "Qwen3-8B-Q8_0.gguf", "Apache 2.0",
                "--llm", [".gguf"], new PictureFileSign(Architecture: "qwen3", EmbeddingLength: 4096)),
            // The same VAE file as klein 4B's, taken from the klein 4B repository: Comfy-Org's klein 9B repository is
            // under the FLUX Non-Commercial License as a whole, its 4B one under Apache 2.0 (read 2026-11-30).
            Flux2Vae("Comfy-Org/Flux-2-Klein-4B"),
        ],
        [],
        new PictureKindSampling(Steps: 4, Sampler: "euler", Scheduler: null, Guidance: 1.0, FlowShift: null, Negative: ""),
        TakesNone,
        PicturePromptStyle.Prose,
        Filling,
        Previews: true,
        Blurb: "The larger klein. Its makers say written words may come out wrong.",
        Optional: true,
        Tried: "Not counted in DOG.ai’s trial. On this PC it draws a picture in about 4 seconds.",
        LicenceWarning: "Its license allows non-commercial use only.");

    /// <summary>The SHA-256 of FLUX.2 klein 9B's official file, read from the owner's own copy: the gated listing hides it (M33 step 3).</summary>
    private const string Klein9BSha = "0975d6b77b5f510b99547d6724a208e36527df654e8f6134f59ece3f9f30da58";

    /// <summary>The FLUX.2 VAE (Apache 2.0), from Comfy-Org's klein 4B repository (the same file is in its 9B one).</summary>
    private static PictureKindFile Flux2Vae(string repo) => new(PictureFileRole.Vae, "flux2-vae.safetensors", 336_211_292,
        "868fe7b343cc8f3a19dbcfcafbc3d5f888802be3f89bd81b65b3621a066ce8f3",
        repo, "split_files/vae/flux2-vae.safetensors", "Apache 2.0",
        "--vae", [".safetensors"],
        new PictureFileSign(Tensor: "decoder.conv_in.weight", Shape: [512, 32, 3, 3], Prefixes: ["bn", "decoder", "encoder"], PinnedOnly: true));

    /// <summary>Every kind besides SDXL, in the order they were added. The default first, then the optional downloads.</summary>
    public static IReadOnlyList<PictureKind> All { get; } = [QwenImage, ZImageTurbo, QwenImage21, Flux2Klein4B, Flux2Klein9B];

    /// <summary>The kind DOG.ai offers first: Qwen-Image-2512 (the owner's choice, 2026-11-29).</summary>
    public static PictureKind Default => QwenImage;

    /// <summary>The kinds offered under the default.</summary>
    public static IReadOnlyList<PictureKind> Optionals => [.. All.Where(k => k.Optional)];

    /// <summary>The entry of a kind by its <see cref="PictureKind.Id"/>; null for an id no kind has.</summary>
    public static PictureKind? ById(string? id) => All.FirstOrDefault(k => string.Equals(k.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The entry of a kind; null for SDXL, which has none.</summary>
    public static PictureKind? Of(PictureModelKind kind) => All.FirstOrDefault(k => k.Kind == kind);

    /// <summary>
    /// The model the engine loads for a kind: each file is a path inside the kind's folder, <paramref name="imageRoot"/>
    /// the image models folder as it is now.
    /// </summary>
    public static ImageModel ModelFor(string imageRoot, PictureKind kind, string model, string textEncoder, string vae)
    {
        string In(string relative) => Path.Combine(imageRoot, kind.Folder, relative.Replace('/', Path.DirectorySeparatorChar));
        // The one builder of a kind's model: the engine keeps a running program only for an equal model, so every place
        // builds it here (with the upscalers folder for a kind that takes Enlarge only, as SDXL's ImageFolders.ModelFor does).
        return new ImageModel(In(model), VaePath: In(vae), UpscalerFolder: kind.Takes.Enlarge ? Path.Combine(imageRoot, ImageFolders.Upscalers) : null,
            Kind: kind.Kind, TextEncoderPath: In(textEncoder));
    }

    /// <summary>The model with the kind's own files as the table names them.</summary>
    public static ImageModel ModelFor(string imageRoot, PictureKind kind) =>
        ModelFor(imageRoot, kind, kind.File(PictureFileRole.Model).FileName, kind.File(PictureFileRole.TextEncoder).FileName, kind.File(PictureFileRole.Vae).FileName);

    /// <summary>What a kind's GGUF file is for this role, by its header: null when it is the right file, else why not.</summary>
    /// <param name="tensorShape">The shape of a tensor in the file's list, by name (null: not read, or not there).</param>
    public static string? GgufProblem(PictureKindFile file, string? architecture, int? embeddingLength, Func<string, long[]?>? tensorShape = null)
    {
        var sign = file.Sign;
        if (sign.GgufTensor is { } tensor)
        {
            // These files name no architecture: a tensor of their own shape tells them (M33 step 3).
            var shape = tensorShape?.Invoke(tensor);
            return shape is not null && (sign.GgufShape is not { } want || shape.SequenceEqual(want)) ? null : $"This isn’t {RoleName(file.Role)}.";
        }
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

    /// <summary>Not there yet: a download in the list is bringing it (M33 step 3).</summary>
    Arriving,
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

    /// <summary>The files there that are not the right ones: deleted first, never downloaded over.</summary>
    public IReadOnlyList<PictureKindFileFound> Wrong => [.. Files.Where(f => f.State == PictureKindFileState.Wrong)];

    /// <summary>The files a download would bring: those not there and not on their way.</summary>
    public IReadOnlyList<PictureFileRole> ToDownload => [.. Files.Where(f => f.State == PictureKindFileState.Missing).Select(f => f.Role)];

    /// <summary>True when any file of the set is in the folder (right or not).</summary>
    public bool AnyThere => Files.Any(f => f.State is PictureKindFileState.Ready or PictureKindFileState.Wrong);

    /// <summary>What the files in the folder take on the disk.</summary>
    public long BytesThere => Files.Where(f => f.State is PictureKindFileState.Ready or PictureKindFileState.Wrong).Sum(f => f.Size);

    /// <summary>"ready", "arriving" (a download brings a file), "incomplete" (some there, or a wrong one) or "none".</summary>
    public string State =>
        Ready ? "ready"
        : Files.Any(f => f.State == PictureKindFileState.Arriving) ? "arriving"
        : AnyThere ? "incomplete"
        : "none";
}
