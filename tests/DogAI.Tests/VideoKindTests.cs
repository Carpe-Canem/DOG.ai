using System.Text;
using System.Text.Json.Nodes;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Text;
using DogAI.Core.Video;
using DogAI.Engine;
using DogAI.Engine.Images;
using DogAI.Engine.Video;

namespace DogAI.Tests;

/// <summary>
/// The second video model, Wan 2.2 I2V 14B, and video LoRAs (M37 step 2: Core, storage and engine; no screen).
/// The 5B's own request body and start lists are pinned where they always were (<c>VideoSecondRoundTests</c>,
/// <c>VideoServerTests</c>); what is pinned here is the kind's, and what a LoRA adds to either. Every LoRA here is
/// made up: names, ranks and shapes, with weights of zero.
/// </summary>
public partial class VideoKindTests : IDisposable
{
    private const long Gb = 1L << 30;
    private const long Mb = 1L << 20;
    private static readonly VideoKind Kind = VideoKinds.I2vA14B;
    private const string Sentence = "A fox runs through the snow.";
    private const long Seed = 4_000_000_123;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-videokind-" + Guid.NewGuid().ToString("N"));

    /// <summary>The video models folder.</summary>
    private string Video => Path.Combine(_root, "models", VideoFolders.Name);

    private string Loras => VideoFolders.LoraFolder(Video);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static byte[] Frame(int seed = 1) => KeptPictureTests.Webp(960, 640, seed: seed);

    private static VideoRequest Asked(IReadOnlyList<VideoLora>? loras = null, long seed = Seed) => Kind.Request(Sentence, PictureShape.Wide, seed, Frame(), loras);

    // ---- The entry ----

    [Fact]
    public void The_entry_is_the_owners_verdict_with_its_files_pinned()
    {
        // Saved by name in a kept clip: the names stay, and a new kind or role goes last.
        Assert.Equal(["Wan22Ti2v5B", "Wan22I2vA14B", "Ltx23"], Enum.GetNames<VideoModelKind>());
        Assert.Equal(["Both", "High", "Low"], Enum.GetNames<VideoLoraRole>());
        Assert.Equal("HighNoiseModel", Enum.GetNames<VideoFileRole>()[^1]);

        Assert.Equal([Kind, VideoKinds.Ltx23], VideoKinds.All);
        Assert.Null(VideoKinds.Of(VideoModelKind.Wan22Ti2v5B));
        Assert.Same(Kind, VideoKinds.Of(VideoModelKind.Wan22I2vA14B));
        Assert.Same(Kind, VideoKinds.ById("wan22-i2v-14b"));
        Assert.Null(VideoKinds.ById(null));
        Assert.Matches("^[a-z0-9-]+$", Kind.Id);
        Assert.Equal("Wan 2.2 I2V 14B", Kind.Title);
        Assert.Equal(VideoDownloads.Title, VideoKinds.TitleOf(VideoModelKind.Wan22Ti2v5B));

        // The owner's decision (2026-12-10): two steps on each expert, guidance 1, 81 frames at 16 a second, from a first frame.
        Assert.Equal((81, 16, 2, 2, 1.0, 5.0, true), (Kind.Frames, Kind.Fps, Kind.Steps, Kind.HighNoiseSteps, Kind.Guidance, Kind.FlowShift, Kind.RequiresStartFrame));
        Assert.Contains("--sage-attn", Kind.Switches);

        // Its files, the low-noise expert first (it is the engine's --diffusion-model), each with its pin.
        Assert.Equal([VideoFileRole.Model, VideoFileRole.HighNoiseModel, VideoFileRole.TextEncoder, VideoFileRole.FastDecoder], Kind.Files.Select(f => f.Role));
        Assert.Same(Kind.Files, VideoDownloads.FilesOf(VideoModelKind.Wan22I2vA14B));
        Assert.Equal(4, VideoDownloads.FilesOf(VideoModelKind.Wan22Ti2v5B).Count);
        Assert.All(Kind.Files, f => Assert.Matches("^[0-9a-f]{64}$", f.Sha256));
        var (low, high) = (Kind.File(VideoFileRole.Model), Kind.File(VideoFileRole.HighNoiseModel));
        Assert.Contains("low_noise", low.FileName);
        Assert.Contains("high_noise", high.FileName);
        Assert.Equal((9_661_569_664, 9_661_569_664), (low.Bytes, high.Bytes));
        Assert.Equal("583d458354129099d5d49e524a857b272007a0cb0ef12dc731f84968521be845", low.Sha256);
        Assert.Equal("18fe5780b0eb4ecb7ee88194ce10d78c375295eabadc110f9fd2961f7914cb14", high.Sha256);
        // The two headers are the same, so each also has the checksum of its first bytes.
        Assert.Matches("^[0-9a-f]{64}$", low.HeadSha256!);
        Assert.Matches("^[0-9a-f]{64}$", high.HeadSha256!);
        Assert.NotEqual(low.HeadSha256, high.HeadSha256);
        Assert.Equal((VideoKinds.DistilledRepo, VideoFolders.DiffusionModels, "Apache 2.0"), (low.Repo, low.Folder, low.Licence));
        Assert.Null(low.Url);
        // The text encoder is the 5B's own file, marked as shared.
        var text = Kind.File(VideoFileRole.TextEncoder);
        Assert.Equal(VideoDownloads.For(VideoFileRole.TextEncoder) with { Shared = true }, text);
        Assert.Equal([VideoFileRole.Model, VideoFileRole.HighNoiseModel, VideoFileRole.FastDecoder], Kind.Own.Select(f => f.Role));
        // The fast decoder from GitHub at a pinned commit, with the trial file's checksum.
        var fast = Kind.File(VideoFileRole.FastDecoder);
        Assert.Equal(("taew2_1.safetensors", 22_642_902L, "04766eac0221b5390b985ae3fdcca652cbb4b1e8b82b28ea7ff89dfad1b1a93f", "MIT"), (fast.FileName, fast.Bytes, fast.Sha256, fast.Licence));
        Assert.Equal($"https://raw.githubusercontent.com/madebyollin/taehv/{VideoKinds.Taew21Commit}/safetensors/taew2_1.safetensors", fast.Url);
        Assert.Matches("^[0-9a-f]{40}$", VideoKinds.Taew21Commit);

        // As a kept clip names them: no decoder of its own.
        Assert.Equal(new VideoFiles(low.FileName, "", text.FileName, fast.FileName, high.FileName, VideoModelKind.Wan22I2vA14B), Kind.Names);
        Assert.Same(Kind.Names, VideoFiles.For(VideoModelKind.Wan22I2vA14B));
        Assert.Same(VideoFiles.Wan22, VideoFiles.For(VideoModelKind.Wan22Ti2v5B));
        Assert.Empty(Kind.Names.Problems());
        Assert.Empty(VideoFiles.Wan22.Problems());
        Assert.NotEmpty((Kind.Names with { Vae = "wan_2.1_vae.safetensors" }).Problems());
        Assert.NotEmpty((VideoFiles.Wan22 with { HighNoise = high.FileName }).Problems());
        Assert.NotEmpty((Kind.Names with { HighNoise = @"C:\x\high.gguf" }).Problems());
    }

    [Fact]
    public void The_kinds_model_is_its_four_files_and_the_lora_folder()
    {
        var model = VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Wan22I2vA14B);
        Assert.Equal(new VideoModel(
            @"D:\m\video\diffusion_models\" + VideoKinds.LowNoiseFile, "", @"D:\m\video\text_encoders\umt5-xxl-encoder-Q8_0.gguf",
            @"D:\m\video\vae\taew2_1.safetensors", VideoModelKind.Wan22I2vA14B, @"D:\m\video\diffusion_models\" + VideoKinds.HighNoiseFile, @"D:\m\video\loras"), model);
        Assert.Equal(["low-noise video model", "high-noise video model", "text encoder", "fast decoder"], model.Files.Select(f => f.Name));
        Assert.DoesNotContain(model.Files, f => f.Path.Length == 0);
        // The 5B's model is its four files as ever, with the same LoRA folder.
        var fiveB = VideoFolders.ModelFor(@"D:\m\video", VideoFiles.Wan22);
        Assert.Equal((VideoModelKind.Wan22Ti2v5B, (string?)null, @"D:\m\video\loras"), (fiveB.Kind, fiveB.HighNoisePath, fiveB.LoraFolder));
        Assert.Equal(4, fiveB.Files.Count);
        Assert.DoesNotContain(VideoFolders.Loras, VideoFolders.All);
    }

    // ---- The request ----

    [Fact]
    public void The_kinds_request_is_one_level_and_needs_a_first_frame()
    {
        var request = Asked();
        Assert.Equal((Sentence, 960, 640, Seed, VideoDecoder.Fast, 81, 16, 2, "euler", 1.0, 5.0, 70, false, false, VideoModelKind.Wan22I2vA14B, 2),
            (request.Prompt, request.Width, request.Height, request.Seed, request.Decoder, request.Frames, request.Fps, request.Steps, request.Sampler,
                request.Guidance, request.FlowShift, request.Compression, request.Preview, request.Faster, request.Kind, request.HighNoiseSteps));
        Assert.Equal(VideoRequest.FixedNegative, request.NegativePrompt);
        Assert.Null(request.Loras);
        Assert.Empty(request.Problems());
        // Its sizes are DOG.ai's Small ones (all three made in the trial), each a multiple of 32.
        Assert.Equal((640, 960), (Kind.Request("x", PictureShape.Tall, 1, KeptPictureTests.Webp(640, 960)).Width, Kind.Request("x", PictureShape.Tall).Height));
        Assert.Equal((768, 768), VideoKind.SizeOf(PictureShape.Square));
        Assert.Empty(Kind.Request("x", PictureShape.Tall, 1, KeptPictureTests.Webp(640, 960)).Problems());
        Assert.Empty(Kind.Request("x", PictureShape.Square, 1, KeptPictureTests.Webp(768, 768)).Problems());

        // What the kind refuses, in words.
        Assert.Contains("Wan 2.2 I2V 14B requires a first frame. Press **Start from a picture…** to add one.", Kind.Request(Sentence, PictureShape.Wide).Problems());
        Assert.Contains("Wan 2.2 I2V 14B has no Faster.", (Asked() with { Faster = true }).Problems().Select(ScreenNames.Plain));
        Assert.Contains("Wan 2.2 I2V 14B has only its fast decoder.", (Asked() with { Decoder = VideoDecoder.Own }).Problems());
        Assert.Contains((Asked() with { HighNoiseSteps = 0 }).Problems(), p => p.StartsWith("Steps on the high-noise model"));
        Assert.Contains((Asked() with { HighNoiseSteps = 51 }).Problems(), p => p.StartsWith("Steps on the high-noise model"));

        // The 5B's request knows nothing of any of it.
        Assert.Empty(new VideoRequest(Sentence).Problems());
        Assert.Equal((VideoModelKind.Wan22Ti2v5B, 0), (new VideoRequest(Sentence).Kind, new VideoRequest(Sentence).HighNoiseSteps));
        Assert.Contains((new VideoRequest(Sentence) with { HighNoiseSteps = 2 }).Problems(), p => p.Contains("two experts"));
        Assert.Contains("The video model isn’t one DOG.ai knows.", (new VideoRequest(Sentence) with { Kind = (VideoModelKind)99 }).Problems());
    }

    // ---- What reaches the engine ----

    private const string Negative = VideoRequest.FixedNegative;

    /// <summary>
    /// The kind's body, written out: the request that passed the M37 trial, field for field and in its order, but for one
    /// value since M41 (the owner's decision): the frames are cut in space only, so the picture no longer jumps.
    /// </summary>
    private static string KindBody(string frame, string loras = "") =>
        "{\"prompt\":\"A fox runs through the snow.\",\"negative_prompt\":\"" + Negative + "\",\"width\":960,\"height\":640,\"seed\":4000000123," +
        "\"video_frames\":81,\"fps\":16,\"sample_params\":{\"sample_method\":\"euler\",\"sample_steps\":2,\"guidance\":{\"txt_cfg\":1},\"flow_shift\":5}," +
        "\"output_format\":\"webm\",\"output_compression\":70,\"preview\":\"none\",\"preview_interval\":4," +
        "\"high_noise_sample_params\":{\"sample_steps\":2},\"init_image\":\"" + frame + "\"," +
        "\"vae_tiling_params\":{\"enabled\":true,\"temporal_tiling\":false,\"tile_size_w\":0,\"tile_size_h\":0,\"target_overlap\":0.5,\"rel_size_w\":0,\"rel_size_h\":0,\"extra_tiling_args\":\"\"}" +
        loras + "}";

    private static string Base64(byte[] bytes) => Convert.ToBase64String(bytes).Replace("+", "\\u002B");

    [Fact]
    public void The_kinds_request_body_is_pinned_whole()
    {
        var frame = Base64(Frame());
        Assert.Equal(KindBody(frame), SdApi.VideoBody(Asked(), Seed).ToJsonString());
        // Never a preview, whatever the request says (not tried at this size; the coordinator takes it off as well).
        Assert.Equal(KindBody(frame), SdApi.VideoBody(Asked() with { Preview = true }, Seed).ToJsonString());

        // LoRAs: a pair (one file for each expert) and a file for both, which is sent twice, the high-noise expert first.
        VideoLora[] loras =
        [
            new("Lanternlight_high_noise.safetensors", 0.8, VideoLoraRole.High),
            new("Lanternlight_low_noise.safetensors", 0.8, VideoLoraRole.Low),
            new(@"motion\Saltmere drift.safetensors"),
        ];
        const string list = ",\"lora\":[" +
            "{\"path\":\"Lanternlight_high_noise.safetensors\",\"multiplier\":0.8,\"is_high_noise\":true}," +
            "{\"path\":\"Lanternlight_low_noise.safetensors\",\"multiplier\":0.8,\"is_high_noise\":false}," +
            "{\"path\":\"motion/Saltmere drift.safetensors\",\"multiplier\":1,\"is_high_noise\":true}," +
            "{\"path\":\"motion/Saltmere drift.safetensors\",\"multiplier\":1,\"is_high_noise\":false}]";
        Assert.Equal(KindBody(frame, list), SdApi.VideoBody(Asked(loras), Seed).ToJsonString());

        // Nothing the trial found useless or harmful is ever in it, and no file is named by more than its place in the folder.
        var body = SdApi.VideoBody(Asked(loras) with { Preview = true }, Seed).ToJsonString();
        foreach (var never in new[] { "end_image", "cache_mode", "cache_option", "moe_boundary", "scheduler", "batch_count", "\"tae\"", ":\\\\", "lora_apply" })
            Assert.DoesNotContain(never, body);
        // high_noise_sample_params holds its steps and nothing else (a guidance there is refused by the engine).
        Assert.Equal(["sample_steps"], SdApi.VideoBody(Asked(), Seed)["high_noise_sample_params"]!.AsObject().Select(p => p.Key));
    }

    [Fact]
    public void A_lora_is_the_only_thing_that_changes_the_5Bs_body_and_only_at_its_end()
    {
        var plain = VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide, Seed);
        var without = SdApi.VideoBody(plain, Seed).ToJsonString();
        Assert.DoesNotContain("lora", without);
        Assert.DoesNotContain("high_noise", without);
        Assert.DoesNotContain("vae_tiling", without);
        // An empty list is no list.
        Assert.Equal(without, SdApi.VideoBody(plain with { Loras = [] }, Seed).ToJsonString());
        // The one model has only the low-noise stage: a file is sent once.
        var with = SdApi.VideoBody(plain with { Loras = [new("Fernwick five.safetensors", 0.6)] }, Seed).ToJsonString();
        Assert.Equal(without[..^1] + ",\"lora\":[{\"path\":\"Fernwick five.safetensors\",\"multiplier\":0.6,\"is_high_noise\":false}]}", with);
        // After Faster's two fields, which stay where they were.
        var faster = SdApi.VideoBody(plain with { Faster = true, Loras = [new("Fernwick five.safetensors")] }, Seed).ToJsonString();
        Assert.EndsWith("\"cache_option\":\"Fn=8,Bn=0,threshold=0.08,warmup=8\",\"lora\":[{\"path\":\"Fernwick five.safetensors\",\"multiplier\":1,\"is_high_noise\":false}]}", faster);
    }

    [Fact]
    public void The_kinds_start_list_is_pinned_whole_and_the_5Bs_gains_only_the_lora_folder()
    {
        var model = VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Wan22I2vA14B);
        string[] files =
        [
            "--listen-ip", "127.0.0.1", "--listen-port", "41235",
            "--diffusion-model", @"D:\m\video\diffusion_models\wan2.2_i2v_A14b_low_noise_lightx2v_4step_720p_260412-Q4_K_M.gguf",
            "--high-noise-diffusion-model", @"D:\m\video\diffusion_models\wan2.2_i2v_A14b_high_noise_lightx2v_4step_720p_260412-Q4_K_M.gguf",
            "--t5xxl", @"D:\m\video\text_encoders\umt5-xxl-encoder-Q8_0.gguf",
            "--taesd", @"D:\m\video\vae\taew2_1.safetensors",
        ];
        string[] rest = ["--serve-html-path", @"D:\e\dogai-blank.html", "--completed-ttl-seconds", "60", "--disable-image-metadata", .. KindSwitches];
        Assert.Equal([.. files, .. rest, "--max-vram", "-3"], VideoServer.Arguments(model, Asked(), 41235, @"D:\e\dogai-blank.html"));
        // The LoRA folder only for a clip with a LoRA, and a plan when part of the card is in use.
        Assert.Equal([.. files, "--lora-model-dir", @"D:\m\video\loras", .. rest, "--max-vram", "17.5"],
            VideoServer.Arguments(model, Asked([new("a.safetensors")]), 41235, @"D:\e\dogai-blank.html", "17.5"));
        foreach (var args in new[] { VideoServer.Arguments(model, Asked(), 1, "b.html"), VideoServer.Arguments(model, Asked([new("a.safetensors")]), 1, "b.html") })
        {
            Assert.Contains("--disable-image-metadata", args);
            Assert.Equal("--max-vram", args[^2]);
            // No decoder of its own, the fast one for the clip itself, LoRAs applied at run time (the engine's default).
            Assert.DoesNotContain(args, a => a is "--vae" or "--taesd-preview-only" or "--lora-apply-mode" or "--offload-to-cpu" or "--mmap" or "-m" or "--model"
                or "--hires-upscalers-dir" or "-v" or "--verbose" or "-o" or "--output");
        }

        // The 5B: the list it always had, whichever way it is asked for. With a LoRA, and only then, the folder and
        // "apply at run time" before --max-vram (merged into the model at load, a full-size clip fails for memory).
        var fiveB = VideoFolders.ModelFor(@"D:\m\video", VideoFiles.Wan22);
        foreach (var quality in Enum.GetValues<VideoQuality>())
        {
            foreach (var faster in new[] { false, true })
            {
                var request = VideoRequest.For(Sentence, quality, PictureShape.Wide, Seed, faster: faster);
                var old = VideoServer.Arguments(fiveB, request.Decoder, 41235, "b.html", "12.4", faster);
                Assert.Equal(old, VideoServer.Arguments(fiveB, request, 41235, "b.html", "12.4"));
                Assert.DoesNotContain("--lora-model-dir", old);
                Assert.DoesNotContain("--lora-apply-mode", old);
                Assert.Equal([.. old.Take(old.Count - 2), "--lora-model-dir", @"D:\m\video\loras", "--lora-apply-mode", "at_runtime", "--max-vram", "12.4"],
                    VideoServer.Arguments(fiveB, request with { Loras = [new("Fernwick five.safetensors")] }, 41235, "b.html", "12.4"));
            }
        }
    }

    /// <summary>
    /// The kind's own start switches, pinned: sage attention, as in every clip of the trial, and the weights straight
    /// from the files to the card (step 2: the same frames, and a clip with 20 GB of RAM free where there was none).
    /// </summary>
    private static readonly string[] KindSwitches = ["--sage-attn", "--params-backend", "disk"];

    // ---- The LoRA list's rules ----

    [Fact]
    public void A_requests_lora_list_is_checked_and_a_refusal_never_repeats_a_path()
    {
        VideoModelKind a14b = VideoModelKind.Wan22I2vA14B, fiveB = VideoModelKind.Wan22Ti2v5B;
        Assert.Empty(VideoLoras.Problems(null, a14b));
        Assert.Empty(VideoLoras.Problems([], fiveB));
        Assert.Empty(VideoLoras.Problems([new("a_high.safetensors", 0.8, VideoLoraRole.High), new("a_low.safetensors", 0.8, VideoLoraRole.Low), new(@"sub\b.safetensors", 2)], a14b));
        Assert.Empty(VideoLoras.Problems([new("five.safetensors", 0.5)], fiveB));

        // Only a file inside the folder, named from there.
        foreach (var path in new[] { @"C:\Users\zqxowner\loras\secret.safetensors", @"..\secret.safetensors", "/etc/secret.safetensors", @"\\server\share\secret.safetensors", "secret.ckpt", "" })
        {
            var said = Assert.Single(VideoLoras.Problems([new(path)], a14b));
            Assert.Equal("A LoRA must be a .safetensors file named by its path inside the video LoRA folder.", said);
            Assert.Contains((Asked() with { Loras = [new(path)] }).Problems(), p => p == said);
        }
        // Strength above 0 and at most 2.
        foreach (var strength in new[] { 0, -1, 2.01, double.NaN })
            Assert.Equal(["A LoRA’s strength must be above 0 and at most 2."], VideoLoras.Problems([new("a.safetensors", strength)], a14b));
        // At most four files, none twice (however its path is spelled).
        var five = Enumerable.Range(1, 5).Select(i => new VideoLora($"l{i}.safetensors")).ToList();
        Assert.Equal(["A video takes at most 4 LoRA files."], VideoLoras.Problems(five, a14b));
        Assert.Equal(["A LoRA file is in the list twice."], VideoLoras.Problems([new(@"sub\a.safetensors"), new("SUB/A.safetensors")], a14b));
        // The 5B is one model: a file for one expert makes no sense there.
        Assert.Equal(["Only a video model with two experts takes a LoRA for one of them."], VideoLoras.Problems([new("a.safetensors", 1, VideoLoraRole.High)], fiveB));
        Assert.NotEmpty(VideoLoras.Problems([new("a.safetensors", 1, (VideoLoraRole)7)], a14b));
    }

    [Fact]
    public void A_kept_clips_loras_are_written_as_paths_inside_the_folder_and_read_back_or_called_damaged()
    {
        VideoLora[] loras = [new(@"sub\a_high.safetensors", 0.8, VideoLoraRole.High), new("a_low.safetensors", 0.8, VideoLoraRole.Low), new("b.safetensors")];
        var json = VideoLoras.ToJson(loras)!;
        Assert.Equal("[{\"path\":\"sub/a_high.safetensors\",\"strength\":0.8,\"role\":\"High\"},{\"path\":\"a_low.safetensors\",\"strength\":0.8,\"role\":\"Low\"},{\"path\":\"b.safetensors\",\"strength\":1,\"role\":\"Both\"}]", json);
        var back = VideoLoras.Read(json, out var damaged)!;
        Assert.False(damaged);
        Assert.Equal([new("sub/a_high.safetensors", 0.8, VideoLoraRole.High), loras[1], loras[2]], back);
        Assert.Null(VideoLoras.ToJson(null));
        Assert.Null(VideoLoras.ToJson([]));
        foreach (var none in new[] { null, "", "  ", "[]", "null" })
        {
            Assert.Null(VideoLoras.Read(none, out damaged));
            Assert.False(damaged);
        }
        foreach (var bad in new[] { "{", "[1]", "\"x\"", "[{\"strength\":1}]", "[{\"path\":\"a.safetensors\",\"strength\":1,\"role\":\"Sideways\"}]", "[{\"path\":\"a.safetensors\",\"role\":\"7\"}]" })
        {
            Assert.Null(VideoLoras.Read(bad, out damaged));
            Assert.True(damaged, bad);
        }
    }

    // ---- Which LoRA is which, by header ----

    [Theory]
    [InlineData(MadeUpVideoLora.Shape.Wan14B, VideoLoraKind.Wan14B, 800)]
    [InlineData(MadeUpVideoLora.Shape.Wan14BKohya, VideoLoraKind.Wan14B, 1200)]
    [InlineData(MadeUpVideoLora.Shape.Wan21I2v, VideoLoraKind.Wan21I2v, 960)]
    [InlineData(MadeUpVideoLora.Shape.Wan5B, VideoLoraKind.Wan5B, 600)]
    [InlineData(MadeUpVideoLora.Shape.OtherWidth, VideoLoraKind.Unusable, 600)]
    [InlineData(MadeUpVideoLora.Shape.NotALora, VideoLoraKind.Unusable, 2)]
    public void A_video_lora_is_told_by_its_tensors_names_and_shapes(MadeUpVideoLora.Shape shape, VideoLoraKind kind, int tensors)
    {
        var path = Path.Combine(Loras, "one.safetensors");
        MadeUpVideoLora.Write(path, shape, rank: 16, weights: false);
        var verdict = VideoLoraLibrary.Recognise(new FileInfo(path));
        Assert.Equal((kind, tensors), (verdict.Kind, verdict.Tensors));
        Assert.Equal(kind != VideoLoraKind.Unusable, verdict.Usable);
        if (shape != MadeUpVideoLora.Shape.NotALora) Assert.Equal(16, verdict.Rank);
        // Which model takes it.
        Assert.Equal(kind is VideoLoraKind.Wan14B or VideoLoraKind.Wan21I2v, VideoLoraKinds.Fits(kind, VideoModelKind.Wan22I2vA14B));
        Assert.Equal(kind == VideoLoraKind.Wan5B, VideoLoraKinds.Fits(kind, VideoModelKind.Wan22Ti2v5B));
        Assert.Equal(kind switch { VideoLoraKind.Unusable => (VideoModelKind?)null, VideoLoraKind.Wan5B => VideoModelKind.Wan22Ti2v5B, _ => VideoModelKind.Wan22I2vA14B }, VideoLoraKinds.ModelOf(kind));
        // The picture recogniser does not take a video LoRA for one of its own.
        using var stream = File.OpenRead(path);
        var asPicture = ImageFileRecognizer.Classify(SafetensorsHeader.Read(stream), "one.safetensors");
        Assert.NotEqual(ImageFileKind.Checkpoint, asPicture.Kind);
    }

    [Fact]
    public void Odd_lora_files_are_unusable_with_a_reason_and_the_part_line_is_a_plain_warning()
    {
        // A LoKr file, a LoRA with nothing for self-attention, and a file with no tensors.
        var lokr = Path.Combine(Loras, "lokr.safetensors");
        VideoModelsTests.WriteSafetensors(lokr, [("diffusion_model.blocks.0.self_attn.q.lokr_w1", [4, 4]), ("diffusion_model.blocks.0.self_attn.q.lokr_w2", [1280, 1280])]);
        Assert.Contains("LoKr", VideoLoraLibrary.Recognise(new FileInfo(lokr)).Note);
        var ffnOnly = Path.Combine(Loras, "ffn.safetensors");
        VideoModelsTests.WriteSafetensors(ffnOnly, [("diffusion_model.blocks.0.ffn.0.lora_A.weight", [8, 5120]), ("diffusion_model.blocks.0.ffn.0.lora_B.weight", [13824, 8])]);
        Assert.Equal(VideoLoraKind.Unusable, VideoLoraLibrary.Recognise(new FileInfo(ffnOnly)).Kind);
        var empty = Path.Combine(Loras, "empty.safetensors");
        VideoModelsTests.WriteSafetensors(empty, []);
        Assert.Equal("This file holds no weights.", VideoLoraLibrary.Recognise(new FileInfo(empty)).Note);
        // Not a safetensors file at all, and the old formats, which are never opened.
        var junk = Path.Combine(Loras, "junk.safetensors");
        File.WriteAllText(junk, "not a model");
        Assert.Equal(VideoLoraKind.Unusable, VideoLoraLibrary.Recognise(new FileInfo(junk)).Kind);
        var pickle = Path.Combine(Loras, "old.ckpt");
        File.WriteAllText(pickle, "x");
        Assert.Equal(ImageFileRecognizer.RefusedNote, VideoLoraLibrary.Recognise(new FileInfo(pickle)).Note);

        // The owner's decision: a Wan 2.1 I2V LoRA is usable, with a line that is always visible.
        Assert.Equal("This LoRA was made for Wan 2.1 I2V 14B. Wan 2.2 applies only part of it, so it may do less than it was made to.", VideoLoraKinds.AppliedInPart);
        Assert.Equal("was made for Wan 2.2 TI2V-5B, not for Wan 2.2 I2V 14B", VideoLoraKinds.OtherModel(VideoLoraKind.Wan5B, VideoModelKind.Wan22I2vA14B));
        Assert.Equal("was made for a Wan 14B model, not for Wan 2.2 TI2V-5B", VideoLoraKinds.OtherModel(VideoLoraKind.Wan14B, VideoModelKind.Wan22Ti2v5B));
    }

    // ---- High and low by the name ----

    [Theory]
    [InlineData("Lanternlight_high_noise.safetensors", VideoLoraRole.High)]
    [InlineData("Lanternlight_low_noise.safetensors", VideoLoraRole.Low)]
    [InlineData("Lanternlight-HighNoise-v2.safetensors", VideoLoraRole.High)]
    [InlineData("LanternlightLowNoise.safetensors", VideoLoraRole.Low)]
    [InlineData("lanternlight.HIGH.safetensors", VideoLoraRole.High)]
    [InlineData("lanternlight low 16.safetensors", VideoLoraRole.Low)]
    [InlineData("lanternlight_highnoise.safetensors", VideoLoraRole.High)]
    [InlineData("sub/low/Lanternlight_high.safetensors", VideoLoraRole.High)] // the folder's name says nothing
    [InlineData("Lanternlight.safetensors", VideoLoraRole.Both)]
    [InlineData("Highlands.safetensors", VideoLoraRole.Both)]                 // whole words only
    [InlineData("Slow_glow_below.safetensors", VideoLoraRole.Both)]
    [InlineData("high_to_low.safetensors", VideoLoraRole.Both)]               // both words say nothing
    [InlineData("H.safetensors", VideoLoraRole.Both)]
    public void A_files_name_says_which_expert_it_is_for(string name, VideoLoraRole role)
    {
        Assert.Equal(role, VideoLoraPairs.RoleOf(name));
        Assert.Equal(role == VideoLoraRole.Both, VideoLoraPairs.Key(name) is null);
    }

    private static VideoLoraFile LoraFile(string path, VideoLoraKind kind = VideoLoraKind.Wan14B) =>
        new(path, @"D:\m\video\loras\" + path.Replace('/', '\\'), 1000, new DateTime(2026, 12, 10), new VideoLoraVerdict(kind, "", kind == VideoLoraKind.Unusable ? 0 : 32, 800));

    [Fact]
    public void Two_files_that_differ_only_by_high_and_low_are_one_lora_and_the_owner_can_change_the_match()
    {
        // What two files of a pair share.
        Assert.Equal(VideoLoraPairs.Key("Lanternlight_high_noise_v2.safetensors"), VideoLoraPairs.Key("Lanternlight_low_noise_v2.safetensors"));
        Assert.Equal(VideoLoraPairs.Key("Kestrel-HighNoise.safetensors"), VideoLoraPairs.Key("kestrel-lownoise.safetensors"));
        Assert.NotEqual(VideoLoraPairs.Key("a/Kestrel_high.safetensors"), VideoLoraPairs.Key("b/Kestrel_low.safetensors"));
        Assert.NotEqual(VideoLoraPairs.Key("Kestrel_high_v1.safetensors"), VideoLoraPairs.Key("Kestrel_low_v2.safetensors"));

        VideoLoraFile[] files =
        [
            LoraFile("Kestrel_low.safetensors"), LoraFile("Kestrel_high.safetensors"),
            LoraFile("Saltmere drift.safetensors"),
            LoraFile("Oldharbour_high.safetensors"),                                  // its other half is not here
            LoraFile("Fernwick_high.safetensors", VideoLoraKind.Wan5B), LoraFile("Fernwick_low.safetensors"),   // two kinds never pair
            LoraFile("junk.safetensors", VideoLoraKind.Unusable),
            LoraFile("Tri_high.safetensors"), LoraFile("Tri_high_noise.safetensors"), LoraFile("Tri_low.safetensors"),   // two highs for one low: no guess
        ];
        var items = VideoLoraPairs.Match(files);
        Assert.DoesNotContain(items, i => i.Path == "junk.safetensors");
        var kestrel = Assert.Single(items, i => i.Path == "Kestrel_high.safetensors");
        Assert.True(kestrel.IsPair);
        Assert.Equal(("Kestrel_high.safetensors", "Kestrel_low.safetensors", false), (kestrel.File.Path, kestrel.Low!.Path, kestrel.HalfOnly));
        Assert.DoesNotContain(items, i => i.Path == "Kestrel_low.safetensors");
        // A pair is one LoRA at one strength: each file to its own expert.
        Assert.Equal([new("Kestrel_high.safetensors", 0.7, VideoLoraRole.High), new("Kestrel_low.safetensors", 0.7, VideoLoraRole.Low)], kestrel.ToRequest(0.7, VideoModelKind.Wan22I2vA14B));
        // A file with neither word goes to both experts.
        var both = Assert.Single(items, i => i.Path == "Saltmere drift.safetensors");
        Assert.Equal((false, VideoLoraRole.Both, false), (both.IsPair, both.Role, both.HalfOnly));
        Assert.Equal([new("Saltmere drift.safetensors", 1, VideoLoraRole.Both)], both.ToRequest(1, VideoModelKind.Wan22I2vA14B));
        // Half a pair is applied to its own expert alone, and says so.
        var half = Assert.Single(items, i => i.Path == "Oldharbour_high.safetensors");
        Assert.Equal((false, VideoLoraRole.High, true), (half.IsPair, half.Role, half.HalfOnly));
        Assert.Equal([new("Oldharbour_high.safetensors", 1, VideoLoraRole.High)], half.ToRequest(1, VideoModelKind.Wan22I2vA14B));
        Assert.All(items.Where(i => i.Path.StartsWith("Fernwick") || i.Path.StartsWith("Tri")), i => Assert.False(i.IsPair));
        // The 5B has one model: whatever a file's name says, it is sent for that one.
        Assert.Equal([new("Fernwick_high.safetensors", 1, VideoLoraRole.Both)], items.Single(i => i.Path == "Fernwick_high.safetensors").ToRequest(1, VideoModelKind.Wan22Ti2v5B));

        // The owner's word comes first: a role, a partner, or "by itself".
        var notes = new Dictionary<string, VideoLoraNote>(StringComparer.OrdinalIgnoreCase)
        {
            ["Saltmere drift.safetensors"] = new(Role: VideoLoraRole.Low, Partner: "Oldharbour_high.safetensors"),
            ["Oldharbour_high.safetensors"] = new(Partner: "Saltmere drift.safetensors"),
            ["Kestrel_high.safetensors"] = new(Partner: VideoLoraNote.NoPartner),
            ["Tri_high.safetensors"] = new(Role: VideoLoraRole.Both),
        };
        var chosen = VideoLoraPairs.Match(files, p => notes.GetValueOrDefault(p, VideoLoraNote.None));
        var made = Assert.Single(chosen, i => i.Path == "Oldharbour_high.safetensors");
        Assert.Equal("Saltmere drift.safetensors", made.Low!.Path);
        // "By itself" splits a pair the names make: both halves are then listed alone.
        Assert.False(chosen.Single(i => i.Path == "Kestrel_high.safetensors").IsPair);
        Assert.Contains(chosen, i => i.Path == "Kestrel_low.safetensors" && i.HalfOnly);
        // With one of the two highs called "both" by the owner, the other pairs with the low.
        Assert.Equal("Tri_low.safetensors", chosen.Single(i => i.Path == "Tri_high_noise.safetensors").Low!.Path);
        Assert.Equal(VideoLoraRole.Both, chosen.Single(i => i.Path == "Tri_high.safetensors").Role);
    }

    // ---- The owner's notes ----

    [Fact]
    public async Task Notes_on_video_loras_are_kept_by_path_inside_the_folder_and_come_back()
    {
        var store = new MemoryDocumentStore();
        var catalog = new VideoLoraCatalog(store);
        await catalog.LoadAsync();
        var changes = 0;
        catalog.Changed += () => changes++;
        Assert.Equal(VideoLoraNote.None, catalog.NoteFor("Kestrel_high.safetensors"));
        Assert.Equal(("Kestrel_high", 1.0), (catalog.NameOf("Kestrel_high.safetensors"), catalog.StrengthOf("Kestrel_high.safetensors")));

        await catalog.SetNameAsync(@"sub\Kestrel_high.safetensors", "  Kestrel  ");
        await catalog.SetStarAsync("sub/Kestrel_high.safetensors", true);
        await catalog.SetGroupAsync("sub/Kestrel_high.safetensors", "Motion");
        await catalog.SetWordsAsync("sub/Kestrel_high.safetensors", "kestrel hover, wings spread");
        await catalog.SetStrengthAsync("sub/Kestrel_high.safetensors", 0.8);
        await catalog.SetRoleAsync("Saltmere drift.safetensors", VideoLoraRole.Low);
        await catalog.SetPartnerAsync("Oldharbour_high.safetensors", "Saltmere drift.safetensors");
        await catalog.UsedAsync([new("sub/Kestrel_high.safetensors")], new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc));
        Assert.Equal(8, changes);

        var again = new VideoLoraCatalog(store);
        await again.LoadAsync();
        var note = again.NoteFor("SUB/kestrel_high.safetensors");
        Assert.Equal(("Kestrel", true, "Motion", "kestrel hover, wings spread", 0.8), (note.Name, note.Starred, note.Group, note.Words, note.Strength));
        Assert.Equal(new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc), note.UsedAt);
        Assert.Equal(["kestrel hover", "wings spread"], again.WordsOf("sub/Kestrel_high.safetensors"));
        Assert.Equal("Kestrel", again.NameOf("sub/Kestrel_high.safetensors"));
        Assert.Equal(VideoLoraRole.Low, again.NoteFor("Saltmere drift.safetensors").Role);
        // A partner is written on both files.
        Assert.Equal("Saltmere drift.safetensors", again.NoteFor("Oldharbour_high.safetensors").Partner);
        Assert.Equal("Oldharbour_high.safetensors", again.NoteFor("Saltmere drift.safetensors").Partner);
        // Given another partner, the old one is free again; "by itself" and "follow the names" are kept apart.
        await again.SetPartnerAsync("Oldharbour_high.safetensors", "Tri_low.safetensors");
        Assert.Null(again.NoteFor("Saltmere drift.safetensors").Partner);
        Assert.Equal("Oldharbour_high.safetensors", again.NoteFor("Tri_low.safetensors").Partner);
        await again.SetPartnerAsync("Oldharbour_high.safetensors", VideoLoraNote.NoPartner);
        Assert.Equal(VideoLoraNote.NoPartner, again.NoteFor("Oldharbour_high.safetensors").Partner);
        Assert.Null(again.NoteFor("Tri_low.safetensors").Partner);
        // A deleted file's note goes, and nothing still points at it.
        await again.SetPartnerAsync("Tri_low.safetensors", "sub/Kestrel_high.safetensors");
        await again.ForgetAsync("sub/Kestrel_high.safetensors");
        Assert.Equal(VideoLoraNote.None, again.NoteFor("sub/Kestrel_high.safetensors"));
        Assert.Null(again.NoteFor("Tri_low.safetensors").Partner);
        // Back to nothing set: a strength of 1 and an emptied name are no note.
        await again.SetStrengthAsync("x.safetensors", 1);
        await again.SetNameAsync("x.safetensors", "");
        Assert.Equal(VideoLoraNote.None, again.NoteFor("x.safetensors"));

        // Refused in words that never repeat what was given.
        foreach (var bad in new[] { @"C:\Users\zqxowner\x.safetensors", @"..\x.safetensors" })
        {
            var e = await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetStarAsync(bad, true));
            Assert.DoesNotContain("zqxowner", e.Message);
            Assert.Equal("That isn’t a file inside the video LoRA folder.", e.Message);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetPartnerAsync("a.safetensors", "a.safetensors"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetStrengthAsync("a.safetensors", 2.5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetWordsAsync("a.safetensors", new string('w', VideoLoraCatalog.MaxWords + 1)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetNameAsync("a.safetensors", new string('n', LoraNotes.MaxName + 1)));
    }

    [Fact]
    public async Task A_notes_document_written_by_hand_is_read_defensively()
    {
        var store = new MemoryDocumentStore();
        await store.SaveAsync(VideoLoraCatalog.Key, new VideoLoraDocument
        {
            Notes =
            {
                [@"C:\Users\zqxowner\x.safetensors"] = new("Full path"),
                [@"..\up.safetensors"] = new("Up"),
                ["fine.safetensors"] = new(new string('n', 200), true, new string('g', 200), (VideoLoraRole)9, @"C:\elsewhere\p.safetensors", new string('w', 900), 7),
                ["kept.safetensors"] = new("Kept\nname", Group: "Motion", Role: VideoLoraRole.High, Partner: @"sub\other.safetensors", Strength: 1.5),
                ["nothing.safetensors"] = new(),
            },
        });
        var catalog = new VideoLoraCatalog(store);
        await catalog.LoadAsync();
        Assert.Equal(VideoLoraNote.None, catalog.NoteFor(@"C:\Users\zqxowner\x.safetensors"));
        Assert.Equal(VideoLoraNote.None, catalog.NoteFor(@"..\up.safetensors"));
        // Only what this class would have written is kept of a note.
        Assert.Equal(new VideoLoraNote(Starred: true), catalog.NoteFor("fine.safetensors"));
        var kept = catalog.NoteFor("kept.safetensors");
        Assert.Equal(("Motion", VideoLoraRole.High, "sub/other.safetensors", 1.5), (kept.Group, kept.Role, kept.Partner, kept.Strength));
        Assert.DoesNotContain('\n', kept.Name!);
        // A catalog without a store works in memory (tests, a first start).
        var loose = new VideoLoraCatalog();
        await loose.LoadAsync();
        await loose.SetStarAsync("a.safetensors", true);
        Assert.True(loose.NoteFor("a.safetensors").Starred);
    }

    // ---- The files on this PC ----

    /// <summary>A GGUF that says it is a Wan model, with a tensor list of this shape and <paramref name="salt"/> among its first bytes.</summary>
    private static void WriteWanGguf(string path, string salt, int width = 5120, int channels = 36, int blocks = 40, bool imageAttention = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tensors = new List<(string Name, long[] Dims)> { ("patch_embedding.weight", [2, 2, 1, channels, width]) };
        for (var b = 0; b < blocks; b++) tensors.Add(($"blocks.{b}.self_attn.q.weight", [width, width]));
        if (imageAttention) tensors.Add(("blocks.0.cross_attn.k_img.weight", [width, width]));
        using var w = new BinaryWriter(File.Create(path), Encoding.UTF8);
        void Str(string s) { var bytes = Encoding.UTF8.GetBytes(s); w.Write((ulong)bytes.Length); w.Write(bytes); }
        w.Write(Encoding.ASCII.GetBytes("GGUF"));
        w.Write(3u);
        w.Write((ulong)tensors.Count);
        w.Write(1UL);
        Str("general.architecture");
        w.Write(8u);
        Str("wan");
        ulong offset = 0;
        foreach (var (name, dims) in tensors)
        {
            Str(name);
            w.Write((uint)dims.Length);
            foreach (var d in dims) w.Write((ulong)d);
            w.Write(0u);
            w.Write(offset);
            offset += 32;
        }
        w.Write(Encoding.ASCII.GetBytes(salt.PadRight(64)));
        w.Write(new byte[32 * tensors.Count]);
    }

    private string PathOf(VideoDownload file) => Path.Combine(Video, file.PartName);

    /// <summary>The kind's four files, made up; and the kind's list with the two experts' first-bytes checksums as these files have them.</summary>
    private IReadOnlyList<VideoDownload> WriteKindFiles(bool textEncoder = true)
    {
        WriteWanGguf(PathOf(Kind.File(VideoFileRole.Model)), "the low-noise expert");
        WriteWanGguf(PathOf(Kind.File(VideoFileRole.HighNoiseModel)), "the high-noise expert");
        if (textEncoder) VideoModelsTests.WriteUmt5(PathOf(Kind.File(VideoFileRole.TextEncoder)));
        VideoModelsTests.WriteSafetensors(PathOf(Kind.File(VideoFileRole.FastDecoder)), VideoModelsTests.FastDecoderTensors(16));
        return Set();
    }

    private IReadOnlyList<VideoDownload> Set() =>
        [.. Kind.Files.Select(f => f.HeadSha256 is null ? f : f with { HeadSha256 = VideoLibrary.HeadOf(new FileInfo(PathOf(f))) })];

    private void WriteFiveB()
    {
        foreach (var role in new[] { VideoFileRole.Model, VideoFileRole.Vae, VideoFileRole.FastDecoder })
        {
            var tensors = role switch { VideoFileRole.Model => VideoModelsTests.Wan22ModelTensors(), VideoFileRole.Vae => VideoModelsTests.Wan22VaeTensors(), _ => VideoModelsTests.FastDecoderTensors() };
            VideoModelsTests.WriteSafetensors(Path.Combine(Video, VideoDownloads.For(role).PartName), tensors);
        }
        VideoModelsTests.WriteUmt5(Path.Combine(Video, VideoDownloads.For(VideoFileRole.TextEncoder).PartName));
    }

    [Fact]
    public void A_wan_gguf_is_an_expert_by_its_tensors_and_nothing_says_high_or_low()
    {
        static IReadOnlyDictionary<string, long[]> Of(int width, int channels, int blocks, bool image = false)
        {
            var d = new Dictionary<string, long[]> { ["patch_embedding.weight"] = [2, 2, 1, channels, width] };
            for (var b = 0; b < blocks; b++) d[$"blocks.{b}.self_attn.q.weight"] = [width, width];
            if (image) d["img_emb.proj.1.weight"] = [1280, width];
            return d;
        }
        Assert.Equal(VideoFileKind.Wan22I2vExpert, VideoFileRecognizer.ClassifyWanGguf(Of(5120, 36, 40)).Kind);
        // Wan 2.1's image-to-video model, the 14B text-to-video one, the 5B as GGUF, a smaller Wan: none is DOG.ai's.
        Assert.Equal(VideoFileKind.OtherWan, VideoFileRecognizer.ClassifyWanGguf(Of(5120, 36, 40, image: true)).Kind);
        Assert.Equal(VideoFileKind.OtherWan, VideoFileRecognizer.ClassifyWanGguf(Of(5120, 16, 40)).Kind);
        Assert.Equal(VideoFileKind.OtherWan, VideoFileRecognizer.ClassifyWanGguf(Of(3072, 48, 30)).Kind);
        Assert.Equal(VideoFileKind.OtherWan, VideoFileRecognizer.ClassifyWanGguf(Of(1536, 16, 30)).Kind);
        Assert.Equal(VideoFileKind.Unknown, VideoFileRecognizer.ClassifyWanGguf(new Dictionary<string, long[]>()).Kind);
        // Which file fills which place.
        Assert.Equal(VideoFileKind.Wan22I2vExpert, VideoFileVerdict.KindFor(VideoFileRole.Model, VideoModelKind.Wan22I2vA14B));
        Assert.Equal(VideoFileKind.Wan22I2vExpert, VideoFileVerdict.KindFor(VideoFileRole.HighNoiseModel, VideoModelKind.Wan22I2vA14B));
        Assert.Equal(VideoFileKind.Wan21FastDecoder, VideoFileVerdict.KindFor(VideoFileRole.FastDecoder, VideoModelKind.Wan22I2vA14B));
        Assert.Equal(VideoFileKind.Umt5Encoder, VideoFileVerdict.KindFor(VideoFileRole.TextEncoder, VideoModelKind.Wan22I2vA14B));
        Assert.Equal(VideoFileKind.Wan22Model, VideoFileVerdict.KindFor(VideoFileRole.Model, VideoModelKind.Wan22Ti2v5B));
        Assert.Equal(VideoFileKind.Wan22FastDecoder, VideoFileVerdict.KindFor(VideoFileRole.FastDecoder, VideoModelKind.Wan22Ti2v5B));
    }

    [Fact]
    public void The_kinds_files_are_found_and_a_swapped_or_foreign_expert_is_not_used()
    {
        // Nothing there: every file is missing, and nothing was created by looking.
        var nothing = VideoLibrary.Look(Video, VideoModelKind.Wan22I2vA14B);
        Assert.Equal(("none", false, 4), (nothing.State, nothing.Ready, nothing.ToDownload.Count));
        Assert.False(Directory.Exists(Video));

        var set = WriteKindFiles();
        var look = VideoLibrary.Look(Video, VideoModelKind.Wan22I2vA14B, set);
        Assert.Equal(("ready", true, VideoModelKind.Wan22I2vA14B), (look.State, look.Ready, look.Kind));
        Assert.Equal([VideoFileRole.Model, VideoFileRole.HighNoiseModel, VideoFileRole.TextEncoder, VideoFileRole.FastDecoder], look.Files.Select(f => f.Role));
        Assert.All(look.Files, f => Assert.Equal(VideoModelKind.Wan22I2vA14B, f.Kind));
        Assert.Empty(look.Others);
        // Against the real pins these made-up experts are not DOG.ai's own files: not used, and the reason is said.
        var real = VideoLibrary.Look(Video, VideoModelKind.Wan22I2vA14B);
        Assert.False(real.Ready);
        Assert.Equal([VideoFileRole.Model, VideoFileRole.HighNoiseModel], real.Wrong.Select(f => f.Role));
        Assert.All(real.Wrong, f => Assert.Contains("isn’t the one DOG.ai downloads", f.Note));
        Assert.Empty(real.ToDownload);

        // The 5B's look of the same folder lists none of the kind's files as other files, and the other way round.
        WriteFiveB();
        MadeUpVideoLora.Write(Path.Combine(Loras, "Kestrel_high.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);
        var fiveB = VideoLibrary.Look(Video);
        Assert.True(fiveB.Ready);
        Assert.Empty(fiveB.Others);
        Assert.Empty(VideoLibrary.Look(Video, VideoModelKind.Wan22I2vA14B, set).Others);
        // The 5B's fast decoder is not the kind's, nor the kind's the 5B's.
        File.Copy(Path.Combine(Video, VideoDownloads.For(VideoFileRole.FastDecoder).PartName), PathOf(Kind.File(VideoFileRole.FastDecoder)), overwrite: true);
        var wrongDecoder = VideoLibrary.Look(Video, VideoModelKind.Wan22I2vA14B, set);
        Assert.Equal([VideoFileRole.FastDecoder], wrongDecoder.Wrong.Select(f => f.Role));
        VideoModelsTests.WriteSafetensors(PathOf(Kind.File(VideoFileRole.FastDecoder)), VideoModelsTests.FastDecoderTensors(16));

        // The two experts under each other's names: both are refused, in words that say what happened.
        var (low, high) = (PathOf(Kind.File(VideoFileRole.Model)), PathOf(Kind.File(VideoFileRole.HighNoiseModel)));
        File.Move(low, low + ".x");
        File.Move(high, low);
        File.Move(low + ".x", high);
        // (The same sizes and, within a second, dates: the checksum of the first bytes is read again only when those change.)
        File.SetLastWriteTimeUtc(low, DateTime.UtcNow.AddMinutes(1));
        File.SetLastWriteTimeUtc(high, DateTime.UtcNow.AddMinutes(2));
        var swapped = VideoLibrary.Look(Video, VideoModelKind.Wan22I2vA14B, set);
        Assert.False(swapped.Ready);
        Assert.Equal(2, swapped.Wrong.Count);
        Assert.Contains("the high-noise model under the low-noise model’s name", swapped.Wrong[0].Note);
        Assert.Contains("the low-noise model under the high-noise model’s name", swapped.Wrong[1].Note);

        // A model of another shape under an expert's name.
        WriteWanGguf(low, "another", width: 5120, channels: 16);
        Assert.Contains(VideoLibrary.Look(Video, VideoModelKind.Wan22I2vA14B, set).Wrong, f => f.Role == VideoFileRole.Model && f.Note.Contains("another version or size"));
        // Arriving is said for a file a download still brings.
        Assert.Equal(VideoFileStatus.Arriving, VideoLibrary.Look(Video, VideoModelKind.Wan22I2vA14B, set, [VideoFileRole.Model]).Files[0].Status);
    }

    [Fact]
    public void Deleting_one_models_set_keeps_the_text_encoder_while_the_other_model_is_here()
    {
        WriteKindFiles();
        WriteFiveB();
        var text = Path.Combine(Video, VideoDownloads.For(VideoFileRole.TextEncoder).PartName);
        File.WriteAllText(PathOf(Kind.File(VideoFileRole.HighNoiseModel)) + ".part", "x");
        MadeUpVideoLora.Write(Path.Combine(Loras, "Kestrel_high.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);

        Assert.Null(VideoLibrary.DeleteModel(Video, VideoModelKind.Wan22I2vA14B));
        Assert.All(Kind.Own, f => Assert.False(File.Exists(PathOf(f))));
        Assert.False(File.Exists(PathOf(Kind.File(VideoFileRole.HighNoiseModel)) + ".part"));
        Assert.True(File.Exists(text));
        Assert.True(VideoLibrary.Look(Video).Ready);
        // LoRAs are the owner's files, not the model's.
        Assert.True(File.Exists(Path.Combine(Loras, "Kestrel_high.safetensors")));

        // The other way round: the 5B goes, and the encoder stays for the 14B's experts.
        WriteKindFiles(textEncoder: false);
        Assert.Null(VideoLibrary.DeleteModel(Video));
        Assert.False(File.Exists(Path.Combine(Video, VideoDownloads.For(VideoFileRole.Model).PartName)));
        Assert.True(File.Exists(text));
        // With neither model's own files left, it goes with the set that is deleted.
        Assert.Null(VideoLibrary.DeleteModel(Video, VideoModelKind.Wan22I2vA14B));
        Assert.False(File.Exists(text));
    }

    [Fact]
    public void The_lora_folder_is_listed_by_header_and_only_its_own_files_can_be_deleted()
    {
        Assert.Empty(VideoLoraLibrary.Look(null));
        Assert.Empty(VideoLoraLibrary.Look(Video));
        Assert.False(Directory.Exists(Loras));

        MadeUpVideoLora.Write(Path.Combine(Loras, "Kestrel_high.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "motion", "Oldharbour sway.safetensors"), MadeUpVideoLora.Shape.Wan21I2v, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "five", "Fernwick.safetensors"), MadeUpVideoLora.Shape.Wan5B, weights: false);
        File.WriteAllText(Path.Combine(Loras, "old.pt"), "x");
        File.WriteAllText(Path.Combine(Loras, "notes.txt"), "x");
        var files = VideoLoraLibrary.Look(Video);
        Assert.Equal(["five/Fernwick.safetensors", "Kestrel_high.safetensors", "motion/Oldharbour sway.safetensors", "old.pt"], files.Select(f => f.Path));
        Assert.Equal([VideoLoraKind.Wan5B, VideoLoraKind.Wan14B, VideoLoraKind.Wan21I2v, VideoLoraKind.Unusable], files.Select(f => f.Verdict.Kind));
        Assert.All(files, f => Assert.True(File.Exists(f.FullPath)));
        Assert.Equal(Loras, VideoLoraLibrary.Ensure(Video));

        // Delete: a file of the folder by its path inside it, and nothing else.
        File.WriteAllText(Path.Combine(Video, "outside.safetensors"), "x");
        Assert.NotNull(VideoLoraLibrary.Delete(Video, @"..\outside.safetensors"));
        Assert.NotNull(VideoLoraLibrary.Delete(Video, Path.Combine(Video, "outside.safetensors")));
        Assert.Equal("That isn’t a LoRA file.", VideoLoraLibrary.Delete(Video, "notes.txt"));
        Assert.True(File.Exists(Path.Combine(Video, "outside.safetensors")));
        Assert.True(File.Exists(Path.Combine(Loras, "notes.txt")));
        Assert.Null(VideoLoraLibrary.Delete(Video, "motion/Oldharbour sway.safetensors"));
        Assert.Null(VideoLoraLibrary.Delete(Video, "old.pt"));
        Assert.Equal(["five/Fernwick.safetensors", "Kestrel_high.safetensors"], VideoLoraLibrary.Look(Video).Select(f => f.Path));
    }

    // ---- Before the engine is asked, and what it says back ----

    [Fact]
    public async Task A_lora_that_is_gone_or_another_models_is_refused_before_the_program_starts_by_file_name_only()
    {
        WriteKindFiles();
        WriteFiveB();
        MadeUpVideoLora.Write(Path.Combine(Loras, "sub", "Kestrel_high.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Oldharbour sway.safetensors"), MadeUpVideoLora.Shape.Wan21I2v, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Fernwick.safetensors"), MadeUpVideoLora.Shape.Wan5B, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Otherwide.safetensors"), MadeUpVideoLora.Shape.OtherWidth, weights: false);
        var model = VideoFolders.ModelFor(Video, VideoModelKind.Wan22I2vA14B);
        var fiveB = VideoFolders.ModelFor(Video, VideoFiles.Wan22);
        var plain = VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide, Seed);

        Assert.Null(VideoServer.LoraProblem(model, Asked()));
        Assert.Null(VideoServer.LoraProblem(model, Asked([new("sub/Kestrel_high.safetensors", 1, VideoLoraRole.High), new("Oldharbour sway.safetensors")])));
        Assert.Null(VideoServer.LoraProblem(fiveB, plain with { Loras = [new("Fernwick.safetensors")] }));

        var gone = VideoServer.LoraProblem(model, Asked([new("sub/Missing_low.safetensors")]))!;
        Assert.Equal("The LoRA Missing_low isn’t in the video LoRA folder anymore.", ScreenNames.Plain(gone));
        var other = VideoServer.LoraProblem(model, Asked([new("Fernwick.safetensors")]))!;
        Assert.Equal("The LoRA Fernwick was made for Wan 2.2 TI2V-5B, not for Wan 2.2 I2V 14B.", ScreenNames.Plain(other));
        Assert.Equal("The LoRA Kestrel_high was made for a Wan 14B model, not for Wan 2.2 TI2V-5B.",
            ScreenNames.Plain(VideoServer.LoraProblem(fiveB, plain with { Loras = [new("sub/Kestrel_high.safetensors")] })!));
        Assert.Equal("The LoRA Otherwide isn’t a LoRA a video model can use.", ScreenNames.Plain(VideoServer.LoraProblem(model, Asked([new("Otherwide.safetensors")]))!));
        foreach (var said in new[] { gone, other }) Assert.DoesNotContain(_root, said);

        // The engine itself refuses the same, and a model that is not the request's, before any program is started.
        var paths = new AppPaths(Path.Combine(_root, "data"));
        using var http = new LoopbackHttp();
        using var server = new VideoServer(http, new SdServerLocator(paths), paths);
        var e = await Assert.ThrowsAsync<VideoEngineException>(() => server.MakeAsync(model, Asked([new("Fernwick.safetensors")])));
        Assert.Equal(other, e.Message);
        e = await Assert.ThrowsAsync<VideoEngineException>(() => server.MakeAsync(fiveB, Asked()));
        Assert.Equal("The video model isn’t the one this clip was asked of.", e.Message);
        e = await Assert.ThrowsAsync<VideoEngineException>(() => server.MakeAsync(model, plain));
        Assert.Equal("The video model isn’t the one this clip was asked of.", e.Message);
        Assert.False(server.IsRunning);
    }

    [Fact]
    public void The_engines_line_about_an_applied_lora_reaches_the_log_as_a_count_and_never_with_its_path()
    {
        // The engine's own line, as it prints it (the path here is made up).
        const string line = @"[I] diffusion: (800 / 960) LoRA tensors have been applied, lora_file_path = D:\zqxmodels\video\loras\Zqxsecret_high_noise.safetensors --- lora.hpp:1136";
        Assert.Equal("a LoRA was applied (800 of 960 tensors)", VideoServer.AppliedLoras(line));
        // Glued to the end of a progress bar, as it once was.
        Assert.Equal("a LoRA was applied (0 of 800 tensors)", VideoServer.AppliedLoras("  |==================================================| 2/2 - 17.42s/it" + line.Replace("800 / 960", "0 / 800")));
        Assert.Equal("a LoRA was applied", VideoServer.AppliedLoras(@"lora_file_path = D:\zqxmodels\Zqxsecret.safetensors"));
        Assert.Null(VideoServer.AppliedLoras("[I] apply lora at runtime --- stable-diffusion.cpp:1"));
        // The filter both engines' lines pass through drops any line with that mark, whatever else it says.
        var filter = new PictureLogFilter();
        Assert.False(filter.Allows(line));
        Assert.True(filter.Allows("[I] apply lora at runtime --- stable-diffusion.cpp:1"));

        var paths = new AppPaths(Path.Combine(_root, "data"));
        using var http = new LoopbackHttp();
        using var server = new VideoServer(http, new SdServerLocator(paths), paths);
        var (output, logged) = (new List<string>(), new List<string>());
        server.Output += output.Add;
        server.Logged += logged.Add;
        server.Remember(line);
        server.Remember("[I] apply lora at runtime --- stable-diffusion.cpp:1");
        Assert.Equal(2, output.Count);
        Assert.Equal(["a LoRA was applied (800 of 960 tensors)", "[I] apply lora at runtime --- stable-diffusion.cpp:1"], logged);
        Assert.DoesNotContain(logged, l => l.Contains("zqx", StringComparison.OrdinalIgnoreCase) || l.Contains(@":\"));

        // The engine out of RAM: its reason for the failed clip is a line about shapes, so its log line decides the words.
        Assert.False(server.RanOutOfRam);
        server.Remember("[E] RAM graph capacity exceeded. Requested 136963456 bytes, 0 bytes available, 0 bytes resident, pending device commit is 7294519936 bytes --- model_manager.cpp:1359");
        Assert.True(server.RanOutOfRam);
        Assert.Equal("The PC ran out of free memory (RAM) while the video was being made. Close other programs, then try again.", VideoKindWords.OutOfRam);
    }

    [Fact]
    public void A_failed_clips_reason_never_carries_a_lora_path_to_the_screen()
    {
        // The engine's own words about a LoRA name the file by its full path: none of them is passed on.
        foreach (var said in new[]
        {
            @"LoRA 'D:\zqxmodels\video\loras\Zqxsecret_high.safetensors' has no matching model weights",
            @"failed to load lora D:\zqxmodels\video\loras\Zqxsecret_high.safetensors",
            "lora apply failed",
        })
        {
            Assert.Equal(VideoKindWords.LoraNotApplied, SdApi.VideoJobError(said));
        }
        // Any other message loses a full path it holds, quoted or not, spaces and all.
        Assert.Equal("failed to open (a file)", SdApi.VideoJobError(@"failed to open 'D:\zqx models\video\vae\x y.safetensors'"));
        Assert.Equal("cannot read (a file)", SdApi.VideoJobError(@"cannot read D:\zqx models\video\vae\x y.safetensors: no such file"));
        Assert.Equal("cannot read (a file)", SdApi.VideoJobError(@"cannot read \\zqxserver\share\x.gguf"));
        Assert.Equal("diffusion output shape [] does not match input", SdApi.VideoJobError("diffusion output shape [] does not match input"));
        Assert.Null(SdApi.VideoJobError(null));
        Assert.Equal("", SdApi.VideoJobError(""));

        // As a job's answer carries it.
        var job = SdApi.ParseVideoJob(new JsonObject { ["status"] = "failed", ["error"] = @"LoRA 'D:\zqxmodels\video\loras\Zqxsecret_high.safetensors' has no matching model weights" });
        Assert.Equal(VideoKindWords.LoraNotApplied, job.Error);
        job = SdApi.ParseVideoJob(new JsonObject { ["status"] = "failed", ["error"] = new JsonObject { ["code"] = "x", ["message"] = @"cannot read D:\zqxmodels\a.gguf" } });
        Assert.Equal("cannot read (a file)", job.Error);
    }

    // ---- The card and the PC's memory ----

    private sealed class Rig
    {
        public List<string> Events { get; } = [];
        public CardDoor Door { get; } = new();
        public FakeChatModel Chat { get; }
        public FakeImageEngine Images { get; }
        public FakeVideoEngine Video { get; }
        public DoorGuest Search { get; }
        public FakeCard Card { get; }
        public CardCoordinator Coordinator { get; }
        public IVideoEngine Engine => Coordinator;
        public List<string> Notes { get; } = [];

        public Rig(bool chatLoaded = false, long? cardTotal = null, long? freeRam = 48 * Gb)
        {
            Chat = new FakeChatModel { Events = Events };
            if (chatLoaded) Chat.Loaded();
            Images = new FakeImageEngine { Events = Events };
            Video = new FakeVideoEngine { Events = Events };
            Search = new DoorGuest("the document search model", Door) { Events = Events };
            Card = new FakeCard(Chat, Images) { ChatBytes = 9 * Gb, FreeRam = freeRam };
            if (cardTotal is { } total) Card.Total = total;
            Coordinator = new CardCoordinator(Images, Chat, Card, _ => (long)(6.5 * Gb), [Search], Video, Door) { PollInterval = TimeSpan.FromMilliseconds(5) };
            Coordinator.Noted += Notes.Add;
        }

        public string Order() { lock (Events) return string.Join(" ", Events); }
    }

    /// <summary>The kind's model with a file at each of its paths (the coordinator only asks that they are there).</summary>
    private VideoModel StandInModel(VideoModelKind kind = VideoModelKind.Wan22I2vA14B)
    {
        var model = VideoFolders.ModelFor(Video, kind);
        foreach (var (path, _) in model.Files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }
        return model;
    }

    [Fact]
    public async Task The_kinds_clip_takes_the_whole_card_like_any_clip_and_is_told_what_is_free()
    {
        var model = StandInModel();
        var memory = Kind.Memory;
        var rig = new Rig(chatLoaded: true);
        VideoLora[] loras = [new("Zqxsecret_high_noise.safetensors", 1, VideoLoraRole.High), new("Zqxsecret_low_noise.safetensors", 1, VideoLoraRole.Low)];
        var made = await rig.Engine.MakeAsync(model, Asked(loras) with { Preview = true });
        Assert.Equal(81, made.Frames);
        // The chat model was set aside first, as for any clip, and comes back with the next message.
        Assert.Equal("rest make made", rig.Order());
        Assert.True(await rig.Chat.AskAsync());
        // A free 24 GB card: the engine places the model itself, and is told what DOG.ai measured.
        Assert.Equal(23 * Gb, rig.Video.Told[0]);
        Assert.Equal(48 * Gb, rig.Video.ToldRam[0]);
        var sent = rig.Video.Made[0].Request;
        Assert.Equal("-3", VideoMemory.EnginePlan(rig.Video.Told[0], sent, rig.Video.ToldRam[0]));
        // No previews for this kind, whatever was asked.
        Assert.False(sent.Preview);
        Assert.Equal(loras, sent.Loras);
        Assert.Same(model, rig.Video.Made[0].Model);
        // The log line names the model, and never a LoRA.
        Assert.StartsWith("Wan 2.2 I2V 14B takes the whole card; the chat model", rig.Notes[^1]);
        Assert.DoesNotContain(rig.Notes, n => n.Contains("Zqxsecret", StringComparison.OrdinalIgnoreCase));
        Assert.False(rig.Coordinator.IsBusy);
        Assert.False(rig.Door.IsClosed);

        // An unmeasurable card goes ahead, told nothing; RAM that could not be measured is not held against the clip.
        var blind = new Rig { Card = { Unmeasurable = true } };
        await blind.Engine.MakeAsync(model, Asked());
        Assert.Null(blind.Video.Told[0]);
        var noRam = new Rig(freeRam: null);
        await noRam.Engine.MakeAsync(model, Asked());
        Assert.Single(noRam.Video.Made);

        // The whole-card line and the plan under it.
        Assert.False(memory.Crowded(memory.WholeCardFree));
        Assert.False(memory.Crowded(null));
        Assert.Equal("-3", memory.PlanFor(memory.WholeCardFree));
        Assert.Equal("-3", memory.PlanFor(null));
        Assert.True(memory.LeastCardFree <= memory.LoraLeastCardFree && memory.LoraLeastCardFree <= memory.WholeCardFree);
        Assert.Equal(memory.RamNeed, memory.RamNeedFor(Asked()));
        Assert.Equal(memory.RamNeed + memory.RamFirstLora, memory.RamNeedFor(Asked(loras)));
    }

    [Fact]
    public void The_kinds_memory_lines_are_the_ones_measured_in_the_app()
    {
        var memory = Kind.Memory;
        // The card (step 2, another program on it): the engine refuses a plan under 9.4 GiB, 12 with a LoRA, and takes
        // 1.7 GiB more than it is told, 2.6 with a LoRA.
        // Since M38 step 2 the least card without a LoRA is 15.5 GiB (13 before): the pinned engine refused every plan
        // up to 12.1 GiB and made the clip with 12.3.
        Assert.Equal(22 * Gb, memory.WholeCardFree);
        Assert.Equal(15 * Gb + Gb / 2, memory.LeastCardFree);
        Assert.Equal(17 * Gb, memory.LoraLeastCardFree);
        Assert.Equal(15 * Gb + Gb / 2, memory.LeastCardFreeFor(Asked()));
        Assert.Equal(17 * Gb, memory.LeastCardFreeFor(Asked([new("a.safetensors")])));
        Assert.Equal("12.5", memory.PlanFor(memory.LeastCardFree));
        Assert.Equal("10.0", memory.PlanFor(13 * Gb));
        Assert.Equal("12.5", memory.PlanFor(15 * Gb + Gb / 2));
        Assert.Equal("9.8", memory.PlanFor(12 * Gb + 880 * Mb));
        Assert.Equal("17.8", memory.PlanFor(20 * Gb + 880 * Mb));
        Assert.Equal("13.0", memory.PlanFor(17 * Gb, loras: true));
        Assert.Equal("16.8", memory.PlanFor(20 * Gb + 880 * Mb, Asked([new("a.safetensors")])));
        Assert.Equal("-3", memory.PlanFor(22 * Gb, loras: true));

        // Memory (step 2: the commit a clip takes read off the PC, then confirmed with RAM locked away): what counts
        // is how many LoRAs one expert gets.
        Assert.Equal(21 * Gb, memory.RamNeed);
        Assert.Equal(27 * Gb, memory.FullSpeedRam);
        VideoLora high = new("a_high.safetensors", 1, VideoLoraRole.High), low = new("a_low.safetensors", 1, VideoLoraRole.Low);
        Assert.Equal(0, VideoKindMemory.OnOneExpert(Asked()));
        Assert.Equal(1, VideoKindMemory.OnOneExpert(Asked([high])));
        Assert.Equal(1, VideoKindMemory.OnOneExpert(Asked([high, low])));
        Assert.Equal(1, VideoKindMemory.OnOneExpert(Asked([new("b.safetensors")])));
        Assert.Equal(2, VideoKindMemory.OnOneExpert(Asked([high, low, new("b.safetensors")])));
        Assert.Equal(2, VideoKindMemory.OnOneExpert(Asked([high, new("c_high.safetensors", 1, VideoLoraRole.High), low])));
        Assert.Equal(25 * Gb, memory.RamNeedFor(Asked([high, low])));
        Assert.Equal(26 * Gb, memory.RamNeedFor(Asked([high, low, new("b.safetensors")])));
        Assert.Equal(27 * Gb, memory.RamNeedFor(Asked([high, low, new("b.safetensors"), new("c.safetensors")])));
        Assert.Contains("(RAM) with a LoRA, and only", VideoKindWords.TooLittleRam(Kind, Asked([high, low]), 25 * Gb, 20 * Gb));
        Assert.Contains("(RAM) with these LoRAs, and only", VideoKindWords.TooLittleRam(Kind, Asked([high, low, new("b.safetensors")]), 26 * Gb, 20 * Gb));
        Assert.DoesNotContain("LoRA", VideoKindWords.TooLittleRam(Kind, Asked(), 21 * Gb, 18 * Gb));
    }

    [Fact]
    public async Task Too_little_ram_or_card_is_said_in_words_before_the_engine_is_asked_and_before_the_chat_model_moves()
    {
        var model = StandInModel();
        var memory = Kind.Memory;

        // RAM under the line, the chat model loaded: its 9 GB coming back would not be enough either, so nothing is moved.
        var wants = memory.RamNeedFor(Asked());
        var rig = new Rig(chatLoaded: true, freeRam: wants - 10 * Gb);
        var e = await Assert.ThrowsAsync<VideoEngineException>(() => rig.Engine.MakeAsync(model, Asked()));
        Assert.Equal(VideoKindWords.TooLittleRam(Kind, Asked(), wants, wants - Gb), e.Message);
        Assert.StartsWith("Wan 2.2 I2V 14B needs about ", e.Message);
        Assert.EndsWith(" is free. Close other programs, then try again.", e.Message);
        Assert.Equal("", rig.Order());
        Assert.Empty(rig.Video.Made);
        Assert.True(rig.Chat.IsLoaded);
        Assert.False(rig.Coordinator.IsBusy);
        Assert.False(rig.Door.IsClosed);

        // With a LoRA the line is the LoRA's, and the words say so.
        var withLora = Asked([new("a.safetensors")]);
        var lora = new Rig(freeRam: memory.RamNeedFor(withLora) - Gb);
        e = await Assert.ThrowsAsync<VideoEngineException>(() => lora.Engine.MakeAsync(model, withLora));
        Assert.Contains("of free memory (RAM) with a LoRA, and only", e.Message);
        Assert.Empty(lora.Video.Made);
        // At the line it is made.
        var enough = new Rig(freeRam: memory.RamNeedFor(withLora));
        await enough.Engine.MakeAsync(model, withLora);
        Assert.Single(enough.Video.Made);

        // What Windows can still commit counts as RAM does: the engine goes by the smaller of the two (a small page
        // file, or programs that asked for much and use little, and commit runs out while RAM reads free).
        var commit = new Rig(freeRam: 48 * Gb);
        commit.Card.FreeCommit = wants - Gb;
        e = await Assert.ThrowsAsync<VideoEngineException>(() => commit.Engine.MakeAsync(model, Asked()));
        Assert.Equal(VideoKindWords.TooLittleRam(Kind, Asked(), wants, wants - Gb), e.Message);
        Assert.Empty(commit.Video.Made);
        commit.Card.FreeCommit = wants;
        await commit.Engine.MakeAsync(model, Asked());
        Assert.Single(commit.Video.Made);
        Assert.Contains("(Windows can still commit ", commit.Notes[^1]);
        // More commit than RAM changes nothing: RAM is then the smaller.
        var plenty = new Rig(freeRam: wants - Gb);
        plenty.Card.FreeCommit = 60 * Gb;
        await Assert.ThrowsAsync<VideoEngineException>(() => plenty.Engine.MakeAsync(model, Asked()));
        Assert.Equal(20 * Gb, new CardMemory(24 * Gb, 20 * Gb, FreeRamBytes: 30 * Gb, FreeCommitBytes: 20 * Gb).FreeHostBytes);
        Assert.Equal(30 * Gb, new CardMemory(24 * Gb, 20 * Gb, FreeRamBytes: 30 * Gb).FreeHostBytes);
        Assert.Null(new CardMemory(24 * Gb, 20 * Gb, FreeCommitBytes: 20 * Gb).FreeHostBytes);
        Assert.Equal(29 * Gb, new CardMemory(24 * Gb, 10 * Gb, ChatBytes: 9 * Gb, FreeRamBytes: 30 * Gb, FreeCommitBytes: 20 * Gb).HostAfterClearing());
        // What DOG.ai's own picture model and voice servers hold on the card comes back to commit when they leave it,
        // and their working sets to both.
        Assert.Equal(36 * Gb, new CardMemory(24 * Gb, 2 * Gb, PictureBytes: 20 * Gb, FreeRamBytes: 40 * Gb, FreeCommitBytes: 14 * Gb, PictureRamBytes: 2 * Gb).HostAfterClearing());
        Assert.Equal(21 * Gb, new CardMemory(24 * Gb, 2 * Gb, VoiceBytes: 6 * Gb, VoiceRamBytes: Gb, FreeRamBytes: 20 * Gb, FreeCommitBytes: 15 * Gb).HostAfterClearing());
        Assert.Equal(42 * Gb, new CardMemory(24 * Gb, 2 * Gb, PictureBytes: 20 * Gb, FreeRamBytes: 40 * Gb, PictureRamBytes: 2 * Gb).HostAfterClearing());
        Assert.Null(new CardMemory(24 * Gb, 2 * Gb, PictureBytes: 20 * Gb, FreeCommitBytes: 14 * Gb).HostAfterClearing());

        // A clip asked for right after a picture: the picture model still holds the card, and with it the commit the
        // clip needs. It is let go and the clip is made; it is not refused for memory DOG.ai itself holds.
        var afterPicture = new Rig(freeRam: 48 * Gb);
        afterPicture.Card.PictureBytes = 8 * Gb;
        afterPicture.Card.FreeCommit = wants + 2 * Gb;
        afterPicture.Card.CommitFollowsCard = true;
        await afterPicture.Coordinator.LoadAsync(new ImageModel(@"D:\m\c.safetensors", @"D:\m\loras"));
        await afterPicture.Coordinator.DrawAsync(new ImageRequest("1girl", Width: 832, Height: 1216, Steps: 3));
        Assert.True(afterPicture.Images.IsRunning);
        Assert.Equal(wants - 6 * Gb, (await afterPicture.Card.ReadAsync())!.FreeCommitBytes);
        await afterPicture.Engine.MakeAsync(model, Asked());
        Assert.Single(afterPicture.Video.Made);
        Assert.False(afterPicture.Images.IsRunning);

        // RAM that only shows short once the card is cleared (a guest's memory is not in the first reading's sums):
        // the chat model was set aside, the clip is refused, and the next message brings the chat model back.
        var late = new Rig(chatLoaded: true, freeRam: wants - Gb);
        late.Search.Use();
        late.Events.Clear();
        e = await Assert.ThrowsAsync<VideoEngineException>(() => late.Engine.MakeAsync(model, Asked()));
        Assert.Equal(VideoKindWords.TooLittleRam(Kind, Asked(), wants, wants - Gb), e.Message);
        Assert.Empty(late.Video.Made);
        Assert.Contains("of RAM free", late.Notes[^1]);
        Assert.EndsWith("so the video was not made.", late.Notes[^1]);
        Assert.True(await late.Chat.AskAsync());

        // Another program on the card: under the least, refused before anything moves.
        var crowded = new Rig(chatLoaded: true);
        crowded.Card.Other = 24 * Gb - memory.LeastCardFree + Gb;
        e = await Assert.ThrowsAsync<VideoEngineException>(() => crowded.Engine.MakeAsync(model, Asked()));
        Assert.Equal(VideoKindWords.TooLittleCard(Kind, memory.LeastCardFree, memory.LeastCardFree - Gb, " Another program is using the graphics card. Close it, then try again.", after: false), e.Message);
        Assert.Equal("", crowded.Order());
        Assert.True(crowded.Chat.IsLoaded);

        // A card that can never hold it.
        var small = new Rig(cardTotal: 12 * Gb);
        e = await Assert.ThrowsAsync<VideoEngineException>(() => small.Engine.MakeAsync(model, Asked()));
        Assert.Equal(VideoKindWords.CardTooSmall(Kind, memory.LeastCardFree, 12 * Gb), e.Message);
        Assert.Empty(small.Video.Made);

        // With a LoRA the card's line is the LoRA's too: room for a plain clip is not room for this one.
        var withPair = Asked([new("a_high.safetensors", 1, VideoLoraRole.High), new("a_low.safetensors", 1, VideoLoraRole.Low)]);
        var between = new Rig();
        between.Card.Other = 24 * Gb - memory.LoraLeastCardFree + Gb;
        e = await Assert.ThrowsAsync<VideoEngineException>(() => between.Engine.MakeAsync(model, withPair));
        Assert.Equal(VideoKindWords.TooLittleCard(Kind, memory.LoraLeastCardFree, memory.LoraLeastCardFree - Gb, " Another program is using the graphics card. Close it, then try again.", after: false, loras: true), e.Message);
        Assert.Contains("of graphics memory with a LoRA, and only about", e.Message);
        Assert.Empty(between.Video.Made);
        await between.Engine.MakeAsync(model, Asked());
        Assert.Single(between.Video.Made);
        // The plan the engine was told leaves a LoRA clip a gigabyte more.
        var planned = new Rig();
        planned.Card.Other = 24 * Gb - memory.LoraLeastCardFree - Gb;
        await planned.Engine.MakeAsync(model, withPair);
        await planned.Engine.MakeAsync(model, Asked());
        Assert.Equal(2, planned.Video.Made.Count);

        // A request the kind refuses costs nothing either.
        var refused = new Rig(chatLoaded: true);
        await Assert.ThrowsAsync<VideoEngineException>(() => refused.Engine.MakeAsync(model, Kind.Request(Sentence, PictureShape.Wide)));
        Assert.Equal("", refused.Order());
    }

    [Fact]
    public void The_kinds_estimate_and_memory_answers_come_from_its_entry()
    {
        var t = Kind.Times;
        var warm = VideoEstimate.For(Asked(), warm: true);
        Assert.Equal(t.Start + t.FirstFrame + 2 * t.EachExpert + t.Decoding + t.Encoding, warm.Total, 3);
        Assert.Equal(warm.Total + t.FromDisk, VideoEstimate.For(Asked()).Total, 3);
        // A LoRA is applied at run time: every file adds to each expert it goes to (a pair is one file an expert,
        // a file for both experts counts twice).
        Assert.Equal(warm.Total + 2 * t.EachLora, VideoEstimate.For(Asked([new("a.safetensors")]), warm: true).Total, 3);
        Assert.Equal(warm.Total + 2 * t.EachLora, VideoEstimate.For(Asked([new("a_high.safetensors", 1, VideoLoraRole.High), new("a_low.safetensors", 1, VideoLoraRole.Low)]), warm: true).Total, 3);
        Assert.Equal(warm.Total + 4 * t.EachLora, VideoEstimate.For(Asked([new("a_high.safetensors", 1, VideoLoraRole.High), new("a_low.safetensors", 1, VideoLoraRole.Low), new("b.safetensors")]), warm: true).Total, 3);
        // As measured through DOG.ai's own path (step 2): 93 s, 109 s with a pair, 125 s with a pair and a file for both.
        Assert.Equal(93, warm.Total);
        Assert.Equal(8, t.EachLora);

        Assert.False(VideoMemory.PreviewsFit(Asked() with { Preview = true }));
        Assert.Equal(Kind.Memory.PlanFor(18 * Gb), VideoMemory.EnginePlan(18 * Gb, Asked(), 40 * Gb));
        Assert.Equal("15.0", VideoMemory.EnginePlan(18 * Gb, Asked(), 40 * Gb));
        Assert.Equal("14.0", VideoMemory.EnginePlan(18 * Gb, Asked([new("a.safetensors")]), 40 * Gb));
        Assert.Equal(40, t.FromDisk);
        Assert.Equal("-3", VideoMemory.EnginePlan(null, Asked(), null));
        // The 5B's answers are its own, as they were.
        var quick = VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide, Seed);
        Assert.True(VideoMemory.PreviewsFit(quick));
        Assert.Equal("-3", VideoMemory.EnginePlan(23 * Gb, quick, 40 * Gb));
        Assert.Equal("12.4", VideoMemory.EnginePlan(15 * Gb, quick, 40 * Gb));
    }

    // ---- A kept clip, and clips of two models ----

    [Fact]
    public void A_kept_clip_of_the_kind_names_its_files_and_loras_and_makes_its_own_request_again()
    {
        VideoLora[] loras = [new(@"sub\Kestrel_high.safetensors", 0.8, VideoLoraRole.High), new("sub/Kestrel_low.safetensors", 0.8, VideoLoraRole.Low)];
        var request = Asked(loras);
        var result = new VideoResult(TestWebm.Make(960, 640, 81, 3), 960, 640, 81, 16, Seed);
        var clip = Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.For(request.Kind), request, result);
        Assert.Empty(clip.Problems());
        Assert.Equal((VideoModelKind.Wan22I2vA14B, VideoKinds.HighNoiseFile, 2, VideoKinds.LowNoiseFile, "", "taew2_1.safetensors", 81, 16),
            (clip.Kind, clip.HighNoise, clip.HighNoiseSteps, clip.Model, clip.Vae, clip.FastDecoder, clip.Frames, clip.Fps));
        Assert.Equal(VideoLoras.ToJson(loras), clip.Loras);
        Assert.DoesNotContain(@"\", clip.Loras!);
        Assert.Equal(Kind.Names, clip.Files);
        // Make one like this: the same request, so the same body and the same model.
        Assert.Equal(SdApi.VideoBody(request, Seed).ToJsonString(), SdApi.VideoBody(clip.ToRequest(), clip.Seed).ToJsonString());
        Assert.Equal(VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Wan22I2vA14B), clip.ModelIn(@"D:\m\video"));
        Assert.Equal(5.0625, clip.Seconds);

        // What a row must not be.
        clip.Loras = "{";
        Assert.Contains("The video’s LoRAs can’t be read.", clip.Problems());
        clip.Loras = VideoLoras.ToJson([new(@"C:\Users\zqxowner\x.safetensors")]);
        Assert.Contains(clip.Problems(), p => p.StartsWith("A LoRA must be a .safetensors file"));
        clip.Loras = null;
        clip.Vae = "wan_2.1_vae.safetensors";
        Assert.NotEmpty(clip.Problems());
        clip.Vae = "";
        clip.HighNoise = null;
        Assert.NotEmpty(clip.Problems());

        // A 5B clip is as it always was: no kind's fields, and the body it always gave.
        var plain = VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide, Seed);
        var old = Clip.Of(ClipOwners.Video, 0, VideoFiles.Wan22, plain, new VideoResult(TestWebm.Make(960, 640, 121, 3), 960, 640, 121, 24, Seed));
        Assert.Equal((VideoModelKind.Wan22Ti2v5B, (string?)null, 0, (string?)null), (old.Kind, old.HighNoise, old.HighNoiseSteps, old.Loras));
        Assert.Empty(old.Problems());
        Assert.Equal(SdApi.VideoBody(plain, Seed).ToJsonString(), SdApi.VideoBody(old.ToRequest(), Seed).ToJsonString());
    }

    [Fact]
    public async Task Clips_of_two_models_are_never_joined_and_two_of_the_kind_are()
    {
        var session = new VideoSession();
        var engine = new FakeVideoEngine();
        var (fiveB, a14b) = (StandInModel(VideoModelKind.Wan22Ti2v5B), StandInModel());

        // A 5B clip, continued with the 14B model from its last frame.
        var first = VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide, 1);
        var a = await session.MakeAsync(engine, fiveB, first, VideoEstimate.For(first));
        var (next, problem) = VideoContinue.Of(a, TestJpegs.Make(960, 640, seed: 2));
        Assert.Null(problem);
        session.Hold(next!.Frame);
        var second = Kind.Request("The fox lowers its head.", PictureShape.Wide, 2, session.Frame!.Bytes);
        var b = await session.MakeAsync(engine, a14b, second, VideoEstimate.For(second));
        Assert.Equal(new VideoBefore(Try: a.Number), b.Continues);
        const string said = "The clip before was made with Wan 2.2 TI2V-5B and this one with Wan 2.2 I2V 14B. Only clips of the same model can be joined.";
        Assert.Equal(said, session.JoinProblem(b));
        Assert.Equal(said, Assert.Throws<InvalidOperationException>(() => session.Join(b)).Message);

        // Two clips of the kind join as any two clips do: 161 frames at 16 a second, kept with the kind's files.
        (next, problem) = VideoContinue.Of(b, TestJpegs.Make(960, 640, seed: 3));
        Assert.Null(problem);
        session.Hold(next!.Frame);
        var third = Kind.Request("The fox walks on.", PictureShape.Wide, 3, session.Frame!.Bytes);
        var c = await session.MakeAsync(engine, a14b, third, VideoEstimate.For(third));
        Assert.Null(session.JoinProblem(c));
        var joined = session.Join(c);
        Assert.Equal((2, 161, 16), (joined.Parts, joined.Result.Frames, joined.Result.Fps));
        var kept = joined.ToKeep();
        Assert.Empty(kept.Problems());
        Assert.Equal((VideoModelKind.Wan22I2vA14B, 2, 81, 161, VideoKinds.HighNoiseFile), (kept.Kind, kept.Parts, kept.Frames, kept.TotalFrames, kept.HighNoise));
        // A try of the kind is kept with the kind's files, a 5B try with the 5B's.
        Assert.Equal(Kind.Names, b.ToKeep().Files);
        Assert.Equal(VideoFiles.Wan22, a.ToKeep().Files);
    }

    // ---- The hooks for checks are gone (M37 step 4), and what must not have changed ----

    [Fact]
    public void The_check_variables_are_gone_and_the_page_builds_its_clip_in_one_place()
    {
        // Until step 4 two environment variables made the Video page ask for the 14B's clip. The page has its Model
        // group now: nothing in the source reads them any more.
        var src = Path.Combine(SolutionRoot(), "src");
        foreach (var file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                         && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("DOGAI_TEST_VIDEO_KIND", text);
            Assert.DoesNotContain("DOGAI_TEST_VIDEO_LORAS", text);
            Assert.DoesNotContain("ForChecks", text);
        }
        var page = File.ReadAllText(Path.Combine(src, "DogAI.UI", "Pages", "VideoMake.razor"));
        // Draw, Add to queue and the queue's clips are put together by one Core call.
        Assert.Contains("VideoRequests.For(", page);
        Assert.DoesNotContain("VideoRequest.For(", page);
        // A model's name comes from Core, never written into a screen outside the Models section.
        foreach (var file in Directory.GetFiles(Path.Combine(src, "DogAI.UI"), "*.razor", SearchOption.AllDirectories))
            if (!file.Contains(Path.Combine("Components", "Models"), StringComparison.Ordinal)) Assert.DoesNotContain("I2V 14B", File.ReadAllText(file));
    }

    [Fact]
    public void The_chat_model_scan_never_lists_a_video_models_experts()
    {
        // The experts are .gguf files under <models>\video, which the chat-model scan skips whole (M20).
        WriteKindFiles();
        var models = Path.Combine(_root, "models");
        Assert.Empty(ModelLibrary.ScanAll([models]));
    }

    private static string SolutionRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
        return dir!.FullName;
    }
}
