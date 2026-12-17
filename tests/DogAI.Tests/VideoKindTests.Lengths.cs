using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Video;
using DogAI.Engine.Images;
using DogAI.Engine.Video;

namespace DogAI.Tests;

/// <summary>
/// What the engine is asked for at another length than five seconds (M41 step 2), and how the fast decoder is told to
/// cut a clip it cannot turn into frames at once: in space, never in time.
/// </summary>
public partial class VideoKindTests
{
    private const string Tiles =
        "\"vae_tiling_params\":{\"enabled\":true,\"temporal_tiling\":false,\"tile_size_w\":0,\"tile_size_h\":0,\"target_overlap\":0.5,\"rel_size_w\":0,\"rel_size_h\":0,\"extra_tiling_args\":\"\"}";

    private static VideoRequest FiveB(int seconds = 5, VideoQuality quality = VideoQuality.Quick, byte[]? frame = null, bool faster = false, IReadOnlyList<VideoLora>? loras = null) =>
        VideoRequests.For(VideoModelKind.Wan22Ti2v5B, Sentence, quality, PictureShape.Wide, Seed, frame, faster, loras, seconds: seconds);

    private static VideoRequest OfKind(VideoModelKind model, int seconds, byte[]? frame = null) =>
        VideoRequests.For(model, Sentence, VideoQuality.Quick, PictureShape.Wide, Seed, frame, checkpoint: model == VideoModelKind.Ltx23 ? "made-up.safetensors" : null, seconds: seconds);

    /// <summary>The 5B's two-second clip, written out: the five-second body of M20 with 49 frames.</summary>
    private static string FiveBTwoSeconds =>
        "{\"prompt\":\"A fox runs through the snow.\",\"negative_prompt\":\"" + Negative + "\",\"width\":960,\"height\":640,\"seed\":4000000123," +
        "\"video_frames\":49,\"fps\":24,\"sample_params\":{\"sample_method\":\"euler\",\"sample_steps\":20,\"guidance\":{\"txt_cfg\":5},\"flow_shift\":5}," +
        "\"output_format\":\"webm\",\"output_compression\":70,\"preview\":\"none\",\"preview_interval\":4}";

    [Fact]
    public void Another_length_changes_the_number_of_frames_in_a_body_and_nothing_else()
    {
        Assert.Equal(FiveBTwoSeconds, SdApi.VideoBody(FiveB(2), Seed).ToJsonString());
        // Every length of every model: the five-second body (pinned whole where it always was), with its own frames.
        var frame = Frame();
        foreach (var (model, at, was) in new[]
        {
            (VideoModelKind.Wan22Ti2v5B, FiveB(), 121), (VideoModelKind.Wan22I2vA14B, OfKind(VideoModelKind.Wan22I2vA14B, 5, frame), 81), (VideoModelKind.Ltx23, OfKind(VideoModelKind.Ltx23, 5), 121),
        })
            foreach (var length in VideoLengths.For(model))
            {
                var request = model == VideoModelKind.Wan22Ti2v5B ? FiveB(length.Seconds) : OfKind(model, length.Seconds, at.StartFrame);
                Assert.Empty(request.Problems());
                Assert.Equal(SdApi.VideoBody(at, Seed).ToJsonString().Replace($"\"video_frames\":{was},", $"\"video_frames\":{length.Frames},"), SdApi.VideoBody(request, Seed).ToJsonString());
            }
        // The 14B's piece of 65 frames (eight seconds is two of them) and LTX-2.3's longest, whole.
        Assert.Equal(KindBody(Base64(frame)).Replace("\"video_frames\":81", "\"video_frames\":65"), SdApi.VideoBody(OfKind(VideoModelKind.Wan22I2vA14B, 8, frame), Seed).ToJsonString());
        Assert.Equal(LtxBody().Replace("\"video_frames\":121", "\"video_frames\":193"), SdApi.VideoBody(OfKind(VideoModelKind.Ltx23, 8), Seed).ToJsonString());
        // Five seconds said or not said are one request.
        Assert.Equal(VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide, Seed), FiveB());
        Assert.Equal(LtxAsked() with { Checkpoint = "made-up.safetensors" }, OfKind(VideoModelKind.Ltx23, 5));
    }

    [Fact]
    public void Another_length_changes_no_start_list()
    {
        const string root = @"D:\m\video";
        var five = VideoFolders.ModelFor(root, VideoFiles.Wan22);
        Assert.Equal(VideoServer.Arguments(five, FiveB(), 1, "b.html"), VideoServer.Arguments(five, FiveB(2), 1, "b.html"));
        foreach (var kind in new[] { VideoModelKind.Wan22I2vA14B, VideoModelKind.Ltx23 })
        {
            string[] List(int seconds) => [.. VideoServer.Arguments(VideoFolders.ModelFor(root, OfKind(kind, seconds, Frame())), OfKind(kind, seconds, Frame()), 1, "b.html", "16")];
            foreach (var length in VideoLengths.For(kind)) Assert.Equal(List(5), List(length.Seconds));
        }
    }

    [Fact]
    public void A_5B_clip_given_a_plan_asks_for_its_frames_to_be_cut_in_space_and_on_the_whole_card_asks_for_nothing_new()
    {
        string Body(VideoRequest r, bool planned) => SdApi.VideoBody(r, Seed, planned).ToJsonString();
        var frame = Frame();
        VideoLora[] lora = [new("Fernwick five.safetensors", 0.6)];

        // On the whole card: the bodies of before, pinned in VideoSecondRoundTests and above.
        foreach (var r in new[] { FiveB(), FiveB(2), FiveB(frame: frame), FiveB(faster: true), FiveB(loras: lora), FiveB(quality: VideoQuality.Better) })
        {
            Assert.DoesNotContain("tiling", Body(r, false));
            Assert.Equal(SdApi.VideoBody(r, Seed).ToJsonString(), Body(r, false));
        }
        // By a plan: one part more, after the first frame and before what Faster and a LoRA add.
        Assert.Equal(Body(FiveB(), false)[..^1] + "," + Tiles + "}", Body(FiveB(), true));
        Assert.Equal(FiveBTwoSeconds[..^1] + "," + Tiles + "}", Body(FiveB(2), true));
        Assert.Equal(Body(FiveB(frame: frame), false)[..^1] + "," + Tiles + "}", Body(FiveB(frame: frame), true));
        Assert.Equal(Body(FiveB(), false)[..^1] + "," + Tiles + ",\"cache_mode\":\"dbcache\",\"cache_option\":\"Fn=8,Bn=0,threshold=0.08,warmup=8\"," +
            "\"lora\":[{\"path\":\"Fernwick five.safetensors\",\"multiplier\":0.6,\"is_high_noise\":false}]}", Body(FiveB(faster: true, loras: lora), true));
        // Better's decoder works in pieces by itself; the 14B always says it; LTX-2.3 cuts in time without a jump.
        foreach (var r in new[] { FiveB(quality: VideoQuality.Better), OfKind(VideoModelKind.Wan22I2vA14B, 5, frame), OfKind(VideoModelKind.Ltx23, 8) })
            Assert.Equal(Body(r, false), Body(r, true));
    }

    [Fact]
    public async Task The_video_engine_is_told_so_by_the_plan_it_was_started_with()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        using var http = new DogAI.Engine.LoopbackHttp();
        using var server = new VideoServer(http, new SdServerLocator(paths), paths);
        var small = new VideoRequest(Sentence, 832, 480, Seed: 5, Frames: 33, Steps: 2);
        var (free, planned) = (new FakeVideoSd(), new FakeVideoSd());
        await server.MakeWithAsync(VideoApiTests.Api(free), small, null, default);
        await server.MakeWithAsync(VideoApiTests.Api(planned), small, null, default, planned: true);
        Assert.Null(free.Started[0]["vae_tiling_params"]);
        Assert.False((bool)planned.Started[0]["vae_tiling_params"]!["temporal_tiling"]!);

        // What makes it so: any plan but the whole card's, the one the program itself is started with.
        Assert.Equal("-3", VideoMemory.WholeCardPlan);
        Assert.Equal("-3", VideoMemory.EnginePlan(23 * Gb, FiveB()));
        Assert.Equal("-3", VideoMemory.EnginePlan(null, FiveB()));
        Assert.NotEqual("-3", VideoMemory.EnginePlan(15 * Gb, FiveB()));
        var source = File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.Engine", "Video", "VideoServer.cs"));
        Assert.Contains("var plan = VideoMemory.EnginePlan(cardFreeBytes, request, freeRamBytes);", source);
        Assert.Contains("StartAsync(model, request, plan, ct)", source);
        Assert.Contains("planned: plan != VideoMemory.WholeCardPlan, model)", source);
    }

    [Fact]
    public void A_model_is_asked_for_no_more_frames_than_its_longest_piece_and_the_refusal_says_how_many()
    {
        Assert.Equal((121, 81, 193), (VideoLengths.MaxFrames(VideoModelKind.Wan22Ti2v5B), VideoLengths.MaxFrames(VideoModelKind.Wan22I2vA14B), VideoLengths.MaxFrames(VideoModelKind.Ltx23)));
        foreach (var (request, most, over) in new[]
        {
            (FiveB(), 121, 125), (OfKind(VideoModelKind.Wan22I2vA14B, 5, Frame()), 81, 85), (OfKind(VideoModelKind.Ltx23, 5), 193, 201),
        })
        {
            Assert.Empty((request with { Frames = most }).Problems());
            Assert.Contains($"A video has between 5 and {most} frames.", (request with { Frames = over }).Problems());
        }
        // LTX-2.3 takes one more than a multiple of eight; the two Wan models one more than a multiple of four.
        Assert.Contains("For LTX-2.3 the number of frames must be one more than a multiple of 8.", (OfKind(VideoModelKind.Ltx23, 5) with { Frames = 125 }).Problems());
        Assert.Empty((OfKind(VideoModelKind.Wan22I2vA14B, 5, Frame()) with { Frames = 57 }).Problems());
    }

    // ---- What the pinned engine says while it works ----

    /// <summary>What the page says for a run of the engine's reports ("stage/pass" or "stage/pass/step/steps"), each thing once.</summary>
    private static List<string> Said(VideoRequest request, string reports, out List<double> bar)
    {
        var names = new SdApi.VideoStageNames();
        var experts = VideoExpertSteps.For(request);
        var estimate = VideoEstimate.For(request);
        var said = new List<string>();
        bar = [];
        foreach (var report in reports.Split(' '))
        {
            var p = report.Split('/');
            int? N(int i) => p.Length > i ? int.Parse(p[i]) : null;
            var now = names.Of(new VideoProgress(p[0], N(2), N(3), Pass: N(1)));
            now = experts?.Of(now) ?? now;
            if (said.Count == 0 || said[^1] != VideoPanels.Doing(now)) said.Add(VideoPanels.Doing(now));
            bar.Add(VideoBar.Share(estimate, VideoBar.PartOf(now.Stage), now.Step, now.TotalSteps, 0));
        }
        return said;
    }

    [Fact]
    public void The_pinned_engines_new_stages_are_said_in_the_words_there_are_and_the_bar_does_not_go_back()
    {
        // As master-1221 reported them in the app (M38 step 6's recordings): a 5B clip,
        Assert.Equal(["Getting ready…", "Reading the model and the sentence…", "Drawing, step 1 of 20", "Drawing, step 2 of 20", "Turning it into frames…", "Writing the video…"],
            Said(FiveB(), "executing/0 loading/0 preparing/1 loading/1 sampling/1/1/20 sampling/1/2/20 vae_decode/1 loading/1 encoding/1", out var bar));
        Assert.Equal(bar.Order(), bar);
        // a 14B clip whose experts are on the card,
        var two = OfKind(VideoModelKind.Wan22I2vA14B, 5, Frame());
        Assert.Equal(["Getting ready…", "Reading the first frame…", "Reading the model and the sentence…", "Drawing, step 1 of 4", "Drawing, step 2 of 4", "Drawing, step 3 of 4", "Turning it into frames…", "Writing the video…"],
            Said(two, "waiting/0 vae_encode/0 tiling/0 loading/0 preparing/1 loading/1 sampling/1/1/2 loading/2 sampling/2/1/2 tiling/2 encoding/2", out bar));
        Assert.Equal(bar.Order(), bar);
        // and one whose experts are brought to the card piece by piece, whose steps are never reported.
        Assert.Equal(["Getting ready…", "Reading the first frame…", "Reading the model and the sentence…", "Drawing, step 2 of 4", "Turning it into frames…", "Writing the video…"],
            Said(two, "waiting/0 preparing/0 tiling/0 loading/0 loading/1 loading/1 loading/2 loading/2 tiling/2 encoding/2", out bar));
        Assert.Equal(bar.Order(), bar);
        // LTX-2.3, and pieces of the model read between two steps: the step stays.
        Assert.Equal(["Getting ready…", "Reading the model and the sentence…", "Drawing, step 1 of 8", "Drawing, step 2 of 8", "Turning it into frames…", "Writing the video…"],
            Said(OfKind(VideoModelKind.Ltx23, 5), "waiting/0 loading/0 loading/1 sampling/1/1/8 loading/1 sampling/1/2/8 loading/1 vae_decode/1 loading/1 encoding/1", out bar));
        Assert.Equal(bar.Order(), bar);
        Assert.DoesNotContain("Working…", Said(two, "executing/0 tiling/0 loading/0 loading/1 tiling/2", out _));
        // The earlier build's stages are passed on as they came.
        var names = new SdApi.VideoStageNames();
        foreach (var stage in new[] { VideoStages.Preparing, VideoStages.ReadingFrame, VideoStages.ReadingSentence, VideoStages.Drawing, VideoStages.Preparing, VideoStages.Drawing, VideoStages.Decoding, VideoStages.Encoding })
        {
            var p = new VideoProgress(stage, stage == VideoStages.Drawing ? 1 : null, stage == VideoStages.Drawing ? 2 : null);
            Assert.Same(p, names.Of(p));
        }
    }

    // ---- The estimate (M41 step 3: measured in the app) ----

    /// <summary>
    /// Whole clips in the app on the pinned engine, 2026-12-12, from pressing Draw to the clip (two or more of each;
    /// the mean): 21.5 GB of the card free, 64 GB of RAM, the files still in Windows' memory.
    /// </summary>
    public static TheoryData<VideoModelKind, int, bool, double> Measured => new()
    {
        { VideoModelKind.Wan22Ti2v5B, 2, false, 48 }, { VideoModelKind.Wan22Ti2v5B, 3, false, 71 },
        { VideoModelKind.Wan22Ti2v5B, 4, false, 96 }, { VideoModelKind.Wan22Ti2v5B, 5, false, 122 },
        { VideoModelKind.Wan22I2vA14B, 2, true, 39.5 }, { VideoModelKind.Wan22I2vA14B, 3, true, 54.5 },
        { VideoModelKind.Wan22I2vA14B, 4, true, 70 }, { VideoModelKind.Wan22I2vA14B, 5, true, 90.5 },
        { VideoModelKind.Ltx23, 2, true, 93 }, { VideoModelKind.Ltx23, 3, true, 113 }, { VideoModelKind.Ltx23, 4, true, 135 },
        { VideoModelKind.Ltx23, 5, true, 155 }, { VideoModelKind.Ltx23, 6, true, 183 }, { VideoModelKind.Ltx23, 7, true, 199 }, { VideoModelKind.Ltx23, 8, true, 200 },
        { VideoModelKind.Ltx23, 2, false, 71 }, { VideoModelKind.Ltx23, 5, false, 106 }, { VideoModelKind.Ltx23, 8, false, 133 },
    };

    [Theory]
    [MemberData(nameof(Measured))]
    public void The_estimate_is_within_a_tenth_of_what_the_app_took_at_every_length(VideoModelKind model, int seconds, bool frame, double took)
    {
        var request = VideoKinds.Of(model) is null ? FiveB(seconds) : OfKind(model, seconds, frame ? Frame() : null);
        var said = VideoEstimate.For(request, warm: true).Total;
        Assert.InRange(said, took * 0.9, took * 1.1);
    }

    [Fact]
    public void A_clip_that_reads_its_files_from_the_disk_or_its_model_from_ram_is_estimated_longer()
    {
        // The 14B: two and three seconds pay for reading the experts (84 and 97 s in the app), five hardly do (103 and 107).
        Assert.InRange(VideoEstimate.For(OfKind(VideoModelKind.Wan22I2vA14B, 2, Frame())).Total, 76, 92);
        Assert.InRange(VideoEstimate.For(OfKind(VideoModelKind.Wan22I2vA14B, 3, Frame())).Total, 87, 107);
        Assert.InRange(VideoEstimate.For(OfKind(VideoModelKind.Wan22I2vA14B, 5, Frame())).Total, 95, 113);
        // LTX-2.3 from words, 2 seconds, with a third to a half of its files still there: 93 s.
        Assert.InRange(VideoEstimate.For(OfKind(VideoModelKind.Ltx23, 2), 0.4).Total, 84, 102);
        // The 5B with the model in the PC's own memory: 66, 111 and 140 s, the same 16 s more at every length.
        foreach (var (seconds, took) in new[] { (2, 66.5), (4, 111.5), (5, 140) })
            Assert.InRange(VideoEstimate.For(FiveB(seconds), 1, VideoModelPlace.Ram).Total, took * 0.9, took * 1.1);
        Assert.Equal(VideoEstimate.For(FiveB(2), 1).Drawing + 16, VideoEstimate.For(FiveB(2), 1, VideoModelPlace.Ram).Drawing, 6);
        // A clip in pieces is the sum of its pieces: 15 seconds of the 14B took 4 min 36 s, 8 of them 2 min 22 s.
        foreach (var (seconds, took) in new[] { (8, 142.0), (10, 180), (15, 276) })
        {
            var first = OfKind(VideoModelKind.Wan22I2vA14B, seconds, Frame());
            Assert.InRange(VideoEstimate.For(first, warm: true).InPieces(first, VideoLengths.Of(VideoModelKind.Wan22I2vA14B, seconds).Pieces).Total, took * 0.9, took * 1.1);
        }
    }


    [Fact]
    public void The_estimate_goes_by_the_length_and_at_five_seconds_is_the_measured_one()
    {
        foreach (var (kind, request) in new[] { (Kind, OfKind(VideoModelKind.Wan22I2vA14B, 5, Frame())), (VideoKinds.Ltx23, OfKind(VideoModelKind.Ltx23, 5)) })
        {
            var t = kind.Times;
            var five = VideoEstimate.For(request, warm: true);
            Assert.Equal((t.Decoding, t.Encoding), (five.Decoding, five.Encoding));
            Assert.Equal(kind.TwoExperts ? 2 * t.EachExpert : t.EachExpert, five.Drawing, 6);
            // Shorter is quicker, longer slower, and reading the model takes what it takes.
            double before = 0;
            foreach (var length in VideoLengths.For(kind.Kind).Where(l => !l.InPieces))
            {
                var one = VideoEstimate.For(request with { Frames = length.Frames }, warm: true);
                Assert.True(one.Total > before, length.ToString());
                Assert.Equal(five.Start, one.Start, 6);
                before = one.Total;
            }
        }
        // The 5B's own rule knew the frames already.
        Assert.True(VideoEstimate.For(FiveB(2)).Total < VideoEstimate.For(FiveB()).Total);
    }

    [Fact]
    public void What_windows_still_holds_of_the_files_shortens_the_start_and_nothing_else()
    {
        foreach (var request in new[] { FiveB(3), OfKind(VideoModelKind.Wan22I2vA14B, 4, Frame()), OfKind(VideoModelKind.Ltx23, 8) })
        {
            var (cold, warm, half) = (VideoEstimate.For(request), VideoEstimate.For(request, warm: true), VideoEstimate.For(request, 0.5));
            Assert.Equal((cold.Total + warm.Total) / 2, half.Total, 6);
            Assert.Equal((cold.Decoding, cold.Encoding), (half.Decoding, half.Encoding));
            Assert.True(cold.Start > warm.Start && cold.Drawing >= warm.Drawing);
            Assert.Equal((warm.Total, cold.Total), (VideoEstimate.For(request, 7).Total, VideoEstimate.For(request, -1).Total));
        }
    }

    [Fact]
    public void A_file_just_written_is_held_and_one_that_is_gone_says_nothing()
    {
        var folder = Directory.CreateTempSubdirectory("dogai-held").FullName;
        try
        {
            var path = Path.Combine(folder, "model.safetensors");
            File.WriteAllBytes(path, new byte[8 << 20]);
            // Just written, so in memory; a busy PC may take a moment over one read in a few.
            Assert.True(FileCache.HeldShare([path]) > 0.5);
            Assert.Null(FileCache.HeldShare([path, Path.Combine(folder, "gone.safetensors")]));
            Assert.Null(FileCache.HeldShare([]));
            Assert.Null(FileCache.HeldShare([""]));
            var small = Path.Combine(folder, "small.safetensors");
            File.WriteAllBytes(small, new byte[100]);
            Assert.Null(FileCache.HeldShare([small]));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
        // Both experts of the 14B and its text encoder; of LTX-2.3 DOG.ai's copy, not the owner's checkpoint.
        var a14b = VideoFolders.ModelFor(@"D:\m\video", VideoFiles.For(VideoModelKind.Wan22I2vA14B));
        Assert.Equal([a14b.DiffusionPath, a14b.HighNoisePath!, a14b.TextEncoderPath], FileCache.FilesOf(a14b));
        var ltx = VideoFolders.ModelFor(@"D:\m\video", OfKind(VideoModelKind.Ltx23, 5) with { Checkpoint = "one.safetensors" });
        Assert.Equal([ltx.DiffusionPath, ltx.TextEncoderPath], FileCache.FilesOf(ltx));
        Assert.DoesNotContain(ltx.CheckpointPath!, FileCache.FilesOf(ltx));
    }

    [Fact]
    public void A_video_in_pieces_is_estimated_piece_by_piece_the_later_ones_warm_and_from_a_frame()
    {
        var first = OfKind(VideoModelKind.Ltx23, 15);
        var cold = VideoEstimate.For(first);
        var whole = cold.InPieces(first, 3);
        var later = VideoEstimate.For(first with { StartFrame = [] }, warm: true);
        Assert.Equal([cold, later, later], whole.Pieces!);
        Assert.Equal(cold.Total + 2 * later.Total, whole.Total, 6);
        // LTX-2.3 draws slower from a first frame.
        Assert.True(later.Drawing > cold.Drawing);
        Assert.Same(cold, cold.InPieces(first, 1));
        Assert.Null(cold.Pieces);

        // The bar runs over the whole: each piece begins where the one before ended, and it never reaches the end by itself.
        double Share(int piece, VideoPart part, int step) => VideoBar.ShareOf(whole, piece, part, step, 8, 0);
        Assert.Equal(0, Share(1, VideoPart.None, 0));
        Assert.Equal(cold.Total / whole.Total, Share(2, VideoPart.None, 0), 6);
        Assert.Equal((cold.Total + later.Total) / whole.Total, Share(3, VideoPart.None, 0), 6);
        Assert.InRange(Share(2, VideoPart.Drawing, 4), Share(2, VideoPart.Drawing, 3), Share(3, VideoPart.None, 0));
        Assert.InRange(Share(3, VideoPart.Encoding, 8), Share(3, VideoPart.Drawing, 8), 0.99);
        // A clip in one go has the bar it always had.
        Assert.Equal(VideoBar.Share(cold, VideoPart.Drawing, 3, 8, 0), VideoBar.ShareOf(cold, 1, VideoPart.Drawing, 3, 8, 0));
    }
}
