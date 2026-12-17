using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Core.Video;

/// <summary>
/// Which video model a clip is made with (M37). Saved by name in a kept clip: keep the names, add new kinds last.
/// The first is the model of M20 to M36 and the value every clip from before reads as.
/// </summary>
public enum VideoModelKind
{
    /// <summary>Wan 2.2 TI2V-5B: a clip from a sentence, or a sentence and a first frame. Its paths are the code as it was.</summary>
    Wan22Ti2v5B,

    /// <summary>Wan 2.2 I2V 14B with the distilled four-step experts: a clip from a first frame, two models that take turns.</summary>
    Wan22I2vA14B,

    /// <summary>
    /// LTX-2.3 (M38): a checkpoint the owner adds, run from DOG.ai's copy of it without its sound parts, with Gemma 3
    /// 12B reading the sentence. One model, a first frame optional.
    /// </summary>
    Ltx23,
}

/// <summary>Which of a two-expert model's experts a LoRA file is applied to. Both comes first: a file whose name says neither.</summary>
public enum VideoLoraRole
{
    /// <summary>Applied to both experts (sent twice), and the only role a one-model kind has.</summary>
    Both,

    /// <summary>The high-noise expert only (the request's <c>is_high_noise: true</c>).</summary>
    High,

    /// <summary>The low-noise expert only.</summary>
    Low,
}

/// <summary>
/// One LoRA file of a clip's request (M37): its path inside <c>&lt;models&gt;\video\loras</c>, never a full path, its
/// strength and which expert it goes to. A pair is two of these, one High and one Low, at one strength.
/// </summary>
public sealed record VideoLora(string Path, double Strength = 1, VideoLoraRole Role = VideoLoraRole.Both);

/// <summary>What a video model kind takes of the card and the PC's memory, as measured (M37 step 2, in the app).</summary>
/// <param name="WholeCardFree">With this much of the cleared card free the engine is left to place the model itself (<c>--max-vram -3</c>).</param>
/// <param name="LeastCardFree">The least free graphics memory a clip is made with; under it the clip is refused in words before the engine is asked.</param>
/// <param name="LoraLeastCardFree">The same for a clip with a LoRA.</param>
/// <param name="PlanReserve">What the engine is told to leave of what DOG.ai measured, when part of the card is in use.</param>
/// <param name="LoraPlanReserve">What it is told to leave on top of that for a clip with a LoRA (the engine then takes about a gigabyte more than without).</param>
/// <param name="RamNeed">
/// The free memory a clip needs: the smaller of free RAM and what Windows can still commit
/// (<see cref="Images.CardMemory.FreeHostBytes"/>), because what the engine puts on the card is charged to Windows'
/// commit too. Under it the clip is refused in words before the engine is asked.
/// </param>
/// <param name="RamFirstLora">What a LoRA on an expert adds to that (a pair is one on each expert).</param>
/// <param name="RamEachMoreLora">What each further LoRA on the same expert adds.</param>
/// <param name="FullSpeedRam">With less free RAM than this the experts are read from the disk again for each clip (about half a minute more).</param>
public sealed record VideoKindMemory(long WholeCardFree, long LeastCardFree, long LoraLeastCardFree, long PlanReserve, long LoraPlanReserve, long RamNeed, long RamFirstLora, long RamEachMoreLora, long FullSpeedRam)
{
    private const long Gb = 1L << 30;

    /// <summary>
    /// What a clip of more frames than the kind's five seconds needs on top of these lines (M41: LTX-2.3's 6 to 8
    /// seconds in one go), shortest first; empty for a kind that makes none. The lines themselves are five seconds',
    /// and shorter clips go by them too.
    /// </summary>
    public IReadOnlyList<VideoLongerNeed> Longer { get; init; } = [];

    /// <summary>What this many frames need more: nothing up to five seconds, else the entry they fall under (the last one beyond it).</summary>
    private VideoLongerNeed LongerFor(int frames) =>
        Longer.Count == 0 || frames < Longer[0].FromFrames ? VideoLongerNeed.None : Longer.Last(l => l.FromFrames <= frames);

    /// <summary>The least free graphics memory this clip is made with.</summary>
    public long LeastCardFreeFor(VideoRequest request) =>
        (request.Loras is { Count: > 0 } ? LoraLeastCardFree : LeastCardFree) + LongerFor(request.MemoryFrames).Card;

    /// <summary>
    /// The free memory this clip needs. What counts is how many LoRAs one expert gets (one expert is on the card at
    /// a time): a pair is one each, a pair and a file for both experts is two each.
    /// </summary>
    public long RamNeedFor(VideoRequest request) => LongerFor(request.MemoryFrames).Ram + OnOneExpert(request) switch
    {
        0 => RamNeed,
        var n => RamNeed + RamFirstLora + (n - 1) * RamEachMoreLora,
    };

    /// <summary>The most LoRAs either expert gets in this clip.</summary>
    public static int OnOneExpert(VideoRequest request)
    {
        var entries = VideoLoras.Entries(request.Loras, request.Kind).ToList();
        return Math.Max(entries.Count(e => e.HighNoise), entries.Count(e => !e.HighNoise));
    }

    /// <summary>
    /// Whether a card of this size can make the kind's clip at all: with everything else gone from it, and what
    /// Windows keeps aside, the least the clip is made with must fit (within <see cref="VideoMemory.CardSizeSlack"/>).
    /// A card that could not be measured counts as able. One rule for <see cref="Images.CardCoordinator"/>, which
    /// refuses before anything is moved, and for the download's fit line (<see cref="VideoKindDownloads"/>).
    /// </summary>
    public bool CardCanMake(long? cardTotal, bool loras = false) => CardHolds(cardTotal, loras ? LoraLeastCardFree : LeastCardFree);

    /// <summary>The same for one clip, its length and LoRAs counted (M41): what <see cref="Images.CardCoordinator"/> and the page ask.</summary>
    public bool CardCanMake(long? cardTotal, VideoRequest request) => CardHolds(cardTotal, LeastCardFreeFor(request));

    private static bool CardHolds(long? cardTotal, long least) =>
        cardTotal is not { } total || total - VideoMemory.WindowsHolds + VideoMemory.CardSizeSlack >= least;

    /// <summary>
    /// The longest length, shorter than this clip's, whose lines a card and a PC with this much free meet: what a
    /// refusal names to choose instead (M41). Null when the clip has no length of the model's, when no shorter one
    /// needs less (up to five seconds they all need the same), or when none fits. Unmeasured memory counts as enough.
    /// </summary>
    /// <param name="cardTotal">The card's size, when the card itself is too small for the clip.</param>
    public VideoLength? LengthThatFits(VideoRequest request, long? cardTotal, long? cardFree, long? hostFree) =>
        // A video in pieces with sound is asked for by its first piece (M40); once that is made, the length is chosen.
        request.Piece is { Number: > 1 } || VideoLengths.Match(request.Kind, request.Frames, request.Piece?.Of ?? 1) is not { } asked || LongerFor(request.MemoryFrames) == VideoLongerNeed.None ? null
        : VideoLengths.For(request.Kind).LastOrDefault(l =>
        {
            if (l.Seconds >= asked.Seconds) return false;
            if (request.Lead is not null && l.InPieces) return false;
            var shorter = request with { Frames = l.Frames, Piece = request.Sound && l.InPieces ? new VideoPiece(1, l.Pieces) : null };
            return CardCanMake(cardTotal, shorter) && !(cardFree < LeastCardFreeFor(shorter)) && !(hostFree < RamNeedFor(shorter));
        });

    /// <summary>True when part of the card is in use and the engine is told a plan.</summary>
    public bool Crowded(long? freeBytes) => freeBytes is { } free && free < WholeCardFree;

    /// <summary>
    /// True when a clip by a plan is likely to take longer than said: under 20 GB of the card free. On the pinned engine
    /// (M41 step 3) a plan cost the 14B nothing (94 s for 90 with 15.6 GB free, 142 for 142 with a LoRA pair at 17.6)
    /// and LTX-2.3 5 to 14% (8 seconds: 228 s for 200 at 17.5 GB free; 7: 213 for 199 at 16.1; 6: 193 for 183 at
    /// 15.0); with 21.5 GB free, this PC's idle card, nothing. M37's engine took up to twice as long.
    /// </summary>
    public bool Slower(long? freeBytes) => freeBytes is { } free && free < WholeCardFree - 2 * Gb;

    /// <summary>
    /// The engine's <c>--max-vram</c> for a clip: <c>-3</c> with the whole card (or one that could not be measured),
    /// else what is free less <see cref="PlanReserve"/> (and <see cref="LoraPlanReserve"/> with a LoRA), in GiB with
    /// one decimal, rounded down.
    /// </summary>
    public string PlanFor(long? freeBytes, bool loras = false) => freeBytes is not { } free || !Crowded(free)
        ? VideoMemory.WholeCardPlan
        : (Math.Max(10, (free - PlanReserve - (loras ? LoraPlanReserve : 0)) * 10 / Gb) / 10.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    public string PlanFor(long? freeBytes, VideoRequest request) => PlanFor(freeBytes, request.Loras is { Count: > 0 });
}

/// <summary>What a clip of at least this many frames needs more than the kind's five-second one (M41 step 3, in the app).</summary>
/// <param name="Card">Free graphics memory, added to <see cref="VideoKindMemory.LeastCardFree"/> and <see cref="VideoKindMemory.LoraLeastCardFree"/>.</param>
/// <param name="Ram">Free memory, added to <see cref="VideoKindMemory.RamNeed"/>.</param>
public sealed record VideoLongerNeed(int FromFrames, long Card, long Ram)
{
    public static VideoLongerNeed None { get; } = new(0, 0, 0);
}

/// <summary>How long a kind's clip takes, part by part, in seconds (the M37 trial's and step 2's clips).</summary>
/// <param name="Start">Starting the program and reading the sentence.</param>
/// <param name="FirstFrame">Reading the first frame with the fast decoder, in tiles.</param>
/// <param name="EachExpert">Bringing one expert in and drawing its steps.</param>
/// <param name="EachLora">What each LoRA file adds to an expert it is applied to (at run time on these files).</param>
/// <param name="FromDisk">What a clip takes longer before it draws when Windows no longer has the text encoder in its cache.</param>
/// <param name="FixedDrawing">
/// The share of the drawing time that a shorter or longer clip does not change (M41); the rest goes with the number of
/// frames: 0 for the 14B, a quarter for LTX-2.3 (M41 step 3: within a tenth of the app's clips at every length).
/// </param>
/// <param name="ModelFromDisk">
/// The seconds one expert (or the one model) takes to come from the disk. The engine draws with what has arrived while
/// the rest is read, so only what reading takes longer than drawing is added (M41 step 3): a short clip pays for it and
/// one of five seconds hardly does.
/// </param>
/// <param name="Sound">What turning the sound data into sound adds to decoding, for a clip with sound (M40).</param>
public sealed record VideoKindTimes(double Start, double FirstFrame, double EachExpert, double EachLora, double Decoding, double Encoding, double FromDisk, double FixedDrawing = 0, double ModelFromDisk = 0, double Sound = 0);

/// <summary>
/// One video model kind besides the 5B: one entry of <see cref="VideoKinds"/>, never a code path of its own. Every
/// place that makes a clip branches on the kind once, at its top, as picture model kinds do (M33).
/// </summary>
/// <param name="Id">For element ids and settings: small letters, digits and hyphens.</param>
/// <param name="Files">Its files with their pins, the low-noise expert (the engine's <c>--diffusion-model</c>) first.</param>
/// <param name="Names">The same files as a kept clip names them.</param>
/// <param name="Steps">The low-noise expert's steps (the request's <c>sample_steps</c>).</param>
/// <param name="HighNoiseSteps">The high-noise expert's steps, done before those.</param>
/// <param name="RequiresStartFrame">True for a model that only makes a clip from a first frame.</param>
/// <param name="Switches">The start switches that are this kind's alone, after the common ones and before <c>--max-vram</c>.</param>
public sealed record VideoKind(
    VideoModelKind Kind,
    string Id,
    string Title,
    string Blurb,
    IReadOnlyList<VideoDownload> Files,
    VideoFiles Names,
    int Frames,
    int Fps,
    int Steps,
    int HighNoiseSteps,
    double Guidance,
    double FlowShift,
    bool RequiresStartFrame,
    VideoKindMemory Memory,
    VideoKindTimes Times,
    IReadOnlyList<string> Switches)
{
    /// <summary>The set's name where it is downloaded and listed (M37 step 3): the title with what sets these files apart. Sentences keep <see cref="Title"/>.</summary>
    public string SetTitle { get; init; } = Title;

    /// <summary>Where the set's own model files come from, in a line that is always visible beside the download (a third party's copy is said, never hidden).</summary>
    public string? Source { get; init; }

    /// <summary>Who made what, and under which licence, for the ⓘ beside <see cref="Source"/>.</summary>
    public string? Makers { get; init; }

    /// <summary>
    /// The smallest graphics card the download is offered on, as the fit line says it (M38 step 4): words, because a
    /// card reports a little under its size and Windows keeps about 1 GB of it. The rule is <see cref="VideoKindMemory.CardCanMake"/>.
    /// </summary>
    public string SmallestCard { get; init; } = $"more than {VideoKindDownloads.SmallestCardGb} GB";

    /// <summary>Said on a card under 24 GB, where DOG.ai was never run with this model: how long a clip took with part of a 24 GB card in use.</summary>
    public string Untried { get; init; } = VideoKindDownloads.Untried;

    /// <summary>
    /// True for a model of two experts that take turns (a high-noise and a low-noise one): its LoRAs come in pairs and
    /// its request carries the high-noise expert's steps. False for a one-model kind (M38: LTX-2.3), whose LoRAs all
    /// go to its one model, as the 5B's do.
    /// </summary>
    public bool TwoExperts => HighNoiseSteps > 0;

    /// <summary>
    /// True for a kind whose model is a checkpoint the owner adds to <c>&lt;models&gt;\video\checkpoints</c> (M38:
    /// LTX-2.3), never downloaded by DOG.ai: its <see cref="Files"/> are only what goes with every checkpoint (the
    /// text encoder), and a kept clip names its checkpoint in <see cref="Clip.Model"/>.
    /// </summary>
    public bool FromCheckpoint { get; init; }

    /// <summary>The size of a usual checkpoint of the kind as the engine reads it (DOG.ai's copy), for the estimate's warm start; 0 for a kind with pinned files.</summary>
    public long CheckpointBytes { get; init; }

    /// <summary>Said of a request that gives a one-model kind (or the 5B) steps for a high-noise expert it does not have.</summary>
    public const string OneModelSteps = "Only a video model with two experts has steps of its own for the high-noise one.";

    /// <summary>True for a checkpoint named as a clip names it: a .safetensors file's path inside the checkpoints folder, never a full path, and never DOG.ai's own copies' folder.</summary>
    public static bool IsCheckpointName(string? checkpoint) =>
        checkpoint is { Length: > 0 } c && ImageRequest.IsSafeRelativePath(ImageModelCatalog.Normalise(c))
        && c.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase)
        && !ImageModelCatalog.Normalise(c).Split('/').Any(part => part.StartsWith('.'));

    /// <summary>True for a kind that is sent no flow shift (the engine takes the model's own): its <see cref="FlowShift"/> is 0.</summary>
    public bool NoFlowShift => FlowShift == 0;

    /// <summary>True for a model that makes sound with the picture (M40: LTX-2.3). The others' clips are silent.</summary>
    public bool HasSound { get; init; }

    /// <summary>The model makes clips of one more than a multiple of this many frames: 4 for Wan, 8 for LTX-2.3.</summary>
    public int FrameStep { get; init; } = 4;

    public VideoDownload File(VideoFileRole role) => Files.First(f => f.Role == role);

    /// <summary>The files that are this kind's alone (the text encoder is the 5B's too).</summary>
    public IReadOnlyList<VideoDownload> Own => [.. Files.Where(f => !f.Shared)];

    public long OwnBytes => Own.Sum(f => f.Bytes);

    /// <summary>The kind's size for a shape: DOG.ai's Small picture sizes, all three made and looked at in the trial.</summary>
    public static (int Width, int Height) SizeOf(PictureShape shape) => PictureLevels.Size(shape, PictureSize.Small);

    /// <summary>
    /// The clip the owner asks for with this kind: one level, so only the sentence, the shape, the seed, the first
    /// frame and the LoRAs are the owner's.
    /// </summary>
    /// <param name="checkpoint">A checkpoint kind's checkpoint, by its path inside the checkpoints folder (M38 step 5); null for any other kind.</param>
    public VideoRequest Request(string sentence, PictureShape shape, long seed = -1, byte[]? startFrame = null, IReadOnlyList<VideoLora>? loras = null, string? checkpoint = null)
    {
        var (width, height) = SizeOf(shape);
        return new VideoRequest(sentence.Trim(), width, height, seed, VideoDecoder.Fast, startFrame,
            Frames: Frames, Fps: Fps, Steps: Steps, Guidance: Guidance, FlowShift: FlowShift,
            Kind: Kind, HighNoiseSteps: HighNoiseSteps, Loras: loras is { Count: > 0 } ? [.. loras] : null,
            Checkpoint: FromCheckpoint && checkpoint is not null ? ImageModelCatalog.Normalise(checkpoint) : null);
    }

    /// <summary>Said of a request that names a checkpoint for a model that runs none.</summary>
    public const string NoCheckpoint = "Only an LTX-2.3 clip is made from a checkpoint.";

    /// <summary>Said of a checkpoint kind's request that names no checkpoint, or one outside its folder.</summary>
    public string PickCheckpoint => $"Choose a checkpoint for {Title} under **Model**.";

    /// <summary>What the kind refuses in a request, in plain words, or nothing. Asked with the request's own problems.</summary>
    public IReadOnlyList<string> Problems(VideoRequest request)
    {
        var problems = new List<string>();
        if (RequiresStartFrame && request.StartFrame is null) problems.Add(VideoKindWords.NeedsFrame(this));
        if (NoFlowShift && request.FlowShift != 0) problems.Add($"{Title} takes no flow shift.");
        // One more than a multiple of four is asked of every request; only a longer step is said here.
        if (FrameStep > 4 && request.Frames % 4 == 1 && request.Frames % FrameStep != 1) problems.Add($"For {Title} the number of frames must be one more than a multiple of {FrameStep}.");
        if (request.Faster) problems.Add($"{Title} has no **Faster**.");
        if (request.Decoder != VideoDecoder.Fast) problems.Add($"{Title} has only its fast decoder.");
        // The checkpoint is optional to the engine (it is given the model's files); one that is named is a path inside its folder.
        if (FromCheckpoint && request.Checkpoint is not null && !IsCheckpointName(request.Checkpoint)) problems.Add(PickCheckpoint);
        // The script a clip with sound is asked for with is written for these (M40).
        if (request.Sound && HasSound && (request.Sampler != "euler" || request.Guidance != 1)) problems.Add($"{Title} makes sound only with Euler at guidance 1.");
        if (!TwoExperts) { if (request.HighNoiseSteps != 0) problems.Add(OneModelSteps); }
        else if (request.HighNoiseSteps is < 1 or > VideoRequest.MaxSteps) problems.Add($"Steps on the high-noise model must be between 1 and {VideoRequest.MaxSteps}.");
        return problems;
    }
}

/// <summary>
/// The video model kinds besides the 5B (M37). The 5B has no entry (<see cref="Of"/> is null for it) and its paths are
/// the code as it was: <c>SdApi.VideoBody</c>, <c>VideoServer.Arguments</c>, <see cref="VideoMemory"/> and
/// <see cref="VideoEstimate"/> branch off for a kind only at their top.
/// </summary>
public static class VideoKinds
{
    private const long Gb = 1L << 30;

    public const string TaehvRepo = VideoDownloads.TaehvRepo;

    /// <summary>The commit <c>taew2_1.safetensors</c> is pinned at (its git blob there is <c>ec1a2be4…</c>, the trial's file).</summary>
    public const string Taew21Commit = "9055eee0391548d1787938d040a161cbe396bf98";

    public const string DistilledRepo = "jayn7/WAN2.2-I2V_A14B-DISTILL-LIGHTX2V-4STEP-GGUF";

    public const string HighNoiseFile = "wan2.2_i2v_A14b_high_noise_lightx2v_4step_720p_260412-Q4_K_M.gguf";
    public const string LowNoiseFile = "wan2.2_i2v_A14b_low_noise_lightx2v_4step_720p_260412-Q4_K_M.gguf";
    public const string Taew21File = "taew2_1.safetensors";

    /// <summary>
    /// Wan 2.2 I2V 14B with lightx2v's distilled four-step experts at Q4_K_M (the owner's verdict, 2026-12-10): two
    /// steps on each expert, guidance 1, flow shift 5, 81 frames at 16 a second. Sizes and SHA-256 as downloaded and
    /// checked in the M37 trial. The two experts have the same header, so each also carries the SHA-256 of its first
    /// <see cref="VideoDownload.HeadLength"/> bytes: what tells the high-noise file from the low-noise one on a look
    /// (the whole file's checksum is checked when it is downloaded).
    /// </summary>
    public static VideoKind I2vA14B { get; } = new(
        VideoModelKind.Wan22I2vA14B,
        "wan22-i2v-14b",
        "Wan 2.2 I2V 14B",
        "Clips of 2 to 15 seconds from a first frame and a sentence, in four steps. Takes LoRAs made for the Wan 14B models.",
        [
            new(VideoFileRole.Model, VideoFolders.DiffusionModels, LowNoiseFile, DistilledRepo, "low_noise_260412/" + LowNoiseFile, null, 9_661_569_664,
                "583d458354129099d5d49e524a857b272007a0cb0ef12dc731f84968521be845", "Apache 2.0",
                HeadSha256: "6ae777bc00bef8edfd3f42cf764d3c82df9faf3b619a9c5b9a7c83c1f99442f3"),
            new(VideoFileRole.HighNoiseModel, VideoFolders.DiffusionModels, HighNoiseFile, DistilledRepo, "high_noise_260412/" + HighNoiseFile, null, 9_661_569_664,
                "18fe5780b0eb4ecb7ee88194ce10d78c375295eabadc110f9fd2961f7914cb14", "Apache 2.0",
                HeadSha256: "63382dd97daadfba0ec59fe3dbf901bd737f12d701807e694a2ae0480d5a64ed"),
            VideoDownloads.For(VideoFileRole.TextEncoder) with { Shared = true },
            new(VideoFileRole.FastDecoder, VideoFolders.Vae, Taew21File, TaehvRepo, "safetensors/" + Taew21File,
                $"https://raw.githubusercontent.com/{TaehvRepo}/{Taew21Commit}/safetensors/{Taew21File}", 22_642_902,
                "04766eac0221b5390b985ae3fdcca652cbb4b1e8b82b28ea7ff89dfad1b1a93f", "MIT"),
        ],
        new VideoFiles(LowNoiseFile, "", VideoFiles.Wan22.TextEncoder, Taew21File, HighNoiseFile, VideoModelKind.Wan22I2vA14B),
        Frames: 81,
        Fps: 16,
        Steps: 2,
        HighNoiseSteps: 2,
        Guidance: 1,
        FlowShift: 5,
        RequiresStartFrame: true,
        // Measured in the app (step 2), with another program on the card and with RAM locked away.
        // The card: the engine refuses a plan under 9.4 GiB (12 with a LoRA) and takes 1.7 GiB more than it is told
        // (2.6 with a LoRA), so with these reserves the card keeps about 1.4 GiB. A clip was made with 12.8 GB free
        // (163 s) and none with 11.1; with a pair at 19.1 (154 s) and none at 15.1.
        // Memory: the engine refuses when Windows cannot commit what it is about to put on the card and a
        // gigabyte more, and the card's memory is charged to commit one for one. With the whole card a clip takes
        // 19.0 GiB of commit at its peak (17.0 of them the card), 22.8 with a pair (20.5), 23.3 with a pair and a
        // file for both experts (20.8). With RAM locked away, by what the coordinator read: no clip at 18.6 GB, every
        // one from 19.8; with a pair none at 23.4 (short by 36 MB), every one from 23.7. Three and four on one
        // expert go by the same step, not measured with files as large as the owner's.
        // Full speed again and again takes 27 GB of RAM free (at 24.5 both experts came from the disk for every clip).
        // The least card without a LoRA is 15.5 GB since M38 step 2 (13 before): the pinned engine (master-1221-9e2415c)
        // checks each block's memory before it is placed and refused every plan up to 12.1 GiB (10.2, 11.3, 11.9 twice,
        // 12.1 twice: "device memory precheck … need 11,760 MB budget"); 12.3 made the clip in 94 s, and 12.4 twice in 89 and 93 s; at this line the plan is 12.5. A 16 GB card, which has about 15.0 GB free at best, is no longer offered the model (the owner, 2026-12-11). With a LoRA the
        // 17 GB line (a plan of 13.0 and more) made it every time.
        new VideoKindMemory(WholeCardFree: 22 * Gb, LeastCardFree: 15 * Gb + Gb / 2, LoraLeastCardFree: 17 * Gb, PlanReserve: 3 * Gb, LoraPlanReserve: Gb,
            RamNeed: 21 * Gb, RamFirstLora: 4 * Gb, RamEachMoreLora: Gb, FullSpeedRam: 27 * Gb),
        // In the app on the pinned engine, its frames cut in space only (M41 step 3; 21.4 to 21.6 GB of the card free):
        // 40 s for 2 seconds, 55 for 3, 62 for 57 frames, 70 for 4, 87 to 92 for 5; with the files from the disk 84 for
        // 2 seconds (each expert 31 s for 15), 97 for 3 (37 for 22) and 103 and 107 for 5 (each expert as ever). With the owner's LoRA pair
        // (rank 32) 142 and 163 s for 5 seconds, with the pair and a file for both experts 184: about 24 s a file an
        // expert, three times M37's engine's (109 s with a pair for 93 without).
        new VideoKindTimes(Start: 6, FirstFrame: 3, EachExpert: 36.5, EachLora: 24, Decoding: 4, Encoding: 4, FromDisk: 10, ModelFromDisk: 34),
        // Sage attention always (a third faster a step, the trial); it reaches both experts. The weights straight
        // from the files to the card ("--params-backend disk"; step 2, in the app): the same frames at the same
        // speed with 3.6 GB less of the card, which is 3.6 GB less of Windows' commit: with 20 GB free the engine's
        // own placing failed every clip and this one made them.
        Switches: ["--sage-attn", "--params-backend", "disk"])
    {
        SetTitle = "Wan 2.2 I2V 14B (four-step)",
        Source = "The two model files are a third party’s GGUF copy of lightx2v’s four-step models. DOG.ai downloads only the files it was tried with, and checks each against its checksum.",
        Makers = "Wan 2.2 I2V 14B is made by Alibaba’s Wan team, and lightx2v made it work in four steps. Both are Apache 2.0. jayn7 copied those models to GGUF. Ollin Boer Bohan made the fast decoder, taew2_1 (MIT). A clip takes about 1½ minutes on a 24 GB card.",
    };

    public const string GemmaRepo = "unsloth/gemma-3-12b-it-qat-GGUF";
    public const string GemmaFile = "gemma-3-12b-it-qat-UD-Q4_K_XL.gguf";

    /// <summary>
    /// Gemma 3 12B, the text encoder every LTX-2.3 checkpoint reads its sentence with (the M38 trial: the
    /// checkpoint holds its decoder, connectors and text projection itself). Size and SHA-256 as Hugging Face publishes
    /// them, and as the trial's file has them (checked again in M38 step 3).
    /// </summary>
    public static VideoDownload Gemma { get; } = new(VideoFileRole.TextEncoder, VideoFolders.TextEncoders, GemmaFile, GemmaRepo, GemmaFile, null,
        7_432_229_248, "da98f81c86916ed1c76b3eeda56b25cb7b8352b01093e2edb8028110fe2cb53b", "Gemma Terms of Use");

    // LTX-2.3's lines and times, measured on the pinned engine, with the engine alone and in the app with another
    // program on the card and RAM locked away (M38 step 3). Defined before the entry: a static class's properties are
    // made in the order they are written.
    //  - The card: told a plan, the engine takes it and 0.5 to 1.3 GB more; its precheck refused a block at a plan of 9
    //    from a first frame (9.5 made the clip) and at 9 with a LoRA (10 made it). So a plan of 10.5 at least (11.5 with
    //    a LoRA), each made twice in the app; a LoRA needs no more reserve than a plan's 3 GB. The whole card from 22 GB
    //    free, as the 14B (the engine alone peaked at 22.4 GB of 24).
    //  - Memory: the engine keeps the weights in RAM and the card's memory is charged to commit, so a clip takes free
    //    commit down to under a gigabyte at every point below about 50 GB free, and is made at every point tried, down
    //    to 10 GB free, the same frames, slower. In the app, at a plan of 10.5 with another program on the card, 33.6 GB
    //    of free commit made it at full speed (twice) and 31.2 GB took 1.4 times as long (twice); on the whole card
    //    31 GB of RAM (with 33.8 of commit) was full speed. So 33.5 GB, the smaller of free RAM and free commit. A LoRA
    //    took about 1 GB more. Where between 50 and 10 GB this line sits is the owner's to choose.
    //  - FullSpeedRam: the copy and Gemma are 36 GB of files; with less free than this Windows may not keep them for
    //    the next clip (not measured; a clip from them cold took 18 s more).
    //  - Longer clips in one go (M41 step 3, in the app from a first frame). The card: the engine refuses a block under
    //    its precheck told a plan of 10.5 at 6 seconds (11 made it), 11.5 at 7 (12 made it), 13 at 8 (13.5 made it);
    //    each line is the plan that made it, 3 GB of reserve and half a gigabyte more: 15.0, 16.0 and 17.5 GB. At those
    //    edges, beside another program, a clip took 193, 213 and 228 s for the 183, 199 and 200 of this PC's idle card,
    //    twice each; with LTX-2.3 the card peaked at 23.06 of 24 GB. Memory: 8 seconds took 219 to 236 s with 36.1 GB
    //    free and 232 with 37.4 and 41.2 (200 without a lock), and 335 with 34.6; beside another program on the card, where
    //    commit is the smaller (18.2 GB of the card free; 228 s without a lock), 209 and 270 s with 36.1 and 36.4 GB and
    //    196 and 233 with 37.2 and 37.3: so 37 GB. 7 seconds took 210 and 211
    //    s with 36.4 and 34.8 GB free: 34.5. 6 seconds took 189 s with 34.7 and 34.2: the five-second line holds.
    //    Free commit fell to 0.6 to 1.0 GB in every clip of 6 to 8 seconds, as at five, and nothing of Windows failed.
    private static readonly VideoKindMemory LtxMemory = new(WholeCardFree: 22 * Gb, LeastCardFree: 13 * Gb + Gb / 2, LoraLeastCardFree: 14 * Gb + Gb / 2,
        PlanReserve: 3 * Gb, LoraPlanReserve: 0, RamNeed: 33 * Gb + Gb / 2, RamFirstLora: Gb, RamEachMoreLora: Gb, FullSpeedRam: 37 * Gb)
    {
        Longer = [new(122, 3 * Gb / 2, 0), new(146, 5 * Gb / 2, Gb), new(170, 4 * Gb, 7 * Gb / 2)],
    };

    // The frame's cost is in drawing (VideoEstimate.ForKind): "EachExpert" is the one model's eight steps from words
    // alone, the model's way to the card in the first of them counted; "FirstFrame" what a first frame adds to them; a
    // LoRA about 1.5 s a step. In the app on the pinned engine (M41 step 3; 21.5 GB of the card free, two clips each):
    // from a first frame 93 to 111 s for 2 seconds, 112 to 115 for 3, 135 for 4, 155 for 5, 183 for 6, 199 for 7, 198
    // to 203 for 8; from words 71 for 2, 105 to 108 for 5 and 132 to 134 for 8. From the disk 93 for 2 seconds from words, 160 for
    // 5 seconds and 221 for 8 from a first frame.
    private static readonly VideoKindTimes LtxTimes = new(Start: 35, FirstFrame: 51, EachExpert: 51, EachLora: 12, Decoding: 9.5, Encoding: 9, FromDisk: 10, FixedDrawing: 0.25, ModelFromDisk: 50, Sound: 3);

    /// <summary>
    /// LTX-2.3 checkpoints (M38; the owner's verdict, 2026-12-11): a kind per family, not per file. The owner drops a
    /// checkpoint into <c>&lt;models&gt;\video\checkpoints</c>; DOG.ai runs a copy of it without its sound parts
    /// (<see cref="LtxCheckpoints"/>), with Gemma 3 12B beside it. The distilled recipe of the trial: Euler, 8 steps,
    /// guidance 1, no flow shift, 121 frames at 24 a second, DOG.ai's Small sizes, a first frame optional.
    /// </summary>
    public static VideoKind Ltx23 { get; } = new(
        VideoModelKind.Ltx23,
        "ltx-2-3",
        "LTX-2.3",
        "Clips of 2 to 15 seconds from a sentence, or a sentence and a first frame. Runs the LTX-2.3 checkpoints you add, and takes LoRAs made for LTX-2.",
        [Gemma],
        new VideoFiles("", "", GemmaFile, "", null, VideoModelKind.Ltx23),
        Frames: VideoRequest.FiveSeconds,
        Fps: 24,
        Steps: 8,
        HighNoiseSteps: 0,
        Guidance: 1,
        FlowShift: 0,
        RequiresStartFrame: false,
        LtxMemory,
        LtxTimes,
        Switches: [])
    {
        FromCheckpoint = true,
        HasSound = true,
        FrameStep = 8,
        // DOG.ai's copy of the trial's checkpoint, without its sound parts.
        CheckpointBytes = 29_000_000_000,
        SetTitle = "LTX-2.3 checkpoints",
        Source = "DOG.ai doesn’t download LTX-2.3 checkpoints. It runs the ones you add, and downloads only the text encoder they all read sentences with.",
        Makers = "LTX-2.3 is made by Lightricks, under the LTX-2 Community License. A checkpoint made from it comes with its maker’s own terms too. Gemma 3 12B, the text encoder, is made by Google, under the Gemma Terms of Use. Unsloth made the copy of it DOG.ai downloads. A clip takes about 1½ minutes from a sentence and 2½ from a first frame on a 24 GB card.",
        // 13.5 GB of the card free at least: a 16 GB card has that once DOG.ai has made room (not tried on one).
        SmallestCard = "16 GB or more",
        // M38 step 3, in the app, at a plan of 10.5 (11.5 with a LoRA) beside another program on a 24 GB card.
        Untried = "DOG.ai hasn’t been tried with this model on a graphics card of this size. On a 24 GB card with another program holding part of it, a clip from a first frame took about 2½ minutes, and nearly 3 with a LoRA.",
    };

    /// <summary>
    /// The kinds the Video page offers (M37: chosen in Video's Model group, and the Animate… buttons). LTX-2.3 since
    /// M38 step 5, each of its checkpoints listed by itself; it makes clips only with a checkpoint whose copy DOG.ai
    /// has made (<c>VideoReady.CanMake</c>).
    /// </summary>
    public static IReadOnlyList<VideoKind> All { get; } = [I2vA14B, Ltx23];

    /// <summary>
    /// The kinds the Models section lists besides the 5B (M38 step 4): downloaded in Get models › Video, listed and
    /// deleted in On this PC › Video. LTX-2.3's row there is its checkpoints and the text encoder they share.
    /// </summary>
    public static IReadOnlyList<VideoKind> InModels { get; } = [I2vA14B, Ltx23];

    /// <summary>Every kind DOG.ai knows besides the 5B, offered on a screen or not yet.</summary>
    public static IReadOnlyList<VideoKind> Known { get; } = [I2vA14B, Ltx23];

    /// <summary>The kind's entry, or null for the 5B, whose paths are the code as it was.</summary>
    public static VideoKind? Of(VideoModelKind kind) => Known.FirstOrDefault(k => k.Kind == kind);

    /// <summary>True for a model of two experts (<see cref="VideoKind.TwoExperts"/>); false for the 5B and LTX-2.3.</summary>
    public static bool TwoExperts(VideoModelKind kind) => Of(kind)?.TwoExperts == true;

    public static VideoKind? ById(string? id) => All.FirstOrDefault(k => string.Equals(k.Id, id, StringComparison.Ordinal));

    /// <summary>A kind's name for a sentence.</summary>
    public static string TitleOf(VideoModelKind kind) => Of(kind)?.Title ?? VideoDownloads.Title;
}

/// <summary>What the owner is told when a kind's clip is refused before the engine is asked (M37).</summary>
public static class VideoKindWords
{
    /// <summary>
    /// Said where the first frame is chosen while the kind is the model and no frame is held, and what Draw, Add to
    /// queue and the coordinator refuse with (M37 step 4). A requirement starts "requires" (the owner's rule).
    /// </summary>
    public static string NeedsFrame(VideoKind kind) => $"{kind.Title} requires a first frame. Press **Start from a picture…** to add one.";

    /// <summary>
    /// The line before Draw on the Video page (M37 step 4), or null when nothing stands in the clip's way as far as
    /// the last reading shows: the very checks <see cref="Images.CardCoordinator"/> makes before it moves anything,
    /// in the same order and the same words, so the page never says one thing and Draw another. Nothing is said
    /// while a guest of the card holds memory (<paramref name="guestsHoldMemory"/>): what the document search model
    /// or the speech model holds is not in the reading's sums, and the coordinator does not go by it then either.
    /// </summary>
    public static string? BeforeDraw(VideoKind kind, VideoRequest request, Images.CardMemory? reading, bool guestsHoldMemory = false)
    {
        if (reading is null) return null;
        var memory = kind.Memory;
        if (!memory.CardCanMake(reading.TotalBytes, request)) return CardTooSmall(kind, request, reading.TotalBytes);
        if (guestsHoldMemory) return null;
        var (card, _) = reading.AfterClearing();
        var host = reading.HostAfterClearing();
        if (card < memory.LeastCardFreeFor(request)) return TooLittleCard(kind, request, card, host, OtherProgram, after: false);
        return host is { } ram && ram < memory.RamNeedFor(request) ? TooLittleRam(kind, request, card, ram) : null;
    }

    /// <summary>
    /// The line before Draw when the clip will be made, and a little slowly (<see cref="VideoKindMemory.Slower"/>): with
    /// much less of the card free than the engine places the model in by itself, DOG.ai tells it a plan. M37's engine
    /// then took up to twice the time said; the pinned one takes at most about a seventh longer (M41 step 3). Null when
    /// the card has the room, was not measured, or a guest holds memory the reading does not count.
    /// </summary>
    public static string? SlowBefore(VideoKind kind, Images.CardMemory? reading, bool guestsHoldMemory = false) =>
        reading is not null && !guestsHoldMemory && kind.Memory.Slower(reading.AfterClearing().Card) ? CrowdedBefore : null;

    /// <summary>Said before Draw on a card that something else holds much of.</summary>
    public const string CrowdedBefore = "Part of the graphics card is in use, so a clip may take a little longer than DOG.ai says.";

    /// <summary>What to do when the card has too little free although nothing of DOG.ai's is on it.</summary>
    public const string OtherProgram = " Another program is using the graphics card. Close it, then try again.";

    /// <summary>A card that can never hold the clip, whatever is on it.</summary>
    public static string CardTooSmall(VideoKind kind, VideoRequest request, long cardTotal) =>
        $"{kind.Title} needs about {Sizes.Gb(kind.Memory.LeastCardFreeFor(request))} of graphics memory free{ForLength(kind, request)}{WithLora(request)}. This PC’s graphics card has {Sizes.Gb(cardTotal)} in all, and Windows keeps about 1 GB of it." +
        (kind.Memory.LengthThatFits(request, cardTotal, null, null) is { } length ? $" Choose {length.Seconds} seconds instead, which fits this card." : "");

    private static string WithLora(VideoRequest request) => request.Loras is { Count: > 0 } ? " with a LoRA" : "";

    /// <summary>
    /// " for 8 seconds", for a length that needs more than the others (M41); nothing for the rest. With sound (M40) a video
    /// in pieces and a clip that goes on from another need more too, for the second their pieces share, and say so.
    /// </summary>
    private static string ForLength(VideoKind kind, VideoRequest request) =>
        request.MemoryFrames <= kind.Frames ? ""
        : $" for {VideoLengths.PlayedSeconds(request.Frames, request.Fps, request.Piece?.Of ?? 1):0} seconds" + (request.Frames > kind.Frames ? "" : " with sound");

    /// <summary>What a refusal for memory ends with when a shorter length fits (M41), else nothing.</summary>
    private static string OrShorter(VideoKind kind, VideoRequest request, long? card, long? host) =>
        kind.Memory.LengthThatFits(request, null, card, host) is { } length ? $" Or choose {length.Seconds} seconds, which fits as things are." : "";

    /// <param name="free">The free graphics memory, and <paramref name="host"/> the free memory of the PC: what a shorter length must fit too.</param>
    /// <param name="after">True once DOG.ai has made room; false when the reading before already shows it.</param>
    /// <param name="why">What to do about it, with a space before it.</param>
    public static string TooLittleCard(VideoKind kind, VideoRequest request, long free, long? host, string why, bool after) =>
        $"{kind.Title} needs about {Sizes.Gb(kind.Memory.LeastCardFreeFor(request))} of graphics memory{ForLength(kind, request)}{WithLora(request)}, and only " +
        (after ? $"{Sizes.Gb(free)} is free" : $"about {Sizes.Gb(free)} would be free") + $" after DOG.ai made room.{why}{OrShorter(kind, request, free, host)}";

    /// <summary>Too little RAM: the engine brings each expert through the PC's own memory on its way to the card.</summary>
    /// <param name="card">The free graphics memory, when it was measured: what a shorter length must fit too.</param>
    public static string TooLittleRam(VideoKind kind, VideoRequest request, long? card, long free) =>
        $"{kind.Title} needs about {Sizes.Gb(kind.Memory.RamNeedFor(request))} of free memory (RAM){ForLength(kind, request)}{(VideoKindMemory.OnOneExpert(request) switch { 0 => "", 1 => " with a LoRA", _ => " with these LoRAs" })}, and only {Sizes.Gb(free)} is free. Close other programs, then try again.{OrShorter(kind, request, card, free)}";

    /// <summary>A LoRA the clip names is not in the folder. Named by its file name only, never a path.</summary>
    public static string LoraMissing(string path) =>
        $"The LoRA {Text.ScreenNames.Value(LoraNotes.FileName(path))} isn’t in the video LoRA folder anymore.";

    /// <summary>A LoRA of another model's shapes fails the whole clip in the engine, so it is refused first.</summary>
    public static string LoraOtherModel(string path, VideoLoraKind lora, VideoModelKind model) =>
        $"The LoRA {Text.ScreenNames.Value(LoraNotes.FileName(path))} {VideoLoraKinds.OtherModel(lora, model)}.";

    /// <summary>
    /// What is said when the engine itself ran out of RAM (its log says "RAM graph capacity exceeded"; the reason it
    /// gives the clip is a line about shapes). DOG.ai refuses first where it can tell; this is for when it could not.
    /// </summary>
    public const string OutOfRam = "The PC ran out of free memory (RAM) while the video was being made. Close other programs, then try again.";

    /// <summary>
    /// What stands in for the engine's own words about a LoRA (M35, M37): its lines name the file by its full path,
    /// which goes neither to the screen nor to the log.
    /// </summary>
    public const string LoraNotApplied = "A LoRA couldn’t be applied to this video model. It may have been made for another model.";
}
