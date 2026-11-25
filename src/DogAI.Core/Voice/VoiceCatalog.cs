namespace DogAI.Core.Voice;

/// <summary>What a recommended voice download is for.</summary>
public enum VoiceModelUse
{
    /// <summary>Speech recognition: talking to DOG.ai (Whisper).</summary>
    Listening,

    /// <summary>A voice for reading replies aloud (Kokoro, Piper).</summary>
    Speaking,
}

/// <summary>
/// A recommended voice download. <paramref name="File"/> set: one file from the repository goes straight into the
/// voice folder (Whisper). <paramref name="Archive"/> set: one pinned archive from GitHub, unpacked into a subfolder
/// named <paramref name="Folder"/> (Supertonic). <paramref name="Pinned"/> set: exactly those files of the Hugging Face
/// repository, each with its pinned size and SHA-256, into a subfolder named <paramref name="Folder"/> (Chatterbox). None
/// of these: every file of the Hugging Face repository goes into a subfolder named <paramref name="Folder"/>.
/// </summary>
/// <param name="Kind">The kind of voice it brings, for the mark beside voices that use the graphics card.</param>
public sealed record VoiceDownload(VoiceModelUse Use, string Repo, string Title, string Blurb, long ApproxBytes, string Licence,
    string? File = null, string? Folder = null, bool Recommended = false, VoiceArchive? Archive = null,
    IReadOnlyList<PinnedFile>? Pinned = null, VoiceKind? Kind = null)
{
    /// <summary>Where it ends up, relative to the voice folder: the file name or the subfolder name.</summary>
    public string Target => File ?? Folder ?? Repo.Split('/')[^1];
}

/// <summary>
/// A voice that comes as one .tar.bz2 archive at a fixed address, with its exact size and SHA-256 (checked before it is
/// unpacked). Only the files named in <paramref name="Files"/> are taken out of it, from its top folder.
/// </summary>
/// <param name="Required">The files without which nothing is installed.</param>
public sealed record VoiceArchive(string Url, string FileName, long Bytes, string Sha256, IReadOnlyList<string> Files, IReadOnlyList<string> Required);

/// <summary>
/// The voice models DOG.ai recommends (researched 2026-11-12; sizes and licences checked on Hugging Face). Piper
/// voices whose recordings are licensed for non-commercial use only, or whose licence is unclear, are left out.
/// </summary>
public static class VoiceCatalog
{
    public const string WhisperRepo = "ggerganov/whisper.cpp";

    /// <summary>Where Supertonic 3 comes from: sherpa-onnx's own release of its voices on GitHub.</summary>
    public const string SupertonicRepo = "k2-fsa/sherpa-onnx";

    /// <summary>Supertonic 3 as sherpa-onnx publishes it (int8; the size and checksum checked in M30 step 1).</summary>
    public static VoiceArchive SupertonicArchive { get; } = new(
        $"https://github.com/{SupertonicRepo}/releases/download/tts-models/{SupertonicVoices.Package}.tar.bz2",
        SupertonicVoices.Package + ".tar.bz2", 128_774_318,
        "82fa96f91c4ef8abaae3a14a3f4153facf88bed821d1f7331cec2700f432c427", SupertonicVoices.Unpacked, SupertonicVoices.Files);

    public static IReadOnlyList<VoiceDownload> All { get; } =
    [
        new(VoiceModelUse.Listening, WhisperRepo, "Whisper large-v3 turbo",
            "99 languages with very few mistakes. Fast on a graphics card.",
            574_041_195, "MIT", File: "ggml-large-v3-turbo-q5_0.bin", Recommended: true),
        new(VoiceModelUse.Listening, WhisperRepo, "Whisper small",
            "Lighter, for many languages. Quick enough without a graphics card.",
            190_085_487, "MIT", File: "ggml-small-q5_1.bin"),
        new(VoiceModelUse.Listening, WhisperRepo, "Whisper base (English only)",
            "The smallest useful model. English only.",
            59_721_011, "MIT", File: "ggml-base.en-q5_1.bin"),

        new(VoiceModelUse.Speaking, "csukuangfj/kokoro-multi-lang-v1_0", "Kokoro v1.0",
            "54 natural voices: English, Spanish, French, Hindi, Italian, Japanese, Portuguese, Chinese.",
            401_000_000, "Apache 2.0", Folder: "kokoro-multi-lang-v1_0", Recommended: true),
        new(VoiceModelUse.Speaking, SupertonicRepo, "Supertonic 3",
            "Ten natural English voices, five women and five men. Quick without a graphics card.",
            SupertonicArchive.Bytes, "OpenRAIL-M", Folder: SupertonicVoices.Package, Archive: SupertonicArchive),
        new(VoiceModelUse.Speaking, Chatterbox.Repo, Chatterbox.Title, Chatterbox.Blurb,
            Chatterbox.Files.Sum(f => f.Bytes), Chatterbox.Licence, Folder: Chatterbox.Folder, Pinned: Chatterbox.Files, Kind: VoiceKind.Chatterbox),
        new(VoiceModelUse.Speaking, QwenTts.Repo, QwenTts.Title, QwenTts.Blurb,
            QwenTts.Files.Sum(f => f.Bytes), QwenTts.Licence, Folder: QwenTts.Folder, Pinned: QwenTts.Files, Kind: VoiceKind.Cloned),
        new(VoiceModelUse.Speaking, "csukuangfj/vits-piper-en_US-joe-medium", "Piper: Joe (US English, male)",
            "A small, very quick voice.", 81_000_000, "CC0", Folder: "vits-piper-en_US-joe-medium"),
        new(VoiceModelUse.Speaking, "csukuangfj/vits-piper-en_GB-alba-medium", "Piper: Alba (Scottish English, female)",
            "A small, very quick voice.", 81_000_000, "CC BY 4.0", Folder: "vits-piper-en_GB-alba-medium"),
        new(VoiceModelUse.Speaking, "csukuangfj/vits-piper-en_GB-cori-high", "Piper: Cori (British English, female)",
            "Higher quality, read from public-domain audiobooks.", 135_000_000, "Public domain", Folder: "vits-piper-en_GB-cori-high"),
        new(VoiceModelUse.Speaking, "csukuangfj/vits-piper-en_GB-northern_english_male-medium", "Piper: Northern English male",
            "A small, very quick voice.", 81_000_000, "CC BY-SA 4.0", Folder: "vits-piper-en_GB-northern_english_male-medium"),
    ];

    /// <summary>Sort key for Whisper files: the recommended one first, then the others in the order listed.</summary>
    public static int SpeechPreference(string fileName)
    {
        var listed = All.Where(d => d.File is not null).Select(d => d.File!).ToList();
        var i = listed.FindIndex(f => f.Equals(fileName, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? listed.Count : i;
    }

    /// <summary>True for Whisper models that only understand English ("ggml-base.en.bin").</summary>
    public static bool IsEnglishOnly(string fileName) => fileName.Contains(".en.", StringComparison.OrdinalIgnoreCase) ||
                                                        fileName.Contains(".en-", StringComparison.OrdinalIgnoreCase);

    /// <summary>A readable name for a voice pack folder or speech model file.</summary>
    public static string Title(string target)
    {
        if (All.FirstOrDefault(d => d.Target.Equals(target, StringComparison.OrdinalIgnoreCase)) is { } known) return known.Title;
        // "vits-piper-en_US-amy-medium" → "Piper: Amy (en_US, medium)"
        var parts = target.Split('-');
        if (parts.Length >= 5 && parts[0] == "vits" && parts[1] == "piper")
        {
            var name = string.Join(' ', parts[3..^1]).Replace('_', ' ');
            return $"Piper: {char.ToUpperInvariant(name[0])}{name[1..]} ({parts[2]}, {parts[^1]})";
        }
        return target;
    }

    /// <summary>"vits-piper-en_GB-alba-medium" → "en_GB". Null when the folder name does not say.</summary>
    public static string? PiperLanguage(string folder)
    {
        var parts = folder.Split('-');
        return parts.Length >= 3 && parts[2].Length == 5 && parts[2][2] == '_' ? parts[2] : null;
    }
}
