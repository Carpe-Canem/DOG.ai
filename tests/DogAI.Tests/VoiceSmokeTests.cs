using System.Runtime.Versioning;
using DogAI.Core.Settings;
using DogAI.Core.Voice;
using DogAI.Engine.Voice;

namespace DogAI.Tests;

/// <summary>
/// The real voices and speech model, run only when DOGAI_TEST_VOICE_DIR points at a models folder whose "voice"
/// folder holds a Whisper model and voices: every kind of voice says a sentence, and Whisper must hear it back.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class VoiceSmokeTests
{
    private static string? ModelsDir => Environment.GetEnvironmentVariable("DOGAI_TEST_VOICE_DIR");

    private const string Sentence = "The quick brown fox jumps over the lazy dog near the river bank.";

    [Fact]
    public async Task Each_voice_kind_speaks_and_whisper_hears_the_words()
    {
        if (ModelsDir is not { Length: > 0 } dir || !Directory.Exists(Path.Combine(dir, "voice"))) return;
        var settings = new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = dir, SpeechLanguage = "en" });
        using var voices = new VoiceBox(settings);
        using var ears = new WhisperRecognizer(settings);
        Assert.NotNull(await ears.ModelPathAsync());

        var options = await voices.VoicesAsync();
        var picks = new[]
        {
            options.FirstOrDefault(o => o.Id is { Kind: VoiceKind.Kokoro, Speaker: "af_heart" }),
            options.FirstOrDefault(o => o.Id.Kind == VoiceKind.Piper),
            options.FirstOrDefault(o => o.Id is { Kind: VoiceKind.Supertonic, Speaker: "M5" }),
            options.FirstOrDefault(o => o.Id is { Kind: VoiceKind.Supertonic, Speaker: "F1" }),
            options.FirstOrDefault(o => o.Id.Kind == VoiceKind.Windows),
        }.OfType<VoiceOption>().ToList();
        Assert.NotEmpty(picks);

        foreach (var pick in picks)
        {
            var clip = await voices.SynthesizeAsync(Sentence, pick.Id, 1f);
            Assert.InRange(clip.Duration.TotalSeconds, 2, 10);
            var heard = await ears.RecognizeAsync(Wav.Resample(clip.Samples, clip.SampleRate, VoiceActivity.SampleRate), "en");
            var text = Transcript.Clean([heard.Text]).ToLowerInvariant();
            Assert.True(text.Contains("fox") && text.Contains("lazy dog"), $"{pick.Label}: heard \"{heard.Text}\"");
        }
    }

    /// <summary>
    /// Supertonic 3 (M30 step 2): every voice speaks at about Kokoro's pace at the owner's speed 1 (the trial matched
    /// them over seven passages), each is a voice of its own, and the fastest it is asked for (F3 at the owner's 2)
    /// still says the words (it is held at 1.4).
    /// </summary>
    [Fact]
    public async Task Supertonic_speaks_at_kokoros_pace_in_ten_voices()
    {
        if (ModelsDir is not { Length: > 0 } dir || !Directory.Exists(Path.Combine(dir, "voice"))) return;
        var settings = new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = dir, SpeechLanguage = "en" });
        using var voices = new VoiceBox(settings);
        var options = await voices.VoicesAsync();
        var supertonic = options.Where(o => o.Id.Kind == VoiceKind.Supertonic).ToList();
        if (supertonic.Count == 0) return;
        Assert.Equal(SupertonicVoices.Names, supertonic.Select(o => o.Id.Speaker));
        var kokoro = options.FirstOrDefault(o => o.Id is { Kind: VoiceKind.Kokoro, Speaker: "am_michael" });

        const string passage = "The lighthouse keeper climbed the stairs every evening, counting each step, and lit the lamp before the boats came home.";
        var lengths = new Dictionary<string, double>();
        var clips = new List<float[]>();
        foreach (var o in supertonic)
        {
            var clip = await voices.SynthesizeAsync(passage, o.Id, 1f);
            lengths[o.Id.Speaker!] = clip.Duration.TotalSeconds;
            clips.Add(clip.Samples);
        }
        if (kokoro is not null)
        {
            var k = (await voices.SynthesizeAsync(passage, kokoro.Id, 1f)).Duration.TotalSeconds;
            Console.WriteLine($"Kokoro am_michael {k:0.00} s; " + string.Join(", ", lengths.Select(l => $"{l.Key} {l.Value:0.00} s")));
            Assert.All(lengths, l => Assert.InRange(l.Value / k, 0.75, 1.3));
        }
        // Ten different voices: no two clips the same length to the sample and the same sound.
        Assert.Equal(10, clips.Select(c => c.Length + ":" + c.Take(4000).Sum(Math.Abs).ToString("0.000")).Distinct().Count());

        // What replies hold besides plain sentences: each either speaks or is refused in words, never anything worse.
        var m5 = new VoiceId(VoiceKind.Supertonic, SupertonicVoices.Package, "M5");
        foreach (var odd in new[] { "🙂🎉", "…", "—", "$12.50 on 3/4/2026, 45% off!", "Привет, как дела?", "日本語のテキスト", "a", "  ", "(*)", "<b>bold</b> & co" })
        {
            try
            {
                var clip = await voices.SynthesizeAsync(odd, m5, 1f);
                Console.WriteLine($"\"{odd}\": {clip.Duration.TotalSeconds:0.00} s");
                Assert.True(clip.SampleRate > 0 && clip.Samples.Length > 0);
            }
            catch (VoiceUnavailableException e)
            {
                Console.WriteLine($"\"{odd}\": refused: {e.Message}");
            }
        }
        Assert.InRange((await voices.SynthesizeAsync(Sentence, m5, 1f)).Duration.TotalSeconds, 2, 10); // still speaks after them

        using var ears = new WhisperRecognizer(settings);
        if (await ears.ModelPathAsync() is null) return;
        var fast = await voices.SynthesizeAsync(Sentence, new VoiceId(VoiceKind.Supertonic, SupertonicVoices.Package, "F3"), 2f);
        var heard = await ears.RecognizeAsync(Wav.Resample(fast.Samples, fast.SampleRate, VoiceActivity.SampleRate), "en");
        var text = Transcript.Clean([heard.Text]).ToLowerInvariant();
        // Whisper may mishear a word of a clear sentence (Kokoro's "rib bank"); a voice too fast loses half of them.
        var said = Sentence.ToLowerInvariant().TrimEnd('.').Split(' ');
        var got = text.Split([' ', '.', ',', '-'], StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        Assert.True(said.Count(got.Contains) >= 9, $"F3 at 2×: heard \"{heard.Text}\"");
        Assert.InRange(fast.Duration.TotalSeconds, 2.9, 4); // at 1.4, not 2.7 (1.7 s)
    }
}
