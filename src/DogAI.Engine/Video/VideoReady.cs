using DogAI.Core.Video;

namespace DogAI.Engine.Video;

/// <summary>
/// Whether a video model can make a clip on this PC now (M38 step 5): one rule for the Video page, its missing line,
/// the Animate… buttons and On this PC › Video's "requires a video model" line, so none of them says another thing.
/// A model with pinned files can when its set is all here (<see cref="VideoLook.Ready"/>). A checkpoint kind
/// (LTX-2.3) needs more than its text encoder: a usable checkpoint whose copy DOG.ai has made and checked. Its set's
/// <see cref="VideoLook.Ready"/> alone stays what the Models section shows ("Text encoder installed").
/// </summary>
public static class VideoReady
{
    /// <summary>True when the model of <paramref name="look"/> can make a clip with what is on this PC.</summary>
    /// <param name="checkpoints">The checkpoints folder as <see cref="LtxCheckpointLibrary.Look"/> found it.</param>
    public static bool CanMake(VideoLook look, IReadOnlyList<LtxCheckpointFile> checkpoints) =>
        look.Ready && (VideoKinds.Of(look.Kind) is not { FromCheckpoint: true } || checkpoints.Any(c => c.Verdict.Usable && c.Copy == LtxCopyState.Ready));

    /// <summary>The checkpoints a checkpoint kind lists under Model: every usable one, its copy made or not.</summary>
    public static IReadOnlyList<LtxCheckpointFile> Listed(IReadOnlyList<LtxCheckpointFile> checkpoints) => [.. checkpoints.Where(c => c.Verdict.Usable)];
}
