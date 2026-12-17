using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using DogAI.Core.Chat;
using DogAI.Core.Video;

namespace DogAI.Tests;

/// <summary>
/// M40 step 4: "Write it for me…" for an LTX-2.3 clip with sound. The form is the silent one with three fields before
/// the sentence (who speaks, the line, what is heard); DOG.ai adds the line and the sound after the sentence itself.
/// The forms for silent clips stay byte for byte.
/// </summary>
public sealed class VideoWriterSoundTests
{
    private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>The silent forms and schema as M41's build had them (hashed from that build's DogAI.Core.dll).</summary>
    [Fact]
    public void The_forms_for_silent_clips_are_byte_for_byte_those_of_before()
    {
        Assert.Equal("E41E9B775A3F01FA1F47E287ABF0AB03AB3CF567383EC14C49ADD6D69E5BB5CA", Sha(VideoWriter.WordsInstruction));
        Assert.Equal("8F5D27AEB837434632C2CE25FA3FA6FAE23B377E9C9BA50D3FE7BA325DCEC39F", Sha(VideoWriter.FrameInstruction));
        Assert.Equal("2F9E2C4E31007BE13B5100EC0E5DC306FEDB7AA441AE93F4D1C4CCF8E496D594", Sha(VideoWriter.Schema));
    }

    [Fact]
    public void The_sound_forms_are_the_silent_ones_with_three_fields_before_the_sentence()
    {
        Assert.Equal(["seen", "moves", "camera", "speaker", "line", "sound", "sentence"],
            JsonNode.Parse(VideoWriter.SoundSchema)!["required"]!.AsArray().Select(n => (string)n!));
        foreach (var (sound, silent) in new[] { (VideoWriter.SoundWordsInstruction, VideoWriter.WordsInstruction), (VideoWriter.SoundFrameInstruction, VideoWriter.FrameInstruction) })
        {
            Assert.Contains("five-second clip with sound", sound);
            var order = new[] { "- seen:", "- moves:", "- camera:", "- speaker:", "- line:", "- sound:", "- sentence:" }.Select(f => sound.IndexOf(f, StringComparison.Ordinal)).ToList();
            Assert.True(order.All(i => i >= 0) && order.SequenceEqual(order.Order()), string.Join(",", order));
            Assert.EndsWith(VideoWriter.SoundAfter + "Reply with the JSON object only.", sound);
            // Taking the fields and the closing line out gives the silent form back, but for "with sound".
            var back = sound.Replace(VideoWriter.SoundFields, "").Replace(VideoWriter.SoundAfter, "").Replace(" with sound", "");
            Assert.Equal(silent, back);
            // The silent rules hold in both, the sentence still says nothing of sound: DOG.ai adds it.
            Assert.Contains("No sound, no thoughts", sound);
            Assert.Contains(VideoWriter.AnimalRule, sound);
        }
        Assert.Contains("exactly the owner's words when they give them in quotation marks", VideoWriter.SoundFields);
        Assert.Contains("Never speech, singing or music the owner's words do not ask for.", VideoWriter.SoundFields);
    }

    private const string Answer =
        """{"seen":"A baker.","moves":"He lifts a tray.","camera":"Still.","sentence":"A baker in a white apron stands behind a wooden counter. He lifts a tray of loaves. The camera stays still.","speaker":"The baker says in a cheerful voice:","line":"'Fresh bread here!'","sound":"the tray clatters and the oven hums"}""";

    [Fact]
    public void The_line_and_the_sound_follow_the_sentence()
    {
        var draft = VideoWriter.CheckSound(Answer, "a baker says fresh bread is ready");
        Assert.Equal("A baker in a white apron stands behind a wooden counter. He lifts a tray of loaves. The camera stays still. The baker says in a cheerful voice: \"Fresh bread here!\" The tray clatters and the oven hums.", draft.Sentence);
        Assert.Equal("The baker says in a cheerful voice: \"Fresh bread here!\" The tray clatters and the oven hums.", draft.Heard);
    }

    [Fact]
    public void A_line_the_owner_gives_in_quotation_marks_is_used_exactly()
    {
        var draft = VideoWriter.CheckSound(Answer, "a baker behind the counter says “Fresh bread, just out of the oven!”");
        Assert.Contains("The baker says in a cheerful voice: \"Fresh bread, just out of the oven!\"", draft.Sentence);
        Assert.DoesNotContain("Fresh bread here", draft.Sentence);
        // With no speaker the owner's line is still said; the model's own line never is.
        var noSpeaker = Answer.Replace("The baker says in a cheerful voice:", "");
        Assert.Contains("Someone says: \"Fresh bread, just out of the oven!\"", VideoWriter.CheckSound(noSpeaker, "she says \"Fresh bread, just out of the oven!\"").Sentence);
        Assert.DoesNotContain("says", VideoWriter.CheckSound(noSpeaker, "a man playing a slow tune on a guitar").Sentence);
        // A line of the model's own gets a capital and a stop; the owner's line is left as typed, with a stop added.
        Assert.Contains("The baker says: \"Ready now.\" The tray", VideoWriter.CheckSound(Answer.Replace("'Fresh bread here!'", "ready now").Replace(" in a cheerful voice:", ""), "").Sentence);
        Assert.Contains("Someone says: \"fresh bread.\" The tray", VideoWriter.CheckSound(noSpeaker, "she says \"fresh bread\"").Sentence);
    }

    [Fact]
    public void Double_quotes_are_only_ever_round_the_line()
    {
        var answer = Answer.Replace("the tray clatters", "\\u201Cclatter\\u201D goes the tray");
        var draft = VideoWriter.CheckSound(answer, "");
        Assert.Equal(2, draft.Sentence.Count(c => c == '"'));
        Assert.DoesNotContain('“', draft.Sentence);
        // A speaker without "says" gets it; nothing spoken and nothing heard leaves the sentence alone.
        Assert.Contains("The baker says: \"Fresh bread here!\"", VideoWriter.CheckSound(Answer.Replace("says in a cheerful voice:", ""), "").Sentence);
        var quiet = Answer.Replace("\"line\":\"'Fresh bread here!'\"", "\"line\":\"\"").Replace("\"sound\":\"the tray clatters and the oven hums\"", "\"sound\":\"\"");
        Assert.Equal("A baker in a white apron stands behind a wooden counter. He lifts a tray of loaves. The camera stays still.", VideoWriter.CheckSound(quiet, "").Sentence);
        Assert.Equal("", VideoWriter.CheckSound(quiet, "").Heard);
    }

    [Fact]
    public async Task With_sound_the_model_gets_the_sound_form_and_schema_and_without_it_the_silent_ones()
    {
        var engine = new Fake(Answer);
        var writer = new VideoWriter(engine);
        await writer.FromWordsAsync("a baker", sound: true);
        Assert.Equal(VideoWriter.SoundWordsInstruction, engine.LastPrompt![0].Content);
        Assert.Equal(VideoWriter.SoundSchema, engine.LastSampler!.JsonSchema);
        Assert.False(engine.LastSampler.Thinking);
        await writer.FromWordsAsync("a baker", sound: false);
        Assert.Equal(VideoWriter.WordsInstruction, engine.LastPrompt![0].Content);
        Assert.Equal(VideoWriter.Schema, engine.LastSampler!.JsonSchema);
        var jpeg = TestJpegs.Make(1024, 704);
        await writer.FromFrameAsync(jpeg, null, sound: true);
        Assert.Equal(VideoWriter.SoundFrameInstruction, engine.LastPrompt![0].Content);
        Assert.Same(jpeg, engine.LastPrompt[1].Pictures![0].Jpeg);
        await writer.FromFrameAsync(jpeg, null, sound: false);
        Assert.Equal(VideoWriter.FrameInstruction, engine.LastPrompt![0].Content);
    }

    [Fact]
    public void The_page_gives_the_dialog_the_sound_switch_as_it_is_for_the_clip()
    {
        var root = LetteringTests.Repo;
        Assert.Contains("<VideoWriterBox Sound=\"@SoundOn\"", File.ReadAllText(Path.Combine(root, "src", "DogAI.UI", "Pages", "VideoMake.razor")));
        var box = File.ReadAllText(Path.Combine(root, "src", "DogAI.UI", "Components", "Video", "VideoWriterBox.razor"));
        Assert.Contains("Writer.FromWordsAsync(words, Sound, cts.Token)", box);
        Assert.Contains("Writer.FromFrameAsync(jpeg, words, Sound, cts.Token)", box);
    }

    private sealed class Fake(string answer) : IChatEngine
    {
        public bool IsReady => true;
        public bool SeesPictures => true;
        public string? ModelName => "fake";
        public int ContextLength => 8192;
        public SamplerPreset? LastSampler { get; private set; }
        public IReadOnlyList<PromptMessage>? LastPrompt { get; private set; }
        public Task<int> CountTokensAsync(string text, CancellationToken ct = default) => Task.FromResult(text.Length / 4);
        public Task<string> RenderPromptAsync(IReadOnlyList<PromptMessage> messages, CancellationToken ct = default) => Task.FromResult("");

        public IAsyncEnumerable<ChatDelta> StreamChatAsync(IReadOnlyList<PromptMessage> messages, SamplerPreset sampler, CancellationToken ct = default)
        {
            LastPrompt = messages;
            LastSampler = sampler;
            return One(ct);
        }

        public IAsyncEnumerable<ChatDelta> StreamCompletionAsync(string prompt, SamplerPreset sampler, CancellationToken ct = default) => One(ct);

        private async IAsyncEnumerable<ChatDelta> One([EnumeratorCancellation] CancellationToken ct)
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yield return new ChatDelta(answer, null, null);
        }
    }
}
