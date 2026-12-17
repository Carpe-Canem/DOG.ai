using DogAI.Core.Images;

namespace DogAI.Core.Video;

/// <summary>The two sizes a clip is made at. Quick comes first, so a value nobody set reads Quick.</summary>
public enum VideoQuality
{
    /// <summary>DOG.ai's Small picture sizes (960 × 640) with the fast decoder: about two minutes.</summary>
    Quick,

    /// <summary>DOG.ai's Normal picture sizes (1216 × 832) with the model's own decoder: about seven minutes.</summary>
    Better,
}

/// <summary>
/// What turns the finished clip into frames. The engine decides it when it starts, not per clip, so a clip with the
/// other decoder is a start of its own. Fast comes first, so a value nobody set reads Fast.
/// </summary>
public enum VideoDecoder
{
    /// <summary>The small decoder (taew2_2): one to two seconds, a little softer in fine detail.</summary>
    Fast,

    /// <summary>The model's own decoder: 40 seconds at Quick's size, over three minutes at Better's.</summary>
    Own,
}

/// <summary>The four files a video model is, as full paths. Only .safetensors and .gguf files are ever opened.</summary>
/// <param name="DiffusionPath">The model itself (wan2.2_ti2v_5B_fp16.safetensors).</param>
/// <param name="VaePath">Its own decoder.</param>
/// <param name="TextEncoderPath">The text encoder that reads the sentence (a .gguf for the recommended set).</param>
/// <param name="FastDecoderPath">The fast decoder, which also makes the full-size previews.</param>
/// <param name="Kind">Which model the files are (M37). A two-expert kind has no decoder of its own: <paramref name="VaePath"/> is empty, and <paramref name="DiffusionPath"/> is its low-noise expert.</param>
/// <param name="HighNoisePath">A two-expert kind's high-noise expert; null for the 5B.</param>
/// <param name="LoraFolder">The folder LoRAs are named inside (the video models folder's <c>loras</c>). The engine is given it only for a clip with a LoRA.</param>
/// <param name="CheckpointPath">
/// A checkpoint kind's checkpoint as the owner added it (M38: LTX-2.3); <paramref name="DiffusionPath"/> is then DOG.ai's
/// copy of it without its sound parts, the file the engine is given. Null for every other kind.
/// </param>
public sealed record VideoModel(string DiffusionPath, string VaePath, string TextEncoderPath, string FastDecoderPath,
    VideoModelKind Kind = VideoModelKind.Wan22Ti2v5B, string? HighNoisePath = null, string? LoraFolder = null, string? CheckpointPath = null)
{
    /// <summary>
    /// DOG.ai's file with a checkpoint's sound parts (M40), beside its copy; null for every other kind. Needed only for
    /// a clip with sound (<c>LtxCheckpointLibrary.EnsureSoundAsync</c>).
    /// </summary>
    public string? SoundPath => VideoKinds.Of(Kind) is { FromCheckpoint: true } ? LtxCheckpoints.SoundFileOf(DiffusionPath) : null;

    /// <summary>The model's paths with what each is called in a sentence: four for the 5B, as ever.</summary>
    public IReadOnlyList<(string Path, string Name)> Files => VideoKinds.Of(Kind) switch
    {
        null =>
        [
            (DiffusionPath, "video model"),
            (VaePath, "video model’s decoder"),
            (TextEncoderPath, "text encoder"),
            (FastDecoderPath, "fast decoder"),
        ],
        { FromCheckpoint: true } =>
        [
            (CheckpointPath ?? "", "checkpoint"),
            (TextEncoderPath, "text encoder"),
        ],
        _ =>
        [
            (DiffusionPath, "low-noise video model"),
            (HighNoisePath ?? "", "high-noise video model"),
            (TextEncoderPath, "text encoder"),
            (FastDecoderPath, "fast decoder"),
        ],
    };

    /// <summary>
    /// What stops the model from being used, in plain words, or null: a file of another format (never opened) or one
    /// that is not there. Asked before the card is cleared, so a missing file does not cost the chat model its place.
    /// For a checkpoint kind also DOG.ai's copy of the checkpoint: made, and made from the checkpoint as it is now.
    /// </summary>
    public string? Problem()
    {
        var checkpointKind = VideoKinds.Of(Kind) is { FromCheckpoint: true };
        foreach (var (path, name) in Files)
        {
            if (!IsOpenable(path))
                return $"The {name} must be a .safetensors or .gguf file. Other formats can carry program code, so DOG.ai doesn’t open them.";
            // A checkpoint's name is the owner's: it is said by the screen that lists it, never in a sentence that may reach the log.
            if (!File.Exists(path)) return checkpointKind && name == "checkpoint" ? LtxCheckpoints.Gone : $"The {name} file wasn’t found: {path}";
        }
        return checkpointKind ? LtxCheckpoints.CopyProblem(this) : null;
    }

    /// <summary>True for a file the engine may be given: the two formats that cannot carry program code.</summary>
    public static bool IsOpenable(string path) =>
        path.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Everything one clip request says, beside <see cref="ImageRequest"/> and sharing nothing with it: a video model reads
/// a sentence, not tags, and none of a picture's settings mean anything to it. The numbers are the ones the M20 trial
/// chose by looking at clips (docs/PLAN.md): 121 frames at 24 a second (five seconds, what the model was made for),
/// 20 steps, Euler, guidance 5, flow shift 5, file-size setting 70.
/// </summary>
/// <param name="Prompt">The sentence: what the clip shows and what moves.</param>
/// <param name="Seed">Same seed and settings give the same clip. Below zero: DOG.ai picks one and reports it in <see cref="VideoResult.Seed"/>.</param>
/// <param name="Decoder">Carried apart from the size, so Better's size can be made with the fast decoder.</param>
/// <param name="StartFrame">
/// The picture that becomes the first frame, as checked bytes (<see cref="VideoStartFrame.Problem"/>): a WebP DOG.ai
/// drew or the JPEG the page made. Never a path or an address. Null for a clip from the sentence alone.
/// </param>
/// <param name="Frames">Always one more than a multiple of four (the engine makes 117 of 120).</param>
/// <param name="Compression">The WebM's file-size setting, 0 to 100. At 70 a clip is half the size of 90 and looks the same.</param>
/// <param name="Preview">Send the newest frame through <see cref="VideoProgress.Preview"/> while the clip is drawn.</param>
/// <param name="Faster">
/// The owner's choice "Faster" (M21; off unless chosen): the engine's sage attention, a start switch, together with
/// its block cache, asked for in the request (<see cref="FasterCacheMode"/>, <see cref="FasterCacheOption"/>). About a
/// third faster at Quick and a quarter at Better, the same clip to the eye, but not the same frames: so it is part of
/// the request and kept with the clip. Without it a clip is started and asked for exactly as in M20.
/// </param>
/// <param name="Kind">
/// Which model makes the clip (M37; last with <paramref name="HighNoiseSteps"/> and <paramref name="Loras"/>, each with
/// a default, so a 5B request is the record it was). A kind's own request is <see cref="VideoKind.Request"/>.
/// </param>
/// <param name="HighNoiseSteps">A two-expert kind's steps on its high-noise expert, done before <paramref name="Steps"/>; 0 for the 5B.</param>
/// <param name="Loras">The LoRA files applied, in order, each by its path inside the video LoRA folder; null for none.</param>
/// <param name="Checkpoint">
/// A checkpoint kind's checkpoint (M38 step 5: LTX-2.3), by its path inside <c>&lt;models&gt;\video\checkpoints</c>, never
/// a full path; null for every other kind. Never sent to the engine (it is given DOG.ai's copy, named by a hash): it
/// says which files the clip is made with, kept with the clip (<see cref="Clip.Model"/>), and which clips join.
/// </param>
/// <param name="Sound">
/// Make the clip with its sound (M40; LTX-2.3 only, <c>VideoKind.HasSound</c>). Off, the request and the start
/// list are what they were before M40, byte for byte; on, the engine is asked with a script and gives the same silent
/// picture and the sound beside it.
/// </param>
/// <param name="Lead">
/// Only with <paramref name="Sound"/>: the last second of the clip this one goes on from, picture and sound. The clip
/// then goes on from it and not from <paramref name="StartFrame"/>, which is only shown.
/// </param>
/// <param name="Piece">
/// Only with <paramref name="Sound"/>: which piece of a video made in pieces this is. Never sent; the memory asked for is
/// the later, longer pieces', so a video that can't be finished is refused before it is begun, and by its whole length.
/// </param>
public sealed record VideoRequest(
    string Prompt,
    int Width = 960,
    int Height = 640,
    long Seed = -1,
    VideoDecoder Decoder = VideoDecoder.Fast,
    byte[]? StartFrame = null,
    string NegativePrompt = VideoRequest.FixedNegative,
    int Frames = VideoRequest.FiveSeconds,
    int Fps = 24,
    int Steps = 20,
    string Sampler = "euler",
    double Guidance = 5,
    double FlowShift = 5,
    int Compression = 70,
    bool Preview = false,
    int PreviewEvery = 4,
    bool Faster = false,
    VideoModelKind Kind = VideoModelKind.Wan22Ti2v5B,
    int HighNoiseSteps = 0,
    IReadOnlyList<VideoLora>? Loras = null,
    string? Checkpoint = null,
    bool Sound = false,
    VideoLead? Lead = null,
    VideoPiece? Piece = null)
{
    /// <summary>
    /// The frames the engine is asked for: <see cref="Frames"/>, and for a clip that goes on from a second of another
    /// (<see cref="Lead"/>) the 24 that second has before the frame the two share. They are cut off again.
    /// </summary>
    public int EngineFrames => Lead is null ? Frames : Frames + SoundData.LeadFrames - 1;

    /// <summary>The frames the clip's memory is judged by: the engine's, or those of the piece that goes on from it.</summary>
    public int MemoryFrames => Lead is null && !(Sound && Piece is { Of: > 1 }) ? Frames : Frames + SoundData.LeadFrames - 1;

    /// <summary>121 frames at 24 a second. The most a model makes in one go is its own (<see cref="VideoLengths.MaxFrames"/>, M41).</summary>
    public const int FiveSeconds = 121;

    public const int MinSide = 256;

    /// <summary>The model's own size is 1280 × 704; nothing larger was tried.</summary>
    public const int MaxSide = 1280;

    /// <summary>50 steps looked no better than 30 in the trial.</summary>
    public const int MaxSteps = 50;

    /// <summary>
    /// Sent with every clip; the owner does not type one (the trial: none, an English one and the model's own Chinese
    /// one gave near enough the same clip). It names what a clip should not be, and nothing about style: a drawn first
    /// frame must stay drawn.
    /// </summary>
    public const string FixedNegative =
        "overexposed, static, motionless, blurred details, subtitles, text, watermark, worst quality, low quality, " +
        "jpeg artifacts, ugly, deformed, disfigured, extra fingers, fused fingers, poorly drawn hands, poorly drawn face, " +
        "malformed limbs, extra limbs, cluttered background, walking backwards";

    /// <summary>
    /// The engine's block cache a Faster clip asks for. The M21 trial: with sage attention it computed 13 to 15 of the
    /// 20 steps; "taylorseer" and "cache-dit" gave the same clip frame for frame, "easycache" and "spectrum" were
    /// faster and visibly softer.
    /// </summary>
    public const string FasterCacheMode = "dbcache";

    /// <summary>
    /// The cache's settings: the engine's own (8 blocks always computed, none at the end, threshold 0.08, 8 warm-up
    /// steps), written out so that a later engine with other defaults cannot change a kept clip. A threshold of 0.12
    /// was two to three points faster and a little hazier.
    /// </summary>
    public const string FasterCacheOption = "Fn=8,Bn=0,threshold=0.08,warmup=8";

    /// <summary>
    /// The clip the owner asks for: the size is DOG.ai's own picture size for the shape (Quick = Small, Better =
    /// Normal), so a picture drawn in DOG.ai becomes a first frame without being cut; Quick takes the fast decoder,
    /// Better the model's own.
    /// </summary>
    public static VideoRequest For(string sentence, VideoQuality quality, PictureShape shape, long seed = -1, byte[]? startFrame = null, bool faster = false)
    {
        var (width, height) = SizeOf(quality, shape);
        return new VideoRequest(sentence.Trim(), width, height, seed, DecoderOf(quality), startFrame) { Faster = faster };
    }

    public static (int Width, int Height) SizeOf(VideoQuality quality, PictureShape shape) =>
        PictureLevels.Size(shape, quality == VideoQuality.Quick ? PictureSize.Small : PictureSize.Normal);

    public static VideoDecoder DecoderOf(VideoQuality quality) => quality == VideoQuality.Quick ? VideoDecoder.Fast : VideoDecoder.Own;

    /// <summary>The quality and shape whose size this clip has, or null for a size neither has.</summary>
    public (VideoQuality Quality, PictureShape Shape)? Level =>
        PictureLevels.Of(Width, Height) is { } found
            ? (found.Size == PictureSize.Small ? VideoQuality.Quick : VideoQuality.Better, found.Shape)
            : null;

    /// <summary>How long the clip plays, in seconds.</summary>
    public double Seconds => Fps > 0 ? Frames / (double)Fps : 0;

    /// <summary>What is wrong with the request in plain words, or nothing. Checked before anything reaches the engine.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(Prompt)) problems.Add("Say in a sentence what the video should show.");
        var sized = true;
        foreach (var (side, name) in new[] { (Width, "width"), (Height, "height") })
        {
            if (side is < MinSide or > MaxSide)
            {
                problems.Add($"The {name} must be between {MinSide} and {MaxSide} pixels.");
                sized = false;
            }
            // The engine rounds any other size up, and the clip would not be the size asked for.
            else if (side % 32 != 0)
            {
                problems.Add($"The {name} must be a multiple of 32 pixels.");
                sized = false;
            }
        }
        var most = VideoLengths.MaxFrames(Kind);
        if (Frames < 5 || Frames > most) problems.Add($"A video has between 5 and {most} frames.");
        else if (Frames % 4 != 1) problems.Add("The number of frames must be one more than a multiple of four.");
        if (Fps is < 1 or > 60) problems.Add("Frames a second must be between 1 and 60.");
        if (Steps is < 1 or > MaxSteps) problems.Add($"Steps must be between 1 and {MaxSteps}.");
        if (Guidance is < 0 or > 30 || double.IsNaN(Guidance)) problems.Add("Guidance must be between 0 and 30.");
        // A kind that is sent no flow shift (M38: LTX-2.3) carries 0, and says so itself if it carries another.
        if (VideoKinds.Of(Kind) is not { NoFlowShift: true } && (FlowShift is <= 0 or > 30 || double.IsNaN(FlowShift))) problems.Add("Flow shift must be above 0 and at most 30.");
        if (Compression is < 0 or > 100) problems.Add("The file-size setting must be between 0 and 100.");
        if (PreviewEvery < 1) problems.Add("Previews must come every step or less often.");
        if (string.IsNullOrWhiteSpace(Sampler)) problems.Add("No sampler is chosen.");
        if (StartFrame is not null && sized && VideoStartFrame.Problem(StartFrame, Width, Height) is { } frame) problems.Add(frame);
        // What only a kind has, and what a kind refuses (M37): asked last, so a 5B request's problems are what they were.
        if (VideoKinds.Of(Kind) is { } kind) problems.AddRange(kind.Problems(this));
        else if (!Enum.IsDefined(Kind)) problems.Add("The video model isn’t one DOG.ai knows.");
        else if (HighNoiseSteps != 0) problems.Add(VideoKind.OneModelSteps);
        // A checkpoint is named only by a kind that runs one, and only inside its folder (M38 step 5).
        if (Checkpoint is not null && VideoKinds.Of(Kind) is not { FromCheckpoint: true }) problems.Add(VideoKind.NoCheckpoint);
        problems.AddRange(VideoLoras.Problems(Loras, Kind));
        // Sound (M40): asked last, and only of a request that has any of it.
        if (Sound && VideoKinds.Of(Kind) is not { HasSound: true }) problems.Add($"{VideoKinds.TitleOf(Kind)} makes clips without sound.");
        if (Lead is not null)
        {
            if (!Sound) problems.Add("Only a clip with sound goes on from another’s last second.");
            if (sized && Lead.Problem(Width, Height) is { } lead) problems.Add(lead);
            if (Frames <= most && EngineFrames > most) problems.Add($"A clip that goes on from another’s last second can be at most {VideoLengths.PlayedSeconds(most - SoundData.LeadFrames + 1, Fps):0} seconds long.");
        }
        return problems;
    }
}

/// <summary>
/// The picture a clip starts from. It travels inside the request as bytes, so it is checked here first: only a WebP
/// (what DOG.ai draws) or a JPEG (what the page makes from a file, M17's path) with nothing in it but the picture, and
/// only in the clip's own shape. The engine cuts a picture of another shape from the middle (a tall portrait put into
/// a wide clip lost its head), so that is never left to it: the page cuts first.
/// </summary>
public static class VideoStartFrame
{
    public const int MinSide = 64;
    public const int MaxSide = 4096;
    public const int MaxBytes = 16 * 1024 * 1024;

    /// <summary>
    /// How far the picture's shape may be from the clip's. DOG.ai's own sizes of one shape differ by up to 4.7%
    /// (960 × 1472 against 832 × 1216), which costs a sliver at two edges; a tall picture for a wide clip is far outside.
    /// </summary>
    public const double ShapeTolerance = 0.05;

    /// <summary>The picture's size by its own structure, or null when it is neither a WebP nor a JPEG.</summary>
    public static (int Width, int Height)? SizeOf(byte[] frame) =>
        WebpInfo.Read(frame) is { } webp ? (webp.Width, webp.Height)
        : JpegInfo.Read(frame) is { } jpeg ? (jpeg.Width, jpeg.Height)
        : null;

    /// <summary>True when a picture of this size has the clip's shape, near enough that nothing that matters is cut.</summary>
    public static bool SameShape(int frameWidth, int frameHeight, int width, int height)
    {
        if (frameWidth <= 0 || frameHeight <= 0 || width <= 0 || height <= 0) return false;
        double a = (double)frameWidth * height, b = (double)frameHeight * width;
        return Math.Abs(a - b) <= ShapeTolerance * Math.Max(a, b);
    }

    /// <summary>What stops these bytes from being the first frame of a clip of this size, in plain words, or null.</summary>
    public static string? Problem(byte[]? frame, int width, int height)
    {
        if (frame is null || frame.Length == 0) return "The first frame is empty.";
        if (frame.Length > MaxBytes) return "The first frame is too large a file.";
        int w, h;
        if (WebpInfo.Read(frame) is { } webp)
        {
            // Where a program could have written a prompt; DOG.ai's own pictures never have one.
            if (webp.HasMetadata) return "The first frame carries extra information besides the picture.";
            (w, h) = (webp.Width, webp.Height);
        }
        else if (JpegInfo.Read(frame) is { } jpeg)
        {
            if (jpeg.HasExtras || jpeg.HasProfile) return "The first frame carries extra information besides the picture.";
            (w, h) = (jpeg.Width, jpeg.Height);
        }
        else
        {
            return "The first frame must be a picture DOG.ai drew or one the page made from a file.";
        }
        if (Math.Min(w, h) < MinSide || Math.Max(w, h) > MaxSide) return $"The first frame must be between {MinSide} and {MaxSide} pixels a side.";
        if (!SameShape(w, h, width, height)) return "The first frame isn’t the shape of the video. Cut it to the video’s shape first.";
        return null;
    }
}

/// <summary>Where a clip is: the stage, and the step within it when the engine counts steps.</summary>
/// <param name="Stage">
/// <see cref="VideoStages"/>: the engine's own names while it works, DOG.ai's while the clip waits. Only "sampling"
/// counts steps; decoding and encoding report none.
/// </param>
/// <param name="Preview">The newest frame as a PNG, when previews were asked for and a new one arrived.</param>
/// <param name="Pass">Which of the engine's passes a report is about, when it says so: 0 while it reads the first frame and the sentence, then one a model (two with two experts).</param>
public sealed record VideoProgress(string Stage, int? Step = null, int? TotalSteps = null, byte[]? Preview = null, int? Pass = null);

/// <summary>The stage names a clip reports.</summary>
public static class VideoStages
{
    /// <summary>Waiting for a picture, a loading chat model, or a reply being written.</summary>
    public const string Waiting = CardCoordinator.Waiting;

    /// <summary>The chat model, the picture model and the other things on the card are being taken off it.</summary>
    public const string MakingRoom = CardCoordinator.MakingRoom;

    /// <summary>The video program is starting (about a second).</summary>
    public const string Starting = "starting";

    // The engine's own, in the order they come.
    public const string Preparing = "preparing";

    /// <summary>DOG.ai is making the sound file of a checkpoint whose copy is from before M40: once, a few seconds.</summary>
    public const string SoundFile = "sound_file";

    /// <summary>Between two pieces of a video DOG.ai makes in pieces (M41): the last frame of the one before is read in the page.</summary>
    public const string NextPiece = "next_piece";

    /// <summary>The same for a video with sound (M40), whose pieces go on from a whole second.</summary>
    public const string NextPieceWithSound = "next_piece_sound";

    /// <summary>Reading the first frame (only with one).</summary>
    public const string ReadingFrame = "vae_encode";

    /// <summary>Reading the sentence. The model's files are read here too: seconds, or half a minute after something else large was read.</summary>
    public const string ReadingSentence = "conditioning";
    public const string Drawing = "sampling";
    public const string Decoding = "vae_decode";
    public const string Encoding = "encoding";
}

/// <summary>A finished clip: a WebM that passed <see cref="VideoClips.Problem"/>, with what its own structure says.</summary>
/// <param name="Seed">The seed it was made from (the one asked for, or the one DOG.ai picked).</param>
/// <param name="Sound">The sound of a clip made with it (M40), which passed <see cref="ClipSound.Problem"/>; the WebM itself is always silent.</param>
/// <param name="SoundEnd">The model's sound data for the clip's last second (<see cref="Video.SoundData.Lead"/>): what another clip needs to go on from this one's sound.</param>
public sealed record VideoResult(byte[] Webm, int Width, int Height, int Frames, int Fps, long Seed, ClipSound? Sound = null, byte[]? SoundEnd = null);

/// <summary>A video engine problem, said in plain words.</summary>
public sealed class VideoEngineException(string message) : Exception(message);

/// <summary>
/// The video engine as the rest of DOG.ai sees it. The real one is <c>VideoServer</c> (DogAI.Engine), the picture
/// engine's program started with a video model; tests use a fake. The app hands out <see cref="CardCoordinator"/> under
/// this interface: a clip takes the whole graphics card, so nothing may make one without it.
/// </summary>
public interface IVideoEngine
{
    /// <summary>True from the moment a clip is asked for until it is finished, cancelled or has failed.</summary>
    bool IsBusy { get; }

    /// <summary>True while the video program is running. It runs only while a clip is made.</summary>
    bool IsRunning { get; }

    event Action? Changed;

    /// <summary>
    /// Makes the clip <paramref name="request"/> describes with <paramref name="model"/>. The program is started for
    /// the clip and ended when the clip has been collected, so nothing is left on the card. Cancelling
    /// <paramref name="ct"/> ends the program within a few seconds and throws <see cref="OperationCanceledException"/>.
    /// </summary>
    /// <exception cref="VideoEngineException">A file is missing, the engine is missing or failed, the card has too little room, or the clip was not a clean WebM.</exception>
    Task<VideoResult> MakeAsync(VideoModel model, VideoRequest request, IProgress<VideoProgress>? progress = null, CancellationToken ct = default);

    /// <summary>
    /// The same, told how much graphics memory is free now, measured by whoever cleared the card for the clip (the
    /// card coordinator). The video program is started with a plan made from it (<see cref="VideoMemory.EnginePlan(long?, VideoRequest)"/>):
    /// the engine does not see what other programs hold. An engine that has no use for it makes the clip as ever.
    /// </summary>
    /// <param name="cardFreeBytes">Free graphics memory after the card was cleared, or null when it could not be measured.</param>
    Task<VideoResult> MakeAsync(VideoModel model, VideoRequest request, long? cardFreeBytes, IProgress<VideoProgress>? progress, CancellationToken ct) =>
        MakeAsync(model, request, progress, ct);

    /// <summary>
    /// The same, told the PC's free RAM as well (M24): with too little of it for the model, a clip on a partly used
    /// card gets another plan (<see cref="VideoMemory.PlanCapFromDisk"/>).
    /// </summary>
    /// <param name="freeRamBytes">The PC's free memory after the card was cleared, or null when it was not measured.</param>
    Task<VideoResult> MakeAsync(VideoModel model, VideoRequest request, long? cardFreeBytes, long? freeRamBytes, IProgress<VideoProgress>? progress, CancellationToken ct) =>
        MakeAsync(model, request, cardFreeBytes, progress, ct);

    /// <summary>
    /// Makes what the clip needs on the disk first, before anything leaves the card for it: for a clip with sound the
    /// sound file of its checkpoint, when there is none yet (M40; seconds, once). Nothing for any other clip.
    /// </summary>
    /// <exception cref="VideoEngineException">It could not be made; the message says why, in words.</exception>
    Task PrepareAsync(VideoModel model, VideoRequest request, IProgress<VideoProgress>? progress, CancellationToken ct) => Task.CompletedTask;

    /// <summary>Ends the video program if it is running (a clip being made fails).</summary>
    Task StopAsync();
}
