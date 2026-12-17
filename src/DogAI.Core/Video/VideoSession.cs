using System.Globalization;
using DogAI.Core.Chat;
using DogAI.Core.Images;

namespace DogAI.Core.Video;

/// <summary>
/// One clip made on the Video section's Make tab, held in memory only. It keeps the request exactly as it was made (the
/// seed the engine used and the first frame included), so Keep never reads the controls as they are now.
/// </summary>
/// <param name="Number">Counts up from 1 while DOG.ai is open, so tries can be told apart.</param>
/// <param name="Request">The request sent, with the seed the clip was made from.</param>
/// <param name="Expected">What the estimate said before it started, in seconds.</param>
/// <param name="KeptId">The <see cref="Clip"/> row it was kept as, once kept.</param>
/// <param name="Still">A small WebP of its first frame, made in the page (<see cref="PicturePreview"/>'s rules); null until made, or when it could not be.</param>
/// <param name="Continues">
/// The clip whose last frame this one started from (Continue the clip), when it was made that way in this run of
/// DOG.ai; null otherwise. It is what "Join with the clip before" joins it with (M22). For a joined try: what its
/// first part continued, so three clips made one after another join in two presses.
/// </param>
/// <param name="Parts">
/// How many clips <see cref="Result"/> holds: 1 as made, 2 or 3 once joined (<see cref="VideoSession.Join"/>). A
/// joined try's <see cref="Request"/> is its last part's; its result has all the frames (241 or 361).
/// </param>
/// <param name="LastPiece">
/// Only for a video DOG.ai made in pieces (M41): the request of its last piece (its own seed and first frame). Its
/// <see cref="Request"/> and its result's seed are then the <b>first</b> piece's, from which the whole video is made
/// again. Joined by hand with the clip before, the new try is an ordinary joined one, so it takes this last part's.
/// </param>
/// <param name="Asked">How many pieces were asked for (M41): more than <see cref="Parts"/> when the rest was canceled or failed.</param>
public sealed record VideoTry(
    int Number,
    VideoRequest Request,
    VideoResult Result,
    TimeSpan Took,
    double Expected,
    long? KeptId = null,
    byte[]? Still = null,
    VideoBefore? Continues = null,
    int Parts = 1,
    VideoRequest? LastPiece = null,
    int Asked = 1)
{
    /// <summary>The row to keep: this clip as it was made, with its still when there is one. A joined try keeps its last part's request and says how many clips its video holds; one made in pieces keeps its first piece's and says so.</summary>
    public Clip ToKeep() => Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.For(Request), Request, Result, Still, Parts, InPieces);

    /// <summary>True for a video DOG.ai made in pieces as one clip asked for (M41).</summary>
    public bool InPieces => Parts > 1 && LastPiece is not null;

    /// <summary>True for a clip joined by hand from two or three.</summary>
    public bool Joined => Parts > 1 && !InPieces;

    /// <summary>True for the finished pieces of a video whose other pieces were canceled or failed.</summary>
    public bool Unfinished => Asked > Parts;

    /// <summary>The last part's request: what a hand-joined clip's row says.</summary>
    public VideoRequest LastPart => LastPiece ?? Request;

    /// <summary>How long it plays, in seconds (all of its parts).</summary>
    public double Seconds => Result.Fps > 0 ? Result.Frames / (double)Result.Fps : 0;

    /// <summary>
    /// Its length as the Length slider names it (M41): from its first frame to its last, so 81 frames at 16 a second are
    /// 5 seconds, not the 5.1 its frame count gives.
    /// </summary>
    public double Played => VideoClips.LastFrameSeconds(Result.Frames, Result.Fps);

    public bool FromPicture => Request.StartFrame is not null;

    // Kept beside the still's bytes, not in the record: a record's fields count when two tries are compared.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], string> Addresses = new();

    /// <summary>The still as a data: address (from memory; never a file), made once; null without a still.</summary>
    public string? StillSrc => Still is { } still ? Addresses.GetValue(still, static s => "data:image/webp;base64," + Convert.ToBase64String(s)) : null;
}

/// <summary>
/// The clip a last frame ended (M22): a try on the Create tab by its number, or a kept clip by its id. A clip made from
/// that frame continues that clip, and only such a pair is ever joined. Memory only, like the frame that carries it:
/// a kept row does not remember what it continued.
/// </summary>
public sealed record VideoBefore(int? Try = null, long? Kept = null);

/// <summary>
/// The picture a clip will start from, held in memory only until it is let go: the JPEG the page cut from a file (or,
/// from step 5, a picture DOG.ai holds), already checked as a first frame for both qualities of its shape.
/// </summary>
/// <param name="From">Where it came from, in words for the screen ("a file").</param>
/// <param name="Continues">
/// True for the last frame of a clip (Continue the clip, M21): the next clip goes on where that one ended, and the
/// page says what that costs (<see cref="VideoPanels.Continuation"/>).
/// </param>
/// <param name="Ended">The clip this last frame ended, when DOG.ai knows it (M22); only with <paramref name="Continues"/>.</param>
/// <param name="Lead">
/// The last second of the clip this frame ended, picture and sound data (M40 step 3), when that clip had sound: a clip
/// with sound made from this frame goes on from that second, so its sound carries on. Memory only, like the frame.
/// </param>
/// <param name="LeadCheckpoint">The checkpoint the clip with <paramref name="Lead"/> was made with: only a clip of the same one goes on from it.</param>
public sealed record VideoFrame(byte[] Bytes, int Width, int Height, PictureShape Shape, string From, bool Continues = false, VideoBefore? Ended = null,
    VideoLead? Lead = null, string? LeadCheckpoint = null)
{
    /// <summary>
    /// The second a clip of this model and checkpoint goes on from, or null: the frame's lead only for a model that
    /// makes sound and the checkpoint that made it (another one's sound data was never tried).
    /// </summary>
    public VideoLead? LeadFor(VideoModelKind model, string? checkpoint) =>
        Lead is not null && VideoKinds.Of(model) is { HasSound: true } && LeadCheckpoint is not null && checkpoint is not null
        && string.Equals(ImageModelCatalog.Normalise(LeadCheckpoint), ImageModelCatalog.Normalise(checkpoint), StringComparison.OrdinalIgnoreCase) ? Lead : null;

    /// <summary>
    /// The frame for these bytes, or why there is none: a WebP DOG.ai drew or a JPEG the page made (its colour profile
    /// taken out first), of one of the three shapes, acceptable to both Quick's and Better's size of that shape.
    /// </summary>
    public static (VideoFrame? Frame, string? Problem) Of(byte[]? bytes, string from, bool continues = false, VideoBefore? ended = null,
        VideoLead? lead = null, string? leadCheckpoint = null)
    {
        if (bytes is null || bytes.Length == 0) return (null, "That isn’t a picture DOG.ai can open (" + ComposerPictures.Kinds + ").");
        var plain = JpegInfo.Read(bytes) is not null ? AttachedPictures.Plain(bytes) : bytes;
        if (VideoStartFrame.SizeOf(plain) is not { } size) return (null, "That isn’t a picture DOG.ai can open (" + ComposerPictures.Kinds + ").");
        var shape = VideoFrames.Nearest(size.Width, size.Height);
        foreach (var quality in Enum.GetValues<VideoQuality>())
        {
            var (w, h) = VideoRequest.SizeOf(quality, shape);
            if (VideoStartFrame.Problem(plain, w, h) is { } problem) return (null, problem);
        }
        return (new VideoFrame(plain, size.Width, size.Height, shape, from, continues, continues ? ended : null,
            lead is not null && leadCheckpoint is not null ? lead : null, lead is not null ? leadCheckpoint : null), null);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], string> Addresses = new();

    /// <summary>The frame as a data: address for its thumbnail, made once.</summary>
    public string Src => Addresses.GetValue(Bytes, static b =>
        (WebpInfo.Read(b) is not null ? "data:image/webp;base64," : "data:image/jpeg;base64,") + Convert.ToBase64String(b));
}

/// <summary>How a picture of any shape becomes a first frame: the nearest of the three shapes, cut from its middle.</summary>
public static class VideoFrames
{
    /// <summary>The shape whose clip is nearest this picture's (by how much it would have to be cut).</summary>
    public static PictureShape Nearest(int width, int height)
    {
        if (width <= 0 || height <= 0) return PictureShape.Square;
        var ratio = Math.Log((double)width / height);
        return Enum.GetValues<PictureShape>()
            .OrderBy(s => Math.Abs(ratio - Math.Log(Ratio(s))))
            .First();
    }

    /// <summary>The shape's width over its height, at Better's size (the larger of the two).</summary>
    public static double Ratio(PictureShape shape)
    {
        var (w, h) = VideoRequest.SizeOf(VideoQuality.Better, shape);
        return (double)w / h;
    }

    /// <summary>
    /// What the page cuts from a picture of this size: the nearest shape, the middle part of that shape (as large as
    /// the picture allows), and the size it is written at, which is Better's size of that shape. Better's, not Quick's:
    /// the original file is not kept, so a frame cut at Quick's size would be enlarged for a Better clip; Better's size
    /// passes as a Quick frame too (the shapes of one kind differ by under 3%, which the engine takes off two edges).
    /// </summary>
    public static FrameCut Cut(int width, int height)
    {
        var shape = Nearest(width, height);
        var (outW, outH) = VideoRequest.SizeOf(VideoQuality.Better, shape);
        double want = (double)outW / outH, have = (double)width / height;
        int cw = width, ch = height;
        if (have > want) cw = Math.Max(1, Math.Min(width, (int)Math.Round(height * want)));
        else if (have < want) ch = Math.Max(1, Math.Min(height, (int)Math.Round(width / want)));
        return new FrameCut(shape, (width - cw) / 2, (height - ch) / 2, cw, ch, outW, outH);
    }
}

/// <summary>A cut from the middle of a picture (<see cref="VideoFrames.Cut"/>), and the size it is written at.</summary>
public sealed record FrameCut(PictureShape Shape, int X, int Y, int Width, int Height, int OutWidth, int OutHeight);

/// <summary>
/// The four parts of a clip the bar is made of, in order. Only drawing counts steps; the rest run on the clock against
/// <see cref="VideoEstimate"/>.
/// </summary>
public enum VideoPart { None, Start, Drawing, Decoding, Encoding }

/// <summary>The progress bar's rule: where a clip is, as a share of the whole estimate.</summary>
/// <summary>
/// The steps of a clip whose model has two experts (M37 step 4), as one count. The engine reports each expert by
/// itself: "preparing" while the first is brought in, its steps "1 of 2", "2 of 2", then "preparing" again and the
/// second's "1 of 2", "2 of 2" (seen in the app: the line said "step 1 of 2" twice and the bar stood still between).
/// Here they become "Drawing, step 1 of 4" to "4 of 4", the second expert coming in counts as drawing, and the first
/// one's coming in, after the first frame was read, as reading the model. The count never goes back.
/// </summary>
public sealed class VideoExpertSteps(int highNoiseSteps, int steps)
{
    private bool _frameRead, _drew, _second;
    private int? _last;
    private int _most;

    /// <summary>The counter for a request, or null for a model with one stage (its reports are passed on as they are).</summary>
    public static VideoExpertSteps? For(VideoRequest request) => request.HighNoiseSteps > 0 ? new(request.HighNoiseSteps, request.Steps) : null;

    /// <summary>The engine's report as the page shows it.</summary>
    public VideoProgress Of(VideoProgress raw)
    {
        var total = highNoiseSteps + steps;
        switch (raw.Stage)
        {
            case VideoStages.ReadingFrame or VideoStages.ReadingSentence:
                _frameRead = true;
                return raw;
            case VideoStages.Preparing when _drew || raw.Pass >= 2:
                // The first expert has drawn; the second is being brought in. (With the model read piece by piece no step
                // of the first may ever have been reported: then the pass says it.)
                _second = true;
                _last = 0;
                return Drawing(raw, highNoiseSteps, total);
            case VideoStages.Preparing when _frameRead:
                return raw with { Stage = VideoStages.ReadingSentence };
            case VideoStages.Drawing:
                var step = Math.Max(0, raw.Step ?? 0);
                // A count that starts again without a word in between is the second expert's too.
                if (!_second && _last is { } last && step < last) _second = true;
                _last = step;
                if (step > 0) _drew = true;
                return Drawing(raw, _second ? highNoiseSteps + Math.Min(step, steps) : Math.Min(step, highNoiseSteps), total);
            default:
                return raw;
        }
    }

    private VideoProgress Drawing(VideoProgress raw, int step, int total)
    {
        _most = Math.Max(_most, Math.Min(step, total));
        return raw with { Stage = VideoStages.Drawing, Step = _most, TotalSteps = total };
    }
}

public static class VideoBar
{
    /// <summary>How far a part that runs on the clock may get before its end is reported.</summary>
    public const double ClockCap = 0.95;

    /// <summary>The highest share shown before the clip is finished.</summary>
    public const double Highest = 0.99;

    /// <summary>The part a stage belongs to; waiting and making room are none (they are not in the estimate).</summary>
    public static VideoPart PartOf(string? stage) => stage switch
    {
        VideoStages.Starting or VideoStages.Preparing or VideoStages.ReadingFrame or VideoStages.ReadingSentence => VideoPart.Start,
        VideoStages.Drawing => VideoPart.Drawing,
        VideoStages.Decoding => VideoPart.Decoding,
        VideoStages.Encoding => VideoPart.Encoding,
        _ => VideoPart.None,
    };

    /// <summary>
    /// The share of the clip done, from 0 to <see cref="Highest"/>: every part before this one is done, drawing counts
    /// its steps, and a part without a count runs on <paramref name="secondsInPart"/> against its estimate, up to
    /// <see cref="ClockCap"/> of it. A part that is never reported (decoding can go by unseen) is simply passed.
    /// </summary>
    /// <param name="secondsInStep">
    /// For a model that draws in a handful of steps (M37 step 4: four, each a quarter of a minute or more): how long
    /// the step being drawn has run. The bar then moves on the clock inside the step too, up to
    /// <see cref="ClockCap"/> of it. Null counts whole steps only, as for a model with twenty.
    /// </param>
    public static double Share(VideoEstimate estimate, VideoPart part, int? step, int? steps, double secondsInPart, double? secondsInStep = null)
    {
        if (part == VideoPart.None || estimate.Total <= 0) return 0;
        double Clock(double length) => length <= 0 ? 0 : length * Math.Clamp(secondsInPart / length, 0, ClockCap);
        double Steps(int s, int of)
        {
            var one = estimate.Drawing / of;
            var whole = estimate.Drawing * Math.Clamp((double)s / of, 0, 1);
            return secondsInStep is { } within && s < of && one > 0 ? whole + one * Math.Clamp(within / one, 0, ClockCap) : whole;
        }
        var done = part switch
        {
            VideoPart.Start => Clock(estimate.Start),
            VideoPart.Drawing => estimate.Start + (steps is > 0 && step is { } s ? Steps(s, steps.Value) : 0),
            VideoPart.Decoding => estimate.Start + estimate.Drawing + Clock(estimate.Decoding),
            _ => estimate.Start + estimate.Drawing + estimate.Decoding + Clock(estimate.Encoding),
        };
        return Math.Clamp(done / estimate.Total, 0, Highest);
    }

    /// <summary>
    /// The same for a video made in pieces (M41): the bar runs over the whole, with every piece before this one done.
    /// Between two pieces, and while the next one waits or makes room, it stands at the finished pieces' share.
    /// </summary>
    /// <param name="piece">Which piece is being made, from 1.</param>
    public static double ShareOf(VideoEstimate whole, int piece, VideoPart part, int? step, int? steps, double secondsInPart, double? secondsInStep = null)
    {
        if (whole.Pieces is not { } pieces || whole.Total <= 0) return Share(whole, part, step, steps, secondsInPart, secondsInStep);
        piece = Math.Clamp(piece, 1, pieces.Count);
        var one = pieces[piece - 1];
        var before = pieces.Take(piece - 1).Sum(p => p.Total);
        return Math.Clamp((before + Share(one, part, step, steps, secondsInPart, secondsInStep) * one.Total) / whole.Total, 0, Highest);
    }
}

/// <summary>
/// How a video longer than its model makes in one go is made (M41): so many equal pieces, and the way to read a
/// finished piece's last frame, which only the page can (<c>video.js</c> <c>lastFrame</c>).
/// </summary>
/// <param name="Count">The pieces, 1 to <see cref="VideoClips.MaxParts"/>.</param>
/// <param name="LastFrame">
/// The last frame of a piece as the JPEG Continue the clip uses, at the clip's own size, or null when it could not be
/// read. Not asked for a video with sound (M40): its pieces go on from the last second as it is (<see cref="VideoLead"/>).
/// </param>
public sealed record VideoPieces(int Count, Func<VideoResult, Task<byte[]?>>? LastFrame);

/// <summary>
/// The Video section's Make tab while DOG.ai is open: the sentence, the first frame, the strip of tries and a clip
/// being made. All of it is in memory only (a singleton with no store): nothing here is written anywhere, and it is
/// gone after a restart or a lock. A clip reaches the disk only when the owner presses Keep
/// (<see cref="VideoTry.ToKeep"/>, then <see cref="IClipStore.AddAsync"/>).
/// </summary>
public sealed class VideoSession
{
    /// <summary>The most tries held at once. A clip is megabytes (3 to 20 MB); the oldest goes first, never the one shown.</summary>
    public const int Max = 4;

    // A clip is added from the thread that made it while the page may be drawing the strip. So the list is changed
    // only under _gate, and readers get a copy that never changes (Tries), as in ImagesSession.
    private readonly object _gate = new();
    private readonly List<VideoTry> _tries = [];
    private volatile IReadOnlyList<VideoTry> _shown = [];
    private volatile VideoTry? _selected;
    private int _number;
    private CancellationTokenSource? _cts;
    private int _run;

    /// <summary>Raised when the sentence, the frame, the tries or a clip in progress change. May come from a background thread.</summary>
    public event Action? Changed;

    /// <summary>What is typed in the sentence box. Never saved.</summary>
    public string Sentence { get; private set; } = "";

    /// <summary>The picture the next clip starts from, or null. Memory only.</summary>
    public VideoFrame? Frame { get; private set; }

    public void Type(string sentence)
    {
        if (Sentence == (sentence ?? "")) return;
        Sentence = sentence ?? "";
        Changed?.Invoke();
    }

    // ── "Write for me…" (M21 step 4): the helper's words, its choice and its last sentence, memory only ──

    /// <summary>What the owner typed in the helper's box (the words the sentence is written from). Never saved.</summary>
    public string HelperWords { get; private set; } = "";

    public void HelperSay(string words) => HelperWords = words ?? "";

    private bool? _helperFrame;

    /// <summary>
    /// True when the helper writes from the first frame: as the owner chose, else whenever a first frame is held.
    /// </summary>
    public bool HelperFromFrame => _helperFrame ?? Frame is not null;

    public void HelperFrom(bool frame)
    {
        if (_helperFrame == frame) return;
        _helperFrame = frame;
        Changed?.Invoke();
    }

    /// <summary>The helper's last sentence, until another is written or it is used. Memory only.</summary>
    public VideoDraft? HelperDraft { get; private set; }

    /// <summary>True when <see cref="HelperDraft"/> was written from the frame held: another frame lets it go.</summary>
    public bool HelperDraftFromFrame { get; private set; }

    public void HelperWrote(VideoDraft? draft, bool fromFrame = false)
    {
        HelperDraft = draft;
        HelperDraftFromFrame = draft is not null && fromFrame;
        Changed?.Invoke();
    }

    /// <summary>
    /// Holds the picture the next clip starts from (null lets it go). The "Animate…" buttons (M20 step 5) and Make one
    /// like this hand their picture over through here. A picture just held is shown large in place of the clip shown
    /// (<see cref="Shown"/>) until a clip is picked or made.
    /// </summary>
    public void Hold(VideoFrame? frame)
    {
        // A sentence the helper wrote from the frame held is not about another one.
        if (!ReferenceEquals(frame, Frame) && HelperDraftFromFrame) (HelperDraft, HelperDraftFromFrame) = (null, false);
        Frame = frame;
        FrameShown = frame is not null;
        Changed?.Invoke();
    }

    /// <summary>True while the picture just held is shown large in place of a clip; picking a try or a new clip ends it.</summary>
    public bool FrameShown { get; private set; }

    /// <summary>The try shown large on the stage: none while the first frame just held is shown, else <see cref="Selected"/>.</summary>
    public VideoTry? Shown => FrameShown && Frame is not null ? null : Selected;

    /// <summary>The tries, oldest first, as they are now: a list of its own that later changes do not touch.</summary>
    public IReadOnlyList<VideoTry> Tries => _shown;

    /// <summary>The try shown large: the one picked, else the newest.</summary>
    public VideoTry? Selected
    {
        get
        {
            var (all, picked) = (_shown, _selected);
            return picked is not null && all.Contains(picked) ? picked : all.LastOrDefault();
        }
    }

    /// <summary>True when the last clip added had to let an old try go.</summary>
    public bool Dropped { get; private set; }

    public bool IsMaking => _cts is not null;

    /// <summary>The engine's last report for the clip being made, or null before the first.</summary>
    public VideoProgress? Progress { get; private set; }

    /// <summary>The newest full-size preview (PNG) of the clip being made, or null.</summary>
    public byte[]? Preview { get; private set; }

    /// <summary>What the clip being made is expected to take, part by part; null when nothing is made.</summary>
    public VideoEstimate? Estimate { get; private set; }

    /// <summary>The request of the clip being made (of the piece, for a video made in pieces); null when nothing is made.</summary>
    public VideoRequest? Making { get; private set; }

    /// <summary>Which piece of how many is being made, for a video made in pieces (M41); null otherwise.</summary>
    public (int Number, int Of)? Piece { get; private set; }

    /// <summary>
    /// After a video in pieces was canceled or failed with at least one piece finished: the try that holds what was
    /// finished, joined. Null after anything else, and from the moment the next clip is asked for.
    /// </summary>
    public VideoTry? Unfinished { get; private set; }

    /// <summary>When the clip being made was asked for (UTC).</summary>
    public DateTime StartedAt { get; private set; }

    private VideoPart _part;
    private DateTime _partSince;
    // Set only for a model that draws in a handful of steps: when the step being drawn began (VideoBar.Share).
    private DateTime? _stepSince;
    private double _bar;

    /// <summary>
    /// The share of the clip being made that is done, from 0 to 0.99 (<see cref="VideoBar.Share"/>), never going back.
    /// The page asks again every second: decoding and encoding report nothing while they run.
    /// </summary>
    public double BarAt(DateTime now)
    {
        if (!IsMaking || Estimate is not { } estimate) return 0;
        var p = Progress;
        var share = VideoBar.ShareOf(estimate, Piece?.Number ?? 1, _part, p?.Step, p?.TotalSteps, (now - _partSince).TotalSeconds,
            _stepSince is { } since ? (now - since).TotalSeconds : null);
        if (share > _bar) _bar = share;
        return _bar;
    }

    public void Select(VideoTry shown)
    {
        _selected = shown;
        FrameShown = false;
        Changed?.Invoke();
    }

    /// <summary>Marks a try as kept, so Keep is not offered twice for it.</summary>
    public VideoTry Kept(VideoTry kept, long id) => Change(kept, t => t with { KeptId = id });

    /// <summary>Gives a try the still the page made from its first frame (the first one made stays).</summary>
    public VideoTry WithStill(VideoTry made, byte[] still) => Change(made, t => t.Still is null ? t with { Still = still } : t);

    /// <summary>A kept clip was removed: any try kept as that row is marked not kept again. True when a try was marked.</summary>
    public bool Unkept(long id)
    {
        var any = false;
        lock (_gate)
        {
            for (var i = 0; i < _tries.Count; i++)
            {
                if (_tries[i].KeptId != id) continue;
                var was = _tries[i];
                _tries[i] = was with { KeptId = null };
                if (ReferenceEquals(_selected, was)) _selected = _tries[i];
                any = true;
            }
            if (any) _shown = [.. _tries];
        }
        if (any) Changed?.Invoke();
        return any;
    }

    /// <summary>Lets every try go (nothing kept is touched).</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _tries.Clear();
            _selected = null;
            _shown = [];
        }
        Unfinished = null;
        Changed?.Invoke();
    }

    /// <summary>Stops the clip being made.</summary>
    public void Cancel() => _cts?.Cancel();

    /// <summary>
    /// Makes the clip <paramref name="request"/> asks for through the engine (the graphics-card coordinator in the app),
    /// with previews, and puts it into the strip as soon as it is done. Returns the new try. Cancel throws
    /// <see cref="OperationCanceledException"/>; a refusal or failure <see cref="VideoEngineException"/>.
    /// </summary>
    /// <remarks>
    /// <b>In pieces</b> (M41): <paramref name="request"/> is then the first piece's. Each later one starts from the last
    /// frame of the one before, with the same sentence, settings and LoRAs and the next seed up, and is joined to what
    /// is finished (<see cref="WebmJoin"/>) as soon as it is made; the strip gets one try. Every piece is its own call to
    /// the engine, so its own turn at the card, as a queue's clips are. <b>With sound</b> (M40) a later piece goes on
    /// from the last second of the one before, picture and sound, and no page is needed between two pieces. When a later piece is canceled or fails, what
    /// was finished goes into the strip by itself (<see cref="Unfinished"/>) and the exception still comes out.
    /// </remarks>
    /// <param name="estimate">What the page said before it started (the bar runs on it). For a video in pieces the first piece's is enough: the others are worked out from it.</param>
    /// <param name="pieces">How a video longer than the model makes in one go is made; null, or a count of 1, for a clip in one go.</param>
    /// <exception cref="InvalidOperationException">Another clip is being made, or the request has a problem.</exception>
    public async Task<VideoTry> MakeAsync(IVideoEngine engine, VideoModel model, VideoRequest request, VideoEstimate estimate, CancellationToken ct = default, VideoPieces? pieces = null)
    {
        if (request.Problems() is { Count: > 0 } problems) throw new InvalidOperationException(string.Join(" ", problems));
        var count = pieces?.Count ?? 1;
        // Whatever was left of the video before is in the strip, or was let go there: not held here any longer.
        Unfinished = null;
        if (count is < 1 or > VideoClips.MaxParts) throw new InvalidOperationException(VideoClips.TooManyParts);
        if (count > 1 && !request.Sound && pieces?.LastFrame is null) throw new InvalidOperationException(VideoPanels.LastFrameUnread);
        // A clip that starts from the last frame held continues the clip that frame ended.
        var continues = Frame is { Ended: { } ended } held && request.StartFrame is { } start
            && (ReferenceEquals(start, held.Bytes) || start.AsSpan().SequenceEqual(held.Bytes)) ? ended : null;
        var cts = Take(ct);
        var run = ++_run;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // What is finished of the video: the one clip, or the pieces so far as one file.
        VideoTry? done = null;
        try
        {
            // A piece of a video with sound says which it is: the first one's memory is judged by the longer ones that follow.
            if (request.Sound) request = request with { Piece = count > 1 ? new VideoPiece(1, count) : null };
            Estimate = estimate.Pieces is null ? estimate.InPieces(request, count) : estimate;
            StartedAt = DateTime.UtcNow;
            _bar = 0;
            var next = request;
            for (var number = 1; ; number++)
            {
                Piece = count > 1 ? (number, count) : null;
                var result = await MakePieceAsync(engine, model, next, run, number, cts.Token).ConfigureAwait(false);
                var made = next with { Seed = result.Seed, Preview = false, Piece = null };
                done = done is null ? new VideoTry(0, made, result, default, 0, Continues: continues, Asked: count) : Append(done, made, result);
                if (number == count) break;
                next = await NextPieceAsync(made, result, pieces!.LastFrame, cts.Token).ConfigureAwait(false);
                if (next.Sound) next = next with { Piece = new VideoPiece(number + 1, count) };
            }
            return Finish();
        }
        // Whatever stopped a later piece (Cancel, a refusal, the engine, a join): what was finished is not lost.
        catch (Exception) when (done is not null)
        {
            try
            {
                Finish(stopped: true);
            }
            catch (Exception)
            {
                // A listener that fails over the strip's change: what stopped the video is what must come out.
            }
            throw;
        }
        finally
        {
            Interlocked.CompareExchange(ref _cts, null, cts);
            cts.Dispose();
            (Progress, Preview, Estimate, Making, Piece, _part) = (null, null, null, null, null, VideoPart.None);
            Changed?.Invoke();
        }

        // Into the strip, once: from here it is not "finished and not yet shown" any more, whatever a listener does.
        VideoTry Finish(bool stopped = false)
        {
            var shown = done! with { Number = Interlocked.Increment(ref _number), Took = clock.Elapsed, Expected = Estimate?.Total ?? estimate.Total };
            done = null;
            if (stopped) Unfinished = shown;
            Add(shown);
            return shown;
        }
    }

    /// <summary>One call to the engine: a whole clip, or one piece of a video.</summary>
    private async Task<VideoResult> MakePieceAsync(IVideoEngine engine, VideoModel model, VideoRequest request, int run, int number, CancellationToken ct)
    {
        Making = request;
        (_part, _partSince, Progress, Preview) = (VideoPart.None, DateTime.UtcNow, null, null);
        _stepSince = null;
        Changed?.Invoke();
        // A model with two experts reports its steps twice: they are counted as one (M37 step 4).
        var experts = VideoExpertSteps.For(request);
        var reporter = new Reporter(raw =>
        {
            // A late report, after the clip finished or another began, is about something else.
            if (run != _run || _cts is null || (Piece?.Number ?? 1) != number) return;
            var p = experts?.Of(raw) ?? raw;
            var part = VideoBar.PartOf(p.Stage);
            if (part != _part)
            {
                (_part, _partSince) = (part, DateTime.UtcNow);
                // Waiting and making room come before the estimate starts: the bar starts again from nothing. (A later
                // piece waits with the pieces before it done: the bar stands there.)
                if (part == VideoPart.None && number == 1) _bar = 0;
                if (experts is not null) _stepSince = part == VideoPart.Drawing ? DateTime.UtcNow : null;
            }
            else if (experts is not null && part == VideoPart.Drawing && p.Step != Progress?.Step) _stepSince = DateTime.UtcNow;
            Progress = p;
            if (p.Preview is { } preview) Preview = preview;
            Changed?.Invoke();
        });
        return await engine.MakeAsync(model, request with { Preview = true }, reporter, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The request of the piece after this one: the same clip from this one's last frame, with the next seed up. The
    /// frame is read in the page and checked as Continue the clip's is (<see cref="VideoContinue"/>). With sound (M40) it
    /// goes on from this one's last second instead, which DOG.ai cuts out of the file by itself.
    /// </summary>
    private async Task<VideoRequest> NextPieceAsync(VideoRequest made, VideoResult result, Func<VideoResult, Task<byte[]?>>? lastFrame, CancellationToken ct)
    {
        (_part, _partSince, Progress, Preview) = (VideoPart.None, DateTime.UtcNow, new VideoProgress(made.Sound ? VideoStages.NextPieceWithSound : VideoStages.NextPiece), null);
        _stepSince = null;
        Changed?.Invoke();
        ct.ThrowIfCancellationRequested();
        if (made.Sound)
        {
            var lead = VideoLead.After(result.Webm, result.SoundEnd, out var unread) ?? throw new InvalidOperationException(unread);
            return made with { StartFrame = null, Lead = lead, Seed = NextSeed(made.Seed) };
        }
        // The page may be gone before it answers: a cancel (leaving it is one) does not wait for it.
        var frame = await lastFrame!(result).WaitAsync(ct).ConfigureAwait(false);
        var (next, problem) = VideoContinue.Of(made, frame, VideoPanels.FromTryEnd);
        if (next is null) throw new InvalidOperationException(problem);
        return made with { StartFrame = next.Frame.Bytes, Seed = NextSeed(made.Seed) };
    }

    /// <summary>The seed a video's next piece is made from: one up, and after the highest the first again.</summary>
    public static long NextSeed(long seed) => seed >= SeedChoice.Highest || seed < 0 ? 0 : seed + 1;

    /// <summary>The finished pieces and one more, as one file, checked as a joined clip is before it is shown.</summary>
    private static VideoTry Append(VideoTry done, VideoRequest made, VideoResult result)
    {
        var parts = done.Parts + 1;
        return done with { Result = JoinedFile(done.Result.Webm, done.Result.Sound, result, made.Frames, parts) with { Seed = done.Result.Seed }, Parts = parts, LastPiece = made };
    }

    /// <summary>A file and the clip that continues it as one, with what a kept joined clip must be asked of it first.</summary>
    /// <param name="frames">The frames of one part.</param>
    /// <param name="parts">How many parts the two hold together.</param>
    /// <param name="firstSound">
    /// The first file's sound (M40), or null when it has none. Two sounds are joined (<see cref="ClipSound.Join"/>); where
    /// only one of the two has any, the other's part is silence.
    /// </param>
    /// <exception cref="InvalidOperationException">They cannot be joined; the message says why, in words.</exception>
    private static VideoResult JoinedFile(byte[] first, ClipSound? firstSound, VideoResult second, int frames, int parts)
    {
        var joined = WebmJoin.Join(first, second.Webm, out var why) ?? throw new InvalidOperationException(why);
        if (VideoClips.Problem(joined, second.Width, second.Height, frames, parts) is { } wrong) throw new InvalidOperationException(wrong);
        // The check above has said it: the joined file is the clips' size and holds exactly their frames.
        var total = VideoClips.FramesOf(frames, parts);
        ClipSound? sound = null;
        if (firstSound is not null || second.Sound is not null)
        {
            var before = total - second.Frames + 1; // the two share a frame
            sound = ClipSound.Join(firstSound ?? ClipSound.Silence(before, second.Fps), second.Sound ?? ClipSound.Silence(second.Frames, second.Fps), ClipSound.LastFrameAt(before, second.Fps));
            if (sound.Problem(total, second.Fps) is { } unsound) throw new InvalidOperationException(unsound);
        }
        return second with { Webm = joined, Frames = total, Sound = sound };
    }

    // ── "Join with the clip before" (M22): two clips in one file, a new try beside them ──

    /// <summary>
    /// Why <paramref name="made"/> cannot be joined with the clip it continues, in words, or null when it can: it
    /// continues nothing DOG.ai knows of, a clip is being made, the clip before is gone (let go from the strip, or
    /// the kept video removed), the two are not the same size or length, or together they would hold more than
    /// <see cref="VideoClips.MaxParts"/> clips.
    /// </summary>
    /// <param name="kept">
    /// For a clip that continues a kept video (<see cref="VideoBefore.Kept"/>): that row as the store has it now
    /// (its facts are enough here), or null when it has been removed. Not needed for one that continues a try.
    /// </param>
    public string? JoinProblem(VideoTry made, Clip? kept = null) => Before(made, kept, needVideo: false).Problem;

    /// <summary>
    /// Said before Join (M40 step 3) when one of the two clips has sound and the other hasn't: the part without is
    /// silent in the joined video. Null when they can't be joined, or both or neither have sound. A kept clip may be
    /// read without its sound (its facts say whether it has one).
    /// </summary>
    public string? JoinSoundLine(VideoTry made, Clip? kept = null)
    {
        if (made.Continues is not { } before || JoinProblem(made, kept) is not null) return null;
        var beforeSound = before.Try is { } number ? _shown.FirstOrDefault(t => t.Number == number)?.Result.Sound is not null : kept?.HasSound == true;
        return VideoSound.JoinLine(beforeSound, made.Result.Sound is not null);
    }

    /// <summary>
    /// Joins <paramref name="made"/> with the clip it continues into one file (<see cref="WebmJoin"/>: nothing is
    /// decoded, nothing is sent anywhere) and puts the result into the strip as <b>a new try beside the two</b>, which
    /// stay as they are. The new try is shown; its request is <paramref name="made"/>'s (the last part's: the last
    /// piece's, when <paramref name="made"/> is a video made in pieces), it holds
    /// both clips' parts, and it remembers what the clip before continued. The joined file is checked as a kept one
    /// is before it gets there.
    /// </summary>
    /// <param name="kept">For a clip that continues a kept video: that row, read with its video.</param>
    /// <exception cref="InvalidOperationException">It cannot be joined; the message says why, in words.</exception>
    public VideoTry Join(VideoTry made, Clip? kept = null)
    {
        var (problem, first, before) = Before(made, kept, needVideo: true);
        if (problem is not null || first is null) throw new InvalidOperationException(problem ?? VideoPanels.JoinKeptGone);
        var parts = before.Parts + made.Parts;
        var last = made.LastPart;
        // What a kept clip must be, asked before it is shown.
        var joined = JoinedFile(first, before.Sound, made.Result, last.Frames, parts) with { Seed = made.InPieces ? last.Seed : made.Result.Seed };
        var next = new VideoTry(Interlocked.Increment(ref _number), last, joined,
            TimeSpan.Zero, 0, KeptId: null, Still: before.Still, Continues: before.Continues, Parts: parts);
        // Draw may have been pressed meanwhile: nothing is put into the strip under a clip being made.
        if (!Add(next, unlessMaking: true)) throw new InvalidOperationException(VideoPanels.JoinWhileMaking);
        return next;
    }

    /// <summary>The clip <paramref name="made"/> continues, as joining needs it, or why there is none to join with.</summary>
    private (string? Problem, byte[]? Video, (int Parts, byte[]? Still, VideoBefore? Continues, ClipSound? Sound) Before) Before(VideoTry made, Clip? kept, bool needVideo)
    {
        if (made.Continues is not { } before) return (VideoPanels.JoinNothing, null, default);
        if (IsMaking) return (VideoPanels.JoinWhileMaking, null, default);
        byte[]? video;
        int width, height, frames, fps, parts;
        byte[]? still;
        VideoBefore? earlier;
        VideoModelKind model;
        string? checkpoint;
        ClipSound? sound;
        if (before.Try is { } number)
        {
            if (_shown.FirstOrDefault(t => t.Number == number) is not { } held) return (VideoPanels.JoinBeforeGone, null, default);
            (video, width, height, frames, fps, parts, still, earlier) =
                (held.Result.Webm, held.Result.Width, held.Result.Height, held.Request.Frames, held.Result.Fps, held.Parts, held.Still, held.Continues);
            model = held.Request.Kind;
            checkpoint = held.Request.Checkpoint;
            sound = held.Result.Sound;
        }
        else
        {
            if (kept is null || kept.Id != before.Kept || (needVideo && (kept.Video is null || (kept.HasSound && kept.Sound is null)))) return (VideoPanels.JoinKeptGone, null, default);
            // A kept row does not remember what it continued.
            (video, width, height, frames, fps, parts, still, earlier) = (kept.Video, kept.Width, kept.Height, kept.Frames, kept.Fps, kept.Parts, kept.Still, null);
            model = kept.Kind;
            checkpoint = kept.ToRequest().Checkpoint;
            sound = kept.Sound is { } wav ? new ClipSound(wav) : null;
        }
        // Two models' clips run at different frames a second (M37): said by name before the size or the length.
        if (model != made.Request.Kind) return (VideoPanels.JoinOtherModel(model, made.Request.Kind), null, default);
        // Two checkpoints of one kind are two models of one length (M38 step 5): joined clips are of one checkpoint.
        if (!string.Equals(checkpoint is null ? null : ImageModelCatalog.Normalise(checkpoint), made.Request.Checkpoint is { } c ? ImageModelCatalog.Normalise(c) : null, StringComparison.OrdinalIgnoreCase))
            return (VideoPanels.JoinOtherCheckpoint, null, default);
        if (width != made.Result.Width || height != made.Result.Height)
            return (VideoPanels.JoinOtherSize(width, height, made.Result.Width, made.Result.Height), null, default);
        if (frames != made.Request.Frames || fps != made.Result.Fps) return (VideoPanels.JoinOtherLength, null, default);
        if (parts + made.Parts > VideoClips.MaxParts) return (VideoPanels.JoinTooMany(parts + made.Parts), null, default);
        return (null, video, (parts, still, earlier, sound));
    }

    private CancellationTokenSource Take(CancellationToken ct)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (Interlocked.CompareExchange(ref _cts, cts, null) is null) return cts;
        cts.Dispose();
        throw new InvalidOperationException("A video is already being made.");
    }

    /// <summary>
    /// Changes the try as it is now and returns it. Found by its number, not by reference: the caller may hold the
    /// record from before another change (its still arrived while Keep was pressed), and a change made to that old
    /// record would be lost, leaving the clip in the strip unmarked. A try that was let go meanwhile is changed and
    /// handed back without being put back.
    /// </summary>
    private VideoTry Change(VideoTry was, Func<VideoTry, VideoTry> change)
    {
        VideoTry now;
        lock (_gate)
        {
            var index = _tries.FindIndex(t => t.Number == was.Number);
            if (index < 0) return change(was);
            var current = _tries[index];
            now = change(current);
            if (ReferenceEquals(now, current)) return now;
            _tries[index] = now;
            if (_selected?.Number == now.Number) _selected = now;
            _shown = [.. _tries];
        }
        Changed?.Invoke();
        return now;
    }

    /// <param name="unlessMaking">For a joined try: not added (false) when a clip is being made at the moment it would go in.</param>
    private bool Add(VideoTry next, bool unlessMaking = false)
    {
        lock (_gate)
        {
            if (unlessMaking && IsMaking) return false;
            Dropped = false;
            _tries.Add(next);
            while (_tries.Count > Max && _tries.FindIndex(t => !ReferenceEquals(t, next) && !ReferenceEquals(t, _selected)) is var i and >= 0)
            {
                _tries.RemoveAt(i);
                Dropped = true;
            }
            _selected = next;
            _shown = [.. _tries];
            FrameShown = false;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Reports straight through (no captured context): the page switches to its renderer itself.</summary>
    private sealed class Reporter(Action<VideoProgress> report) : IProgress<VideoProgress>
    {
        public void Report(VideoProgress value) => report(value);
    }
}

/// <summary>The controls the Video section remembers: never the sentence or the first frame.</summary>
/// <param name="Seed">Null: a new seed for every clip. Held only while DOG.ai runs (M28): at every start it is new.</param>
/// <param name="Faster">The choice "Faster" (<see cref="VideoRequest.Faster"/>): off unless the owner chose it.</param>
/// <param name="Model">
/// The video model chosen in the side panel's Model group (M37 step 4; last, with the 5B as its default, so controls
/// from before are what they were). The page uses it only while that model's files are on this PC.
/// </param>
/// <param name="Checkpoint">
/// With a checkpoint kind (M38 step 5: LTX-2.3), the checkpoint chosen, by its path inside the checkpoints folder;
/// null otherwise. Each checkpoint is listed under Model by itself.
/// </param>
/// <param name="Seconds">How long the video is (M41), one of the lengths <paramref name="Model"/> offers (<see cref="VideoLengths"/>). Remembered per model.</param>
/// <param name="Sound">
/// The Sound switch (M40 step 3): on by default, remembered. Only a model that makes sound uses it, with a checkpoint
/// that holds sound parts (<see cref="VideoSound.On"/>); the 5B and the 14B never show it and their clips are silent.
/// </param>
public sealed record VideoControls(VideoQuality Quality = VideoQuality.Quick, PictureShape Shape = PictureShape.Wide, long? Seed = null, bool Faster = false,
    VideoModelKind Model = VideoModelKind.Wan22Ti2v5B, string? Checkpoint = null, int Seconds = VideoLengths.Default, bool Sound = true);

/// <summary>
/// The Video section's remembered controls (document <see cref="Key"/>; a singleton, loaded at start), as
/// <see cref="ImagesMemory"/> remembers the Images section's. Never the sentence, the frame or a clip.
/// </summary>
public sealed class VideoChoices(Models.IDocumentStore? documents = null)
{
    public const string Key = "video";

    private VideoControls _controls = new();

    /// <summary>The LoRAs in use per model, by the model's name. Each list is handed out as it is and replaced, never changed.</summary>
    private Dictionary<string, IReadOnlyList<VideoLoraUse>> _loras = new(StringComparer.Ordinal);

    /// <summary>The length chosen per model, by the model's name: only the ones that are not five seconds. Replaced, never changed.</summary>
    private Dictionary<string, int> _lengths = new(StringComparer.Ordinal);

    public event Action? Changed;

    public VideoControls Controls => _controls;

    /// <summary>
    /// The LoRAs in use with a model (M37 step 4), in the order they were taken: each by its path inside the video LoRA
    /// folder and its strength, nothing else. Remembered per model, so choosing the other model never undoes them.
    /// </summary>
    public IReadOnlyList<VideoLoraUse> LorasFor(VideoModelKind model) => _loras.GetValueOrDefault(model.ToString()) ?? [];

    /// <summary>The length chosen with a model (M41), in seconds; five when none was. Remembered per model, as its LoRAs are: each has its own lengths.</summary>
    public int SecondsFor(VideoModelKind model) => _lengths.TryGetValue(model.ToString(), out var seconds) ? VideoLengths.Held(model, seconds) : VideoLengths.Default;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (documents is null) return;
        var doc = await documents.LoadAsync<VideoDocument>(Key, ct);
        _lengths = CleanLengths(doc);
        _controls = Clean(doc);
        _controls = _controls with { Seconds = SecondsFor(_controls.Model) };
        _loras = CleanLoras(doc);
        Changed?.Invoke();
    }

    /// <summary>
    /// Remembers the controls. Quality, shape, Faster, the model and its length are written to the document; the seed is held only
    /// while DOG.ai runs (M28, the owner's decision 2026-11-21: every start begins on New seed).
    /// </summary>
    public async Task SaveAsync(VideoControls controls, CancellationToken ct = default)
    {
        var clean = Clean(new VideoDocument { Quality = controls.Quality, Shape = controls.Shape, Faster = controls.Faster, Model = controls.Model.ToString(), Checkpoint = controls.Checkpoint, Sound = controls.Sound ? null : false }) with
        {
            Seed = controls.Seed is >= 0 and <= SeedChoice.Highest ? controls.Seed : null,
        };
        clean = clean with { Seconds = VideoLengths.Held(clean.Model, controls.Seconds) };
        if (clean == _controls) return;
        var written = (clean with { Seed = null }) != (_controls with { Seed = null });
        _controls = clean;
        if (SecondsFor(clean.Model) != clean.Seconds)
        {
            var lengths = new Dictionary<string, int>(_lengths, StringComparer.Ordinal);
            if (clean.Seconds == VideoLengths.Default) lengths.Remove(clean.Model.ToString());
            else lengths[clean.Model.ToString()] = clean.Seconds;
            _lengths = lengths;
        }
        if (written) await WriteAsync(ct);
        Changed?.Invoke();
    }

    /// <summary>
    /// Remembers a length for a model without choosing that model (M41 step 4, from the review): the Length slider on a
    /// page that shows another model than the one chosen (the chosen one's files are not here) must not make the shown
    /// one the choice. For the model chosen, <see cref="SaveAsync"/> with the controls does the same.
    /// </summary>
    public async Task SetSecondsAsync(VideoModelKind model, int seconds, CancellationToken ct = default)
    {
        seconds = VideoLengths.Held(model, seconds);
        if (model == _controls.Model)
        {
            await SaveAsync(_controls with { Seconds = seconds }, ct);
            return;
        }
        if (SecondsFor(model) == seconds) return;
        var lengths = new Dictionary<string, int>(_lengths, StringComparer.Ordinal);
        if (seconds == VideoLengths.Default) lengths.Remove(model.ToString());
        else lengths[model.ToString()] = seconds;
        _lengths = lengths;
        await WriteAsync(ct);
        Changed?.Invoke();
    }

    /// <summary>
    /// Remembers the LoRAs in use with a model. A path that could leave the LoRA folder, a strength outside what a
    /// clip takes and a LoRA listed twice are left out.
    /// </summary>
    public async Task SetLorasAsync(VideoModelKind model, IReadOnlyList<VideoLoraUse> loras, CancellationToken ct = default)
    {
        var clean = CleanUses(loras);
        if (LorasFor(model).SequenceEqual(clean)) return;
        var next = new Dictionary<string, IReadOnlyList<VideoLoraUse>>(_loras, StringComparer.Ordinal);
        if (clean.Count == 0) next.Remove(model.ToString());
        else next[model.ToString()] = clean;
        _loras = next;
        await WriteAsync(ct);
        Changed?.Invoke();
    }

    /// <summary>The whole document every time: a save of one part must not drop the other (the controls, the LoRAs of each model).</summary>
    private async Task WriteAsync(CancellationToken ct)
    {
        if (documents is null) return;
        await documents.SaveAsync(Key, new VideoDocument
        {
            Quality = _controls.Quality,
            Shape = _controls.Shape,
            Faster = _controls.Faster,
            Model = _controls.Model.ToString(),
            Checkpoint = _controls.Checkpoint,
            // On is the default (M40 step 3): only "off" is written, so a document from before reads as on.
            Sound = _controls.Sound ? null : false,
            Lengths = _lengths.Count == 0 ? null : new(_lengths),
            Loras = _loras.Count == 0 ? null : _loras.ToDictionary(p => p.Key, p => p.Value.Select(u => new VideoLoraChoice { Path = u.Path, Strength = u.Strength }).ToList()),
        }, ct);
    }

    /// <summary>What was read, with anything this class could not have written left out. Never a seed (see <see cref="SaveAsync"/>).</summary>
    private static VideoControls Clean(VideoDocument? doc)
    {
        if (doc is null) return new();
        var model = Enum.TryParse<VideoModelKind>(doc.Model, out var m) && Enum.IsDefined(m) ? m : VideoModelKind.Wan22Ti2v5B;
        // A checkpoint is kept only as a path inside its folder (M38 step 5), and also while another model is chosen,
        // so going back to LTX-2.3 goes back to that checkpoint. A request of another model never names it.
        var checkpoint = VideoKind.IsCheckpointName(doc.Checkpoint) ? ImageModelCatalog.Normalise(doc.Checkpoint!) : null;
        return new(
            Enum.IsDefined(doc.Quality) ? doc.Quality : VideoQuality.Quick,
            Enum.IsDefined(doc.Shape) ? doc.Shape : PictureShape.Wide,
            null,
            doc.Faster,
            model,
            checkpoint,
            Sound: doc.Sound ?? true);
    }

    private static Dictionary<string, int> CleanLengths(VideoDocument? doc)
    {
        var clean = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, seconds) in doc?.Lengths ?? [])
        {
            if (!Enum.TryParse<VideoModelKind>(name, out var model) || !Enum.IsDefined(model)) continue;
            if (VideoLengths.Held(model, seconds) is var held and not VideoLengths.Default) clean[model.ToString()] = held;
        }
        return clean;
    }

    private static Dictionary<string, IReadOnlyList<VideoLoraUse>> CleanLoras(VideoDocument? doc)
    {
        var clean = new Dictionary<string, IReadOnlyList<VideoLoraUse>>(StringComparer.Ordinal);
        foreach (var (name, list) in doc?.Loras ?? [])
        {
            if (!Enum.TryParse<VideoModelKind>(name, out var model) || !Enum.IsDefined(model) || list is null) continue;
            var uses = CleanUses([.. list.Where(c => c?.Path is not null).Select(c => new VideoLoraUse(c.Path!, c.Strength))]);
            if (uses.Count > 0) clean[model.ToString()] = uses;
        }
        return clean;
    }

    private static IReadOnlyList<VideoLoraUse> CleanUses(IReadOnlyList<VideoLoraUse> loras)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clean = new List<VideoLoraUse>();
        foreach (var use in loras)
        {
            var path = ImageModelCatalog.Normalise(use.Path ?? "");
            // Never a full path: a LoRA is named inside the video LoRA folder, as a kept clip names it.
            if (!ImageRequest.IsSafeRelativePath(path) || !path.EndsWith(VideoLoras.Extension, StringComparison.OrdinalIgnoreCase)) continue;
            if (double.IsNaN(use.Strength) || use.Strength <= 0 || use.Strength > VideoLoras.MaxStrength) continue;
            if (seen.Add(path)) clean.Add(new VideoLoraUse(path, use.Strength));
        }
        return clean;
    }

    /// <summary>
    /// What is saved: the controls and, per model, the LoRAs in use (paths inside the LoRA folder and strengths). No
    /// seed, no sentence and no picture. A document from before M21 has no Faster and reads off; one from before M28
    /// may hold a seed, an unknown field now, left out when read and gone at the next save; one from before M37 has
    /// no model and no LoRAs and reads as the 5B with none; one from before M41 has no lengths and reads five seconds.
    /// </summary>
    public sealed class VideoDocument
    {
        public VideoQuality Quality { get; set; }
        public PictureShape Shape { get; set; } = PictureShape.Wide;
        public bool Faster { get; set; }

        /// <summary>The model chosen, by its <see cref="VideoModelKind"/> name.</summary>
        public string? Model { get; set; }

        /// <summary>With a checkpoint kind (M38 step 5), the checkpoint chosen, by its path inside the checkpoints folder.</summary>
        public string? Checkpoint { get; set; }

        /// <summary>The length chosen per model, by the model's name (M41); a model at five seconds is not listed.</summary>
        public Dictionary<string, int>? Lengths { get; set; }

        /// <summary>The Sound switch (M40 step 3): null for on, the default, so a document from before reads as on; false for off.</summary>
        public bool? Sound { get; set; }

        /// <summary>The LoRAs in use per model, by the model's name.</summary>
        public Dictionary<string, List<VideoLoraChoice>>? Loras { get; set; }
    }

    /// <summary>One LoRA in use as the document keeps it.</summary>
    public sealed class VideoLoraChoice
    {
        public string? Path { get; set; }
        public double Strength { get; set; } = 1;
    }
}

/// <summary>The Video section's places, fold ids and wording, so the screens stay consistent and the rules can be tested.</summary>
public static class VideoPanels
{
    /// <summary>The Create tab's address.</summary>
    public const string Address = "video";

    /// <summary>The Kept videos tab's address (a second route of the same page, so a clip being made goes on while it is open).</summary>
    public const string KeptAddress = "video/kept";

    /// <summary>The two tabs in the header, as (address, title).</summary>
    public static readonly IReadOnlyList<(string Id, string Title)> Tabs = [(Address, "Create"), (KeptAddress, "Saved videos")];

    /// <summary>The short note in the side panel of the Kept videos tab (in place of the controls).</summary>
    public const string KeptAbout = "Saved videos stay in DOG.ai, locked with the rest of your data. Only **Export** takes one out.";

    // Where a first frame came from, as the Create tab says it ("From a kept picture · Wide · 1216 × 832").
    public const string FromFile = "a file", FromTry = "a picture in Images", FromKeptPicture = "a saved picture",
        FromPortrait = "the portrait", FromStory = "a story picture", FromChat = "a chat picture", FromKeptVideo = "the saved video";

    // Continue the clip (M21): the last frame of a clip, as the first frame of the next ("From the end of the clip before · Wide · 960 × 640").
    public const string FromTryEnd = "the end of the clip before", FromKeptVideoEnd = "the end of the saved video";

    /// <summary>Where a picture that had to be cut came from: "a kept picture, cut to wide".</summary>
    public static string CutFrom(string from, PictureShape shape) => $"{from}, cut to {shape.ToString().ToLowerInvariant()}";

    /// <summary>The note on the Create tab after a picture was handed over to start a clip.</summary>
    public static string Arrived(VideoFrame frame) => frame.Continues
        ? $"The next clip will start from {frame.From}. Change the sentence below to say what happens next, then press **Generate**."
        : $"The clip will start from {frame.From}. Say below what moves, then press **Generate**.";

    /// <summary>
    /// Said while the last frame of a clip is held as the next clip's first frame. The M21 trial, three continuations
    /// in a row: fine detail fell by a tenth after one, a quarter after two and a third after three, by which time
    /// the character had become another animal in the same jacket; and the same sentence made the same motion again
    /// (a head went on turning until it hung).
    /// </summary>
    public const string Continuation =
        "Each continued clip is a little softer than the one before and drifts further from the first picture. After two, it shows. " +
        "Change the sentence, or the clip repeats the same motion.";

    /// <summary>The line under the first frame held: what a continuation costs, else that a clip follows its first frame loosely.</summary>
    public static string AboutFrame(VideoFrame frame) => frame.Continues ? Continuation : FollowsLoosely;

    /// <summary>
    /// The line under the grid: "3 kept videos", "30 kept videos · showing 24", or what it says when there is nothing.
    /// </summary>
    public static string KeptCount(int total, int shown)
    {
        if (total <= 0) return "No saved videos yet. Clips you save on the **Create** tab show here.";
        var count = total.ToString("N0", CultureInfo.InvariantCulture);
        var head = total == 1 ? "1 saved video" : $"{count} saved videos";
        return shown < total ? $"{head} · showing {shown.ToString("N0", CultureInfo.InvariantCulture)}" : head;
    }

    /// <summary>
    /// The facts of a kept clip in its large view: "960 × 640 · 5 s · Quick · seed 123 · from a picture · 2.4 MB · kept
    /// 17 Nov 2026, 14:03". <paramref name="keptLocal"/> is when it was kept, in local time.
    /// </summary>
    /// <param name="catalog">Where the owner's names for LoRAs are kept; without it a LoRA goes by its file's name.</param>
    /// <param name="checkpoints">The owner's names for checkpoints (M38 step 5); without it a checkpoint goes by its file's name.</param>
    public static string KeptMeta(Clip c, DateTime keptLocal, VideoLoraCatalog? catalog = null, VideoCheckpointNames? checkpoints = null)
    {
        var request = c.ToRequest();
        var parts = new List<string>
        {
            $"{c.Width} × {c.Height}",
            Length(c.Played),
        };
        if (c.Joined) parts.Add(ClipsJoined(c.Parts));
        else if (c.InPieces) parts.Add(InPiecesFact(c.Parts));
        // A model with one level is named; the 5B's clips say their quality, which only it has.
        if (VideoKinds.Of(c.Kind) is { } kind) parts.Add(ModelName(kind, request.Checkpoint, checkpoints));
        else if (request.Level is { } level) parts.Add(level.Quality.ToString());
        if (c.HasSound) parts.Add(VideoSound.Fact);
        if (c.Faster) parts.Add(FasterName);
        if (VideoLoraNames.Facts(request.Loras, catalog) is { } loras) parts.Add(loras);
        parts.Add("seed " + c.Seed.ToString(CultureInfo.InvariantCulture));
        // A joined clip's first frame in the row is its last part's: the end of the clip before, not a picture it began with.
        if (c.HasStartFrame && !c.Joined) parts.Add("from a picture");
        parts.Add((c.VideoBytes / 1_000_000.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB");
        parts.Add("saved " + keptLocal.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture));
        return string.Join(" · ", parts);
    }

    /// <summary>The note on the Create tab after Make one like this.</summary>
    /// <param name="sameLoras">False when the LoRAs put back are not the clip's own list anymore (one is gone, or its files are matched another way now): Keep then gives the clip's seed, not the same clip.</param>
    /// <param name="leftOut">The LoRAs of the clip that are not used, by the names shown, each with whether its file is gone (else it was made for the other model).</param>
    /// <param name="soundPossible">False when the checkpoint put back holds no sound parts: a clip kept silent then can't be made with its sound (step 4, from the review).</param>
    public static string PutBack(VideoLike like, bool betterOffered, bool sameLoras = true, IReadOnlyList<(string Name, bool Gone)>? leftOut = null, bool soundPossible = true)
    {
        var kind = VideoKinds.Of(like.Controls.Model);
        var things = new List<string> { "sentence" };
        if (like.Frame is not null) things.Add("first frame");
        things.Add(kind is null ? "quality" : "model");
        things.Add("shape");
        // The length goes back only when the model offers it; else the nearest is set, and said (M41 step 4).
        if (like.SameLength) things.Add("length");
        if (like.Loras is { Count: > 0 }) things.Add("LoRAs");
        var what = VideoDownloads.Join(things);
        var faster = like.Controls.Faster && kind is null ? ", with **Faster** and a new seed" : ", with a new seed";
        var quick = kind is null && like.Controls.Quality == VideoQuality.Better && !betterOffered;
        // The seed is not put back (M28): it is offered, one press on Keep away.
        var keep = like.Seed >= 0 ? $" Press **Same seed** under **Seed** for its own seed ({like.Seed.ToString(CultureInfo.InvariantCulture)})." : "";
        // A clip kept silent by a model that makes sound (M40 step 3) comes back with the same picture and its sound.
        var left = LeftOut(leftOut) + (like.Sound == false && soundPossible && like.Seed >= 0 && !like.Joined && sameLoras && like.SameLength ? VideoSound.PutBackSilent : "");
        // A video whose last piece was canceled has a length no model offers (M41): the nearest shorter is put back.
        var length = like.SameLength ? "" : $" **Length** is set to {SecondsWords(like.Controls.Seconds)}, the nearest length this model makes.";
        // A joined clip keeps only its last part's request (the owner's decision, 2026-11-18): that is what comes back.
        // A video DOG.ai made in pieces comes back whole (M41), so it is said like any clip.
        if (like.Joined)
            return $"The saved video is {ClipsJoined(like.Parts)}, and only its last clip can be made again. That clip’s {what} are back{faster}. " +
                (quick ? "It was made at **Better**, which this card can’t make, so **Generate** makes a clip like its last one at **Quick**, not the whole video."
                    : "**Generate** makes a clip like its last one, not the whole video.") + length + keep + left;
        return $"The saved video’s {what} are back{faster}. " +
            (quick ? "It was made at **Better**, which this card can’t make, so **Generate** makes a clip like it at **Quick**." : "**Generate** makes another clip like it.") + length +
            (quick || like.Seed < 0 || !sameLoras || !like.SameLength || LeftOut(leftOut).Length > 0 ? keep : $" Press **Same seed** under **Seed** for the same clip (seed {like.Seed.ToString(CultureInfo.InvariantCulture)}).") + left;
    }

    /// <summary>
    /// What is said of a clip's LoRAs that are not used after a put-back (M37 step 4): the ones whose file is gone,
    /// then the ones made for the other model. They stay in the list, shown as such, and are never sent. A name is
    /// the owner's own, so it is filled in as a value.
    /// </summary>
    public static string LeftOut(IReadOnlyList<(string Name, bool Gone)>? leftOut)
    {
        if (leftOut is not { Count: > 0 }) return "";
        var said = "";
        foreach (var gone in new[] { true, false })
        {
            var names = leftOut.Where(l => l.Gone == gone).Select(l => DogAI.Core.Text.ScreenNames.Value(l.Name)).ToList();
            if (names.Count == 0) continue;
            var one = names.Count == 1;
            said += $" The {(one ? "LoRA" : "LoRAs")} {VideoDownloads.Join(names)} " + (gone
                ? $"{(one ? "isn’t" : "aren’t")} in the video LoRA folder anymore, so DOG.ai leaves {(one ? "it" : "them")} out."
                : $"{(one ? "was" : "were")} made for another video model, so DOG.ai leaves {(one ? "it" : "them")} out.");
        }
        return said;
    }

    /// <summary>Why Make one like this cannot put a clip back: the model it was made with is not on this PC.</summary>
    public static string ModelNotHere(VideoModelKind model) =>
        $"This video was made with {VideoKinds.TitleOf(model)}, which isn’t on this PC. Get it in {DogAI.Core.Text.ScreenNames.Name(Models.ModelsPlaces.GetVideoName)}.";

    /// <summary>Why Make one like this cannot put back a clip of a checkpoint that is not in the folder anymore (M38 step 5). The name is the owner's.</summary>
    public static string CheckpointNotHere(string name) =>
        $"This video was made with the checkpoint {DogAI.Core.Text.ScreenNames.Value(name)}, which isn’t in the video checkpoints folder anymore. DOG.ai can’t download a checkpoint, so it can’t make one like it.";

    // ── A video made in pieces (M41) ──

    /// <summary>"Piece 2 of 3", before what that piece is doing.</summary>
    public static string PieceOf((int Number, int Of) piece) =>
        $"Piece {piece.Number.ToString(CultureInfo.InvariantCulture)} of {piece.Of.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>How much of a video in pieces was finished: "5 of the 15 seconds".</summary>
    public static string FinishedOf(VideoTry t)
    {
        string Played(int pieces) => VideoLengths.PlayedSeconds(t.Request.Frames, t.Request.Fps, pieces).ToString("0.#", CultureInfo.InvariantCulture);
        return $"{Played(t.Parts)} of the {Played(t.Asked)} seconds";
    }

    /// <summary>Added to why a video in pieces ended early: what there is of it.</summary>
    public static string FinishedPart(VideoTry t) => $"The first {FinishedOf(t)} were finished.";

    /// <summary>The note on the Create tab beside it: where that part is.</summary>
    public static string FinishedNote(VideoTry t) => FinishedPart(t) + " They’re in the strip as a clip.";

    /// <summary>Why the next piece can't be made: nothing reads the last frame, or it could not be read.</summary>
    public const string LastFrameUnread = "The clip’s last frame couldn’t be read.";

    /// <summary>"in 3 pieces", in the facts of a video DOG.ai made in pieces.</summary>
    public static string InPiecesFact(int pieces) => $"in {pieces.ToString(CultureInfo.InvariantCulture)} pieces";

    // ── The Length group (M41 step 4) ──

    /// <summary>"8 seconds": a length as the Length group says it.</summary>
    public static string SecondsWords(int seconds) =>
        seconds == 1 ? "1 second" : $"{seconds.ToString(CultureInfo.InvariantCulture)} seconds";

    /// <summary>Under the slider for a length made in pieces: what DOG.ai does, and what it costs.</summary>
    public static string PiecesLine(int pieces) =>
        $"DOG.ai makes it in {pieces.ToString(CultureInfo.InvariantCulture)} pieces and joins them. The picture can soften a little at each join.";

    /// <summary>Under the slider while a video in pieces is being made: "DOG.ai is making piece 2 of 3."</summary>
    public static string MakingPiece((int Number, int Of) piece) =>
        $"DOG.ai is making piece {piece.Number.ToString(CultureInfo.InvariantCulture)} of {piece.Of.ToString(CultureInfo.InvariantCulture)}.";

    /// <summary>The shortest and the longest a model makes: "2 to 15 seconds".</summary>
    public static string LengthRange(VideoModelKind model)
    {
        var all = VideoLengths.For(model);
        return $"{all[0].Seconds.ToString(CultureInfo.InvariantCulture)} to {all[^1].Seconds.ToString(CultureInfo.InvariantCulture)} seconds";
    }

    /// <summary>
    /// How a model makes its lengths, for the Model line's ⓘ: "It makes clips of 2 to 15 seconds. Clips up to 5
    /// seconds are made in one go, and longer ones in pieces that DOG.ai joins."
    /// </summary>
    public static string LengthsOf(VideoModelKind model)
    {
        var all = VideoLengths.For(model);
        var oneGo = all.Where(l => !l.InPieces).Max(l => l.Seconds);
        return $"It makes clips of {LengthRange(model)}." + (all.Any(l => l.InPieces)
            ? $" Clips up to {SecondsWords(oneGo)} are made in one go, and longer ones in pieces that DOG.ai joins."
            : "");
    }

    // ── Joined clips (M22) ──

    /// <summary>"10 s": how long a clip plays, as its facts say it.</summary>
    public static string Length(double seconds) => seconds.ToString("0.#", CultureInfo.InvariantCulture) + " s";

    /// <summary>"2 clips joined", as a joined clip's facts say it.</summary>
    public static string ClipsJoined(int parts) => $"{parts} clips joined";

    /// <summary>
    /// The name Save as a file… offers: "video-123.webm" for a five-second clip, as before M41; "video-123-joined.webm"
    /// for a clip joined by hand, so the joined file does not take the name of its last part saved by itself (both
    /// carry the last part's seed); and any other length with its seconds, "video-123-8s.webm" (M41 step 4), a video
    /// DOG.ai made in pieces too ("video-123-15s.webm").
    /// </summary>
    /// <param name="inPieces">True for a video DOG.ai made in pieces: it is named by its length, not "joined".</param>
    /// <param name="played">How long it plays (<see cref="Clip.Played"/>, <see cref="VideoTry.Played"/>); five seconds when not given.</param>
    public static string FileName(long seed, int parts, bool inPieces = false, double played = VideoLengths.Default)
    {
        // As the tile says it: a 14B video of 7 seconds canceled after its first piece plays 3.5 s.
        var seconds = Math.Round(played, 1);
        var tail = parts > 1 && !inPieces ? "-joined" : Math.Abs(seconds - VideoLengths.Default) > 0.05 ? $"-{seconds.ToString("0.#", CultureInfo.InvariantCulture)}s" : "";
        return "video-" + seed.ToString(CultureInfo.InvariantCulture) + tail + ".webm";
    }

    /// <summary>
    /// What a tile in the strip or in Kept videos says ("10 s"): on a joined clip, and since M41 on any clip that isn't
    /// five seconds long; null on a five-second clip of one part, which was every clip before.
    /// </summary>
    /// <param name="played">How long it plays from its first frame to its last (<see cref="Clip.Played"/>, <see cref="VideoTry.Played"/>).</param>
    public static string? TileLength(int parts, double played) =>
        parts > 1 || Math.Abs(played - VideoLengths.Default) > 0.05 ? Length(played) : null;

    /// <summary>The label of the first frame in a kept clip's large view: a joined clip's is its last part's, the end of the clip before.</summary>
    public static string KeptFrameLabel(int parts) => parts > 1 ? "First frame of its last clip" : "First frame";

    /// <summary>The title of Make one like this in a kept clip's large view.</summary>
    /// <param name="model">The model the clip was made with: one with a single level has no quality and no Faster to put back, and its LoRAs go too.</param>
    public static string LikeTitle(int parts, VideoModelKind model = VideoModelKind.Wan22Ti2v5B)
    {
        var what = VideoKinds.Of(model) is null ? "sentence, first frame, quality, shape and Faster" : "sentence, first frame, model, shape and LoRAs";
        return parts > 1
            ? $"This video is {ClipsJoined(parts)}. Its last clip’s {what} go to the Create tab with a new seed, and Generate makes a clip like its last one (Same seed under Seed takes its own)"
            : $"The {what} go to the Create tab with a new seed. Generate makes another clip like it (Same seed under Seed takes its own)";
    }

    /// <summary>The title of the Join button when it can be pressed.</summary>
    public const string JoinTitle = "Put this clip and the clip before into one video, as a new clip beside them. The two stay as they are.";

    /// <summary>The button on a clip that continues another.</summary>
    public const string JoinName = "Join with previous";

    /// <summary>
    /// Said where clips are joined. The M21 trial: at the join the picture softens in one step and jumps a little (the
    /// first frame after a given frame moves about twice as much as the others). Nothing smooths it: that would take
    /// an encoder, and the frames are the clips' own.
    /// </summary>
    public const string JoinLine = "At each join the picture softens in one step and jumps a little. The clips’ own frames stay as they are.";

    /// <summary>The note on the Create tab after a join.</summary>
    public static string JoinedNote(VideoTry joined) =>
        $"DOG.ai joined it with the clip before into one file: {ClipsJoined(joined.Parts)}, {Length(joined.Played)}, as a new clip beside them. {JoinLine}";

    /// <summary>In a joined kept clip's large view: what the row's sentence and first frame are.</summary>
    public static string JoinedAbout(int parts) =>
        $"This video is {ClipsJoined(parts)}. The sentence, seed and first frame shown are its last clip’s. The earlier clips’ aren’t saved.";

    public const string JoinNothing = "This clip doesn’t continue another, so there’s nothing to join it with.";

    public const string JoinWhileMaking = "A clip is being made. Join when it’s done.";

    /// <summary>The clip before was a try and the strip let it go (it holds <see cref="VideoSession.Max"/>).</summary>
    public static readonly string JoinBeforeGone =
        $"The clip before isn’t in the strip anymore (it keeps only the last {VideoSession.Max} clips), so there’s nothing to join this one with.";

    public const string JoinKeptGone = "The saved video this clip continues has been removed, so there’s nothing to join it with.";

    public const string JoinOtherLength = "The clip before isn’t the same length as this one, so the two can’t be joined.";

    /// <summary>Clips of two models are never joined (M37): they have different frames a second.</summary>
    public static string JoinOtherModel(VideoModelKind before, VideoModelKind made) =>
        $"The clip before was made with {VideoKinds.TitleOf(before)} and this one with {VideoKinds.TitleOf(made)}. Only clips of the same model can be joined.";

    /// <summary>Clips of two checkpoints of one kind are never joined (M38 step 5): two models, although the same length.</summary>
    public const string JoinOtherCheckpoint = "The clip before was made with another checkpoint. Only clips of the same checkpoint can be joined.";

    public static string JoinOtherSize(int beforeWidth, int beforeHeight, int width, int height) =>
        $"The clip before is {beforeWidth} × {beforeHeight} and this one {width} × {height}. Only clips of the same size can be joined.";

    /// <summary>A fourth clip is refused: three in one file is the most (a video made in pieces counts its pieces, M41).</summary>
    public static string JoinTooMany(int parts) =>
        $"A video holds at most {VideoClips.MaxParts} clips, and these together would be {parts}. The clip can still be saved and continued by itself.";

    /// <summary>Added to the note after Continue the clip on a video that is full: the next clip cannot be joined to it.</summary>
    public static readonly string ContinuedFull =
        $" It holds {VideoClips.MaxParts} clips, the most one video holds. The next clip will stay a clip of its own.";

    /// <summary>The choice's name, as a clip's facts say it ("… · Quick · Faster · seed 123 · …").</summary>
    public const string FasterName = "Faster";

    /// <summary>Said where the first frame is chosen and shown (the M20 trial: a closed smile became a grin by the middle).</summary>
    public const string FollowsLoosely = "A clip follows its first frame loosely: a face can change as it moves.";

    public const string Model = "video-model", Loras = "video-uses", LengthGroup = "video-length", Quality = "video-quality", Shape = "video-shape", Faster = "video-faster", Seed = "video-seed";

    /// <summary>
    /// Every fold of the side panel in order, and whether it starts open. Model and LoRAs since M37 step 4: LoRAs
    /// only for a model that has some; Quality and Faster only for the 5B, which alone has them. Length since M41
    /// step 4, right under the model, whose lengths it offers.
    /// </summary>
    public static readonly IReadOnlyList<(string Id, string Title, bool Open)> Folds =
        [(Model, "Model", true), (LengthGroup, "Length", true), (VideoSound.Group, VideoSound.Title, true), (Loras, "LoRAs", true), (Quality, "Quality", true), (Shape, "Shape", true), (Faster, FasterName, true), (Seed, "Seed", true)];

    /// <summary>The line under the Model list: what the model chosen makes clips from.</summary>
    public static string ModelAbout(VideoModelKind model) => VideoKinds.Of(model) switch
    {
        { RequiresStartFrame: true } kind => $"Makes a clip from a first frame and a sentence, in {Steps(kind)} steps.",
        { FromCheckpoint: true } => "Makes a clip from a sentence, or from a sentence and a first frame, with the checkpoint chosen.",
        _ => "Makes a clip from a sentence, or from a sentence and a first frame.",
    };

    /// <summary>A kind's steps in words: "four" for the 14B (two on each expert), "eight" for LTX-2.3.</summary>
    private static string Steps(VideoKind kind) => (kind.Steps + kind.HighNoiseSteps) switch
    {
        4 => "four",
        8 => "eight",
        var n => n.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>Behind the ⓘ of <see cref="ModelAbout"/>.</summary>
    public static string ModelMore(VideoModelKind model) => VideoKinds.Of(model) switch
    {
        { FromCheckpoint: true } kind =>
            $"{kind.Title} always works in {Steps(kind)} steps, so it has no **Quality** and no **Faster**. {LengthsOf(model)} Each checkpoint you add is listed by itself, by the name you give it in {DogAI.Core.Text.ScreenNames.Name(Models.ModelsPlaces.VideoName)}. It takes LoRAs made for LTX-2.",
        { } kind => $"{kind.Title} always works in {Steps(kind)} steps, so it has no **Quality** and no **Faster**. {LengthsOf(model)} It takes LoRAs made for the Wan 14B models.",
        null => $"{VideoDownloads.Title} draws a clip in 20 steps, at **Quick** or **Better**. {LengthsOf(model)} It takes LoRAs made for it.",
    };

    /// <summary>Said under the Model list of a model that is not on this PC, before the link to where it is got.</summary>
    public static string ModelElsewhere(VideoModelKind model) => $"{VideoKinds.TitleOf(model)} isn’t on this PC. Get it in";

    /// <summary>
    /// Said under the Model list for LTX-2.3 when its text encoder is here but no checkpoint can be listed (M38 step
    /// 5), before the link to On this PC › Video, where the folder is named.
    /// </summary>
    public static string NoCheckpoint(VideoKind kind) => $"{kind.Title} requires a checkpoint you add. Where to put one is in";

    /// <summary>
    /// A checkpoint kind's model by name, for a clip's facts and the queue (M38 step 5): "LTX-2.3 (Sulphur)", the
    /// checkpoint by the owner's name, else its file's. Any other kind is its title.
    /// </summary>
    public static string ModelName(VideoKind kind, string? checkpoint, VideoCheckpointNames? names) =>
        kind.FromCheckpoint && checkpoint is not null
            ? $"{kind.Title} ({names?.NameOf(checkpoint) ?? VideoCheckpointNames.FileTitle(checkpoint)})"
            : kind.Title;

    /// <summary>The line at the end of the LoRAs group, and the rest behind its ⓘ.</summary>
    public const string LorasAbout = "Click trigger words to add them to the sentence.";

    public static readonly string LorasMore =
        $"Only LoRAs made for the model chosen are listed. Name them, group them and type their trigger words in {DogAI.Core.Text.ScreenNames.Name(Models.ModelsPlaces.VideoLorasName)}.";

    /// <summary>Said in the LoRAs group when LoRAs are in use and none in the folder fits the model chosen.</summary>
    public static string NoLorasFit(VideoModelKind model) => $"None of your video LoRAs was made for {VideoKinds.TitleOf(model)}.";

    /// <summary>On a LoRA in use that is one half of a pair with no other half here: what a clip gets of it, and where that is changed.</summary>
    public static string HalfOnly(VideoLoraItem item) =>
        $"This file is for {VideoLoraWords.RoleName(item.Role)} only, and no other half was found for it. To use it for both, open its **Settings** in {DogAI.Core.Text.ScreenNames.Name(Models.ModelsPlaces.VideoLorasName)}.";

    /// <summary>On a LoRA in use that was made for the other model: shown, and never sent.</summary>
    public static string OtherModel(VideoLoraKind lora, VideoModelKind model) =>
        $"This LoRA {VideoLoraKinds.OtherModel(lora, model)}, so DOG.ai leaves it out.";

    /// <summary>The Faster fold's summary.</summary>
    public static string FasterSummary(bool on) => on ? "On" : "Off";

    /// <summary>
    /// The line under the Faster tick. The M21 trial: a whole Quick clip 32 to 39% faster, a Better one 23 to 26%
    /// (decoding cannot be made faster); side by side the same clip, the finest hair lines a little softer at Quick.
    /// </summary>
    public const string FasterAbout = "About a fifth faster, and a little softer.";

    /// <summary>Behind the ⓘ of <see cref="FasterAbout"/> (M28 step 4).</summary>
    public const string FasterMore =
        "The same clip to the eye, fine lines a little softer. A clip made with it records it, and **Create another like this** puts **Faster** back on.";

    /// <summary>The About clips group's line for the 5B, and the rest behind its ⓘ (M41: its lengths, not five seconds).</summary>
    public static string AboutClips => AboutClipsOf(VideoModelKind.Wan22Ti2v5B);

    /// <summary>
    /// The same for the model chosen: its lengths and its own frames a second ("2 to 15 seconds at 16 frames a second,
    /// without sound."); a model that makes sound (M40) makes clips with or without it.
    /// </summary>
    public static string AboutClipsOf(VideoModelKind model) =>
        $"Clips are {LengthRange(model)} long, at {(VideoKinds.Of(model)?.Fps ?? 24).ToString(CultureInfo.InvariantCulture)} frames a second, {(VideoSound.Shown(model) ? "with or without sound" : "without sound")}.";

    public const string AboutClipsMore =
        "DOG.ai sets the chat model aside while a clip is made, and it comes back with your next message. Clips aren’t saved until you press **Save**. Saved clips stay in DOG.ai, locked with the rest of your data when the lock is on.";

    /// <summary>Behind the ⓘ of the Shape group.</summary>
    public const string ShapeMore = "DOG.ai’s own picture sizes, so a picture drawn in **Images** can start a clip without being cut.";

    /// <summary>
    /// The note on the Create tab after Continue the clip: where the next clip starts, and, for a kept clip made at
    /// Better on a card that cannot make Better, that it is made at Quick.
    /// </summary>
    /// <param name="used">The model the next clip is made with, when the clip's own is not on this PC (M37 step 4: a clip is continued across models, since the frame is the clip's size); null when it is the clip's own.</param>
    /// <param name="usedName">What the next clip is made with, by name (a checkpoint's own: <see cref="ModelName"/>), when <paramref name="used"/> is given; else its title.</param>
    /// <param name="ownName">What the clip was made with, by name, when it was a checkpoint; else its title.</param>
    /// <param name="seconds">The length the next clip is made at, when the page held it to another model's lengths (M41 step 4); else the clip's own.</param>
    public static string Continued(VideoContinue next, bool betterOffered, VideoModelKind? used = null, string? usedName = null, string? ownName = null, int? seconds = null) =>
        Arrived(next.Frame)
        + (used is { } other && (other != next.Controls.Model || usedName is not null)
            ? $" It was made with {DogAI.Core.Text.ScreenNames.Value(ownName ?? VideoKinds.TitleOf(next.Controls.Model))}, which isn’t on this PC, so the next clip is made with {DogAI.Core.Text.ScreenNames.Value(usedName ?? VideoKinds.TitleOf(other))}."
            : "")
        + (VideoKinds.Of(used ?? next.Controls.Model) is null && next.Controls.Quality == VideoQuality.Better && !betterOffered
            ? " It was made at **Better**, which this card can’t make, so the next clip is made at **Quick**."
            : "")
        // The next clip takes the clip's own length (M41): said when it isn't five seconds, the length every clip had.
        + ((seconds ?? next.Controls.Seconds) is var length && length != VideoLengths.Default ? $" The next clip is {SecondsWords(length)} long. Change that under **Length**." : "")
        + (next.Parts >= VideoClips.MaxParts ? ContinuedFull : "");

    public static bool OpensByDefault(string id) => Folds.FirstOrDefault(f => f.Id == id) is { Id: not null } f ? f.Open : true;

    public static string Title(string id) => Folds.First(f => f.Id == id).Title;

    /// <summary>"Quick · 960 × 640".</summary>
    public static string QualitySummary(VideoQuality quality, PictureShape shape)
    {
        var (w, h) = VideoRequest.SizeOf(quality, shape);
        return $"{quality} · {w} × {h}";
    }

    /// <summary>The line under a quality's button, for a clip of this many seconds (M41: the Length chosen).</summary>
    public static string Blurb(VideoQuality quality, PictureShape shape, bool faster = false, int seconds = VideoLengths.Default)
    {
        var words = VideoEstimate.For(VideoRequests.For(VideoModelKind.Wan22Ti2v5B, "-", quality, shape, -1, null, faster, null, null, seconds)).Words();
        return quality == VideoQuality.Quick
            ? $"Smaller, with the fast decoder: {words}."
            : $"Larger and sharper, with the model’s own decoder: {words}.";
    }

    public static string SeedSummary(long? seed) => seed is { } n ? n.ToString(CultureInfo.InvariantCulture) : "New each time";

    /// <summary>"Takes about 2 minutes" beside Draw.</summary>
    public static string EstimateLine(VideoEstimate estimate) => "Takes " + estimate.Words();

    /// <summary>The status line beside Draw while nothing is made: "Takes about 1½ minutes · Quick · 960 × 640 · Faster".</summary>
    /// <param name="loras">How many LoRAs the clip is made with, in words ("1 LoRA"), or null.</param>
    public static string Ready(VideoEstimate estimate, VideoQuality quality, PictureShape shape, bool faster, string? loras = null) =>
        $"{EstimateLine(estimate)} · {QualitySummary(quality, shape)}" + (faster ? " · " + FasterName : "") + (loras is null ? "" : " · " + loras);

    /// <summary>The same for a model with one level: "Takes about 1½ minutes · Wan 2.2 I2V 14B · 960 × 640 · 1 LoRA".</summary>
    /// <param name="model">The model by name when it is a checkpoint (<see cref="ModelName"/>); else the kind's title.</param>
    public static string Ready(VideoEstimate estimate, VideoKind kind, PictureShape shape, string? loras = null, string? model = null)
    {
        var (w, h) = VideoKind.SizeOf(shape);
        return $"{EstimateLine(estimate)} · {model ?? kind.Title} · {w} × {h}" + (loras is null ? "" : " · " + loras);
    }

    /// <summary>"960 × 640": the size of a clip of this model, quality and shape, as the Shape group says it.</summary>
    public static string SizeWords(VideoModelKind model, VideoQuality quality, PictureShape shape)
    {
        var (w, h) = VideoRequests.SizeOf(model, quality, shape);
        return $"{w} × {h}";
    }

    /// <summary>How long something took: "48 s", "2 min 29 s".</summary>
    public static string Duration(TimeSpan took)
    {
        var seconds = (int)Math.Round(took.TotalSeconds);
        return seconds < 60 ? $"{seconds} s" : $"{seconds / 60} min {seconds % 60} s";
    }

    /// <summary>The facts under the clip shown: "Try 2 · 960 × 640 · 5 s · Quick · seed 123 · from a picture · made in 2 min 29 s · kept".</summary>
    /// <param name="catalog">Where the owner's names for LoRAs are kept; without it a LoRA goes by its file's name.</param>
    /// <param name="checkpoints">The owner's names for checkpoints (M38 step 5); without it a checkpoint goes by its file's name.</param>
    public static string Meta(VideoTry t, VideoLoraCatalog? catalog = null, VideoCheckpointNames? checkpoints = null)
    {
        var parts = new List<string>
        {
            $"Try {t.Number}",
            $"{t.Result.Width} × {t.Result.Height}",
            t.Unfinished ? FinishedOf(t) : Length(t.Played),
        };
        if (t.Joined) parts.Add(ClipsJoined(t.Parts));
        else if (t.InPieces && !t.Unfinished) parts.Add(InPiecesFact(t.Parts));
        // A model with one level is named; the 5B's clips say their quality, which only it has.
        if (VideoKinds.Of(t.Request.Kind) is { } kind) parts.Add(ModelName(kind, t.Request.Checkpoint, checkpoints));
        else if (t.Request.Level is { } level) parts.Add(level.Quality.ToString());
        if (t.Result.Sound is not null) parts.Add(VideoSound.Fact);
        if (t.Request.Faster) parts.Add(FasterName);
        if (VideoLoraNames.Facts(t.Request.Loras, catalog) is { } loras) parts.Add(loras);
        parts.Add("seed " + t.Result.Seed.ToString(CultureInfo.InvariantCulture));
        // A joined clip was not made in one go, and its first frame is its last part's: neither is said of it.
        if (t.FromPicture && !t.Joined) parts.Add("from a picture");
        if (!t.Joined) parts.Add("made in " + Duration(t.Took));
        if (t.KeptId is not null) parts.Add("saved");
        return string.Join(" · ", parts);
    }

    /// <summary>What a clip being made says: the stage, with the step while drawing.</summary>
    public static string Doing(VideoProgress? p) => p is null ? "Starting…" : p.Stage switch
    {
        VideoStages.Waiting => "Waiting for the graphics card…",
        VideoStages.MakingRoom => "Making room on the graphics card…",
        VideoStages.Starting => "Starting the video engine…",
        VideoStages.Preparing => "Getting ready…",
        VideoStages.ReadingFrame => "Reading the first frame…",
        VideoStages.ReadingSentence => "Reading the model and the sentence…",
        VideoStages.Drawing => p.Step is { } s && p.TotalSteps is { } t ? $"Drawing, step {s} of {t}" : "Drawing…",
        VideoStages.Decoding => "Turning it into frames…",
        VideoStages.Encoding => "Writing the video…",
        VideoStages.NextPiece => "Starting the next piece from the last frame…",
        VideoStages.NextPieceWithSound => "Starting the next piece from the last second…",
        VideoStages.SoundFile => "Making this checkpoint’s sound file, once…",
        _ => "Working…",
    };

    /// <summary>
    /// The same, with one more line while the clip is made on a card that something else holds part of
    /// (<see cref="CardCoordinator.IsVideoCrowded"/>): the estimate was for the whole card.
    /// </summary>
    /// <param name="alwaysPlanned">The card is one where every clip is made so (<see cref="VideoMemory.AlwaysPlanned"/>): nothing else need be on it.</param>
    /// <param name="fromDisk">The model is read from the disk (<see cref="CardCoordinator.IsVideoFromDisk"/>, M24): up to twice as slow.</param>
    /// <param name="oneLevel">The clip is of a model that never shows a clip while it is made (M37): its own line for a crowded card.</param>
    public static string Doing(VideoProgress? p, bool crowded, bool alwaysPlanned = false, bool fromDisk = false, bool oneLevel = false)
    {
        var doing = Doing(p);
        if (!crowded && !fromDisk) return doing;
        // "Drawing, step 3 of 20" ends without a stop: give it one before a sentence follows (M29 step 5; it ran on).
        if (!doing.EndsWith('…')) doing += ".";
        return doing + (crowded ? " " + (oneLevel ? CrowdedOneLevel : alwaysPlanned ? SmallCard : Crowded) : "") + (fromDisk ? " " + FromDisk : "");
    }

    /// <summary>
    /// The same line for a model that shows nothing of a clip until it is done anyway (M37 step 2: with another
    /// program on the card a clip took up to twice the time said; on the pinned engine at most about a seventh
    /// longer, and only with much of the card in use: <see cref="VideoKindMemory.Slower"/>, M41 step 3).
    /// </summary>
    public const string CrowdedOneLevel = "Part of the graphics card is in use, so this clip may take a little longer than DOG.ai said.";

    /// <summary>Added while a clip is made with the model read from the disk (<see cref="VideoModelPlace.Disk"/>).</summary>
    public const string FromDisk = "This takes up to twice as long. The PC has too little memory (RAM) free for the video model, so DOG.ai reads it from the disk.";

    public const string Crowded = "Part of the graphics card is in use, so nothing of the clip shows until it’s done, and it may take longer than DOG.ai said.";

    /// <summary>The same line on a card under 24 GB, where it is the card's size and not another program.</summary>
    public const string SmallCard = "On a graphics card of this size nothing of the clip shows until it is done.";

    /// <summary>
    /// What the stage says while a clip is made and no picture of it has come yet. With the fast decoder the engine
    /// sends a frame every four steps; with the model's own decoder (Better) its previews failed at every step in
    /// M20 step 4 ("preview decode failed"), so nothing is promised there.
    /// </summary>
    public static string WhileMaking(VideoDecoder decoder, bool crowded = false) =>
        crowded ? "Nothing of it shows until it’s done. The bar below says how far it is."
        : decoder == VideoDecoder.Fast ? "Its frames show here every few steps while it is drawn."
        : "At **Better** nothing of it shows until it’s done. The bar below says how far it is.";

    /// <summary>The same for the clip being made: a model with one level shows nothing until it is done (four steps: there is nothing to show).</summary>
    public static string WhileMaking(VideoRequest? making, bool crowded = false) =>
        WhileMaking(making?.Decoder ?? VideoDecoder.Fast, crowded || (making is not null && VideoKinds.Of(making.Kind) is not null));

    /// <summary>The note after a clip: how long it took against what was said before.</summary>
    public static string Done(VideoTry t) =>
        $"Made in {Duration(t.Took)} (the estimate said {Duration(TimeSpan.FromSeconds(t.Expected))}).";
}

/// <summary>
/// Kept videos › "Make one like this": what goes back onto the Create tab from a kept clip: its sentence, its quality and
/// shape (told from its size), whether it was Faster and its first frame, with a new seed (M28: seeds start new
/// everywhere), so Draw makes another clip like it. The clip's own seed comes back beside the controls
/// (<see cref="Seed"/>), one press on Keep away; <see cref="Kept"/> is the controls after that press, which make the same clip.
/// </summary>
/// <param name="Seed">The clip's own seed, what Keep in the seed row takes; below zero when it is not known.</param>
/// <param name="Frame">The first frame to hold, or null for a clip made from the sentence alone (any frame held is let go).</param>
/// <param name="Parts">
/// How many clips the kept video holds. For a joined one (2 or 3) what goes back is its <b>last part</b> (all the
/// row keeps): Draw makes the last five seconds again, not the whole video, and the note says so
/// (<see cref="VideoPanels.PutBack"/>). The frame put back is an ordinary first frame: the clip made from it is not
/// known to continue anything.
/// </param>
/// <param name="Loras">
/// The LoRA files the clip was made with (M37 step 4), as its row keeps them; null for none. The page puts them back
/// as the LoRAs they are now (<see cref="VideoLoraUses.FromRequest"/>): one that is gone or made for the other model
/// is shown and left out. <see cref="VideoControls.Model"/> is the model the clip was made with.
/// </param>
/// <param name="InPieces">
/// True for a video DOG.ai made in pieces (M41): what goes back is the whole video's request (its length, first seed and
/// first frame), and Draw makes the whole video, not its last part.
/// </param>
/// <param name="SameLength">False when no length of the model is exactly the kept video's (its last piece was canceled): the nearest shorter goes back, and the same video is not promised.</param>
/// <param name="Sound">
/// Whether the clip was made with sound (M40 step 3), for a model that makes sound; null for the 5B's and the 14B's,
/// whose clips never had any: the Sound switch is then left as it is.
/// </param>
public sealed record VideoLike(string Sentence, VideoControls Controls, VideoFrame? Frame, int Parts = 1, long Seed = -1, IReadOnlyList<VideoLora>? Loras = null,
    bool InPieces = false, bool SameLength = true, bool? Sound = null)
{
    /// <summary>True for a clip joined by hand, of which only the last part comes back.</summary>
    public bool Joined => Parts > 1 && !InPieces;

    /// <summary>The controls after pressing Keep: the clip's own seed, so Draw makes the same clip.</summary>
    public VideoControls Kept => Seed >= 0 ? Controls with { Seed = Seed } : Controls;

    /// <summary>
    /// What a kept clip puts back, or why it cannot. The clip must have been read with its first frame
    /// (<see cref="IClipStore.GetAsync"/>) when it had one.
    /// </summary>
    public static (VideoLike? Like, string? Problem) Of(Clip clip)
    {
        var request = clip.ToRequest();
        var (quality, shape) = request.Level ?? (request.Decoder == VideoDecoder.Own ? VideoQuality.Better : VideoQuality.Quick, VideoFrames.Nearest(clip.Width, clip.Height));
        VideoFrame? frame = null;
        if (clip.HasStartFrame)
        {
            if (clip.StartFrame is not { } bytes) return (null, "This video’s first frame couldn’t be read.");
            // A clip that went on from another's last second (M40) comes back with that second, so Draw makes it again.
            var (held, problem) = VideoFrame.Of(bytes, VideoPanels.FromKeptVideo, lead: request.Lead, leadCheckpoint: request.Checkpoint);
            if (held is null) return (null, "This video’s first frame can’t start a clip: " + problem);
            frame = held;
            shape = held.Shape;
        }
        var seed = clip.Seed is >= 0 and <= SeedChoice.Highest ? clip.Seed : -1;
        var loras = request.Loras is { Count: > 0 } kept ? kept : null;
        // The length of what comes back: the whole video's when DOG.ai made it in pieces, else of its one (or last) part.
        var pieces = clip.InPieces ? clip.Parts : 1;
        var seconds = VideoLengths.Nearest(clip.Kind, clip.Frames, pieces).Seconds;
        bool? sound = VideoKinds.Of(clip.Kind) is { HasSound: true } ? clip.WithSound : null;
        return (new VideoLike(clip.Prompt, new VideoControls(quality, shape, null, clip.Faster, clip.Kind, request.Checkpoint, seconds, sound ?? true), frame, Math.Max(1, clip.Parts), seed, loras,
            clip.InPieces, VideoLengths.Match(clip.Kind, clip.Frames, pieces) is not null, sound), null);
    }
}

/// <summary>
/// "Continue the clip" (M21): what goes onto the Create tab so that the next clip starts where a clip ended: the clip's
/// last frame as the first frame, its sentence (still in the box, for the owner to change), its quality and shape,
/// whether it was Faster, and a new seed. The next clip is a clip of its own beside the first; the two are joined only
/// when the owner presses Join on the new one (M22), which is why the frame says which clip it ended
/// (<see cref="VideoFrame.Ended"/>). A joined clip is continued like any other: its last frame is the file's end and
/// its sentence and settings are its last part's.
/// </summary>
/// <param name="Frame">The clip's last frame, held as the next clip's first (<see cref="VideoFrame.Continues"/>).</param>
/// <param name="Parts">How many clips the continued video holds (at <see cref="VideoClips.MaxParts"/> the next clip cannot be joined to it).</param>
/// <param name="Loras">The LoRA files the continued clip was made with (M37 step 4); they go on with the next clip, as its model does.</param>
/// <param name="Sound">
/// Whether the clip had sound, for a model that makes it; null otherwise. Said, never put on the Sound switch: Continue
/// the clip leaves the owner's switch as it is (M40 step 3), and the page says whether the sound carries on or starts anew.
/// </param>
public sealed record VideoContinue(string Sentence, VideoControls Controls, VideoFrame Frame, int Parts = 1, IReadOnlyList<VideoLora>? Loras = null, bool? Sound = null)
{
    /// <summary>
    /// True when the clip had sound and its last second could be cut out (M40 step 3): the next clip carries its sound
    /// on. False for a clip with sound that has no sound data (it goes on from its last frame, its sound starts anew).
    /// </summary>
    public bool Carries => Frame.Lead is not null;

    /// <summary>From a try on the Create tab (with its sound data, when it had sound).</summary>
    public static (VideoContinue? Next, string? Problem) Of(VideoTry made, byte[]? lastFrame) =>
        Of(made.Request, lastFrame, VideoPanels.FromTryEnd, new VideoBefore(Try: made.Number), made.Parts, made.InPieces,
            made.Result.Sound is not null ? VideoLead.After(made.Result.Webm, made.Result.SoundEnd, out _) : null);

    /// <summary>
    /// From a kept clip (read with or without its first frame: it isn't needed). Its sound carries on only when it was
    /// read with its video and sound data (<see cref="IClipStore.GetAsync"/>).
    /// </summary>
    public static (VideoContinue? Next, string? Problem) Of(Clip kept, byte[]? lastFrame) =>
        Of(kept.ToRequest() with { StartFrame = null, Lead = null }, lastFrame, VideoPanels.FromKeptVideoEnd, kept.Id > 0 ? new VideoBefore(Kept: kept.Id) : null, kept.Parts, kept.InPieces,
            kept.HasSound && kept.SoundEnd is not null ? VideoLead.After(kept.Video, kept.SoundEnd, out _) : null);

    /// <summary>
    /// What continues the clip <paramref name="made"/> asked for, or why it cannot be continued.
    /// <paramref name="lastFrame"/> is the JPEG the page made of the clip's last frame, at the clip's own size (the
    /// player's time set to the clip's length and drawn; quality 0.9, as chat pictures): it is checked as every first
    /// frame is, and must be the clip's size, since anything else is not that clip's frame.
    /// </summary>
    /// <param name="ended">The clip the frame ended, when it is one DOG.ai can find again (a try, a kept clip).</param>
    /// <param name="parts">How many clips that video holds.</param>
    /// <param name="inPieces">DOG.ai made it in that many pieces (M41): the next clip is then as long as the whole video, else as its one (or last) part.</param>
    /// <param name="lead">
    /// The clip's last second with its sound data (M40 step 3), or null for a clip without sound data. With sound on, the
    /// next clip goes on from it, in one go of at most <see cref="VideoLengths.MostWithLead"/> seconds (the page holds the
    /// length while it does; the length remembered stays the clip's own).
    /// </param>
    public static (VideoContinue? Next, string? Problem) Of(VideoRequest made, byte[]? lastFrame, string from, VideoBefore? ended = null, int parts = 1, bool inPieces = false,
        VideoLead? lead = null)
    {
        if (lastFrame is null || lastFrame.Length == 0) return (null, VideoPanels.LastFrameUnread);
        var hasSound = VideoKinds.Of(made.Kind) is { HasSound: true };
        if (!hasSound || lead?.Problem(made.Width, made.Height) is not null) lead = null;
        lead = lead is null ? null : lead with { PartFrames = made.Frames };
        var (frame, problem) = VideoFrame.Of(lastFrame, from, continues: true, ended, lead, made.Checkpoint);
        if (frame is null) return (null, "The clip’s last frame can’t start a clip: " + problem);
        if (frame.Width != made.Width || frame.Height != made.Height)
            return (null, $"The last frame read is {frame.Width} × {frame.Height}, not the clip’s {made.Width} × {made.Height}.");
        var quality = made.Level?.Quality ?? (made.Decoder == VideoDecoder.Own ? VideoQuality.Better : VideoQuality.Quick);
        // A new seed: the clip's own seed would start the same motion over from where it ended.
        var seconds = VideoLengths.Nearest(made.Kind, made.Frames, inPieces ? parts : 1).Seconds;
        bool? sound = hasSound ? made.Sound : null;
        return (new VideoContinue(made.Prompt, new VideoControls(quality, frame.Shape, Seed: null, made.Faster, made.Kind, made.Checkpoint, seconds), frame, Math.Max(1, parts),
            made.Loras is { Count: > 0 } loras ? loras : null, sound), null);
    }
}
