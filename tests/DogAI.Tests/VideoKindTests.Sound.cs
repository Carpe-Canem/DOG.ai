using System.Net;
using DogAI.Core;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DogAI.Core.Images;
using DogAI.Core.Video;
using DogAI.Engine;
using DogAI.Engine.Images;
using DogAI.Engine.Video;

namespace DogAI.Tests;

/// <summary>
/// A clip with its sound (M40 step 2: Core, storage and engine; no screen). With sound off everything is as before, and
/// the pins of VideoKindTests.Ltx.cs hold it; with sound on the engine is asked with DOG.ai's own script, whose every
/// form is written out here.
/// </summary>
public partial class VideoKindTests
{
    private const string Typed = "A fox says \"hello\" } fn main() { x = \"\\ \" # and runs.\nThe wind howls.";

    private static VideoRequest SoundAsked(byte[]? frame = null, IReadOnlyList<VideoLora>? loras = null, VideoLead? lead = null, int frames = 121) =>
        LtxAsked(frame, loras) with { Prompt = Typed, Sound = true, Lead = lead, Frames = frames, Checkpoint = Checkpoint };

    private static readonly VideoModel SoundModel = VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Ltx23, Checkpoint);

    private static string CopyId(string name) => Path.GetFileNameWithoutExtension(LtxCheckpoints.CopyName(name));

    // ---- The request ----

    [Fact]
    public void Only_ltx_makes_sound_and_only_a_clip_with_sound_goes_on_from_a_last_second()
    {
        Assert.Empty(SoundAsked().Problems());
        Assert.Empty(SoundAsked(Frame()).Problems());
        Assert.Empty(SoundAsked(lead: TestSound.Lead()).Problems());
        Assert.True(Ltx.HasSound);
        Assert.False(VideoKinds.I2vA14B.HasSound);

        Assert.Contains((Asked() with { Sound = true }).Problems(), p => p.EndsWith("makes clips without sound."));
        Assert.Contains((VideoRequest.For("a", VideoQuality.Quick, PictureShape.Wide) with { Sound = true }).Problems(), p => p.EndsWith("makes clips without sound."));
        Assert.Contains("LTX-2.3 makes sound only with Euler at guidance 1.", (SoundAsked() with { Guidance = 2 }).Problems());
        Assert.Contains("Only a clip with sound goes on from another’s last second.", (SoundAsked(lead: TestSound.Lead()) with { Sound = false }).Problems());
        Assert.NotEmpty(SoundAsked(lead: TestSound.Lead(width: 640, height: 960)).Problems());
        Assert.NotEmpty(SoundAsked(lead: TestSound.Lead() with { Sound = new byte[12] }).Problems());

        // A second more is drawn for a clip that goes on: seven seconds at most, since the model takes eight in one go.
        var on = SoundAsked(lead: TestSound.Lead());
        Assert.Equal((121, 121, 121), (SoundAsked().Frames, SoundAsked().EngineFrames, SoundAsked().MemoryFrames));
        Assert.Equal((121, 145, 145), (on.Frames, on.EngineFrames, on.MemoryFrames));
        Assert.Equal((121, 145), ((SoundAsked() with { Piece = new VideoPiece(1, 2) }).EngineFrames, (SoundAsked() with { Piece = new VideoPiece(1, 2) }).MemoryFrames));
        Assert.Equal(121, (LtxAsked() with { Piece = new VideoPiece(1, 2) }).MemoryFrames);
        Assert.Empty(SoundAsked(lead: TestSound.Lead(), frames: 169).Problems());
        Assert.Contains("A clip that goes on from another’s last second can be at most 7 seconds long.", SoundAsked(lead: TestSound.Lead(), frames: 193).Problems());
        Assert.Empty(SoundAsked(frames: 193).Problems());
    }

    // ---- The script, written out ----

    private const string Functions = """
        fn fit_canvas(input, width, height, mode) {
            shape = tensor::shape(input)
            crop_width = math::min(shape[1], math::floor(shape[2] * width / height))
            crop_height = math::min(shape[2], math::floor(shape[1] * height / width))
            start = [math::floor((shape[1] - crop_width) / 2), math::floor((shape[2] - crop_height) / 2)]
            cropped = tensor::crop(input, axes = [1, 2], start = start, size = [crop_width, crop_height])
            return tensor::interpolate(cropped, size = [width, height], axes = [1, 2], mode = mode)
        }

        fn pack_av(video, audio) {
            shape = tensor::shape(video)
            count = tensor::numel(audio)
            tail_channels = math::ceil_div(count, shape[0] * shape[1] * shape[2])
            tail_shape = [shape[0], shape[1], shape[2], tail_channels, 1]
            padded = tensor::pad(tensor::reshape(audio, [count]), [0, math::product(tail_shape) - count])
            return tensor::concat([video, tensor::reshape(padded, tail_shape)], axis = 3)
        }

        fn unpack_audio(packed, channels, audio_shape) {
            tail = packed[:, :, :, channels:]
            flat = tensor::reshape(tail, [tensor::numel(tail)])
            return tensor::reshape(flat[:math::product(audio_shape)], audio_shape)
        }
        """;

    private static string Script(string inputs, string given, string sample, int frames = 121, string loraVars = "", string loraLines = "", string last = "base_model") => ($$"""
        # version: 0.0.0

        var {
            audio_vae_path = "D:\\m\\video\\checkpoints\\.running\\{{CopyId(Checkpoint)}}.sound.safetensors"
            fps = 24
            frames = {{frames}}
            height = 640
        {{loraVars}}    model_path = "D:\\m\\video\\checkpoints\\.running\\{{CopyId(Checkpoint)}}.safetensors"
            quality = 70
            seed = 4000000123
            steps = 8
            text_path = "D:\\m\\video\\text_encoders\\gemma-3-12b-it-qat-UD-Q4_K_XL.gguf"
            width = 960
        }

        {{Functions}}

        fn main({{inputs}}) {
            base_model = load_dit(model_path, family = "ltxav")
            text = load_text_encoder(text_path, family = "ltxav", projection_path = model_path)
            vae = load_vae(model_path, family = "ltxav")
            audio_vae = load_audio_vae(audio_vae_path, family = "ltxav")
        {{loraLines}}    model = {{last}}
            rng = make_rng("cuda", seed = seed)
            video_base = tensor::zeros(latent_shape(vae, width = width, height = height, frames = frames))
            video_shape = tensor::shape(video_base)
            audio_shape = audio_latent_shape(audio_vae, frames = frames, fps = fps)
        {{given}}
            condition = encode_prompt(text, prompt, width = width, height = height, clip_skip = 0)
            predict = predictor(model, condition, circular_x = false, circular_y = false, guidance = 3.5, prediction = "auto", audio_length = audio_shape[1], fps = fps)
            guided = cfg(predict, predict, scale = 1.0)
            sigmas = make_sigmas(guided, latent = base, steps = steps, scheduler = "ltx2")
            start = add_noise(guided, base, tensor::randn_like(base, rng = rng), sigma = sigmas[0])
            latent = sample(start, sigmas, predict = guided, method = "euler", rng = rng, eta = 0.0{{sample}})
            output_frames = vae_decode(vae, dit_to_vae_latents(vae, latent[:, :, :video_shape[2], :video_shape[3]]))
            sound_latent = unpack_audio(latent, channels = video_shape[3], audio_shape = audio_shape)
            audio = audio_vae_decode(audio_vae, sound_latent)
            clip = video::encode({frames = output_frames, fps_num = fps, fps_den = 1}, format = "webm", quality = quality, metadata = "")
            sound = audio::encode(audio, format = "wav", pcm = "pcm16")
            sounddata = audio::encode({samples = tensor::reshape(sound_latent, [audio_shape[0], audio_shape[1] * audio_shape[2]]), sample_rate = 48000}, format = "wav", pcm = "f32")
            return {clip = clip, sound = sound, sounddata = sounddata}
        }

        """).Replace("\r\n", "\n");

    private const string Masked = ", base = base, denoise_mask = packed_mask, mask_input = true";

    private const string FromWords = "    base = pack_av(video_base, tensor::zeros(audio_shape))";

    private const string FromFrame = """
            first_frame = image::to_f32(fit_canvas(image::decode(first_frame_bytes), width, height, mode = "nearest"), channels = 3)
            first_latent = vae_to_dit_latents(vae, vae_encode(vae, tensor::unsqueeze(first_frame, axis = 2), rng = rng))
            video_given = tensor::replace_slice(video_base, first_latent, axis = 2, start = 0)
            video_mask = tensor::index_fill(tensor::full([video_shape[0], video_shape[1], video_shape[2], 1, 1], 1), axis = 2, indices = [0], value = 0.25)
            base = pack_av(video_given, tensor::zeros(audio_shape))
            packed_shape = tensor::shape(base)
            full_video_mask = tensor::broadcast_to(video_mask, video_shape)
            packed_mask = tensor::concat([full_video_mask, tensor::full([packed_shape[0], packed_shape[1], packed_shape[2], packed_shape[3] - video_shape[3], 1], 1)], axis = 3)
        """;

    private const string FromLead = """
            lead = video::decode(lead_clip, audio = false)
            lead_latent = vae_to_dit_latents(vae, vae_encode(vae, image::to_f32(lead.video.frames, channels = 3), rng = rng))
            video_given = tensor::replace_slice(video_base, lead_latent, axis = 2, start = 0)
            video_mask = tensor::index_fill(tensor::full([video_shape[0], video_shape[1], video_shape[2], 1, 1], 1), axis = 2, indices = [0, 1, 2, 3], value = 0)
            given = audio::decode(lead_sound)
            sound_given = tensor::reshape(given.samples, [audio_shape[0], 25, audio_shape[2], 1])
            audio_base = tensor::replace_slice(tensor::zeros(audio_shape), sound_given, axis = 1, start = 0)
            audio_mask = tensor::index_fill(tensor::full(audio_shape, 1), axis = 1, indices = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24], value = 0)
            base = pack_av(video_given, audio_base)
            packed_shape = tensor::shape(base)
            full_video_mask = tensor::broadcast_to(video_mask, video_shape)
            tail_shape = [packed_shape[0], packed_shape[1], packed_shape[2], packed_shape[3] - video_shape[3], 1]
            mask_flat = tensor::reshape(audio_mask, [tensor::numel(audio_mask)])
            mask_tail = tensor::reshape(tensor::pad(mask_flat, [0, math::product(tail_shape) - tensor::numel(audio_mask)], value = 1), tail_shape)
            packed_mask = tensor::concat([full_video_mask, mask_tail], axis = 3)
        """;

    [Fact]
    public void Every_form_of_the_script_is_pinned_whole()
    {
        Assert.Equal(Script("prompt", FromWords, ""), SoundScript.Source(SoundModel, SoundAsked(), Seed));
        Assert.Equal(Script("prompt, first_frame_bytes", FromFrame, Masked), SoundScript.Source(SoundModel, SoundAsked(Frame()), Seed));
        // Going on from a clip: a second more is drawn, and a first frame that is only shown is not sent.
        var on = Script("prompt, lead_clip, lead_sound", FromLead, Masked, frames: 145);
        Assert.Equal(on, SoundScript.Source(SoundModel, SoundAsked(lead: TestSound.Lead()), Seed));
        Assert.Equal(on, SoundScript.Source(SoundModel, SoundAsked(Frame(), lead: TestSound.Lead()), Seed));
        // Two LoRAs, one after the other, each at its strength in single precision as the engine's own script has it.
        VideoLora[] loras = [new(@"motion\Zqxdrift.safetensors", 0.8), new("Zqxtide.safetensors")];
        const string vars = "    lora_path_0 = \"D:\\\\m\\\\video\\\\loras\\\\motion\\\\Zqxdrift.safetensors\"\n    lora_weight_0 = 0.800000011920929\n" +
            "    lora_path_1 = \"D:\\\\m\\\\video\\\\loras\\\\Zqxtide.safetensors\"\n    lora_weight_1 = 1.0\n";
        const string lines = "    lora_0 = load_lora(lora_path_0)\n    model_0 = apply_lora(base_model, lora_0, weight = lora_weight_0, mode = \"forward\")\n" +
            "    lora_1 = load_lora(lora_path_1)\n    model_1 = apply_lora(model_0, lora_1, weight = lora_weight_1, mode = \"forward\")\n";
        Assert.Equal(Script("prompt", FromWords, "", loraVars: vars, loraLines: lines, last: "model_1"), SoundScript.Source(SoundModel, SoundAsked(loras: loras), Seed));
    }

    [Fact]
    public void Nothing_typed_is_ever_in_the_script_and_every_clip_says_it_carries_no_words()
    {
        var (lead, frame) = (TestSound.Lead(), Frame());
        foreach (var request in new[] { SoundAsked(), SoundAsked(frame), SoundAsked(lead: lead), SoundAsked(loras: [new("Zqxtide.safetensors")]) })
        {
            var body = SoundScript.Body(SoundModel, request, Seed);
            Assert.Equal(["source", "inputs"], body.Select(p => p.Key));
            var text = (string)body["source"]!;
            foreach (var word in new[] { "fox", "hello", "howls", "The wind", VideoRequest.FixedNegative[..20], "Zqxfjord" }) Assert.DoesNotContain(word, text);
            // The text differs by nothing but DOG.ai's own numbers and the files' paths, whatever is typed.
            Assert.Equal(text, SoundScript.Source(SoundModel, request with { Prompt = "x" }, Seed));
            Assert.Equal((1, 1), (Regex.Count(text, "video::encode"), Regex.Count(text, "metadata = \"\"")));
            // It loads what it is given and downloads nothing.
            Assert.DoesNotContain("http", text);
            // The sentence beside it, as typed; a picture or a sound as bytes.
            var inputs = body["inputs"]!.AsObject();
            Assert.Equal((Typed, "string"), ((string)inputs["prompt"]!["value"]!, (string)inputs["prompt"]!["type"]!));
            Assert.All(inputs.Where(p => p.Key != "prompt"), p => Assert.Equal("bytes", (string)p.Value!["type"]!));
        }
        Assert.Equal(["prompt"], SoundScript.Inputs(SoundAsked()).Select(p => p.Key));
        Assert.Equal(Convert.ToBase64String(frame), (string)SoundScript.Inputs(SoundAsked(frame))["first_frame_bytes"]!["value"]!);
        var given = SoundScript.Inputs(SoundAsked(frame, lead: lead));
        Assert.Equal(["prompt", "lead_clip", "lead_sound"], given.Select(p => p.Key));
        Assert.Equal(Convert.ToBase64String(lead.Webm), (string)given["lead_clip"]!["value"]!);
        Assert.Equal(Convert.ToBase64String(SoundData.ToWav(lead.Sound)), (string)given["lead_sound"]!["value"]!);

        // A path is written as a string of the script; one that could end it early is refused (Windows has no such name).
        Assert.Equal("\"D:\\\\a b\\\\Ünï (1).safetensors\"", SoundScript.Literal(@"D:\a b\Ünï (1).safetensors"));
        Assert.Throws<VideoEngineException>(() => SoundScript.Literal("D:\\a\"b"));
        Assert.Throws<VideoEngineException>(() => SoundScript.Literal("D:\\a\nb"));
    }

    // ---- The start list ----

    [Fact]
    public void The_start_list_for_sound_adds_the_sound_file_and_closes_the_media_view_and_nothing_else()
    {
        string[] common =
        [
            "--listen-ip", "127.0.0.1", "--listen-port", "41235",
            "-m", @"D:\m\video\checkpoints\.running\" + LtxCheckpoints.CopyName(Checkpoint),
            "--llm", @"D:\m\video\text_encoders\gemma-3-12b-it-qat-UD-Q4_K_XL.gguf",
            "--audio-vae", $@"D:\m\video\checkpoints\.running\{CopyId(Checkpoint)}.sound.safetensors",
        ];
        string[] rest = ["--serve-html-path", @"D:\e\dogai-blank.html", "--completed-ttl-seconds", "60", "--disable-image-metadata", "--no-media-view", "--max-vram"];
        Assert.Equal([.. common, .. rest, "-3"], VideoServer.Arguments(SoundModel, SoundAsked(), 41235, @"D:\e\dogai-blank.html"));
        Assert.Equal([.. common, .. rest, "13.5"], VideoServer.Arguments(SoundModel, SoundAsked(lead: TestSound.Lead()), 41235, @"D:\e\dogai-blank.html", "13.5"));
        Assert.Equal([.. common, "--lora-model-dir", @"D:\m\video\loras", "--lora-apply-mode", "forward", .. rest, "-3"],
            VideoServer.Arguments(SoundModel, SoundAsked(loras: [new("a.safetensors")]), 41235, @"D:\e\dogai-blank.html"));
        // Without sound the list is the one pinned before, with nothing of this in it.
        Assert.DoesNotContain(VideoServer.Arguments(SoundModel, SoundAsked() with { Sound = false }, 41235, "b.html"),
            a => a is "--audio-vae" or "--no-media-view" || a.Contains(".sound."));
    }

    [Fact]
    public void No_engine_is_ever_started_so_that_a_script_could_download()
    {
        // "--autodl" lets a script fetch models, and only for a page of the engine's own, told by the Origin header.
        foreach (var file in Directory.GetFiles(Path.Combine(SolutionRoot(), "src"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\")))
        {
            var code = string.Join("\n", File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith("//")));
            Assert.False(code.Contains("autodl", StringComparison.OrdinalIgnoreCase), file);
            if (file.Contains("DogAI.Engine")) Assert.False(Regex.IsMatch(code, "\"(Origin|Referer)\""), file);
        }
    }

    // ---- The engine's answers ----

    private VideoServer SoundServer(List<string>? logged = null)
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        var server = new VideoServer(new LoopbackHttp(), new SdServerLocator(paths), paths);
        if (logged is not null) server.Logged += logged.Add;
        return server;
    }

    [Fact]
    public async Task A_clip_with_sound_is_asked_for_by_script_and_comes_back_checked_in_three_parts()
    {
        var logged = new List<string>();
        using var server = SoundServer(logged);
        var sd = new FakeVideoSd { OnStart = _ => server.Remember("[INFO ] the wind howls for a fox") };
        var progress = new Collect<VideoProgress>();

        var made = await server.MakeWithAsync(VideoApiTests.Api(sd), SoundAsked(), progress, default, model: SoundModel);

        Assert.Equal("POST /sdcpp/v1/dgl/jobs", sd.Requests[0]);
        Assert.DoesNotContain(sd.Requests, r => r.Contains("vid_gen"));
        Assert.False(sd.HasOrigin);
        Assert.Equal(SoundScript.Body(SoundModel, SoundAsked(), Seed).ToJsonString(), sd.Started.Single().ToJsonString());
        Assert.Equal((121, 960, 640, 24, Seed), (made.Frames, made.Width, made.Height, made.Fps, made.Seed));
        Assert.Null(VideoClips.Problem(made.Webm, 960, 640, 121));
        Assert.Equal((TestSound.Wav(121).Wav.Length, 0), (made.Sound!.Wav.Length, made.Sound.LeadIn));
        Assert.Equal(SoundData.Lead(TestSound.Data(121), 121, 24, out _), made.SoundEnd);
        // The sentence was told to the log's filter before it left, and making the sound counts as turning it into frames.
        Assert.Empty(logged);
        Assert.DoesNotContain(progress.Items, p => p.Stage == "audio_decode");
        Assert.Contains(progress.Items, p => p.Stage == VideoStages.Decoding);
    }

    [Fact]
    public async Task A_clip_that_goes_on_loses_the_second_it_was_given_and_keeps_its_sound_in_front()
    {
        using var server = SoundServer();
        var sd = new FakeVideoSd { Media = _ => [("sounddata", TestSound.Data(145)), ("other", [1]), ("clip", TestWebm.Engine("Z", frames: 145)), ("sound", TestSound.Wav(145).Wav)] };
        var made = await server.MakeWithAsync(VideoApiTests.Api(sd), SoundAsked(lead: TestSound.Lead()), null, default, model: SoundModel);
        Assert.Equal(121, made.Frames);
        Assert.Null(VideoClips.Problem(made.Webm, 960, 640, 121));
        Assert.Equal(TestWebm.FrameMark("Z", 24), VideoClips.FrameBytes(made.Webm, last: false)![..7]);
        Assert.Equal(ClipSound.LeadSamples, made.Sound!.LeadIn);
        Assert.Null(made.Sound.Problem(121, 24));
        // Its own end is cut at its own step: 125 of a clip of six seconds, not 100.
        Assert.Equal(TestSound.Value(125, 0, 0), BitConverter.ToSingle(made.SoundEnd!, 0));
    }

    [Fact]
    public async Task What_is_not_the_clip_asked_for_is_never_handed_on_and_no_error_names_a_file()
    {
        using var server = SoundServer();
        async Task<string> Refused(FakeVideoSd sd) =>
            (await Assert.ThrowsAsync<VideoEngineException>(() => server.MakeWithAsync(VideoApiTests.Api(sd), SoundAsked(), null, default, model: SoundModel))).Message;
        static FakeVideoSd Gives(byte[]? clip = null, byte[]? wav = null, byte[]? data = null) => new()
        {
            Media = _ => [("clip", clip ?? TestWebm.Make(960, 640, 121)), ("sound", wav ?? TestSound.Wav(121).Wav), ("sounddata", data ?? TestSound.Data(121))],
        };
        Assert.Contains("97 frames", await Refused(Gives(clip: TestWebm.Make(960, 640, 97))));
        // The script in a tag, as the engine writes one when nothing tells it not to.
        Assert.StartsWith("The video engine made a file DOG.ai doesn’t show or keep.",
            await Refused(Gives(clip: TestWebm.Make(960, 640, 121, inSegment: TestWebm.El(TestWebm.Tags, TestWebm.Text(0x7373, "x"))))));
        Assert.Contains("isn’t as long", await Refused(Gives(wav: TestSound.Wav(97).Wav)));
        Assert.Contains("plain WAV", await Refused(Gives(wav: [1, 2, 3])));
        Assert.Contains("sound data", await Refused(Gives(data: TestSound.Data(97))));
        Assert.Contains("sent no sound", await Refused(new FakeVideoSd { Media = _ => [("clip", TestWebm.Make(960, 640, 121))] }));

        // Refused at once, or failed later: the engine's words name files by their full path.
        const string denied = @"file model read denied: D:\\m\\video\\checkpoints\\.running\\x.sound.safetensors";
        foreach (var sd in new[] { new FakeVideoSd { Refuse = (HttpStatusCode.BadRequest, "{\"error\":\"" + denied + "\"}") }, new FakeVideoSd { FailWith = denied } })
        {
            var message = await Refused(sd);
            Assert.DoesNotContain(@"D:\", message);
            Assert.DoesNotContain("x.sound", message);
        }
    }

    [Fact]
    public async Task A_script_is_canceled_as_any_clip_is()
    {
        using var server = SoundServer();
        var sd = new FakeVideoSd { Endless = true };
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress<VideoProgress>(p => { if (p.Step == 3) cts.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => server.MakeWithAsync(VideoApiTests.Api(sd), SoundAsked(), progress, cts.Token, model: SoundModel));
        Assert.True(sd.CancelRequested);
    }

    // ---- The sound file ----

    [Fact]
    public async Task Making_the_copy_makes_the_sound_file_beside_it_from_the_parts_the_copy_leaves_out()
    {
        var path = WriteLtxCheckpoint();
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        var model = VideoFolders.ModelFor(Video, VideoModelKind.Ltx23, Checkpoint);
        var running = Path.GetDirectoryName(model.DiffusionPath)!;
        Assert.Equal(Path.Combine(running, CopyId(Checkpoint) + ".sound.safetensors"), model.SoundPath);
        Assert.Null(LtxCheckpoints.SoundProblem(model));

        var (source, sourceMeta) = ReadTensors(path);
        var (sound, soundMeta) = ReadTensors(model.SoundPath!);
        Assert.Equal(sourceMeta, soundMeta);
        Assert.Equal(["audio_vae.decoder.conv_in.weight", "vocoder.conv_pre.weight"], sound.Keys.Order());
        foreach (var (name, tensor) in sound) Assert.Equal(source[name], tensor);
        // Every tensor is in exactly one of the two.
        Assert.Equal(source.Keys.Order(), sound.Keys.Concat(ReadTensors(model.DiffusionPath).Tensors.Keys).Order());
        Assert.Equal(4, Directory.GetFiles(running).Length);
        // It is no checkpoint to choose, and it goes with the copy.
        Assert.Single(LtxCheckpointLibrary.Look(Video));
        Assert.Null(LtxCheckpointLibrary.Delete(Video, Checkpoint));
        Assert.Empty(Directory.GetFiles(running));
    }

    [Fact]
    public async Task A_copy_from_before_gets_its_sound_file_the_first_time_it_is_needed()
    {
        var path = WriteLtxCheckpoint();
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        var model = VideoFolders.ModelFor(Video, VideoModelKind.Ltx23, Checkpoint);
        var running = Path.GetDirectoryName(model.DiffusionPath)!;
        foreach (var file in Directory.GetFiles(running, "*.sound.*")) File.Delete(file);
        Directory.CreateDirectory(Path.GetDirectoryName(model.TextEncoderPath)!);
        File.WriteAllText(model.TextEncoderPath, "x");
        // The clip without sound never needed it; one with sound says so.
        Assert.Null(model.Problem());
        Assert.NotNull(LtxCheckpoints.SoundProblem(model));
        var copied = File.GetLastWriteTimeUtc(model.DiffusionPath);

        using var server = SoundServer();
        IVideoEngine engine = server;
        var progress = new Collect<VideoProgress>();
        await engine.PrepareAsync(model, LtxAsked(), progress, default);
        Assert.Empty(progress.Items);
        Assert.NotNull(LtxCheckpoints.SoundProblem(model));
        await engine.PrepareAsync(model, SoundAsked(), progress, default);
        Assert.Equal([VideoStages.SoundFile], progress.Items.Select(p => p.Stage));
        Assert.Equal("Making this checkpoint’s sound file, once…", VideoPanels.Doing(progress.Items[0]));
        Assert.Null(LtxCheckpoints.SoundProblem(model));
        Assert.Equal(copied, File.GetLastWriteTimeUtc(model.DiffusionPath));
        // Once: the next clip finds it.
        await engine.PrepareAsync(model, SoundAsked(), progress, default);
        Assert.Single(progress.Items);

        // A file that was changed is made again; one whose checkpoint changed is not the checkpoint's any more.
        await File.AppendAllTextAsync(model.SoundPath!, "!");
        Assert.NotNull(LtxCheckpoints.SoundProblem(model));
        await engine.PrepareAsync(model, SoundAsked(), null, default);
        Assert.Null(LtxCheckpoints.SoundProblem(model));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        Assert.NotNull(LtxCheckpoints.SoundProblem(model));

        // A checkpoint whose sound parts were taken out makes silent clips, and says why.
        WriteLtxCheckpoint("quiet.safetensors", sound: false);
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, "quiet.safetensors"));
        var quiet = VideoFolders.ModelFor(Video, VideoModelKind.Ltx23, "quiet.safetensors");
        Assert.False(File.Exists(quiet.SoundPath));
        var e = await Assert.ThrowsAsync<VideoEngineException>(() => engine.PrepareAsync(quiet, SoundAsked() with { Checkpoint = "quiet.safetensors" }, null, default));
        Assert.Equal(LtxCheckpoints.NoSound, e.Message);

        // Orphans go with the copy they belonged to.
        File.Delete(path);
        File.Delete(Path.Combine(LtxCheckpoints_, "quiet.safetensors"));
        LtxCheckpointLibrary.DeleteOrphans(Video);
        Assert.Empty(Directory.GetFiles(running));
    }

    // ---- The card and the PC's memory ----

    [Fact]
    public async Task A_video_whose_later_pieces_cannot_fit_is_refused_before_the_first_is_made()
    {
        var memory = Ltx.Memory;
        var model = LtxStandIn();
        var (alone, followed, on) = (SoundAsked(), SoundAsked() with { Piece = new VideoPiece(1, 2) }, SoundAsked(lead: TestSound.Lead()));
        // A piece that goes on from a second is judged by the six seconds it draws, and so is the piece before it.
        Assert.Equal(memory.LeastCardFreeFor(LtxAsked() with { Frames = 145 }), memory.LeastCardFreeFor(on));
        Assert.Equal((memory.LeastCardFreeFor(on), memory.RamNeedFor(on)), (memory.LeastCardFreeFor(followed), memory.RamNeedFor(followed)));
        Assert.True(memory.LeastCardFreeFor(alone) < memory.LeastCardFreeFor(followed));

        // Room for five seconds by themselves, not for the six that follow.
        var rig = new Rig(chatLoaded: true);
        rig.Card.Other = 24 * Gb - memory.LeastCardFreeFor(alone) - Gb;
        await rig.Engine.MakeAsync(model, alone);
        Assert.Single(rig.Video.Made);
        var session = new VideoSession();
        await Assert.ThrowsAsync<VideoEngineException>(() => session.MakeAsync(rig.Engine, model, alone, VideoEstimate.For(alone), default, new VideoPieces(2, null)));
        Assert.Single(rig.Video.Made);
        // The same video without sound is made, its pieces continued as before.
        await session.MakeAsync(rig.Engine, model, alone with { Sound = false }, VideoEstimate.For(LtxAsked()), default,
            new VideoPieces(2, _ => Task.FromResult<byte[]?>(TestJpegs.Make(960, 640, seed: 1))));
        Assert.Equal(3, rig.Video.Made.Count);
    }

    [Fact]
    public void A_refusal_for_sound_names_the_whole_length_and_a_shorter_one_that_fits()
    {
        VideoRequest Of(int seconds) => VideoRequests.For(VideoModelKind.Ltx23, Typed, VideoQuality.Quick, PictureShape.Wide, 1, checkpoint: Checkpoint, seconds: seconds, sound: true);
        Assert.Equal((true, new VideoPiece(1, 2)), (Of(10).Sound, Of(10).Piece!.Value));
        Assert.Null(Of(8).Piece);
        Assert.False(VideoRequests.For(VideoModelKind.Wan22I2vA14B, Typed, VideoQuality.Quick, PictureShape.Wide, seconds: 10, sound: true) is { Sound: true } or { Piece: not null });

        // Ten seconds need what six do. With 14 GB free five seconds fit; fifteen can be twelve, whose pieces are shorter.
        var ten = VideoKindWords.TooLittleCard(Ltx, Of(10), 14 * Gb, null, "", after: true);
        Assert.Contains(" of graphics memory for 10 seconds with sound, and only ", ten);
        Assert.EndsWith(" Or choose 5 seconds, which fits as things are.", ten);
        Assert.EndsWith(" Or choose 12 seconds, which fits as things are.", VideoKindWords.TooLittleCard(Ltx, Of(15), 14 * Gb, null, "", after: true));
        // Shorter pieces need no more than a clip by itself, and their refusal says nothing of a length.
        Assert.DoesNotContain("seconds", VideoKindWords.TooLittleCard(Ltx, Of(12), 10 * Gb, null, "", after: true));
        // Once the first piece is made there is no other length to choose.
        Assert.DoesNotContain("Or choose", VideoKindWords.TooLittleCard(Ltx, SoundAsked(lead: TestSound.Lead()) with { Piece = new VideoPiece(2, 3) }, 14 * Gb, null, "", after: true));
        // A clip that goes on from another: a shorter one of its own.
        Assert.EndsWith(" Or choose 4 seconds, which fits as things are.", VideoKindWords.TooLittleCard(Ltx, SoundAsked(lead: TestSound.Lead()), 14 * Gb, null, "", after: true));
    }

    [Fact]
    public async Task What_stops_a_sound_file_is_said_without_the_checkpoints_name()
    {
        var path = WriteLtxCheckpoint();
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        var sound = LtxCheckpoints.SoundFileOf(LtxCheckpoints.CopyPath(Video, Checkpoint));
        File.Delete(sound);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal(LtxCheckpoints.SoundNotMade, await LtxCheckpointLibrary.EnsureSoundAsync(Video, Checkpoint));
        var full = await LtxCheckpointLibrary.EnsureSoundAsync(Video, Checkpoint, freeSpace: _ => 0);
        Assert.StartsWith("This checkpoint’s sound file needs about ", full);
        Assert.DoesNotContain("Zqxfjord", full);
        Assert.Null(await LtxCheckpointLibrary.EnsureSoundAsync(Video, Checkpoint));
        Assert.True(File.Exists(sound));
        // One of the two sound parts alone makes no sound.
        var half = LtxTensorShapes();
        half.Remove("vocoder.conv_pre.weight");
        Assert.False(LtxCheckpoints.Classify(LtxHeader(half))!.HasSound);
    }

    [Fact]
    public async Task The_sound_file_is_made_before_anything_leaves_the_card_and_only_for_a_clip_with_sound()
    {
        var model = LtxStandIn();
        var rig = new Rig(chatLoaded: true);
        await rig.Engine.MakeAsync(model, SoundAsked());
        Assert.Equal("prepare rest make made", rig.Order());
        var silent = new Rig(chatLoaded: true);
        await silent.Engine.MakeAsync(model, LtxAsked());
        Assert.Equal("rest make made", silent.Order());

        // One that can't be made: in words, with the chat model where it was, and nothing busy afterwards.
        var refused = new Rig(chatLoaded: true);
        refused.Video.CannotPrepare = LtxCheckpoints.NoSound;
        Assert.Equal(LtxCheckpoints.NoSound, (await Assert.ThrowsAsync<VideoEngineException>(() => refused.Engine.MakeAsync(model, SoundAsked()))).Message);
        Assert.True(refused.Chat.IsLoaded);
        Assert.False(refused.Coordinator.IsBusy);
        Assert.False(refused.Coordinator.IsMakingVideo);
        refused.Video.CannotPrepare = null;
        await refused.Engine.MakeAsync(model, SoundAsked());
        Assert.Single(refused.Video.Made);
    }

    // ---- In pieces, joined, kept ----

    private static FakeVideoEngine Marked() => new() { File = (r, n) => TestWebm.Engine(((char)('A' + n - 1)).ToString(), r.Width, r.Height, r.Frames, n) };

    [Fact]
    public async Task Pieces_with_sound_go_on_from_the_last_second_and_ask_the_page_for_nothing()
    {
        var engine = Marked();
        var session = new VideoSession();
        var first = SoundAsked(Frame());
        var made = await session.MakeAsync(engine, SoundModel, first, VideoEstimate.For(first), default, new VideoPieces(3, null));

        Assert.Equal([Seed, Seed + 1, Seed + 2], engine.Made.Select(m => m.Request.Seed));
        Assert.Equal([new VideoPiece(1, 3), new(2, 3), new(3, 3)], engine.Made.Select(m => m.Request.Piece!.Value));
        Assert.All(engine.Made, m => Assert.Equal((121, true), (m.Request.Frames, m.Request.Sound)));
        Assert.Same(first.StartFrame, engine.Made[0].Request.StartFrame);
        for (var piece = 2; piece <= 3; piece++)
        {
            var r = engine.Made[piece - 1].Request;
            Assert.Null(r.StartFrame);
            Assert.Equal(TestSound.End(piece - 1), r.Lead!.Sound);
            Assert.Equal(TestWebm.FrameMark(((char)('A' + piece - 2)).ToString(), 96), VideoClips.FrameBytes(r.Lead.Webm, last: false)![..7]);
        }
        Assert.Equal((361, 3, true), (made.Result.Frames, made.Parts, made.InPieces));
        Assert.Null(made.Result.Sound!.Problem(361, 24));
        Assert.Equal(TestSound.End(3), made.Result.SoundEnd);
        Assert.True(made.Request.Piece is null && made.LastPiece!.Piece is null);

        // Kept: the first piece's request, the whole sound, the end to go on from. It asks for the same video again.
        var clip = made.ToKeep();
        Assert.Empty(clip.Problems());
        Assert.Equal((true, 361, 3, false), (clip.WithSound, clip.TotalFrames, clip.Parts, clip.HasLead));
        Assert.Equal(made.Result.Sound.Wav, clip.Sound);
        Assert.Equal(SoundScript.Body(SoundModel, first, Seed).ToJsonString(), SoundScript.Body(SoundModel, clip.ToRequest(), clip.Seed).ToJsonString());
        Assert.NotNull(WebmSound.Write(clip.Video, new ClipSound(clip.Sound!), out _));
    }

    [Fact]
    public async Task A_stopped_video_keeps_its_finished_pieces_with_their_sound()
    {
        var engine = Marked();
        engine.FailFor = _ => engine.Made.Count == 2 ? "The engine stopped." : null;
        var session = new VideoSession();
        await Assert.ThrowsAsync<VideoEngineException>(() => session.MakeAsync(engine, SoundModel, SoundAsked(), VideoEstimate.For(SoundAsked()), default, new VideoPieces(3, null)));
        Assert.Equal((1, 3), (session.Unfinished!.Parts, session.Unfinished.Asked));
        Assert.Null(session.Unfinished.Result.Sound!.Problem(121, 24));
        Assert.Empty(session.Unfinished.ToKeep().Problems());
    }

    [Fact]
    public async Task Two_clips_joined_by_hand_have_both_sounds_and_silence_where_one_has_none()
    {
        async Task<VideoTry> Continued(VideoSession session, FakeVideoEngine engine, VideoTry before, bool sound)
        {
            var (next, problem) = VideoContinue.Of(before, TestJpegs.Make(960, 640, seed: before.Number));
            Assert.Null(problem);
            session.Hold(next!.Frame);
            var lead = sound ? VideoLead.After(before.Result.Webm, before.Result.SoundEnd, out _) : null;
            var request = LtxAsked(next.Frame.Bytes) with { Sound = sound, Lead = lead, Checkpoint = Checkpoint };
            return await session.MakeAsync(engine, SoundModel, request, VideoEstimate.For(request));
        }

        var (session, engine) = (new VideoSession(), Marked());
        var first = await session.MakeAsync(engine, SoundModel, SoundAsked(), VideoEstimate.For(SoundAsked()));
        var second = await Continued(session, engine, first, sound: true);
        Assert.Equal(ClipSound.LeadSamples, second.Result.Sound!.LeadIn);
        var both = session.Join(second);
        Assert.Null(both.Result.Sound!.Problem(241, 24));
        Assert.Equal(second.Result.SoundEnd, both.Result.SoundEnd);
        Assert.Empty(both.ToKeep().Problems());
        // Kept by itself, the second keeps what makes it again, and its sound begins with its first frame.
        var alone = second.ToKeep();
        Assert.Empty(alone.Problems());
        Assert.Equal((true, second.Request.Lead!.Webm.Length), (alone.HasLead, alone.LeadBytes));
        Assert.Null(new ClipSound(alone.Sound!).Problem(121, 24));
        Assert.Equal(SoundScript.Body(SoundModel, second.Request, 5).ToJsonString(), SoundScript.Body(SoundModel, alone.ToRequest(), 5).ToJsonString());

        // A silent one after a clip with sound: silence for its part, no end to go on from, and kept.
        var quiet = await Continued(session, engine, first, sound: false);
        var mixed = session.Join(quiet);
        Assert.Null(mixed.Result.Sound!.Problem(241, 24));
        Assert.All(mixed.Result.Sound.Pcm()[(250_000 * 2)..], s => Assert.Equal(0, s));
        Assert.Null(mixed.Result.SoundEnd);
        var row = mixed.ToKeep();
        Assert.Empty(row.Problems());
        Assert.Equal((false, true), (row.WithSound, row.HasSound));
        // Two silent ones stay silent.
        var silent = new VideoSession();
        var a = await silent.MakeAsync(engine, SoundModel, LtxAsked() with { Checkpoint = Checkpoint }, VideoEstimate.For(LtxAsked()));
        Assert.Null(silent.Join(await Continued(silent, engine, a, sound: false)).Result.Sound);
    }

    [Fact]
    public void The_estimate_counts_the_second_that_is_drawn_again_and_turning_the_data_into_sound()
    {
        var silent = VideoEstimate.For(LtxAsked(), warm: true);
        var alone = VideoEstimate.For(SoundAsked(), warm: true);
        Assert.Equal(silent.Total + Ltx.Times.Sound, alone.Total, 3);
        var on = VideoEstimate.For(SoundAsked(lead: TestSound.Lead()), warm: true);
        Assert.Equal(VideoEstimate.For(LtxAsked(Frame()) with { Frames = 145 }, warm: true).Drawing, on.Drawing, 3);
        // In pieces: the later ones are the longer ones.
        var whole = alone.InPieces(SoundAsked(), 3);
        Assert.Equal([Math.Round(alone.Total, 3), Math.Round(on.Total, 3), Math.Round(on.Total, 3)], whole.Pieces!.Select(p => Math.Round(p.Total, 3)));
    }
}
