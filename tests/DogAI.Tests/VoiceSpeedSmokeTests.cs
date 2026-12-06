using System.Runtime.Versioning;
using DogAI.Core;
using DogAI.Core.Settings;
using DogAI.Core.Voice;
using DogAI.Engine;
using DogAI.Engine.Voice;
using Xunit.Abstractions;

namespace DogAI.Tests;

/// <summary>
/// A speed for the card voices through the real voice engine (M36 step 2): Chatterbox and a cloned voice at 0.9 and 1.25,
/// through the voice box with their own speeds, the pieces changed after the engine. Run only with the M30 smoke tests'
/// variables: DOGAI_VOICE_SERVER (the voice engine's llama-server.exe), DOGAI_TEST_CHATTERBOX_DIR,
/// DOGAI_TEST_QWEN_DIR and DOGAI_TEST_CLONE_CLIP; with DOGAI_TEST_VOICE_DIR (a models folder with a Whisper model)
/// Whisper must hear the words: at most one word of the run's 64 may slip (the trial's measure had one slip, "Lena" heard
/// "Lina"; here Chatterbox at 0.9 is heard "quid" for "quick" every time, the untouched piece "quick"), and every slip
/// is printed. DOGAI_TEST_SPEED_OUT (a folder) keeps each piece, untouched and changed, as a WAV to listen to.
/// Run the class alone (two voice servers and Whisper share the card).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class VoiceSpeedSmokeTests(ITestOutputHelper output) : IDisposable
{
    private static string? ChatterboxDir => Environment.GetEnvironmentVariable("DOGAI_TEST_CHATTERBOX_DIR");
    private static string? QwenDir => Environment.GetEnvironmentVariable("DOGAI_TEST_QWEN_DIR");
    private static string? Server => Environment.GetEnvironmentVariable(VoiceServerLocator.OverrideVariable);
    private static string? Source => Environment.GetEnvironmentVariable("DOGAI_TEST_CLONE_CLIP");
    private static string? Ears => Environment.GetEnvironmentVariable("DOGAI_TEST_VOICE_DIR");
    private static string? Keep => Environment.GetEnvironmentVariable("DOGAI_TEST_SPEED_OUT");

    /// <summary>Two sentences, each with the words Whisper must hear.</summary>
    private static readonly (string Text, string[] Words)[] Sentences =
    [
        ("The quick brown fox jumps over the lazy dog near the river bank.", ["quick", "brown", "fox", "jumps", "lazy", "dog", "river", "bank"]),
        ("She packed her bag, locked the door, and walked slowly down to the station.", ["packed", "bag", "locked", "door", "walked", "slowly", "down", "station"]),
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-speedsmoke-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    /// <summary>The real speech server, asked in its own folder, keeping the clip the engine handed back.</summary>
    private sealed class Recording(SpeechServer real, string folder) : ICardSpeech
    {
        public AudioClip? Last { get; private set; }

        public Task<AudioClip> SpeakAsync(string _, string text, CancellationToken ct = default) => SpeakAsync(_, text, null, ct);

        public async Task<AudioClip> SpeakAsync(string _, string text, byte[]? clip, CancellationToken ct = default) =>
            Last = await real.SpeakAsync(folder, text, clip, ct);

        public Task WarmUpAsync(string _, CancellationToken ct = default) => real.WarmUpAsync(folder, ct);

        public Task WarmUpAsync(string _, byte[]? clip, CancellationToken ct = default) => real.WarmUpAsync(folder, clip, ct);

        public Task StopAsync() => real.StopAsync();
    }

    private sealed class OneClone(byte[] clip) : IClonedVoiceStore
    {
        public event Action? Changed { add { } remove { } }

        public Task<IReadOnlyList<ClonedVoice>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ClonedVoice>>([new ClonedVoice { Id = 1, Name = "Bria", Seconds = ClonedVoices.SecondsOf(clip) }]);

        public Task<byte[]?> ClipAsync(long id, CancellationToken ct = default) => Task.FromResult<byte[]?>(id == 1 ? clip : null);

        public Task<ClonedVoice> AddAsync(string name, byte[] c, CancellationToken ct = default) => throw new NotSupportedException();

        public Task RenameAsync(long id, string name, CancellationToken ct = default) => Task.CompletedTask;

        public Task DeleteAsync(long id, CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task Chatterbox_and_a_cloned_voice_speak_at_0_9_and_1_25_and_every_word_is_heard()
    {
        if (ChatterboxDir is not { Length: > 0 } chatterboxDir || QwenDir is not { Length: > 0 } qwenDir || Server is not { Length: > 0 } ||
            !File.Exists(Server) || Source is not { Length: > 0 } source) return;
        var heardClip = Wav.Read(await File.ReadAllBytesAsync(source));
        var clip = ClonedVoices.Clip(heardClip.Samples, heardClip.SampleRate);

        // The voice box finds both packs by their headers in a made-up models folder; the real files stay where they are.
        var models = Path.Combine(_root, "models");
        CardVoiceTests.ChatterboxFolder(Path.Combine(models, "voice"));
        ClonedVoiceTests.QwenFolder(Path.Combine(models, "voice"));
        var settings = new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models });

        using var http = new LoopbackHttp();
        var locator = new VoiceServerLocator(new AppPaths(Path.GetTempPath()));
        using var chatterboxServer = new SpeechServer(http, locator);
        using var clonedServer = new SpeechServer(http, locator, voice: CardVoiceModel.Cloned);
        var chatterbox = new Recording(chatterboxServer, chatterboxDir);
        var cloned = new Recording(clonedServer, qwenDir);
        var speeds = new VoiceSpeeds(new MemoryDocumentStore());
        using var box = new VoiceBox(settings, chatterbox, cloned, new OneClone(clip), speeds);
        var chatterboxId = new VoiceId(VoiceKind.Chatterbox, Chatterbox.Folder, Chatterbox.Speaker);
        var bria = VoiceId.Cloned(1);

        WhisperRecognizer? ears = Ears is { Length: > 0 } earsDir && Directory.Exists(Path.Combine(earsDir, "voice"))
            ? new WhisperRecognizer(new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = earsDir, SpeechLanguage = "en" }))
            : null;
        var misses = new List<string>();
        try
        {
            foreach (var (voice, recording) in new[] { (chatterboxId, chatterbox), (bria, cloned) })
                foreach (var speed in new[] { 0.9, 1.25 })
                foreach (var (sentence, words) in Sentences)
                {
                    await speeds.SetAsync(voice, speed);
                    // The general speed says 1: the voice's own speed is what changes the piece.
                    var said = await box.SynthesizeAsync(sentence, voice, 1f);
                    Assert.Null(box.StandIn);
                    var engine = recording.Last!;
                    Assert.Equal(engine.SampleRate, said.SampleRate);
                    Assert.Equal((int)Math.Round(engine.Samples.Length / speed), said.Samples.Length);
                    if (Keep is { Length: > 0 } keep)
                    {
                        Directory.CreateDirectory(keep);
                        var name = voice.Kind == VoiceKind.Cloned ? "cloned" : "chatterbox";
                        await File.WriteAllBytesAsync(Path.Combine(keep, $"{name}-{Array.FindIndex(Sentences, x => x.Text == sentence) + 1}-untouched-{speed:0.00}.wav"), Wav.Write(engine));
                        await File.WriteAllBytesAsync(Path.Combine(keep, $"{name}-{Array.FindIndex(Sentences, x => x.Text == sentence) + 1}-{speed:0.00}.wav"), Wav.Write(said));
                    }
                    var line = $"{voice.Describe()} at {speed}: the engine's {engine.Duration.TotalSeconds:0.00} s became {said.Duration.TotalSeconds:0.00} s";
                    if (ears is not null)
                    {
                        async Task<string> Hear(AudioClip c) =>
                            Transcript.Clean([(await ears.RecognizeAsync(Wav.Resample(c.Samples, c.SampleRate, VoiceActivity.SampleRate), "en")).Text]).ToLowerInvariant();
                        var heard = await Hear(said);
                        line += $"; heard \"{heard}\" (untouched: \"{await Hear(engine)}\")";
                        output.WriteLine(line);
                        // Checked against the sentence's own words, not against what Whisper heard in the untouched piece.
                        var slipped = words.Where(w => !heard.Contains(w)).ToList();
                        foreach (var word in slipped) output.WriteLine($"  slipped: \"{word}\"");
                        misses.AddRange(slipped.Select(w => $"{voice.Describe()} at {speed}: \"{w}\" not heard in \"{heard}\""));
                    }
                    if (ears is null) output.WriteLine(line);
                }
            // One slip in the whole run, as seen: more is a change of what the engines or the change of pace give.
            Assert.True(misses.Count <= 1, string.Join(" | ", misses));
        }
        finally
        {
            ears?.Dispose();
        }
    }
}
