using System.Globalization;
using DogAI.Core.Images;

namespace DogAI.Core.Video;

/// <summary>Which seed the clips of a queue are made from (M29, the owner's decision 2026-11-22).</summary>
public enum QueueSeeds
{
    /// <summary>A new seed for each clip (the default): each clip of an entry is another clip.</summary>
    NewEach,

    /// <summary>
    /// The same seed for every clip: the seed row's (a typed number or Keep), else one chosen when the queue starts and
    /// shown. Each entry is then made once (<see cref="QueueEntry.Times"/> is held at 1): the same sentence, frame and seed
    /// make the same clip, so the use of it is to compare different sentences or frames.
    /// </summary>
    Same,
}

/// <summary>Where a queue is: nothing running (never started, or every clip made), running, or paused.</summary>
public enum QueueState { Idle, Running, Paused }

/// <summary>How one clip of a queue ended.</summary>
public enum QueueClipEnd
{
    /// <summary>Made and put into the strip; not kept (the tick was off, or keeping it failed: <see cref="QueueOutcome.Why"/>).</summary>
    Made,

    /// <summary>Made and kept in Kept videos.</summary>
    Kept,

    /// <summary>Refused or failed (<see cref="QueueOutcome.Why"/> says why, in the coordinator's or engine's words); the queue went on.</summary>
    Skipped,
}

/// <summary>One finished clip of an entry.</summary>
/// <param name="Try">The try it became on the Create tab (<see cref="VideoTry.Number"/>), when it was made.</param>
/// <param name="KeptId">The kept row, when it was kept.</param>
/// <param name="Why">Why it was skipped, or why it could not be kept.</param>
public sealed record QueueOutcome(QueueClipEnd End, int? Try = null, long? KeptId = null, string? Why = null);

/// <summary>
/// One line of the queue: what the Create tab showed when Add to queue was pressed, and how many clips of it to make.
/// Memory only, like the sentence and the frame on the Create tab.
/// </summary>
/// <param name="Id">Counts up from 1 while DOG.ai is open, so entries can be told apart after a reorder.</param>
/// <param name="Shape">The shape used: the first frame's when there is one.</param>
/// <param name="Times">How many clips of it (1 to <see cref="VideoQueue.MaxTimes"/>; never fewer than are done).</param>
/// <param name="Done">Its clips that are finished, in the order they finished.</param>
/// <param name="Model">The video model its clips are made with (M37 step 4): the one chosen when it was added.</param>
/// <param name="Loras">
/// The LoRA files its clips are made with, as the Create tab would have sent them when it was added (each by its path
/// inside the video LoRA folder); null for none. A file that is gone by the time its clip is made stops that clip
/// with the reason, and the queue goes on.
/// </param>
/// <param name="Seconds">How long each of its videos is (M41). One made in pieces is one clip of the queue.</param>
/// <param name="Sound">
/// Its clips are made with sound (M40 step 3): the Sound switch as it was when the entry was added, for a model and
/// checkpoint that make sound (<see cref="VideoSound.On"/>); false otherwise.
/// </param>
public sealed record QueueEntry(
    int Id,
    string Sentence,
    VideoFrame? Frame,
    VideoQuality Quality,
    PictureShape Shape,
    bool Faster,
    int Times,
    IReadOnlyList<QueueOutcome> Done,
    VideoModelKind Model = VideoModelKind.Wan22Ti2v5B,
    IReadOnlyList<VideoLora>? Loras = null,
    string? Checkpoint = null,
    int Seconds = VideoLengths.Default,
    bool Sound = false)
{
    /// <summary>
    /// The request for one of its clips (-1: a new seed), put together as Draw's is (<see cref="VideoRequests.For"/>);
    /// the first piece's, for a length made in pieces. A first frame that carries the last second of a clip with sound
    /// goes on from that second (M40 step 3).
    /// </summary>
    public VideoRequest Request(long seed = -1) =>
        VideoRequests.For(Model, Sentence, Quality, Shape, seed, Frame?.Bytes, Faster, Loras, Checkpoint, Seconds, Sound, Sound ? Frame?.LeadFor(Model, Checkpoint) : null);

    /// <summary>How many pieces each of its videos is made in (1: in one go).</summary>
    public int Pieces => Request().Lead is not null ? 1 : VideoLengths.Of(Model, Seconds).Pieces;

    /// <summary>How many of its clips are still to be made.</summary>
    public int Left => Math.Max(0, Times - Done.Count);
}

/// <summary>
/// The Video section's queue (M29): several clips asked for at once and made one after another while the owner does
/// something else. Memory only, like <see cref="VideoSession"/>: a singleton with no store, so no entry, sentence or
/// first frame is ever written; a queue is gone when DOG.ai closes or locks. A clip reaches the disk only by Keep (by
/// hand, or by <see cref="KeepEvery"/>).
/// <para>
/// Every clip goes the one path a single clip goes (<see cref="VideoSession.MakeAsync"/> → <see cref="IVideoEngine"/>,
/// the card coordinator in the app), one card turn each, and lands in the Create tab's strip like a clip made by Draw.
/// A clip that is refused or fails is marked (<see cref="QueueClipEnd.Skipped"/>) and the queue goes on; Cancel and
/// leaving the Video page pause it (<see cref="Pause"/>), and <see cref="RunAsync"/> again goes on from where it paused.
/// </para>
/// </summary>
public sealed class VideoQueue
{
    /// <summary>The most clips a queue holds, every entry's times together (default 1 of M29).</summary>
    public const int MaxClips = 20;

    /// <summary>The most clips of one entry.</summary>
    public const int MaxTimes = 10;

    // The run changes the entries from its own thread while the page draws them: the list is changed only under _gate
    // and readers get one that never changes (Entries), as VideoSession hands out its tries.
    private readonly object _gate = new();
    private volatile IReadOnlyList<QueueEntry> _entries = [];
    private int _number;
    private CancellationTokenSource? _cts;
    private volatile bool _running;

    /// <summary>Raised when an entry, the state or the clip in progress changes. May come from a background thread.</summary>
    public event Action? Changed;

    /// <summary>The entries in the order they are made, as they are now: a list of its own that later changes do not touch.</summary>
    public IReadOnlyList<QueueEntry> Entries => _entries;

    public QueueState State { get; private set; } = QueueState.Idle;

    /// <summary>
    /// True from the moment the queue starts until it pauses or ends, the gaps between clips and keeping included.
    /// While it is true the idle lock waits (<see cref="DogAI.Core.Privacy.IdleLock.Due"/>, the owner's decision 3).
    /// </summary>
    public bool IsRunning => _running;

    /// <summary>Which seed the clips are made from. Changed only while the queue is not running.</summary>
    public QueueSeeds Seeds { get; private set; } = QueueSeeds.NewEach;

    /// <summary>
    /// With <see cref="QueueSeeds.Same"/>: the seed every clip is made from: the one given (the seed row's), else the
    /// one chosen when the queue started; null until then. Kept across a pause; let go by Clear and a change of seeds.
    /// </summary>
    public long? Seed { get; private set; }

    /// <summary>"Keep every finished clip" (the owner's decision 2: on by default). Read as each clip finishes.</summary>
    public bool KeepEvery { get; set; } = true;

    /// <summary>"Stop after this clip": the clip being made finishes, then the queue pauses.</summary>
    public bool StopAfter { get; private set; }

    /// <summary>The entry whose clip is being made, and which of its clips (from 1); null between clips and while not running.</summary>
    public (int Entry, int Clip)? Current { get; private set; }

    /// <summary>Why the queue last paused when it was not asked to, in words (another clip was being made), else null.</summary>
    public string? Note { get; private set; }

    /// <summary>Every clip of the queue: done, being made and to come.</summary>
    public int Count => _entries.Sum(e => Math.Max(e.Times, e.Done.Count));

    /// <summary>How many clips are finished (made, kept or skipped).</summary>
    public int DoneCount => _entries.Sum(e => e.Done.Count);

    /// <summary>How many clips are still to be made (the one being made included).</summary>
    public int LeftCount => _entries.Sum(e => e.Left);

    /// <summary>How many more clips there is room for.</summary>
    public int Room => Math.Max(0, MaxClips - Count);

    /// <summary>
    /// Adds what the Create tab shows now as one entry, or says why it cannot: the request's own problems (an empty
    /// sentence), or no room. <paramref name="times"/> is held between 1 and <see cref="MaxTimes"/>, and at 1 with the
    /// same seed for every clip. With a first frame the shape is the frame's.
    /// </summary>
    /// <param name="model">The video model chosen (M37 step 4); a model with one level takes neither the quality nor Faster.</param>
    /// <param name="loras">The LoRA files the Create tab would send now, or null.</param>
    /// <param name="seconds">The length chosen (M41), held to one the model offers.</param>
    public (QueueEntry? Entry, string? Problem) Add(string sentence, VideoFrame? frame, VideoQuality quality, PictureShape shape, bool faster, int times = 1,
        VideoModelKind model = VideoModelKind.Wan22Ti2v5B, IReadOnlyList<VideoLora>? loras = null, string? checkpoint = null, int seconds = VideoLengths.Default,
        bool sound = false)
    {
        times = Seeds == QueueSeeds.Same ? 1 : Math.Clamp(times, 1, MaxTimes);
        var entry = new QueueEntry(0, (sentence ?? "").Trim(), frame, quality, frame?.Shape ?? shape, faster, times, [], model, loras is { Count: > 0 } ? [.. loras] : null,
            VideoKinds.Of(model) is { FromCheckpoint: true } && checkpoint is not null ? ImageModelCatalog.Normalise(checkpoint) : null,
            VideoLengths.Held(model, seconds), sound && VideoSound.Shown(model));
        // A clip that goes on from another's last second is at most seven seconds (M40): its entry says the length it gets.
        if (entry.Request() is { Lead: not null } going) entry = entry with { Seconds = VideoLengths.Nearest(model, going.Frames).Seconds };
        if (entry.Request().Problems() is { Count: > 0 } problems) return (null, string.Join(" ", problems));
        lock (_gate)
        {
            if (times > Room) return (null, QueueWords.NoRoom(Room, DoneCount > 0));
            entry = entry with { Id = ++_number };
            _entries = [.. _entries, entry];
        }
        Changed?.Invoke();
        return (entry, null);
    }

    /// <summary>
    /// Changes how many clips of an entry are made, or says why it cannot: held at 1 with the same seed, never below
    /// the clips already done (the one being made included) or 1, never above <see cref="MaxTimes"/>, and only as far as there is room.
    /// </summary>
    public string? SetTimes(int id, int times)
    {
        lock (_gate)
        {
            var index = IndexOf(id);
            if (index < 0) return null;
            var entry = _entries[index];
            // The clip being made counts as done: it is recorded when it ends (M29 step 5's review).
            var least = Math.Max(1, entry.Done.Count + (Current?.Entry == id ? 1 : 0));
            if (Seeds == QueueSeeds.Same && times > least) return QueueWords.SameSeedOnce;
            times = Math.Clamp(times, least, Math.Max(least, MaxTimes));
            if (times == entry.Times) return null;
            var has = Math.Max(entry.Times, entry.Done.Count);
            var room = MaxClips - (Count - has);
            if (times > room) return QueueWords.NoRoom(Math.Max(0, room - has), DoneCount > 0);
            Replace(index, entry with { Times = times });
        }
        Changed?.Invoke();
        return null;
    }

    /// <summary>Takes an entry out. Refused (false) for the entry whose clip is being made: cancel the clip first.</summary>
    public bool Remove(int id)
    {
        lock (_gate)
        {
            if (Current?.Entry == id) return false;
            var index = IndexOf(id);
            if (index < 0) return false;
            _entries = [.. _entries.Where(e => e.Id != id)];
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Moves an entry one place up (-1) or down (+1). The order is the order clips are made in, also while running.</summary>
    public bool Move(int id, int by)
    {
        lock (_gate)
        {
            var index = IndexOf(id);
            var to = index + Math.Sign(by);
            if (index < 0 || by == 0 || to < 0 || to >= _entries.Count) return false;
            var list = _entries.ToList();
            (list[index], list[to]) = (list[to], list[index]);
            _entries = list;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Lets every entry go. Refused (false) while the queue runs: cancel or let it pause first.</summary>
    public bool Clear()
    {
        lock (_gate)
        {
            if (_running) return false;
            _entries = [];
            State = QueueState.Idle;
            (Seed, StopAfter, Current, Note) = (null, false, null, null);
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Chooses the seeds, or says why not (while running). <paramref name="seed"/> is the seed row's, for the same seed
    /// (null: one is chosen when the queue starts). The same seed holds every entry at 1 clip (or the clips it has done):
    /// switching back to new seeds does not bring the old times back, so a queue can never pass <see cref="MaxClips"/> that way.
    /// </summary>
    public string? SetSeeds(QueueSeeds seeds, long? seed = null)
    {
        lock (_gate)
        {
            if (_running) return QueueWords.WhileRunning;
            if (seed is < 0 or > SeedChoice.Highest) return SeedChoice.ProblemText;
            Seeds = seeds;
            Seed = seeds == QueueSeeds.Same ? seed : null;
            if (seeds == QueueSeeds.Same)
                _entries = [.. _entries.Select(e => e with { Times = Math.Max(1, e.Done.Count) })];
        }
        Changed?.Invoke();
        return null;
    }

    /// <summary>"Stop after this clip" (true), or go on after all (false).</summary>
    public void StopAfterThisClip(bool stop = true)
    {
        if (StopAfter == stop) return;
        StopAfter = stop;
        Changed?.Invoke();
    }

    /// <summary>
    /// Cancel the clip, and leaving the Video page (the owner's decision 1): the clip being made stops at once, as a
    /// clip is stopped today, and the queue pauses. That clip is not marked: it is made again when the queue goes on.
    /// </summary>
    public void Pause()
    {
        // The run's finally may dispose the source between reading it and cancelling it (the page left just as the
        // last clip ended): then there is nothing left to pause (M29 step 5's review).
        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>
    /// Makes the queue's clips one after another, from where it paused, until every clip is done (it ends Idle), or it
    /// pauses (Cancel, leaving the page, Stop after this clip, a clip being made by Draw). Returns the state it ended in.
    /// </summary>
    /// <param name="estimate">What a clip is expected to take, as the page says it for Draw (it knows the card and the RAM).</param>
    /// <param name="keep">
    /// Keeps a finished clip and returns the kept row's id (the page makes its still first; <see cref="KeepWith"/>
    /// without one). Asked only while <see cref="KeepEvery"/> is on, and awaited before the next clip starts: the strip
    /// holds only <see cref="VideoSession.Max"/> clips. A keep that fails leaves the clip made, says why, and the queue goes on.
    /// </param>
    /// <param name="lastFrame">Reads a finished piece's last frame, for entries whose length is made in pieces (<see cref="VideoPieces.LastFrame"/>, M41).</param>
    /// <exception cref="InvalidOperationException">It is already running, nothing is left to make, or a clip is being made.</exception>
    public Task<QueueState> RunAsync(VideoSession session, IVideoEngine engine, VideoModel model, Func<VideoRequest, VideoEstimate> estimate,
        Func<VideoTry, Task<long>>? keep, CancellationToken ct = default, Func<VideoResult, Task<byte[]?>>? lastFrame = null) => RunAsync(session, engine, _ => model, estimate, keep, ct, lastFrame);

    /// <summary>The same for a queue whose entries may be of different video models (M37 step 4): <paramref name="modelFor"/> gives each clip's own model files.</summary>
    public async Task<QueueState> RunAsync(VideoSession session, IVideoEngine engine, Func<VideoRequest, VideoModel> modelFor, Func<VideoRequest, VideoEstimate> estimate,
        Func<VideoTry, Task<long>>? keep, CancellationToken ct = default, Func<VideoResult, Task<byte[]?>>? lastFrame = null)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_running) throw new InvalidOperationException(QueueWords.WhileRunning);
            if (LeftCount == 0) throw new InvalidOperationException(QueueWords.NothingLeft);
            if (session.IsMaking) throw new InvalidOperationException(QueueWords.WhileDrawing);
            cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _cts = cts;
            _running = true;
            State = QueueState.Running;
            (StopAfter, Current, Note) = (false, null, null);
            if (Seeds == QueueSeeds.Same) Seed ??= Random.Shared.NextInt64(0, SeedChoice.Highest + 1);
        }
        var ended = QueueState.Paused;
        try
        {
            Changed?.Invoke();
            while (true)
            {
                if (cts.IsCancellationRequested || StopAfter) break;
                QueueEntry? next;
                lock (_gate)
                {
                    // Picked and marked as being made in one step, so Remove cannot take it out in between.
                    next = Next();
                    if (next is not null && !session.IsMaking) Current = (next.Id, next.Done.Count + 1);
                }
                if (next is null)
                {
                    ended = QueueState.Idle;
                    break;
                }
                // Draw pressed between two clips: the queue waits for it rather than mark every clip refused.
                if (Current is null)
                {
                    Note = QueueWords.PausedForDraw;
                    break;
                }
                Changed?.Invoke();
                var request = next.Request(Seeds == QueueSeeds.Same && Seed is { } seed ? seed : -1);
                QueueOutcome outcome;
                try
                {
                    var made = await session.MakeAsync(engine, modelFor(request), request, estimate(request), cts.Token, new VideoPieces(next.Pieces, lastFrame)).ConfigureAwait(false);
                    outcome = new QueueOutcome(QueueClipEnd.Made, made.Number);
                    if (KeepEvery && keep is not null)
                    {
                        try
                        {
                            outcome = outcome with { End = QueueClipEnd.Kept, KeptId = await keep(made).ConfigureAwait(false) };
                        }
                        catch (Exception e)
                        {
                            // Whatever keeping did (a store error, a cancel as the page closed), the clip was made: it is
                            // recorded, so the queue never makes it again. A pause asked for meanwhile is seen at the top.
                            outcome = outcome with { Why = QueueWords.NotKept(e.Message) };
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // Paused: the clip is made again when the queue goes on.
                    break;
                }
                catch (Exception e) when (IsClipProblem(e))
                {
                    // A video in pieces that failed part way leaves what was finished in the strip (M41): said with the reason.
                    outcome = session.Unfinished is { } part
                        ? new QueueOutcome(QueueClipEnd.Skipped, part.Number, Why: e.Message + " " + VideoPanels.FinishedNote(part))
                        : new QueueOutcome(QueueClipEnd.Skipped, Why: e.Message);
                }
                Record(next.Id, outcome);
            }
        }
        finally
        {
            // Never left running: a flag left set would hold the idle lock off until DOG.ai closes.
            lock (_gate)
            {
                // Stop after this clip, or a cancel while the last clip was kept, with nothing left: the queue is done,
                // not paused (M29 step 5's review: the page said "Start queue goes on with clip 2 of 1").
                if (ended == QueueState.Paused && LeftCount == 0) ended = QueueState.Idle;
                _running = false;
                State = ended;
                Current = null;
                StopAfter = false;
                Interlocked.CompareExchange(ref _cts, null, cts);
            }
            cts.Dispose();
            Changed?.Invoke();
        }
        return ended;
    }

    /// <summary>A keep that adds the clip's row as it is (no still) and marks the try kept: the page wraps its own (it makes the still first).</summary>
    public static Func<VideoTry, Task<long>> KeepWith(IClipStore store, VideoSession session) => async made =>
    {
        var row = await store.AddAsync(made.ToKeep()).ConfigureAwait(false);
        session.Kept(made, row.Id);
        return row.Id;
    };

    /// <summary>
    /// What the clips still to be made are expected to take together: the first cold, the rest warm (one clip after
    /// another keeps Windows' copy of the model's files), unless <paramref name="firstWarm"/> (a clip was just made).
    /// A clip of another video model than the one before it is cold again (M37 step 4: it reads other files).
    /// The clip being made is not counted: its own bar says how far it is.
    /// </summary>
    /// <param name="estimate">One clip's estimate given warm or not; <see cref="VideoEstimate.For"/> by default. The page passes its own (from the disk, M24).</param>
    public VideoEstimate EstimateLeft(bool firstWarm = false, Func<VideoRequest, bool, VideoEstimate>? estimate = null)
    {
        estimate ??= (request, warm) => VideoEstimate.For(request, warm);
        var (start, drawing, decoding, encoding) = (0.0, 0.0, 0.0, 0.0);
        var warm = firstWarm;
        VideoModelKind? before = null;
        var current = Current;
        foreach (var entry in _entries)
        {
            var left = entry.Left - (current?.Entry == entry.Id ? 1 : 0);
            if (left <= 0) continue;
            var request = entry.Request();
            for (var i = 0; i < left; i++)
            {
                var one = estimate(request, before is null ? warm : before == request.Kind).InPieces(request, entry.Pieces);
                (start, drawing, decoding, encoding) = (start + one.Start, drawing + one.Drawing, decoding + one.Decoding, encoding + one.Encoding);
                before = request.Kind;
            }
        }
        return new VideoEstimate(start, drawing, decoding, encoding);
    }

    /// <summary>"Clip 3 of 12" while a clip is being made, else null.</summary>
    public string? Line() => Current is null ? null : QueueWords.ClipOf(DoneCount + 1, Count);

    /// <summary>"Queue: clip 3 of 12" while a clip is being made (the status bar, Kept videos), else null.</summary>
    public string? StatusLine() => Current is null ? null : QueueWords.StatusLine(DoneCount + 1, Count);

    /// <summary>How many clips ended each way, every entry together.</summary>
    public (int Made, int Kept, int Skipped) Ends()
    {
        var done = _entries.SelectMany(e => e.Done).ToList();
        return (done.Count(d => d.End != QueueClipEnd.Skipped), done.Count(d => d.End == QueueClipEnd.Kept), done.Count(d => d.End == QueueClipEnd.Skipped));
    }

    private static bool IsClipProblem(Exception e) =>
        e is VideoEngineException or InvalidOperationException or IOException or UnauthorizedAccessException;

    /// <summary>The first entry, in the order shown, with a clip still to make.</summary>
    private QueueEntry? Next() => _entries.FirstOrDefault(e => e.Left > 0);

    private void Record(int id, QueueOutcome outcome)
    {
        lock (_gate)
        {
            Current = null;
            // An entry is never removed while its clip is made, so it is here.
            var index = IndexOf(id);
            if (index >= 0) Replace(index, _entries[index] with { Done = [.. _entries[index].Done, outcome] });
        }
        Changed?.Invoke();
    }

    private int IndexOf(int id)
    {
        var list = _entries;
        for (var i = 0; i < list.Count; i++) if (list[i].Id == id) return i;
        return -1;
    }

    private void Replace(int index, QueueEntry entry)
    {
        var list = _entries.ToList();
        list[index] = entry;
        _entries = list;
    }
}

/// <summary>The queue's words for the screen (American spelling, as every text shown on screen since 2026-11-22).</summary>
public static class QueueWords
{
    /// <summary>"Clip 3 of 12", on the Create tab while a queue runs.</summary>
    public static string ClipOf(int number, int count) =>
        $"Clip {number.ToString(CultureInfo.InvariantCulture)} of {count.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>"Queue: clip 3 of 12", in the status bar and on Kept videos (default 4 of M29).</summary>
    public static string StatusLine(int number, int count) => "Queue: " + ClipOf(number, count).ToLowerInvariant();

    /// <param name="finished">Some of the queue's clips are finished: they still count until Clear queue or Remove takes them out.</param>
    public static string NoRoom(int room, bool finished = false) => (room <= 0
        ? $"The queue is full. It holds at most {VideoQueue.MaxClips} clips."
        : $"The queue holds at most {VideoQueue.MaxClips} clips. There’s room for {room} more.")
        + (finished ? " Finished clips count until you clear the queue or remove their entries." : "");

    public const string SameSeedOnce =
        "With the same seed for every clip, each entry is made once, because the same sentence, frame and seed make the same clip.";

    public const string WhileRunning = "The queue is running. **Cancel clip** or let it stop first.";

    public const string NothingLeft = "Nothing in the queue is left to make.";

    public const string WhileDrawing = "A clip is being made. Start the queue when it’s done.";

    public const string PausedForDraw = "The queue paused because a clip was being made. Start it again when that clip is done.";

    public static string NotKept(string why) => "The clip was made but couldn’t be saved: " + why;

    /// <summary>Said beside Start queue while the data lock is on (M29's decision 3; the owner's own words, M31 decision 1).</summary>
    public const string LockNote =
        "While the queue is running, DOG.ai will not lock itself. If manually locked, the queue is lost (saved clips are safe).";

    /// <summary>Beside "Keep every finished clip" while it is off (a warning: clips are lost).</summary>
    public static string StripOnly =>
        $"With this off, only the last {VideoSession.Max.ToString(CultureInfo.InvariantCulture)} clips stay in the strip. Older ones go without being saved.";

    /// <summary>The line under the seed choice with the same seed for every clip.</summary>
    public static string SameSeedLine(long? seed) => seed is { } s
        ? $"Every clip is made from seed {s.ToString(CultureInfo.InvariantCulture)}."
        : "DOG.ai picks one seed when the queue starts. Set one under **Seed** to use yours.";

    public const string NewSeedLine = "Each clip gets a seed of its own, so each clip of an entry is another clip.";

    /// <summary>The whole queue's time: "3 clips left · about 7 minutes", or that nothing is left.</summary>
    public static string Left(int clips, VideoEstimate estimate) => clips <= 0 ? NothingLeft
        : $"{clips.ToString(CultureInfo.InvariantCulture)} {(clips == 1 ? "clip" : "clips")} left · {estimate.Words()}";

    /// <summary>The queue's closed summary: what it holds, or how far it is.</summary>
    public static string Summary(int count, int done) =>
        done == 0 ? $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? "clip" : "clips")}"
        : $"{done.ToString(CultureInfo.InvariantCulture)} of {count.ToString(CultureInfo.InvariantCulture)} done";

    /// <summary>
    /// One entry's settings in a few words: "Quick · Wide · Faster" for the 5B (its qualities are its own), the model's
    /// name where the model has one level ("Wan 2.2 I2V 14B · Wide"), and how many LoRAs ("· 1 LoRA"; a pair is one).
    /// </summary>
    /// <param name="checkpoints">The owner's names for checkpoints (M38 step 5); without it a checkpoint goes by its file's name.</param>
    public static string Settings(QueueEntry entry, VideoLoraCatalog? catalog = null, VideoCheckpointNames? checkpoints = null) =>
        (VideoKinds.Of(entry.Model) is { } kind ? $"{VideoPanels.ModelName(kind, entry.Checkpoint, checkpoints)} · {entry.Shape}" : $"{entry.Quality} · {entry.Shape}{(entry.Faster ? " · Faster" : "")}")
        // Its length (M41 step 4): "· 10 s", as a clip's facts say it.
        + " · " + VideoPanels.Length(VideoLengths.Held(entry.Model, entry.Seconds))
        + (entry.Sound ? " · " + VideoSound.Fact : "")
        + (VideoLoraNames.Count(entry.Loras, catalog) is { } loras ? " · " + loras : "");

    /// <summary>An entry's sentence cut short at a word, for its line in the list (the whole sentence is its title).</summary>
    public static string Short(string sentence, int max = 90)
    {
        sentence = (sentence ?? "").ReplaceLineEndings(" ").Trim();
        if (sentence.Length <= max) return sentence;
        var cut = sentence.LastIndexOf(' ', max - 1);
        return (cut > max / 2 ? sentence[..cut] : sentence[..(max - 1)]).TrimEnd(',', ';', '.', ' ') + "…";
    }

    /// <summary>A finished clip's mark in words (its screen-reader text and title start with it).</summary>
    public static string Mark(QueueOutcome outcome) => outcome.End switch
    {
        QueueClipEnd.Kept => "Saved",
        QueueClipEnd.Skipped => "Skipped: " + outcome.Why,
        _ => outcome.Why ?? "Made, in the strip (not saved)",
    };

    /// <summary>
    /// The reasons under an entry, one line per reason with the clips it was given for: "Clips 2 and 3: The video
    /// model file was not found." (a refusal repeats itself for every clip it stops).
    /// </summary>
    public static IReadOnlyList<string> Whys(IReadOnlyList<QueueOutcome> done)
    {
        var lines = new List<(string Why, List<int> Clips)>();
        for (var i = 0; i < done.Count; i++)
        {
            if (done[i].Why is not { } why) continue;
            var line = lines.FindIndex(l => l.Why == why);
            if (line < 0) lines.Add((why, [i + 1]));
            else lines[line].Clips.Add(i + 1);
        }
        return [.. lines.Select(l => (l.Clips.Count == 1 ? "Clip " : "Clips ") + Numbers(l.Clips) + ": " + l.Why)];
    }

    private static string Numbers(List<int> clips)
    {
        var words = clips.Select(c => c.ToString(CultureInfo.InvariantCulture)).ToList();
        return words.Count == 1 ? words[0] : string.Join(", ", words[..^1]) + " and " + words[^1];
    }

    /// <summary>Said on the Create tab when the queue has made every clip.</summary>
    public static string Ended(int made, int kept, int skipped) =>
        "The queue is done: " + Clips(made) + " made" + (kept > 0 ? $", {kept.ToString(CultureInfo.InvariantCulture)} saved" : "")
        + (skipped > 0 ? $", {Clips(skipped)} skipped" : "") + ".";

    /// <summary>Said when the queue paused: where Start queue goes on.</summary>
    public static string Paused(int next, int count) =>
        $"The queue is paused. **Start queue** goes on with clip {next.ToString(CultureInfo.InvariantCulture)} of {count.ToString(CultureInfo.InvariantCulture)}.";

    /// <summary>Said when Add to queue took what the page shows.</summary>
    public static string Added(QueueEntry entry) =>
        "Added to the queue" + (entry.Times > 1 ? $", {Clips(entry.Times)}" : "") + ": " + DogAI.Core.Text.ScreenNames.Value(Short(entry.Sentence, 60));

    /// <summary>While the queue's last clip is being made.</summary>
    public const string LastClip = "This is the queue's last clip.";

    /// <summary>Between two clips of a running queue.</summary>
    public static string Between(bool keeping) => keeping ? "Saving the clip…" : "Starting the next clip…";

    /// <summary>The line under the queue's buttons; the rest behind its ⓘ.</summary>
    public const string RunLine = "**Generate** is off while the queue runs.";

    public const string RunMore =
        "**Cancel clip** pauses the queue, and so does leaving the **Video** page. **Start queue** then resumes that clip. **Stop after this clip** lets it finish first. If you press **Generate** while the queue waits, the queue pauses until that clip is done. A clip that’s refused or fails is marked, and the queue goes on.";

    private static string Clips(int n) => $"{n.ToString(CultureInfo.InvariantCulture)} {(n == 1 ? "clip" : "clips")}";
}
