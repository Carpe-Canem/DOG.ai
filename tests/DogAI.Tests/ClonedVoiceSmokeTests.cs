using System.Diagnostics;
using System.Runtime.Versioning;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Settings;
using DogAI.Core.Voice;
using DogAI.Engine;
using DogAI.Engine.Voice;
using Xunit.Abstractions;

namespace DogAI.Tests;

/// <summary>
/// A cloned voice through the real voice engine (M30 step 4), run only when DOGAI_VOICE_SERVER points at the voice
/// engine's llama-server.exe, DOGAI_TEST_QWEN_DIR at a folder holding Qwen3-TTS's two files and DOGAI_TEST_CLONE_CLIP at
/// a WAV of someone speaking (made into a clip as DOG.ai makes one). With DOGAI_TEST_VOICE_DIR (a models folder with a
/// Whisper model) Whisper must hear the words back.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ClonedVoiceSmokeTests(ITestOutputHelper output)
{
    private static string? Folder => Environment.GetEnvironmentVariable("DOGAI_TEST_QWEN_DIR");
    private static string? Server => Environment.GetEnvironmentVariable(VoiceServerLocator.OverrideVariable);
    private static string? Source => Environment.GetEnvironmentVariable("DOGAI_TEST_CLONE_CLIP");
    private static string? Ears => Environment.GetEnvironmentVariable("DOGAI_TEST_VOICE_DIR");

    private const string Sentence = "The quick brown fox jumps over the lazy dog near the river bank.";

    private const string Long = "When the storm finally passed over the little harbour town, the fishermen came out of their houses one by one, " +
        "looked at the broken masts and the scattered nets along the shore, and without a word began to gather what the sea had left them, " +
        "until the last of the light faded behind the purple hills.";

    /// <summary>
    /// Text that is not a plain sentence (step 2's list, and digits): each piece is said or refused in words, the engine
    /// keeps running, and the cap on a piece's length (<see cref="QwenTts.FramesFor"/>) never cuts what would be said
    /// with no cap: the same piece with a high cap comes out no longer.
    /// </summary>
    [Fact]
    public async Task Awkward_text_and_digits_are_said_whole_under_the_cap()
    {
        if (Folder is not { Length: > 0 } folder || Server is not { Length: > 0 } || !File.Exists(Server) || Source is not { Length: > 0 } source) return;
        var heardClip = Wav.Read(await File.ReadAllBytesAsync(source));
        var clip = ClonedVoices.Clip(heardClip.Samples, heardClip.SampleRate);
        using var http = new LoopbackHttp();
        using var server = new SpeechServer(http, new VoiceServerLocator(new AppPaths(Path.GetTempPath())), voice: CardVoiceModel.Cloned);
        WhisperRecognizer? ears = Ears is { Length: > 0 } models && Directory.Exists(Path.Combine(models, "voice"))
            ? new WhisperRecognizer(new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models, SpeechLanguage = "en" }))
            : null;
        try
        {
            string[] texts = ["🙂🎉", "…", "—", "$12.50 on 3/4/2026, 45% off!", "Привет, как дела?", "こんにちは、元気ですか。", "A", "(*)", "<b>bold</b> and `code`",
                "1 2 3 4 5 6 7 8 9 10.", "Call 0800 123 4567 before 11:45 on 23/11/2026, ref 88-21-07."];
            foreach (var text in texts)
            {
                try
                {
                    var said = await server.SpeakAsync(folder, text, clip);
                    var free = await server.AskUncappedAsync(folder, text, clip);
                    output.WriteLine($"\"{text}\" ({text.Length} letters, cap {QwenTts.FramesFor(text)} frames): {said.Duration.TotalSeconds:0.00} s; with a cap of 2,000: {free.Duration.TotalSeconds:0.00} s");
                    Assert.InRange(said.Duration.TotalSeconds, 0.05, 60);
                    // Cut means: the capped piece ran to its cap while the same piece with a high cap ended by itself, later.
                    // (With a high cap a piece can also run on to it: the emoji line ran 160 s once. That is what the cap is for.)
                    var cap = QwenTts.FramesFor(text) / QwenTts.FramesPerSecond;
                    var freeRanOn = free.Duration.TotalSeconds >= 2000 / QwenTts.FramesPerSecond - 0.5;
                    Assert.False(said.Duration.TotalSeconds >= cap - 0.2 && !freeRanOn && free.Duration.TotalSeconds > said.Duration.TotalSeconds + 0.5,
                        $"\"{text}\" was cut by the cap: {said.Duration.TotalSeconds:0.00} s against {free.Duration.TotalSeconds:0.00} s");
                    if (ears is not null && text.StartsWith("1 2 3", StringComparison.Ordinal))
                    {
                        var heard = Transcript.Clean([(await ears.RecognizeAsync(Wav.Resample(said.Samples, said.SampleRate, VoiceActivity.SampleRate), "en")).Text]).ToLowerInvariant();
                        output.WriteLine($"  heard \"{heard}\"");
                        Assert.True(heard.Contains("10") || heard.Contains("ten"), $"heard \"{heard}\"");
                    }
                }
                catch (VoiceUnavailableException e)
                {
                    output.WriteLine($"\"{text}\": refused: {e.Message}");
                }
                Assert.True(server.IsRunning, $"the engine stopped after \"{text}\"");
            }
        }
        finally
        {
            ears?.Dispose();
        }
    }

    [Fact]
    public async Task A_cloned_voice_speaks_with_one_slot_steps_off_for_a_video_and_comes_back_warm()
    {
        if (Folder is not { Length: > 0 } folder || Server is not { Length: > 0 } || !File.Exists(Server) || Source is not { Length: > 0 } source) return;
        var heardClip = Wav.Read(await File.ReadAllBytesAsync(source));
        var clip = ClonedVoices.Clip(heardClip.Samples, heardClip.SampleRate);
        Assert.Null(ClonedVoices.Problem(clip));
        using var http = new LoopbackHttp();
        var door = new CardDoor();
        using var server = new SpeechServer(http, new VoiceServerLocator(new AppPaths(Path.GetTempPath())), meter: null, door, CardVoiceModel.Cloned);
        WhisperRecognizer? ears = Ears is { Length: > 0 } models && Directory.Exists(Path.Combine(models, "voice"))
            ? new WhisperRecognizer(new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models, SpeechLanguage = "en" }))
            : null;
        try
        {
            async Task<string> Hear(AudioClip said) => ears is null ? "" :
                Transcript.Clean([(await ears.RecognizeAsync(Wav.Resample(said.Samples, said.SampleRate, VoiceActivity.SampleRate), "en")).Text]).ToLowerInvariant();

            var clock = Stopwatch.StartNew();
            var first = await server.SpeakAsync(folder, Sentence, clip);
            output.WriteLine($"first piece (with the start): {clock.Elapsed.TotalSeconds:0.00} s for {first.Duration.TotalSeconds:0.00} s at {first.SampleRate} Hz");
            Assert.Equal(24_000, first.SampleRate);
            Assert.InRange(first.Duration.TotalSeconds, 2, 10);
            if (ears is not null)
            {
                var heard = await Hear(first);
                Assert.True(heard.Contains("fox") && heard.Contains("dog"), $"heard \"{heard}\"");
            }

            for (var i = 0; i < 3; i++)
            {
                clock.Restart();
                var again = await server.SpeakAsync(folder, Sentence, clip);
                output.WriteLine($"piece {i + 2}: {clock.Elapsed.TotalSeconds:0.00} s for {again.Duration.TotalSeconds:0.00} s");
                Assert.True(clock.Elapsed < again.Duration * 0.5, "a loaded voice makes a piece in under half its playing time");
            }

            // One slot: its RAM stays near 3.8 GB (four slots held 7.4 GB).
            using (var process = Process.GetProcessById(server.ProcessId!.Value))
            {
                output.WriteLine($"server: working set {process.WorkingSet64 / (1024.0 * 1024 * 1024):0.00} GB, private {process.PrivateMemorySize64 / (1024.0 * 1024 * 1024):0.00} GB");
                Assert.True(process.WorkingSet64 < 5L * 1024 * 1024 * 1024, "the server holds more RAM than one slot should");
            }

            // The cap on its length never cuts a long sentence short.
            clock.Restart();
            var longClip = await server.SpeakAsync(folder, Long, clip);
            output.WriteLine($"long sentence ({Long.Length} letters, cap {QwenTts.FramesFor(Long)} frames): {clock.Elapsed.TotalSeconds:0.00} s for {longClip.Duration.TotalSeconds:0.00} s");
            Assert.InRange(longClip.Duration.TotalSeconds, 10, 50);
            if (ears is not null)
            {
                var heard = await Hear(longClip);
                Assert.True(heard.Contains("purple hills") || heard.Contains("purple hill"), $"heard \"{heard}\"");
            }

            door.Close();
            Assert.True(await ((ICardGuest)server).StepOffAsync());
            Assert.False(server.IsRunning);
            Assert.Equal(CardVoiceModel.Cloned.Words.Video, (await Assert.ThrowsAsync<CardVoiceAwayException>(() => server.SpeakAsync(folder, Sentence, clip))).Message);
            door.Open();

            // Read-aloud warms it up: the start, and one tiny piece thrown away, so the first real piece is quick.
            await server.WarmUpAsync(folder, clip);
            Assert.True(server.IsRunning);
            clock.Restart();
            var warm = await server.SpeakAsync(folder, Sentence, clip);
            output.WriteLine($"first piece after a warm-up: {clock.Elapsed.TotalSeconds:0.00} s for {warm.Duration.TotalSeconds:0.00} s");
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1.5));
        }
        finally
        {
            ears?.Dispose();
        }
    }
}
