using DogAI.Core.Images;
using DogAI.Core.Text;
using DogAI.Core.Video;

namespace DogAI.Tests;

/// <summary>
/// Longer clips (M41 step 2): the one table of lengths, a video made in pieces as one clip asked for, and what is
/// carried and remembered. What reaches the engine is in <c>VideoKindTests.Lengths.cs</c>, the kept row in
/// <c>ClipStoreTests</c>.
/// </summary>
public sealed class VideoLengthTests
{
    private const VideoModelKind FiveB = VideoModelKind.Wan22Ti2v5B, FourteenB = VideoModelKind.Wan22I2vA14B, Ltx = VideoModelKind.Ltx23;
    private const string Sentence = "A fox walks past a lantern.";
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "dogai-lengths-none");

    private static VideoRequest Asked(int seconds, VideoModelKind model = FourteenB, long seed = 700, IReadOnlyList<VideoLora>? loras = null) =>
        VideoRequests.For(model, Sentence, VideoQuality.Quick, PictureShape.Wide, seed, model == FourteenB ? KeptPictureTests.Webp(960, 640) : null, false, loras,
            model == Ltx ? "made-up.safetensors" : null, seconds);

    private static VideoModel ModelOf(VideoRequest r) => VideoFolders.ModelFor(Root, r);

    /// <summary>An engine whose clips say which piece they are and which frame each of their frames is.</summary>
    private static FakeVideoEngine Engine() => new() { File = (r, n) => TestWebm.Engine(((char)('A' + n - 1)).ToString(), r.Width, r.Height, r.Frames, n) };

    /// <summary>The page's part: a picture of the clip's size, another one for each piece.</summary>
    private static VideoPieces Pieces(int count, List<VideoResult>? read = null)
    {
        read ??= [];
        return new(count, piece =>
        {
            lock (read) read.Add(piece);
            return Task.FromResult<byte[]?>(LastFrame(read.Count));
        });
    }

    private static byte[] LastFrame(int number) => TestJpegs.Make(960, 640, seed: number);

    private static Task<VideoTry> Make(VideoSession session, IVideoEngine engine, VideoRequest request, int count, List<VideoResult>? read = null) =>
        session.MakeAsync(engine, ModelOf(request), request, VideoEstimate.For(request), default, Pieces(count, read));

    // ── The table ──

    [Fact]
    public void Every_length_is_the_owners_and_plays_as_long_as_it_says()
    {
        Assert.Equal([2, 3, 4, 5], VideoLengths.For(FiveB).Select(l => l.Seconds));
        Assert.Equal([2, 3, 4, 5, 6, 7, 8, 10, 12, 15], VideoLengths.For(FourteenB).Select(l => l.Seconds));
        Assert.Equal([2, 3, 4, 5, 6, 7, 8, 10, 12, 15], VideoLengths.For(Ltx).Select(l => l.Seconds));
        // In pieces: never the 5B, the 14B from six seconds, LTX-2.3 from ten.
        Assert.DoesNotContain(VideoLengths.For(FiveB), l => l.InPieces);
        Assert.Equal([6, 7, 8, 10, 12, 15], VideoLengths.For(FourteenB).Where(l => l.InPieces).Select(l => l.Seconds));
        Assert.Equal([10, 12, 15], VideoLengths.For(Ltx).Where(l => l.InPieces).Select(l => l.Seconds));

        foreach (var (model, fps, step) in new[] { (FiveB, 24, 4), (FourteenB, 16, 4), (Ltx, 24, 8) })
            foreach (var l in VideoLengths.For(model))
            {
                // Equal pieces, each a number of frames the model takes, together exactly the seconds.
                Assert.Equal(1, l.Frames % step);
                Assert.Equal(l.Seconds, VideoLengths.PlayedSeconds(l.Frames, fps, l.Pieces));
                Assert.Equal(l.Seconds * fps + 1, l.TotalFrames);
                Assert.InRange(l.Pieces, 1, VideoClips.MaxParts);
                // No piece is longer than five seconds, and only LTX-2.3 makes more in one go.
                if (l.InPieces || model != Ltx) Assert.True(l.Frames <= 5 * fps + 1);
                Assert.Same(l, VideoLengths.Match(model, l.Frames, l.Pieces));
                Assert.Same(l, VideoLengths.Nearest(model, l.Frames, l.Pieces));
            }
        Assert.Equal((1, 121), (VideoLengths.Of(FiveB, 5).Pieces, VideoLengths.Of(FiveB, 5).Frames));
        Assert.Equal(VideoKinds.I2vA14B.Frames, VideoLengths.Of(FourteenB, 5).Frames);
        Assert.Equal(VideoKinds.Ltx23.Frames, VideoLengths.Of(Ltx, 5).Frames);
    }

    [Theory]
    [InlineData(FiveB, 15, 5)]
    [InlineData(FiveB, 0, 2)]
    [InlineData(FourteenB, 9, 8)]
    [InlineData(FourteenB, 14, 12)]
    [InlineData(Ltx, 100, 15)]
    [InlineData(Ltx, -3, 2)]
    public void A_length_a_model_does_not_offer_is_its_nearest_shorter_one(VideoModelKind model, int asked, int held) =>
        Assert.Equal(held, VideoLengths.Held(model, asked));

    // ── A video made in pieces ──

    [Fact]
    public async Task Three_pieces_are_one_try_each_continued_from_the_last_frame_of_the_one_before_with_the_next_seed()
    {
        var session = new VideoSession();
        var engine = Engine();
        engine.Waits = true;
        var read = new List<VideoResult>();
        VideoLora[] loras = [new("made-up.safetensors", 0.7)];
        var request = Asked(12, loras: loras);
        var seen = new List<(int, int)>();
        var shares = new List<double>();
        var starts = new Dictionary<int, double>();
        session.Changed += () =>
        {
            if (session.Piece is { } p && (seen.Count == 0 || seen[^1] != p)) seen.Add(p);
            if (!session.IsMaking) return;
            shares.Add(session.BarAt(DateTime.UtcNow));
            if (session.Progress is { Stage: VideoStages.Waiting }) starts[session.Piece!.Value.Number] = shares[^1];
        };

        var made = await Make(session, engine, request, 3, read);

        // Three calls to the engine (its own turn at the card each): the same clip but for the first frame and the seed.
        Assert.Equal([700L, 701L, 702L], engine.Made.Select(m => m.Request.Seed));
        Assert.Same(request.StartFrame, engine.Made[0].Request.StartFrame);
        Assert.Equal([LastFrame(1), LastFrame(2)], engine.Made.Skip(1).Select(m => m.Request.StartFrame!));
        Assert.All(engine.Made, m => Assert.Equal(request with { StartFrame = null, Seed = 0, Preview = true }, m.Request with { StartFrame = null, Seed = 0 }));
        // The frame of the piece just finished, not of what is joined so far.
        Assert.Equal(["A:000", "B:000"], read.Select(r => JoinedFiles.Marks(r.Webm)[0]));
        Assert.All(read, r => Assert.Equal(65, r.Frames));

        // One try: the whole video, with the first piece's seed and first frame.
        Assert.Same(made, Assert.Single(session.Tries));
        Assert.Equal((3, 3, true, false, false), (made.Parts, made.Asked, made.InPieces, made.Joined, made.Unfinished));
        Assert.Equal((700L, 700L, 193), (made.Request.Seed, made.Result.Seed, made.Result.Frames));
        Assert.Same(request.StartFrame, made.Request.StartFrame);
        Assert.Equal(702, made.LastPart.Seed);
        Assert.Equal([.. JoinedFiles.MarksOf("A", 0, 65), .. JoinedFiles.MarksOf("B", 1, 65), .. JoinedFiles.MarksOf("C", 1, 65)], JoinedFiles.Marks(made.Result.Webm));
        Assert.Null(session.Unfinished);
        Assert.Null(session.Piece);

        // It is kept as one clip in pieces; the bar never went back, and each piece was said.
        var row = made.ToKeep();
        Assert.Empty(row.Problems());
        Assert.Equal((true, 3, 65, 193, 700L), (row.InPieces, row.Parts, row.Frames, row.TotalFrames, row.Seed));
        Assert.Equal([(1, 3), (2, 3), (3, 3)], seen);
        Assert.Equal(shares.Order(), shares);
        // Each piece begins where the ones before it end, also while it waits for the card.
        var whole = VideoEstimate.For(request).InPieces(request, 3);
        Assert.InRange(starts[2], (whole.Pieces![0].Total / whole.Total) - 0.001, (whole.Pieces[0].Total / whole.Total) + 0.02);
        Assert.InRange(starts[3], ((whole.Pieces[0].Total + whole.Pieces[1].Total) / whole.Total) - 0.001, ((whole.Pieces[0].Total + whole.Pieces[1].Total) / whole.Total) + 0.02);
        Assert.Equal("Piece 2 of 3", VideoPanels.PieceOf((2, 3)));
    }

    [Fact]
    public async Task A_new_seed_is_the_engines_and_the_next_pieces_go_up_from_it()
    {
        var engine = Engine();
        var made = await Make(new VideoSession(), engine, Asked(6, seed: -1), 2);
        Assert.Equal([-1L, 4322L], engine.Made.Select(m => m.Request.Seed));
        Assert.Equal(4321, made.Request.Seed);
        // After the highest seed comes the first: the engine takes 32 bits.
        Assert.Equal((11L, 0L, 0L), (VideoSession.NextSeed(10), VideoSession.NextSeed(SeedChoice.Highest), VideoSession.NextSeed(-1)));
    }

    [Fact]
    public async Task A_clip_in_one_go_is_made_exactly_as_before()
    {
        foreach (var pieces in new VideoPieces?[] { null, new(1, null), Pieces(1) })
        {
            var session = new VideoSession();
            var engine = Engine();
            var request = Asked(5);
            var made = await session.MakeAsync(engine, ModelOf(request), request, VideoEstimate.For(request), default, pieces);
            Assert.Equal((1, 1, false, false), (made.Parts, made.Asked, made.InPieces, made.Unfinished));
            Assert.Null(made.LastPiece);
            Assert.False(made.ToKeep().InPieces);
            Assert.Single(engine.Made);
        }
        // In pieces without a way to read a last frame, or in more than a video may have: refused before anything is made.
        var none = new FakeVideoEngine();
        var six = Asked(6);
        foreach (var pieces in new[] { new VideoPieces(2, null), Pieces(4) })
            await Assert.ThrowsAsync<InvalidOperationException>(() => new VideoSession().MakeAsync(none, ModelOf(six), six, VideoEstimate.For(six), default, pieces));
        Assert.Empty(none.Made);
    }

    [Fact]
    public void The_first_and_last_frames_own_bytes_are_what_the_page_is_given()
    {
        var joined = WebmJoin.Join(TestWebm.Engine("A", 960, 640, 49), TestWebm.Engine("B", 960, 640, 49, 2), out _)!;
        static string Mark(byte[]? frame) => System.Text.Encoding.ASCII.GetString(frame!, 0, 7);
        Assert.Equal(("[A:000]", "[B:048]"), (Mark(VideoClips.FrameBytes(joined, last: false)), Mark(VideoClips.FrameBytes(joined, last: true))));
        var last = JoinedFiles.Parts(joined).Frames[^1];
        Assert.Equal(last.Length, VideoClips.FrameBytes(joined, last: true)!.Length);
        Assert.Null(VideoClips.FrameBytes(null, last: true));
        Assert.Null(VideoClips.FrameBytes([1, 2, 3], last: true));
        Assert.Null(VideoClips.FrameBytes(TestWebm.Make(blockFlags: 0), last: true));
    }

    // ── Cancel and failure ──

    [Fact]
    public async Task Cancel_in_the_first_piece_leaves_nothing_and_in_the_second_the_first()
    {
        var session = new VideoSession();
        var engine = Engine();
        engine.Hold = new TaskCompletionSource();
        var making = Task.Run(() => Make(session, engine, Asked(15), 3));
        await engine.HeldOr(making).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal((1, 3), session.Piece);
        session.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => making);
        Assert.Empty(session.Tries);
        Assert.Null(session.Unfinished);

        // The second piece is held: the first is done.
        var second = Engine();
        second.FailFor = r =>
        {
            if (r.Seed == 701) second.Hold = new TaskCompletionSource();
            return null;
        };
        making = Task.Run(() => Make(session, second, Asked(15), 3));
        await second.HeldOr(making).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal((2, 3), session.Piece);
        // A report of the first piece that arrives late is about something else.
        second.Reporters[0]!.Report(new VideoProgress(VideoStages.Encoding));
        Assert.Equal(VideoStages.Drawing, session.Progress!.Stage);
        session.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => making);
        var part = Assert.Single(session.Tries);
        Assert.Same(part, session.Unfinished);
        Assert.Same(part, session.Selected);
        Assert.Equal((1, 3, true, false), (part.Parts, part.Asked, part.Unfinished, part.InPieces));
        Assert.Equal(JoinedFiles.MarksOf("A", 0, 81), JoinedFiles.Marks(part.Result.Webm));
        Assert.Equal("5 of the 15 seconds", VideoPanels.FinishedOf(part));
        Assert.Contains(" · 5 of the 15 seconds · ", VideoPanels.Meta(part));
        Assert.Equal("The first 5 of the 15 seconds were finished. They’re in the strip as a clip.", VideoPanels.FinishedNote(part));
        // It is an ordinary clip of one piece, and is kept as one.
        Assert.Empty(part.ToKeep().Problems());
        Assert.False(part.ToKeep().InPieces);
        Assert.False(session.IsMaking);

        // The next clip asked for forgets it, one that is refused at once too.
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.MakeAsync(second, ModelOf(Asked(6)), Asked(6), VideoEstimate.For(Asked(6)), default, new VideoPieces(2, null)));
        Assert.Null(session.Unfinished);
    }

    [Fact]
    public async Task A_listener_that_fails_never_hides_what_stopped_the_video()
    {
        var session = new VideoSession();
        var engine = Engine();
        engine.FailFor = r => r.Seed == 701 ? "the engine ended" : null;
        session.Changed += () =>
        {
            if (session.Tries.Count > 0 && session.IsMaking) throw new InvalidOperationException("a listener");
        };
        var e = await Assert.ThrowsAsync<VideoEngineException>(() => Make(session, engine, Asked(6), 2));
        Assert.Equal("the engine ended", e.Message);
        Assert.Same(Assert.Single(session.Tries), session.Unfinished);
        session.Clear();
        Assert.Null(session.Unfinished);
    }

    [Fact]
    public async Task A_cancel_does_not_wait_for_a_page_that_never_answers()
    {
        var session = new VideoSession();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var never = new TaskCompletionSource<byte[]?>();
        var request = Asked(6);
        var making = Task.Run(() => session.MakeAsync(Engine(), ModelOf(request), request, VideoEstimate.For(request), default,
            new VideoPieces(2, _ =>
            {
                asked.SetResult();
                return never.Task;
            })));
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(VideoStages.NextPiece, session.Progress!.Stage);
        Assert.Equal("Starting the next piece from the last frame…", VideoPanels.Doing(session.Progress));
        session.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => making.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, Assert.Single(session.Tries).Parts);
        Assert.Equal("3 of the 6 seconds", VideoPanels.FinishedOf(session.Unfinished!));
    }

    [Fact]
    public async Task A_later_pieces_failure_keeps_what_was_finished_and_says_why()
    {
        // The third piece: two are joined already.
        var session = new VideoSession();
        var engine = Engine();
        engine.FailFor = r => r.Seed == 702 ? "the engine ran out of memory" : null;
        var e = await Assert.ThrowsAsync<VideoEngineException>(() => Make(session, engine, Asked(15), 3));
        Assert.Equal("the engine ran out of memory", e.Message);
        var part = Assert.Single(session.Tries);
        Assert.Equal((2, 3, true, true, 161), (part.Parts, part.Asked, part.Unfinished, part.InPieces, part.Result.Frames));
        Assert.Equal("10 of the 15 seconds", VideoPanels.FinishedOf(part));
        Assert.Empty(part.ToKeep().Problems());

        // A frame the page could not read, one of another size, a page that fails: the first piece is there all the same.
        foreach (var (frame, why) in new (Func<byte[]?>, string?)[]
        {
            (() => null, VideoPanels.LastFrameUnread), (() => TestJpegs.Make(640, 960), null), (() => throw new InvalidOperationException("gone"), "gone"),
        })
        {
            session = new VideoSession();
            var request = Asked(6);
            var read = await Assert.ThrowsAsync<InvalidOperationException>(() => session.MakeAsync(Engine(), ModelOf(request), request, VideoEstimate.For(request), default,
                new VideoPieces(2, _ => Task.FromResult(frame()))));
            if (why is not null) Assert.Equal(why, read.Message);
            Assert.Equal(1, Assert.Single(session.Tries).Parts);
        }

        // The first piece failing is a clip failing.
        session = new VideoSession();
        await Assert.ThrowsAsync<VideoEngineException>(() => Make(session, new FakeVideoEngine { FailWith = "no" }, Asked(15), 3));
        Assert.Empty(session.Tries);
        Assert.Null(session.Unfinished);
    }

    // ── Joined by hand, made again, continued ──

    [Fact]
    public async Task A_video_in_pieces_joined_by_hand_is_an_ordinary_joined_clip_of_its_last_piece()
    {
        var session = new VideoSession();
        var engine = Engine();
        // Three seconds in one go, then six in two pieces of the same 49 frames from its last frame.
        var one = await Make(session, engine, Asked(3), 1);
        var (next, problem) = VideoContinue.Of(one, LastFrame(9));
        Assert.Null(problem);
        Assert.Equal(3, next!.Controls.Seconds);
        session.Hold(next.Frame);
        var two = await Make(session, engine, Asked(6, seed: 800) with { StartFrame = next.Frame.Bytes }, 2);
        Assert.Null(session.JoinProblem(two));

        var joined = session.Join(two);
        Assert.Equal((3, false, true, 145), (joined.Parts, joined.InPieces, joined.Joined, joined.Result.Frames));
        // Its row is its last part's, as every hand-joined clip's is.
        Assert.Equal((801L, 801L), (joined.Request.Seed, joined.Result.Seed));
        Assert.Equal(two.LastPiece!.StartFrame, joined.Request.StartFrame);
        Assert.False(joined.ToKeep().InPieces);
        Assert.Empty(joined.ToKeep().Problems());
        var like = VideoLike.Of(joined.ToKeep()).Like!;
        Assert.Equal((3, true, 801L), (like.Controls.Seconds, like.Joined, like.Seed));
        Assert.Contains("only its last clip can be made again", ScreenNames.Plain(VideoPanels.PutBack(like, betterOffered: false)));
    }

    [Fact]
    public async Task Make_one_like_this_puts_a_video_made_in_pieces_back_whole()
    {
        var made = await Make(new VideoSession(), Engine(), Asked(15, seed: 41), 3);
        var row = made.ToKeep();
        var (like, problem) = VideoLike.Of(row);
        Assert.Null(problem);
        Assert.Equal((15, FourteenB, true, true, false, 41L), (like!.Controls.Seconds, like.Controls.Model, like.InPieces, like.SameLength, like.Joined, like.Seed));
        // With Keep pressed the first piece's request is the kept one's, and the length says how many pieces follow.
        var again = VideoRequests.For(like.Controls.Model, like.Sentence, like.Kept.Quality, like.Kept.Shape, like.Kept.Seed!.Value, like.Frame?.Bytes, seconds: like.Kept.Seconds);
        Assert.Equal(row.ToRequest() with { StartFrame = null }, again with { StartFrame = null });
        Assert.Equal(row.StartFrame, again.StartFrame);
        Assert.Equal(row.Parts, VideoLengths.Of(FourteenB, like.Controls.Seconds).Pieces);
        var said = ScreenNames.Plain(VideoPanels.PutBack(like, betterOffered: false));
        Assert.DoesNotContain("last clip", said);
        Assert.Contains("for the same clip (seed 41)", said);
        // The next clip after it is as long as it is.
        Assert.Equal(15, VideoContinue.Of(row, LastFrame(9)).Next!.Controls.Seconds);
        Assert.Equal(15, VideoContinue.Of(made, LastFrame(9)).Next!.Controls.Seconds);
    }

    [Fact]
    public async Task A_video_whose_last_piece_was_canceled_comes_back_at_the_nearest_length_and_the_same_is_not_promised()
    {
        // LTX-2.3's 12 seconds are three pieces of four; two of them are 8 seconds, which the model makes in one go.
        var session = new VideoSession();
        var engine = Engine();
        engine.FailFor = r => r.Seed == 702 ? "no" : null;
        await Assert.ThrowsAsync<VideoEngineException>(() => Make(session, engine, Asked(12, Ltx), 3));
        var row = session.Unfinished!.ToKeep();
        Assert.Empty(row.Problems());
        Assert.Equal((2, 97, true), (row.Parts, row.Frames, row.InPieces));
        var like = VideoLike.Of(row).Like!;
        Assert.Equal((8, false), (like.Controls.Seconds, like.SameLength));
        Assert.DoesNotContain("for the same clip", ScreenNames.Plain(VideoPanels.PutBack(like, betterOffered: false)));
        // Two pieces of the 14B's 15 seconds are exactly its 10: promised.
        Assert.Equal(10, VideoLengths.Match(FourteenB, 81, 2)!.Seconds);
    }

    // ── Remembered ──

    [Fact]
    public async Task The_length_is_remembered_per_model_and_a_document_from_before_reads_five_seconds()
    {
        var docs = new MemoryDocumentStore();
        var choices = new VideoChoices(docs);
        await choices.LoadAsync();
        Assert.Equal((5, 5, 5, 5), (choices.Controls.Seconds, choices.SecondsFor(FiveB), choices.SecondsFor(FourteenB), choices.SecondsFor(Ltx)));
        await choices.SaveAsync(choices.Controls with { Faster = true });
        // Five seconds writes nothing.
        Assert.Null((await docs.LoadAsync<VideoChoices.VideoDocument>(VideoChoices.Key))!.Lengths);

        await choices.SaveAsync(choices.Controls with { Model = FourteenB, Seconds = 15 });
        await choices.SaveAsync(choices.Controls with { Model = FiveB, Seconds = 3 });
        // A length the model does not offer is held to its nearest shorter one.
        await choices.SaveAsync(choices.Controls with { Model = Ltx, Seconds = 11 });
        var again = new VideoChoices(docs);
        await again.LoadAsync();
        Assert.Equal((10, 3, 15, 10), (again.Controls.Seconds, again.SecondsFor(FiveB), again.SecondsFor(FourteenB), again.SecondsFor(Ltx)));
        await again.SaveAsync(again.Controls with { Seconds = 5 });
        Assert.Equal(["Wan22I2vA14B", "Wan22Ti2v5B"], (await docs.LoadAsync<VideoChoices.VideoDocument>(VideoChoices.Key))!.Lengths!.Keys.Order());

        // What could not have been written by DOG.ai is left out or held.
        await docs.SaveAsync(VideoChoices.Key, new VideoChoices.VideoDocument
        {
            Lengths = new() { ["Wan22I2vA14B"] = 9, ["Nothing"] = 3, ["7"] = 3, ["Wan22Ti2v5B"] = 400, ["Ltx23"] = -1 },
        });
        await again.LoadAsync();
        Assert.Equal((5, 5, 8, 2), (again.Controls.Seconds, again.SecondsFor(FiveB), again.SecondsFor(FourteenB), again.SecondsFor(Ltx)));
    }

    // ── The queue ──

    [Fact]
    public async Task A_video_in_pieces_is_one_clip_of_the_queue_and_one_that_fails_part_way_is_skipped_with_what_was_finished()
    {
        var queue = new VideoQueue();
        var frame = VideoFrame.Of(KeptPictureTests.Webp(960, 640), "a saved picture").Frame!;
        var (entry, problem) = queue.Add(Sentence, frame, VideoQuality.Quick, PictureShape.Wide, false, 2, FourteenB, seconds: 15);
        Assert.Null(problem);
        Assert.Equal((15, 3, 81), (entry!.Seconds, entry.Pieces, entry.Request().Frames));
        Assert.Equal(2, queue.Count);
        // The 5B makes five seconds at most; five is what an entry is when nothing is said.
        var (shorter, _) = queue.Add(Sentence, null, VideoQuality.Quick, PictureShape.Wide, false, 1, seconds: 15);
        Assert.Equal((5, 1), (shorter!.Seconds, shorter.Pieces));

        // The time left counts every piece.
        var expected = VideoEstimate.For(entry.Request(), warm: true).InPieces(entry.Request(), 3).Total * 2 + VideoEstimate.For(shorter.Request(), warm: false).Total;
        Assert.Equal(expected, queue.EstimateLeft(true).Total, 6);

        var session = new VideoSession();
        var engine = Engine();
        // Calls 1 to 3 are the first video; the second video's second piece is call 5.
        engine.FailFor = _ => engine.Made.Count == 5 ? "The engine ended." : null;
        var kept = new List<VideoTry>();
        await queue.RunAsync(session, engine, ModelOf, r => VideoEstimate.For(r), made =>
        {
            kept.Add(made);
            return Task.FromResult(100L + made.Number);
        }, default, Pieces(3).LastFrame);

        Assert.Equal(QueueState.Idle, queue.State);
        Assert.Equal([3, 1], kept.Select(k => k.Parts));
        var done = queue.Entries[0].Done;
        Assert.Equal([QueueClipEnd.Kept, QueueClipEnd.Skipped], done.Select(d => d.End));
        Assert.Equal("The engine ended. The first 5 of the 15 seconds were finished. They’re in the strip as a clip.", done[1].Why);
        // Every video of the queue, and the finished part of the one that failed, is in the strip.
        Assert.Equal(3, session.Tries.Count);
        Assert.Equal(done[1].Try, session.Tries.Single(t => t.Unfinished).Number);
    }

    // ── The page and the app ──

    [Fact]
    public void The_page_makes_the_length_remembered_and_reads_each_pieces_last_frame_as_continue_the_clip_does()
    {
        static string Source(params string[] parts) => File.ReadAllText(Path.Combine([TestPaths.Repo, "src", .. parts])).Replace("\r\n", "\n");
        var page = Source("DogAI.UI", "Pages", "VideoMake.razor");
        Assert.Contains("private int Seconds => Held(_lengthShown is { } shown && shown.Model == Model ? shown.Seconds", page);
        // Held to the model's lengths, and to seven seconds for a clip that carries the sound on (M40 step 3), or to one
        // part of the clip before when that is shorter, so the two can be joined (M40 step 4).
        Assert.Contains("private int Held(int seconds) => Lead is { } lead ? VideoLengths.OfWithLead(Model, seconds, lead.PartFrames).Seconds : VideoLengths.Held(Model, seconds);", page);
        Assert.Contains(": Model == _controls.Model ? _controls.Seconds : Choices.SecondsFor(Model));", page);
        Assert.Contains("var pieces = new VideoPieces(Pieces, PieceLastFrameAsync);", page);
        // A finished part is said wherever a video can stop: Cancel, a failure, a paused queue; with the clip the strip let go for it.
        Assert.Contains("_note = \"Canceled.\" + FinishedPart();", page);
        Assert.Contains("QueueWords.Paused(Queue.DoneCount + 1, Queue.Count) + FinishedPart();", page);
        Assert.Contains("VideoPanels.FinishedNote(part) + OldestGone", page);
        Assert.Contains("Seconds = Choices.SecondsFor(model) });", page);
        // The page's dispatcher hands InvokeAsync back at the first await inside: the read's own end is what is waited for.
        var read = page[page.IndexOf("private async Task<byte[]?> PieceLastFrameAsync", StringComparison.Ordinal)..];
        read = read[..read.IndexOf("\n    }\n", StringComparison.Ordinal)];
        Assert.Contains("read.SetResult(await LastFrameAsync(piece.Webm, piece.Width, piece.Height));", read);
        Assert.Contains("read.SetException(e);", read);
        Assert.Contains("return await read.Task;", read);
        // A video counts as busy for the idle lock in the moment between two pieces too.
        Assert.Contains("_video.IsMaking", Source("DogAI.App", "AppLock.cs"));
    }
}
