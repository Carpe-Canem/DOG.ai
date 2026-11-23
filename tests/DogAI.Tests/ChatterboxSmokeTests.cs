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
/// Chatterbox Turbo through the real voice engine (M30 step 3), run only when DOGAI_VOICE_SERVER points at the voice
/// engine's llama-server.exe and DOGAI_TEST_CHATTERBOX_DIR at a folder holding Chatterbox's two files. With
/// DOGAI_TEST_VOICE_DIR (a models folder with a Whisper model) Whisper must hear the words back.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ChatterboxSmokeTests(ITestOutputHelper output)
{
    private static string? Folder => Environment.GetEnvironmentVariable("DOGAI_TEST_CHATTERBOX_DIR");
    private static string? Server => Environment.GetEnvironmentVariable(VoiceServerLocator.OverrideVariable);
    private static string? Ears => Environment.GetEnvironmentVariable("DOGAI_TEST_VOICE_DIR");

    private const string Sentence = "The quick brown fox jumps over the lazy dog near the river bank.";

    private const string Long = "When the storm finally passed over the little harbour town, the fishermen came out of their houses one by one, " +
        "looked at the broken masts and the scattered nets along the shore, and without a word began to gather what the sea had left them, " +
        "until the last of the light faded behind the purple hills.";

    /// <summary>
    /// Text that is not a plain sentence (step 2's list): each piece is said, or refused in words
    /// (<see cref="VoiceUnavailableException"/>, which the stand-in then says); the engine never stops over one, and
    /// Chatterbox still speaks after them all.
    /// </summary>
    [Fact]
    public async Task Awkward_text_is_said_or_refused_in_words_and_chatterbox_keeps_speaking()
    {
        if (Folder is not { Length: > 0 } folder || Server is not { Length: > 0 } || !File.Exists(Server)) return;
        using var http = new LoopbackHttp();
        using var server = new SpeechServer(http, new VoiceServerLocator(new AppPaths(Path.GetTempPath())));
        string[] texts = ["🙂🎉", "…", "—", "$12.50 on 3/4/2026, 45% off!", "Привет, как дела?", "こんにちは、元気ですか。", "A", "(*)", "<b>bold</b> and `code`"];
        foreach (var text in texts)
        {
            try
            {
                var clip = await server.SpeakAsync(folder, text);
                output.WriteLine($"\"{text}\": {clip.Duration.TotalSeconds:0.00} s");
                Assert.InRange(clip.Duration.TotalSeconds, 0.05, 60);
            }
            catch (VoiceUnavailableException e)
            {
                output.WriteLine($"\"{text}\": refused: {e.Message}");
            }
            Assert.True(server.IsRunning, $"the engine stopped after \"{text}\"");
        }
        Assert.InRange((await server.SpeakAsync(folder, Sentence)).Duration.TotalSeconds, 2, 10);
    }

    [Fact]
    public async Task Chatterbox_speaks_steps_off_for_a_video_and_comes_back()
    {
        if (Folder is not { Length: > 0 } folder || Server is not { Length: > 0 } || !File.Exists(Server)) return;
        using var http = new LoopbackHttp();
        var door = new CardDoor();
        using var server = new SpeechServer(http, new VoiceServerLocator(new AppPaths(Path.GetTempPath())), meter: null, door);
        WhisperRecognizer? ears = Ears is { Length: > 0 } models && Directory.Exists(Path.Combine(models, "voice"))
            ? new WhisperRecognizer(new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models, SpeechLanguage = "en" }))
            : null;
        try
        {
            async Task<string> Hear(AudioClip clip) => ears is null ? "" :
                Transcript.Clean([(await ears.RecognizeAsync(Wav.Resample(clip.Samples, clip.SampleRate, VoiceActivity.SampleRate), "en")).Text]).ToLowerInvariant();

            var clock = Stopwatch.StartNew();
            var first = await server.SpeakAsync(folder, Sentence);
            output.WriteLine($"first piece (with the start): {clock.Elapsed.TotalSeconds:0.00} s for {first.Duration.TotalSeconds:0.00} s at {first.SampleRate} Hz");
            Assert.True(server.IsRunning);
            Assert.Equal(24_000, first.SampleRate);
            Assert.InRange(first.Duration.TotalSeconds, 2, 10);
            if (ears is not null)
            {
                var heard = await Hear(first);
                Assert.True(heard.Contains("fox") && heard.Contains("lazy dog"), $"heard \"{heard}\"");
            }

            clock.Restart();
            var again = await server.SpeakAsync(folder, Sentence);
            output.WriteLine($"second piece: {clock.Elapsed.TotalSeconds:0.00} s for {again.Duration.TotalSeconds:0.00} s");
            Assert.True(clock.Elapsed < again.Duration, "a loaded Chatterbox makes a piece faster than it plays");

            // The cap on its length never cuts a long sentence short: its last words are said.
            clock.Restart();
            var longClip = await server.SpeakAsync(folder, Long);
            output.WriteLine($"long sentence ({Long.Length} letters, cap {Chatterbox.FramesFor(Long)} frames): {clock.Elapsed.TotalSeconds:0.00} s for {longClip.Duration.TotalSeconds:0.00} s");
            Assert.InRange(longClip.Duration.TotalSeconds, 10, 40);
            if (ears is not null)
            {
                var heard = await Hear(longClip);
                Assert.True(heard.Contains("purple hills") || heard.Contains("purple hill"), $"heard \"{heard}\"");
            }

            // A video: the door closes, the voice steps off the card, and the next piece is said by another voice.
            door.Close();
            Assert.True(await ((ICardGuest)server).StepOffAsync());
            Assert.False(server.IsRunning);
            Assert.Equal(CardVoiceWords.Video, (await Assert.ThrowsAsync<CardVoiceAwayException>(() => server.SpeakAsync(folder, Sentence))).Message);
            door.Open();

            clock.Restart();
            var back = await server.SpeakAsync(folder, Sentence);
            output.WriteLine($"back after the video: {clock.Elapsed.TotalSeconds:0.00} s");
            Assert.True(server.IsRunning);
            Assert.InRange(back.Duration.TotalSeconds, 2, 10);

            // Unload everything lets it go when idle; a stop meanwhile is picked up by the next piece.
            Assert.True(await ((ICardGuest)server).LetGoAsync());
            Assert.False(server.IsRunning);
            Assert.InRange((await server.SpeakAsync(folder, "One more time.")).Duration.TotalSeconds, 0.5, 6);

            // Read-aloud starts it ahead of the first piece; with the door closed nothing is started.
            await server.StopAsync();
            door.Close();
            await server.WarmUpAsync(folder);
            Assert.False(server.IsRunning);
            door.Open();
            await server.WarmUpAsync(folder);
            Assert.True(server.IsRunning);
            clock.Restart();
            await server.SpeakAsync(folder, Sentence);
            output.WriteLine($"first piece after a warm-up: {clock.Elapsed.TotalSeconds:0.00} s");
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1.5));
        }
        finally
        {
            ears?.Dispose();
        }
    }
}
