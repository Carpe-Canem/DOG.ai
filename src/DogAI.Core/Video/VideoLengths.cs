namespace DogAI.Core.Video;

/// <summary>One length a model offers (M41): the whole seconds, and how DOG.ai makes them.</summary>
/// <param name="Pieces">1 for a video made in one go; 2 or 3 equal clips, each continued from the last frame of the one before, that DOG.ai joins by itself.</param>
/// <param name="Frames">The frames of one piece, what the engine is asked for.</param>
public sealed record VideoLength(int Seconds, int Pieces, int Frames)
{
    /// <summary>True when DOG.ai makes it in pieces and joins them.</summary>
    public bool InPieces => Pieces > 1;

    /// <summary>The frames of the whole video: a later piece's first frame repeats the last one before it and is left out.</summary>
    public int TotalFrames => VideoClips.FramesOf(Frames, Pieces);
}

/// <summary>
/// The lengths each video model offers, the one place they are kept (M41; the trial and the owner's verdict of
/// 2026-12-12 are in docs/PLAN.md): the 5B 2 to 5 seconds; the 14B 2 to 5 in one go and 6 to 15 in pieces; LTX-2.3 2
/// to 8 in one go and 10 to 15 in pieces. No piece is longer than five seconds, and only LTX-2.3 ever makes more
/// frames in one go than its five seconds have. The pieces of a video are equal (a kept row says the frames of one and
/// how many there are), so 9, 11, 13 and 14 seconds are left out.
/// </summary>
public static class VideoLengths
{
    /// <summary>Five seconds: the length of every clip before M41, and where the choice starts.</summary>
    public const int Default = 5;

    // At 24 frames a second.
    private static readonly IReadOnlyList<VideoLength> FiveB = [new(2, 1, 49), new(3, 1, 73), new(4, 1, 97), new(5, 1, 121)];

    // At 16 frames a second.
    private static readonly IReadOnlyList<VideoLength> FourteenB =
        [new(2, 1, 33), new(3, 1, 49), new(4, 1, 65), new(5, 1, 81), new(6, 2, 49), new(7, 2, 57), new(8, 2, 65), new(10, 2, 81), new(12, 3, 65), new(15, 3, 81)];

    // At 24 frames a second; LTX-2.3 takes one more than a multiple of eight.
    private static readonly IReadOnlyList<VideoLength> Ltx =
        [new(2, 1, 49), new(3, 1, 73), new(4, 1, 97), new(5, 1, 121), new(6, 1, 145), new(7, 1, 169), new(8, 1, 193), new(10, 2, 121), new(12, 3, 97), new(15, 3, 121)];

    /// <summary>The model's lengths, shortest first.</summary>
    public static IReadOnlyList<VideoLength> For(VideoModelKind model) => model switch
    {
        VideoModelKind.Wan22I2vA14B => FourteenB,
        VideoModelKind.Ltx23 => Ltx,
        _ => FiveB,
    };

    /// <summary>The model's length for these seconds, or its nearest shorter one (its shortest for anything less).</summary>
    public static VideoLength Of(VideoModelKind model, int seconds)
    {
        var all = For(model);
        return all.LastOrDefault(l => l.Seconds <= seconds) ?? all[0];
    }

    /// <summary>The seconds as the model offers them: the same, or its nearest shorter length.</summary>
    public static int Held(VideoModelKind model, int seconds) => Of(model, seconds).Seconds;

    /// <summary>The length whose video has exactly this many pieces of this many frames, or null when the model offers none.</summary>
    public static VideoLength? Match(VideoModelKind model, int frames, int pieces = 1) =>
        For(model).FirstOrDefault(l => l.Frames == frames && l.Pieces == pieces);

    /// <summary>
    /// The length to put back for a video of these frames and pieces: its own, or the nearest shorter by how long it
    /// plays. A video whose last piece was canceled can be one no length has (LTX-2.3, two pieces of 97 frames).
    /// </summary>
    public static VideoLength Nearest(VideoModelKind model, int frames, int pieces = 1) =>
        Match(model, frames, pieces) ?? Of(model, (int)PlayedSeconds(frames, VideoKinds.Of(model)?.Fps ?? 24, pieces));

    /// <summary>How long a video plays from its first frame to its last, as a length says it: 121 frames at 24 a second are 5 seconds.</summary>
    public static double PlayedSeconds(int frames, int fps, int pieces = 1) => VideoClips.LastFrameSeconds(frames, fps, pieces);

    /// <summary>The most frames the model is asked for in one go.</summary>
    public static int MaxFrames(VideoModelKind model) => For(model).Max(l => l.Frames);

    /// <summary>
    /// True for a length a clip that goes on from another's last second can have (M40): made in one go, with the 24
    /// frames of that second in front within what the model is asked for at most. For LTX-2.3: 2 to 7 seconds.
    /// </summary>
    public static bool TakesLead(VideoModelKind model, VideoLength length) =>
        !length.InPieces && length.Frames + SoundData.LeadFrames - 1 <= MaxFrames(model);

    /// <summary>
    /// The length for these seconds when the clip goes on from another's last second: the same, else the nearest shorter
    /// that can. Held to a shorter length, it is held to the length of one part of the clip before when that one can
    /// (<paramref name="partFrames"/>; M40 step 4, the owner's choice), so the two can still be joined: five seconds
    /// after a video of 10 to 15 seconds in pieces.
    /// </summary>
    public static VideoLength OfWithLead(VideoModelKind model, int seconds, int? partFrames = null)
    {
        var all = For(model).Where(l => TakesLead(model, l)).ToList();
        var length = all.LastOrDefault(l => l.Seconds <= seconds) ?? all[0];
        return length.Seconds < seconds && partFrames is int part && all.FirstOrDefault(l => l.Frames == part) is { } same ? same : length;
    }

    /// <summary>True when a clip going on from the last second of one whose parts have these frames can be as long as one of them (and so be joined to it).</summary>
    public static bool JoinsAfterLead(VideoModelKind model, int? partFrames) =>
        partFrames is null || For(model).Any(l => TakesLead(model, l) && l.Frames == partFrames);

    /// <summary>The longest such clip, in seconds (7 for LTX-2.3).</summary>
    public static int MostWithLead(VideoModelKind model) => For(model).Where(l => TakesLead(model, l)).Max(l => l.Seconds);
}
