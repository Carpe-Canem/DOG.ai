namespace DogAI.Core.Images;

/// <summary>
/// The checkpoint families DOG.ai knows. Every SDXL checkpoint has the same shape, so an SDXL family is told by name.
/// <see cref="Anima"/> (M35) is no SDXL family: it is told by the file's own tensors, never by a name or a card.
/// Saved by name on a settings card: new families go last.
/// </summary>
public enum ImageFamily
{
    /// <summary>Plain SDXL or a family DOG.ai does not recognise: prompts in sentences.</summary>
    Sdxl,
    Illustrious,
    NoobAI,
    Pony,

    /// <summary>
    /// Anima (M35): a diffusion model alone, drawn with two shared files (<see cref="AnimaFiles"/>). Tags as for
    /// Illustrious; its own quality, negative and rating words; two or more people written grouped.
    /// </summary>
    Anima,
}

/// <summary>Which Anima checkpoint a file is, guessed from its name's whole words (M35). It only picks the card's starting numbers.</summary>
public enum AnimaVariant
{
    /// <summary>Base and anything not named otherwise: 30 steps at guidance 4.5, with score words.</summary>
    Base,

    /// <summary>"aesthetic" in the name: Base's numbers without score words (its makers' page).</summary>
    Aesthetic,

    /// <summary>"turbo" in the name: 10 steps at guidance 1.</summary>
    Turbo,
}

/// <summary>How a checkpoint wants its prompt written.</summary>
public enum PromptStyle
{
    /// <summary>Danbooru-style tags separated by commas ("1girl, silver hair, forest").</summary>
    Tags,

    /// <summary>Plain sentences ("A woman with silver hair standing in a forest").</summary>
    Sentences,
}

/// <summary>The engine's sampler and scheduler names, as sd-server takes them (read from its --help, build master-1094).</summary>
public static class SamplerNames
{
    public static IReadOnlyList<(string Id, string Title)> Samplers { get; } =
    [
        ("euler_a", "Euler a"),
        ("euler", "Euler"),
        ("dpm++2m", "DPM++ 2M"),
        ("dpm++2s_a", "DPM++ 2S a"),
        ("dpm++2m_sde", "DPM++ 2M SDE"),
        ("dpm2", "DPM2"),
        ("heun", "Heun"),
        ("ipndm", "iPNDM"),
        ("lcm", "LCM"),
        ("ddim_trailing", "DDIM"),
        ("tcd", "TCD"),
    ];

    /// <summary>Null is the engine's own choice for the sampler.</summary>
    public static IReadOnlyList<(string? Id, string Title)> Schedulers { get; } =
    [
        (null, "Engine default"),
        ("karras", "Karras"),
        ("discrete", "Discrete"),
        ("exponential", "Exponential"),
        ("sgm_uniform", "SGM uniform"),
        ("simple", "Simple"),
        ("ays", "Align Your Steps"),
    ];

    public static string Title(string id) => Samplers.FirstOrDefault(s => s.Id == id).Title ?? id;
}

/// <summary>
/// What a checkpoint is drawn with. Known families start from <see cref="ForFamily"/>; the owner can change any of it on
/// the checkpoint's settings card. Saved as JSON in the settings store (see <see cref="ImageModelCatalog"/>).
/// </summary>
/// <param name="QualityBefore">Words put before every prompt ("masterpiece, best quality…").</param>
/// <param name="QualityAfter">Words put after every prompt.</param>
/// <param name="Vae">A file in the image models' vae folder, by name; null for the VAE inside the checkpoint.</param>
/// <param name="Ratings">The words this checkpoint knows for each rating; null for its family's (<see cref="RatingsOrDefault"/>).
/// Null on every card saved before M9 step 7, which then follows its family's words.</param>
public sealed record CheckpointSettings(
    ImageFamily Family,
    PromptStyle Style,
    string QualityBefore,
    string QualityAfter,
    string Negative,
    string Sampler,
    string? Scheduler,
    int Steps,
    double Guidance,
    int? ClipSkip,
    ImagePrediction Prediction,
    string? Vae = null,
    RatingWords? Ratings = null)
{
    /// <summary>The rating words in use: the card's own, else its family's.</summary>
    public RatingWords RatingsOrDefault() => Ratings ?? RatingWords.ForFamily(Family);

    public const int MinSteps = 1;
    public const int MaxSteps = ImageRequest.MaxSteps;

    /// <summary>
    /// The starting settings for a family. Sources: Illustrious from the M9 trial (docs/PLAN.md); NoobAI and NoobAI V-Pred
    /// from Laxhar's model cards on Hugging Face (2026-11-14); Pony from the author's model page (via its Hugging Face
    /// mirror); plain SDXL is the usual SDXL starting point.
    /// <para>
    /// Illustrious was tuned in M9 step 6 by looking at pictures from the owner's checkpoint (docs/PLAN.md). Sampler
    /// Euler, not the Euler a the trial started from: they looked equally good over three seeds, but with Euler a
    /// every step count gives a different picture, while with Euler 20 and 28 steps give the same one, so a Draft
    /// shows what the Standard picture will be. 28 steps and guidance 5.5 stayed (4 is flat, 7 is harsh). The other
    /// families could not be drawn with here and keep their makers' numbers.
    /// </para>
    /// </summary>
    public static CheckpointSettings ForFamily(ImageFamily family, bool vPrediction = false) => family switch
    {
        ImageFamily.Illustrious => new(family, PromptStyle.Tags,
            "masterpiece, best quality, amazing quality, very aesthetic, absurdres", "",
            "worst quality, low quality, bad quality, lowres, bad anatomy, bad hands, jpeg artifacts, signature, watermark, text",
            "euler", null, 28, 5.5, 2, vPrediction ? ImagePrediction.V : ImagePrediction.Auto),
        // The card's negative also lists a rating word and furry terms; the rating words are added by code from the
        // rating chosen in Settings → Pictures (RatingWords), and the subject is the owner's choice, so only the quality part is kept.
        ImageFamily.NoobAI when vPrediction => new(family, PromptStyle.Tags,
            "masterpiece, best quality, newest, absurdres, highres", "",
            "worst quality, old, early, low quality, lowres, signature, username, logo, bad hands, mutated hands",
            "euler", null, 30, 4.5, 2, ImagePrediction.V),
        ImageFamily.NoobAI => new(family, PromptStyle.Tags,
            "masterpiece, best quality, newest, absurdres, highres", "",
            "worst quality, old, early, low quality, lowres, signature, username, logo, bad hands, mutated hands",
            "euler_a", null, 28, 5.5, 2, ImagePrediction.Auto),
        ImageFamily.Pony => new(family, PromptStyle.Tags,
            "score_9, score_8_up, score_7_up, score_6_up, score_5_up, score_4_up", "",
            "",
            "euler_a", null, 25, 7, 2, vPrediction ? ImagePrediction.V : ImagePrediction.Auto),
        ImageFamily.Anima => ForAnima(AnimaVariant.Base),
        _ => new(ImageFamily.Sdxl, PromptStyle.Sentences,
            "", "high quality, detailed",
            "lowres, blurry, worst quality, low quality, watermark, text, signature",
            "dpm++2m", "karras", 30, 7, null, vPrediction ? ImagePrediction.V : ImagePrediction.Auto),
    };

    /// <summary>The words Anima's page asks for, with its score words: Base, Turbo and every checkpoint not named otherwise.</summary>
    public const string AnimaQuality = "masterpiece, best quality, score_7";
    public const string AnimaNegative = "worst quality, low quality, score_1, score_2, score_3, artist name, blurry, jpeg artifacts, chromatic aberration";

    /// <summary>
    /// The starting settings of an Anima checkpoint (M35). These are the cards M35 step 1's counted pictures were drawn
    /// with (docs/PLAN.md): the words from Anima's own page (Aesthetic without score words); Euler, 30 steps at guidance
    /// 4.5, chosen by eye (21 to 40 steps show the same picture with Euler, so a Draft previews Standard; guidance 4, 4.5
    /// and 5 are the same picture); Turbo 10 steps at guidance 1 (8, 10 and 12 the same picture). No scheduler is named
    /// and no clip skip is sent: the engine's own defaults for the family are right, and clip skip does nothing to it.
    /// Its rating words are <see cref="RatingWords.ForFamily"/>'s.
    /// </summary>
    public static CheckpointSettings ForAnima(AnimaVariant variant) => new(ImageFamily.Anima, PromptStyle.Tags,
        variant == AnimaVariant.Aesthetic ? "masterpiece, best quality" : AnimaQuality, "",
        variant == AnimaVariant.Aesthetic ? "worst quality, low quality, artist name, blurry, jpeg artifacts, chromatic aberration" : AnimaNegative,
        "euler", null, variant == AnimaVariant.Turbo ? 10 : 30, variant == AnimaVariant.Turbo ? 1 : 4.5, null, ImagePrediction.Auto);

    /// <summary>What is wrong with these settings in plain words, or nothing.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (Steps is < MinSteps or > MaxSteps) problems.Add($"Steps must be between {MinSteps} and {MaxSteps}.");
        if (Guidance is < 0 or > 30 || double.IsNaN(Guidance)) problems.Add("Guidance must be between 0 and 30.");
        if (ClipSkip is < 1 or > 12) problems.Add("Clip skip must be between 1 and 12.");
        if (string.IsNullOrWhiteSpace(Sampler)) problems.Add("Choose a sampler.");
        if (Vae is not null && !ImageRequest.IsSafeRelativePath(Vae)) problems.Add("The VAE must be a file in the vae folder.");
        return problems;
    }
}

/// <summary>A LoRA's own settings: the words that call it up, and how strongly it is used unless a picture says otherwise.</summary>
public sealed record LoraSettings(string TriggerWords, double Strength = 1.0)
{
    public IReadOnlyList<string> Problems() =>
        Strength is < -5 or > 5 || double.IsNaN(Strength) ? ["The strength must be between -5 and 5."] : [];
}

public static class FamilyNames
{
    public static string Title(ImageFamily family) => family switch
    {
        ImageFamily.Illustrious => "Illustrious",
        ImageFamily.NoobAI => "NoobAI",
        ImageFamily.Pony => "Pony",
        ImageFamily.Anima => "Anima",
        _ => "SDXL",
    };

    /// <summary>
    /// The families a checkpoint's card may be set to. Anima is never a choice: whether a file is an Anima checkpoint
    /// is its header's word (<see cref="AnimaFiles"/>), so an SDXL card is offered SDXL's families and an Anima
    /// checkpoint's card only its own.
    /// </summary>
    public static IReadOnlyList<ImageFamily> Offered(ImageFamily current) => current == ImageFamily.Anima
        ? [ImageFamily.Anima]
        : [.. Enum.GetValues<ImageFamily>().Where(f => f != ImageFamily.Anima)];
}
