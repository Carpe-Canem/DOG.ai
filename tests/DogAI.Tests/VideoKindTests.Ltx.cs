using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DogAI.Core.Images;
using DogAI.Core.Video;
using DogAI.Engine;
using DogAI.Engine.Images;
using DogAI.Engine.Video;
using DogAI.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>
/// LTX-2.3 (M38 step 3: Core, storage and engine; no screen): a checkpoint the owner adds, told by its header, run from
/// DOG.ai's copy of it without its sound parts, with Gemma 3 12B. Every checkpoint and LoRA here is made up: names,
/// shapes and a few bytes; none holds real weights.
/// </summary>
public partial class VideoKindTests
{
    private static readonly VideoKind Ltx = VideoKinds.Ltx23;

    private const string Checkpoint = "sub/Zqxfjord ltx.safetensors";

    private static VideoRequest LtxAsked(byte[]? frame = null, IReadOnlyList<VideoLora>? loras = null, PictureShape shape = PictureShape.Wide) =>
        Ltx.Request(Sentence, shape, Seed, frame, loras);

    // ---- The entry ----

    [Fact]
    public void Ltx_is_one_entry_per_family_with_gemma_pinned_and_the_video_page_lists_it()
    {
        // Saved by name: the new kinds go last.
        Assert.Equal("Ltx23", Enum.GetNames<VideoModelKind>()[^1]);
        Assert.Equal("Ltx", Enum.GetNames<VideoLoraKind>()[^1]);
        Assert.Equal(["Gemma3Encoder", "LtxCheckpoint"], Enum.GetNames<VideoFileKind>()[^2..]);

        Assert.Same(Ltx, VideoKinds.Of(VideoModelKind.Ltx23));
        Assert.Equal([VideoKinds.I2vA14B, Ltx], VideoKinds.Known);
        // The Video page walks All (Video's Model group, its missing line, the Animate… buttons) since step 5; the Models section walks InModels since step 4.
        Assert.Contains(Ltx, VideoKinds.All);
        Assert.Same(Ltx, VideoKinds.ById(Ltx.Id));
        Assert.Matches("^[a-z0-9-]+$", Ltx.Id);
        Assert.Equal("LTX-2.3", VideoKinds.TitleOf(VideoModelKind.Ltx23));

        // One model, from a checkpoint the owner adds, the trial's distilled recipe.
        Assert.False(Ltx.TwoExperts);
        Assert.True(VideoKinds.I2vA14B.TwoExperts);
        Assert.False(VideoKinds.TwoExperts(VideoModelKind.Ltx23));
        Assert.False(VideoKinds.TwoExperts(VideoModelKind.Wan22Ti2v5B));
        Assert.True(Ltx.FromCheckpoint);
        Assert.False(VideoKinds.I2vA14B.FromCheckpoint);
        Assert.Equal((121, 24, 8, 0, 1.0, 0.0, false, true), (Ltx.Frames, Ltx.Fps, Ltx.Steps, Ltx.HighNoiseSteps, Ltx.Guidance, Ltx.FlowShift, Ltx.RequiresStartFrame, Ltx.NoFlowShift));
        Assert.Empty(Ltx.Switches);

        // Gemma 3 12B, pinned as Hugging Face publishes it, into the text encoders folder.
        var gemma = Assert.Single(Ltx.Files);
        Assert.Same(VideoKinds.Gemma, gemma);
        Assert.Equal((VideoFileRole.TextEncoder, VideoFolders.TextEncoders, "gemma-3-12b-it-qat-UD-Q4_K_XL.gguf", "unsloth/gemma-3-12b-it-qat-GGUF", 7_432_229_248L,
            "da98f81c86916ed1c76b3eeda56b25cb7b8352b01093e2edb8028110fe2cb53b", "Gemma Terms of Use", (string?)null, false),
            (gemma.Role, gemma.Folder, gemma.FileName, gemma.Repo, gemma.Bytes, gemma.Sha256, gemma.Licence, gemma.Url, gemma.Shared));
        Assert.Same(Ltx.Files, VideoDownloads.FilesOf(VideoModelKind.Ltx23));
        Assert.Equal("The checkpoint", VideoDownloads.TitleOf(VideoFileRole.Model, VideoModelKind.Ltx23));
        Assert.Equal("The low-noise model", VideoDownloads.TitleOf(VideoFileRole.Model, VideoModelKind.Wan22I2vA14B));
        Assert.Equal((VideoFileKind.LtxCheckpoint, VideoFileKind.Gemma3Encoder),
            (VideoFileVerdict.KindFor(VideoFileRole.Model, VideoModelKind.Ltx23), VideoFileVerdict.KindFor(VideoFileRole.TextEncoder, VideoModelKind.Ltx23)));

        // Its files as a kept clip names them: the checkpoint and the text encoder, nothing else.
        var files = VideoFiles.ForCheckpoint(VideoModelKind.Ltx23, Checkpoint);
        Assert.Equal(new VideoFiles(Checkpoint, "", gemma.FileName, "", null, VideoModelKind.Ltx23), files);
        Assert.Empty(files.Problems());
        Assert.NotEmpty((files with { Vae = "vae.safetensors" }).Problems());
        Assert.NotEmpty((files with { FastDecoder = "taeltx.safetensors" }).Problems());
        Assert.NotEmpty((files with { HighNoise = "x.gguf" }).Problems());
        Assert.NotEmpty((files with { Model = @"C:\x\ltx.safetensors" }).Problems());
        Assert.NotEmpty((files with { Model = "ltx.ckpt" }).Problems());
    }

    [Fact]
    public void Ltx_runs_dogais_copy_of_the_checkpoint_named_by_a_hash_never_the_owners_file()
    {
        var model = VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Ltx23, Checkpoint);
        var copy = LtxCheckpoints.CopyName(Checkpoint);
        Assert.Matches("^[0-9a-f]{16}\\.safetensors$", copy);
        Assert.Equal(new VideoModel(@"D:\m\video\checkpoints\.running\" + copy, "", @"D:\m\video\text_encoders\gemma-3-12b-it-qat-UD-Q4_K_XL.gguf", "",
            VideoModelKind.Ltx23, null, @"D:\m\video\loras", @"D:\m\video\checkpoints\sub\Zqxfjord ltx.safetensors"), model);
        Assert.DoesNotContain("Zqxfjord", model.DiffusionPath);
        Assert.Equal(["checkpoint", "text encoder"], model.Files.Select(f => f.Name));
        // One spelling: the same copy whatever the case or the slashes; another checkpoint, another copy.
        Assert.Equal(copy, LtxCheckpoints.CopyName(@"SUB\zqxfjord LTX.safetensors"));
        Assert.NotEqual(copy, LtxCheckpoints.CopyName("other.safetensors"));
        Assert.Equal(@"D:\m\video\checkpoints\.running\" + Path.ChangeExtension(copy, ".json"), LtxCheckpoints.StampPath(model.DiffusionPath));
    }

    // ---- The request, and what reaches the engine ----

    [Fact]
    public void Ltx_takes_a_sentence_with_or_without_a_first_frame_and_refuses_what_it_has_not()
    {
        var words = LtxAsked();
        Assert.Equal((Sentence, 960, 640, Seed, VideoDecoder.Fast, 121, 24, 8, "euler", 1.0, 0.0, 70, false, VideoModelKind.Ltx23, 0),
            (words.Prompt, words.Width, words.Height, words.Seed, words.Decoder, words.Frames, words.Fps, words.Steps, words.Sampler,
                words.Guidance, words.FlowShift, words.Compression, words.Faster, words.Kind, words.HighNoiseSteps));
        Assert.Equal(VideoRequest.FixedNegative, words.NegativePrompt);
        Assert.Empty(words.Problems());
        Assert.Empty(LtxAsked(Frame()).Problems());
        // DOG.ai's Small sizes, each a multiple of 32 (all three made on the pinned engine in step 3).
        Assert.Empty(LtxAsked(shape: PictureShape.Tall).Problems());
        Assert.Equal((640, 960), (LtxAsked(shape: PictureShape.Tall).Width, LtxAsked(shape: PictureShape.Tall).Height));
        Assert.Equal((768, 768), (LtxAsked(shape: PictureShape.Square).Width, LtxAsked(shape: PictureShape.Square).Height));

        // No flow shift, no Faster, no other decoder, no high-noise steps; and a flow shift of 0 only for it.
        Assert.Contains("LTX-2.3 takes no flow shift.", (words with { FlowShift = 5 }).Problems());
        Assert.Contains("LTX-2.3 has no Faster.", (words with { Faster = true }).Problems().Select(Core.Text.ScreenNames.Plain));
        Assert.Contains("LTX-2.3 has only its fast decoder.", (words with { Decoder = VideoDecoder.Own }).Problems());
        Assert.Contains(VideoKind.OneModelSteps, (words with { HighNoiseSteps = 2 }).Problems());
        Assert.Contains("Flow shift must be above 0 and at most 30.", (new VideoRequest(Sentence) with { FlowShift = 0 }).Problems());
        Assert.Contains("Flow shift must be above 0 and at most 30.", (Asked() with { FlowShift = 0 }).Problems());
        // A LoRA goes to its one model: never one for an expert.
        Assert.Empty(LtxAsked(loras: [new("Zqxdrift.safetensors", 0.8)]).Problems());
        Assert.Contains("Only a video model with two experts takes a LoRA for one of them.", LtxAsked(loras: [new("a_high.safetensors", 1, VideoLoraRole.High)]).Problems());
    }

    /// <summary>LTX-2.3's body, written out: the request that made the trial's clip frame for frame (step 3).</summary>
    private static string LtxBody(string? frame = null, string loras = "") =>
        "{\"prompt\":\"A fox runs through the snow.\",\"negative_prompt\":\"" + Negative + "\",\"width\":960,\"height\":640,\"seed\":4000000123," +
        "\"video_frames\":121,\"fps\":24,\"sample_params\":{\"sample_method\":\"euler\",\"sample_steps\":8,\"guidance\":{\"txt_cfg\":1}}," +
        "\"output_format\":\"webm\",\"output_compression\":70,\"preview\":\"none\",\"preview_interval\":4" +
        (frame is null ? "" : ",\"init_image\":\"" + frame + "\"") + loras + "}";

    [Fact]
    public void Ltxs_request_body_is_pinned_whole()
    {
        Assert.Equal(LtxBody(), SdApi.VideoBody(LtxAsked(), Seed).ToJsonString());
        var frame = Frame();
        Assert.Equal(LtxBody(Base64(frame)), SdApi.VideoBody(LtxAsked(frame), Seed).ToJsonString());
        // Never a preview: the checkpoint has no fast decoder.
        Assert.Equal(LtxBody(), SdApi.VideoBody(LtxAsked() with { Preview = true }, Seed).ToJsonString());
        // A LoRA is sent once, to the one model.
        const string list = ",\"lora\":[{\"path\":\"motion/Zqxdrift.safetensors\",\"multiplier\":0.8,\"is_high_noise\":false}," +
            "{\"path\":\"Zqxtide.safetensors\",\"multiplier\":1,\"is_high_noise\":false}]";
        Assert.Equal(LtxBody(loras: list), SdApi.VideoBody(LtxAsked(loras: [new(@"motion\Zqxdrift.safetensors", 0.8), new("Zqxtide.safetensors")]), Seed).ToJsonString());
        var body = SdApi.VideoBody(LtxAsked(frame, [new("a.safetensors")]) with { Preview = true }, Seed).ToJsonString();
        foreach (var never in new[] { "flow_shift", "high_noise_sample_params", "vae_tiling", "end_image", "cache_mode", "moe_boundary", "scheduler", "\"tae\"", ":\\\\" })
            Assert.DoesNotContain(never, body);
    }

    [Fact]
    public void Ltxs_start_list_is_pinned_whole()
    {
        var model = VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Ltx23, Checkpoint);
        string[] files =
        [
            "--listen-ip", "127.0.0.1", "--listen-port", "41235",
            "-m", @"D:\m\video\checkpoints\.running\" + LtxCheckpoints.CopyName(Checkpoint),
            "--llm", @"D:\m\video\text_encoders\gemma-3-12b-it-qat-UD-Q4_K_XL.gguf",
        ];
        string[] rest = ["--serve-html-path", @"D:\e\dogai-blank.html", "--completed-ttl-seconds", "60", "--disable-image-metadata"];
        Assert.Equal([.. files, .. rest, "--max-vram", "-3"], VideoServer.Arguments(model, LtxAsked(), 41235, @"D:\e\dogai-blank.html"));
        Assert.Equal([.. files, .. rest, "--max-vram", "-3"], VideoServer.Arguments(model, LtxAsked(Frame()), 41235, @"D:\e\dogai-blank.html"));
        // With a LoRA: the folder, and the pinned build's name for applying it at run time.
        Assert.Equal([.. files, "--lora-model-dir", @"D:\m\video\loras", "--lora-apply-mode", "forward", .. rest, "--max-vram", "13.5"],
            VideoServer.Arguments(model, LtxAsked(loras: [new("a.safetensors")]), 41235, @"D:\e\dogai-blank.html", "13.5"));
        foreach (var args in new[] { VideoServer.Arguments(model, LtxAsked(), 1, "b.html"), VideoServer.Arguments(model, LtxAsked(loras: [new("a.safetensors")]), 1, "b.html") })
        {
            Assert.Equal("--max-vram", args[^2]);
            Assert.DoesNotContain(args, a => a is "--diffusion-model" or "--vae" or "--taesd" or "--taesd-preview-only" or "--t5xxl" or "--offload-to-cpu" or "--mmap"
                or "--sage-attn" or "--params-backend" or "-v" or "--verbose" or "-o" or "--output" or "--hires-upscalers-dir" or "--high-noise-diffusion-model");
            Assert.DoesNotContain(args, a => a.Contains("Zqxfjord"));
        }
    }

    // ---- The checkpoint, by its header ----

    private static Dictionary<string, string> LtxMetadata(string? version = "2.3.0", string? cls = "AVTransformer3DModel", string? quant = "float8_e4m3fn")
    {
        var meta = new Dictionary<string, string>();
        if (version is not null) meta["model_version"] = version;
        if (cls is not null) meta["config"] = "{\"transformer\":{\"_class_name\":\"" + cls + "\",\"num_layers\":48}}";
        if (quant is not null) meta["_quantization_metadata"] = "{\"format_version\":\"1.0\",\"layers\":{\"model.diffusion_model.transformer_blocks.1.attn1.to_q\":{\"format\":\"" + quant + "\"}}}";
        return meta;
    }

    private static Dictionary<string, long[]> LtxTensorShapes(int width = 4096, int blocks = 48, bool gate = true, bool vae = true, bool text = true, bool sound = true)
    {
        var t = new Dictionary<string, long[]> { ["model.diffusion_model.patchify_proj.weight"] = [width, 128] };
        for (var b = 0; b < blocks; b++) t[$"model.diffusion_model.transformer_blocks.{b}.attn1.to_q.weight"] = [width, width];
        if (gate) t["model.diffusion_model.transformer_blocks.0.attn1.to_gate_logits.weight"] = [32, width];
        if (vae) t["vae.decoder.conv_in.conv.weight"] = [1024, 128, 3, 3, 3];
        if (text) t["text_embedding_projection.video_aggregate_embed.weight"] = [4096, 188160];
        if (sound)
        {
            t["audio_vae.decoder.conv_in.weight"] = [512, 8, 3, 3];
            t["vocoder.conv_pre.weight"] = [1536, 128, 7];
        }
        return t;
    }

    private static SafetensorsHeader LtxHeader(Dictionary<string, long[]>? tensors = null, Dictionary<string, string>? metadata = null, string[]? types = null) =>
        new(tensors ?? LtxTensorShapes(), metadata ?? LtxMetadata(), new HashSet<string>(types ?? ["BF16", "F32", "F8_E4M3", "U8"], StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void An_ltx_checkpoint_is_told_by_its_tensors_and_its_metadata_only_corroborates()
    {
        var verdict = LtxCheckpoints.Classify(LtxHeader())!;
        Assert.True(verdict.Usable);
        Assert.True(verdict.HasSound);
        Assert.Equal("An LTX-2.3 checkpoint. DOG.ai runs a copy of it without its sound parts.", verdict.Note);
        var silent = LtxCheckpoints.Classify(LtxHeader(LtxTensorShapes(sound: false)))!;
        Assert.Equal((true, false, "An LTX-2.3 checkpoint."), (silent.Usable, silent.HasSound, silent.Note));
        // Without metadata the tensors decide; plain BF16 needs no quantization notes.
        Assert.True(LtxCheckpoints.Classify(LtxHeader(metadata: [], types: ["BF16", "F32"]))!.Usable);

        // Not LTX at all: no verdict, so the folder's other readers say what it is.
        Assert.Null(LtxCheckpoints.Classify(new SafetensorsHeader(new Dictionary<string, long[]> { ["model.diffusion_model.input_blocks.0.0.weight"] = [320, 4, 3, 3] }, new Dictionary<string, string>())));
        // What is refused, each in words.
        Assert.Contains("another size (3,072 wide, 48 blocks)", LtxCheckpoints.Classify(LtxHeader(LtxTensorShapes(width: 3072)))!.Note);
        Assert.Contains("another size (4,096 wide, 28 blocks)", LtxCheckpoints.Classify(LtxHeader(LtxTensorShapes(blocks: 28)))!.Note);
        Assert.Equal("An LTX checkpoint of an earlier version. DOG.ai takes LTX-2.3.", LtxCheckpoints.Classify(LtxHeader(LtxTensorShapes(gate: false)))!.Note);
        Assert.Equal("An LTX checkpoint of version 2.0.0. DOG.ai takes LTX-2.3.", LtxCheckpoints.Classify(LtxHeader(metadata: LtxMetadata(version: "2.0.0")))!.Note);
        // A value from the file is shown only when it is short and plain.
        Assert.Equal("An LTX checkpoint of version another kind. DOG.ai takes LTX-2.3.", LtxCheckpoints.Classify(LtxHeader(metadata: LtxMetadata(version: "1 <b>x</b>")))!.Note);
        Assert.Equal("Its settings name another kind of model than LTX-2.3.", LtxCheckpoints.Classify(LtxHeader(metadata: LtxMetadata(cls: "LTXVideoTransformer3DModel")))!.Note);
        Assert.Contains("without its video decoder", LtxCheckpoints.Classify(LtxHeader(LtxTensorShapes(vae: false)))!.Note);
        Assert.Contains("without its text projection", LtxCheckpoints.Classify(LtxHeader(LtxTensorShapes(text: false)))!.Note);
        Assert.Equal("An LTX-2.3 checkpoint stored as I8, a form DOG.ai hasn’t tried.", LtxCheckpoints.Classify(LtxHeader(types: ["BF16", "I8"]))!.Note);
        // ComfyUI's fp8 with its notes is the form tried; another form, or fp8 without notes, is not.
        Assert.Equal("An LTX-2.3 checkpoint repacked in a form DOG.ai hasn’t tried.", LtxCheckpoints.Classify(LtxHeader(metadata: LtxMetadata(quant: "nvfp4")))!.Note);
        Assert.False(LtxCheckpoints.Classify(LtxHeader(metadata: LtxMetadata(quant: null)))!.Usable);
        Assert.All(new[] { LtxHeader(LtxTensorShapes(width: 3072)), LtxHeader(types: ["BF16", "I8"]) }, h => Assert.False(LtxCheckpoints.Classify(h)!.Usable));

        // The video models folder's reader calls it one, wherever it lies (it is used only from the checkpoints folder).
        Assert.Equal(VideoFileKind.LtxCheckpoint, VideoFileRecognizer.Classify(LtxHeader()).Kind);
        Assert.Equal(VideoFileKind.Unknown, VideoFileRecognizer.Classify(LtxHeader(LtxTensorShapes(gate: false))).Kind);
        // Gemma 3 12B by its GGUF header; the 4B is another size.
        Assert.Equal(VideoFileKind.Gemma3Encoder, VideoFileRecognizer.ClassifyGguf("gemma3", 3840, "Gemma-3-12B-It", null, "g.gguf").Kind);
        Assert.Equal(VideoFileKind.Unknown, VideoFileRecognizer.ClassifyGguf("gemma3", 2560, "Gemma-3-4B-It", null, "g.gguf").Kind);
        Assert.Equal(VideoFileKind.Umt5Encoder, VideoFileRecognizer.ClassifyGguf("t5encoder", 4096, "umt5-xxl", null, "u.gguf").Kind);
    }

    // ---- DOG.ai's copy, on small made-up files ----

    private string LtxCheckpoints_ => VideoFolders.CheckpointFolder(Video);

    /// <summary>A small file shaped like an LTX-2.3 checkpoint: real data offsets, a few bytes a tensor (the patch projection 1 MB).</summary>
    private string WriteLtxCheckpoint(string relative = Checkpoint, bool sound = true, Action<JsonObject>? change = null)
    {
        var tensors = new List<(string Name, string Type, long[] Shape)>
        {
            ("model.diffusion_model.patchify_proj.weight", "BF16", [4096, 128]),
            ("model.diffusion_model.transformer_blocks.0.attn1.to_gate_logits.weight", "BF16", [32, 4]),
        };
        for (var b = 0; b < 48; b++)
        {
            tensors.Add(($"model.diffusion_model.transformer_blocks.{b}.attn1.to_q.weight", "F8_E4M3", [4, 4]));
            tensors.Add(($"model.diffusion_model.transformer_blocks.{b}.attn1.to_q.weight_scale", "F32", []));
            tensors.Add(($"model.diffusion_model.transformer_blocks.{b}.attn1.to_q.comfy_quant", "U8", [3]));
        }
        tensors.Add(("vae.decoder.conv_in.conv.weight", "BF16", [8, 4]));
        tensors.Add(("text_embedding_projection.video_aggregate_embed.weight", "BF16", [4, 4]));
        if (sound)
        {
            // Put between the others, as in the real file, so the copy must close the gaps.
            tensors.Insert(1, ("audio_vae.decoder.conv_in.weight", "BF16", [16, 16]));
            tensors.Add(("vocoder.conv_pre.weight", "F32", [7, 9]));
        }
        var header = new JsonObject();
        var metadata = new JsonObject
        {
            ["model_version"] = "2.3.0",
            ["license"] = "Zqxlicence – “quoted” text with ünïcödé",
            ["config"] = "{\"transformer\":{\"_class_name\":\"AVTransformer3DModel\"}}",
            ["_quantization_metadata"] = "{\"format_version\":\"1.0\",\"layers\":{\"model.diffusion_model.transformer_blocks.0.attn1.to_q\":{\"format\":\"float8_e4m3fn\"}}}",
        };
        header["__metadata__"] = metadata;
        long at = 0;
        var data = new MemoryStream();
        var seed = 0;
        foreach (var (name, type, shape) in tensors)
        {
            var size = shape.Aggregate(1L, (a, d) => a * d) * type switch { "F32" => 4, "BF16" => 2, _ => 1 };
            header[name] = new JsonObject { ["dtype"] = type, ["shape"] = new JsonArray(shape.Select(d => (JsonNode)d).ToArray()), ["data_offsets"] = new JsonArray(at, at + size) };
            for (var i = 0; i < size; i++) data.WriteByte((byte)(seed + i * 7));
            seed += 13;
            at += size;
        }
        change?.Invoke(header);
        var json = Encoding.UTF8.GetBytes(header.ToJsonString());
        var path = Path.Combine(LtxCheckpoints_, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var file = File.Create(path))
        {
            file.Write(BitConverter.GetBytes((long)json.Length));
            file.Write(json);
            data.Position = 0;
            data.CopyTo(file);
        }
        return path;
    }

    /// <summary>Every tensor of a safetensors file: its type, shape and bytes; and its metadata as text.</summary>
    private static (Dictionary<string, (string Type, string Shape, string Bytes)> Tensors, string Metadata) ReadTensors(string path)
    {
        var all = File.ReadAllBytes(path);
        var n = BitConverter.ToInt64(all, 0);
        var header = JsonNode.Parse(all.AsSpan(8, (int)n))!.AsObject();
        var start = 8 + n;
        var tensors = new Dictionary<string, (string, string, string)>();
        foreach (var (name, value) in header)
        {
            if (name == "__metadata__") continue;
            var off = value!["data_offsets"]!.AsArray();
            var (a, b) = (off[0]!.GetValue<long>(), off[1]!.GetValue<long>());
            tensors[name] = (value["dtype"]!.GetValue<string>(), value["shape"]!.ToJsonString(), Convert.ToHexString(all.AsSpan((int)(start + a), (int)(b - a))));
        }
        return (tensors, header["__metadata__"]?.ToJsonString() ?? "");
    }

    [Fact]
    public async Task Dogais_copy_leaves_out_the_sound_parts_and_copies_every_other_tensor_byte_for_byte()
    {
        var path = WriteLtxCheckpoint();
        var found = Assert.Single(LtxCheckpointLibrary.Look(Video));
        Assert.Equal((Checkpoint, true, true, LtxCopyState.Missing), (found.Path, found.Verdict.Usable, found.Verdict.HasSound, found.Copy));
        var model = VideoFolders.ModelFor(Video, VideoModelKind.Ltx23, Checkpoint);
        Directory.CreateDirectory(Path.GetDirectoryName(model.TextEncoderPath)!);
        File.WriteAllText(model.TextEncoderPath, "x");
        Assert.Equal(LtxCheckpoints.NotCopied, model.Problem());

        var reports = new List<LtxCopyProgress>();
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint, new SyncProgress<LtxCopyProgress>(reports.Add)));
        Assert.Contains(reports, r => !r.Checking && r.Done == r.Total);
        Assert.Contains(reports, r => r.Checking && r.Done == r.Total);
        Assert.Null(model.Problem());
        Assert.False(File.Exists(model.DiffusionPath + ".part"));

        var (source, sourceMeta) = ReadTensors(path);
        var (copy, copyMeta) = ReadTensors(model.DiffusionPath);
        Assert.Equal(sourceMeta, copyMeta);
        Assert.Equal(source.Keys.Where(k => !k.StartsWith("audio_vae.") && !k.StartsWith("vocoder.")).Order(), copy.Keys.Order());
        foreach (var (name, tensor) in copy) Assert.Equal(source[name], tensor);
        // Its header is a safetensors header: padded to eight bytes, read by DOG.ai's own reader, an LTX-2.3 checkpoint without sound.
        Assert.Equal(0, BitConverter.ToInt64(File.ReadAllBytes(model.DiffusionPath), 0) % 8);
        await using (var stream = File.OpenRead(model.DiffusionPath))
        {
            var read = LtxCheckpoints.Classify(SafetensorsHeader.Read(stream))!;
            Assert.Equal((true, false), (read.Usable, read.HasSound));
        }
        // The stamp names no file, only sizes and a date.
        var stamp = File.ReadAllText(LtxCheckpoints.StampPath(model.DiffusionPath));
        Assert.DoesNotContain("Zqxfjord", stamp);
        Assert.Equal(new LtxCopyStamp(1, new FileInfo(path).Length, new FileInfo(path).LastWriteTimeUtc.Ticks, new FileInfo(model.DiffusionPath).Length), LtxCheckpoints.ReadStamp(model.DiffusionPath));

        // The copy is never listed as a checkpoint (it would be copied again).
        Assert.Equal(LtxCopyState.Ready, Assert.Single(LtxCheckpointLibrary.Look(Video)).Copy);
        // Asked again: nothing to do.
        var before = File.GetLastWriteTimeUtc(model.DiffusionPath);
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        Assert.Equal(before, File.GetLastWriteTimeUtc(model.DiffusionPath));

        // A checkpoint that changed: its copy is stale until made again.
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        Assert.Equal(LtxCopyState.Stale, LtxCheckpoints.StateOf(path, model.DiffusionPath));
        Assert.Equal(LtxCheckpoints.Stale, model.Problem());
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        Assert.Null(model.Problem());
        // A copy whose size is not the stamp's is no copy.
        await File.AppendAllTextAsync(model.DiffusionPath, "!");
        Assert.Equal(LtxCheckpoints.NotCopied, model.Problem());
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));

        // A checkpoint without sound is copied as it is.
        WriteLtxCheckpoint("quiet.safetensors", sound: false);
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, "quiet.safetensors"));
        var quiet = VideoFolders.ModelFor(Video, VideoModelKind.Ltx23, "quiet.safetensors");
        Assert.Equal(ReadTensors(Path.Combine(LtxCheckpoints_, "quiet.safetensors")).Tensors, ReadTensors(quiet.DiffusionPath).Tensors);

        // Deleting a checkpoint takes its copy and stamp; a copy whose checkpoint went another way is tidied.
        File.Delete(Path.Combine(LtxCheckpoints_, "quiet.safetensors"));
        Assert.Equal(2, LtxCheckpointLibrary.DeleteOrphans(Video));
        Assert.False(File.Exists(quiet.DiffusionPath));
        Assert.True(File.Exists(model.DiffusionPath));
        Assert.Null(LtxCheckpointLibrary.Delete(Video, Checkpoint));
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(model.DiffusionPath));
        Assert.False(File.Exists(LtxCheckpoints.StampPath(model.DiffusionPath)));
        Assert.Equal(LtxCheckpoints.Gone, model.Problem());
        Assert.NotNull(LtxCheckpointLibrary.Delete(Video, @"..\..\x.safetensors"));
        Assert.NotNull(LtxCheckpointLibrary.Delete(Video, ".running/" + LtxCheckpoints.CopyName(Checkpoint)));
    }

    [Fact]
    public async Task A_damaged_or_foreign_checkpoint_is_never_copied_and_leaves_nothing_behind()
    {
        // Offsets past the file's end, and two tensors on the same bytes: refused in words, before anything is written.
        WriteLtxCheckpoint("long.safetensors", change: h => h["vae.decoder.conv_in.conv.weight"]!["data_offsets"] = new JsonArray(0, 1L << 40));
        Assert.StartsWith("The checkpoint can’t be copied: ", await LtxCheckpointLibrary.MakeCopyAsync(Video, "long.safetensors"));
        WriteLtxCheckpoint("overlap.safetensors", change: h => h["vae.decoder.conv_in.conv.weight"]!["data_offsets"] = new JsonArray(0, 64));
        Assert.StartsWith("The checkpoint can’t be copied: ", await LtxCheckpointLibrary.MakeCopyAsync(Video, "overlap.safetensors"));
        var running = Path.Combine(LtxCheckpoints_, LtxCheckpoints.RunningFolder);
        Assert.True(!Directory.Exists(running) || Directory.GetFiles(running).Length == 0);

        // A file that is not an LTX-2.3 checkpoint, one of the old formats, a path outside the folder.
        VideoModelsTests.WriteSafetensors(Path.Combine(LtxCheckpoints_, "sdxl.safetensors"), [("model.diffusion_model.input_blocks.0.0.weight", [320, 4, 3, 3])]);
        Assert.Equal("Not an LTX-2.3 checkpoint.", await LtxCheckpointLibrary.MakeCopyAsync(Video, "sdxl.safetensors"));
        File.WriteAllText(Path.Combine(LtxCheckpoints_, "old.ckpt"), "pickle");
        Assert.Equal(ImageFileRecognizer.RefusedNote, LtxCheckpointLibrary.Look(Video).Single(f => f.Path == "old.ckpt").Verdict.Note);
        Assert.Equal("That file isn’t in the video checkpoints folder.", await LtxCheckpointLibrary.MakeCopyAsync(Video, @"..\x.safetensors"));
        Assert.Equal(LtxCheckpoints.Gone, await LtxCheckpointLibrary.MakeCopyAsync(Video, "none.safetensors"));
        // A cancel deletes what was written.
        WriteLtxCheckpoint();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint, ct: new CancellationToken(true)));
        Assert.True(!Directory.Exists(running) || Directory.GetFiles(running).Length == 0);
        Assert.Equal("DOG.ai’s copy of this checkpoint needs about 30.0 GB on the disk, and only 20.0 GB is free there.", LtxCheckpoints.TooLittleDisk(30L << 30, 20L << 30));
        // A disk with less room than the copy and a gigabyte beside it: refused in those words, before a byte is written.
        var size = new FileInfo(Path.Combine(LtxCheckpoints_, Checkpoint)).Length;
        string? asked = null;
        var refused = await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint, freeSpace: path => { asked = path; return LtxCheckpoints.DiskMargin; });
        Assert.StartsWith("DOG.ai’s copy of this checkpoint needs about ", refused);
        Assert.EndsWith(", and only 1.0 GB is free there.", refused);
        Assert.Equal(LtxCheckpoints.CopyPath(Video, Checkpoint), asked);
        Assert.True(!Directory.Exists(running) || Directory.GetFiles(running).Length == 0);
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint, freeSpace: _ => 2 * size + LtxCheckpoints.DiskMargin));
        // A stale copy is deleted before the room is judged: it is of no use, and as large as the copy that replaces it.
        var copyPath = LtxCheckpoints.CopyPath(Video, Checkpoint);
        File.SetLastWriteTimeUtc(Path.Combine(LtxCheckpoints_, Checkpoint), DateTime.UtcNow.AddMinutes(7));
        Assert.Equal(LtxCopyState.Stale, LtxCheckpoints.StateOf(Path.Combine(LtxCheckpoints_, Checkpoint), copyPath));
        long? seen = null;
        Assert.StartsWith("DOG.ai’s copy of this checkpoint needs about ", await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint,
            freeSpace: path => { seen = File.Exists(path) ? new FileInfo(path).Length : 0; return LtxCheckpoints.DiskMargin; }));
        Assert.Equal(0, seen);
        Assert.False(File.Exists(copyPath));
        Assert.False(File.Exists(LtxCheckpoints.StampPath(copyPath)));
    }

    // ---- LoRAs ----

    [Fact]
    public void An_ltx_lora_is_told_by_its_tensors_and_kept_to_ltx()
    {
        string[] modules = ["attn1.to_q", "attn1.to_k", "attn2.to_q", "ff.net.0.proj"];
        Dictionary<string, long[]> Comfy(int width, int blocks, bool sound = false)
        {
            var t = new Dictionary<string, long[]>();
            for (var b = 0; b < blocks; b++)
            {
                foreach (var m in modules.Concat(sound ? ["audio_attn1.to_q", "audio_to_video_attn.to_k"] : []))
                {
                    t[$"diffusion_model.transformer_blocks.{b}.{m}.lora_A.weight"] = [32, m.StartsWith("audio") ? 2048 : width];
                    t[$"diffusion_model.transformer_blocks.{b}.{m}.lora_B.weight"] = [width, 32];
                }
            }
            return t;
        }
        VideoLoraVerdict Of(Dictionary<string, long[]> t) => VideoLoraRecognizer.Classify(new SafetensorsHeader(t, new Dictionary<string, string>()));

        var plain = Of(Comfy(4096, 48));
        Assert.Equal((VideoLoraKind.Ltx, 32, 48 * 8, "For LTX-2.3 (made for LTX-2)."), (plain.Kind, plain.Rank, plain.Tensors, plain.Note));
        Assert.Equal(VideoLoraKind.Ltx, Of(Comfy(4096, 48, sound: true)).Kind);
        // kohya's spelling.
        var kohya = new Dictionary<string, long[]>
        {
            ["lora_unet_transformer_blocks_0_attn1_to_q.lora_down.weight"] = [16, 4096],
            ["lora_unet_transformer_blocks_0_attn1_to_q.lora_up.weight"] = [4096, 16],
            ["lora_unet_transformer_blocks_0_attn1_to_q.alpha"] = [],
        };
        Assert.Equal((VideoLoraKind.Ltx, 16), (Of(kohya).Kind, Of(kohya).Rank));
        // Another width or more blocks is another model's.
        Assert.Equal(VideoLoraKind.Unusable, Of(Comfy(3072, 48)).Kind);
        Assert.Equal(VideoLoraKind.Unusable, Of(Comfy(4096, 60)).Kind);
        // A Wan LoRA is still a Wan LoRA.
        Assert.Equal(VideoLoraKind.Wan14B, Of(new Dictionary<string, long[]> { ["diffusion_model.blocks.0.self_attn.q.lora_A.weight"] = [8, 5120], ["diffusion_model.blocks.0.self_attn.q.lora_B.weight"] = [5120, 8] }).Kind);

        // Kept to LTX-2.3, and LTX-2.3 takes nothing else.
        Assert.True(VideoLoraKinds.Fits(VideoLoraKind.Ltx, VideoModelKind.Ltx23));
        Assert.False(VideoLoraKinds.Fits(VideoLoraKind.Ltx, VideoModelKind.Wan22I2vA14B));
        Assert.False(VideoLoraKinds.Fits(VideoLoraKind.Ltx, VideoModelKind.Wan22Ti2v5B));
        Assert.All(new[] { VideoLoraKind.Wan14B, VideoLoraKind.Wan21I2v, VideoLoraKind.Wan5B, VideoLoraKind.Unusable }, k => Assert.False(VideoLoraKinds.Fits(k, VideoModelKind.Ltx23)));
        Assert.Equal(VideoModelKind.Ltx23, VideoLoraKinds.ModelOf(VideoLoraKind.Ltx));
        Assert.Equal("was made for LTX-2, not for Wan 2.2 I2V 14B", VideoLoraKinds.OtherModel(VideoLoraKind.Ltx, VideoModelKind.Wan22I2vA14B));
        Assert.Equal("was made for a Wan 14B model, not for LTX-2.3", VideoLoraKinds.OtherModel(VideoLoraKind.Wan14B, VideoModelKind.Ltx23));

        // One file, one entry: LTX LoRAs never pair, whatever their names say, and go to the one model.
        VideoLoraFile File(string path) => new(path, path, 1, DateTime.UtcNow, plain);
        var items = VideoLoraPairs.Match([File("Zqxwave_high.safetensors"), File("Zqxwave_low.safetensors")]);
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.Equal((false, VideoLoraRole.Both), (i.IsPair, i.Role)));
        Assert.Equal([new VideoLora("Zqxwave_high.safetensors", 0.6)], items[0].ToRequest(0.6, VideoModelKind.Ltx23));
        Assert.Equal([("a.safetensors", 0.6, false)], VideoLoras.Entries([new("a.safetensors", 0.6)], VideoModelKind.Ltx23));
        Assert.Equal(1, VideoKindMemory.OnOneExpert(LtxAsked(loras: [new("a.safetensors")])));
        Assert.Equal(2, VideoKindMemory.OnOneExpert(LtxAsked(loras: [new("a.safetensors"), new("b.safetensors")])));
    }

    [Fact]
    public async Task An_ltx_lora_of_another_model_is_refused_before_the_program_starts()
    {
        Directory.CreateDirectory(Loras);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Zqxwan.safetensors"), MadeUpVideoLora.Shape.Wan14B);
        var model = VideoFolders.ModelFor(Video, VideoModelKind.Ltx23, Checkpoint);
        var request = LtxAsked(loras: [new("Zqxwan.safetensors")]);
        Assert.Equal("The LoRA Zqxwan was made for a Wan 14B model, not for LTX-2.3.", VideoServer.LoraProblem(model, request));
        Assert.Equal("The LoRA gone isn’t in the video LoRA folder anymore.", VideoServer.LoraProblem(model, LtxAsked(loras: [new("gone.safetensors")])));
        await Task.CompletedTask;
    }

    // ---- The card, the estimate and a kept clip ----

    [Fact]
    public void Ltxs_memory_lines_are_the_ones_measured_in_the_app()
    {
        var memory = Ltx.Memory;
        // The card (step 3, another program on it): the pinned engine refused a block at a plan of 9 from a first frame
        // and with a LoRA, and made the clip at 9.5 and 10; the lines are plans of 10.5 and 11.5, each made twice in the app.
        Assert.Equal(22 * Gb, memory.WholeCardFree);
        Assert.Equal(13 * Gb + Gb / 2, memory.LeastCardFreeFor(LtxAsked()));
        Assert.Equal(14 * Gb + Gb / 2, memory.LeastCardFreeFor(LtxAsked(loras: [new("a.safetensors")])));
        Assert.Equal("10.5", memory.PlanFor(memory.LeastCardFree));
        Assert.Equal("11.5", memory.PlanFor(memory.LoraLeastCardFree, LtxAsked(loras: [new("a.safetensors")])));
        Assert.Equal("18.9", memory.PlanFor(21 * Gb + 940 * (1L << 20), LtxAsked(loras: [new("a.safetensors")])));
        Assert.Equal("-3", memory.PlanFor(22 * Gb));
        // Memory: the smaller of free RAM and what Windows can still commit, between 33.6 GB (full speed in the app, at
        // a plan of 10.5, twice) and 31.2 (1.4 times as long, twice); a LoRA about a gigabyte more.
        Assert.Equal(33 * Gb + Gb / 2, memory.RamNeedFor(LtxAsked()));
        Assert.Equal(34 * Gb + Gb / 2, memory.RamNeedFor(LtxAsked(loras: [new("a.safetensors")])));
        Assert.Equal(35 * Gb + Gb / 2, memory.RamNeedFor(LtxAsked(loras: [new("a.safetensors"), new("b.safetensors")])));
        Assert.Equal(37 * Gb, memory.FullSpeedRam);
        // A 16 GB card can make a clip (untried); the line for the screens is the coordinator's own.
        Assert.True(memory.CardCanMake(16_376L << 20));
        Assert.True(memory.CardCanMake(16_376L << 20, loras: true));
        Assert.False(memory.CardCanMake(12_276L << 20, loras: true));
    }

    private static VideoRequest LtxOf(int seconds, IReadOnlyList<VideoLora>? loras = null) =>
        VideoRequests.For(VideoModelKind.Ltx23, Sentence, VideoQuality.Quick, PictureShape.Wide, Seed, null, false, loras, "made-up.safetensors", seconds);

    /// <summary>M41 step 3: 6, 7 and 8 seconds in one go need more of the card and of the PC's memory; every other length needs what five seconds do.</summary>
    [Fact]
    public void Ltxs_longer_clips_have_lines_of_their_own_and_every_other_length_has_five_seconds()
    {
        var memory = Ltx.Memory;
        foreach (var seconds in new[] { 2, 3, 4, 5, 10, 12, 15 })
        {
            Assert.Equal((memory.LeastCardFree, memory.RamNeed), (memory.LeastCardFreeFor(LtxOf(seconds)), memory.RamNeedFor(LtxOf(seconds))));
            Assert.Null(memory.LengthThatFits(LtxOf(seconds), null, 0, 0));
        }
        // The pinned engine refused a block at plans of 10.5, 11.5 and 13 from a first frame and made the clip at 11,
        // 12 and 13.5; the lines are plans of 12, 13 and 14.5.
        foreach (var (seconds, card, plan) in new[] { (6, 15.0, "12.0"), (7, 16.0, "13.0"), (8, 17.5, "14.5") })
        {
            Assert.Equal((long)(card * Gb), memory.LeastCardFreeFor(LtxOf(seconds)));
            Assert.Equal(plan, memory.PlanFor(memory.LeastCardFreeFor(LtxOf(seconds)), LtxOf(seconds)));
            Assert.Equal((long)((card + 1) * Gb), memory.LeastCardFreeFor(LtxOf(seconds, [new("a.safetensors")])));
        }
        // Memory, the smaller of free RAM and free commit: 8 seconds slowed to 335 s with 34.6 GB free and, beside
        // another program, to 270 with 36.4, and took 196 and 233 with 37.2 and 37.3; 7 seconds 211 with 34.8; 6
        // seconds 188 and 189 with 33.5 and 34.2, which five seconds' line already holds.
        foreach (var (seconds, ram) in new[] { (6, 33.5), (7, 34.5), (8, 37.0) })
        {
            Assert.Equal((long)(ram * Gb), memory.RamNeedFor(LtxOf(seconds)));
            Assert.Equal((long)((ram + 1) * Gb), memory.RamNeedFor(LtxOf(seconds, [new("a.safetensors")])));
        }
        // The 14B's pieces are never longer than its five seconds.
        foreach (var length in VideoLengths.For(VideoModelKind.Wan22I2vA14B))
            Assert.Equal((Kind.Memory.LeastCardFree, Kind.Memory.RamNeed), (Kind.Memory.LeastCardFreeFor(OfKind(VideoModelKind.Wan22I2vA14B, length.Seconds)), Kind.Memory.RamNeedFor(OfKind(VideoModelKind.Wan22I2vA14B, length.Seconds))));
    }

    [Fact]
    public async Task A_longer_clip_is_refused_in_words_that_name_the_length_to_choose_instead()
    {
        var memory = Ltx.Memory;
        static CardMemory Card(double free, double ram = 60, double total = 24) => new((long)(total * Gb), (long)(free * Gb), FreeRamBytes: (long)(ram * Gb));

        // The card: the longest shorter length that fits, or none.
        Assert.Equal("LTX-2.3 needs about 17.5 GB of graphics memory for 8 seconds, and only about 16.2 GB would be free after DOG.ai made room." +
            VideoKindWords.OtherProgram + " Or choose 7 seconds, which fits as things are.", VideoKindWords.BeforeDraw(Ltx, LtxOf(8), Card(16.2)));
        Assert.EndsWith(" Or choose 6 seconds, which fits as things are.", VideoKindWords.BeforeDraw(Ltx, LtxOf(8), Card(15.2)));
        Assert.EndsWith(" Or choose 5 seconds, which fits as things are.", VideoKindWords.BeforeDraw(Ltx, LtxOf(7), Card(14)));
        Assert.EndsWith(VideoKindWords.OtherProgram, VideoKindWords.BeforeDraw(Ltx, LtxOf(8), Card(13)));
        Assert.Contains("of graphics memory for 8 seconds with a LoRA, and only", VideoKindWords.BeforeDraw(Ltx, LtxOf(8, [new("a.safetensors")]), Card(18)));
        // Enough: nothing is said. And at five seconds the words are what they were.
        Assert.Null(VideoKindWords.BeforeDraw(Ltx, LtxOf(8), Card(17.5)));
        Assert.DoesNotContain("seconds", VideoKindWords.BeforeDraw(Ltx, LtxOf(5), Card(13)));
        Assert.DoesNotContain("seconds", VideoKindWords.BeforeDraw(Ltx, LtxOf(15), Card(13)));

        // The PC's memory, in the same words; a length that fits the memory but not the card is not named.
        var ram = memory.RamNeedFor(LtxOf(8));
        Assert.StartsWith($"LTX-2.3 needs about {DogAI.Core.Models.Sizes.Gb(ram)} of free memory (RAM) for 8 seconds, and only ", VideoKindWords.TooLittleRam(Ltx, LtxOf(8), 22 * Gb, 20 * Gb));
        Assert.EndsWith(" is free. Close other programs, then try again.", VideoKindWords.TooLittleRam(Ltx, LtxOf(8), 22 * Gb, 20 * Gb));
        Assert.EndsWith(" Or choose 7 seconds, which fits as things are.", VideoKindWords.TooLittleRam(Ltx, LtxOf(8), 22 * Gb, (long)(35 * Gb)));
        Assert.EndsWith(" Or choose 6 seconds, which fits as things are.", VideoKindWords.TooLittleRam(Ltx, LtxOf(8), 22 * Gb, (long)(34 * Gb)));

        // A card that can never hold eight seconds holds five.
        Assert.Equal("LTX-2.3 needs about 17.5 GB of graphics memory free for 8 seconds. This PC’s graphics card has 16.0 GB in all, and Windows keeps about 1 GB of it. Choose 6 seconds instead, which fits this card.",
            VideoKindWords.CardTooSmall(Ltx, LtxOf(8), 16 * Gb));
        Assert.False(memory.CardCanMake(16 * Gb, LtxOf(8)));
        Assert.True(memory.CardCanMake(16 * Gb, LtxOf(6)) && memory.CardCanMake(16 * Gb, LtxOf(5)));

        // Draw itself says the same, before anything is moved.
        var model = LtxStandIn();
        var crowded = new Rig(chatLoaded: true);
        crowded.Card.Other = 24 * Gb - 16 * Gb;
        var e = await Assert.ThrowsAsync<VideoEngineException>(() => crowded.Engine.MakeAsync(model, LtxOf(8)));
        Assert.Contains(" for 8 seconds, and only about ", e.Message);
        Assert.Contains(" Or choose ", e.Message);
        Assert.Equal("", crowded.Order());
        Assert.True(crowded.Chat.IsLoaded);
        await crowded.Engine.MakeAsync(model, LtxOf(5));
        Assert.Single(crowded.Video.Made);
    }

    /// <summary>LTX-2.3's model with a checkpoint, its made copy and Gemma in place (the coordinator asks only that they are there and current).</summary>
    private VideoModel LtxStandIn()
    {
        WriteLtxCheckpoint(sound: false);
        var model = VideoFolders.ModelFor(Video, VideoModelKind.Ltx23, Checkpoint);
        Directory.CreateDirectory(Path.GetDirectoryName(model.TextEncoderPath)!);
        File.WriteAllText(model.TextEncoderPath, "x");
        Assert.Null(LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint).GetAwaiter().GetResult());
        Assert.Null(model.Problem());
        return model;
    }

    [Fact]
    public async Task An_ltx_clip_takes_the_whole_card_like_any_clip_and_is_refused_in_words_under_its_lines()
    {
        var model = LtxStandIn();
        var memory = Ltx.Memory;
        var rig = new Rig(chatLoaded: true);
        var made = await rig.Engine.MakeAsync(model, LtxAsked() with { Preview = true });
        Assert.Equal("rest make made", rig.Order());
        Assert.Equal(23 * Gb, rig.Video.Told[0]);
        Assert.False(rig.Video.Made[0].Request.Preview);
        Assert.Equal("-3", VideoMemory.EnginePlan(rig.Video.Told[0], rig.Video.Made[0].Request, rig.Video.ToldRam[0]));
        Assert.StartsWith("LTX-2.3 takes the whole card; the chat model", rig.Notes[^1]);
        Assert.DoesNotContain(rig.Notes, n => n.Contains("Zqxfjord", StringComparison.OrdinalIgnoreCase));

        // Under its card line, refused before anything moves.
        var crowded = new Rig(chatLoaded: true);
        crowded.Card.Other = 24 * Gb - memory.LeastCardFree + Gb;
        var e = await Assert.ThrowsAsync<VideoEngineException>(() => crowded.Engine.MakeAsync(model, LtxAsked()));
        Assert.StartsWith("LTX-2.3 needs about ", e.Message);
        Assert.Equal("", crowded.Order());
        Assert.True(crowded.Chat.IsLoaded);
        // Under its memory line, the same.
        var short_ = new Rig(chatLoaded: true, freeRam: memory.RamNeedFor(LtxAsked()) - 10 * Gb);
        e = await Assert.ThrowsAsync<VideoEngineException>(() => short_.Engine.MakeAsync(model, LtxAsked()));
        Assert.Equal(VideoKindWords.TooLittleRam(Ltx, LtxAsked(), null, memory.RamNeedFor(LtxAsked()) - Gb), e.Message);
        Assert.Empty(short_.Video.Made);
        // With part of the card in use the engine is told a plan.
        var planned = new Rig();
        planned.Card.Other = 24 * Gb - memory.LeastCardFree - Gb;
        await planned.Engine.MakeAsync(model, LtxAsked());
        Assert.NotEqual("-3", VideoMemory.EnginePlan(planned.Video.Told[0], planned.Video.Made[0].Request, planned.Video.ToldRam[0]));

        // A copy not made, or a checkpoint changed since: refused before anything moves, by no file name.
        File.Delete(LtxCheckpoints.StampPath(model.DiffusionPath));
        var uncopied = new Rig(chatLoaded: true);
        e = await Assert.ThrowsAsync<VideoEngineException>(() => uncopied.Engine.MakeAsync(model, LtxAsked()));
        Assert.Equal(LtxCheckpoints.NotCopied, e.Message);
        Assert.Equal("", uncopied.Order());
    }

    [Fact]
    public void Ltxs_estimate_reads_a_first_frame_only_when_it_has_one()
    {
        var t = Ltx.Times;
        var words = VideoEstimate.For(LtxAsked(), warm: true);
        Assert.Equal(t.Start + t.EachExpert + t.Decoding + t.Encoding, words.Total, 3);
        Assert.Equal(words.Total + t.FirstFrame, VideoEstimate.For(LtxAsked(Frame()), warm: true).Total, 3);
        // A first frame costs LTX-2.3 in every step, so the bar's drawing part carries it, not its start.
        Assert.Equal((words.Start, words.Drawing + t.FirstFrame), (VideoEstimate.For(LtxAsked(Frame()), warm: true).Start, VideoEstimate.For(LtxAsked(Frame()), warm: true).Drawing));
        Assert.Equal(words.Total + t.FromDisk, VideoEstimate.For(LtxAsked()).Total, 3);
        Assert.Equal(words.Total + t.EachLora, VideoEstimate.For(LtxAsked(loras: [new("a.safetensors")]), warm: true).Total, 3);
        Assert.Equal(VideoKinds.Gemma.Bytes + Ltx.CheckpointBytes, VideoEstimate.FilesBytes(LtxAsked()));
        Assert.False(VideoMemory.PreviewsFit(LtxAsked() with { Preview = true }));
        // The 14B's own, unchanged.
        var k = Kind.Times;
        Assert.Equal(k.Start + k.FirstFrame + 2 * k.EachExpert + k.Decoding + k.Encoding, VideoEstimate.For(Asked(), warm: true).Total, 3);
    }

    [Fact]
    public void A_kept_ltx_clip_names_its_checkpoint_and_makes_its_own_request_again()
    {
        var frame = Frame();
        var request = LtxAsked(frame, [new(@"motion\Zqxdrift.safetensors", 0.8)]);
        var result = new VideoResult(TestWebm.Make(960, 640, 121, 3), 960, 640, 121, 24, Seed);
        var clip = Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.ForCheckpoint(VideoModelKind.Ltx23, @"sub\Zqxfjord ltx.safetensors"), request, result);
        Assert.Empty(clip.Problems());
        Assert.Equal((VideoModelKind.Ltx23, Checkpoint, "", VideoKinds.GemmaFile, "", (string?)null, 0, 0.0, 121, 24),
            (clip.Kind, clip.Model, clip.Vae, clip.TextEncoder, clip.FastDecoder, clip.HighNoise, clip.HighNoiseSteps, clip.FlowShift, clip.Frames, clip.Fps));
        Assert.Equal(VideoFiles.ForCheckpoint(VideoModelKind.Ltx23, Checkpoint), clip.Files);
        Assert.Equal(SdApi.VideoBody(request, Seed).ToJsonString(), SdApi.VideoBody(clip.ToRequest(), clip.Seed).ToJsonString());
        Assert.Equal(VideoFolders.ModelFor(@"D:\m\video", VideoModelKind.Ltx23, Checkpoint), clip.ModelIn(@"D:\m\video"));
        Assert.Equal(121 / 24.0, clip.Seconds);
        // From words alone too.
        var words = Clip.Of(ClipOwners.Video, 0, VideoFiles.ForCheckpoint(VideoModelKind.Ltx23, Checkpoint), LtxAsked(), result);
        Assert.Empty(words.Problems());
        Assert.False(words.HasStartFrame);
        // What a row must not be.
        clip.FastDecoder = "taew2_2.safetensors";
        Assert.NotEmpty(clip.Problems());
        clip.FastDecoder = "";
        clip.FlowShift = 5;
        Assert.Contains("LTX-2.3 takes no flow shift.", clip.Problems());
    }

    [Fact]
    public async Task A_kept_ltx_clip_goes_to_the_database_and_back_as_it_was()
    {
        var paths = new Core.AppPaths(Path.Combine(_root, "data"));
        paths.EnsureCreated();
        var provider = new ServiceCollection().AddSingleton(paths).AddDogData().BuildServiceProvider();
        try
        {
        await provider.MigrateDogDatabaseAsync();
        var store = provider.GetRequiredService<IClipStore>();
        var request = LtxAsked(Frame(), [new("Zqxtide.safetensors", 0.6)]);
        var clip = Clip.Of(ClipOwners.Video, 0, VideoFiles.ForCheckpoint(VideoModelKind.Ltx23, Checkpoint), request, new VideoResult(TestWebm.Make(960, 640, 121, 3), 960, 640, 121, 24, Seed));
        var kept = await store.AddAsync(clip);
        var back = (await store.GetAsync(kept.Id))!;
        Assert.Equal((VideoModelKind.Ltx23, Checkpoint, VideoKinds.GemmaFile, "", "", 0.0, clip.Loras), (back.Kind, back.Model, back.TextEncoder, back.Vae, back.FastDecoder, back.FlowShift, back.Loras));
        Assert.Equal(SdApi.VideoBody(request, Seed).ToJsonString(), SdApi.VideoBody(back.ToRequest(), back.Seed).ToJsonString());
        await provider.GetRequiredService<DatabaseTidy>().SettledAsync();
        }
        finally
        {
            await provider.DisposeAsync();
            SqliteConnection.ClearAllPools();
        }
    }

    [Fact]
    public void The_chat_model_scan_never_lists_gemma_or_a_checkpoint_under_the_video_folder()
    {
        WriteLtxCheckpoint();
        VideoModelsTests.WriteGguf(Path.Combine(Video, VideoFolders.TextEncoders, VideoKinds.GemmaFile), ("general.architecture", "gemma3"), ("gemma3.embedding_length", 3840u));
        Assert.Empty(ModelLibrary.ScanAll([Path.Combine(_root, "models")]));
    }
}

/// <summary>A progress that reports on the caller's thread, so a test sees every report before the call returns.</summary>
internal sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
