namespace DogAI.Core.Video;

/// <summary>
/// The Sound switch on the Video page (M40 step 3), and what is said about sound there: one place for the rule and the
/// words. A clip has sound only when three things hold: the switch is on (on by default, remembered:
/// <see cref="VideoControls.Sound"/>), the model makes sound (<see cref="VideoKind.HasSound"/>: LTX-2.3), and the
/// checkpoint chosen holds sound parts (<see cref="LtxCheckpointVerdict.HasSound"/>). Every other clip is silent and
/// is asked for exactly as before M40.
/// </summary>
public static class VideoSound
{
    /// <summary>True when a clip of this model and checkpoint is made with its sound.</summary>
    /// <param name="checkpointHasSound">Whether the checkpoint chosen holds sound parts; null when none is chosen.</param>
    public static bool On(bool switchOn, VideoModelKind model, bool? checkpointHasSound) =>
        switchOn && VideoKinds.Of(model) is { HasSound: true } && checkpointHasSound == true;

    /// <summary>True when the page shows the Sound group: only for a model that makes sound.</summary>
    public static bool Shown(VideoModelKind model) => VideoKinds.Of(model) is { HasSound: true };

    /// <summary>The group's id and title (it sits right after Length: the owner, 2026-12-17).</summary>
    public const string Group = "video-sound", Title = "Sound";

    /// <summary>The tick box's label (the owner's word, 2026-12-17).</summary>
    public const string Switch = "Enable sound";

    /// <summary>
    /// The line under the tick box: the owner's words (2026-12-17), longer than a help line written in a page may be,
    /// so it is kept here. Actions, speech and music were heard in the trial; places weren't, so none is named.
    /// </summary>
    public const string About = "The clip gets sound to match: actions, speech and music. Describing the sound in your sentence helps.";

    /// <summary>Said in amber for a checkpoint without sound parts, the tick box off (the owner's words).</summary>
    public const string NoParts = LtxCheckpoints.NoSound;

    /// <summary>The group's summary.</summary>
    public static string Summary(bool on) => on ? "On" : "Off";

    /// <summary>"with sound", in a clip's facts.</summary>
    public const string Fact = "with sound";

    /// <summary>
    /// The line under a first frame that is the last frame of another clip, with sound on: whether the sound carries on
    /// from that clip's last second, or starts anew (a clip without sound data: silent, or kept before M40). Null when
    /// nothing about sound is worth saying.
    /// </summary>
    /// <param name="carried">True when the clip goes on from that second (<see cref="VideoFrame.LeadFor"/> gives one).</param>
    public static string? FrameLine(VideoFrame? frame, bool soundOn, bool carried) =>
        frame is not { Continues: true } || !soundOn ? null
        : carried ? $"The sound carries on from the clip before. This clip can be at most {VideoLengths.MostWithLead(VideoModelKind.Ltx23)} seconds long" +
                    (VideoLengths.JoinsAfterLead(VideoModelKind.Ltx23, frame.Lead?.PartFrames) ? "." : ", so it can’t be joined to that one.")
        : frame.Lead is not null ? OtherCheckpoint
        : "The clip before has no sound to go on from, so this clip’s sound starts anew.";

    /// <summary>
    /// Why a clip with sound doesn't carry it on (step 4, from the review): the clip before was made with another
    /// checkpoint, and only a clip of the same checkpoint goes on from its sound.
    /// </summary>
    public const string OtherCheckpoint = "The clip before was made with another checkpoint, so this clip’s sound starts anew.";

    /// <summary>
    /// Said before Join when one of the two clips has sound and the other hasn't: the part without is silent in the
    /// joined video. Null when both have sound or neither has.
    /// </summary>
    public static string? JoinLine(bool beforeHasSound, bool madeHasSound) =>
        beforeHasSound == madeHasSound ? null
        : beforeHasSound ? "This clip has no sound, so its part of the joined video is silent."
        : "The clip before has no sound, so its part of the joined video is silent.";

    /// <summary>
    /// Added to the note after Continue the clip while the next clip is made with sound: whether the sound carries on from
    /// the clip's last second, or starts anew (a clip without sound data). Continue the clip leaves the Sound switch as it is.
    /// </summary>
    /// <param name="heldTo">The length the next clip is held to because it carries the sound on, or null when it keeps its own.</param>
    /// <param name="otherCheckpoint">True when it has sound but was made with another checkpoint than the one chosen.</param>
    public static string Continued(bool carries, int? heldTo, bool otherCheckpoint = false) =>
        carries
            ? " The next clip goes on from its last second, so the sound carries on." +
              (heldTo is not { } held ? ""
               : held < VideoLengths.MostWithLead(VideoModelKind.Ltx23) ? $" It’s held to {VideoPanels.SecondsWords(held)}, as long as one part of the clip before, so the two can be joined."
               : $" A clip that does that is at most {VideoPanels.SecondsWords(held)} long.")
            : otherCheckpoint ? " It was made with another checkpoint, so the next clip’s sound starts anew."
            : " It has no sound to go on from, so the next clip’s sound starts anew.";

    /// <summary>
    /// The file the player is given (M40 step 3): the silent WebM with its sound written in (<see cref="WebmSound"/>),
    /// made when the clip is shown and never kept; the silent file as it is for a clip without sound, or when the two
    /// can't be put together (the player then shows the picture alone).
    /// </summary>
    public static byte[] ForPlayer(byte[] webm, ClipSound? sound) =>
        sound is null ? webm : WebmSound.Write(webm, sound, out _) ?? webm;

    /// <summary>The same from a kept clip's own bytes (<see cref="Clip.Sound"/>).</summary>
    public static byte[] ForPlayer(byte[] webm, byte[]? sound) => ForPlayer(webm, sound is null ? null : new ClipSound(sound));

    /// <summary>
    /// The file Save as a file… writes: the WebM with its sound, or the silent one for a clip without. Null with why in
    /// words when the two can't be put together (nothing is saved then: a file without its sound would be another file).
    /// </summary>
    public static byte[]? ForFile(byte[] webm, ClipSound? sound, out string? problem)
    {
        problem = null;
        if (sound is null) return webm;
        if (WebmSound.Write(webm, sound, out var why) is { } file) return file;
        problem = "The video and its sound couldn’t be put into one file. " + why;
        return null;
    }

    /// <summary>Added to the note after Make one like this on a clip made without sound, by a model that makes it.</summary>
    public const string PutBackSilent = " It was made without sound. With **Enable sound** on and **Same seed** under **Seed**, **Generate** makes the same picture with its sound.";
}
