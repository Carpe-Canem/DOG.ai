using DogAI.Core.Text;
using DogAI.Core.Images;
using DogAI.Core.Video;

namespace DogAI.Tests;

/// <summary>The video queue on the Video page (M29 step 2): the words it shows, and how the page drives the queue.</summary>
public class VideoQueueScreenTests
{
    private static string Ui(params string[] parts) =>
        File.ReadAllText(Path.Combine([TestPaths.Repo, "src", "DogAI.UI", .. parts])).Replace("\r\n", "\n");

    private static QueueEntry Entry(string sentence, int times = 1, bool faster = false, params QueueOutcome[] done) =>
        new(1, sentence, null, VideoQuality.Quick, PictureShape.Wide, faster, times, done);

    [Fact]
    public void The_page_runs_the_queue_off_its_thread_and_pauses_it_when_left()
    {
        var page = Ui("Pages", "VideoMake.razor");
        // Off the page's thread, as Draw: the run waits minutes on the engine.
        // Each clip with the files of its own model (M37 step 4: a queue can hold clips of both).
        // An LTX-2.3 clip with its own checkpoint (M38 step 5): the entry's request names it.
        Assert.Contains("var run = Task.Run(() => Queue.RunAsync(Session, Video, request => VideoFolders.ModelFor(root, request),", page);
        // A Start or a Draw still on its way when the page is left starts nothing (M29 step 5's review).
        Assert.Contains("var made = await Task.Run(() => Session.MakeAsync(Video, model, request, estimate, _left.Token, pieces));", page);
        Assert.Contains("var ended = await run;", page);
        // Start stays "starting" until the run ends, so a second Start before the run is marked running starts nothing.
        Assert.Contains("KeepQueuedAsync, _left.Token, PieceLastFrameAsync));\n            var ended = await run;", page);
        // Leaving the Video page pauses the queue (the owner's decision 1), beside the clip's own cancel.
        var dispose = page[page.IndexOf("public void Dispose()", StringComparison.Ordinal)..];
        Assert.Contains("Queue.Pause();", dispose[..dispose.IndexOf("Session.Cancel();", StringComparison.Ordinal)]);
        Assert.Contains("_left.Cancel();", dispose);
        Assert.Contains("Queue.Changed -= Refresh;", dispose);
        Assert.Contains("Queue.Changed += Refresh;", page);
        // A queue between two of its clips counts as busy: nothing is offered or played, Draw stays off.
        Assert.Contains("private bool Busy => Session.IsMaking || Queue.IsRunning;", page);
        Assert.Contains("id=\"video-draw\" disabled=\"@(Problems.Count > 0 || Queue.IsRunning || _puttingOn)\"", page);
        Assert.Contains("var shown = !_kept && _ready && CanMake && !Busy ? Session.Shown : null;", page);
        // Cancel beside Draw pauses a running queue (Session.Cancel alone does nothing between its clips).
        Assert.Contains("if (Queue.IsRunning) Queue.Pause();", page);
        // The keep runs on the page's thread (the still is made there), and a still that fails never stops a keep.
        Assert.Contains("return await kept.Task;", page);
        Assert.Contains("kept.SetException(e);", page);
        Assert.Contains("var row = await Clips.AddAsync(withStill.ToKeep());", page);
        // Add to queue beside Draw, with Times; the queue under the composer.
        foreach (var id in new[] { "video-queue-add", "video-queue-times" }) Assert.Contains($"id=\"{id}\"", page);
        Assert.Contains("<VideoQueuePanel ", page);
        // The same seed with none pinned (never started, or cleared) takes the seed row's at Start; a paused queue keeps its own.
        Assert.Contains("if (Queue.Seeds == QueueSeeds.Same && Queue.Seed is null) Queue.SetSeeds(QueueSeeds.Same, _controls.Seed);", page);
        // A full queue says why Add to queue is off, on screen.
        Assert.Contains("<Warn id=\"video-queue-full\">@QueueWords.NoRoom(0, Queue.DoneCount > 0)</Warn>", Ui("Components", "Video", "VideoQueuePanel.razor"));
        Assert.Contains("Queue.Add(Session.Sentence, Session.Frame, Quality, Shape, _controls.Faster, _addTimes, Model, _loras, Checkpoint, Seconds, SoundOn)", page);
    }

    [Fact]
    public void The_panel_has_its_controls_and_its_warnings_stay_visible()
    {
        var panel = Ui("Components", "Video", "VideoQueuePanel.razor");
        foreach (var id in new[]
        {
            "video-queue", "video-queue-left", "video-queue-list", "video-queue-seeds-new", "video-queue-seeds-same", "video-queue-seed-line",
            "video-queue-keep", "video-queue-start", "video-queue-clear", "video-queue-stop", "video-queue-cancel", "video-queue-run",
        })
            Assert.Contains($"id=\"{id}\"", panel);
        foreach (var act in new[] { "up", "down", "remove" }) Assert.Contains($"data-act=\"{act}\"", panel);
        // Losing clips is a warning: visible, never behind an ⓘ.
        Assert.Contains("<Warn id=\"video-queue-strip\"><Marked Text=\"@(QueueWords.StripOnly)\" /></Warn>", panel);
        Assert.Contains("<Warn id=\"video-queue-lock\"><Marked Text=\"@(QueueWords.LockNote)\" /></Warn>", panel);
        // The owner's own words (M31 decision 1); the sentence on the lock counting again at the end is gone.
        Assert.Equal("While the queue is running, DOG.ai will not lock itself. If manually locked, the queue is lost (saved clips are safe).", QueueWords.LockNote);
        Assert.DoesNotContain("LockEndNote", panel);
        Assert.Contains("@if (AppLock.CanLock)", panel);
        Assert.Contains("<Warn Class=\"video-queue-why\">", panel);
    }

    [Fact]
    public void The_status_bar_and_kept_videos_say_which_clip_of_the_queue()
    {
        var status = Ui("Components", "EngineStatus.razor");
        Assert.Contains("Queue.StatusLine() is { } queue", status);
        Assert.Contains("<span id=\"status-queue\">@queue</span>", status);
        Assert.Contains("Queue.Changed -= OnQueue;", status);
        var page = Ui("Pages", "VideoMake.razor");
        Assert.Contains("Queue.StatusLine() is { } line ? line + \" · \" : \"\") + StatusText", page);
        // Kept videos shows what the queue keeps while it is open.
        var kept = Ui("Components", "Video", "KeptVideos.razor");
        Assert.Contains("Queue.Changed += OnQueue;", kept);
        Assert.Contains("Queue.Changed -= OnQueue;", kept);
        // A clip kept while another was open large is read when it closes (M29 step 5's review).
        var close = kept[kept.IndexOf("private async Task CloseAsync()", StringComparison.Ordinal)..];
        Assert.Contains("OnQueue();", close[..close.IndexOf("finally", StringComparison.Ordinal)]);

        var queue = new VideoQueue();
        Assert.Null(queue.StatusLine());
        Assert.Equal("Queue: clip 3 of 12", QueueWords.StatusLine(3, 12));
    }

    [Fact]
    public void The_words_say_what_step_1_learned()
    {
        Assert.Contains(VideoSession.Max.ToString(), QueueWords.StripOnly);
        Assert.Contains("go without being saved", QueueWords.StripOnly);
        Assert.Contains("press Generate while the queue waits, the queue pauses", ScreenNames.Plain(QueueWords.RunMore));
        Assert.Contains("Finished clips count", QueueWords.NoRoom(0, finished: true));
        Assert.Equal("Every clip is made from seed 42.", ScreenNames.Plain(QueueWords.SameSeedLine(42)));
        Assert.Contains("picks one seed when the queue starts", ScreenNames.Plain(QueueWords.SameSeedLine(null)));
    }

    [Fact]
    public void Entries_summaries_and_ends_are_worded_short()
    {
        Assert.Equal("Quick · Wide · Faster · 5 s", QueueWords.Settings(Entry("A fox.", faster: true)));
        Assert.Equal("Quick · Wide · 5 s", QueueWords.Settings(Entry("A fox.")));
        var longer = string.Join(" ", Enumerable.Repeat("a fox runs through the snow,", 10));
        var cut = QueueWords.Short(longer);
        Assert.True(cut.Length <= 90, cut);
        Assert.EndsWith("…", cut);
        Assert.Equal("A fox.", QueueWords.Short("A fox."));
        Assert.Equal("3 clips", QueueWords.Summary(3, 0));
        Assert.Equal("1 of 3 done", QueueWords.Summary(3, 1));
        Assert.Equal("The queue is done: 3 clips made, 3 saved.", QueueWords.Ended(3, 3, 0));
        Assert.Equal("The queue is done: 2 clips made, 1 clip skipped.", QueueWords.Ended(2, 0, 1));
        Assert.Equal("The queue is paused. Start queue goes on with clip 2 of 3.", ScreenNames.Plain(QueueWords.Paused(2, 3)));
        Assert.StartsWith("2 clips left · about", QueueWords.Left(2, new VideoEstimate(30, 60, 10, 10)));
        Assert.Equal(QueueWords.NothingLeft, QueueWords.Left(0, new VideoEstimate(0, 0, 0, 0)));
        Assert.Equal("Saved", QueueWords.Mark(new QueueOutcome(QueueClipEnd.Kept, 1, 7)));
        Assert.Equal("Skipped: no room", QueueWords.Mark(new QueueOutcome(QueueClipEnd.Skipped, Why: "no room")));
        Assert.Equal("Added to the queue, 3 clips: A fox.", QueueWords.Added(Entry("A fox.", times: 3)));
    }

    [Fact]
    public void A_reason_given_for_several_clips_is_one_line_with_their_numbers()
    {
        var gone = new QueueOutcome(QueueClipEnd.Skipped, Why: "The model is gone.");
        var whys = QueueWords.Whys([new QueueOutcome(QueueClipEnd.Kept, 1, 5), gone, gone, new QueueOutcome(QueueClipEnd.Made, 4, Why: "The clip was made but couldn’t be saved: full."), gone]);
        Assert.Equal(["Clips 2, 3 and 5: The model is gone.", "Clip 4: The clip was made but couldn’t be saved: full."], whys);
        Assert.Empty(QueueWords.Whys([new QueueOutcome(QueueClipEnd.Kept, 1, 5)]));
        // Each line's number is its own (a loop variable read late once gave every line the last clip's).
        Assert.Contains("@foreach (var why in QueueWords.Whys(entry.Done))", Ui("Components", "Video", "VideoQueuePanel.razor"));
    }

    [Fact]
    public void The_queue_counts_how_its_clips_ended()
    {
        var queue = new VideoQueue();
        Assert.Equal((0, 0, 0), queue.Ends());
    }

    [Fact]
    public void Every_word_on_screen_is_in_american_spelling()
    {
        string[] words =
        [
            QueueWords.StripOnly, QueueWords.LockNote,QueueWords.NewSeedLine, QueueWords.SameSeedLine(null),
            QueueWords.RunLine, QueueWords.RunMore, QueueWords.LastClip, QueueWords.Between(true), QueueWords.Between(false),
            QueueWords.Ended(1, 1, 1), QueueWords.Paused(1, 2), QueueWords.NoRoom(0, true), QueueWords.SameSeedOnce,
            Ui("Components", "Video", "VideoQueuePanel.razor"),
        ];
        foreach (var british in new[] { "colour", "cancelled", "cancelling", "favourite", "summarise", "grey", "licence" })
            Assert.All(words, w => Assert.DoesNotContain(british, w, StringComparison.OrdinalIgnoreCase));
    }
}
