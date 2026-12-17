using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Privacy;
using DogAI.Core.Video;
using DogAI.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>The video queue (M29 step 1): entries, times, seeds, the run, pausing, the estimate, and the idle lock.</summary>
public sealed class VideoQueueTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-queue-" + Guid.NewGuid().ToString("N"));
    private readonly VideoModel _model;

    public VideoQueueTests() => _model = VideoFolders.ModelFor(_root, VideoFiles.Wan22);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static VideoEstimate Estimate(VideoRequest r) => VideoEstimate.For(r);

    private static QueueEntry Add(VideoQueue queue, string sentence, int times = 1, VideoQuality quality = VideoQuality.Quick)
    {
        var (entry, problem) = queue.Add(sentence, null, quality, PictureShape.Wide, faster: false, times);
        Assert.Null(problem);
        return entry!;
    }

    /// <summary>A keep that writes nothing: it numbers the clips it is given and marks the tries kept, as the page does.</summary>
    private static Func<VideoTry, Task<long>> Keeper(VideoSession session, List<VideoTry> kept) => made =>
    {
        lock (kept) kept.Add(made);
        session.Kept(made, 100 + made.Number);
        return Task.FromResult(100L + made.Number);
    };

    // ── Memory only ──

    [Fact]
    public void The_queue_is_memory_only_with_no_store()
    {
        // No store is given to it, and no constructor takes one (the plan's "Settled already": entries are never written).
        Assert.All(typeof(VideoQueue).GetConstructors(), c => Assert.Empty(c.GetParameters()));
        var stores = new[] { typeof(IClipStore), typeof(IDocumentStore), typeof(DogAI.Core.Settings.ISettingsStore) };
        var fields = typeof(VideoQueue).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
            | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        Assert.DoesNotContain(fields, f => stores.Any(s => s.IsAssignableFrom(f.FieldType)));
    }

    // ── Entries ──

    [Fact]
    public void An_entry_takes_what_the_page_shows_and_its_times_are_held_between_1_and_10()
    {
        var queue = new VideoQueue();
        var tall = VideoFrame.Of(KeptPictureTests.Webp(640, 960), "a saved picture").Frame!;

        var (entry, problem) = queue.Add("  A fox runs through the snow.  ", tall, VideoQuality.Better, PictureShape.Wide, faster: true, times: 14);
        Assert.Null(problem);
        // The shape is the frame's, the sentence trimmed, times held at 10.
        Assert.Equal(PictureShape.Tall, entry!.Shape);
        Assert.Equal("A fox runs through the snow.", entry.Sentence);
        Assert.Equal(VideoQueue.MaxTimes, entry.Times);
        var request = entry.Request();
        Assert.Equal(VideoRequest.For("A fox runs through the snow.", VideoQuality.Better, PictureShape.Tall, -1, tall.Bytes, faster: true), request);
        Assert.Same(tall.Bytes, request.StartFrame);

        Assert.Equal(1, queue.Add("A crow on a fence.", null, VideoQuality.Quick, PictureShape.Square, false, 0).Entry!.Times);
        // An empty sentence is refused with the request's own words.
        var (none, why) = queue.Add("   ", null, VideoQuality.Quick, PictureShape.Wide, false);
        Assert.Null(none);
        Assert.Equal(string.Join(" ", VideoRequest.For("", VideoQuality.Quick, PictureShape.Wide).Problems()), why);
        Assert.Equal(11, queue.Count);
    }

    [Fact]
    public void A_queue_holds_at_most_20_clips()
    {
        var queue = new VideoQueue();
        var a = Add(queue, "One.", 10);
        Add(queue, "Two.", 9);
        Assert.Equal(1, queue.Room);

        var (entry, problem) = queue.Add("Three.", null, VideoQuality.Quick, PictureShape.Wide, false, 2);
        Assert.Null(entry);
        Assert.Equal(QueueWords.NoRoom(1), problem);
        Add(queue, "Three.", 1);
        Assert.Equal(VideoQueue.MaxClips, queue.Count);
        Assert.Equal(QueueWords.NoRoom(0), queue.Add("Four.", null, VideoQuality.Quick, PictureShape.Wide, false).Problem);

        // Times are changed only as far as there is room, and held at 10.
        Assert.Null(queue.SetTimes(a.Id, 4));
        Assert.Equal(14, queue.Count);
        Assert.Null(queue.SetTimes(queue.Entries[1].Id, 25));
        Assert.Equal(VideoQueue.MaxTimes, queue.Entries[1].Times);
        Assert.Equal(15, queue.Count);
        // A could go from 4 to 9: room for 5 more.
        Assert.Equal(QueueWords.NoRoom(5), queue.SetTimes(a.Id, 10));
        Assert.Equal(4, queue.Entries[0].Times);
        Assert.Null(queue.SetTimes(a.Id, 0));
        Assert.Equal(1, queue.Entries[0].Times);
    }

    [Fact]
    public void Entries_are_removed_and_reordered_and_the_order_is_the_order_clips_are_made_in()
    {
        var queue = new VideoQueue();
        var a = Add(queue, "A.");
        var b = Add(queue, "B.");
        var c = Add(queue, "C.");

        Assert.True(queue.Move(c.Id, -1));
        Assert.Equal(["A.", "C.", "B."], queue.Entries.Select(e => e.Sentence));
        Assert.False(queue.Move(a.Id, -1));
        Assert.False(queue.Move(b.Id, +1));
        Assert.True(queue.Remove(a.Id));
        Assert.False(queue.Remove(a.Id));
        Assert.Equal(["C.", "B."], queue.Entries.Select(e => e.Sentence));
        // The list handed out never changes afterwards.
        var before = queue.Entries;
        Assert.True(queue.Clear());
        Assert.Equal(2, before.Count);
        Assert.Empty(queue.Entries);
    }

    // ── Seeds ──

    [Fact]
    public void The_same_seed_holds_every_entry_at_one_clip_and_new_seeds_do_not_bring_the_times_back()
    {
        var queue = new VideoQueue();
        var a = Add(queue, "A.", 3);
        Add(queue, "B.", 2);

        Assert.Null(queue.SetSeeds(QueueSeeds.Same, 77));
        Assert.Equal(77, queue.Seed);
        Assert.All(queue.Entries, e => Assert.Equal(1, e.Times));
        Assert.Equal(1, queue.Add("C.", null, VideoQuality.Quick, PictureShape.Wide, false, 5).Entry!.Times);
        Assert.Equal(QueueWords.SameSeedOnce, queue.SetTimes(a.Id, 2));

        Assert.Null(queue.SetSeeds(QueueSeeds.NewEach));
        Assert.Null(queue.Seed);
        Assert.Equal(3, queue.Count);
        Assert.Null(queue.SetTimes(a.Id, 2));
        Assert.Equal(SeedChoice.ProblemText, queue.SetSeeds(QueueSeeds.Same, SeedChoice.Highest + 1));
    }

    [Fact]
    public async Task New_seeds_make_each_clip_with_a_seed_of_its_own_in_order_and_keep_every_one()
    {
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine();
        var kept = new List<VideoTry>();
        Add(queue, "A fox runs.", 2);
        Add(queue, "A crow lands.", 1, VideoQuality.Better);

        var ended = await queue.RunAsync(session, engine, _model, Estimate, Keeper(session, kept));

        Assert.Equal(QueueState.Idle, ended);
        Assert.Equal(QueueState.Idle, queue.State);
        Assert.False(queue.IsRunning);
        // One clip after another, in the queue's order, each asked for with a new seed, as Draw asks.
        Assert.Equal(["A fox runs.", "A fox runs.", "A crow lands."], engine.Made.Select(m => m.Request.Prompt));
        Assert.All(engine.Made, m => Assert.Equal(-1, m.Request.Seed));
        Assert.Equal(VideoRequest.For("A crow lands.", VideoQuality.Better, PictureShape.Wide) with { Preview = true }, engine.Made[2].Request);
        Assert.Equal(3, kept.Count);
        Assert.Equal([QueueClipEnd.Kept, QueueClipEnd.Kept], queue.Entries[0].Done.Select(o => o.End));
        Assert.Equal(101, queue.Entries[0].Done[0].KeptId);
        Assert.Equal(1, queue.Entries[0].Done[0].Try);
        Assert.All(session.Tries, t => Assert.NotNull(t.KeptId));
        Assert.Equal(0, queue.LeftCount);
        Assert.Equal(3, queue.DoneCount);
        Assert.Equal(QueueWords.NothingLeft,
            (await Assert.ThrowsAsync<InvalidOperationException>(() => queue.RunAsync(session, engine, _model, Estimate, null))).Message);
    }

    [Fact]
    public async Task The_same_seed_is_the_one_given_else_one_chosen_at_the_start_and_kept_across_a_pause()
    {
        var engine = new FakeVideoEngine();
        var given = new VideoQueue();
        given.SetSeeds(QueueSeeds.Same, 123456);
        Add(given, "A.");
        Add(given, "B.");
        await given.RunAsync(new VideoSession(), engine, _model, Estimate, null);
        Assert.Equal([123456L, 123456L], engine.Made.Select(m => m.Request.Seed));

        var chosen = new VideoQueue();
        chosen.SetSeeds(QueueSeeds.Same);
        Assert.Null(chosen.Seed);
        Add(chosen, "C.");
        Add(chosen, "D.");
        var holding = new FakeVideoEngine { Hold = new TaskCompletionSource() };
        var session = new VideoSession();
        // The first clip is held and canceled: the seed was chosen at the start and is shown.
        var run = chosen.RunAsync(session, holding, _model, Estimate, null);
        await holding.HeldOr(run);
        var seed = chosen.Seed;
        Assert.NotNull(seed);
        Assert.InRange(seed!.Value, 0, SeedChoice.Highest);
        chosen.Pause();
        Assert.Equal(QueueState.Paused, await run);
        Assert.Equal(seed, chosen.Seed);

        // Going on keeps it: every clip of the queue is made from it.
        holding.Hold = null;
        Assert.Equal(QueueState.Idle, await chosen.RunAsync(session, holding, _model, Estimate, null));
        Assert.Equal(3, holding.Made.Count);
        Assert.All(holding.Made, m => Assert.Equal(seed, m.Request.Seed));

        // Clear lets it go: the next run chooses again.
        Assert.True(chosen.Clear());
        Assert.Null(chosen.Seed);
    }

    // ── The run: skip, pause, stop after, keep ──

    [Fact]
    public async Task A_clip_that_is_refused_or_fails_is_marked_and_the_queue_goes_on()
    {
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine { FailFor = r => r.Prompt == "B." ? "The graphics card has too little memory free." : null };
        Add(queue, "A.");
        Add(queue, "B.");
        Add(queue, "C.");

        Assert.Equal(QueueState.Idle, await queue.RunAsync(session, engine, _model, Estimate, null));

        var b = queue.Entries[1].Done.Single();
        Assert.Equal(QueueClipEnd.Skipped, b.End);
        Assert.Equal("The graphics card has too little memory free.", b.Why);
        Assert.Null(b.Try);
        Assert.Equal(QueueClipEnd.Made, queue.Entries[2].Done.Single().End);
        Assert.Equal(2, session.Tries.Count);
    }

    [Fact]
    public async Task Cancel_pauses_the_queue_and_it_goes_on_from_where_it_paused()
    {
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine();
        var kept = new List<VideoTry>();
        Add(queue, "A.");
        Add(queue, "B.");
        Add(queue, "C.");

        // A is made, B is held and canceled.
        engine.Hold = null;
        var holdB = new TaskCompletionSource();
        engine.FailFor = r =>
        {
            if (r.Prompt == "B.") engine.Hold = holdB;
            return null;
        };
        var run = queue.RunAsync(session, engine, _model, Estimate, Keeper(session, kept));
        await engine.HeldOr(run);
        Assert.True(queue.IsRunning);
        Assert.Equal(QueueState.Running, queue.State);
        Assert.Equal((queue.Entries[1].Id, 1), queue.Current);
        Assert.Equal("Clip 2 of 3", queue.Line());
        queue.Pause();

        Assert.Equal(QueueState.Paused, await run);
        Assert.False(queue.IsRunning);
        Assert.Null(queue.Current);
        Assert.Null(queue.Line());
        // The canceled clip is not marked: it is made again.
        Assert.Single(queue.Entries[0].Done);
        Assert.Empty(queue.Entries[1].Done);
        Assert.Equal(2, queue.LeftCount);
        Assert.Single(kept);

        // Start queue: from B on.
        engine.Hold = null;
        engine.FailFor = null;
        Assert.Equal(QueueState.Idle, await queue.RunAsync(session, engine, _model, Estimate, Keeper(session, kept)));
        Assert.Equal(["A.", "B.", "B.", "C."], engine.Made.Select(m => m.Request.Prompt));
        Assert.All(queue.Entries, e => Assert.Equal(QueueClipEnd.Kept, e.Done.Single().End));
        Assert.Equal(3, kept.Count);
    }

    [Fact]
    public async Task Times_never_go_below_the_clip_being_made()
    {
        // M29 step 5's review: lowering an entry's Times while its clip was made left Times under the clips it then had.
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine();
        Add(queue, "A.", 3);
        // Clip 1 is made, clip 2 is held.
        var hold = new TaskCompletionSource();
        var asked = 0;
        engine.FailFor = _ =>
        {
            if (++asked == 2) engine.Hold = hold;
            return null;
        };

        var run = queue.RunAsync(session, engine, _model, Estimate, null);
        await engine.HeldOr(run);
        var a = queue.Entries[0].Id;
        Assert.Equal((a, 2), queue.Current);
        Assert.Null(queue.SetTimes(a, 1));
        Assert.Equal(2, queue.Entries[0].Times);
        Assert.Equal(1, queue.LeftCount);
        engine.Hold = null;
        hold.SetResult();

        Assert.Equal(QueueState.Idle, await run);
        Assert.Equal(2, queue.Entries[0].Times);
        Assert.Equal(2, queue.Entries[0].Done.Count);
        Assert.Equal(2, queue.Count);
    }

    [Fact]
    public async Task Stop_after_the_last_clip_ends_the_queue_not_pauses_it()
    {
        // M29 step 5's review: with nothing left it said "paused" and the page offered "clip 2 of 1".
        var queue = new VideoQueue();
        var engine = new FakeVideoEngine { Hold = new TaskCompletionSource() };
        Add(queue, "A.");

        var run = queue.RunAsync(new VideoSession(), engine, _model, Estimate, null);
        await engine.HeldOr(run);
        queue.StopAfterThisClip();
        engine.Hold.SetResult();

        Assert.Equal(QueueState.Idle, await run);
        Assert.Equal(QueueState.Idle, queue.State);
        Assert.Equal(0, queue.LeftCount);
    }

    [Fact]
    public async Task A_queue_started_after_its_page_was_left_pauses_at_once()
    {
        // The page passes a token cancelled when it is left: a Start whose run begins after that makes nothing.
        var queue = new VideoQueue();
        var engine = new FakeVideoEngine();
        Add(queue, "A.");
        using var left = new CancellationTokenSource();
        left.Cancel();

        Assert.Equal(QueueState.Paused, await queue.RunAsync(new VideoSession(), engine, _model, Estimate, null, left.Token));
        Assert.Empty(engine.Made);
        Assert.False(queue.IsRunning);
        Assert.Equal(1, queue.LeftCount);
    }

    [Fact]
    public async Task Stop_after_this_clip_lets_the_clip_finish_and_then_pauses()
    {
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine { Hold = new TaskCompletionSource() };
        Add(queue, "A.");
        Add(queue, "B.");

        var run = queue.RunAsync(session, engine, _model, Estimate, null);
        await engine.HeldOr(run);
        queue.StopAfterThisClip();
        Assert.True(queue.StopAfter);
        engine.Hold.SetResult();

        Assert.Equal(QueueState.Paused, await run);
        Assert.Equal(QueueClipEnd.Made, queue.Entries[0].Done.Single().End);
        Assert.Empty(queue.Entries[1].Done);
        Assert.False(queue.StopAfter);
        Assert.Single(engine.Made);

        // Going on resets it.
        engine.Hold = null;
        Assert.Equal(QueueState.Idle, await queue.RunAsync(session, engine, _model, Estimate, null));
        Assert.Equal(2, engine.Made.Count);
    }

    [Fact]
    public async Task With_the_tick_off_nothing_is_kept_and_a_keep_that_fails_leaves_the_clip_made()
    {
        var off = new VideoQueue { KeepEvery = false };
        var session = new VideoSession();
        var kept = new List<VideoTry>();
        Add(off, "A.");
        await off.RunAsync(session, new FakeVideoEngine(), _model, Estimate, Keeper(session, kept));
        Assert.Empty(kept);
        Assert.Equal(new QueueOutcome(QueueClipEnd.Made, 1), off.Entries[0].Done.Single());

        var failing = new VideoQueue();
        Add(failing, "B.");
        Add(failing, "C.");
        await failing.RunAsync(new VideoSession(), new FakeVideoEngine(), _model, Estimate,
            _ => throw new InvalidOperationException("The disk is full."));
        Assert.All(failing.Entries, e =>
        {
            Assert.Equal(QueueClipEnd.Made, e.Done.Single().End);
            Assert.Equal(QueueWords.NotKept("The disk is full."), e.Done.Single().Why);
        });
    }

    [Fact]
    public async Task A_made_clip_is_recorded_whatever_keeping_it_throws_and_is_never_made_again()
    {
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine();
        Add(queue, "A.");
        Add(queue, "B.");
        Add(queue, "C.");
        var calls = 0;

        // A store error of a type the run does not list, then a cancel as the page closes, then a keep that works.
        Assert.Equal(QueueState.Idle, await queue.RunAsync(session, engine, _model, Estimate, made => ++calls switch
        {
            1 => throw new KeyNotFoundException("no such table"),
            2 => throw new OperationCanceledException("the page closed"),
            _ => Task.FromResult(7L),
        }));

        Assert.Equal(3, engine.Made.Count);
        Assert.Equal(new QueueOutcome(QueueClipEnd.Made, 1, Why: QueueWords.NotKept("no such table")), queue.Entries[0].Done.Single());
        Assert.Equal(new QueueOutcome(QueueClipEnd.Made, 2, Why: QueueWords.NotKept("the page closed")), queue.Entries[1].Done.Single());
        Assert.Equal(new QueueOutcome(QueueClipEnd.Kept, 3, 7), queue.Entries[2].Done.Single());
        Assert.Equal(0, queue.LeftCount);
    }

    [Fact]
    public async Task Finished_clips_count_until_they_are_cleared_and_the_words_say_so()
    {
        var queue = new VideoQueue();
        var a = Add(queue, "A.", 10);
        Add(queue, "B.", 10);
        await queue.RunAsync(new VideoSession(), new FakeVideoEngine(), _model, Estimate, null);

        Assert.Equal(QueueWords.NoRoom(0, finished: true), queue.Add("C.", null, VideoQuality.Quick, PictureShape.Wide, false).Problem);
        Assert.EndsWith("Finished clips count until you clear the queue or remove their entries.", QueueWords.NoRoom(0, true));
        Assert.True(queue.Remove(a.Id));
        Assert.Null(queue.Add("C.", null, VideoQuality.Quick, PictureShape.Wide, false).Problem);
    }

    [Fact]
    public async Task The_queue_stays_running_between_clips_and_while_a_clip_is_kept()
    {
        var queue = new VideoQueue();
        var session = new VideoSession();
        var seen = new List<(bool Running, bool Making)>();
        Add(queue, "A.");
        Add(queue, "B.");

        await queue.RunAsync(session, new FakeVideoEngine(), _model, Estimate, made =>
        {
            seen.Add((queue.IsRunning, session.IsMaking));
            return Task.FromResult(1L);
        });

        Assert.Equal([(true, false), (true, false)], seen);
        Assert.False(queue.IsRunning);
    }

    [Fact]
    public async Task A_listener_that_throws_never_leaves_the_queue_running()
    {
        var queue = new VideoQueue();
        Add(queue, "A.");
        queue.Changed += () => throw new InvalidCastException("a page that broke");

        await Assert.ThrowsAsync<InvalidCastException>(() => queue.RunAsync(new VideoSession(), new FakeVideoEngine(), _model, Estimate, null));
        Assert.False(queue.IsRunning);
        Assert.NotEqual(QueueState.Running, queue.State);
    }

    [Fact]
    public async Task It_does_not_start_beside_a_clip_made_by_Draw_and_refuses_what_would_break_a_run()
    {
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine { Hold = new TaskCompletionSource() };

        // Nothing to make.
        var empty = await Assert.ThrowsAsync<InvalidOperationException>(() => queue.RunAsync(session, engine, _model, Estimate, null));
        Assert.Equal(QueueWords.NothingLeft, empty.Message);

        var a = Add(queue, "A.");
        Add(queue, "B.");
        var draw = session.MakeAsync(engine, _model, VideoRequest.For("Drawn by hand.", VideoQuality.Quick, PictureShape.Wide), Estimate(VideoRequest.For("x", VideoQuality.Quick, PictureShape.Wide)));
        await engine.HeldOr(draw);
        var busy = await Assert.ThrowsAsync<InvalidOperationException>(() => queue.RunAsync(session, engine, _model, Estimate, null));
        Assert.Equal(QueueWords.WhileDrawing, busy.Message);
        Assert.False(queue.IsRunning);
        engine.Hold.SetResult();
        await draw;

        // While it runs: the entry being made is not removed, the queue is not cleared and the seeds stay.
        engine.Hold = new TaskCompletionSource();
        var run = queue.RunAsync(session, engine, _model, Estimate, null);
        await engine.HeldOr(run);
        Assert.False(queue.Remove(a.Id));
        Assert.False(queue.Clear());
        Assert.Equal(QueueWords.WhileRunning, queue.SetSeeds(QueueSeeds.Same));
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.RunAsync(session, engine, _model, Estimate, null));
        engine.Hold.SetResult();
        Assert.Equal(QueueState.Idle, await run);
    }

    [Fact]
    public async Task Keep_with_a_real_store_writes_each_clip_once_and_marks_its_try()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        paths.EnsureCreated();
        await using var services = new ServiceCollection().AddSingleton(paths).AddDogData().BuildServiceProvider();
        await services.MigrateDogDatabaseAsync();
        var store = services.GetRequiredService<IClipStore>();
        var queue = new VideoQueue();
        var session = new VideoSession();
        Add(queue, "A fox runs.", 2);

        await queue.RunAsync(session, new FakeVideoEngine(), _model, Estimate, VideoQueue.KeepWith(store, session));

        var page = await store.PageAsync(ClipOwners.Video, ClipOwners.VideoOwner);
        Assert.Equal(2, page.Total);
        Assert.Equal(page.Clips.Select(c => c.Id).Order(), queue.Entries[0].Done.Select(o => o.KeptId!.Value).Order());
        Assert.All(session.Tries, t => Assert.Contains(page.Clips, c => c.Id == t.KeptId));
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
    }

    // ── The estimate ──

    [Fact]
    public void The_estimate_adds_every_clip_left_the_first_cold_and_the_rest_warm()
    {
        var queue = new VideoQueue();
        Add(queue, "A.", 2);
        Add(queue, "B.", 1, VideoQuality.Better);
        var quick = VideoRequest.For("A.", VideoQuality.Quick, PictureShape.Wide);
        var better = VideoRequest.For("B.", VideoQuality.Better, PictureShape.Wide);

        var cold = queue.EstimateLeft();
        var expected = VideoEstimate.For(quick).Total + VideoEstimate.For(quick, warm: true).Total + VideoEstimate.For(better, warm: true).Total;
        Assert.Equal(expected, cold.Total, 6);
        Assert.Equal(expected - VideoEstimate.ColdStart + VideoEstimate.WarmStart, queue.EstimateLeft(firstWarm: true).Total, 6);
        Assert.Equal(0, new VideoQueue().EstimateLeft().Total);
        // The page's own estimate is used when given.
        Assert.Equal(30, queue.EstimateLeft(estimate: (_, _) => new VideoEstimate(1, 7, 1, 1)).Total);
    }

    [Fact]
    public void The_queue_line_says_which_clip_of_how_many()
    {
        Assert.Equal("Clip 3 of 12", QueueWords.ClipOf(3, 12));
        Assert.Equal("Queue: clip 3 of 12", QueueWords.StatusLine(3, 12));
    }

    // ── The idle lock (the owner's decision 3) ──

    [Fact]
    public async Task A_running_queue_holds_the_idle_lock_off_and_a_paused_or_ended_one_does_not()
    {
        var limit = IdleLock.Limit(15);
        var longIdle = TimeSpan.FromHours(10);
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine { Hold = new TaskCompletionSource() };
        Add(queue, "A.");
        Add(queue, "B.");

        // Running: never, however long nobody used the PC and whatever else is busy.
        var run = queue.RunAsync(session, engine, _model, Estimate, null);
        await engine.HeldOr(run);
        Assert.True(queue.IsRunning);
        Assert.False(IdleLock.Due(limit, longIdle, busy: false, queue.IsRunning));
        Assert.False(IdleLock.Due(limit, longIdle, busy: true, queue.IsRunning));

        // Paused: the rule counts again with the PC's idle time as it is, so a PC idle for the whole period locks at once.
        queue.Pause();
        Assert.Equal(QueueState.Paused, await run);
        Assert.False(queue.IsRunning);
        Assert.True(IdleLock.Due(limit, TimeSpan.FromMinutes(15), busy: false, queue.IsRunning));
        Assert.False(IdleLock.Due(limit, TimeSpan.FromMinutes(14), busy: false, queue.IsRunning));
        // Something else busy keeps M8's rule: at most one more period.
        Assert.False(IdleLock.Due(limit, TimeSpan.FromMinutes(20), busy: true, queue.IsRunning));
        Assert.True(IdleLock.Due(limit, TimeSpan.FromMinutes(30), busy: true, queue.IsRunning));

        // Ended: the same.
        engine.Hold = null;
        Assert.Equal(QueueState.Idle, await queue.RunAsync(session, engine, _model, Estimate, null));
        Assert.False(queue.IsRunning);
        Assert.True(IdleLock.Due(limit, longIdle, busy: false, queue.IsRunning));

        // The idle lock off in Settings is off with or without a queue.
        Assert.False(IdleLock.Due(null, longIdle, busy: false, queueRunning: true));
    }

    [Fact]
    public void The_app_lock_asks_the_queue()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DogAI.App", "AppLock.cs"));
        Assert.Contains("IdleLock.Due(_limit, idle, busy, _queue.IsRunning)", source);
        var app = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DogAI.App", "App.xaml.cs"));
        Assert.Contains("services.AddSingleton<DogAI.Core.Video.VideoQueue>();", app);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("DogAI.sln");
    }
}
