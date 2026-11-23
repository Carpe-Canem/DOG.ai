namespace DogAI.Core.Voice;

/// <summary>
/// Supertonic 3 (M30 step 2): one model with ten voices, F1 to F5 (women) and M1 to M5 (men), spoken through
/// sherpa-onnx on the processor. sherpa-onnx numbers the voices by their names in order, so F1 is 0 and M5 is 9.
/// </summary>
public static class SupertonicVoices
{
    /// <summary>The package's folder in the voice folder, and its archive's name without ".tar.bz2".</summary>
    public const string Package = "sherpa-onnx-supertonic-3-tts-int8-2026-05-11";

    /// <summary>The ten voices in sherpa-onnx's own order: the index is the speaker number it is given.</summary>
    public static IReadOnlyList<string> Names { get; } = ["F1", "F2", "F3", "F4", "F5", "M1", "M2", "M3", "M4", "M5"];

    /// <summary>Denoising steps per sentence: the number the trial was heard and timed with.</summary>
    public const int Steps = 8;

    /// <summary>Supertonic speaks many languages; DOG.ai speaks English with it (the language the owner heard).</summary>
    public const string Language = "en";

    /// <summary>
    /// The speed each voice needs to speak at Kokoro's pace (M30 step 1: matched to Kokoro's playing time over seven
    /// passages). At 1.0 Supertonic speaks about a third slower than Kokoro, and that alone lost it the first round.
    /// The owner's own speed setting multiplies it.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, float> Pace = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
    {
        ["F1"] = 1.315f, ["F2"] = 1.239f, ["F3"] = 1.353f, ["F4"] = 1.142f, ["F5"] = 1.274f,
        ["M1"] = 1.178f, ["M2"] = 1.153f, ["M3"] = 0.986f, ["M4"] = 1.106f, ["M5"] = 1.175f,
    };

    /// <summary>
    /// The fastest Supertonic is asked to speak (M30 step 2: each voice heard back by Whisper). At 1.4 every voice still
    /// says a test sentence whole; at 1.6 most run words together, at 1.8 they lose them. Kokoro stays clear at 2.
    /// So above the owner's speed of about 1.1 to 1.4 (by voice) Supertonic speaks no faster.
    /// </summary>
    public const float MaxSpeed = 1.4f;

    /// <summary>The line beside Settings › Voice's speed while a Supertonic voice is on this PC.</summary>
    public const string SpeedNote = "Supertonic voices go no faster than about 1.2×.";

    /// <summary>The rest of it, behind the ⓘ.</summary>
    public const string SpeedMore = "Faster than that, their words run together, so they keep that pace at any higher setting. Kokoro, Piper and Windows voices go up to 2×.";

    /// <summary>The speaker number sherpa-onnx takes for a voice, or -1 for a name that is not one of the ten.</summary>
    public static int Sid(string name)
    {
        for (var i = 0; i < Names.Count; i++)
            if (Names[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>The speed to ask for: the voice's own pace times the owner's speed (0.5 to 2).</summary>
    public static float Speed(string name, float ownerSpeed) =>
        Math.Clamp(Pace.GetValueOrDefault(name, 1f) * Math.Clamp(ownerSpeed, 0.5f, 2f), 0.4f, MaxSpeed);

    /// <summary>"M5" → "M5 (English, male)".</summary>
    public static string Describe(string name)
    {
        if (Sid(name) < 0) return name;
        var gender = char.ToUpperInvariant(name[0]) == 'F' ? "female" : "male";
        return $"{name.ToUpperInvariant()} (English, {gender})";
    }

    /// <summary>The files the package holds, besides its LICENSE and README.md (which are kept with it).</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        "duration_predictor.int8.onnx", "text_encoder.int8.onnx", "vector_estimator.int8.onnx", "vocoder.int8.onnx",
        "tts.json", "unicode_indexer.bin", "voice.bin",
    ];

    /// <summary>Everything taken out of the archive: the model's files, its licence and its read-me.</summary>
    public static IReadOnlyList<string> Unpacked { get; } = [.. Files, "LICENSE", "README.md"];
}
