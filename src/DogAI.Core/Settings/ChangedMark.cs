using DogAI.Core.Chat;
using DogAI.Core.Images;

namespace DogAI.Core.Settings;

/// <summary>
/// The small dot on a value changed from its default (M28 item E, default 5). Shown only where DOG.ai knows the
/// default for certain: Images' Sampling against the checkpoint's settings card, Size against Settings › Pictures'
/// start size, the hires fix (off, with the numbers Fine uses); Video's Faster (off); and the Settings entries listed
/// here. Nowhere else, so a dot never claims a default that is a guess. The dot is never colour alone: it carries
/// <see cref="Title"/> as its title and its words for screen readers.
/// </summary>
public static class ChangedMark
{
    /// <summary>The dot's words for a screen reader, and its title's start.</summary>
    public const string Label = "Changed from its default";

    /// <summary>The dot's title: "Changed from its default (Short)".</summary>
    public static string Title(string defaultText) => $"{Label} ({defaultText})";

    // Images › Make. The page compares the controls shown with what the section starts from.

    public const string SamplingDefault = "the checkpoint’s settings card";
    public const string HiresDefault = "off";

    /// <summary>Sampler, scheduler, steps, guidance, clip skip or VAE differ from the checkpoint's card.</summary>
    public static bool Sampling(ImagesSampling shown, CheckpointSettings card) => Clean(shown) != ImagesSampling.Of(card);

    /// <summary>A picture model kind's default (M33 step 4): its own numbers, the ones the M33 trial drew with.</summary>
    public const string KindSamplingDefault = "the model’s own settings";

    /// <summary>Sampler, scheduler, steps or guidance differ from a picture model kind's own (M33 step 4).</summary>
    public static bool Sampling(ImagesSampling shown, PictureKind kind) => Clean(shown) != ImagesSampling.Of(kind);

    /// <summary>The size differs from where the section starts: the starting shape at Settings' start size.</summary>
    public static bool Size(ImagesControls shown, CheckpointSettings card, PictureSize startSize)
    {
        var start = ImagesControls.StartFor(card, startSize);
        return (shown.Width, shown.Height) != (start.Width, start.Height);
    }

    /// <summary>"832 × 1216, where pictures start (Settings › Pictures)".</summary>
    public static string SizeDefault(CheckpointSettings card, PictureSize startSize)
    {
        var start = ImagesControls.StartFor(card, startSize);
        return $"{start.Width} × {start.Height}, where pictures start";
    }

    /// <summary>The hires fix is on, or its numbers are not the ones Fine uses for these steps.</summary>
    public static bool Hires(ImagesControls shown) =>
        shown.HiresOn || shown.Hires != PictureLevels.FineHires(shown.Sampling.Steps);

    // Video › Make.

    public const string FasterDefault = "off";

    public static bool Faster(bool on) => on;

    /// <summary>The Length group's default (M41 step 4): five seconds, the length of every clip before.</summary>
    public static readonly string LengthDefault = DogAI.Core.Video.VideoPanels.SecondsWords(DogAI.Core.Video.VideoLengths.Default);

    public static bool Length(int seconds) => seconds != DogAI.Core.Video.VideoLengths.Default;

    /// <summary>The Sound group's default (M40 step 3): on.</summary>
    public const string SoundDefault = "on";

    public static bool Sound(bool on) => !on;

    // Settings. Only entries whose default is fixed in code.

    public static bool Thinking(ThinkingLevel level, ThinkingLevel start) => level != start;

    public static bool Picture(PicturePreferences shown, Func<PicturePreferences, object> part) =>
        !Equals(part(shown), part(PicturePreferences.Default));

    private static ImagesSampling Clean(ImagesSampling s) => s with
    {
        Scheduler = string.IsNullOrWhiteSpace(s.Scheduler) ? null : s.Scheduler,
        Vae = string.IsNullOrWhiteSpace(s.Vae) ? null : ImageModelCatalog.Normalise(s.Vae),
    };
}
