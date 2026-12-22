using DogAI.Core.Characters;
using DogAI.Core.Chat;
using DogAI.Core.Stories;
using DogAI.Core.Voice;

namespace DogAI.Tests;

public sealed partial class ChatServiceTests
{
    private (ReplyVoice Voice, ReadAloud Reader, VoiceFlowTests.FakeVoice Synth) NewReplyVoice(bool autoRead)
    {
        var synth = new VoiceFlowTests.FakeVoice();
        var settings = new VoiceFlowTests.MemorySettings(new DogAI.Core.Settings.AppSettings { ReadRepliesAloud = autoRead });
        var reader = new ReadAloud(synth, new VoiceFlowTests.FakeSpeakers(), settings);
        var voice = new ReplyVoice(_chat, reader, _store, _characters, _stories, settings);
        voice.LoadAsync().GetAwaiter().GetResult();
        return (voice, reader, synth);
    }

    [Fact]
    public async Task With_read_aloud_on_a_character_reply_is_read_in_the_characters_voice()
    {
        var (voice, reader, synth) = NewReplyVoice(autoRead: true);
        using var _ = voice;
        var rex = await _characters.SaveAsync(new Character { Name = "Rex", FirstMessage = "Woof.", Voice = "kokoro:pack/am_adam" });
        var chat = await _chat.StartCharacterChatAsync(rex.Id);
        _engine.Reply = _ => FakeEngine.Say("I fetched ", "the ball. It was ", "red.");

        await _chat.SendAsync(chat.Id, "What did you do?");
        await reader.IdleAsync();

        Assert.Equal("I fetched the ball. It was red.", string.Join(" ", synth.Said.Select(s => s.Text)));
        Assert.All(synth.Said, s => Assert.Equal(new VoiceId(VoiceKind.Kokoro, "pack", "am_adam"), s.Voice));
    }

    [Fact]
    public async Task With_read_aloud_off_nothing_is_read_until_asked_and_a_story_uses_its_narrator()
    {
        var (voice, reader, synth) = NewReplyVoice(autoRead: false);
        using var _ = voice;
        var conversation = await _store.CreateAsync(new Conversation { Mode = Story.Mode, Title = "Tale" });
        await _stories.SaveAsync(new Story { ConversationId = conversation.Id, NarratorVoice = "piper:vits-piper-en_GB-alba-medium" });
        _engine.Reply = _ => FakeEngine.Say("The door creaks open.");

        await _chat.SendAsync(conversation.Id, "Open the door");
        await reader.IdleAsync();
        Assert.Empty(synth.Said);

        var passage = (await ShownAsync(conversation.Id))[^1];
        await voice.ToggleAsync(passage);
        Assert.True(voice.IsReading(passage));
        await reader.IdleAsync();
        Assert.Equal(("The door creaks open.", new VoiceId(VoiceKind.Piper, "vits-piper-en_GB-alba-medium")), Assert.Single(synth.Said));
    }

    [Fact]
    public async Task Drafts_are_never_read_and_general_chats_use_the_default_voice()
    {
        var (voice, reader, synth) = NewReplyVoice(autoRead: true);
        using var _ = voice;
        var rex = await _characters.SaveAsync(new Character { Name = "Rex", FirstMessage = "Woof.", Voice = "windows:Rex voice" });
        var chat = await _chat.StartCharacterChatAsync(rex.Id);
        _engine.Reply = _ => FakeEngine.Say("A draft of my message.");
        await _chat.ImpersonateAsync(chat.Id);
        await reader.IdleAsync();
        Assert.Empty(synth.Said);

        Assert.Null(await voice.VoiceForAsync(await NewChatAsync(), null));
        Assert.Equal(new VoiceId(VoiceKind.Windows, "Rex voice"), await voice.VoiceForAsync(chat.Id, null));
    }

    [Fact]
    public async Task A_reply_read_as_it_is_written_is_the_saved_message_and_a_click_in_it_jumps()
    {
        var synth = new VoiceFlowTests.FakeVoice();
        var speakers = new VoiceFlowTests.FakeSpeakers { Hold = new TaskCompletionSource() };
        var settings = new VoiceFlowTests.MemorySettings(new DogAI.Core.Settings.AppSettings { ReadRepliesAloud = true });
        using var reader = new ReadAloud(synth, speakers, settings);
        using var voice = new ReplyVoice(_chat, reader, _store, _characters, _stories, settings);
        await voice.LoadAsync();
        const string text = "The first sentence is here. The second sentence is a good deal longer than the first one was, on purpose. The third.";
        _engine.Reply = _ => FakeEngine.Say(text);
        var id = await NewChatAsync();
        await _chat.SendAsync(id, "Go");

        var reply = (await ShownAsync(id))[^1];
        Assert.True(voice.IsReading(reply));
        var key = Assert.IsType<string>(voice.KeyOf(reply));
        Assert.True(await reader.JumpAsync(key, text, text.IndexOf("third", StringComparison.Ordinal)));
        speakers.Hold.SetResult();
        await reader.IdleAsync();
        Assert.Equal("The third.", synth.Said[^1].Text);
        Assert.Equal(["The third.".Length], speakers.Played);
        Assert.False(voice.IsReading(reply));
        Assert.False(await reader.JumpAsync(key, text, 0));
    }

    [Fact]
    public async Task A_continued_reply_is_read_from_where_it_was_continued()
    {
        var (voice, reader, synth) = NewReplyVoice(autoRead: true);
        using var _ = voice;
        var id = await NewChatAsync();
        _engine.Reply = _ => FakeEngine.Say("Once there was a dog. It");
        await _chat.SendAsync(id, "Go");
        await reader.IdleAsync();
        synth.Said.Clear();
        _engine.Reply = _ => FakeEngine.Say(" ran home. The end.");
        await _chat.ContinueAsync(id, (await ShownAsync(id))[^1].Id);
        await reader.IdleAsync();
        Assert.Equal("ran home. The end.", string.Join(" ", synth.Said.Select(s => s.Text)));
    }

    [Fact]
    public async Task In_an_adventure_what_you_typed_in_quotation_marks_is_read_first_in_your_voice_and_once()
    {
        var (voice, reader, synth) = NewReplyVoice(autoRead: true);
        using var _ = voice;
        await _characters.SavePersonaAsync(new Persona { Name = "Alex", Voice = "windows:Alex voice" });
        var conversation = await _store.CreateAsync(new Conversation { Mode = Story.Mode, Title = "Tale" });
        await _stories.SaveAsync(new Story { ConversationId = conversation.Id, Kind = StoryKind.Interactive, NarratorVoice = "windows:Teller" });
        _engine.Reply = _ => FakeEngine.Say("“Who’s there?” you call.\n\nNobody answers.");

        await _chat.ActAsync(conversation.Id, "I knock. \"Hello? Is this the inn?\" Then I wait.");
        await reader.IdleAsync();
        Assert.Equal([("\"Hello?", "Alex voice"), ("Is this the inn?\"", "Alex voice"), ("“Who’s there?”", "Alex voice"), ("you call.", "Teller"), ("Nobody answers.", "Teller")],
            synth.Said.Select(s => (s.Text, s.Voice.Model)));

        // Another version of the passage: what you said was read with the first.
        synth.Said.Clear();
        await _chat.RegeneratePassageAsync(conversation.Id, (await ShownAsync(conversation.Id))[^1].Id);
        await reader.IdleAsync();
        Assert.StartsWith("“Who", synth.Said[0].Text);

        // A written story has no player.
        await _stories.SaveAsync(new Story { ConversationId = conversation.Id, Kind = StoryKind.Authored, NarratorVoice = "windows:Teller" });
        Assert.Null(await voice.CastForAsync(conversation.Id));
    }

    [Fact]
    public async Task In_a_group_each_reply_is_read_in_its_speakers_voice_one_after_another()
    {
        var (voice, reader, synth) = NewReplyVoice(autoRead: true);
        using var _ = voice;
        var ann = await _characters.SaveAsync(new Character { Name = "Ann", FirstMessage = "Hi.", Voice = "windows:Ann voice" });
        var bo = await _characters.SaveAsync(new Character { Name = "Bo", FirstMessage = "Yo.", Voice = "windows:Bo voice" });
        var group = await _chat.StartGroupChatAsync([ann.Id, bo.Id]);
        var replies = new Queue<string>(["Ann speaks first.", "Bo answers next."]);
        _engine.Reply = _ => FakeEngine.Say(replies.Dequeue());

        await _chat.SpeakAsync(group.Id, ann.Id);
        await _chat.SpeakAsync(group.Id, bo.Id);
        await reader.IdleAsync();

        Assert.Equal([("Ann speaks first.", "Ann voice"), ("Bo answers next.", "Bo voice")], synth.Said.Select(s => (s.Text, s.Voice.Model)));
    }
}
