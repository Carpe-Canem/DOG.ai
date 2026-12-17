using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Text;
using DogAI.Core.Video;
using DogAI.Engine;
using DogAI.Engine.Images;
using DogAI.Engine.Video;

namespace DogAI.Tests;

/// <summary>
/// LTX-2.3 on the Video page (M38 step 5): each checkpoint listed by itself under Model, a clip that carries its
/// checkpoint wherever it goes (Keep, the queue, Make one like this, Continue the clip, Join), the line before Draw
/// while a checkpoint's copy is not made, and one rule for whether a model can make a clip. Every checkpoint name here
/// is made up.
/// </summary>
public partial class VideoKindTests
{
    private const string OtherCheckpoint = "Zqxbrill.safetensors";

    private static string PageUi(params string[] parts) => File.ReadAllText(Path.Combine([SolutionRoot(), "src", "DogAI.UI", .. parts]));

    private static VideoLook GemmaLook(VideoFileStatus status = VideoFileStatus.Ready) =>
        new(@"D:\m\video", [new VideoFileFound(VideoFileRole.TextEncoder, @"D:\m\video\text_encoders\" + VideoKinds.GemmaFile, status, VideoKinds.Gemma.Bytes, "", Kind: VideoModelKind.Ltx23)], [], VideoModelKind.Ltx23);

    private static LtxCheckpointFile CheckpointOf(string path, LtxCopyState copy, bool usable = true) =>
        new(path, @"D:\m\video\checkpoints\" + path.Replace('/', '\\'), 28_000_000_000, new DateTime(2026, 12, 11), new LtxCheckpointVerdict(usable, usable ? "An LTX-2.3 checkpoint." : "Not an LTX-2.3 checkpoint."), copy);

    // ---- The request carries its checkpoint ----

    [Fact]
    public void An_ltx_request_names_its_checkpoint_and_the_engine_is_never_sent_it()
    {
        var named = VideoRequests.For(VideoModelKind.Ltx23, Sentence, VideoQuality.Better, PictureShape.Wide, Seed, null, true, null, @"sub\Zqxfjord ltx.safetensors");
        Assert.Equal(Checkpoint, named.Checkpoint);
        Assert.Empty(named.Problems());
        // The body and the start list are exactly the ones step 3 pinned: the checkpoint names the files, never a field.
        Assert.Equal(SdApi.VideoBody(LtxAsked(), Seed).ToJsonString(), SdApi.VideoBody(named, Seed).ToJsonString());
        Assert.DoesNotContain("Zqxfjord", SdApi.VideoBody(named, Seed).ToJsonString());
        var model = VideoFolders.ModelFor(@"D:\m\video", named);
        Assert.Equal(VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Ltx23, Checkpoint), model);
        Assert.DoesNotContain(VideoServer.Arguments(model, named, 1, "b.html"), a => a.Contains("Zqxfjord", StringComparison.Ordinal));

        // Only a checkpoint kind names one, and only inside its folder (never DOG.ai's copies' folder).
        Assert.Null(VideoRequests.For(VideoModelKind.Wan22Ti2v5B, Sentence, VideoQuality.Quick, PictureShape.Wide, checkpoint: Checkpoint).Checkpoint);
        Assert.Null(VideoKinds.I2vA14B.Request(Sentence, PictureShape.Wide, startFrame: Frame(), checkpoint: Checkpoint).Checkpoint);
        Assert.Contains(VideoKind.NoCheckpoint, VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide) with { Checkpoint = Checkpoint } is var five ? five.Problems() : []);
        foreach (var bad in new[] { @"..\Zqx.safetensors", @"C:\Zqx.safetensors", ".running/abc.safetensors", "Zqx.ckpt" })
            Assert.Contains(Ltx.PickCheckpoint, (LtxAsked() with { Checkpoint = bad }).Problems());
        // A request without one is the engine's as step 3 made it (the page always names one).
        Assert.Empty(LtxAsked().Problems());
        Assert.Equal(["Model"], ScreenNames.Names(Ltx.PickCheckpoint));
    }

    [Fact]
    public void An_ltx_try_keeps_its_checkpoint_and_a_kept_clip_puts_it_back()
    {
        var request = Ltx.Request(Sentence, PictureShape.Wide, Seed, Frame(), [new("Zqxtide.safetensors", 0.6)], Checkpoint);
        var made = new VideoTry(1, request, new VideoResult(TestWebm.Make(960, 640, 121, 3), 960, 640, 121, 24, Seed), TimeSpan.FromSeconds(80), 90);
        var kept = made.ToKeep();
        Assert.Empty(kept.Problems());
        Assert.Equal(Checkpoint, kept.Model);
        Assert.Equal(VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Ltx23, Checkpoint), kept.ModelIn(@"D:\m\video"));
        Assert.Equal(Checkpoint, kept.ToRequest().Checkpoint);
        // The 5B's and the 14B's clips name none.
        Assert.Null(new Clip { Kind = VideoModelKind.Wan22Ti2v5B, Model = VideoFiles.Wan22.Model }.ToRequest().Checkpoint);
        Assert.Null(new Clip { Kind = VideoModelKind.Wan22I2vA14B, Model = VideoKinds.LowNoiseFile }.ToRequest().Checkpoint);

        // Make one like this and Continue the clip carry it into the controls; the queue into each of its clips.
        Assert.Equal(Checkpoint, VideoLike.Of(kept).Like!.Controls.Checkpoint);
        Assert.Equal(Checkpoint, VideoContinue.Of(made, TestJpegs.Make(960, 640)).Next!.Controls.Checkpoint);
        Assert.Equal(Checkpoint, VideoContinue.Of(kept, TestJpegs.Make(960, 640)).Next!.Controls.Checkpoint);
        var queue = new VideoQueue();
        var (entry, problem) = queue.Add(Sentence, null, VideoQuality.Quick, PictureShape.Square, false, 2, VideoModelKind.Ltx23, null, @"sub\Zqxfjord ltx.safetensors");
        Assert.Null(problem);
        Assert.Equal(Checkpoint, entry!.Request().Checkpoint);
        Assert.Equal(Checkpoint, VideoFiles.For(entry.Request()).Model);
        Assert.Null(queue.Add(Sentence, null, VideoQuality.Quick, PictureShape.Square, false, 1, VideoModelKind.Wan22Ti2v5B, null, Checkpoint).Entry!.Checkpoint);
    }

    [Fact]
    public async Task Clips_of_two_checkpoints_are_never_joined_and_clips_of_one_are()
    {
        var engine = new FakeVideoEngine();
        var session = new VideoSession();
        var model = VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Ltx23, Checkpoint);
        var first = Ltx.Request(Sentence, PictureShape.Wide, 1, checkpoint: Checkpoint);
        var a = await session.MakeAsync(engine, model, first, VideoEstimate.For(first));

        async Task<VideoTry> ContinueWith(string checkpoint, long seed)
        {
            var next = VideoContinue.Of(a, TestJpegs.Make(960, 640, seed: (int)seed)).Next!;
            session.Hold(next.Frame);
            var request = Ltx.Request("The fox turns.", PictureShape.Wide, seed, session.Frame!.Bytes, checkpoint: checkpoint);
            return await session.MakeAsync(engine, VideoFolders.ModelFor(@"D:\m\video", request), request, VideoEstimate.For(request));
        }

        var other = await ContinueWith(OtherCheckpoint, 2);
        Assert.Equal(VideoPanels.JoinOtherCheckpoint, session.JoinProblem(other));
        Assert.Equal(VideoPanels.JoinOtherCheckpoint, Assert.Throws<InvalidOperationException>(() => session.Join(other)).Message);
        var same = await ContinueWith(Checkpoint, 3);
        Assert.Null(session.JoinProblem(same));
        var joined = session.Join(same);
        Assert.Equal((2, Checkpoint), (joined.Parts, joined.Request.Checkpoint));

        // A kept clip of another checkpoint is refused the same way.
        var keptA = a.ToKeep();
        keptA.Id = 7;
        var fromKept = VideoContinue.Of(keptA, TestJpegs.Make(960, 640, seed: 4)).Next!;
        session.Hold(fromKept.Frame);
        var afterKept = Ltx.Request("The fox turns.", PictureShape.Wide, 4, session.Frame!.Bytes, checkpoint: OtherCheckpoint);
        var c = await session.MakeAsync(engine, model, afterKept, VideoEstimate.For(afterKept));
        Assert.Equal(VideoPanels.JoinOtherCheckpoint, session.JoinProblem(c, keptA));
    }

    // ---- Remembered ----

    [Fact]
    public async Task The_checkpoint_chosen_is_remembered_with_the_model_and_nothing_else_is()
    {
        var documents = new MemoryDocumentStore();
        var choices = new VideoChoices(documents);
        await choices.SaveAsync(new VideoControls(Model: VideoModelKind.Ltx23, Checkpoint: Checkpoint));
        var again = new VideoChoices(documents);
        await again.LoadAsync();
        Assert.Equal((VideoModelKind.Ltx23, Checkpoint), (again.Controls.Model, again.Controls.Checkpoint));

        // Kept while another model is chosen (going back to LTX-2.3 goes back to it), and a request of that model never names it.
        await choices.SaveAsync(new VideoControls(Model: VideoModelKind.Wan22Ti2v5B, Checkpoint: Checkpoint));
        var other = new VideoChoices(documents);
        await other.LoadAsync();
        Assert.Equal((VideoModelKind.Wan22Ti2v5B, Checkpoint), (other.Controls.Model, other.Controls.Checkpoint));
        Assert.Null(VideoRequests.For(other.Controls.Model, Sentence, VideoQuality.Quick, PictureShape.Wide, checkpoint: other.Controls.Checkpoint).Checkpoint);
        // Only as a path inside its folder.
        foreach (var (model, checkpoint) in new[] { (VideoModelKind.Ltx23, @"..\Zqx.safetensors"), (VideoModelKind.Ltx23, ".running/a.safetensors"), (VideoModelKind.Ltx23, @"C:\Zqx.safetensors") })
        {
            await choices.SaveAsync(new VideoControls(Model: model, Checkpoint: checkpoint));
            var read = new VideoChoices(documents);
            await read.LoadAsync();
            Assert.Null(read.Controls.Checkpoint);
        }
    }

    [Fact]
    public async Task A_checkpoint_goes_by_the_owners_name_and_else_by_its_file()
    {
        var documents = new MemoryDocumentStore();
        var names = new VideoCheckpointNames(documents);
        Assert.Equal("Zqxfjord ltx", names.NameOf(Checkpoint));
        Assert.Null(names.Own(Checkpoint));
        var changed = 0;
        names.Changed += () => changed++;
        await names.SetAsync(@"sub\Zqxfjord ltx.safetensors", "  Night\tfox  ");
        Assert.Equal("Night fox", names.NameOf(Checkpoint));
        Assert.Equal(1, changed);
        var again = new VideoCheckpointNames(documents);
        await again.LoadAsync();
        Assert.Equal("Night fox", again.Own(Checkpoint));
        // Empty, or the file's own name, goes back to the file's.
        await names.SetAsync(Checkpoint, "Zqxfjord ltx");
        Assert.Null(names.Own(Checkpoint));
        await names.SetAsync(Checkpoint, "Night fox");
        await names.SetAsync(Checkpoint, "   ");
        Assert.Null(names.Own(Checkpoint));
        // Refused: too long, a path outside the folder.
        Assert.NotNull(VideoCheckpointNames.NameProblem(new string('a', VideoCheckpointNames.MaxName + 1)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => names.SetAsync(Checkpoint, new string('a', VideoCheckpointNames.MaxName + 1)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => names.SetAsync(@"..\Zqx.safetensors", "x"));

        // Named in a clip's facts and the queue's line: "LTX-2.3 (Night fox)".
        await names.SetAsync(Checkpoint, "Night fox");
        Assert.Equal("LTX-2.3 (Night fox)", VideoPanels.ModelName(Ltx, Checkpoint, names));
        Assert.Equal("LTX-2.3 (Zqxbrill)", VideoPanels.ModelName(Ltx, OtherCheckpoint, names));
        Assert.Equal("Wan 2.2 I2V 14B", VideoPanels.ModelName(VideoKinds.I2vA14B, null, names));
        var request = Ltx.Request(Sentence, PictureShape.Wide, Seed, checkpoint: Checkpoint);
        var made = new VideoTry(1, request, new VideoResult(TestWebm.Make(960, 640, 121, 3), 960, 640, 121, 24, Seed), TimeSpan.FromSeconds(80), 90);
        Assert.Contains("· LTX-2.3 (Night fox) ·", VideoPanels.Meta(made, null, names));
        Assert.Contains("· LTX-2.3 (Night fox) ·", VideoPanels.KeptMeta(made.ToKeep(), new DateTime(2026, 12, 11), null, names));
        var entry = new VideoQueue().Add(Sentence, null, VideoQuality.Quick, PictureShape.Wide, false, 1, VideoModelKind.Ltx23, null, Checkpoint).Entry!;
        Assert.Equal("LTX-2.3 (Night fox) · Wide · 5 s", QueueWords.Settings(entry, null, names));
        // The name is the owner's: a name that could look like markup is filled into a marked line as a value.
        Assert.Contains(@"Night \*fox\*", VideoPanels.CheckpointNotHere(@"Night *fox*"));
    }

    // ---- What can make a clip, and what the page says ----

    [Fact]
    public void Ltx_makes_clips_only_with_a_checkpoint_whose_copy_is_made()
    {
        var gemma = GemmaLook();
        Assert.True(gemma.Ready); // what the Models section shows: "Text encoder installed"
        Assert.False(VideoReady.CanMake(gemma, []));
        Assert.False(VideoReady.CanMake(gemma, [CheckpointOf(Checkpoint, LtxCopyState.Missing), CheckpointOf(OtherCheckpoint, LtxCopyState.Stale)]));
        Assert.False(VideoReady.CanMake(gemma, [CheckpointOf(Checkpoint, LtxCopyState.Ready, usable: false)]));
        Assert.True(VideoReady.CanMake(gemma, [CheckpointOf(Checkpoint, LtxCopyState.Missing), CheckpointOf(OtherCheckpoint, LtxCopyState.Ready)]));
        Assert.False(VideoReady.CanMake(GemmaLook(VideoFileStatus.Arriving), [CheckpointOf(Checkpoint, LtxCopyState.Ready)]));
        // Every usable checkpoint is listed, its copy made or not; the others are not.
        Assert.Equal([Checkpoint], VideoReady.Listed([CheckpointOf(Checkpoint, LtxCopyState.Missing), CheckpointOf("Zqxjunk.safetensors", LtxCopyState.Missing, usable: false)]).Select(c => c.Path));
        // A model with pinned files: its set alone.
        Assert.False(VideoReady.CanMake(VideoLook.Nothing(@"D:\m\video"), [CheckpointOf(Checkpoint, LtxCopyState.Ready)]));
    }

    [Fact]
    public void With_the_text_encoder_here_the_missing_line_points_to_where_checkpoints_are_copied()
    {
        var none = VideoKindDownloads.Missing([VideoLook.Nothing(null), VideoLook.Nothing(null, VideoModelKind.Wan22I2vA14B), GemmaLook()], 0);
        Assert.Equal((ModelsPlaces.VideoName, ModelsPlaces.Address(ModelsPlaces.Video)), (none.PlaceName, none.Address));
        Assert.Equal("LTX-2.3’s text encoder is here. Making clips with it requires a checkpoint you add. Where to put one is in", none.Text);
        var one = VideoKindDownloads.Missing([VideoLook.Nothing(null), GemmaLook()], 1);
        Assert.Equal("DOG.ai makes clips from its own copy of your LTX-2.3 checkpoint, and that copy isn’t made yet. Make it in", one.Text);
        Assert.Contains("none of your LTX-2.3 checkpoints has one yet", VideoKindDownloads.Missing([GemmaLook()], 2).Text);
        // A set being downloaded is said first, and without the text encoder the line is the one of before.
        Assert.Equal(ModelsPlaces.GetVideoName, VideoKindDownloads.Missing([GemmaLook(VideoFileStatus.Arriving)], 1).PlaceName);
        Assert.Equal("Making clips requires a video model. Get one in", VideoKindDownloads.Missing([VideoLook.Nothing(null), VideoLook.Nothing(null, VideoModelKind.Ltx23)]).Text);
    }

    [Fact]
    public void Before_draw_the_page_says_what_a_checkpoints_copy_still_needs()
    {
        Assert.Null(LtxWords.BeforeDraw(LtxCopyState.Ready, copyingThis: false, 0));
        Assert.Equal(LtxCheckpoints.NotCopied + " Press **Make the copy** in", LtxWords.BeforeDraw(LtxCopyState.Missing, false, 0));
        Assert.Equal(LtxCheckpoints.Stale + " Press **Make the copy** in", LtxWords.BeforeDraw(LtxCopyState.Stale, false, 0));
        Assert.Equal("DOG.ai is making its copy of this checkpoint (42%). **Draw** can be pressed once it’s made.", LtxWords.BeforeDraw(LtxCopyState.Missing, copyingThis: true, 42));
        Assert.Equal(["Make the copy"], ScreenNames.Names(LtxWords.BeforeDraw(LtxCopyState.Missing, false, 0)!));

        // The page: the line, its link to where the copy is made, and Draw off while it is shown.
        var page = PageUi("Pages", "VideoMake.razor");
        Assert.Contains("<Warn id=\"video-ltx-copy\" role=\"status\" data-state=\"@CopyState\"><Marked Text=\"@CopyLine\" />", page);
        Assert.Contains("<a class=\"link-text\" href=\"@ModelsPlaces.Address(ModelsPlaces.Video)\">@ModelsPlaces.VideoName</a>", page);
        Assert.Contains(".Concat(CopyWhy is { } copy ? [copy] : [])", page);
        Assert.Contains(": CopyWhy is { } copy ? copy", page);
        Assert.Contains("<Hint id=\"video-ltx-copying\" role=\"status\">@LtxWords.CopyingAnother</Hint>", page);
        // DOG.ai never makes a copy by itself: nothing on the Video page starts one.
        Assert.DoesNotContain("Copier.Start(", page);
        // The page follows the copy (its percentage) and reads the folder again when one ends.
        Assert.Contains("Copier.Changed += Refresh;", page);
        Assert.Contains("Copier.Finished += OnCopied;", page);
        // A clip of another checkpoint does not start warm.
        Assert.Contains("SameOrNone(VideoProgram.LastMadeCheckpoint, request.Checkpoint)", page);
    }

    [Fact]
    public void The_model_line_says_what_ltx_is_and_never_the_14bs_words()
    {
        Assert.Equal("Makes a clip from a sentence, or from a sentence and a first frame, with the checkpoint chosen.", VideoPanels.ModelAbout(VideoModelKind.Ltx23));
        var more = VideoPanels.ModelMore(VideoModelKind.Ltx23);
        Assert.Contains("eight steps", more);
        Assert.Contains("LoRAs made for LTX-2", more);
        Assert.DoesNotContain("four", more);
        Assert.DoesNotContain("Wan", more);
        Assert.Equal("Makes a clip from a first frame and a sentence, in four steps.", VideoPanels.ModelAbout(VideoModelKind.Wan22I2vA14B));
        Assert.Equal("Clips are 2 to 15 seconds long, at 24 frames a second, with or without sound.", VideoPanels.AboutClipsOf(VideoModelKind.Ltx23));
        Assert.Equal("LTX-2.3 requires a checkpoint you add. Where to put one is in", VideoPanels.NoCheckpoint(Ltx));
        Assert.Equal(VideoPanels.JoinOtherCheckpoint, "The clip before was made with another checkpoint. Only clips of the same checkpoint can be joined.");
    }

    [Fact]
    public void Each_checkpoint_is_listed_by_itself_and_named_on_its_row_in_models()
    {
        var page = PageUi("Pages", "VideoMake.razor");
        Assert.Contains("<optgroup label=\"@ck.Title\">", page);
        Assert.Contains("<option value=\"@ChoiceValue(m, c.Path)\" data-checkpoint=\"@c.Path\"", page);
        Assert.Contains("<Warn id=\"video-kind-untried\">@Kind.Untried</Warn>", page);
        Assert.Contains("var model = VideoFolders.ModelFor(_root, request);", page);
        Assert.Contains("Queue.Add(Session.Sentence, Session.Frame, Quality, Shape, _controls.Faster, _addTimes, Model, _loras, Checkpoint, Seconds, SoundOn);", page);
        var row = PageUi("Components", "Models", "LtxCheckpointsHere.razor");
        Assert.Contains("<span class=\"ltx-name\">@Names.NameOf(file.Path)</span>", row);
        Assert.Contains("id=\"ltx-own-name\"", row);
        Assert.Contains("data-act=\"name\"", row);
        // The names are kept beside the checkpoints and loaded at start.
        Assert.Contains("VideoCheckpointNames>().LoadAsync()", File.ReadAllText(Path.Combine(SolutionRoot(), "src", "DogAI.App", "App.xaml.cs")));
    }
}
