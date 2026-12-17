using DogAI.Core.Images;
using DogAI.Core.Settings;
using DogAI.Core.Text;
using DogAI.Core.Video;

namespace DogAI.Tests;

/// <summary>
/// M41 step 4: the Length group on the Video page and the length everywhere else a clip is shown (its facts, its
/// tile, its file's name, the queue's line, the notes after Make one like this and Continue the clip), and the words
/// that said "five seconds" before a clip could be any other length.
/// </summary>
public sealed class VideoLengthScreenTests
{
    private const string Sentence = "A fox runs through the snow.";

    private static string Page(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "src", "DogAI.UI", relative.Replace('/', Path.DirectorySeparatorChar)));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("DogAI.sln");
    }

    [Fact]
    public void The_length_group_sits_right_under_the_model_and_says_its_value_in_words()
    {
        var ids = VideoPanels.Folds.Select(f => f.Id).ToList();
        Assert.Equal(1, ids.IndexOf(VideoPanels.LengthGroup));
        Assert.Equal(VideoPanels.Model, ids[0]);
        Assert.Equal("Length", VideoPanels.Title(VideoPanels.LengthGroup));
        Assert.True(VideoPanels.OpensByDefault(VideoPanels.LengthGroup));
        Assert.Equal("8 seconds", VideoPanels.SecondsWords(8));
        Assert.Equal("1 second", VideoPanels.SecondsWords(1));

        // Its changed dot: five seconds, the length of every clip before M41, is the default.
        Assert.False(ChangedMark.Length(VideoLengths.Default));
        Assert.True(ChangedMark.Length(8));
        Assert.Equal("5 seconds", ChangedMark.LengthDefault);
    }

    [Fact]
    public void The_slider_runs_over_the_models_own_lengths_and_says_the_seconds_not_its_place()
    {
        var page = Page("Pages/VideoMake.razor");
        Assert.Contains("type=\"range\"", page);
        Assert.Contains("id=\"video-length-pick\"", page);
        Assert.Contains("@key=\"Model\"", page);
        Assert.Contains("max=\"@(Lengths.Count - 1)\"", page);
        Assert.Contains("aria-valuetext=\"@VideoPanels.SecondsWords(Seconds)\"", page);
        Assert.Contains("VideoLengths.For(Model)", page);
        Assert.Contains("id=\"video-length-value\"", page);
        Assert.Contains("id=\"video-length-time\"", page);
        Assert.Contains("id=\"video-length-pieces\"", page);
        Assert.Contains("id=\"video-length-making\"", page);
        // The quality's line is the estimate of the length chosen, not of five seconds.
        Assert.Contains("VideoPanels.Blurb(Quality, Shape, _controls.Faster, Seconds)", page);
        Assert.DoesNotContain("VideoPanels.Blurb(Quality, Shape, _controls.Faster)<", page);
    }

    [Fact]
    public async Task A_length_set_for_a_model_that_isnt_the_choice_never_makes_it_the_choice()
    {
        // The page shows another model when the chosen one's files are not here (from the review): the slider keeps the
        // length for the model shown, and the chosen model, checkpoint and their lengths stay as they were.
        var choices = new VideoChoices();
        await choices.SaveAsync(new VideoControls(VideoQuality.Quick, PictureShape.Wide, null, false, VideoModelKind.Wan22I2vA14B, null, 12));
        await choices.SetSecondsAsync(VideoModelKind.Wan22Ti2v5B, 3);
        Assert.Equal(VideoModelKind.Wan22I2vA14B, choices.Controls.Model);
        Assert.Equal(12, choices.Controls.Seconds);
        Assert.Equal(3, choices.SecondsFor(VideoModelKind.Wan22Ti2v5B));
        Assert.Equal(12, choices.SecondsFor(VideoModelKind.Wan22I2vA14B));
        // For the model chosen it is the controls' own length; a length the model doesn't offer is held to one it does.
        await choices.SetSecondsAsync(VideoModelKind.Wan22I2vA14B, 9);
        Assert.Equal(8, choices.Controls.Seconds);
        await choices.SetSecondsAsync(VideoModelKind.Wan22Ti2v5B, 5);
        Assert.Equal(5, choices.SecondsFor(VideoModelKind.Wan22Ti2v5B));

        // The page saves once, when the slider is let go (or a key moves it), and never with the model shown as the choice.
        var page = Page("Pages/VideoMake.razor");
        Assert.Contains("@oninput=\"ShowLength\" @onchange=\"SaveLengthAsync\"", page);
        Assert.Contains("else await Choices.SetSecondsAsync(Model, seconds);", page);
        Assert.DoesNotContain("_controls with { Model = Model, Checkpoint = Checkpoint ?? _controls.Checkpoint, Seconds", page);
    }

    [Fact]
    public void A_length_made_in_pieces_has_a_line_of_its_own_and_its_piece_while_it_runs()
    {
        var line = VideoPanels.PiecesLine(3);
        Assert.Equal("DOG.ai makes it in 3 pieces and joins them. The picture can soften a little at each join.", line);
        Assert.True(line.Length <= 90);
        Assert.Equal("DOG.ai is making piece 2 of 3.", VideoPanels.MakingPiece((2, 3)));
    }

    [Theory]
    [InlineData(VideoModelKind.Wan22Ti2v5B, "Clips are 2 to 5 seconds long, at 24 frames a second, without sound.", "It makes clips of 2 to 5 seconds.")]
    [InlineData(VideoModelKind.Wan22I2vA14B, "Clips are 2 to 15 seconds long, at 16 frames a second, without sound.",
        "It makes clips of 2 to 15 seconds. Clips up to 5 seconds are made in one go, and longer ones in pieces that DOG.ai joins.")]
    [InlineData(VideoModelKind.Ltx23, "Clips are 2 to 15 seconds long, at 24 frames a second, with or without sound.",
        "It makes clips of 2 to 15 seconds. Clips up to 8 seconds are made in one go, and longer ones in pieces that DOG.ai joins.")]
    public void About_clips_and_the_model_line_say_the_models_lengths(VideoModelKind model, string about, string lengths)
    {
        Assert.Equal(about, VideoPanels.AboutClipsOf(model));
        Assert.Equal(lengths, VideoPanels.LengthsOf(model));
        Assert.Contains(lengths, VideoPanels.ModelMore(model));
        Assert.DoesNotContain("five seconds", VideoPanels.ModelMore(model), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(VideoPanels.AboutClipsOf(VideoModelKind.Wan22Ti2v5B), VideoPanels.AboutClips);
    }

    [Fact]
    public void Every_models_description_says_its_lengths_from_the_table()
    {
        Assert.StartsWith($"Clips of {VideoPanels.LengthRange(VideoModelKind.Wan22Ti2v5B)} ", VideoDownloads.Blurb);
        foreach (var kind in VideoKinds.All)
            Assert.StartsWith($"Clips of {VideoPanels.LengthRange(kind.Kind)} ", kind.Blurb);
        Assert.DoesNotContain("Five-second", VideoDownloads.Blurb);
    }

    [Fact]
    public void No_word_on_screen_says_five_seconds_or_fifteen_anymore()
    {
        // VideoWriter's "five seconds" goes to the chat model and was chosen by a trial: it stays (and is not checked here).
        var said = new[]
        {
            VideoPanels.LikeTitle(2), VideoPanels.LikeTitle(3, VideoModelKind.Wan22I2vA14B), VideoPanels.JoinTooMany(4),
            VideoPanels.AboutClips, VideoPanels.AboutClipsOf(VideoModelKind.Ltx23),
        };
        foreach (var words in said)
        {
            Assert.DoesNotContain("five seconds", words, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("(15 seconds)", words);
        }
        Assert.Equal("A video holds at most 3 clips, and these together would be 4. The clip can still be saved and continued by itself.", VideoPanels.JoinTooMany(4));
        Assert.Contains("Generate makes a clip like its last one", VideoPanels.LikeTitle(2));
    }

    [Fact]
    public void A_file_is_named_by_its_length_unless_it_is_five_seconds_or_joined_by_hand()
    {
        Assert.Equal("video-123.webm", VideoPanels.FileName(123, 1));
        Assert.Equal("video-123.webm", VideoPanels.FileName(123, 1, false, 5.0));
        Assert.Equal("video-123-8s.webm", VideoPanels.FileName(123, 1, false, 8.0));
        Assert.Equal("video-123-2s.webm", VideoPanels.FileName(123, 1, false, 2.0));
        Assert.Equal("video-123-15s.webm", VideoPanels.FileName(123, 3, true, 15.0));
        Assert.Equal("video-123-6s.webm", VideoPanels.FileName(123, 2, true, 6.0));
        Assert.Equal("video-123-joined.webm", VideoPanels.FileName(123, 2, false, 10.0));
        // A 14B video of 7 seconds canceled after its first piece (57 frames at 16 a second) plays 3.5 s, as its tile says.
        Assert.Equal("video-123-3.5s.webm", VideoPanels.FileName(123, 1, false, 56 / 16.0));
        Assert.Equal("3.5 s", VideoPanels.TileLength(1, 56 / 16.0));
    }

    [Fact]
    public void A_tile_shows_any_length_but_five_seconds_of_one_part()
    {
        Assert.Null(VideoPanels.TileLength(1, 5.0));
        Assert.Equal("8 s", VideoPanels.TileLength(1, 8.0));
        Assert.Equal("2 s", VideoPanels.TileLength(1, 2.0));
        Assert.Equal("10 s", VideoPanels.TileLength(2, 10.0));
        Assert.Equal("6 s", VideoPanels.TileLength(2, 6.0));
    }

    [Fact]
    public void A_video_in_pieces_says_its_whole_seconds_and_its_pieces_where_its_facts_are_shown()
    {
        // The 14B's 6 seconds: two pieces of 49 frames at 16 a second, 97 frames in all. Its frame count would say "6.1 s".
        var first = VideoRequests.For(VideoModelKind.Wan22I2vA14B, Sentence, VideoQuality.Quick, PictureShape.Wide, 7, null, false, null, null, 6);
        var second = first with { Seed = 8 };
        var made = new VideoTry(3, first, new VideoResult(TestWebm.Make(960, 640, 97, 3), 960, 640, 97, 16, 7), TimeSpan.FromSeconds(120), 130,
            Parts: 2, LastPiece: second, Asked: 2);
        Assert.True(made.InPieces);
        Assert.Equal(6.0, made.Played);
        Assert.Equal("Try 3 · 960 × 640 · 6 s · in 2 pieces · Wan 2.2 I2V 14B · seed 7 · made in 2 min 0 s", VideoPanels.Meta(made));
        var kept = made.ToKeep();
        Assert.Equal(6.0, kept.Played);
        Assert.StartsWith("960 × 640 · 6 s · in 2 pieces · Wan 2.2 I2V 14B · seed 7 · ", VideoPanels.KeptMeta(kept, new DateTime(2026, 12, 13, 9, 0, 0)));
        Assert.Equal("video-7-6s.webm", VideoPanels.FileName(kept.Seed, kept.Parts, kept.InPieces, kept.Played));

        // A five-second 14B clip says 5 s (its first frame to its last), as the slider names it.
        var five = new VideoTry(1, first with { Frames = 81 }, new VideoResult(TestWebm.Make(960, 640, 81, 3), 960, 640, 81, 16, 7), TimeSpan.FromSeconds(80), 85);
        Assert.Contains(" · 5 s · ", VideoPanels.Meta(five));
        Assert.Null(VideoPanels.TileLength(five.Parts, five.Played));
    }

    [Fact]
    public void The_queues_line_says_each_entrys_length()
    {
        var queue = new VideoQueue();
        var (entry, problem) = queue.Add(Sentence, null, VideoQuality.Quick, PictureShape.Wide, false, 1, VideoModelKind.Ltx23, null, null, 15);
        Assert.Null(problem);
        Assert.Equal("LTX-2.3 · Wide · 15 s", QueueWords.Settings(entry!));
        var (three, _) = queue.Add(Sentence, null, VideoQuality.Quick, PictureShape.Tall, true, 1, VideoModelKind.Wan22Ti2v5B, null, null, 3);
        Assert.Equal("Quick · Tall · Faster · 3 s", QueueWords.Settings(three!));
    }

    [Fact]
    public void Continue_the_clip_says_the_next_clips_length_when_it_isnt_five_seconds()
    {
        var frame = TestJpegs.Make(960, 640);
        var request = VideoRequests.For(VideoModelKind.Wan22I2vA14B, Sentence, VideoQuality.Quick, PictureShape.Wide, 7, null, false, null, null, 10);
        var made = new VideoTry(2, request, new VideoResult(TestWebm.Make(960, 640, 161, 3), 960, 640, 161, 16, 7), TimeSpan.FromSeconds(180), 180,
            Parts: 2, LastPiece: request with { Seed = 8 }, Asked: 2);
        var (next, problem) = VideoContinue.Of(made, frame);
        Assert.Null(problem);
        Assert.Equal(10, next!.Controls.Seconds);
        var note = ScreenNames.Plain(VideoPanels.Continued(next, true));
        Assert.Contains("The next clip is 10 seconds long. Change that under Length.", note);
        // When the page held it to another model's lengths (the 14B's files gone, the 5B here), the length set is said.
        Assert.DoesNotContain("10 seconds", VideoPanels.Continued(next, true, VideoModelKind.Wan22Ti2v5B, null, null, 5));
        Assert.Contains("The next clip is 3 seconds long.", ScreenNames.Plain(VideoPanels.Continued(next, true, VideoModelKind.Wan22Ti2v5B, null, null, 3)));

        var five = new VideoTry(1, request with { Frames = 81 }, new VideoResult(TestWebm.Make(960, 640, 81, 3), 960, 640, 81, 16, 7), TimeSpan.FromSeconds(80), 85);
        var (fiveNext, _) = VideoContinue.Of(five, frame);
        Assert.DoesNotContain("seconds long", VideoPanels.Continued(fiveNext!, true));
    }

    [Fact]
    public void Make_one_like_this_names_the_length_and_says_when_it_put_the_nearest_back()
    {
        var controls = new VideoControls(VideoQuality.Quick, PictureShape.Wide, null, false, VideoModelKind.Ltx23, null, 8);
        var like = new VideoLike(Sentence, controls, null, 2, 9, null, InPieces: true, SameLength: false);
        var note = ScreenNames.Plain(VideoPanels.PutBack(like, true));
        Assert.Contains("sentence, model and shape are back", note);
        Assert.Contains("Length is set to 8 seconds, the nearest length this model makes.", note);
        Assert.DoesNotContain("for the same clip", note);

        var same = like with { SameLength = true };
        Assert.DoesNotContain("nearest length", VideoPanels.PutBack(same, true));
    }

    [Fact]
    public void The_quality_line_is_the_estimate_of_the_length_chosen()
    {
        var five = VideoPanels.Blurb(VideoQuality.Quick, PictureShape.Wide);
        Assert.Equal(five, VideoPanels.Blurb(VideoQuality.Quick, PictureShape.Wide, false, VideoLengths.Default));
        var two = VideoPanels.Blurb(VideoQuality.Quick, PictureShape.Wide, false, 2);
        Assert.NotEqual(five, two);
        Assert.StartsWith("Smaller, with the fast decoder: ", two);
    }
}
