using System.Collections.Concurrent;
using DogAI.Core.Characters;
using DogAI.Core.Chat;
using DogAI.Core.Settings;
using DogAI.Core.Stories;

namespace DogAI.Core.Voice;

/// <summary>
/// Connects chats to <see cref="ReadAloud"/>: chooses the voice for a reply (the character's, a group member's,
/// the story's narrator, or the default) and, when "read replies aloud" is on, reads each new reply as it is written.
/// Only replies are read: never drafts ("Write mine", rewrites), story choices, or "thinking".
/// </summary>
public sealed class ReplyVoice : IDisposable
{
    private readonly ChatService _chat;
    private readonly ReadAloud _reader;
    private readonly IChatStore _chats;
    private readonly ICharacterStore _characters;
    private readonly IStoryStore _stories;
    private readonly ISettingsStore _settings;
    private ActiveReply? _following;
    private ActiveReply? _lastFinished;
    private string? _followingKey;

    /// <summary>Replies read as they were written, by the key they are read under. The reading outlasts the writing.</summary>
    private readonly ConcurrentDictionary<string, ActiveReply> _live = new();

    public ReplyVoice(ChatService chat, ReadAloud reader, IChatStore chats, ICharacterStore characters, IStoryStore stories, ISettingsStore settings)
    {
        _chat = chat;
        _reader = reader;
        _chats = chats;
        _characters = characters;
        _stories = stories;
        _settings = settings;
        _chat.Changed += OnChatChanged;
    }

    /// <summary>Read new replies aloud as they are written. Loaded from settings by <see cref="LoadAsync"/>.</summary>
    public bool AutoRead { get; private set; }

    /// <summary>Raised when <see cref="AutoRead"/> changes.</summary>
    public event Action? Changed;

    public async Task LoadAsync(CancellationToken ct = default) =>
        AutoRead = (await _settings.LoadAsync(ct).ConfigureAwait(false)).ReadRepliesAloud;

    public async Task SetAutoReadAsync(bool on)
    {
        AutoRead = on;
        var settings = await _settings.LoadAsync().ConfigureAwait(false);
        await _settings.SaveAsync(settings with { ReadRepliesAloud = on }).ConfigureAwait(false);
        if (!on && _followingKey is not null && _reader.Has(_followingKey)) _reader.Stop();
        Changed?.Invoke();
    }

    /// <summary>The key <see cref="ReadAloud"/> uses for a saved message.</summary>
    public static string KeyFor(long messageId) => "msg:" + messageId;

    /// <summary>
    /// The key this saved message is being read under, or null when it is not: by its Read aloud button, or since it was
    /// written, when replies are read aloud as they come.
    /// </summary>
    public string? KeyOf(ChatMessage message) =>
        _reader.Has(KeyFor(message.Id)) ? KeyFor(message.Id) : LiveKey(reply => reply.SavedId == message.Id);

    /// <summary>The key the reply being written is read under, or null.</summary>
    public string? KeyOf(ActiveReply reply) => LiveKey(r => ReferenceEquals(r, reply));

    private string? LiveKey(Func<ActiveReply, bool> which)
    {
        foreach (var (key, reply) in _live)
            if (which(reply) && _reader.Has(key)) return key;
        return null;
    }

    /// <summary>True while this saved message is being read, or waits its turn.</summary>
    public bool IsReading(ChatMessage message) => KeyOf(message) is not null;

    /// <summary>Reads one saved reply aloud, or stops if it is the one being read.</summary>
    public async Task ToggleAsync(ChatMessage message, CancellationToken ct = default)
    {
        if (IsReading(message))
        {
            _reader.Stop();
            return;
        }
        var voice = await VoiceForAsync(message.ConversationId, message.SpeakerId, ct).ConfigureAwait(false);
        var cast = await CastForAsync(message.ConversationId, ct).ConfigureAwait(false);
        _reader.Speak(KeyFor(message.Id), message.Content, voice, cast);
    }

    /// <summary>The voice for a reply in this conversation. Null means the default voice.</summary>
    /// <param name="speakerId">Group chats: the character who wrote the reply.</param>
    public async Task<VoiceId?> VoiceForAsync(long conversationId, long? speakerId, CancellationToken ct = default)
    {
        var conversation = await _chats.GetAsync(conversationId, ct).ConfigureAwait(false);
        if (conversation is null) return null;
        if (conversation.Mode == Story.Mode)
            return VoiceId.Parse((await _stories.GetAsync(conversationId, ct).ConfigureAwait(false))?.NarratorVoice);
        var characterId = speakerId ?? conversation.CharacterId;
        if (characterId is null) return null;
        return VoiceId.Parse((await _characters.GetAsync(characterId.Value, ct).ConfigureAwait(false))?.Voice);
    }

    /// <summary>
    /// Stories: the character cards in the story, so their spoken lines are read in their own voices, and in an
    /// adventure the player's (<see cref="StoryPrompt.VoicesFor"/>). Null when the conversation is not a story or nobody in
    /// it has a voice of their own, so the narrator reads everything.
    /// </summary>
    public async Task<VoiceCast?> CastForAsync(long conversationId, CancellationToken ct = default)
    {
        var conversation = await _chats.GetAsync(conversationId, ct).ConfigureAwait(false);
        if (conversation?.Mode != Story.Mode) return null;
        var story = await _stories.GetAsync(conversationId, ct).ConfigureAwait(false);
        if (story is null) return null;
        var cast = new List<StoryCastMember>();
        foreach (var link in story.Characters.DistinctBy(l => l.CharacterId))
            if (await _characters.GetAsync(link.CharacterId, ct).ConfigureAwait(false) is { } character) cast.Add(new StoryCastMember(character, link.Main));
        // The same people, in the same order, as the story page colours.
        return StoryPrompt.VoicesFor(story, cast, story.Kind == StoryKind.Interactive ? await _characters.PersonaForAsync(null, ct).ConfigureAwait(false) : null);
    }

    /// <summary>
    /// What the player said before this passage, read in their own voice while the passage is being written. Nothing for
    /// another version of a passage (it was read with the first), a continued one, or a player without a voice.
    /// </summary>
    private async Task<IReadOnlyList<SpokenPiece>> SaidByPlayerAsync(ActiveReply reply, Task<VoiceCast?> voices)
    {
        try
        {
            if (reply.ContinuingId is not null || reply.ParentId is not { } turn || await voices.ConfigureAwait(false) is not { You: not null } cast) return [];
            var messages = await _chats.GetMessagesAsync(reply.ConversationId).ConfigureAwait(false);
            if (messages.Any(m => m.ParentId == turn && m.Id != reply.SavedId)) return [];
            return messages.FirstOrDefault(m => m.Id == turn && m.Role == ChatRole.User) is { } typed ? cast.LinesOf(typed.Content) : [];
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return []; // the passage is what matters; it is read without them
        }
    }

    private void OnChatChanged()
    {
        var active = _chat.Active;
        // The reply being followed has finished (or another took its place): read the rest of it.
        if (_following is not null && !ReferenceEquals(active, _following))
        {
            if (_followingKey is not null) _reader.End(_followingKey, _following.Content);
            _lastFinished = _following;
            _following = null;
            _followingKey = null;
        }
        if (active is not { Kind: ReplyKind.Reply }) return;

        if (_following is null)
        {
            _following = active;
            if (!AutoRead)
            {
                // A new reply makes whatever was being read out of date.
                _reader.Stop();
                return;
            }
            // Group members answering one after another wait their turn instead of talking over each other.
            var queue = active.SpeakerId is not null && _lastFinished is { } last && last.ConversationId == active.ConversationId;
            _followingKey = "live:" + Guid.NewGuid().ToString("N");
            foreach (var (key, _) in _live)
                if (!_reader.Has(key)) _live.TryRemove(key, out ActiveReply? _);
            _live[_followingKey] = active;
            var cast = CastForAsync(active.ConversationId);
            _reader.Begin(_followingKey, VoiceForAsync(active.ConversationId, active.SpeakerId), queue, cast, SaidBefore(active), SaidByPlayerAsync(active, cast));
        }
        if (_followingKey is not null) _reader.Feed(_followingKey, active.Content);
    }

    /// <summary>
    /// A continued reply is read from where the continuation started: the spoken letters of the text before it, which are
    /// left out. The whole text is given to the reader, so a click can still go back to its beginning.
    /// </summary>
    private static int SaidBefore(ActiveReply reply) =>
        reply.StartLength == 0 ? 0 : ReadingPlace.Letters(SpeechText.ForSpeech(reply.Content[..Math.Min(reply.StartLength, reply.Content.Length)]));

    public void Dispose() => _chat.Changed -= OnChatChanged;
}
