using DogAI.Core.Video;
using DogAI.Engine.Video;
using DogAI.Hub;

namespace DogAI.UI.Components.Video;

/// <summary>
/// Every video model's set of files as it is on this PC (M37 step 4): the 5B first, then each model kind. One place
/// for the Video page, its missing line and the Animate… buttons, so the three never disagree about what can be made.
/// </summary>
public static class VideoSets
{
    /// <summary>The video models DOG.ai knows, in the order they are listed.</summary>
    public static IReadOnlyList<VideoModelKind> Models { get; } = [VideoModelKind.Wan22Ti2v5B, .. VideoKinds.All.Select(k => k.Kind)];

    /// <summary>
    /// Each model's set as <see cref="VideoLibrary.Look(string?, VideoModelKind, IReadOnlyCollection{VideoFileRole}?)"/>
    /// finds it, a file an unfinished download still brings counted as arriving. Reads headers (kept by size and
    /// date): call it off the page's thread.
    /// </summary>
    public static IReadOnlyList<VideoLook> Look(string? root, IReadOnlyList<DownloadJob> jobs) =>
        [.. Models.Select(m => VideoLibrary.Look(root, m, VideoDownloadJobs.Arriving(jobs, root, m)))];

    /// <summary>The models whose set is all here, in the listed order.</summary>
    public static IReadOnlyList<VideoModelKind> Ready(IReadOnlyList<VideoLook> looks) => [.. looks.Where(l => l.Ready).Select(l => l.Kind)];

    /// <summary>The state said by the missing line: a set arriving first, then one here in part, else none.</summary>
    public static string StateOf(IReadOnlyList<VideoLook> looks) =>
        looks.Any(l => l.State == "arriving") ? "arriving" : looks.Any(l => l.State == "incomplete") ? "incomplete" : "none";
}
