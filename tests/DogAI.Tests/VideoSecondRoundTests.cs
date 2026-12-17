using DogAI.Core.Text;
using DogAI.Core.Images;
using DogAI.Core.Video;
using DogAI.Engine.Images;
using DogAI.Engine.Video;

namespace DogAI.Tests;

/// <summary>
/// Video, second round (M21 step 2), Core and engine without a screen: the choice "Faster" on the request, in the
/// request body and in the program's start switches (a plain clip's are held byte for byte as M20 sent them), the
/// estimate's numbers for it, the remembered choice, and Continue the clip's Core.
/// </summary>
public class VideoSecondRoundTests
{
    private const string Negative =
        "overexposed, static, motionless, blurred details, subtitles, text, watermark, worst quality, low quality, " +
        "jpeg artifacts, ugly, deformed, disfigured, extra fingers, fused fingers, poorly drawn hands, poorly drawn face, " +
        "malformed limbs, extra limbs, cluttered background, walking backwards";

    /// <summary>The body of a Quick Wide clip as M20 sent it, up to its last field. Written out here, not built from the code's constants.</summary>
    private static string M20Body(string preview, string size = "\"width\":960,\"height\":640") =>
        "{\"prompt\":\"A fox runs through the snow.\",\"negative_prompt\":\"" + Negative + "\"," + size + ",\"seed\":4000000123," +
        "\"video_frames\":121,\"fps\":24,\"sample_params\":{\"sample_method\":\"euler\",\"sample_steps\":20,\"guidance\":{\"txt_cfg\":5},\"flow_shift\":5}," +
        "\"output_format\":\"webm\",\"output_compression\":70,\"preview\":\"" + preview + "\",\"preview_interval\":4";

    private const string FasterFields = ",\"cache_mode\":\"dbcache\",\"cache_option\":\"Fn=8,Bn=0,threshold=0.08,warmup=8\"";

    private static VideoRequest Quick(bool faster = false, byte[]? frame = null) =>
        VideoRequest.For("A fox runs through the snow.", VideoQuality.Quick, PictureShape.Wide, 4_000_000_123, frame, faster);

    // ── Faster: the request ──

    [Fact]
    public void Faster_is_off_unless_chosen_and_is_part_of_the_request()
    {
        Assert.False(new VideoRequest("a fox").Faster);
        Assert.False(VideoRequest.For("a fox", VideoQuality.Quick, PictureShape.Wide).Faster);
        var faster = VideoRequest.For("a fox", VideoQuality.Better, PictureShape.Tall, 5, faster: true);
        Assert.True(faster.Faster);
        Assert.Empty(faster.Problems());
        // Nothing else about the clip changes with it: size, decoder, steps and the rest are the plain clip's.
        Assert.Equal(VideoRequest.For("a fox", VideoQuality.Better, PictureShape.Tall, 5), faster with { Faster = false });
        // Two clips that differ only in it are two clips (it changes the frames).
        Assert.NotEqual(Quick(), Quick(faster: true));
        // The engine's own settings, written out.
        Assert.Equal("dbcache", VideoRequest.FasterCacheMode);
        Assert.Equal("Fn=8,Bn=0,threshold=0.08,warmup=8", VideoRequest.FasterCacheOption);
    }

    [Fact]
    public void A_plain_clips_request_body_is_byte_for_byte_m20s_and_a_faster_one_adds_two_fields_at_its_end()
    {
        // From a sentence, without and with previews (as the test engine and the app ask).
        Assert.Equal(M20Body("none") + "}", SdApi.VideoBody(Quick(), 4_000_000_123).ToJsonString());
        Assert.Equal(M20Body("tae") + "}", SdApi.VideoBody(Quick() with { Preview = true }, 4_000_000_123).ToJsonString());
        // From a first frame: the bytes as base64, last.
        var frame = KeptPictureTests.Webp(960, 640);
        // (The JSON writer spells a base64 "+" as +, on the wire too; the engine reads it back as "+".)
        var framed = ",\"init_image\":\"" + Convert.ToBase64String(frame).Replace("+", "\\u002B") + "\"";
        Assert.Equal(M20Body("tae") + framed + "}", SdApi.VideoBody(Quick(frame: frame) with { Preview = true }, 4_000_000_123).ToJsonString());
        // Better: only the size differs in the body (its decoder is a start switch).
        var better = VideoRequest.For("A fox runs through the snow.", VideoQuality.Better, PictureShape.Tall, 4_000_000_123);
        Assert.Equal(M20Body("none", "\"width\":832,\"height\":1216") + "}", SdApi.VideoBody(better, 4_000_000_123).ToJsonString());

        // Faster: the same body with the cache's two fields after everything else.
        Assert.Equal(M20Body("none") + FasterFields + "}", SdApi.VideoBody(Quick(faster: true), 4_000_000_123).ToJsonString());
        Assert.Equal(M20Body("tae") + framed + FasterFields + "}", SdApi.VideoBody(Quick(true, frame) with { Preview = true }, 4_000_000_123).ToJsonString());

        // No end frame, ever (the M21 trial: the installed model ends such a clip on washed-out frames), and none of
        // the caches that were faster and softer, or the other fields the engine takes for a cache.
        foreach (var request in new[] { Quick(), Quick(true), Quick(true, frame), better with { Faster = true } })
        {
            var body = SdApi.VideoBody(request, 1);
            foreach (var key in new[] { "end_image", "end_img", "scm_mask", "scm_policy_dynamic", "sage_attn", "max_vram" })
                Assert.False(body.ContainsKey(key), key);
            var text = body.ToJsonString();
            foreach (var word in new[] { "easycache", "spectrum", "ucache", "taylorseer", "cache-dit", "end_im" })
                Assert.DoesNotContain(word, text);
            Assert.Equal(request.Faster, body.ContainsKey("cache_mode"));
            Assert.Equal(request.Faster, body.ContainsKey("cache_option"));
        }
        Assert.DoesNotContain(typeof(VideoRequest).GetProperties(), p => p.Name.Contains("End", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Loop", StringComparison.OrdinalIgnoreCase));
        // SoundEnd is what a later clip's sound goes on from (M40), no end frame.
        Assert.DoesNotContain(typeof(Clip).GetProperties(), p => (p.Name.Contains("End", StringComparison.OrdinalIgnoreCase) && p.Name != nameof(Clip.SoundEnd)) || p.Name.Contains("Loop", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_plain_clips_start_switches_are_m20s_and_a_faster_one_adds_sage_attention()
    {
        var model = VideoFolders.ModelFor(@"D:\m\video", VideoFiles.Wan22);
        string[] files =
        [
            "--listen-ip", "127.0.0.1", "--listen-port", "41235",
            "--diffusion-model", @"D:\m\video\diffusion_models\wan2.2_ti2v_5B_fp16.safetensors",
            "--vae", @"D:\m\video\vae\wan2.2_vae.safetensors",
            "--t5xxl", @"D:\m\video\text_encoders\umt5-xxl-encoder-Q8_0.gguf",
            "--taesd", @"D:\m\video\vae\taew2_2.safetensors",
        ];
        string[] quiet = ["--serve-html-path", @"D:\e\dogai-blank.html", "--completed-ttl-seconds", "60", "--disable-image-metadata"];
        const string Page = @"D:\e\dogai-blank.html";

        // Plain: M20's lists, whole, whether "faster" is left out or said to be off.
        Assert.Equal([.. files, .. quiet, "--max-vram", "-3"], VideoServer.Arguments(model, VideoDecoder.Fast, 41235, Page));
        Assert.Equal([.. files, .. quiet, "--max-vram", "-3"], VideoServer.Arguments(model, VideoDecoder.Fast, 41235, Page, faster: false));
        Assert.Equal([.. files, "--taesd-preview-only", .. quiet, "--max-vram", "-3"], VideoServer.Arguments(model, VideoDecoder.Own, 41235, Page));
        Assert.Equal([.. files, .. quiet, "--max-vram", "10.0"], VideoServer.Arguments(model, VideoDecoder.Fast, 41235, Page, "10.0"));

        // Faster: one switch more, before the plan (which stays last), with either decoder and with a plan.
        Assert.Equal([.. files, .. quiet, "--sage-attn", "--max-vram", "-3"], VideoServer.Arguments(model, VideoDecoder.Fast, 41235, Page, faster: true));
        Assert.Equal([.. files, "--taesd-preview-only", .. quiet, "--sage-attn", "--max-vram", "-3"], VideoServer.Arguments(model, VideoDecoder.Own, 41235, Page, faster: true));
        Assert.Equal([.. files, .. quiet, "--sage-attn", "--max-vram", "10.0"], VideoServer.Arguments(model, VideoDecoder.Fast, 41235, Page, "10.0", faster: true));
        Assert.Equal([.. files, "--taesd-preview-only", .. quiet, "--sage-attn", "--max-vram", "13.0"], VideoServer.Arguments(model, VideoDecoder.Own, 41235, Page, "13.0", faster: true));

        foreach (var decoder in Enum.GetValues<VideoDecoder>())
        {
            var args = VideoServer.Arguments(model, decoder, 1, "b.html", faster: true);
            Assert.Contains("--disable-image-metadata", args);
            // The cache is asked for in the request, never at start (a start default would apply to every clip), and
            // nothing that puts the model in RAM or names an end picture.
            Assert.DoesNotContain(args, a => a is "--cache-mode" or "--cache-option" or "--end-img" or "--offload-to-cpu" or "--mmap" or "-m" or "--model"
                or "--lora-model-dir" or "--hires-upscalers-dir" or "-v" or "--verbose" or "-o" or "--output");
        }
    }

    [Fact]
    public async Task A_faster_clip_stays_faster_through_the_session_and_into_the_row_that_is_kept()
    {
        var engine = new FakeVideoEngine();
        var session = new VideoSession();
        var model = VideoFolders.ModelFor(@"D:\m\video", VideoFiles.Wan22);
        var request = Quick(faster: true);
        var made = await session.MakeAsync(engine, model, request, VideoEstimate.For(request));
        Assert.True(engine.Made.Single().Request.Faster);
        // The try keeps it, so Keep writes it and the facts say it.
        Assert.True(made.Request.Faster);
        Assert.True(made.ToKeep().Faster);
        Assert.Contains(" · Quick · Faster · seed ", VideoPanels.Meta(made));
        var plain = await session.MakeAsync(engine, model, Quick(), VideoEstimate.For(Quick()));
        Assert.False(plain.ToKeep().Faster);
        Assert.DoesNotContain("Faster", VideoPanels.Meta(plain));
    }

    // ── Faster: the estimate ──

    [Fact]
    public void With_faster_only_the_drawing_is_shorter_by_the_trials_share()
    {
        static VideoEstimate Of(VideoQuality quality, PictureShape shape, bool faster, bool warm = true) =>
            VideoEstimate.For(VideoRequest.For("a fox", quality, shape, faster: faster), warm);

        foreach (var quality in Enum.GetValues<VideoQuality>())
        foreach (var shape in Enum.GetValues<PictureShape>())
        {
            var (plain, faster) = (Of(quality, shape, false), Of(quality, shape, true));
            // Start, decoding and encoding are untouched (at Better decoding is 45% of the clip and stays).
            Assert.Equal((plain.Start, plain.Decoding, plain.Encoding), (faster.Start, faster.Decoding, faster.Encoding));
            Assert.True(faster.Drawing < plain.Drawing);
        }

        // The pinned engine's shares at five seconds (M41 step 3, in the app): 0.76 at Quick's size, 0.71 at Better's.
        var (quick, quickFaster) = (Of(VideoQuality.Quick, PictureShape.Wide, false), Of(VideoQuality.Quick, PictureShape.Wide, true));
        Assert.Equal(0.76, quickFaster.Drawing / quick.Drawing, 3);
        Assert.Equal(quickFaster.Drawing, Of(VideoQuality.Quick, PictureShape.Tall, true).Drawing, 3);
        var (better, betterFaster) = (Of(VideoQuality.Better, PictureShape.Wide, false), Of(VideoQuality.Better, PictureShape.Wide, true));
        Assert.Equal(0.71, betterFaster.Drawing / better.Drawing, 3);
        // The squares (0.59 and 1.05 megapixels) lie beside them; sizes nobody tried are taken a little worse.
        Assert.InRange(VideoEstimate.FasterShare(0.59), 0.76, 0.77);
        Assert.Equal(0.71, VideoEstimate.FasterShare(1.05), 3);
        Assert.Equal(0.71, VideoEstimate.FasterShare(1.6), 3);
        Assert.Equal(0.78, VideoEstimate.FasterShare(0.40), 3);
        Assert.Equal(0.78, VideoEstimate.FasterShare(0.20), 3);
        Assert.InRange(VideoEstimate.FasterShare(0.80), 0.71, 0.76);
        // A shorter clip gains less: 0.87, 0.82 and 0.79 at 2, 3 and 4 seconds of Quick, 0.73 at 3 of Better.
        Assert.Equal([0.87, 0.83, 0.80, 0.76], new[] { 49, 73, 97, 121 }.Select(f => Math.Round(VideoEstimate.FasterShare(0.6144, f), 2)));
        Assert.Equal(0.73, VideoEstimate.FasterShare(1.0117, 73), 2);

        // Whole clips, warm, in the app on the pinned engine: Quick 96 s against 122 plain, Better 305 against 370.
        Assert.InRange(quickFaster.Total, 96 * 0.9, 96 * 1.1);
        Assert.InRange(quick.Total, 122 * 0.9, 122 * 1.1);
        Assert.InRange(betterFaster.Total, 305 * 0.9, 305 * 1.1);
        Assert.InRange(better.Total, 370 * 0.9, 370 * 1.1);
        // About a fifth faster at both (21% and 18%), as the owner is told.
        Assert.InRange(1 - quickFaster.Total / quick.Total, 0.17, 0.24);
        Assert.InRange(1 - betterFaster.Total / better.Total, 0.14, 0.2);

        // In words, beside Draw.
        Assert.Equal("about 1½ minutes", quickFaster.Words());
        Assert.Equal("about 2 minutes", quick.Words());
        Assert.Equal("about 2 minutes", Of(VideoQuality.Quick, PictureShape.Wide, true, warm: false).Words());
        Assert.Equal("about 5 minutes", betterFaster.Words());
        Assert.Equal("about 6 minutes", better.Words());

        // The engine still reports every step, so the bar counts them as before, over the shorter drawing.
        var half = VideoBar.Share(quickFaster, VideoPart.Drawing, 10, 20, 0);
        Assert.Equal((quickFaster.Start + quickFaster.Drawing / 2) / quickFaster.Total, half, 6);
    }

    // ── Faster: remembered ──

    [Fact]
    public async Task Faster_is_remembered_with_the_other_controls_and_an_older_document_reads_off()
    {
        // What is written: the controls (the model and the LoRAs in use since M37 step 4), never the seed (M28), the sentence, the frame or a clip.
        Assert.Equal(["Checkpoint", "Faster", "Lengths", "Loras", "Model", "Quality", "Shape", "Sound"], typeof(VideoChoices.VideoDocument).GetProperties().Select(p => p.Name).Order());
        Assert.Equal(["Checkpoint", "Faster", "Model", "Quality", "Seconds", "Seed", "Shape", "Sound"], typeof(VideoControls).GetProperties().Select(p => p.Name).Order());
        Assert.False(new VideoControls().Faster);

        var docs = new MemoryDocumentStore();
        var choices = new VideoChoices(docs);
        await choices.LoadAsync();
        Assert.False(choices.Controls.Faster);

        await choices.SaveAsync(choices.Controls with { Faster = true });
        var again = new VideoChoices(docs);
        await again.LoadAsync();
        Assert.Equal(new VideoControls(VideoQuality.Quick, PictureShape.Wide, null, true), again.Controls);
        // A seed kept is held while DOG.ai runs and read as New at the next start.
        await again.SaveAsync(again.Controls with { Faster = false, Seed = 9 });
        Assert.Equal(new VideoControls(VideoQuality.Quick, PictureShape.Wide, 9, false), again.Controls);
        await choices.LoadAsync();
        Assert.Equal(new VideoControls(VideoQuality.Quick, PictureShape.Wide, null, false), choices.Controls);

        // A document written by M20's build: three controls, the seed among them, read as New.
        await docs.SaveAsync(VideoChoices.Key, new { Quality = 1, Shape = 0, Seed = 77L });
        await again.LoadAsync();
        Assert.Equal(new VideoControls(VideoQuality.Better, PictureShape.Tall, null, false), again.Controls);
    }

    // ── Make one like this, with Faster ──

    private static Clip Kept(VideoRequest request, long seed = 4321)
    {
        var clip = Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.Wan22, request,
            new VideoResult(TestWebm.Make(request.Width, request.Height, request.Frames, seed: 7), request.Width, request.Height, request.Frames, request.Fps, seed));
        clip.Id = 7;
        clip.CreatedAt = new DateTime(2026, 11, 17, 13, 3, 0, DateTimeKind.Utc);
        return clip;
    }

    [Theory]
    [InlineData(VideoQuality.Quick, PictureShape.Wide, false)]
    [InlineData(VideoQuality.Quick, PictureShape.Square, true)]
    [InlineData(VideoQuality.Better, PictureShape.Tall, true)]
    [InlineData(VideoQuality.Better, PictureShape.Wide, false)]
    public void Make_one_like_this_on_a_faster_clip_makes_the_same_faster_clip(VideoQuality quality, PictureShape shape, bool withFrame)
    {
        var (w, h) = VideoRequest.SizeOf(quality, shape);
        var frame = withFrame ? KeptPictureTests.Webp(w, h) : null;
        var clip = Kept(VideoRequest.For("A wolf turns his head to the fire.", quality, shape, 4321, frame, faster: true));
        Assert.True(clip.Faster);
        Assert.True(clip.ToRequest().Faster);
        Assert.Empty(clip.Problems());

        var (like, problem) = VideoLike.Of(clip);
        Assert.Null(problem);
        Assert.Equal(new VideoControls(quality, shape, null, Faster: true), like!.Controls);

        // With Keep pressed (M28), what the Create tab builds from it is the request the clip was made with, and so is what is sent.
        var again = VideoRequest.For(like.Sentence, like.Kept.Quality, like.Kept.Shape, like.Kept.Seed!.Value, like.Frame?.Bytes, like.Kept.Faster);
        Assert.Equal(clip.ToRequest() with { StartFrame = null }, again with { StartFrame = null });
        Assert.Equal(SdApi.VideoBody(clip.ToRequest(), clip.Seed).ToJsonString(), SdApi.VideoBody(again, 4321).ToJsonString());
        Assert.Contains("\"cache_mode\":\"dbcache\"", SdApi.VideoBody(again, 4321).ToJsonString());

        // The facts of the kept clip say it; a plain one's do not.
        Assert.Contains($" · {quality} · Faster · seed 4321 · ", VideoPanels.KeptMeta(clip, new DateTime(2026, 11, 17, 14, 3, 0)));
        var plain = Kept(VideoRequest.For("A wolf turns his head to the fire.", quality, shape, 4321, frame));
        Assert.DoesNotContain("Faster", VideoPanels.KeptMeta(plain, DateTime.Now));
        Assert.False(VideoLike.Of(plain).Like!.Controls.Faster);
    }

    // ── Continue the clip ──

    [Theory]
    [InlineData(VideoQuality.Quick, PictureShape.Wide, false, false)]
    [InlineData(VideoQuality.Quick, PictureShape.Tall, true, false)]
    [InlineData(VideoQuality.Quick, PictureShape.Square, false, true)]
    [InlineData(VideoQuality.Better, PictureShape.Wide, true, true)]
    [InlineData(VideoQuality.Better, PictureShape.Tall, false, true)]
    [InlineData(VideoQuality.Better, PictureShape.Square, true, false)]
    public void Continue_the_clip_hands_make_the_last_frame_and_what_the_clip_was_made_with(VideoQuality quality, PictureShape shape, bool faster, bool fromFrame)
    {
        var (w, h) = VideoRequest.SizeOf(quality, shape);
        var first = fromFrame ? KeptPictureTests.Webp(w, h) : null;
        var made = VideoRequest.For("A wolf turns his head to the fire.", quality, shape, 4321, first, faster);
        var result = new VideoResult(TestWebm.Make(w, h, made.Frames, 3), w, h, made.Frames, made.Fps, 4321);
        var shown = new VideoTry(2, made, result, TimeSpan.FromSeconds(118), 116);
        // What the page makes of the clip's last frame: a JPEG at the clip's own size.
        var last = TestJpegs.Make(w, h, seed: 9);

        var (next, problem) = VideoContinue.Of(shown, last);

        Assert.Null(problem);
        // The clip's quality, shape and Faster, its sentence (the owner changes it), and a new seed.
        Assert.Equal(new VideoControls(quality, shape, Seed: null, faster), next!.Controls);
        Assert.Equal("A wolf turns his head to the fire.", next.Sentence);
        Assert.Equal(last, next.Frame.Bytes);
        Assert.Equal((w, h, shape, true, VideoPanels.FromTryEnd), (next.Frame.Width, next.Frame.Height, next.Frame.Shape, next.Frame.Continues, next.Frame.From));

        // What the Create tab builds from it: the clip's own request with the last frame as the first and a new seed.
        var again = VideoRequest.For(next.Sentence, next.Controls.Quality, next.Controls.Shape, next.Controls.Seed ?? -1, next.Frame.Bytes, next.Controls.Faster);
        Assert.Empty(again.Problems());
        Assert.Equal(made with { Seed = -1, StartFrame = null }, again with { StartFrame = null });
        Assert.Equal(last, again.StartFrame);
        // As any clip from a first frame is sent: the frame's bytes as base64, and never an end picture.
        var body = SdApi.VideoBody(again, 5);
        Assert.Equal(Convert.ToBase64String(last), (string?)body["init_image"]);
        Assert.False(body.ContainsKey("end_image"));

        // From a kept clip the same, whether it was read whole or from a list (neither the video nor the first frame is needed).
        var kept = shown.ToKeep();
        var (fromKept, keptProblem) = VideoContinue.Of(kept, last);
        Assert.Null(keptProblem);
        Assert.Equal(next.Controls, fromKept!.Controls);
        Assert.Equal((next.Sentence, VideoPanels.FromKeptVideoEnd, true), (fromKept.Sentence, fromKept.Frame.From, fromKept.Frame.Continues));
        kept.Video = null;
        kept.StartFrame = null;
        Assert.Equal(next.Controls, VideoContinue.Of(kept, last).Next!.Controls);

        // A continuation can be continued in turn.
        var second = new VideoTry(3, again with { Seed = 88 }, result with { Seed = 88 }, TimeSpan.FromSeconds(118), 116);
        Assert.Equal(next.Controls, VideoContinue.Of(second, TestJpegs.Make(w, h, seed: 10)).Next!.Controls);

        // Held as any first frame is, shown large, and the tab says what it is.
        var session = new VideoSession();
        session.Type(next.Sentence);
        session.Hold(next.Frame);
        Assert.True(session.FrameShown);
        Assert.Same(next.Frame, session.Frame);
    }

    [Fact]
    public void A_last_frame_that_is_not_the_clips_own_frame_is_refused_in_words()
    {
        var made = VideoRequest.For("A wolf turns his head.", VideoQuality.Quick, PictureShape.Wide, 5);
        var shown = new VideoTry(1, made, new VideoResult(TestWebm.Make(960, 640), 960, 640, 121, 24, 5), TimeSpan.FromSeconds(100), 100);

        Assert.Equal("The clip’s last frame couldn’t be read.", VideoContinue.Of(shown, null).Problem);
        Assert.Equal("The clip’s last frame couldn’t be read.", VideoContinue.Of(shown, []).Problem);
        // The page draws the frame at the clip's own size: any other size is not that clip's frame.
        Assert.Equal("The last frame read is 1216 × 832, not the clip’s 960 × 640.", VideoContinue.Of(shown, TestJpegs.Make(1216, 832)).Problem);
        Assert.Equal("The last frame read is 640 × 960, not the clip’s 960 × 640.", VideoContinue.Of(shown, TestJpegs.Make(640, 960)).Problem);
        // Checked as every first frame is: a picture of the two kinds with nothing in it but the picture.
        Assert.StartsWith("The clip’s last frame can’t start a clip: That isn’t a picture DOG.ai can open", VideoContinue.Of(shown, [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0]).Problem);
        Assert.Equal("The clip’s last frame can’t start a clip: The first frame carries extra information besides the picture.",
            VideoContinue.Of(shown, TestJpegs.Make(960, 640, extra: TestJpegs.Exif())).Problem);
        Assert.StartsWith("The clip’s last frame can’t start a clip:", VideoContinue.Of(shown, TestWebm.Make(960, 640, 5)).Problem);
        // The colour profile the browser's encoder adds is taken out, as for a chat picture; the frame is then held plain.
        var withProfile = TestJpegs.Make(960, 640, extra: TestJpegs.Profile());
        var (next, problem) = VideoContinue.Of(shown, withProfile);
        Assert.Null(problem);
        Assert.Null(VideoStartFrame.Problem(next!.Frame.Bytes, 960, 640));
        Assert.True(next.Frame.Bytes.Length < withProfile.Length);

        // A WebP of the clip's size passes too (the first-frame check takes the two kinds); nothing else does.
        Assert.Null(VideoContinue.Of(shown, KeptPictureTests.Webp(960, 640)).Problem);
    }

    [Fact]
    public void The_make_tab_says_where_a_continuation_starts_and_what_it_costs()
    {
        var made = VideoRequest.For("A wolf turns his head.", VideoQuality.Quick, PictureShape.Wide, 5);
        var shown = new VideoTry(1, made, new VideoResult(TestWebm.Make(960, 640), 960, 640, 121, 24, 5), TimeSpan.FromSeconds(100), 100);
        var frame = VideoContinue.Of(shown, TestJpegs.Make(960, 640)).Next!.Frame;

        Assert.Equal("The next clip will start from the end of the clip before. Change the sentence below to say what happens next, then press Generate.", ScreenNames.Plain(VideoPanels.Arrived(frame)));
        Assert.Equal("The next clip will start from the end of the saved video. Change the sentence below to say what happens next, then press Generate.",
            ScreenNames.Plain(VideoPanels.Arrived(VideoContinue.Of(shown.ToKeep(), TestJpegs.Make(960, 640)).Next!.Frame)));
        // One line: softer, drifts, after two it shows, change the sentence.
        Assert.Equal(
            "Each continued clip is a little softer than the one before and drifts further from the first picture. After two, it shows. " +
            "Change the sentence, or the clip repeats the same motion.", VideoPanels.Continuation);
        Assert.Equal(VideoPanels.Continuation, VideoPanels.AboutFrame(frame));

        // Any other first frame is said as before.
        var (file, _) = VideoFrame.Of(TestJpegs.Make(1216, 832), VideoPanels.FromFile);
        Assert.False(file!.Continues);
        Assert.Equal("The clip will start from a file. Say below what moves, then press Generate.", ScreenNames.Plain(VideoPanels.Arrived(file)));
        Assert.Equal(VideoPanels.FollowsLoosely, VideoPanels.AboutFrame(file));
        // A kept clip's own first frame, put back by Make one like this, is not a continuation.
        var kept = Kept(VideoRequest.For("A wolf.", VideoQuality.Quick, PictureShape.Wide, 5, frame.Bytes));
        Assert.False(VideoLike.Of(kept).Like!.Frame!.Continues);
    }

    // ── Step 3: the screen's words for Faster and Continue ──

    [Fact]
    public void Faster_has_a_fold_of_its_own_and_is_said_in_the_estimate_and_the_status_line()
    {
        var ids = VideoPanels.Folds.Select(f => f.Id).ToList();
        Assert.Equal([VideoPanels.Model, VideoPanels.LengthGroup, VideoSound.Group, VideoPanels.Loras, VideoPanels.Quality, VideoPanels.Shape, VideoPanels.Faster, VideoPanels.Seed], ids);
        Assert.Equal("Faster", VideoPanels.Title(VideoPanels.Faster));
        Assert.Equal("Off", VideoPanels.FasterSummary(false));
        Assert.Equal("On", VideoPanels.FasterSummary(true));
        Assert.Contains("About a fifth faster", ScreenNames.Plain(VideoPanels.FasterAbout));
        Assert.Contains("a little softer", ScreenNames.Plain(VideoPanels.FasterAbout));

        // The line under the quality follows the choice; without it, it says what it said before M21.
        Assert.Equal(VideoPanels.Blurb(VideoQuality.Quick, PictureShape.Wide), VideoPanels.Blurb(VideoQuality.Quick, PictureShape.Wide, faster: false));
        foreach (var quality in Enum.GetValues<VideoQuality>())
        {
            var plain = VideoEstimate.For(VideoRequest.For("-", quality, PictureShape.Wide)).Total;
            var fast = VideoEstimate.For(VideoRequest.For("-", quality, PictureShape.Wide, faster: true)).Total;
            Assert.True(fast < plain);
        }
        Assert.Contains("about 2 minutes", VideoPanels.Blurb(VideoQuality.Quick, PictureShape.Wide, faster: true));

        var estimate = VideoEstimate.For(VideoRequest.For("-", VideoQuality.Quick, PictureShape.Wide, faster: true));
        Assert.Equal("Takes about 2 minutes · Quick · 960 × 640 · Faster", VideoPanels.Ready(estimate, VideoQuality.Quick, PictureShape.Wide, true));
        Assert.Equal("Takes about 2½ minutes · Quick · 960 × 640",
            VideoPanels.Ready(VideoEstimate.For(VideoRequest.For("-", VideoQuality.Quick, PictureShape.Wide)), VideoQuality.Quick, PictureShape.Wide, false));
    }

    [Fact]
    public void Make_one_like_this_names_faster_when_it_puts_it_back()
    {
        var fast = VideoLike.Of(Kept(VideoRequest.For("A wolf.", VideoQuality.Better, PictureShape.Wide, 5, faster: true))).Like!;
        Assert.True(fast.Controls.Faster);
        Assert.Equal("The saved video’s sentence, quality, shape and length are back, with Faster and a new seed. Generate makes another clip like it. Press Same seed under Seed for the same clip (seed 4321).",
            ScreenNames.Plain(VideoPanels.PutBack(fast, betterOffered: true)));
        Assert.Contains("are back, with Faster and a new seed. It was made at Better, which this card can’t make, so Generate makes a clip like it at Quick", ScreenNames.Plain(VideoPanels.PutBack(fast, betterOffered: false)));
        var plain = VideoLike.Of(Kept(VideoRequest.For("A wolf.", VideoQuality.Quick, PictureShape.Wide, 5))).Like!;
        Assert.DoesNotContain("Faster", ScreenNames.Plain(VideoPanels.PutBack(plain, true)));
    }

    [Fact]
    public void Continue_takes_faster_over_and_says_when_better_cannot_be_made_here()
    {
        var made = VideoRequest.For("A wolf turns his head.", VideoQuality.Better, PictureShape.Wide, 5, faster: true);
        var next = VideoContinue.Of(Kept(made), TestJpegs.Make(made.Width, made.Height)).Next!;
        Assert.True(next.Controls.Faster);
        Assert.Null(next.Controls.Seed);
        Assert.Equal(VideoQuality.Better, next.Controls.Quality);
        Assert.Equal(ScreenNames.Plain(VideoPanels.Arrived(next.Frame)), ScreenNames.Plain(VideoPanels.Continued(next, betterOffered: true)));
        Assert.EndsWith("so the next clip is made at Quick.", ScreenNames.Plain(VideoPanels.Continued(next, betterOffered: false)));
        var quick = VideoContinue.Of(Kept(VideoRequest.For("A wolf.", VideoQuality.Quick, PictureShape.Tall, 5)), TestJpegs.Make(640, 960)).Next!;
        Assert.False(quick.Controls.Faster);
        Assert.Equal(ScreenNames.Plain(VideoPanels.Arrived(quick.Frame)), ScreenNames.Plain(VideoPanels.Continued(quick, betterOffered: false)));
    }

    [Fact]
    public void The_page_has_the_new_controls_and_reads_the_last_frame_at_the_clips_own_size()
    {
        var ui = Path.Combine(SolutionRoot(), "src", "DogAI.UI");
        var page = File.ReadAllText(Path.Combine(ui, "Pages", "VideoMake.razor"));
        var kept = File.ReadAllText(Path.Combine(ui, "Components", "Video", "KeptVideos.razor"));
        var js = File.ReadAllText(Path.Combine(ui, "wwwroot", "js", "video.js"));
        foreach (var id in new[] { "video-continue", "video-faster-on", "video-faster-about" }) Assert.Contains($"id=\"{id}\"", page);
        Assert.Contains("id=\"kept-clip-continue\"", kept);
        // The line under the frame held is the continuation's for a last frame.
        Assert.Contains("VideoPanels.AboutFrame(Session.Frame)", page);
        Assert.DoesNotContain("@VideoPanels.FollowsLoosely", page);
        // The size drawn is the clip's (r.Width, clip.Width), never the element's.
        Assert.Contains("LastFrameAsync(r.Webm, r.Width, r.Height", page);
        Assert.Contains("LastFrameAsync(webm, clip.Width, clip.Height", page);
        Assert.Contains("export function lastFrame(vp8, width, height, quality)", js);
        Assert.DoesNotContain("videoWidth", js);
        // Neither the last frame nor the still waits for a player: a hidden page never loads one (M41: in the tray a
        // video in pieces stood still for ever). The only element named is the one the clip shown plays in.
        Assert.DoesNotContain("createElement('video')", js);
        Assert.DoesNotContain("onloadeddata", js);
        // Drawn the same whether the window shows or not, or the same seed would give another second piece.
        Assert.Contains("willReadFrequently: true", js);
        Assert.DoesNotContain("onseeked", js);
        // No end picture and no loop.
        Assert.DoesNotContain("end_image", page + kept + js, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Loop", page.Replace("loop playsinline", ""), StringComparison.Ordinal);
    }

    private static string SolutionRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DogAI.sln"))) root = root.Parent;
        Assert.NotNull(root);
        return root!.FullName;
    }
}

/// <summary>
/// DOG.ai's own memory while clips are made (M21 step 6): the engine's answers are read into one buffer per clip, not
/// the shared pool (which kept what every thread gave back: 0.3 GB after ten clips), and it is wiped after each answer.
/// </summary>
public class VideoAnswerBufferTests
{
    /// <summary>An answer that does not say how long it is (the reader then grows as it reads).</summary>
    private sealed class Unsized(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) => stream.WriteAsync(bytes, 0, bytes.Length);

        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new MemoryStream(bytes));

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static byte[] Filled(int length, byte with)
    {
        var bytes = new byte[length];
        Array.Fill(bytes, with);
        return bytes;
    }

    [Fact]
    public async Task One_buffer_takes_every_answer_of_a_clip_grows_when_it_must_and_is_wiped_after_each()
    {
        var buffer = new SdApi.AnswerBuffer();
        var small = buffer.Bytes;

        // A short answer (no preview yet) fits the buffer as it starts.
        var first = Filled(900, 7);
        using (var answer = new HttpResponseMessage { Content = new ByteArrayContent(first) })
            Assert.Equal(900, await buffer.ReadAsync(answer, default));
        Assert.Same(small, buffer.Bytes);
        Assert.Equal(first, buffer.Bytes[..900]);
        buffer.Wipe();
        Assert.All(buffer.Bytes, b => Assert.Equal(0, b));

        // An answer with a preview says its length: the buffer is made large enough at once, with room to spare.
        var preview = Filled(1_900_000, 9);
        using (var answer = new HttpResponseMessage { Content = new ByteArrayContent(preview) })
            Assert.Equal(preview.Length, await buffer.ReadAsync(answer, default));
        var grown = buffer.Bytes;
        Assert.NotSame(small, grown);
        Assert.InRange(grown.Length, preview.Length, preview.Length * 2);
        Assert.True(grown.AsSpan(0, preview.Length).SequenceEqual(preview));
        buffer.Wipe();
        Assert.Equal(-1, grown.AsSpan().IndexOfAnyExcept((byte)0));

        // The same size again reuses it: nothing new of that size is made for a repeated preview.
        using (var answer = new HttpResponseMessage { Content = new ByteArrayContent(preview) })
            await buffer.ReadAsync(answer, default);
        Assert.Same(grown, buffer.Bytes);

        // An answer that does not say its length (the clip itself, say) grows the buffer as it is read; what the
        // buffer held before is wiped, in the array that was left behind as well.
        var clip = Filled(6_000_000, 3);
        using (var answer = new HttpResponseMessage { Content = new Unsized(clip) })
            Assert.Equal(clip.Length, await buffer.ReadAsync(answer, default));
        Assert.NotSame(grown, buffer.Bytes);
        Assert.True(buffer.Bytes.AsSpan(0, clip.Length).SequenceEqual(clip));
        Assert.Equal(-1, grown.AsSpan().IndexOfAnyExcept((byte)0));
        buffer.Wipe();
        Assert.Equal(-1, buffer.Bytes.AsSpan().IndexOfAnyExcept((byte)0));
    }

    [Fact]
    public void The_answers_no_longer_go_through_the_shared_pool_and_memory_is_given_back_around_every_clip()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DogAI.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var api = File.ReadAllText(Path.Combine(root!.FullName, "src", "DogAI.Engine", "Images", "SdApi.cs"));
        Assert.DoesNotContain("ArrayPool", api);
        var server = File.ReadAllText(Path.Combine(root.FullName, "src", "DogAI.Engine", "Video", "VideoServer.cs"));
        Assert.Equal(2, server.Split("OwnMemory.GiveBack();").Length - 1);
        // It only collects: it must run and leave a live object alone.
        var kept = new byte[200_000];
        kept[^1] = 5;
        DogAI.Engine.OwnMemory.GiveBack();
        Assert.Equal(5, kept[^1]);
    }
}
