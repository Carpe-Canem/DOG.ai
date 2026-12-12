using DogAI.Core.Video;
using DogAI.Engine.Video;
using DogAI.Hub;

namespace DogAI.UI.Components.Video;

/// <summary>
/// Every video model's set of files as it is on this PC (M37 step 4): the 5B first, then each model kind. One place
/// for the Video page, its missing line and the Animate… buttons, so the three never disagree about what can be made.
/// Since M38 step 5 it reads the checkpoints folder too: LTX-2.3 can make a clip only with a checkpoint whose copy
/// DOG.ai has made (<see cref="VideoReady.CanMake"/>), not with its text encoder alone.
/// </summary>
public static class VideoSets
{
    /// <summary>The video models DOG.ai knows, in the order they are listed.</summary>
    public static IReadOnlyList<VideoModelKind> Models { get; } = [VideoModelKind.Wan22Ti2v5B, .. VideoKinds.All.Select(k => k.Kind)];

    /// <summary>
    /// Each model's set as <see cref="VideoLibrary.Look(string?, VideoModelKind, IReadOnlyCollection{VideoFileRole}?)"/>
    /// finds it, a file an unfinished download still brings counted as arriving, and the checkpoints folder as
    /// <see cref="LtxCheckpointLibrary.Look"/> finds it. Reads headers (kept by size and date): call it off the page's thread.
    /// </summary>
    public static VideoSetsNow Read(string? root, IReadOnlyList<DownloadJob> jobs) =>
        new([.. Models.Select(m => VideoLibrary.Look(root, m, VideoDownloadJobs.Arriving(jobs, root, m)))], LtxCheckpointLibrary.Look(root));

    /// <summary>The models that can make a clip now, in the listed order.</summary>
    public static IReadOnlyList<VideoModelKind> Ready(VideoSetsNow now) => [.. now.Looks.Where(l => VideoReady.CanMake(l, now.Checkpoints)).Select(l => l.Kind)];

    /// <summary>True when any model can make a clip now.</summary>
    public static bool Any(VideoSetsNow now) => now.Looks.Any(l => VideoReady.CanMake(l, now.Checkpoints));

    /// <summary>The state said by the missing line: a set arriving first, then one here in part, else none.</summary>
    public static string StateOf(IReadOnlyList<VideoLook> looks) =>
        looks.Any(l => l.State == "arriving") ? "arriving" : looks.Any(l => l.State == "incomplete") ? "incomplete" : "none";
}

/// <summary>What <see cref="VideoSets.Read"/> found: each model's set, and the checkpoints folder (empty when it is not there).</summary>
public sealed record VideoSetsNow(IReadOnlyList<VideoLook> Looks, IReadOnlyList<LtxCheckpointFile> Checkpoints);
