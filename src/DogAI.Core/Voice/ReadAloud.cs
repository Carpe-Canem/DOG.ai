using System.Threading.Channels;
using DogAI.Core.Settings;

namespace DogAI.Core.Voice;

/// <summary>
/// Reads text aloud, one piece at a time: the next piece is turned into sound while the current one plays, so there
/// are no gaps. Text can be given whole (<see cref="Speak"/>) or as it streams in (<see cref="Begin"/>,
/// <see cref="Feed"/>, <see cref="End"/>). Starting something new stops what was being read, unless it is queued
/// behind it (group members answering one after another).
/// </summary>
public sealed class ReadAloud(ISpeechSynthesizer synthesizer, IAudioOutput output, ISettingsStore settings) : IDisposable
{
    private readonly object _lock = new();
    private readonly List<Session> _sessions = [];

    /// <summary>What is being read now, as given by the caller ("msg:12"), or null when quiet.</summary>
    public string? Key { get { lock (_lock) return _sessions.FirstOrDefault()?.Key; } }

    public bool IsSpeaking => Key is not null;

    /// <summary>True while this key is being read or waits its turn.</summary>
    public bool Has(string key)
    {
        lock (_lock) return _sessions.Any(s => s.Key == key);
    }

    /// <summary>Why reading last stopped early, in plain words. Cleared when something new starts.</summary>
    public string? Problem { get; private set; }

    /// <summary>
    /// While a voice on the graphics card cannot be there and another voice reads in its place: why, and which voice
    /// reads (<see cref="ISpeechSynthesizer.StandIn"/>). Not a problem: reading goes on. Cleared when something new starts.
    /// </summary>
    public string? Notice { get; private set; }

    /// <summary>Raised when reading starts or stops, or a problem appears. May come from a background thread.</summary>
    public event Action? Changed;

    /// <summary>Reads a whole text (markdown) aloud.</summary>
    /// <param name="voice">Null means the default voice.</param>
    /// <param name="cast">Stories: characters whose spoken lines are read in their own voices.</param>
    public void Speak(string key, string markdown, VoiceId? voice, VoiceCast? cast = null)
    {
        var session = Start(key, Task.FromResult(voice), queue: false, Task.FromResult(cast));
        session.End(markdown);
    }

    /// <summary>Starts reading text that is still being written. The voice may still be being looked up.</summary>
    /// <param name="queue">Wait for what is being read to finish instead of stopping it.</param>
    /// <param name="cast">Stories: characters whose spoken lines are read in their own voices; may still be being looked up.</param>
    /// <param name="skip">Leave out this many spoken letters at the start (a continued reply: what was there before).</param>
    /// <param name="lead">Said first, in the cast's voices: what the player said before the passage.</param>
    public void Begin(string key, Task<VoiceId?> voice, bool queue = false, Task<VoiceCast?>? cast = null, int skip = 0,
        Task<IReadOnlyList<SpokenPiece>>? lead = null) => Start(key, voice, queue, cast, skip, lead);

    /// <summary>
    /// Goes on reading from the sentence clicked in what <paramref name="key"/> reads, back or ahead; it may still be being
    /// written. Something that waits its turn is read now, and what was before it is dropped. False when nothing changed:
    /// the reading is over, or nothing from there on is said.
    /// </summary>
    /// <param name="shown">The text as the page shows it.</param>
    /// <param name="at">The character of <paramref name="shown"/> right after the click.</param>
    public async Task<bool> JumpAsync(string key, string shown, int at)
    {
        if (Find(key) is not { } session) return false;
        VoiceCast? cast;
        try { cast = await session.Cast.ConfigureAwait(false); }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; } // the reading itself says what is wrong
        var spoken = SplitterFor(cast).Finish(session.Newest.Text).Select(WordsOf).ToList();
        if (ReadingPlace.Find(spoken, shown, at) is not { } skip) return false;

        List<Session> before;
        lock (_lock)
        {
            var mine = _sessions.IndexOf(session);
            if (mine < 0) return false;
            before = _sessions.Take(mine).ToList();
            _sessions.RemoveRange(0, mine);
        }
        foreach (var s in before) s.Cancel();
        var jumped = session.Jump(skip);
        if (before.Count > 0) Changed?.Invoke();
        return jumped;
    }

    private static ISpokenSplitter SplitterFor(VoiceCast? cast) => cast is { IsEmpty: false } ? new VoicedPieces(cast) : new SentencePieces();

    private static string WordsOf(SpokenPiece piece) => piece.Plain ? piece.Text : SpeechText.ForSpeech(piece.Text);

    /// <summary>The whole text so far of what <paramref name="key"/> is reading.</summary>
    public void Feed(string key, string textSoFar) => Find(key)?.Feed(textSoFar);

    /// <summary>The text is complete: read what is left, then stop.</summary>
    public void End(string key, string finalText) => Find(key)?.End(finalText);

    /// <summary>Stops reading at once, including anything queued.</summary>
    public void Stop()
    {
        List<Session> old;
        lock (_lock)
        {
            old = _sessions.ToList();
            _sessions.Clear();
        }
        if (old.Count == 0) return;
        foreach (var s in old) s.Cancel();
        Changed?.Invoke();
    }

    /// <summary>Waits until nothing is being read. For tests.</summary>
    public async Task IdleAsync()
    {
        while (true)
        {
            Task done;
            lock (_lock)
            {
                if (_sessions.Count == 0) return;
                done = _sessions[^1].Done;
            }
            await done.ConfigureAwait(false);
        }
    }

    private Session? Find(string key)
    {
        lock (_lock) return _sessions.LastOrDefault(s => s.Key == key);
    }

    private Session Start(string key, Task<VoiceId?> voice, bool queue, Task<VoiceCast?>? cast = null, int skip = 0,
        Task<IReadOnlyList<SpokenPiece>>? lead = null)
    {
        var session = new Session(key, cast ?? Task.FromResult<VoiceCast?>(null), skip);
        List<Session> old = [];
        lock (_lock)
        {
            if (!queue)
            {
                old = _sessions.ToList();
                _sessions.Clear();
            }
            session.After = _sessions.Count > 0 ? _sessions[^1].Done : Task.CompletedTask;
            _sessions.Add(session);
            // RunAsync yields before doing anything, so starting it under the lock is safe and Done is set before
            // anything else can queue behind this session.
            session.Done = RunAsync(session, voice, lead);
        }
        foreach (var s in old) s.Cancel();
        Problem = null;
        Notice = null;
        Changed?.Invoke();
        return session;
    }

    /// <summary>Warms the cast's card voices once the narrator's warm-up is over (whatever its outcome). Never throws.</summary>
    private async Task WarmAfterAsync(Task first, IReadOnlyList<VoiceId> voices, CancellationToken ct)
    {
        try { await first.ConfigureAwait(false); }
        catch (Exception e) when (e is not OutOfMemoryException) { }
        foreach (var voice in voices)
        {
            if (ct.IsCancellationRequested) return;
            try { await synthesizer.WarmUpAsync(voice, ct).ConfigureAwait(false); }
            catch (Exception e) when (e is not OutOfMemoryException) { }
        }
    }

    private async Task RunAsync(Session session, Task<VoiceId?> wanted, Task<IReadOnlyList<SpokenPiece>>? lead)
    {
        await Task.Yield(); // let the caller finish starting the session first
        var ct = session.Token;
        try
        {
            var current = await settings.LoadAsync(ct).ConfigureAwait(false);
            var speed = (float)Math.Clamp(current.VoiceSpeed, 0.5, 2);
            var narrator = await synthesizer.ResolveAsync(await wanted.ConfigureAwait(false), ct).ConfigureAwait(false)
                           ?? throw new VoiceUnavailableException("No voice is available on this PC.");
            // A voice on the graphics card starts its engine now, while the first sentence is still being written.
            var warming = synthesizer.WarmUpAsync(narrator, ct);
            var cast = await session.Cast.ConfigureAwait(false);
            // So do the characters' voices on the card (the owner's decision 12: a Chatterbox narrator and a cloned
            // character switch without a load), after the narrator's: the voice servers start one at a time, and
            // the first piece is nearly always the narrator's. A voice not on this PC starts nothing.
            if (cast is not null && cast.Voices.OfType<VoiceId>().Where(v => CardVoices.OnCard(v.Kind) && !v.Equals(narrator)).Distinct().ToList() is { Count: > 0 } others)
                _ = WarmAfterAsync(warming, others, ct);
            var voices = new Dictionary<int, VoiceId>();

            // A character's voice that is not on this PC any more reads in the narrator's voice, not the default one.
            async Task<VoiceId> VoiceOf(int? speaker)
            {
                if (speaker is not { } s || cast is null || s >= cast.Voices.Count || cast.Voices[s] is not { } own) return narrator;
                if (!voices.TryGetValue(s, out var found))
                {
                    var resolved = await synthesizer.ResolveAsync(own, ct).ConfigureAwait(false);
                    voices[s] = found = resolved is not null && resolved.Equals(own) ? own : narrator;
                }
                return found;
            }

            // Once through the text, from the place asked for; again from another place for every jump.
            while (true)
            {
                var (turn, skip, jumped) = session.NextTurn();
                try
                {
                    await ReadAsync(session, SplitterFor(cast), jumped ? null : lead, skip, narrator, VoiceOf, voices, speed, turn).ConfigureAwait(false);
                    if (session.TryFinish()) break;
                }
                catch (OperationCanceledException) when (turn.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception e) when (e is VoiceUnavailableException or IOException or InvalidOperationException)
        {
            Problem = e.Message;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A voice library failing in a way it does not describe: still say so rather than go quiet.
            Problem = "Reading aloud stopped because of an unexpected problem: " + e.Message;
        }
        finally
        {
            bool removed;
            lock (_lock) removed = _sessions.Remove(session);
            session.Dispose();
            if (removed || Problem is not null) Changed?.Invoke();
        }
    }

    /// <summary>
    /// Reads the session's text as it grows, leaving out the first <paramref name="skip"/> spoken letters. The whole text
    /// goes through the splitter whatever is left out: who says a line can depend on the paragraph before it.
    /// </summary>
    private async Task ReadAsync(Session session, ISpokenSplitter splitter, Task<IReadOnlyList<SpokenPiece>>? lead, int skip, VoiceId narrator,
        Func<int?, Task<VoiceId>> voiceOf, Dictionary<int, VoiceId> voices, float speed, CancellationToken ct)
    {
        var clips = Channel.CreateBounded<AudioClip>(2);
        var play = Task.Run(async () =>
        {
            try { await session.After.ConfigureAwait(false); }
            catch { /* the one before failed or stopped; this one still plays */ }
            await foreach (var clip in clips.Reader.ReadAllAsync(ct).ConfigureAwait(false))
                await output.PlayAsync(clip, ct).ConfigureAwait(false);
        }, ct);

        async Task SayAsync(SpokenPiece piece, bool isLead = false)
        {
            var words = WordsOf(piece);
            if (words.Length == 0) return;
            if (!isLead)
            {
                if (ReadingPlace.After(words, ref skip) is not { Length: > 0 } left) return;
                words = left;
            }
            var voice = await voiceOf(piece.Speaker).ConfigureAwait(false);
            AudioClip clip;
            try
            {
                clip = await synthesizer.SynthesizeAsync(words, voice, speed, ct).ConfigureAwait(false);
            }
            catch (VoiceUnavailableException) when (!voice.Equals(narrator))
            {
                voices[piece.Speaker!.Value] = narrator;
                clip = await synthesizer.SynthesizeAsync(words, narrator, speed, ct).ConfigureAwait(false);
            }
            if (CardVoices.OnCard(voice.Kind) && synthesizer.StandIn != Notice)
            {
                Notice = synthesizer.StandIn;
                Changed?.Invoke();
            }
            await clips.Writer.WriteAsync(clip, ct).ConfigureAwait(false);
        }

        try
        {
            if (lead is not null)
                foreach (var piece in await lead.WaitAsync(ct).ConfigureAwait(false)) await SayAsync(piece, isLead: true).ConfigureAwait(false);
            while (true)
            {
                // Only the newest text matters: it holds everything the older ones did.
                var (text, ended, more) = session.Newest;
                if (ended)
                {
                    foreach (var piece in splitter.Finish(text)) await SayAsync(piece).ConfigureAwait(false);
                    break;
                }
                foreach (var piece in splitter.Feed(text)) await SayAsync(piece).ConfigureAwait(false);
                await more.WaitAsync(ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The sound stops before the next turn starts, so the two never overlap.
            clips.Writer.TryComplete();
            try { await play.ConfigureAwait(false); }
            catch (Exception e) when (e is not OutOfMemoryException) { }
            throw;
        }
        finally
        {
            clips.Writer.TryComplete();
        }
        await play.ConfigureAwait(false);
    }

    public void Dispose() => Stop();

    private sealed class Session(string key, Task<VoiceCast?> cast, int skip) : IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly object _lock = new();
        private TaskCompletionSource _more = NewSignal();
        private CancellationTokenSource? _turn;
        private string _text = "";
        private int _skip = skip;
        private bool _ended, _jumped, _waiting, _finished;

        public string Key { get; } = key;
        public Task<VoiceCast?> Cast { get; } = cast;
        public Task Done { get; set; } = Task.CompletedTask;
        public Task After { get; set; } = Task.CompletedTask;
        public CancellationToken Token => _cts.Token;

        /// <summary>The whole text so far, whether that is all of it, and what completes when it grows or ends. How it is
        /// cut into pieces is decided once the voices are known.</summary>
        public (string Text, bool Ended, Task More) Newest { get { lock (_lock) return (_text, _ended, _more.Task); } }

        private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Feed(string textSoFar) => Take(textSoFar, ended: false);

        public void End(string finalText) => Take(finalText, ended: true);

        private void Take(string text, bool ended)
        {
            lock (_lock)
            {
                if (_ended) return;
                _text = text;
                _ended = ended;
                _more.TrySetResult();
                if (!ended) _more = NewSignal();
            }
        }

        /// <summary>The next time through the text: until when, and what to leave out at the start.</summary>
        public (CancellationToken Turn, int Skip, bool Jumped) NextTurn()
        {
            lock (_lock)
            {
                _turn = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                _waiting = false;
                return (_turn.Token, _skip, _jumped);
            }
        }

        /// <summary>Reads from another place. False when the reading is over.</summary>
        public bool Jump(int skip)
        {
            CancellationTokenSource? turn;
            lock (_lock)
            {
                if (_finished || _cts.IsCancellationRequested) return false;
                (_skip, _jumped, _waiting) = (skip, true, true);
                turn = _turn;
            }
            turn?.Cancel(); // not under the lock: what waits on the token may go on right here
            return true;
        }

        /// <summary>The text was read to its end: true unless a jump came meanwhile.</summary>
        public bool TryFinish()
        {
            lock (_lock) return !_waiting && (_finished = true);
        }

        public void Cancel()
        {
            try { _cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _finished = true;
                _cts.Dispose();
            }
        }
    }
}
