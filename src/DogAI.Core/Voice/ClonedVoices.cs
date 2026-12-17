using System.Buffers.Binary;
using DogAI.Core.Models;

namespace DogAI.Core.Voice;

/// <summary>
/// Qwen3-TTS 1.7B Base (M30 step 4): the model that speaks cloned voices on the graphics card, through the voice engine.
/// The two files are ggml-org's, pinned as the trial heard and timed them (M30 step 1: the same person in 2 of 3 clips,
/// preferred over Kokoro in 6 of 7 passages). Its projector clones from the clip's sound only (its speaker encoder); it
/// has no part that reads the clip's words, so no transcript is sent or kept (the owner's decision 13).
/// </summary>
public static class QwenTts
{
    public const string Title = "Qwen3-TTS (cloned voices)";

    /// <summary>Its name inside a sentence.</summary>
    public const string ShortName = "Qwen3-TTS";

    public const string Repo = "ggml-org/Qwen3-TTS-12Hz-1.7B-Base-GGUF";

    /// <summary>Its folder in the voice folder.</summary>
    public const string Folder = "Qwen3-TTS-12Hz-1.7B-Base-GGUF";

    public static PinnedFile Model { get; } = new("Qwen3-TTS-12Hz-1.7B-Base-Q8_0.gguf", 1_847_874_400,
        "ac7931aeb2e7aad1a6ed6602d353a5679c9d096b18ce8204ac730a8408d572e1");

    public static PinnedFile Projector { get; } = new("mmproj-Qwen3-TTS-12Hz-1.7B-Base-Q8_0.gguf", 446_422_912,
        "6fd65188839bcd6ecc91b277ad471e22a0edfada4699a0fe82f1165c18cfcce2");

    public static IReadOnlyList<PinnedFile> Files { get; } = [Model, Projector];

    /// <summary>How the files are known: the model's <c>general.architecture</c> …</summary>
    public const string Architecture = "qwen3tts";

    /// <summary>… and a projector with both its sound part (<c>clip.gen.audio.projector_type</c>) …</summary>
    public const string ProjectorType = "qwen3tts_gen";

    /// <summary>… and the speaker encoder that hears a clip (<c>clip.audio.projector_type</c>): without it nothing clones.</summary>
    public const string SpeakerEncoderType = "qwen3tts_spkenc";

    /// <summary>What it holds on the graphics card, measured in M30 steps 1 and 4 (4.5 to 4.6 GB), for the mark beside its voices.</summary>
    public const double AboutGb = 4.6;

    /// <summary>
    /// The free graphics memory it must find before it comes onto the card: its peak (4.63 GB, M30 step 4) and about
    /// a third of a gigabyte. With less, another voice reads instead.
    /// </summary>
    public const long NeedBytes = 5L * 1024 * 1024 * 1024;

    public const string Blurb = "Makes voices from a short clip of someone speaking. It runs on the graphics card, beside the chat model.";

    public const string Licence = "Apache 2.0";

    /// <summary>Sound frames a second, measured (M30 step 4: 12, 24, 48 and 96 frames gave 0.96, 1.92, 3.84 and 7.68 s).</summary>
    public const double FramesPerSecond = 12.5;

    /// <summary>
    /// The most sound frames a piece may be given (<c>n_predict</c>): a 217-letter sentence took 141 frames (0.65 a
    /// letter), so two a letter leaves room three times over, and a clone that runs on (the trial saw one with another
    /// model) stops within seconds of where the words would have ended.
    /// </summary>
    public static int FramesFor(string text) => Math.Clamp(60 + 2 * text.Length, 60, 1500);
}

/// <summary>A voice the owner made from a clip (M30 step 4). Kept only in the database (encrypted when the lock is on).</summary>
public sealed class ClonedVoice
{
    public long Id { get; set; }

    /// <summary>The owner's name for it (<see cref="ClonedVoices.CleanName"/>).</summary>
    public string Name { get; set; } = "";

    /// <summary>The clip's length, readable without the clip.</summary>
    public double Seconds { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// The clip: a WAV as <see cref="Wav.Write"/> writes it (16-bit mono at <see cref="ClonedVoices.SampleRate"/>) that
    /// passed <see cref="ClonedVoices.Problem"/>. Sent to the voice engine with every piece the voice says. Null in lists.
    /// </summary>
    public byte[]? Clip { get; set; }
}

/// <summary>Keeps the voices the owner made. Implemented in DogAI.Data.</summary>
public interface IClonedVoiceStore
{
    /// <summary>Every voice, without its clip, oldest first.</summary>
    Task<IReadOnlyList<ClonedVoice>> ListAsync(CancellationToken ct = default);

    /// <summary>The clip of one voice, or null when it is gone.</summary>
    Task<byte[]?> ClipAsync(long id, CancellationToken ct = default);

    /// <summary>Keeps a new voice. The clip must pass <see cref="ClonedVoices.Problem"/> and the name <see cref="ClonedVoices.NameProblem"/>.</summary>
    Task<ClonedVoice> AddAsync(string name, byte[] clip, CancellationToken ct = default);

    /// <summary>Gives a voice another name; the clip is not touched.</summary>
    Task RenameAsync(long id, string name, CancellationToken ct = default);

    Task DeleteAsync(long id, CancellationToken ct = default);

    /// <summary>Raised after a voice is added, renamed or deleted. May come from a background thread.</summary>
    event Action? Changed;
}

/// <summary>The rules for a cloned voice's clip and name, and the words around making one.</summary>
public static class ClonedVoices
{
    /// <summary>The clip's sample rate: the trial's clips were 24 kHz, and the engine heard a 16 kHz copy differently.</summary>
    public const int SampleRate = 24_000;

    public const double MinSeconds = 5;

    public const double MaxSeconds = 30;

    public const int MaxName = 40;

    /// <summary>
    /// The largest file read when a clip is chosen from a file (a long recording is cut to its first 30 s). The page
    /// decodes the whole file before it cuts it: an hour of MP3 (57 MB) took the browser control to 1.2 GB (M30 step 5),
    /// so 100 MB keeps that near 2 GB.
    /// </summary>
    public const long MaxFileBytes = 100L * 1024 * 1024;

    /// <summary>While a chosen file is being read in the page.</summary>
    public const string ReadingFile = "Reading the recording… a long one takes a few seconds.";

    private const int HeaderBytes = 44;

    /// <summary>The group voice lists show the owner's voices under.</summary>
    public const string Group = "Your voices";

    /// <summary>
    /// Why these bytes may not be kept or sent as a clip, or null: exactly the WAV <see cref="Wav.Write"/> makes (a 44-byte
    /// header, 16-bit mono PCM at <see cref="SampleRate"/>, nothing else in the file), 5 to 30 seconds long, not silent.
    /// </summary>
    public static string? Problem(byte[]? wav)
    {
        if (wav is null || wav.Length < HeaderBytes) return "The clip isn’t a sound DOG.ai made.";
        var s = wav.AsSpan();
        var data = BinaryPrimitives.ReadInt32LittleEndian(s[40..]);
        if (!s[..4].SequenceEqual("RIFF"u8) || BinaryPrimitives.ReadInt32LittleEndian(s[4..]) != 36 + data
            || !s[8..16].SequenceEqual("WAVEfmt "u8) || BinaryPrimitives.ReadInt32LittleEndian(s[16..]) != 16
            || BinaryPrimitives.ReadInt16LittleEndian(s[20..]) != 1 || BinaryPrimitives.ReadInt16LittleEndian(s[22..]) != 1
            || BinaryPrimitives.ReadInt32LittleEndian(s[24..]) != SampleRate || BinaryPrimitives.ReadInt32LittleEndian(s[28..]) != SampleRate * 2
            || BinaryPrimitives.ReadInt16LittleEndian(s[32..]) != 2 || BinaryPrimitives.ReadInt16LittleEndian(s[34..]) != 16
            || !s[36..40].SequenceEqual("data"u8) || data < 0 || data % 2 != 0 || HeaderBytes + data != wav.Length)
            return "The clip isn’t a sound DOG.ai made.";
        var seconds = data / 2.0 / SampleRate;
        if (seconds < MinSeconds - 0.01) return TooShort(seconds);
        if (seconds > MaxSeconds + 0.01) return $"The clip is {seconds:0} seconds long, and a voice is made from {MaxSeconds:0} seconds at most.";
        var loudest = 0;
        for (var i = HeaderBytes; i < wav.Length; i += 2) loudest = Math.Max(loudest, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(s[i..])));
        if (loudest < 330) return "The clip is silent. Nothing was heard. Check the microphone, or choose another file.";
        return null;
    }

    public static string TooShort(double seconds) =>
        $"The clip is {seconds:0.0} seconds long. A voice requires at least {MinSeconds:0} seconds of someone speaking.";

    /// <summary>The clip's length in seconds, from its size (only for a clip that passed <see cref="Problem"/>).</summary>
    public static double SecondsOf(byte[] wav) => (wav.Length - HeaderBytes) / 2.0 / SampleRate;

    /// <summary>
    /// Sound as the clip to keep: at <see cref="SampleRate"/>, cut to its first <see cref="MaxSeconds"/>, written by
    /// <see cref="Wav.Write"/>. Whatever came in (a recording, a file read in the page) is never kept as it was.
    /// </summary>
    public static byte[] Clip(float[] samples, int rate)
    {
        var at = rate == SampleRate ? samples : Wav.Resample(samples, rate, SampleRate);
        var most = (int)(MaxSeconds * SampleRate);
        if (at.Length > most) at = at[..most];
        return Wav.Write(new AudioClip(at, SampleRate));
    }

    /// <summary>16-bit mono samples (what the page hands over) as samples between -1 and 1.</summary>
    public static float[] FromPcm16(ReadOnlySpan<byte> pcm)
    {
        var samples = new float[pcm.Length / 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = BinaryPrimitives.ReadInt16LittleEndian(pcm[(i * 2)..]) / 32768f;
        return samples;
    }

    /// <summary>A name on one line with single spaces, or null when nothing is left.</summary>
    public static string? CleanName(string? name)
    {
        if (name is null) return null;
        var clean = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return clean.Length == 0 ? null : clean;
    }

    public static string? NameProblem(string? name) => CleanName(name) switch
    {
        null => "Give the voice a name.",
        { Length: > MaxName } => $"A voice's name is at most {MaxName} letters.",
        _ => null,
    };

    /// <summary>The line every way of making a voice shows, never behind an ⓘ (the plan: consent; the Fish licences ask it too).</summary>
    public const string Consent = "Only copy a voice you have the right to copy: your own, or that of someone who has said yes.";

    /// <summary>The tick the owner must give before a voice is made.</summary>
    public const string ConsentTick = "This is my own voice, or the person whose voice it is has agreed to it being copied.";

    public const string About = "Create a voice from 5 to 30 seconds of someone speaking.";

    public const string AboutMore =
        "Record someone in DOG.ai, or choose a recording. The voice made from it can read replies, characters and stories. Speak naturally, in a quiet room, in the voice you want copied. DOG.ai keeps the clip only in its own data (locked with it when the lock is on), never as a file of its own. The voice speaks with Qwen3-TTS on the graphics card.";

    /// <summary>When talking to DOG.ai took the microphone while a clip was being recorded.</summary>
    public const string RecordingTaken = "The recording stopped, because something else took the microphone.";

    /// <summary>"0:14" for a clip's length.</summary>
    public static string Length(double seconds)
    {
        var whole = (int)Math.Round(seconds);
        return $"{whole / 60}:{whole % 60:00}";
    }

    public static string NoModel =>
        $"Making a voice requires {QwenTts.Title}. Get it in {ModelsPlaces.GetVoiceName}.";


    public const string FileNotSound = "That file couldn’t be read as sound. Choose a WAV, MP3, M4A, OGG or FLAC recording.";

    public static string FileTooLarge => $"That file is larger than {MaxFileBytes / (1024 * 1024)} MB. Choose a shorter recording.";

    public static string Shortened(double seconds) =>
        $"The recording is {Length(seconds)} long, so DOG.ai uses its first {MaxSeconds:0} seconds.";
}
