using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Core.Video;

/// <summary>
/// How long a clip is expected to take, in seconds, part by part. The numbers are the M20 trial's (docs/PLAN.md,
/// "Trial results"), and the M21 trial's for the choice "Faster": an RTX 4090 with the card cleared. Only drawing counts steps; the page runs its bar on
/// <see cref="Decoding"/> and <see cref="Encoding"/> for the two parts the engine reports no count for.
/// </summary>
/// <param name="Start">Starting the program and reading the model's files and the sentence.</param>
/// <param name="Drawing">Every step together.</param>
public sealed record VideoEstimate(double Start, double Drawing, double Decoding, double Encoding)
{
    public double Total => Start + Drawing + Decoding + Encoding;

    /// <summary>
    /// For a video made in pieces (<see cref="InPieces"/>, M41): each piece's own estimate, in order; the numbers of this
    /// record are then their sums. Null for a clip made in one go.
    /// </summary>
    public IReadOnlyList<VideoEstimate>? Pieces { get; init; }

    /// <summary>
    /// The whole video's estimate when this is its first piece's: the later pieces start from a first frame, with the
    /// model's files still in Windows' memory. One piece is this estimate as it is. Reading the last frame and joining
    /// take about a second together and are not counted.
    /// </summary>
    /// <param name="first">The first piece's request.</param>
    /// <param name="laterWarm">
    /// Windows keeps the files while a piece is made (<see cref="VideoMemory.FilesStay"/>), so the next piece finds them.
    /// Not on a PC with too little RAM free: the 14B's four-second pieces then took 111 s each where they take 70
    /// (M41 step 3, with 22 GB free), and DOG.ai counts them as read from the disk again.
    /// </param>
    public VideoEstimate InPieces(VideoRequest first, int pieces, bool laterWarm = true)
    {
        if (pieces <= 1) return this;
        // With sound (M40) a later piece goes on from a second, so it has a second more to draw.
        var next = first.Sound ? first with { StartFrame = null, Lead = new VideoLead([], []) } : first with { StartFrame = first.StartFrame ?? [] };
        var later = For(next, warm: laterWarm);
        var each = new List<VideoEstimate> { this };
        for (var i = 1; i < pieces; i++) each.Add(later);
        return new VideoEstimate(each.Sum(e => e.Start), each.Sum(e => e.Drawing), each.Sum(e => e.Decoding), each.Sum(e => e.Encoding)) { Pieces = each };
    }

    /// <summary>
    /// Megapixels against the seconds one step took for a clip of 121 frames. Quick's and Better's are the pinned
    /// engine's, in the app (M41 step 3: 107 s for Quick's 20 steps, 225 for Better's), the others the M20 trial's.
    /// </summary>
    private static readonly (double Megapixels, double Seconds)[] PerStep = [(0.40, 2.98), (0.61, 5.35), (0.90, 9.5), (1.01, 11.25)];

    /// <summary>
    /// How a step grows with the frames, by megapixels: the share of a 121-frame step is (pictures ÷ 31) to this power.
    /// In the app on the pinned engine (M41 step 3): at Quick's size 49, 73 and 97 frames took 0.37, 0.56 and 0.77 of
    /// a 121-frame step; at Better's 49 and 97 frames 0.30 and 0.74.
    /// </summary>
    private static readonly (double Megapixels, double Power)[] LengthPower = [(0.6144, 1.17), (1.0117, 1.37)];

    /// <summary>
    /// The model's own decoder for a clip of 121 frames, and as much less for fewer. On the pinned engine (M41 step 3)
    /// Better's took 55 s for 49 frames, 101 for 97 and 129 for 121; the others are the M20 trial's, scaled alike.
    /// </summary>
    private static readonly (double Megapixels, double Seconds)[] OwnDecoder = [(0.40, 26), (0.61, 40), (0.90, 120), (1.01, 129)];

    private static readonly (double Megapixels, double Seconds)[] Encoder = [(0.40, 4), (0.61, 8.5), (0.90, 11), (1.01, 12.5)];

    /// <summary>
    /// What is left of the drawing time with the choice "Faster" (<see cref="VideoRequest.Faster"/>) for a clip of 121
    /// frames, by megapixels. On the pinned engine (M41 step 3, in the app): 0.76 at Quick's size (960 × 640) and 0.71
    /// at Better's (1216 × 832). The M21 trial's engine skipped more (0.62 and 0.53); the pinned one ignores two of the
    /// cache's settings ("condition-level caching does not support front/back block counts") and its first eight steps
    /// are always drawn. Smaller sizes were not tried and are taken a little worse than Quick. It is a share of the plain
    /// table and not a table of its own, so the two can never drift apart. Start, decoding and encoding are untouched.
    /// </summary>
    private static readonly (double Megapixels, double Share)[] FasterDrawing = [(0.40, 0.78), (0.6144, 0.76), (1.0117, 0.71)];

    /// <summary>
    /// What a shorter clip keeps more of with Faster, for each picture fewer than 31 (four frames each), by megapixels:
    /// at Quick's size 2, 3 and 4 seconds kept 0.87, 0.82 and 0.79; at Better's 3 seconds 0.73.
    /// </summary>
    private static readonly (double Megapixels, double PerPicture)[] FasterShorter = [(0.6144, 0.11 / 18), (1.0117, 0.03 / 18)];

    /// <summary>The share of the plain drawing time a Faster clip of this size takes at 121 frames: between the sizes tried on a straight line, beyond them the nearest.</summary>
    public static double FasterShare(double megapixels) =>
        Math.Clamp(At(FasterDrawing, megapixels), FasterDrawing[^1].Share, FasterDrawing[0].Share);

    /// <summary>The same for a clip of this many frames: a shorter one gains less (M41 step 3).</summary>
    public static double FasterShare(double megapixels, int frames)
    {
        var fewer = Math.Max(0, 31 - ((frames - 1) / 4 + 1));
        var each = Math.Clamp(At(FasterShorter, megapixels), FasterShorter[^1].PerPicture, FasterShorter[0].PerPicture);
        return Math.Min(1, FasterShare(megapixels) + fewer * each);
    }

    /// <summary>The fast decoder took one to two seconds at every size tried.</summary>
    private const double FastDecoder = 2;

    /// <summary>
    /// The program was just started for this clip and Windows still has the model's files in its cache (a clip was
    /// made a moment ago): 6 seconds in the trial.
    /// </summary>
    public const double WarmStart = 6;

    /// <summary>
    /// After anything else large was read (a chat model, a picture checkpoint) the files are read from the disk again:
    /// the text encoder took 12 seconds and the model 20.
    /// </summary>
    public const double ColdStart = 35;

    /// <summary>A start frame is read in half a second.</summary>
    private const double StartFrame = 0.5;

    /// <summary>How long after a clip Windows is taken to still hold the model's files.</summary>
    public static readonly TimeSpan WarmFor = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The files a clip reads at its start, in bytes: the model and the text encoder (15 GB), and for the model's own
    /// decoder that too (16.3 GB). Windows keeps them in its file cache after a clip only while it has the room.
    /// </summary>
    public static long FilesBytes(VideoRequest request) => VideoKinds.Of(request.Kind) is { } kind
        ? kind.Files.Sum(f => f.Bytes) + kind.CheckpointBytes
        : VideoDownloads.For(VideoFileRole.Model).Bytes + VideoDownloads.For(VideoFileRole.TextEncoder).Bytes
        + VideoDownloads.For(VideoFileRole.FastDecoder).Bytes
        + (request.Decoder == VideoDecoder.Own ? VideoDownloads.For(VideoFileRole.Vae).Bytes : 0);

    /// <summary>
    /// Whether the next clip starts warm, with the model's files still in Windows' file cache (M24: the estimate
    /// knows about RAM). A clip was finished within <see cref="WarmFor"/>; Windows could keep the files while that
    /// clip was made (<paramref name="filesStayed"/>); and the PC's free memory, which counts the cache, can still
    /// hold them beside what was read into memory since. The M24 trial: on 64 GB a clip started warm whatever ran in
    /// between (the first step 8 to 13 s), on 32 GB only right after a clip made on the whole card (24 to 34 s after
    /// anything else), on 16 GB never. Without a RAM figure it is the rule from before: warm when nothing large is
    /// in memory.
    /// </summary>
    /// <param name="request">The clip to be made: its decoder says which files it reads.</param>
    /// <param name="filesStayed">What the clip before left behind (<see cref="VideoMemory.FilesStay"/>, asked when it started).</param>
    /// <param name="freeRamBytes">The PC's free memory now, its file cache included, or null when it was not measured.</param>
    /// <param name="largeBytesInMemory">What DOG.ai read since and still holds: the chat model and the picture model, by the graphics memory of each.</param>
    public static bool IsWarm(DateTime? lastMadeAtUtc, DateTime nowUtc, VideoRequest request, bool filesStayed, long? freeRamBytes, long largeBytesInMemory) =>
        filesStayed && lastMadeAtUtc is { } last && nowUtc - last >= TimeSpan.Zero && nowUtc - last <= WarmFor
        && (freeRamBytes is { } ram ? ram >= FilesBytes(request) + Math.Max(0, largeBytesInMemory) : largeBytesInMemory <= 0);

    /// <summary>
    /// What a step takes longer when the PC has too little free RAM for the model and the engine reads it from the
    /// disk (<see cref="VideoModelPlace.Disk"/>, by the plan of <see cref="VideoMemory.PlanCapFromDisk"/>): 2.3 to
    /// 4.9 seconds in the four clips measured with RAM locked to leave 16 GB (M24: 180 to 243 seconds a clip, the
    /// engine alone; 190 in the app, where a clip with the RAM for it takes 126 to 146), from an SSD. A slower disk
    /// takes longer.
    /// </summary>
    public const double FromDiskPerStep = 3;

    /// <summary>
    /// What a step takes longer when the model waits in the PC's own memory and is brought to the card piece by piece
    /// (<see cref="VideoModelPlace.Ram"/>), whatever the clip's length: 0.8 seconds on the pinned engine, in the app
    /// with 8.3 GB of the card free (M41 step 3: 66 and 67 seconds for a clip of 2 seconds, 111 and 112 for 4, 140
    /// twice for 5, where the model on the card takes 48, 96 and 122).
    /// </summary>
    public const double FromRamPerStep = 0.8;

    /// <param name="warm">True when a clip was made a moment ago and Windows still has the files (<see cref="IsWarm"/>).</param>
    /// <param name="fromDisk">The model is read from the disk at every step (too little free RAM): never warm, and every step longer.</param>
    public static VideoEstimate For(VideoRequest request, bool warm = false, bool fromDisk = false) =>
        For(request, warm ? 1.0 : 0.0, fromDisk ? VideoModelPlace.Disk : VideoModelPlace.WholeCard);

    /// <param name="held">How much of the model's files Windows still holds, 0 to 1 (M41 step 3: asked of the files themselves); the rest is read from the disk at the start.</param>
    /// <param name="place">Where the model waits between its steps (the 5B; <see cref="VideoMemory.Place"/>): read from the disk at every step it is never warm.</param>
    public static VideoEstimate For(VideoRequest request, double held, VideoModelPlace place = VideoModelPlace.WholeCard)
    {
        held = Math.Clamp(held, 0, 1);
        // A kind has its own few numbers (M37): one size class, one level, two experts that take turns.
        if (VideoKinds.Of(request.Kind) is { } kind) return ForKind(kind, request, held);
        if (place is VideoModelPlace.Disk or VideoModelPlace.Ram)
        {
            var disk = place == VideoModelPlace.Disk;
            var plain = For(request, disk ? 0.0 : held);
            // A Faster clip skips steps inside, and a skipped step brings nothing to the card.
            var computed = request.Steps * (request.Faster ? FasterShare(request.Width * (double)request.Height / 1_000_000.0, request.Frames) : 1);
            return plain with { Drawing = plain.Drawing + computed * (disk ? FromDiskPerStep : FromRamPerStep) };
        }
        var megapixels = request.Width * (double)request.Height / 1_000_000.0;
        // The model works on one picture for every four frames, and a step grows faster than their number (LengthPower).
        var pictures = (request.Frames - 1) / 4 + 1;
        var length = Math.Pow(pictures / 31.0, Math.Clamp(At(LengthPower, megapixels), LengthPower[0].Power, LengthPower[^1].Power));
        var frames = request.Frames / (double)VideoRequest.FiveSeconds;
        return new VideoEstimate(
            ColdStart + (WarmStart - ColdStart) * held + (request.StartFrame is null ? 0 : StartFrame),
            // With Faster the engine still reports every step (it skips 5 to 7 of 20 inside), so the bar counts as ever.
            request.Steps * At(PerStep, megapixels) * length * (request.Faster ? FasterShare(megapixels, request.Frames) : 1),
            request.Decoder == VideoDecoder.Fast ? FastDecoder : At(OwnDecoder, megapixels) * frames,
            At(Encoder, megapixels) * frames);
    }

    /// <summary>
    /// A kind's clip (M37): each expert is brought in and draws its steps in turn, so "drawing" is both experts'
    /// time, longer with a LoRA (applied at run time on these files). What Windows no longer holds of the files is
    /// read from the disk at the start.
    /// </summary>
    private static VideoEstimate ForKind(VideoKind kind, VideoRequest request, double held)
    {
        var t = kind.Times;
        // Every entry of the request's LoRA list is one file applied to one expert (to the one model of LTX-2.3).
        var applied = VideoLoras.Entries(request.Loras, request.Kind).Count();
        // Shorter and longer clips (M41): everything after the start goes with the frames, but for a share of the
        // drawing. At five seconds both are 1 and the numbers are the measured ones.
        var length = (request.EngineFrames - 1) / (double)(kind.Frames - 1);
        var drawn = t.FixedDrawing + (1 - t.FixedDrawing) * length;
        // What is read from the disk: the text encoder before anything is drawn, the model while it draws, so that one
        // counts only as far as reading is slower than drawing.
        var start = t.Start + t.FromDisk * (1 - held);
        var reading = Math.Max(0, t.ModelFromDisk - t.EachExpert * drawn) * (1 - held);
        if (kind.TwoExperts)
            return new VideoEstimate(start + t.FirstFrame, (2 * t.EachExpert + applied * t.EachLora) * drawn + 2 * reading, t.Decoding * length, t.Encoding * length);
        // A one-model kind (M38) draws once. A first frame costs it in every step, not before them (LTX-2.3 on the
        // pinned engine: 3.0 s a step from words alone, 9.7 s a step from a first frame), so its time is drawing's.
        var frame = request.StartFrame is not null || request.Lead is not null ? t.FirstFrame : 0;
        return new VideoEstimate(start, (t.EachExpert + frame + applied * t.EachLora) * drawn + reading, (t.Decoding + (request.Sound ? t.Sound : 0)) * length, t.Encoding * length);
    }

    /// <summary>"about 2 minutes", "about 3½ minutes", "about 40 seconds": the whole clip, for the line beside Draw.</summary>
    public string Words()
    {
        var seconds = Total;
        if (seconds < 50) return $"about {Math.Max(10, Math.Round(seconds / 10) * 10):0} seconds";
        var halves = (int)Math.Round(seconds / 30);
        var minutes = halves / 2;
        if (halves % 2 == 1) return minutes == 0 ? "about half a minute" : $"about {minutes}½ minutes";
        return minutes == 1 ? "about a minute" : $"about {minutes} minutes";
    }

    /// <summary>The table's value at a size: on a straight line between the two nearest sizes measured, and beyond its ends on the nearest line.</summary>
    private static double At((double X, double Y)[] table, double x)
    {
        var i = 1;
        while (i < table.Length - 1 && x > table[i].X) i++;
        var (a, b) = (table[i - 1], table[i]);
        return Math.Max(0, a.Y + (x - a.X) * (b.Y - a.Y) / (b.X - a.X));
    }
}

/// <summary>
/// Where the video engine keeps the model itself while a clip is made (M24). The engine decides it when it starts,
/// from the card budget DOG.ai gives it (<see cref="VideoMemory.EnginePlan(long?, VideoRequest)"/>) and the free RAM
/// it finds; DOG.ai works the same answer out beforehand (<see cref="VideoMemory.Place"/>), so it can say what the
/// clip will cost. Read from the engine's own "auto-fit plan" lines at every RAM size of the M24 trial.
/// </summary>
public enum VideoModelPlace
{
    /// <summary>Nothing else is on the card: everything goes onto it, as in every clip of M20.</summary>
    WholeCard,

    /// <summary>Part of the card is in use and the plan is large enough: the model on the card, the text encoder in RAM.</summary>
    Card,

    /// <summary>A smaller plan: the model in the PC's own memory, brought to the card piece by piece at every step.</summary>
    Ram,

    /// <summary>Too little room on the card and too little free RAM for the model: the engine reads it from the disk, up to twice as slow by the plan DOG.ai then gives.</summary>
    Disk,
}

/// <summary>
/// How much graphics memory a clip needs. A clip takes the whole card: the chat model is set aside and everything else
/// let go before it starts, so this is not weighed against them, only against what the cleared card has.
/// </summary>
public static class VideoMemory
{
    private const long Gb = 1L << 30;

    /// <summary>Above this many pixels a clip counts as Better's size (Quick is 0.61 million, Better 1.01 million).</summary>
    public const int LargeAbovePixels = 800_000;

    /// <summary>
    /// The peak for one clip with the margin in it: 15 GB at Quick's size, 16 GB at Better's (measured 13.8 and
    /// 15.0 GB with the program started with <c>--max-vram -3</c>; with more room the engine uses it and gives way by
    /// itself). A cleared 24 GB card has about 22.5 GB.
    /// </summary>
    public static long Need(VideoRequest request) =>
        (long)request.Width * request.Height > LargeAbovePixels ? 16 * Gb : 15 * Gb;

    /// <summary>
    /// The least free graphics memory a Quick clip is made with (M21 step 5). On a card that has less than the whole
    /// model needs, the engine is given a plan (<see cref="EnginePlan(long?, VideoRequest)"/>), keeps the model itself
    /// in RAM (<see cref="VideoModelPlace.Ram"/>) and brings it to the card piece by piece. Measured with another
    /// program holding the rest of a 24 GB card. The engine alone: with 14.9, 11.1, 9.1, 7.2 and 6.8 GB free a Quick
    /// clip took 142 to 146 seconds (139 on the whole card), with Faster 107 and 106 at 7.2 and 6.8 GB; the engine
    /// took the plan and 2.7 to 2.8 GB, and the other program's memory was never touched. With 6.2 GB free (a plan of
    /// 3.2) every step ran short of its working memory and the clip took 171 seconds; with Faster at 6.1 GB, and plain
    /// at 5.1 GB, the engine made nothing ("returned no results"). In the app: 2 min 26 s, 2 min 26 s, 2 min 28 s and
    /// 2 min 28 s with 14.9, 11.1, 9.1 and 7.0 GB free (the estimate said 2 min 26 s), Faster 1 min 49 s at 7.0 GB
    /// (1 min 48 s). M24 measured the plans from 4 to 9 again on 64 GB of RAM: <see cref="PlanCap"/>.
    /// </summary>
    public const long QuickPlannedNeed = 7 * Gb;

    // ── Where the engine puts the model, and the plan that keeps it on the card (M24 step 2) ──

    /// <summary>
    /// The plan, in tenths of a gigabyte, that keeps the model itself on the card: 12.4.
    /// <para>
    /// The engine's own rule, read from its "auto-fit plan" lines: with a card budget of 12,608 MiB or more (the
    /// model's 9,536 MiB and working reserves of 2,048 and 1,024) it keeps the model on the card and only the text
    /// encoder in RAM; with less, everything in RAM. In plans of one decimal, 12.3 (12,595 MiB) is under that line
    /// and 12.4 (12,697 MiB) over it. Measured at 11.6, 11.8, 12.0, 12.2 (in RAM) and 12.4 (on the card), for both
    /// decoders.
    /// </para>
    /// <para>
    /// That rule is the engine's of M24. The pinned one (M38) keeps the model on the card when the plan holds it and a
    /// step's working memory, which 12.4 does at every length of a Quick clip (<see cref="OnCardPlanSuits"/>, M41).
    /// </para>
    /// <para>
    /// Until M41 it must not be more either. Given the budget for it, the fast decoder turned a whole clip into frames at once,
    /// beside the model that is still on the card: it asks for 12,806 MiB at Quick's Wide and Tall size, which a
    /// partly used card does not have (a plan of 15 took the card to 23.2 GB and 18 to 30 seconds for that step, M24;
    /// 13.1 in the app once did not end at all, M20 step 6). Under that it works in pieces, in a second or two. So
    /// 12.4 lay between two lines: 89 MiB over the one, 109 MiB under the other. Since M41 a clip by a plan is cut in
    /// pieces of the picture and the second line is gone. A real-engine test (<c>VideoSmokeTests</c>) reads from the
    /// engine's own lines that the model stays, for the day a new engine moves it.
    /// </para>
    /// </summary>
    public const int OnCardPlanTenths = 124;

    /// <summary>
    /// Whether the on-card plan suits this clip. The model's own decoder always works in pieces at Better's size (it
    /// would need 28.8 GB at once), so any clip with it does. With the fast decoder every clip of Quick's Wide or Tall
    /// size, 2 to 5 seconds long.
    /// <para>
    /// Until M41 only five seconds did, because the plan had to stay under what the decoder asks for a whole clip.
    /// Since M41 a clip by a plan is turned into frames in pieces of the picture (<c>SdApi.SpaceTiles</c>), which takes
    /// 0.6 to 1.4 GB whatever the plan, so that line is gone. The other one, read from the pinned engine's own lines
    /// (master-1221-9e2415c, <c>-v</c>; M41 step 3): the model's 9,541 MiB and a step's working memory stay on the card
    /// together, and that memory goes with the length, 1,286 MiB at 49 frames, 1,876 at 73, 2,290 at 97 and 2,837 at
    /// 121. So the plan must be over 10.6, 11.2, 11.6 and 12.1 GB: 12.4 keeps the model on the card at every length.
    /// By the plan of <see cref="PlanCap"/> a step brings the model from RAM again, about a second more each.
    /// </para>
    /// <para>Square stays with the model in RAM, as before: another plan there gives a kept clip other frames.</para>
    /// </summary>
    public static bool OnCardPlanSuits(VideoRequest request) =>
        request.Decoder == VideoDecoder.Own
        || request.Frames <= VideoRequest.FiveSeconds && (long)request.Width * request.Height == FastOnCardPixels;

    /// <summary>960 × 640 and 640 × 960: the size the fast decoder's line was measured at.</summary>
    private const long FastOnCardPixels = 960 * 640;

    /// <summary>
    /// The free graphics memory from which a Quick clip is made by the on-card plan: 14.5 GB. With the model on the
    /// card the engine holds 12.1 GB while it draws, whatever the plan says, and needs more for a moment in between:
    /// beside another program a clip ran at its usual speed with 14.3, 14.8 and 15.3 GB free, every step took a
    /// third longer with 13.8, and with 13.3 the engine made nothing ("returned no results"; M24 step 2).
    /// </summary>
    public const long FastOnCardFree = 29 * Gb / 2;

    /// <summary>
    /// The same for a Better clip: 15.5 GB, the figure Better has needed since M20 (16 GB, counted within half a
    /// gigabyte). With the model on the card (10.6 GB with what the engine needs around it) the engine asks for
    /// another 3.9 GB before it draws at Better's size, and refuses when the card does not have it: with 13.8 and
    /// 14.3 GB free it made nothing, after eight seconds (M24 step 2); with 15.8 a clip took its usual seven minutes
    /// on every RAM size (M24 step 1). So the line is at 14.6, and this is that and a margin.
    /// </summary>
    public const long OwnOnCardFree = 31 * Gb / 2;

    /// <summary>The free graphics memory from which a clip with this decoder is made by the on-card plan.</summary>
    public static long OnCardFree(VideoDecoder decoder) => decoder == VideoDecoder.Own ? OwnOnCardFree : FastOnCardFree;

    /// <summary>
    /// The least free graphics memory a Better clip is made with: 14.5 GB (M24; 15.5 before). Under
    /// <see cref="OwnOnCardFree"/> the model cannot stay on the card, so the engine is given a plan that keeps
    /// everything in RAM (<see cref="OwnInRamPlanTenths"/>), and that is only as fast as usual on a PC with RAM to
    /// spare (<see cref="OwnInRamRam"/>). A 16 GB card, which has about 15 GB once Windows has its part, makes
    /// Better this way.
    /// </summary>
    public const long OwnInRamFree = 29 * Gb / 2;

    /// <summary>
    /// What a Better clip with the choice "Faster" needs more of the card than a plain one, with the model in RAM:
    /// half a gigabyte. Its decoder then found 141 MB too little for its usual pieces with 14.3 GB free, worked in
    /// smaller ones and took three times as long (589 seconds for that step, the clip 720 for 310 to 330); with
    /// 14.5 and 14.9 GB free it was as fast as ever (M24 step 2), so at 14.5 it passed by 70 MB, which is no margin.
    /// A plain clip was fine with 14.3.
    /// </summary>
    public const long FasterInRamExtra = Gb / 2;

    /// <summary>The least free graphics memory this clip is made with when it has the model's own decoder: <see cref="OwnInRamFree"/>, and <see cref="FasterInRamExtra"/> more for Faster.</summary>
    public static long OwnLeastFree(VideoRequest request) => OwnInRamFree + (request.Faster ? FasterInRamExtra : 0);

    /// <summary>
    /// The free RAM a Better clip with the model in RAM needs: about 27 GB (the owner's decision, 2026-11-20, on
    /// M26 step 2's clips; 24 since M24). The engine then holds 18.6 GB of RAM itself: with 51 GB free a clip took
    /// 424 seconds, a free card's time; with 20.6 GB free it took 853 (2.7 GB was left, and its decoder went three
    /// times as slowly), and with a smaller plan it did not finish at all (M24 step 1). In the app with 14.9 to
    /// 15.0 GB of the card free (M26 step 2): 9 min 58 s and 9 min 18 s with 25.0 and 25.7 GB of RAM free, where
    /// 7 min 19 s was said (one pause of two minutes while the model is first read, the card at its very top);
    /// 7 min 36 s, 7 min 46 s and 7 min 46 s with 27.0, 27.1 and 28.1 GB free, 7 min 27 s with 29.9.
    /// </summary>
    public const long OwnInRamRam = 27 * Gb;

    /// <summary>
    /// The plans a Better clip with the model in RAM is given, in tenths: 11.5 to 12.3, just under the plan that
    /// would keep the model on the card. Measured at 11.5 with 14.3 GB free, 12.0 with 14.8 and 12.3 with 15.2
    /// (64 GB of RAM): 424, 422 and 417 seconds, a free card's time, the engine taking 13.5 GB of the card. A plan
    /// of 10 leaves its decoder too little: 593 seconds for that step where it takes 192 (M24), nine minutes
    /// without ending in the app (M20 step 6).
    /// </summary>
    public static readonly (int Least, int Most) OwnInRamPlanTenths = (115, OnCardPlanTenths - 1);

    /// <summary>
    /// What must be free on the cleared card for the clip to be made at all: for Better the least it is made with by
    /// either way (<see cref="OwnInRamFree"/>; whether the PC's RAM allows that way is asked apart,
    /// <see cref="RamShortFor"/>), for Quick the least a planned clip was made with. <see cref="Need(VideoRequest)"/>
    /// stays what the clip takes when the card has it.
    /// </summary>
    public static long LeastNeed(VideoRequest request) => IsLarge(request) ? OwnLeastFree(request) : QuickPlannedNeed;

    public static long LeastNeed(VideoQuality quality) => LeastNeed(VideoRequest.For("-", quality, PictureShape.Wide));

    private static bool IsLarge(VideoRequest request) => (long)request.Width * request.Height > LargeAbovePixels;

    /// <summary>
    /// The smallest card a video is made on: 8 GB, which has about 7 GB once Windows has its part
    /// (<see cref="QuickPlannedNeed"/>). Not tried on a real card of that size: see <see cref="UntriedCardNote"/>.
    /// </summary>
    public const long SmallestCard = 8 * Gb;

    /// <summary>True for a card that makes clips, but only Quick ones: 8 GB up to 12 GB (a 16 GB card makes Better since M24, on a PC with the RAM for it).</summary>
    public static bool IsSmallCard(long? cardTotal) =>
        cardTotal is { } total && CardCanMake(total, VideoQuality.Quick) && !CardCanMake(total, VideoQuality.Better);

    /// <summary>
    /// True for a card that never has the whole model's room (<see cref="WholeModelFree"/>) whatever is on it, so
    /// every clip on it is made by a plan: every card under 24 GB.
    /// </summary>
    public static bool AlwaysPlanned(long? cardTotal) => cardTotal is { } total && total - WindowsHolds < WholeModelFree;

    /// <summary>
    /// True for a card that makes clips and always by a plan: every size DOG.ai was never run on for real. The page
    /// and the download say so (<see cref="UntriedCardNote"/>).
    /// </summary>
    public static bool IsUntriedCard(long? cardTotal) =>
        cardTotal is { } total && AlwaysPlanned(total) && CardCanMake(total, VideoQuality.Quick);

    /// <summary>True for a card on which a Quick clip can be made with the model on the card (<see cref="FastOnCardFree"/>): 16 GB and more.</summary>
    public static bool HasOnCardRoom(long? cardTotal) => cardTotal is { } total && total - WindowsHolds + CardSizeSlack >= FastOnCardFree;

    /// <summary>
    /// What the page says on a card DOG.ai was never run on (<see cref="IsUntriedCard"/>), so nobody takes the numbers
    /// for more than they are. Two cases since M24: a card with the room for the model (16 GB and more), and a smaller
    /// one, where the model is kept in RAM and the PC's free RAM decides how fast a clip is.
    /// </summary>
    public static string UntriedCardNote(long? cardTotal) =>
        UntriedIntro + (HasOnCardRoom(cardTotal)
            ? "a **Quick** clip took about 2 minutes and a **Better** one about 7½. " +
              $"With less than {Sizes.Gb(OwnOnCardFree)} of the card free, **Better** keeps the video model in the PC’s own memory (RAM) and needs about {OwnInRamRam >> 30} GB of it free. " +
              "Nothing of the clip shows until it’s done."
            : "a **Quick** clip took about 2½ minutes. Most of the video model stays in the PC’s own memory (RAM) meanwhile " +
              $"and needs about {PlannedRamNeed >> 30} GB of it free. Nothing of the clip shows until it’s done.");

    private const string UntriedIntro =
        "DOG.ai hasn’t been tried on a graphics card of this size. On a 24 GB card with another program holding the rest, ";

    /// <summary>
    /// The free RAM with which a clip made with the model in RAM (<see cref="VideoModelPlace.Ram"/>) runs at its
    /// usual speed. The engine decides by the free RAM it finds, less about 2 GB: with 17 GB or more it keeps the
    /// model (9.5 GB) and the text encoder (5.8 GB) in RAM, 16.7 to 18.6 GB of its own; with less, the model in RAM
    /// and the text encoder read from the disk once (11.0 GB of its own: with 12.5 GB free a clip took its usual 144
    /// seconds, M21 step 5); and with too little for the model, the model itself is read from the disk
    /// (<see cref="VideoModelPlace.Disk"/>). What that costs depends on the plan (M24, RAM locked to leave 16 GB,
    /// on an SSD): with a plan of 10 the card holds the model once it is read, and a Quick clip took 243 seconds for
    /// 126; with a plan of 5 the engine read all 9.5 GB again at every step, 29 seconds each, and the clip took 600
    /// (401 for 144 with 9.8 GB free on the PC of M21). So with too little RAM the plan is
    /// <see cref="PlanCapFromDisk"/>, which takes <see cref="FromDiskFree"/> of the card free: the clip is then made,
    /// and the page says before Draw that it will take up to twice as long. With less of the card free it is
    /// refused in words, as it was before M24 (<see cref="RamShortFor"/>).
    /// <para>
    /// A clip with the model on the card (<see cref="VideoModelPlace.Card"/>) does not ask: the engine then holds
    /// 7 to 9.5 GB of RAM where it can and less where it cannot, and a Better clip took 444 seconds with 8.4 GB free
    /// where it takes 411 with 51 GB (M24). Nor does a clip on the whole card, as ever.
    /// </para>
    /// </summary>
    public const long PlannedRamNeed = 12 * Gb;

    /// <summary>
    /// Where the engine will keep the model for this clip (<see cref="VideoModelPlace"/>), from the free graphics
    /// memory and free RAM measured after the card was cleared. Unmeasured RAM counts as enough, as it did before M24.
    /// </summary>
    public static VideoModelPlace Place(long? cardFreeBytes, long? freeRamBytes, VideoRequest request) =>
        // A kind's experts are always on the card, one at a time (M37): with the whole card, or by a plan.
        VideoKinds.Of(request.Kind) is { } kind ? (kind.Memory.Crowded(cardFreeBytes) ? VideoModelPlace.Card : VideoModelPlace.WholeCard)
        : PlanTenths(cardFreeBytes, freeRamBytes, request) is not { } plan ? VideoModelPlace.WholeCard
        : plan >= OnCardPlanTenths ? VideoModelPlace.Card
        // A Better clip is not made from the disk: without the RAM it is refused (RamShortFor).
        : request.Decoder == VideoDecoder.Fast && freeRamBytes is { } ram && ram < PlannedRamNeed ? VideoModelPlace.Disk
        : VideoModelPlace.Ram;

    /// <summary>
    /// True when the clip cannot be made for want of RAM (the words: <see cref="TooLittleRam"/>). A Better clip that
    /// the cleared card has room for only with the model in RAM, on a PC with less than <see cref="OwnInRamRam"/>
    /// free. And a Quick clip with too little RAM for the model (<see cref="VideoModelPlace.Disk"/>) on a card with
    /// less than <see cref="FromDiskFree"/> free: by a small plan the engine would read the model from the disk at
    /// every step, ten minutes for a clip, and the plan that avoids that needs the room. Unmeasured RAM counts as enough.
    /// </summary>
    public static bool RamShortFor(long cardFreeBytes, long? freeRamBytes, VideoRequest request) =>
        freeRamBytes is { } ram && Place(cardFreeBytes, ram, request) switch
        {
            VideoModelPlace.Ram => request.Decoder == VideoDecoder.Own && ram < OwnInRamRam,
            VideoModelPlace.Disk => cardFreeBytes < FromDiskFree,
            _ => false,
        };

    /// <summary>What the owner is told when a clip is refused for RAM (<see cref="RamShortFor"/>).</summary>
    /// <param name="alwaysPlanned">The card is one that always gets a plan; else something holds part of a larger card.</param>
    public static string TooLittleRam(VideoRequest request, long cardFreeBytes, long freeRamBytes, bool alwaysPlanned) =>
        request.Decoder == VideoDecoder.Own
            ? $"With {Sizes.Gb(cardFreeBytes)} of graphics memory free, a **Better** clip keeps the video model in the PC’s own memory (RAM) while it’s made. " +
              $"That takes about {Sizes.Gb(OwnInRamRam)} of RAM free, and only {Sizes.Gb(freeRamBytes)} is free. " +
              $"With {Sizes.Gb(OwnOnCardFree)} of graphics memory free, it needs none of that. **Quick** works as things are."
            : (alwaysPlanned ? "On a graphics card of this size" : "With this much of the graphics card in use") +
              $", the video model stays in the PC’s own memory (RAM) while a clip is made. That takes about {Sizes.Gb(PlannedRamNeed)} of RAM free, and only {Sizes.Gb(freeRamBytes)} is free. Close other programs, then try again.";

    /// <summary>
    /// What the video program itself holds of the PC's memory while a clip is made, by where the model is (its
    /// working set in the M24 trial: 1.8 to 2.9 GB on the whole card, 7.2 to 9.5 with the model on a partly used
    /// card, 16.7 to 18.6 with everything in RAM, 6.5 with the model read from the disk), rounded up.
    /// </summary>
    public static long EngineRam(VideoModelPlace place) => place switch
    {
        VideoModelPlace.WholeCard => 3 * Gb,
        VideoModelPlace.Card => 10 * Gb,
        VideoModelPlace.Ram => 19 * Gb,
        _ => 7 * Gb,
    };

    /// <summary>
    /// Whether Windows can keep the model's files in its file cache while this clip is made, so the next clip starts
    /// warm: the free RAM found at the start holds the files (<see cref="VideoEstimate.FilesBytes"/>) beside what
    /// the video program takes for itself (<see cref="EngineRam"/>). The M24 trial: on 32 GB a clip on the whole
    /// card left the files in the cache (the next started in 8 seconds), a clip with the model in RAM pushed them
    /// out (the next read them again: 24 seconds); on 64 GB they always stayed. Unmeasured RAM counts as enough.
    /// </summary>
    public static bool FilesStay(long? freeRamBytes, VideoModelPlace place, VideoRequest request) =>
        VideoKinds.Of(request.Kind) is { } kind ? freeRamBytes is not { } free || free >= kind.Memory.FullSpeedRam :
        freeRamBytes is not { } ram || ram >= VideoEstimate.FilesBytes(request) + EngineRam(place);

    /// <summary>
    /// Whether the engine can show the clip while it draws it. At Better's size it cannot: each preview is the whole
    /// clip turned into frames by the fast decoder, which needs 21 GB at once there; it failed at every one of a
    /// clip's five previews on every RAM size (M20 step 4 and M24), and each failure made the engine read the model
    /// again (2.7 seconds from Windows' memory, 17 to 18 from the disk on a PC with 16 GB of RAM: 85 seconds a clip).
    /// So none is asked for there (M24; frames checked the same with and without).
    /// </summary>
    public static bool PreviewsFit(VideoRequest request) => VideoKinds.Of(request.Kind) is null && !IsLarge(request);

    /// <summary>
    /// What a graphics card reports for its size is a little under the size on the box (this PC's 24 GB card says
    /// 24,564 MiB, a 16 GB card about 16,376), and the needs above are whole gigabytes with a margin in them. So a card,
    /// and the room on it, count within this of a need.
    /// </summary>
    public const long CardSizeSlack = 512L << 20;

    /// <summary>What Windows itself keeps on the card while nothing else is there (0.9 to 1.4 GB measured here).</summary>
    public const long WindowsHolds = 1 * Gb;

    /// <summary>The need of a clip at this quality (any shape: the shapes of one quality have the same need).</summary>
    public static long Need(VideoQuality quality) => Need(VideoRequest.For("-", quality, PictureShape.Wide));

    /// <summary>
    /// Whether a card of this size can make the clip at all: once everything else has left it, what Windows keeps
    /// aside, the least the clip is made with must fit (within <see cref="CardSizeSlack"/>). A card that could not be
    /// measured counts as able (the coordinator clears it and goes ahead). One rule for the page (Better is not
    /// offered on a 12 GB card) and for <see cref="CardCoordinator"/>, which refuses before anything is moved.
    /// </summary>
    public static bool CardCanMake(long? cardTotal, VideoRequest request) =>
        cardTotal is not { } total || total - WindowsHolds + CardSizeSlack >= LeastNeed(request);

    public static bool CardCanMake(long? cardTotal, VideoQuality quality) =>
        CardCanMake(cardTotal, VideoRequest.For("-", quality, PictureShape.Wide));

    /// <summary>Whether this much free memory on a cleared card is room enough for a clip that needs <paramref name="need"/>.</summary>
    public static bool RoomEnough(long freeBytes, long need) => freeBytes + CardSizeSlack >= need;

    /// <summary>
    /// A planned clip's need has little margin in it, so the room counts within a quarter of a gigabyte only:
    /// the least free memory a Quick clip was made with at normal speed was 6.8 GB (a plan of 3.8), plain and Faster.
    /// </summary>
    public const long PlannedSlack = 256L << 20;

    /// <summary>
    /// Whether the cleared card has the room for this clip at all: for Better the least it is made with
    /// (<see cref="OwnLeastFree"/>, to the byte), for Quick the least a planned clip is made with
    /// (<see cref="QuickPlannedNeed"/>, within <see cref="PlannedSlack"/>).
    /// </summary>
    public static bool RoomFor(long freeBytes, VideoRequest request) =>
        IsLarge(request) ? freeBytes >= OwnLeastFree(request) : freeBytes + PlannedSlack >= QuickPlannedNeed;

    /// <summary>
    /// With this much free on the cleared card the whole model and its working memory fit: the engine then takes up
    /// to 21.7 GB by itself (measured in M20 steps 2 and 6: the card at 23.0 of 24.0 GB with Windows' 1.4 GB).
    /// </summary>
    public const long WholeModelFree = 22 * Gb;

    /// <summary>What the engine is told to leave free of what DOG.ai measured, when it keeps the model in RAM: it then takes the plan and 2.7 to 2.9 GB.</summary>
    public const long PlanReserve = 3 * Gb;

    /// <summary>
    /// The most the engine is told to plan with when it keeps the model in RAM for a Quick clip (on a card with less
    /// than <see cref="FastOnCardFree"/>, and every Square one): 5 GB since M24, 10 before.
    /// <para>
    /// With a plan of 5.7 GB or more the engine also keeps the whole text encoder (5.6 GB) on the card once it has
    /// read the sentence, and it takes the plan and 2.7 to 2.9 GB: with the reserve of 3 the card is then full to
    /// the last few hundred megabytes. On 64 GB of RAM, a plan of 6 with 8.75 and 9.0 GB free did not get through
    /// its first step in six minutes and took 228 seconds for it (15 minutes without ending on 32 GB); a plan of 7
    /// took 22 seconds for a step that takes 13; the same plan of 6 with 9.8 and 10.8 GB free was fine. M21 did not
    /// see it: on its 32 GB the engine kept the text encoder on the disk. At 5 and under the text encoder never
    /// stays on the card, and a step took the same 5.3 seconds as at 7, 8 and 9, with 8.0, 9.0, 9.75 and 13 GB free
    /// (only the start is four seconds longer). So nothing is lost by planning low, and what else is on the card
    /// keeps more of it. With 7.0 GB free (a plan of 4, an 8 GB card) a step took 7.4 seconds.
    /// </para>
    /// </summary>
    public const long PlanCap = 5 * Gb;

    /// <summary>
    /// The plan for a Quick clip when the PC has too little RAM for the model (<see cref="VideoModelPlace.Disk"/>):
    /// 10, the plan of M20. The model then goes to the card when it is read and stays there (the engine took 11.4
    /// to 12.7 GB), where a plan of 5 had it read again at every step (<see cref="PlannedRamNeed"/>). Measured with
    /// RAM locked to leave 16 GB: 243 seconds with 12.8 GB of the card and 8.3 GB of RAM free (M24 step 1); 189
    /// with 13.1 GB and 180 at Square with 15.8 GB, 5 GB of RAM free (step 2). The trouble of <see cref="PlanCap"/>
    /// was not seen there, nor in step 4 with 9.7 and 10.2 GB of RAM free, where the engine keeps the text encoder in
    /// RAM (3 min 17 s and 18 s in the app, as with 4.6 and 5.0 GB): this plan is given under
    /// <see cref="PlannedRamNeed"/> free. What it does need is room on the card: <see cref="FromDiskFree"/>.
    /// </summary>
    public const long PlanCapFromDisk = 10 * Gb;

    /// <summary>
    /// The free graphics memory a clip by <see cref="PlanCapFromDisk"/> needs: 14 GB (M24 step 4; in step 2 the plan
    /// and the reserve, 13 GB). By that plan the engine takes 11.4 to 12.7 GB, most of it the model, which it reads
    /// onto the card in about thirty pieces. With 13.0 to 13.3 GB free that is the whole room: of seven clips made
    /// so in the app, four took their usual 2¼ to 3¼ minutes, one 4½, and two were at their second step after
    /// eight minutes (the card was full before the model was all on it: its pieces came half a second apart, then
    /// minutes apart). The engine alone never showed it (189 and 243 seconds): the app's own window takes a little
    /// of the card. With 14.0 to 14.2 GB free: 3 min 14 s to 3 min 18 s, six clips of six, with 4.6 to 10.2 GB
    /// of RAM free.
    /// </summary>
    public const long FromDiskFree = 14 * Gb;

    /// <summary>
    /// The most for the model's own decoder (Better) with the model kept on the card
    /// (<see cref="OnCardPlanTenths"/>): 13, as in M20. Between 12.4 and 13 the engine took 13.6 GB every time.
    /// </summary>
    public const long PlanCapOwnDecoder = 13 * Gb;

    /// <summary>
    /// True when the cleared card has too little free for the whole model (something else holds part of it: another
    /// program, or a guest of DOG.ai's that is being used). The clip is still made, with a plan for the engine
    /// (<see cref="EnginePlan(long?, VideoRequest)"/>) and without previews: beside a program holding 6.8 GB a Quick
    /// clip then took 2 min 23 s in the app against an estimate of 2 min 26 s.
    /// </summary>
    public static bool Crowded(long? freeBytes) => freeBytes is { } free && free < WholeModelFree;

    /// <summary>
    /// The engine's <c>--max-vram</c> value for a clip, from the free memory DOG.ai measured after it cleared the card.
    /// <para>
    /// The engine cannot be left to measure for itself: it does not see what other programs hold (with 6.8 GB held by
    /// another program it reported 23.0 GB free, filled the card to 23.9 GB, borrowed 2.8 GB of Windows' shared memory,
    /// and a clip of 58 seconds took 222; M20 step 6). So: with the whole card free, or a card that could not be
    /// measured, <c>-3</c> as in every clip measured in M20 (the engine keeps 3 GB of what it sees). Otherwise a plan
    /// in GiB worked out here. With the room for it (<see cref="OnCardFree"/>), the plan that keeps the model on the
    /// card (<see cref="OnCardPlanTenths"/>; M24): for Better up to <see cref="PlanCapOwnDecoder"/>, and for a Quick
    /// clip it suits (<see cref="OnCardPlanSuits"/>) exactly that plan. With less, or for a clip it does not suit,
    /// what is free less <see cref="PlanReserve"/> with the model in RAM: never over <see cref="PlanCap"/> for Quick
    /// (<see cref="PlanCapFromDisk"/> when the PC has too little RAM for the model), and within
    /// <see cref="OwnInRamPlanTenths"/> for Better.
    /// </para>
    /// </summary>
    /// <param name="freeRamBytes">The PC's free RAM, or null when it was not measured: with too little for the model a Quick clip gets <see cref="PlanCapFromDisk"/>.</param>
    public static string EnginePlan(long? freeBytes, VideoRequest request, long? freeRamBytes = null) =>
        VideoKinds.Of(request.Kind) is { } kind ? kind.Memory.PlanFor(freeBytes, request) :
        PlanTenths(freeBytes, freeRamBytes, request) is { } tenths
            ? (tenths / 10.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            : WholeCardPlan;

    /// <summary>The same for a five-second clip of a quality's Wide size: Quick with the fast decoder, Better with the model's own.</summary>
    public static string EnginePlan(long? freeBytes, VideoDecoder decoder = VideoDecoder.Fast) =>
        EnginePlan(freeBytes, VideoRequest.For("-", decoder == VideoDecoder.Own ? VideoQuality.Better : VideoQuality.Quick, PictureShape.Wide));

    /// <summary>The plan in tenths of a gigabyte (one decimal, the engine's own unit, rounded down), or null for the whole card.</summary>
    private static int? PlanTenths(long? freeBytes, long? freeRamBytes, VideoRequest request)
    {
        if (freeBytes is not { } free || !Crowded(free)) return null;
        var own = request.Decoder == VideoDecoder.Own;
        // Never nothing or less (0 and below mean something else to the engine).
        var room = (int)Math.Max(10, (free - PlanReserve) * 10 / Gb);
        if (OnCardPlanSuits(request) && free >= OnCardFree(request.Decoder))
            return own ? Math.Clamp(room, OnCardPlanTenths, (int)(PlanCapOwnDecoder * 10 / Gb)) : OnCardPlanTenths;
        // The model in RAM. (A Better clip on a card with too little for even that is refused before it gets here.)
        if (own) return Math.Clamp(room, OwnInRamPlanTenths.Least, OwnInRamPlanTenths.Most);
        // Quick: the model in RAM by a small plan, or, with too little RAM for it, by the plan that lets the card hold it.
        var fromDisk = freeRamBytes is { } ram && ram < PlannedRamNeed;
        return Math.Min(room, (int)((fromDisk ? PlanCapFromDisk : PlanCap) * 10 / Gb));
    }

    /// <summary>The value for a card with nothing else on it: the engine keeps 3 GB of what it measures itself.</summary>
    public const string WholeCardPlan = "-3";

    /// <summary>
    /// What the owner is told when a clip will be made with the model read from the disk (<see cref="VideoModelPlace.Disk"/>):
    /// before Draw, and while it is made.
    /// </summary>
    public static string FromDiskNote(long freeRamBytes) =>
        $"This clip will take up to twice as long. Only {Sizes.Gb(freeRamBytes)} of the PC’s memory (RAM) is free, too little to hold the video model, " +
        $"so DOG.ai reads it from the disk while the clip is made. With about {Sizes.Gb(PlannedRamNeed)} free, it’s as fast as usual. Closing other programs helps.";

    /// <summary>Why a card of this size cannot make clips at this quality, in words, or null when it can.</summary>
    public static string? CannotMake(long? cardTotal, VideoQuality quality)
    {
        if (CardCanMake(cardTotal, quality)) return null;
        var need = LeastNeed(quality);
        return $"**{quality}** needs about {Sizes.Gb(need)} of free graphics memory, more than this card ({Sizes.Gb(cardTotal ?? 0)}) has once Windows has its part." +
            (quality == VideoQuality.Better && CardCanMake(cardTotal, VideoQuality.Quick) ? " **Quick** works on it." : "");
    }
}

/// <summary>
/// The video models folder: <c>&lt;models&gt;\video</c> with the engine's own folder names beneath it, created only
/// when needed, as <c>&lt;models&gt;\image</c> is.
/// </summary>
public static class VideoFolders
{
    public const string Name = "video";
    public const string DiffusionModels = "diffusion_models";
    public const string TextEncoders = "text_encoders";
    public const string Vae = "vae";

    /// <summary>Video LoRAs (M37): not one of <see cref="All"/>, whose files are a model's; listed by <c>VideoLoraLibrary</c>.</summary>
    public const string Loras = "loras";

    /// <summary>The folder a clip's LoRAs are named inside.</summary>
    public static string LoraFolder(string root) => Path.Combine(root, Loras);

    /// <summary>
    /// Checkpoints the owner adds (M38: LTX-2.3), each one whole file. Not one of <see cref="All"/> yet: the Models
    /// section lists it from step 4. DOG.ai's copies of them are in its <see cref="LtxCheckpoints.RunningFolder"/>.
    /// </summary>
    public const string Checkpoints = "checkpoints";

    public static string CheckpointFolder(string root) => Path.Combine(root, Checkpoints);

    public static IReadOnlyList<string> All { get; } = [DiffusionModels, TextEncoders, Vae];

    /// <summary>The full paths of a set of files under the video models folder <paramref name="root"/>.</summary>
    public static VideoModel ModelFor(string root, VideoFiles files) => VideoKinds.Of(files.Kind) switch
    {
        null => new(
            In(root, DiffusionModels, files.Model),
            In(root, Vae, files.Vae),
            In(root, TextEncoders, files.TextEncoder),
            In(root, Vae, files.FastDecoder),
            LoraFolder: LoraFolder(root)),
        // A checkpoint kind (M38): the engine is given DOG.ai's copy of the checkpoint, never the owner's file, and
        // the text encoder; no decoder (the checkpoint has its own) and no fast one.
        { FromCheckpoint: true } => new(
            LtxCheckpoints.CopyPath(root, files.Model),
            "",
            In(root, TextEncoders, files.TextEncoder),
            "",
            files.Kind,
            LoraFolder: LoraFolder(root),
            CheckpointPath: In(root, Checkpoints, files.Model)),
        // A two-expert kind (M37): no decoder of its own, and its high-noise expert beside the low-noise one.
        _ => new(
            In(root, DiffusionModels, files.Model),
            "",
            In(root, TextEncoders, files.TextEncoder),
            In(root, Vae, files.FastDecoder),
            files.Kind,
            In(root, DiffusionModels, files.HighNoise ?? ""),
            LoraFolder(root)),
    };

    /// <summary>A checkpoint kind's model for one checkpoint, named by its path inside <see cref="Checkpoints"/>.</summary>
    public static VideoModel ModelFor(string root, VideoModelKind kind, string checkpoint) => ModelFor(root, VideoFiles.ForCheckpoint(kind, checkpoint));

    /// <summary>A kind's own files under <paramref name="root"/>.</summary>
    public static VideoModel ModelFor(string root, VideoModelKind kind) => ModelFor(root, VideoFiles.For(kind));

    /// <summary>The model a request is made with (its checkpoint's, for a checkpoint kind): what Draw and the queue give the engine.</summary>
    public static VideoModel ModelFor(string root, VideoRequest request) => ModelFor(root, VideoFiles.For(request));

    private static string In(string root, string folder, string file) =>
        Path.Combine(root, folder, file.Replace('/', Path.DirectorySeparatorChar));
}

/// <summary>
/// A video model's four files, each named by its path inside its own folder under <c>&lt;models&gt;\video</c>, never by
/// a full path: a kept clip holds these, so a moved models folder or portable install needs nothing rewritten.
/// </summary>
/// <param name="Model">Inside <see cref="VideoFolders.DiffusionModels"/>.</param>
/// <param name="Vae">Inside <see cref="VideoFolders.Vae"/>.</param>
/// <param name="TextEncoder">Inside <see cref="VideoFolders.TextEncoders"/>.</param>
/// <param name="FastDecoder">Inside <see cref="VideoFolders.Vae"/> too: it is a decoder.</param>
/// <param name="HighNoise">A two-expert kind's high-noise expert, inside <see cref="VideoFolders.DiffusionModels"/> (M37); null for the 5B.</param>
/// <param name="Kind">Which model the files are. A two-expert kind has no decoder of its own: its <paramref name="Vae"/> is empty.</param>
public sealed record VideoFiles(string Model, string Vae, string TextEncoder, string FastDecoder, string? HighNoise = null,
    VideoModelKind Kind = VideoModelKind.Wan22Ti2v5B)
{
    /// <summary>The files DOG.ai makes a kind's clips with. A checkpoint kind's name no checkpoint (<see cref="ForCheckpoint"/>).</summary>
    public static VideoFiles For(VideoModelKind kind) => VideoKinds.Of(kind)?.Names ?? Wan22;

    /// <summary>A checkpoint kind's files for one checkpoint (M38), named by its path inside <see cref="VideoFolders.Checkpoints"/>.</summary>
    public static VideoFiles ForCheckpoint(VideoModelKind kind, string checkpoint) => For(kind) with { Model = checkpoint };

    /// <summary>The files a request is made with: its kind's, and for a checkpoint kind the checkpoint it names (M38 step 5).</summary>
    public static VideoFiles For(VideoRequest request) =>
        request.Checkpoint is { } checkpoint && VideoKinds.Of(request.Kind) is { FromCheckpoint: true } ? ForCheckpoint(request.Kind, checkpoint) : For(request.Kind);

    /// <summary>Wan 2.2 TI2V-5B as the M20 trial used it: the one family of the first version.</summary>
    public static VideoFiles Wan22 { get; } = new(
        "wan2.2_ti2v_5B_fp16.safetensors", "wan2.2_vae.safetensors", "umt5-xxl-encoder-Q8_0.gguf", "taew2_2.safetensors");

    /// <summary>One spelling per file (forward slashes), as kept pictures name theirs.</summary>
    public VideoFiles Normalised() => new(
        ImageModelCatalog.Normalise(Model), Vae.Length == 0 ? "" : ImageModelCatalog.Normalise(Vae),
        ImageModelCatalog.Normalise(TextEncoder), FastDecoder.Length == 0 ? "" : ImageModelCatalog.Normalise(FastDecoder),
        HighNoise is null ? null : ImageModelCatalog.Normalise(HighNoise), Kind);

    /// <summary>What is wrong with the names, or nothing: each must be a path that cannot leave its folder.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        var kind = VideoKinds.Of(Kind);
        var named = kind switch
        {
            null => new[] { (Model, "video model"), (Vae, "decoder"), (TextEncoder, "text encoder"), (FastDecoder, "fast decoder") },
            { FromCheckpoint: true } => [(Model, "checkpoint"), (TextEncoder, "text encoder")],
            _ => [(Model, "low-noise video model"), (HighNoise ?? "", "high-noise video model"), (TextEncoder, "text encoder"), (FastDecoder, "fast decoder")],
        };
        if (!Enum.IsDefined(Kind)) problems.Add("The video model isn’t one DOG.ai knows.");
        // One model has no high-noise file, a two-expert kind no decoder of its own, and a checkpoint kind neither
        // nor a fast decoder: a name there is a mistake.
        else if (kind switch
                 {
                     null => HighNoise is not null,
                     { FromCheckpoint: true } => HighNoise is not null || Vae.Length > 0 || FastDecoder.Length > 0,
                     _ => Vae.Length > 0,
                 })
            problems.Add("The video model’s files aren’t the ones its kind has.");
        foreach (var (file, name) in named)
        {
            if (!ImageRequest.IsSafeRelativePath(file)) problems.Add($"The {name} must be named by its path inside its own folder.");
            else if (!VideoModel.IsOpenable(file)) problems.Add($"The {name} must be a .safetensors or .gguf file.");
        }
        return problems;
    }
}

/// <summary>What a clip must be before it is shown or kept.</summary>
public static class VideoClips
{
    /// <summary>The most bytes a clip may have. Five seconds at Better's size were 5 to 14 MB at the chosen setting.</summary>
    public const int MaxBytes = 96 * 1024 * 1024;

    /// <summary>
    /// What stops these bytes from being a clip, in plain words, or null: a WebM by its own structure
    /// (<see cref="WebmInfo"/>: one VP8 track and nothing a program could have written a prompt into), and, with
    /// <paramref name="width"/>, <paramref name="height"/> and <paramref name="frames"/>, of the size and length asked for.
    /// </summary>
    /// <param name="parts">
    /// How many clips the file holds (M22): 1 for a clip as the engine made it, which must have exactly
    /// <paramref name="frames"/>; 2 or 3 for clips joined by <see cref="WebmJoin"/>, which must have
    /// <see cref="FramesOf"/> and be written as DOG.ai writes a joined file, with an index and a cue list that point
    /// at its frames.
    /// </param>
    public static string? Problem(byte[]? webm, int width = 0, int height = 0, int frames = 0, int parts = 1)
    {
        if (parts is < 1 or > MaxParts) return TooManyParts;
        if (webm is null || webm.Length == 0) return "The video is empty.";
        if (webm.Length > MaxBytes) return "The video is too large a file.";
        // A single clip is read exactly as before M22; only a joined one needs its parts' places.
        WebmParts? file = null;
        if ((parts == 1 ? WebmInfo.Read(webm, out var why) : (file = WebmInfo.Parts(webm, out why))?.Info) is not { } info)
            return "The video isn’t a plain WebM file: " + why;
        if (width > 0 && height > 0 && (info.Width != width || info.Height != height))
            return $"The video is {info.Width} × {info.Height}, not the {width} × {height} asked for.";
        if (file is null)
            return frames > 0 && info.Frames != frames ? $"The video has {info.Frames} frames, not the {frames} asked for." : null;
        if (frames > 0 && info.Frames != FramesOf(frames, parts))
            return $"The video has {info.Frames} frames, not the {FramesOf(frames, parts)} that {parts} joined clips of {frames} frames have.";
        return (WebmJoin.ShapeProblem(file) ?? file.IndexProblem()) is { } wrong ? "The joined video isn’t written as DOG.ai writes one: " + wrong + "." : null;
    }

    /// <summary>The most clips one file holds (the owner's decision, 2026-11-18): a clip and two continuations, 15 seconds.</summary>
    public const int MaxParts = 3;

    public static readonly string TooManyParts = $"A video holds between 1 and {MaxParts} clips.";

    /// <summary>
    /// How many frames a file of <paramref name="parts"/> joined clips has, each of <paramref name="frames"/>: a
    /// continuation's first frame repeats the clip before's last and is left out, so 121 gives 241 and 361.
    /// </summary>
    public static int FramesOf(int frames, int parts) => parts <= 1 ? frames : parts * (frames - 1) + 1;

    /// <summary>How long such a file plays, in seconds, counted as a single clip's length is (frames over frames a second).</summary>
    public static double SecondsOf(int frames, int fps, int parts = 1) => fps > 0 ? FramesOf(frames, parts) / (double)fps : 0;

    /// <summary>
    /// When such a file's last frame shows, in seconds.
    /// </summary>
    public static double LastFrameSeconds(int frames, int fps, int parts = 1) => fps > 0 ? Math.Max(0, FramesOf(frames, parts) - 1) / (double)fps : 0;

    /// <summary>
    /// The first or last frame's own bytes, which the page decodes into a picture (<c>video.js</c>): the engine writes
    /// every frame as a whole picture. Null for a file that is no clip of DOG.ai's, or a frame that is not whole.
    /// </summary>
    public static byte[]? FrameBytes(byte[]? webm, bool last)
    {
        if (webm is null || WebmInfo.Parts(webm, out _) is not { Frames.Count: > 0 } parts) return null;
        var frame = parts.Frames[last ? parts.Frames.Count - 1 : 0];
        return frame.Key ? webm.AsSpan(frame.At, frame.Length).ToArray() : null;
    }

    /// <summary>The same for a request's clip.</summary>
    public static string? Problem(byte[]? webm, VideoRequest request) => Problem(webm, request.Width, request.Height, request.Frames);
}
