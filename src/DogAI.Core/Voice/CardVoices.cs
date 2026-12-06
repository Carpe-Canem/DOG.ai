using DogAI.Core.Text;
using DogAI.Core.Models;

namespace DogAI.Core.Voice;

/// <summary>A file DOG.ai downloads only in the form it was tried with: its exact size and SHA-256.</summary>
public sealed record PinnedFile(string Name, long Bytes, string Sha256);

/// <summary>
/// Chatterbox Turbo (M30 step 3): one English voice spoken on the graphics card by the voice engine (a llama.cpp build
/// of its own, <see cref="VoiceEngine"/>). The two files are ggml-org's, pinned as the trial heard and timed them (M30
/// step 1: preferred over Kokoro in 6 of 7 passages; 0.10 to 0.15 of its playing time to make, also beside a writing
/// chat model; 2.2 to 2.7 GB of graphics memory).
/// </summary>
public static class Chatterbox
{
    public const string Title = "Chatterbox Turbo";

    /// <summary>The Hugging Face repository both files come from.</summary>
    public const string Repo = "ggml-org/chatterbox-turbo-GGUF";

    /// <summary>Its folder in the voice folder (what <see cref="VoiceId.Model"/> holds).</summary>
    public const string Folder = "chatterbox-turbo-GGUF";

    /// <summary>Its one built-in voice, as the engine names it.</summary>
    public const string Speaker = "default";

    public static PinnedFile Model { get; } = new("chatterbox-turbo-Q8_0.gguf", 481_791_712,
        "c3b93d3c65327ef5affbdf6c7975475782bb29bc70357c7e863e2d564cadf70f");

    public static PinnedFile Projector { get; } = new("mmproj-chatterbox-turbo-F16.gguf", 555_371_392,
        "de86b2ead959ba7ffc487ac2ba278e99aed0ef3b5bd04f083352b36c9b86738f");

    public static IReadOnlyList<PinnedFile> Files { get; } = [Model, Projector];

    /// <summary>How the files are told apart from any other GGUF: the model's <c>general.name</c> …</summary>
    public const string HeaderName = "chatterbox-turbo";

    /// <summary>… and the projector's <c>clip.gen.audio.projector_type</c> (the part that turns its tokens into sound).</summary>
    public const string ProjectorType = "chatterbox";

    /// <summary>What it holds on the graphics card, as the trial measured it (2.2 to 2.7 GB), for the mark beside it.</summary>
    public const double AboutGb = 2.5;

    /// <summary>
    /// The free graphics memory it must find before it comes onto the card: its peak in the trial (2.76 GB) and a
    /// quarter of a gigabyte. With less, llama.cpp would spill into Windows' shared memory and crawl, so another voice
    /// reads instead (<see cref="CardVoiceWords.NoRoom"/>).
    /// </summary>
    public const long NeedBytes = 3L * 1024 * 1024 * 1024;

    /// <summary>The name a list shows for its voice.</summary>
    public const string VoiceLabel = "Chatterbox (English)";

    public const string Blurb = "One very natural English voice. It runs on the graphics card, beside the chat model.";

    public const string Licence = "MIT";

    /// <summary>
    /// The most sound frames a piece may be given (<c>n_predict</c>): the engine makes about 24 a second and a sentence of
    /// 88 letters took 113. Four frames a letter leaves room three times over, and a voice that runs on (the trial's
    /// lesson with a cloned voice) stops within a few seconds of where the words would have ended.
    /// </summary>
    public static int FramesFor(string text) => Math.Clamp(200 + 4 * text.Length, 200, 4096);
}

/// <summary>The kinds of voice that need the graphics card, and the mark shown beside them wherever voices are chosen.</summary>
public static class CardVoices
{
    public static bool OnCard(VoiceKind kind) => kind switch
    {
        VoiceKind.Chatterbox or VoiceKind.Cloned => true,
        VoiceKind.Windows or VoiceKind.Kokoro or VoiceKind.Piper or VoiceKind.Supertonic => false,
        _ => false,
    };

    /// <summary>"Uses the graphics card · about 2.5 GB" for a card voice, else null.</summary>
    public static string? Mark(VoiceKind kind) => kind switch
    {
        VoiceKind.Chatterbox => MarkOf(Chatterbox.AboutGb),
        VoiceKind.Cloned => MarkOf(QwenTts.AboutGb),
        VoiceKind.Windows or VoiceKind.Kokoro or VoiceKind.Piper or VoiceKind.Supertonic => null,
        _ => null,
    };

    private static string MarkOf(double gb) => $"Uses the graphics card · about {gb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} GB";

    /// <summary>
    /// The speeds Chatterbox and cloned voices are given by DOG.ai's own change of pace (<see cref="VoicePace"/>, M36):
    /// the owner chose 0.9× to 1.25× after the trial (2026-12-06; Chatterbox at 1.25 was never heard).
    /// </summary>
    public const double PaceMin = 0.9, PaceMax = 1.25;

    /// <summary>The range as a pair, for lists and checks.</summary>
    public static (double Min, double Max) PaceRange => (PaceMin, PaceMax);

    /// <summary>
    /// The pace a card voice's piece is changed by for a speed: snapped to the 0.05 grid in doubles (so a speed carried
    /// as a float becomes the trial's 1.1, not 1.100000023), then held at the ends of <see cref="PaceRange"/>.
    /// </summary>
    public static double PaceFor(double speed) =>
        double.IsFinite(speed) ? Math.Clamp(Math.Round(speed * 20, MidpointRounding.AwayFromZero) / 20, PaceMin, PaceMax) : 1;

    /// <summary>
    /// The line under Settings › Voice's <b>Speed</b> while Chatterbox, Qwen3-TTS or both are on this PC (M36 step 3; it
    /// replaced M30's "speaks at its own pace" lines, untrue since step 2): their range.
    /// </summary>
    public static string RangeNote(bool chatterbox, bool cloned) =>
        $"{RangeWho(chatterbox, cloned)} {(chatterbox && !cloned ? "goes" : "go")} from {VoiceSpeedWords.Times(PaceMin)} to {VoiceSpeedWords.Times(PaceMax)}.";

    /// <summary>What happens to a general speed outside that range (the ⓘ of <see cref="RangeNote"/>).</summary>
    public static string RangeMore(bool chatterbox, bool cloned) =>
        $"At a slower or faster setting, {(chatterbox && !cloned ? "Chatterbox stays" : "they stay")} at {VoiceSpeedWords.Times(PaceMin)} or {VoiceSpeedWords.Times(PaceMax)}.";

    private static string RangeWho(bool chatterbox, bool cloned) => (chatterbox, cloned) switch
    {
        (true, true) => "Chatterbox and cloned voices",
        (true, false) => "Chatterbox",
        _ => "Cloned voices",
    };
}

/// <summary>
/// One model the voice engine speaks on the graphics card, with what differs between them (M30 step 4, the owner's
/// decision 12: each has a speech server of its own, loaded while its voices are in use).
/// </summary>
/// <param name="Who">What the owner reads it as, at the start of a sentence: "Chatterbox", "The cloned voice".</param>
/// <param name="GuestName">What the card's log and "Unload everything" call it.</param>
public sealed record CardVoiceModel(VoiceKind Kind, string Who, string GuestName, long NeedBytes)
{
    public static CardVoiceModel Chatterbox { get; } = new(VoiceKind.Chatterbox, "Chatterbox", "the Chatterbox voice", Voice.Chatterbox.NeedBytes);

    public static CardVoiceModel Cloned { get; } = new(VoiceKind.Cloned, "The cloned voice", "the cloned-voice model (Qwen3-TTS)", QwenTts.NeedBytes);

    /// <summary>The same name in the middle of a sentence ("Chatterbox", "the cloned voice").</summary>
    public string Inside => Who.StartsWith("The ", StringComparison.Ordinal) ? "the " + Who[4..] : Who;

    public CardVoiceWordsFor Words => new(this);
}

/// <summary>
/// Thrown by the card voice when it cannot speak now but another voice can read meanwhile: the voice engine is not
/// installed, a video is being made, the card has no room, the engine would not start. The message is for the owner.
/// </summary>
public sealed class CardVoiceAwayException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Speaks with a voice on the graphics card (Chatterbox or a cloned voice, through the voice engine). Implemented in DogAI.Engine.</summary>
public interface ICardSpeech
{
    /// <summary>
    /// One piece of text as sound. Throws <see cref="CardVoiceAwayException"/> when the voice cannot be on the card now
    /// (another voice reads meanwhile), <see cref="VoiceUnavailableException"/> when this text cannot be said.
    /// </summary>
    /// <param name="folder">The voice's folder (both its files are in it).</param>
    Task<AudioClip> SpeakAsync(string folder, string text, CancellationToken ct = default);

    /// <summary>
    /// The same with a clip to clone (a cloned voice: its WAV as kept, M30 step 4). A model that clones nothing says
    /// the piece in its own voice.
    /// </summary>
    Task<AudioClip> SpeakAsync(string folder, string text, byte[]? clip, CancellationToken ct = default) => SpeakAsync(folder, text, ct);

    /// <summary>Starts the engine for this voice if it can be on the card now; does nothing otherwise. Never throws.</summary>
    Task WarmUpAsync(string folder, CancellationToken ct = default);

    /// <summary>The same for a cloned voice, whose first piece then comes as quickly as the rest.</summary>
    Task WarmUpAsync(string folder, byte[]? clip, CancellationToken ct = default) => WarmUpAsync(folder, ct);

    /// <summary>Stops the engine (before its folder is replaced, or the voice deleted).</summary>
    Task StopAsync();
}

/// <summary>The words the owner reads when Chatterbox is away and another voice reads in its place.</summary>
public static class CardVoiceWords
{
    private static readonly CardVoiceWordsFor Chatterbox = new(CardVoiceModel.Chatterbox);

    public static string NoEngine => Chatterbox.NoEngine;

    public static string Video => Chatterbox.Video;

    public static string NoRoom(long freeBytes) => Chatterbox.NoRoom(freeBytes);

    public static string Failed(string why) => Chatterbox.Failed(why);

    public static string OnePiece => Chatterbox.OnePiece;

    /// <summary>"…. Kokoro's Heart (American English, female) reads meanwhile."</summary>
    public static string StandingIn(string why, VoiceId standIn) => $"{why} {standIn.Describe()} reads meanwhile.";

    internal static string Gb(long bytes) => (bytes / (1024.0 * 1024 * 1024)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";
}

/// <summary>The words for one card voice model: Chatterbox's are step 3's, word for word.</summary>
public sealed class CardVoiceWordsFor(CardVoiceModel model)
{
    public string NoEngine =>
        $"{model.Who} requires the voice engine, which isn’t installed. Install it in {ScreenNames.Name(ModelsPlaces.EnginesName)}.";

    public string Video => $"A video is being made, so {model.Inside} keeps off the graphics card until it’s done.";

    /// <summary>
    /// The same while a picture model kind holds the card (M33 step 4): for its picture, and while its idle engine keeps
    /// the card, up to two minutes after the last picture.
    /// </summary>
    public string Picture(string kind) => $"{kind} has the graphics card, so {model.Inside} keeps off it until two minutes after the last picture.";

    /// <summary>The line for a closed door: a video's, or a picture model kind's.</summary>
    public string Away(DogAI.Core.Images.CardDoor door) => door.PictureHolder is { } kind ? Picture(kind) : Video;

    public string NoRoom(long freeBytes) =>
        $"The graphics card has no room for {model.Inside} now (about {CardVoiceWords.Gb(freeBytes)} free, and it needs about {CardVoiceWords.Gb(model.NeedBytes)}).";

    public string Failed(string why) => $"{model.Who} couldn’t start: " + why;

    public string OnePiece => $"{model.Who} couldn’t say one piece of the text.";

    public string Gone => model.Kind == VoiceKind.Cloned
        ? "That cloned voice isn’t in DOG.ai anymore."
        : $"The voice \"{Voice.Chatterbox.Title}\" isn’t downloaded anymore.";
}

/// <summary>
/// The voice engine (M30 step 3, the owner's decision 7): a second copy of llama.cpp used only for voices, pinned to a
/// build the trial tested, since the stable release the chat engine uses cannot speak yet. Its files are pinned too, so
/// what is installed is exactly what was tried. A newer pin comes with a newer DOG.ai, tried the same way.
/// </summary>
public static class VoiceEngine
{
    public const string Tag = "b12651";

    public const string Flavor = "CUDA 13.5";

    /// <summary>The CUDA version the build needs from the graphics driver.</summary>
    public static readonly Version NeedsCuda = new(13, 5);

    public static PinnedFile Program { get; } = new("llama-b12651-bin-win-cuda-13.5-x64.zip", 225_702_093,
        "5ad87e0771f3a129f6461b5fc706d8c2c5e5b71b2bd1f953a4221ca4d7797fef");

    public static PinnedFile Runtime { get; } = new("cudart-llama-bin-win-cuda-13.5-x64.zip", 426_314_199,
        "c2bf4cc202bfbaaa7a0b75f5082457c3811326947bb216059b72839d844e9cba");

    public static string UrlOf(PinnedFile file) => $"https://github.com/ggml-org/llama.cpp/releases/download/{Tag}/{file.Name}";

    /// <summary>What to say instead of offering it when this PC cannot run it. Null when it can.</summary>
    public static string? Unsuitable(Version? driverCuda) => driverCuda switch
    {
        null => "The voice engine requires an NVIDIA graphics card, and no NVIDIA driver was found.",
        { } v when v < NeedsCuda => $"The voice engine requires a graphics driver that supports CUDA {NeedsCuda}. This one supports CUDA {v}. Update the NVIDIA driver, then check again.",
        _ => null,
    };
}
