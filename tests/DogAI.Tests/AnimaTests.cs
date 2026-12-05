using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Privacy;
using DogAI.Core.Text;
using DogAI.Data;
using DogAI.Engine.Images;
using DogAI.Hub;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>
/// Anima checkpoints (M35 step 2): Core, storage and engine. What a file is by its header (made-up headers shaped like
/// the real files M35 step 1 read), the card each variant starts from, the two shared files, the engine's start list and
/// request, the memory count, LoRAs by kind, two or more people written grouped, and a kept row. SDXL's and the five
/// kinds' own pins are in <see cref="PictureKindTests"/>, <see cref="PictureKindModelsTests"/> and VideoTests, untouched.
/// </summary>
public sealed class AnimaTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-anima-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ---- Made-up headers ----

    private static SafetensorsHeader Header(IEnumerable<(string Name, long[] Shape)> tensors, IReadOnlyDictionary<string, string>? metadata = null, string type = "BF16",
        IEnumerable<(string Name, string Type)>? otherTypes = null)
    {
        var header = new Dictionary<string, object>();
        if (metadata is not null) header["__metadata__"] = metadata;
        foreach (var (name, shape) in tensors) header[name] = new { dtype = type, shape, data_offsets = new[] { 0, 0 } };
        foreach (var (name, other) in otherTypes ?? []) header[name] = new { dtype = other, shape = new long[] { 4 }, data_offsets = new[] { 0, 0 } };
        var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(header));
        return SafetensorsHeader.Read(new MemoryStream([.. BitConverter.GetBytes((long)json.Length), .. json, 0, 0, 0, 0]));
    }

    /// <summary>An Anima diffusion model's tensors as its files name them: the adapter's token table, the embedder, and its blocks.</summary>
    private static List<(string, long[])> AnimaTensors(string prefix, int blocks = AnimaFiles.Blocks)
    {
        var tensors = new List<(string, long[])>
        {
            (prefix + "llm_adapter.embed.weight", [32128, 1024]),
            (prefix + "llm_adapter.blocks.0.cross_attn.k_proj.weight", [1024, 1024]),
            (prefix + "x_embedder.proj.1.weight", [2048, 68]),
        };
        for (var i = 0; i < blocks; i++) tensors.Add(($"{prefix}blocks.{i}.cross_attn.k_proj.weight", [2048, 1024]));
        return tensors;
    }

    private static (string, long[])[] SdxlCheckpoint =>
    [
        ("model.diffusion_model.input_blocks.0.0.weight", [320, 4, 3, 3]),
        ("conditioner.embedders.1.model.text_projection", [1280, 1280]),
        ("first_stage_model.decoder.conv_in.weight", [512, 4, 3, 3]),
    ];

    private static (string, long[])[] SdxlLora =>
    [
        ("lora_te2_text_model_encoder_layers_0_mlp_fc1.lora_down.weight", [16, 1280]),
        ("lora_unet_input_blocks_4_1_transformer_blocks_1_attn2_to_k.lora_down.weight", [16, 2048]),
        ("lora_unet_input_blocks_4_1_transformer_blocks_1_attn2_to_k.lora_up.weight", [640, 16]),
    ];

    /// <summary>kohya's key form, as the LoRA downloaded in step 1 has it.</summary>
    private static (string, long[])[] AnimaLoraKohya =>
    [
        ("lora_unet_blocks_0_cross_attn_k_proj.alpha", []),
        ("lora_unet_blocks_0_cross_attn_k_proj.lora_down.weight", [32, 1024]),
        ("lora_unet_blocks_0_cross_attn_k_proj.lora_up.weight", [2048, 32]),
        ("lora_unet_blocks_0_self_attn_q_proj.lora_down.weight", [32, 2048]),
        ("lora_unet_blocks_0_self_attn_q_proj.lora_up.weight", [2048, 32]),
    ];

    /// <summary>ComfyUI's key form, with no metadata at all.</summary>
    private static (string, long[])[] AnimaLoraComfy =>
    [
        ("diffusion_model.blocks.0.cross_attn.k_proj.lora_A.weight", [32, 1024]),
        ("diffusion_model.blocks.0.cross_attn.k_proj.lora_B.weight", [2048, 32]),
    ];

    private static (string, long[])[] TextEncoderTensors =>
        [("model.embed_tokens.weight", [151936, 1024]), ("model.layers.0.self_attn.q_proj.weight", [2048, 1024]), ("model.norm.weight", [1024])];

    private static (string, long[])[] QwenVaeTensors =>
        [("conv1.weight", [32, 32, 1, 1, 1]), ("conv2.weight", [16, 16, 1, 1, 1]), ("decoder.conv1.weight", [384, 16, 3, 3, 3]), ("encoder.conv1.weight", [96, 3, 3, 3, 3])];

    private static ImageFileVerdict Verdict(IEnumerable<(string, long[])> tensors, string name, IReadOnlyDictionary<string, string>? metadata = null) =>
        ImageFileRecognizer.Classify(Header(tensors, metadata), name);

    private static readonly ImageFileVerdict AnimaCheckpoint = Verdict(AnimaTensors("net."), "anima-base-v1.0.safetensors");
    private static readonly ImageFileVerdict IllustriousCheckpoint = Verdict(SdxlCheckpoint, "illustrious_x.safetensors");

    // ---- Recognition ----

    [Theory]
    [InlineData("net.", "anima-base-v1.0.safetensors", AnimaVariant.Base)]
    [InlineData("model.diffusion_model.", "anima-aesthetic-v1.1.safetensors", AnimaVariant.Aesthetic)]
    [InlineData("model.diffusion_model.", "anima-turbo-v1.2.safetensors", AnimaVariant.Turbo)]
    [InlineData("", "someMix_v3.safetensors", AnimaVariant.Base)]
    [InlineData("net.", "AestheticTurboMix.safetensors", AnimaVariant.Turbo)]
    [InlineData("net.", "disturbopunk.safetensors", AnimaVariant.Base)] // whole words only: "turbo" inside a word is no variant
    public void An_anima_checkpoint_is_told_by_its_adapter_under_every_prefix_and_its_variant_by_its_name(string prefix, string name, AnimaVariant variant)
    {
        var verdict = Verdict(AnimaTensors(prefix), name);
        Assert.Equal(ImageFileKind.Checkpoint, verdict.Kind);
        Assert.Equal(ImageFamily.Anima, verdict.Family);
        Assert.Equal(variant, verdict.Anima);
        Assert.False(verdict.VPrediction);
        Assert.True(LoraKinds.IsAnima(verdict));
        Assert.Equal(new AnimaSign(prefix, 28, false), AnimaFiles.Read(Header(AnimaTensors(prefix))));
    }

    [Fact]
    public void Metadata_and_names_never_make_or_unmake_an_anima_checkpoint()
    {
        // The owner's checkpoint carries a whole ComfyUI workflow and a prompt in its metadata: none of it is read.
        var loud = new Dictionary<string, string>
        {
            ["workflow"] = "{\"nodes\":[]}", ["prompt"] = "zqxmarker", ["modelspec.title"] = "Illustrious XL turbo", ["modelspec.prediction_type"] = "v",
        };
        var verdict = Verdict(AnimaTensors("model.diffusion_model."), "illustrious_pony_noobai.safetensors", loud);
        Assert.Equal((ImageFileKind.Checkpoint, ImageFamily.Anima, AnimaVariant.Base, false), (verdict.Kind, verdict.Family!.Value, verdict.Anima!.Value, verdict.VPrediction));
        Assert.DoesNotContain("zqxmarker", verdict.Note);

        // And an SDXL checkpoint named after Anima stays what its tensors say.
        var sdxl = Verdict(SdxlCheckpoint, "anima-turbo.safetensors");
        Assert.Equal((ImageFileKind.Checkpoint, ImageFamily.Sdxl), (sdxl.Kind, sdxl.Family!.Value));
        Assert.Null(sdxl.Anima);
        Assert.Null(ImageFileRecognizer.GuessFamily(["anima", "Anima Base", "anima_turbo"]));
    }

    [Fact]
    public void Files_with_the_sign_that_were_never_drawn_with_are_listed_with_their_reason()
    {
        // The 2.9B variant: 40 blocks.
        var larger = Verdict(AnimaTensors("net.", AnimaFiles.LargerBlocks), "anima-large.safetensors");
        Assert.Equal(ImageFileKind.Unusable, larger.Kind);
        Assert.Contains("The larger Anima model (2.9B)", larger.Note);
        Assert.Contains("DOG.ai hasn’t drawn with this kind yet", larger.Note);

        // A repack: extra keys, or tensors of a type the full file never has.
        foreach (var extra in new[] { "net.blocks.0.cross_attn.k_proj.comfy_quant", "net.blocks.0.cross_attn.k_proj.weight_scale" })
        {
            var repack = Verdict(AnimaTensors("net.").Append((extra, [1])), "anima-int8.safetensors");
            Assert.Equal(ImageFileKind.Unusable, repack.Kind);
            Assert.Contains("A repacked Anima checkpoint", repack.Note);
        }
        foreach (var type in new[] { "I8", "F8_E4M3", "U8" })
        {
            var typed = ImageFileRecognizer.Classify(Header(AnimaTensors("model.diffusion_model."), otherTypes: [("model.diffusion_model.blocks.0.q", type)]), "anima-fp8.safetensors");
            Assert.Equal(ImageFileKind.Unusable, typed.Kind);
            Assert.Contains("A repacked Anima checkpoint", typed.Note);
        }
        foreach (var type in new[] { "BF16", "F16", "F32" })
            Assert.Equal(ImageFileKind.Checkpoint, ImageFileRecognizer.Classify(Header(AnimaTensors("net."), type: type), "a.safetensors").Kind);

        // Some other number of blocks: said, not guessed.
        Assert.Contains("of a size DOG.ai doesn’t know", Verdict(AnimaTensors("net.", 12), "a.safetensors").Note);
    }

    [Fact]
    public void Plain_cosmos_predict2_and_a_wrong_token_table_are_not_anima()
    {
        // NVIDIA's own model has the same embedder and no adapter at all: the embedder tells nothing.
        var cosmos = new List<(string, long[])> { ("net.x_embedder.proj.1.weight", [2048, 68]), ("net.blocks.0.cross_attn.k_proj.weight", [2048, 1024]) };
        Assert.Null(AnimaFiles.Read(Header(cosmos)));
        Assert.Equal(ImageFileKind.Unusable, Verdict(cosmos, "cosmos.safetensors").Kind);
        Assert.Null(Verdict(cosmos, "cosmos.safetensors").Family);

        var other = AnimaTensors("net.");
        other[0] = ("net.llm_adapter.embed.weight", [32128, 768]);
        Assert.Null(AnimaFiles.Read(Header(other)));
        // The sign under a prefix no file comes with is not taken either.
        Assert.Null(AnimaFiles.Read(Header([("unet.llm_adapter.embed.weight", [32128, 1024])])));
    }

    [Fact]
    public void An_anima_lora_is_told_by_its_tensors_in_both_key_forms_and_an_sdxl_lora_stays_one()
    {
        // kohya's form, here with the metadata the downloaded one has.
        var meta = new Dictionary<string, string>
        {
            ["ss_base_model_version"] = "anima", ["modelspec.architecture"] = "anima-preview/lora",
            ["ss_tag_frequency"] = "{\"set\":{\"possum style\":20,\"1girl\":20,\"forest\":7}}", ["ss_dataset_dirs"] = "{\"set\":{\"img_count\":20}}",
        };
        var kohya = Verdict(AnimaLoraKohya, "style.safetensors", meta);
        Assert.Equal((ImageFileKind.Lora, ImageFamily.Anima), (kohya.Kind, kohya.Family!.Value));
        Assert.Equal(ImageFamily.Anima, kohya.Lora!.MadeFor);
        Assert.False(kohya.Lora.LyCoris);
        Assert.Equal(["possum style"], kohya.Lora.Triggers);       // training tags feed the chips as an SDXL LoRA's do
        Assert.Equal(["1girl", "forest"], kohya.Lora.CommonTags);

        // ComfyUI's form: no metadata at all, so no words; told by its names and widths alone.
        var comfy = Verdict(AnimaLoraComfy, "illustrious_style.safetensors");
        Assert.Equal((ImageFileKind.Lora, ImageFamily.Anima), (comfy.Kind, comfy.Lora!.MadeFor!.Value));
        Assert.Empty(comfy.Lora.Triggers);

        // A turbo LoRA that only changes the adapter is one too.
        Assert.True(AnimaFiles.IsLora(Header([("diffusion_model.llm_adapter.blocks.0.cross_attn.k_proj.lora_A.weight", [32, 1024]), ("diffusion_model.llm_adapter.blocks.0.cross_attn.k_proj.lora_B.weight", [1024, 32])])));

        // Not Anima: the same module at other widths, the adapter's own 1,024 → 1,024 pair is covered by its name, and SDXL's names.
        Assert.False(AnimaFiles.IsLora(Header([("diffusion_model.blocks.0.cross_attn.k_proj.lora_A.weight", [32, 4096]), ("diffusion_model.blocks.0.cross_attn.k_proj.lora_B.weight", [5120, 32])])));
        Assert.False(AnimaFiles.IsLora(Header([("diffusion_model.blocks.0.cross_attn.k_proj.lora_A.weight", [32, 1024]), ("diffusion_model.blocks.0.cross_attn.k_proj.lora_B.weight", [1024, 32])])));
        Assert.False(AnimaFiles.IsLora(Header(SdxlLora)));
        var sdxl = Verdict(SdxlLora, "anima_style.safetensors");
        Assert.Equal(ImageFileKind.Lora, sdxl.Kind);
        Assert.Null(sdxl.Lora!.MadeFor);                          // a name never makes a LoRA an Anima one
        Assert.False(LoraKinds.IsAnima(sdxl.Lora));
        Assert.Equal(ImageFamily.Illustrious, Verdict(SdxlLora, "illustrious_style.safetensors").Lora!.MadeFor);

        // A LoHa or LoKr for Anima was never drawn with.
        var lyco = Verdict([("diffusion_model.llm_adapter.blocks.0.q.hada_w1_a", [8, 8]), ("lora_unet_blocks_0_cross_attn_k_proj.hada_w1_a", [8, 8])], "x.safetensors");
        Assert.Equal(ImageFileKind.Unusable, lyco.Kind);
        Assert.Contains("An Anima LyCORIS", lyco.Note);
    }

    [Fact]
    public void A_shared_file_dropped_among_the_checkpoints_says_what_it_is_and_where_it_belongs()
    {
        var encoder = Verdict(TextEncoderTensors, "qwen_3_06b_base.safetensors");
        Assert.Equal(ImageFileKind.Unusable, encoder.Kind);
        Assert.StartsWith("Anima’s text encoder (Qwen3 0.6B), not a checkpoint.", encoder.Note);
        Assert.Contains("anima folder", encoder.Note);
        Assert.True(AnimaFiles.IsTextEncoder(Header(TextEncoderTensors)));
        Assert.False(AnimaFiles.IsTextEncoder(Header([("model.embed_tokens.weight", [151936, 2560])])));
        Assert.False(AnimaFiles.IsTextEncoder(Header(TextEncoderTensors.Append(("lm_head.weight", [151936, 1024])))));

        var vae = Verdict(QwenVaeTensors, "qwen_image_vae.safetensors");
        Assert.Equal(ImageFileKind.Unusable, vae.Kind);
        Assert.Contains("or as Anima’s VAE in the anima folder", vae.Note);
    }

    [Fact]
    public void Until_step_3_anima_files_are_recognised_and_offered_nowhere()
    {
        // M35 step 3 turns this on (its first change), once the pickers and the screens that draw are wired for Anima.
        Assert.False(AnimaFiles.OnScreens, "M35 step 3 turns AnimaFiles.OnScreens on: then change this test to pin the notes \"Anima checkpoint, Turbo\" and \"Anima LoRA\".");
        var lora = Verdict(AnimaLoraComfy, "x.safetensors");
        Assert.True(AnimaFiles.HeldBack(AnimaCheckpoint));
        Assert.True(AnimaFiles.HeldBack(lora));
        Assert.False(AnimaFiles.HeldBack(IllustriousCheckpoint));
        Assert.False(AnimaFiles.HeldBack(Verdict(SdxlLora, "x.safetensors")));
        Assert.Equal("An Anima checkpoint. DOG.ai can’t draw with Anima checkpoints yet.", AnimaCheckpoint.Note);
        Assert.Equal("An Anima LoRA. DOG.ai can’t draw with Anima LoRAs yet.", lora.Note);
        // The notes are plain words: no control is named, so nothing is set apart.
        Assert.Equal(AnimaCheckpoint.Note, ScreenNames.Plain(AnimaCheckpoint.Note));

        // Every picker lists the usable files: a held-back one is not among them, in its right folder or not.
        static ImageFile File(string folder, ImageFileVerdict v) => new(folder, "f.safetensors", @"D:\m\image\" + folder + @"\f.safetensors", 1, v, null);
        Assert.False(File(ImageFolders.Checkpoints, AnimaCheckpoint).Usable);
        Assert.False(File(ImageFolders.Loras, lora).Usable);
        Assert.True(File(ImageFolders.Checkpoints, IllustriousCheckpoint).Usable);
        Assert.True(File(ImageFolders.Loras, Verdict(SdxlLora, "x.safetensors")).Usable);

        // A checkpoint's card never offers Anima as a family to pick: the header says what a file is.
        foreach (var family in new[] { ImageFamily.Sdxl, ImageFamily.Illustrious, ImageFamily.NoobAI, ImageFamily.Pony })
            Assert.Equal([ImageFamily.Sdxl, ImageFamily.Illustrious, ImageFamily.NoobAI, ImageFamily.Pony], FamilyNames.Offered(family));
        Assert.Equal([ImageFamily.Anima], FamilyNames.Offered(ImageFamily.Anima));
        var card = System.IO.File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.UI", "Components", "Models", "CheckpointCard.razor"));
        Assert.Contains("FamilyNames.Offered(Draft.Family)", card);
        Assert.DoesNotContain("Enum.GetValues<ImageFamily>()", card);
    }

    // ---- The card ----

    [Fact]
    public void Each_variant_starts_from_the_card_the_trial_counted_with()
    {
        var @base = CheckpointSettings.ForAnima(AnimaVariant.Base);
        Assert.Equal(new CheckpointSettings(ImageFamily.Anima, PromptStyle.Tags, "masterpiece, best quality, score_7", "",
            "worst quality, low quality, score_1, score_2, score_3, artist name, blurry, jpeg artifacts, chromatic aberration",
            "euler", null, 30, 4.5, null, ImagePrediction.Auto), @base);
        Assert.Equal(@base with { Steps = 10, Guidance = 1 }, CheckpointSettings.ForAnima(AnimaVariant.Turbo));
        Assert.Equal(@base with { QualityBefore = "masterpiece, best quality", Negative = "worst quality, low quality, artist name, blurry, jpeg artifacts, chromatic aberration" },
            CheckpointSettings.ForAnima(AnimaVariant.Aesthetic));
        Assert.Equal(@base, CheckpointSettings.ForFamily(ImageFamily.Anima));
        Assert.Empty(@base.Problems());

        Assert.Equal(new RatingWords("safe", "sensitive", "nsfw", "explicit"), @base.RatingsOrDefault());
        Assert.Equal("Anima", FamilyNames.Title(ImageFamily.Anima));
        // New values went last: a card or a kept row saved by name before M35 reads as it did.
        Assert.Equal(ImageFamily.Anima, Enum.GetValues<ImageFamily>()[^1]);
        Assert.Equal(PictureModelKind.Anima, Enum.GetValues<PictureModelKind>()[^1]);
        Assert.Null(PictureKinds.Of(PictureModelKind.Anima)); // no entry: every "is a kind chosen?" question still answers no
        Assert.DoesNotContain(SamplerNames.Samplers, s => s.Id == "er_sde"); // not added: every step count is another picture
    }

    [Fact]
    public void The_files_header_decides_the_kind_of_card_never_the_card_itself()
    {
        var catalog = new ImageModelCatalog();
        Assert.Equal(CheckpointSettings.ForAnima(AnimaVariant.Base), catalog.CheckpointFor("a.safetensors", AnimaCheckpoint));
        Assert.Equal(CheckpointSettings.ForAnima(AnimaVariant.Turbo), catalog.CheckpointFor("t.safetensors", Verdict(AnimaTensors("net."), "x-turbo.safetensors")));
        Assert.Equal(CheckpointSettings.ForFamily(ImageFamily.Illustrious), catalog.CheckpointFor("i.safetensors", IllustriousCheckpoint));
    }

    [Fact]
    public async Task A_card_saved_for_the_other_kind_of_file_is_not_used()
    {
        var catalog = new ImageModelCatalog();
        var own = CheckpointSettings.ForAnima(AnimaVariant.Base) with { Steps = 24, QualityBefore = "my words" };
        await catalog.SaveCheckpointAsync("a.safetensors", own);
        Assert.Equal(own, catalog.CheckpointFor("a.safetensors", AnimaCheckpoint));
        // The file was replaced by an SDXL one under the same name: Anima's words and numbers are not drawn with.
        Assert.Equal(CheckpointSettings.ForFamily(ImageFamily.Illustrious), catalog.CheckpointFor("a.safetensors", IllustriousCheckpoint));

        // And a card whose family was set to Anima by hand does not turn an SDXL file into one, nor the other way round.
        await catalog.SaveCheckpointAsync("i.safetensors", CheckpointSettings.ForFamily(ImageFamily.Illustrious) with { Family = ImageFamily.Anima });
        Assert.Equal(ImageFamily.Illustrious, catalog.CheckpointFor("i.safetensors", IllustriousCheckpoint).Family);
        await catalog.SaveCheckpointAsync("b.safetensors", CheckpointSettings.ForFamily(ImageFamily.Pony));
        Assert.Equal(CheckpointSettings.ForAnima(AnimaVariant.Base), catalog.CheckpointFor("b.safetensors", AnimaCheckpoint));
    }

    [Fact]
    public void A_card_at_guidance_1_cannot_hold_a_rating_by_its_negative_words()
    {
        Assert.True(PictureRatings.HoldsByNegative(CheckpointSettings.ForAnima(AnimaVariant.Base)));
        Assert.False(PictureRatings.HoldsByNegative(CheckpointSettings.ForAnima(AnimaVariant.Turbo)));
        // Any card set up for a turbo LoRA too, and an SDXL card as always.
        Assert.False(PictureRatings.HoldsByNegative(CheckpointSettings.ForAnima(AnimaVariant.Base) with { Guidance = 1, Steps = 10 }));
        Assert.True(PictureRatings.HoldsByNegative(CheckpointSettings.ForFamily(ImageFamily.Illustrious)));

        var (words, negative) = PictureRatings.Apply(CheckpointSettings.ForAnima(AnimaVariant.Turbo), PictureRating.General);
        Assert.Equal("safe", words);
        Assert.EndsWith("chromatic aberration, sensitive, nsfw, explicit", negative);
        Assert.Equal(("nsfw", CheckpointSettings.AnimaNegative + ", explicit"), PictureRatings.Apply(CheckpointSettings.ForAnima(AnimaVariant.Base), PictureRating.Questionable));
    }

    [Fact]
    public void Draft_on_a_ten_step_card_is_standard_and_previews_it_on_a_thirty_step_one()
    {
        var turbo = ImagePrompt.Compose(CheckpointSettings.ForAnima(AnimaVariant.Turbo), "1girl, solo", seed: 5, rating: PictureRating.General);
        Assert.Equal(SdApi.Body(turbo.At(PictureQuality.Standard, PictureShape.Tall, PictureSize.Normal), 5).ToJsonString(),
            SdApi.Body(turbo.At(PictureQuality.Draft, PictureShape.Tall, PictureSize.Normal), 5).ToJsonString());
        var @base = ImagePrompt.Compose(CheckpointSettings.ForAnima(AnimaVariant.Base), "1girl, solo", seed: 5);
        Assert.Equal(21, @base.At(PictureQuality.Draft, PictureShape.Tall, PictureSize.Normal).Steps); // the trial: 21 to 40 steps show the same picture
    }

    // ---- The engine: start list, request, checks ----

    private const string Root = @"D:\m\image";

    [Fact]
    public void An_anima_model_is_three_files_and_its_start_list_is_pinned()
    {
        var model = AnimaFiles.ModelFor(Root, "sub/anima-turbo.safetensors");
        Assert.Equal(new ImageModel(@"D:\m\image\checkpoints\sub\anima-turbo.safetensors", @"D:\m\image\loras", @"D:\m\image\anima\qwen_image_vae.safetensors",
            ImagePrediction.Auto, @"D:\m\image\upscalers", PictureModelKind.Anima, @"D:\m\image\anima\qwen_3_06b_base.safetensors"), model);
        // The one builder by header: the card's VAE and prediction are SDXL's and mean nothing to an Anima file.
        var sdxlish = CheckpointSettings.ForFamily(ImageFamily.Illustrious, vPrediction: true) with { Vae = "v.safetensors" };
        Assert.Equal(model, ImageFolders.ModelFor(Root, "sub/anima-turbo.safetensors", AnimaCheckpoint, sdxlish));
        Assert.Equal(ImageFolders.ModelFor(Root, "i.safetensors", sdxlish), ImageFolders.ModelFor(Root, "i.safetensors", IllustriousCheckpoint, sdxlish));
        Assert.Equal(PictureModelKind.Sdxl, ImageFolders.ModelFor(Root, "i.safetensors", IllustriousCheckpoint, CheckpointSettings.ForAnima(AnimaVariant.Base)).Kind);

        Assert.Equal(
        [
            "--listen-ip", "127.0.0.1", "--listen-port", "41234",
            "--serve-html-path", @"D:\e\dogai-blank.html",
            "--completed-ttl-seconds", "60",
            "--disable-image-metadata",
            "--diffusion-model", @"D:\m\image\checkpoints\sub\anima-turbo.safetensors",
            "--llm", @"D:\m\image\anima\qwen_3_06b_base.safetensors",
            "--vae", @"D:\m\image\anima\qwen_image_vae.safetensors",
            "--lora-model-dir", @"D:\m\image\loras",
            "--hires-upscalers-dir", @"D:\m\image\upscalers",
        ], ImageServer.Arguments(model, 41234, @"D:\e\dogai-blank.html"));

        // No memory plan, whatever it is told; and without the upscalers folder (a refused file in it) that switch alone goes.
        var planned = ImageServer.Arguments(model with { UpscalerFolder = null }, 1, "b.html", plan: 12.4);
        Assert.DoesNotContain("--max-vram", planned);
        Assert.DoesNotContain("--hires-upscalers-dir", planned);
        Assert.DoesNotContain("-m", planned);
        Assert.DoesNotContain("--prediction", planned);
        Assert.DoesNotContain("--offload-to-cpu", planned);
    }

    [Fact]
    public void An_anima_request_is_the_body_an_sdxl_request_is_with_nothing_of_its_own()
    {
        // Composed from Base's card as the trial's counted pictures were: no flow shift, no scheduler, no clip skip.
        var card = CheckpointSettings.ForAnima(AnimaVariant.Base);
        var request = ImagePrompt.Compose(card, "1girl, solo, elf", [("style/ink.safetensors", new LoraSettings("ink style", 0.8))], seed: 2001, rating: PictureRating.General)
            .At(PictureQuality.Standard, PictureShape.Wide, PictureSize.Normal).ForKeeping();
        Assert.Equal(
            "{\"prompt\":\"masterpiece, best quality, score_7, safe, ink style, 1girl, solo, elf\"," +
            "\"negative_prompt\":\"worst quality, low quality, score_1, score_2, score_3, artist name, blurry, jpeg artifacts, chromatic aberration, sensitive, nsfw, explicit\"," +
            "\"width\":1216,\"height\":832,\"seed\":2001,\"batch_count\":1," +
            "\"sample_params\":{\"sample_method\":\"euler\",\"sample_steps\":30,\"guidance\":{\"txt_cfg\":4.5}}," +
            "\"output_format\":\"webp\",\"embed_image_metadata\":false,\"lora\":[{\"path\":\"style/ink.safetensors\",\"multiplier\":0.8}]," +
            "\"preview\":\"none\",\"preview_interval\":3,\"output_compression\":90}",
            SdApi.Body(request, 2001).ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));

        // Fine is SDXL's hires fix on the same request, in the same words.
        var fine = SdApi.Body(ImagePrompt.Compose(card, "x", seed: 1).At(PictureQuality.Fine, PictureShape.Tall, PictureSize.Normal), 1);
        Assert.Equal("{\"enabled\":true,\"scale\":1.5,\"steps\":15,\"denoising_strength\":0.3,\"upscaler\":\"Lanczos\"}", fine["hires"]!.ToJsonString());
        Assert.Null(fine["sample_params"]!["flow_shift"]);
        Assert.Null(fine["sample_params"]!["scheduler"]);
        Assert.Null(fine["clip_skip"]);
    }

    private string Write(string relative, IEnumerable<(string, long[])> tensors)
    {
        var path = Path.Combine(_root, "image", relative.Replace('/', Path.DirectorySeparatorChar));
        VideoModelsTests.WriteSafetensors(path, tensors);
        return path;
    }

    [Fact]
    public async Task The_engine_is_never_started_the_wrong_way_for_a_file_or_without_the_shared_files()
    {
        var image = Path.Combine(_root, "image");
        Write("checkpoints/anima.safetensors", AnimaTensors("net."));
        Write("checkpoints/sdxl.safetensors", SdxlCheckpoint);
        Directory.CreateDirectory(Path.Combine(image, "loras"));
        var paths = new AppPaths(_root);
        using var http = new DogAI.Engine.LoopbackHttp();
        using var server = new ImageServer(http, new SdServerLocator(paths), paths);

        // An Anima file asked for as an SDXL checkpoint (a kept SDXL row whose file was replaced), and the other way round.
        var asSdxl = await Assert.ThrowsAsync<ImageEngineException>(() => server.LoadAsync(ImageFolders.ModelFor(image, "anima.safetensors", null, ImagePrediction.Auto)));
        Assert.Equal("This file is an Anima checkpoint, not an SDXL one. Pick the checkpoint again.", asSdxl.Message);
        var asAnima = await Assert.ThrowsAsync<ImageEngineException>(() => server.LoadAsync(AnimaFiles.ModelFor(image, "sdxl.safetensors")));
        Assert.Equal("DOG.ai couldn’t read this file as an Anima checkpoint. Pick the checkpoint again.", asAnima.Message);

        // The shared files are named when they are missing, one at a time, before any program is started.
        var none = await Assert.ThrowsAsync<ImageEngineException>(() => server.LoadAsync(AnimaFiles.ModelFor(image, "anima.safetensors")));
        Assert.Equal("Anima checkpoints need two shared files, and the text encoder (qwen_3_06b_base.safetensors) isn’t on this PC yet.", none.Message);
        Write("anima/qwen_3_06b_base.safetensors", TextEncoderTensors);
        var half = await Assert.ThrowsAsync<ImageEngineException>(() => server.LoadAsync(AnimaFiles.ModelFor(image, "anima.safetensors")));
        Assert.Equal("Anima checkpoints need two shared files, and the VAE (qwen_image_vae.safetensors) isn’t on this PC yet.", half.Message);
        Write("anima/qwen_image_vae.safetensors", QwenVaeTensors);
        // With all three here the checks pass: what stops it now is only that this test has no picture engine
        // (with the smoke tests' variable set there is one, and it must not be started on made-up files).
        if (Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable) is { Length: > 0 }) return;
        var engine = await Assert.ThrowsAsync<ImageEngineException>(() => server.LoadAsync(AnimaFiles.ModelFor(image, "anima.safetensors")));
        Assert.Equal(SdServerLocator.MissingMessage, engine.Message);
        Assert.False(server.IsRunning);
    }

    [Fact]
    public void A_lora_of_the_other_kind_never_reaches_the_engine_and_its_path_is_never_said()
    {
        var image = Path.Combine(_root, "image");
        Write("loras/own/Anima Style.safetensors", AnimaLoraComfy);
        Write("loras/ink.safetensors", SdxlLora);
        var anima = AnimaFiles.ModelFor(image, "a.safetensors");
        var sdxl = ImageFolders.ModelFor(image, "s.safetensors", null, ImagePrediction.Auto);

        Assert.Null(ImageServer.LoraKindProblem(anima, [new LoraUse("own/Anima Style.safetensors")]));
        Assert.Null(ImageServer.LoraKindProblem(sdxl, [new LoraUse("ink.safetensors", 0.7)]));
        Assert.Null(ImageServer.LoraKindProblem(sdxl, null));
        Assert.Null(ImageServer.LoraKindProblem(anima, [new LoraUse("gone.safetensors")])); // LoraProblem names a missing file

        var onAnima = ImageServer.LoraKindProblem(anima, [new LoraUse("own/Anima Style.safetensors"), new LoraUse("ink.safetensors")]);
        Assert.Equal("The LoRA \"ink\" wasn’t made for Anima checkpoints, so it can’t be drawn with this checkpoint.", onAnima);
        var onSdxl = ImageServer.LoraKindProblem(sdxl, [new LoraUse("own/Anima Style.safetensors")]);
        Assert.Equal("The LoRA \"Anima Style\" was made for Anima checkpoints, so it can’t be drawn with this checkpoint.", onSdxl);
        Assert.DoesNotContain(_root, onAnima + onSdxl);
        Assert.DoesNotContain("\\", onAnima + onSdxl);

        // The second net: the engine's own message for it (M35 step 1, as it came back in the job) is never passed on or logged.
        const string engines = @"line 42, column 15: LoRA 'D:\models\image\loras\own\Secret Name.safetensors' has no matching model weights";
        var job = SdApi.ParseJob(JsonNode.Parse("{\"status\":\"failed\",\"error\":{\"code\":\"generation_failed\",\"message\":" + JsonSerializer.Serialize(engines) + "}}")!.AsObject());
        Assert.Equal("A LoRA in use wasn’t made for this kind of checkpoint.", job.Error);
        Assert.Equal("boom", SdApi.JobError("boom"));
        Assert.Null(SdApi.JobError(null));
        var filter = new PictureLogFilter();
        Assert.False(filter.Allows("[E] " + engines));
        Assert.False(filter.Allows("[ERROR] stable-diffusion.cpp:1 - " + engines));
        Assert.True(filter.Allows("[INFO] 840 / 840 LoRA tensors have been applied"));
    }

    // ---- LoRAs by kind ----

    [Fact]
    public void A_lora_goes_only_with_its_own_kind_of_checkpoint_and_no_mark_invites_trying_the_other()
    {
        var animaLora = Verdict(AnimaLoraKohya, "a.safetensors").Lora;
        var sdxlLora = Verdict(SdxlLora, "illustrious_s.safetensors").Lora;
        var plain = Verdict(SdxlLora, "s.safetensors").Lora;
        var pony = Verdict(SdxlCheckpoint, "ponyDiffusion.safetensors");

        Assert.True(LoraKinds.Fits(animaLora, AnimaCheckpoint));
        Assert.False(LoraKinds.Fits(animaLora, IllustriousCheckpoint));
        Assert.False(LoraKinds.Fits(animaLora, pony));
        Assert.False(LoraKinds.Fits(sdxlLora, AnimaCheckpoint));
        Assert.False(LoraKinds.Fits(plain, AnimaCheckpoint));
        Assert.False(LoraKinds.Fits(null, AnimaCheckpoint));          // a file with no facts is never taken for an Anima LoRA
        Assert.True(LoraKinds.Fits(sdxlLora, IllustriousCheckpoint));
        Assert.True(LoraKinds.Fits(sdxlLora, pony));                   // SDXL's own families are a mark, not a rule
        Assert.True(LoraKinds.Fits(plain, pony));
        Assert.True(LoraKinds.Fits(null, IllustriousCheckpoint));
        foreach (var kind in Enum.GetValues<PictureModelKind>())
        {
            Assert.Equal(kind == PictureModelKind.Anima, LoraKinds.Fits(animaLora, kind));
            Assert.Equal(kind != PictureModelKind.Anima, LoraKinds.Fits(sdxlLora, kind));
        }

        var facts = new Dictionary<string, LoraFacts?> { ["a"] = animaLora, ["s"] = sdxlLora, ["p"] = plain, ["gone"] = null };
        var (kept, left) = LoraKinds.Fitting(["s", "a", "p", "gone"], l => facts[l], AnimaCheckpoint);
        Assert.Equal(["a"], kept);
        Assert.Equal(3, left);
        (kept, left) = LoraKinds.Fitting(["s", "a", "p", "gone"], l => facts[l], IllustriousCheckpoint);
        Assert.Equal(["s", "p", "gone"], kept);
        Assert.Equal(1, left);

        Assert.Equal("", LoraKinds.LeftOutLine(0, null, null));
        Assert.Equal("Ink was made for SDXL checkpoints, so it isn’t used with this one.", LoraKinds.LeftOutLine(1, "Ink", sdxlLora));
        Assert.Equal("Mara’s look was made for Anima checkpoints, so it isn’t used with this one.", LoraKinds.LeftOutLine(1, "Mara’s look", animaLora));
        Assert.Equal("3 LoRAs were made for the other kind of checkpoint, so they aren’t used with this one.", LoraKinds.LeftOutLine(3, null, null));

        // "Made for Pony … Nothing stops you trying it" is for SDXL's own families only.
        Assert.Null(LoraFamilyMark.For(animaLora, ImageFamily.Illustrious));
        Assert.Null(LoraFamilyMark.For(sdxlLora, ImageFamily.Anima));
        Assert.Null(LoraFamilyMark.For(animaLora, ImageFamily.Anima));
        Assert.NotNull(LoraFamilyMark.For(sdxlLora, ImageFamily.Pony));
    }

    // ---- Memory ----

    [Fact]
    public async Task The_memory_count_takes_the_three_files_together_and_an_sdxl_checkpoints_is_as_it_was()
    {
        const long gb = 1L << 30;
        long turbo = 4_182_230_656, encoder = AnimaFiles.TextEncoder.Bytes, vae = AnimaFiles.Vae.Bytes;
        Assert.Equal(1_192_135_096 + 253_806_246, AnimaFiles.SharedBytes);
        Assert.Equal(turbo + encoder + vae, AnimaFiles.ModelBytes(turbo, encoder, vae));
        Assert.Equal(turbo + encoder + vae, AnimaFiles.ModelBytes(turbo, 0, 0)); // shared files not measured: their pinned sizes
        Assert.Equal(0, AnimaFiles.ModelBytes(0, encoder, vae));                  // an unknown checkpoint is counted as a usual one, as for SDXL

        var chat = new FakeChatModel();
        var images = new FakeImageEngine();
        var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            [@"D:\m\image\checkpoints\t.safetensors"] = turbo, [@"D:\m\image\anima\qwen_3_06b_base.safetensors"] = encoder,
            [@"D:\m\image\anima\qwen_image_vae.safetensors"] = vae, [@"D:\m\image\checkpoints\s.safetensors"] = (long)(6.5 * gb),
        };
        var coordinator = new CardCoordinator(images, chat, new FakeCard(chat, images), path => sizes.GetValueOrDefault(path));
        var anima = AnimaFiles.ModelFor(Root, "t.safetensors");
        var sdxl = ImageFolders.ModelFor(Root, "s.safetensors", null, ImagePrediction.Auto);
        ImageRequest At(PictureQuality quality, PictureSize size) => new ImageRequest("x", Steps: 30).At(quality, PictureShape.Tall, size);

        foreach (var request in new[] { At(PictureQuality.Standard, PictureSize.Small), At(PictureQuality.Standard, PictureSize.Normal), At(PictureQuality.Fine, PictureSize.Normal) })
        {
            Assert.Equal(PictureMemory.Need(turbo + encoder + vae, 0, request), coordinator.NeedOf(anima, request));
            Assert.Equal(PictureMemory.Need((long)(6.5 * gb), 0, request), coordinator.NeedOf(sdxl, request));
        }
        // On the safe side of what M35 step 1 measured the engine to hold (GiB): Small 7.2 to 8.2, Normal 8.3 to 9.1, Fine 11.9.
        Assert.InRange(coordinator.NeedOf(anima, At(PictureQuality.Standard, PictureSize.Small)) / (double)gb, 8.2, 9.5);
        Assert.InRange(coordinator.NeedOf(anima, At(PictureQuality.Standard, PictureSize.Normal)) / (double)gb, 9.1, 11.0);
        Assert.InRange(coordinator.NeedOf(anima, At(PictureQuality.Fine, PictureSize.Normal)) / (double)gb, 11.9, 16.5);
        // And an Anima picture needs less than an SDXL one of a usual checkpoint, as measured (about 2.5 GiB less held).
        Assert.True(coordinator.NeedOf(anima, At(PictureQuality.Standard, PictureSize.Normal)) < coordinator.NeedOf(sdxl, At(PictureQuality.Standard, PictureSize.Normal)));

        // It is a checkpoint to the coordinator: beside a chat model with room both stay (no plan, no closed door).
        chat.Loaded();
        var card = new FakeCard(chat, images) { ChatBytes = 9 * gb };
        var beside = new CardCoordinator(images, chat, card, path => sizes.GetValueOrDefault(path));
        Assert.Equal(true, await beside.FitsBesideChatAsync(anima, At(PictureQuality.Standard, PictureSize.Normal)));
    }

    // ---- Pick automatically ----

    [Fact]
    public async Task Pick_automatically_stays_on_sdxl_checkpoints_while_one_is_installed()
    {
        var catalog = new ImageModelCatalog();
        static bool IsAnima(string path) => path.StartsWith("anima", StringComparison.OrdinalIgnoreCase);
        string[] both = ["anima-turbo.safetensors", "animaMix.safetensors", "illustrious_a.safetensors", "illustrious_b.safetensors"];

        // "anima…" sorts first, and is not the pick.
        Assert.Equal("illustrious_a.safetensors", catalog.ChosenAmong(both, IsAnima, sharedReady: true));
        Assert.Equal("illustrious_a.safetensors", catalog.ChosenAmong(both, IsAnima, sharedReady: false));
        // Only with no SDXL checkpoint here, and only once the shared files are.
        Assert.Equal("anima-turbo.safetensors", catalog.ChosenAmong(both[..2], IsAnima, sharedReady: true));
        Assert.Null(catalog.ChosenAmong(both[..2], IsAnima, sharedReady: false));
        Assert.Null(catalog.ChosenAmong([], IsAnima, sharedReady: true));

        // The owner's own choice is kept, an Anima one while it can draw.
        await catalog.ChooseAsync("animaMix.safetensors");
        Assert.Equal("animaMix.safetensors", catalog.ChosenAmong(both, IsAnima, sharedReady: true));
        Assert.Equal("illustrious_a.safetensors", catalog.ChosenAmong(both, IsAnima, sharedReady: false));
        await catalog.ChooseAsync("illustrious_b.safetensors");
        Assert.Equal("illustrious_b.safetensors", catalog.ChosenAmong(both, IsAnima, sharedReady: true));
        // Back to Pick automatically: SDXL again.
        await catalog.ChooseAsync(null);
        Assert.Equal("illustrious_a.safetensors", catalog.ChosenAmong(both, IsAnima, sharedReady: true));
    }

    // ---- The shared files ----

    [Fact]
    public void The_shared_files_are_pinned_and_found_in_their_own_folder()
    {
        var encoder = AnimaFiles.TextEncoder;
        Assert.Equal(("qwen_3_06b_base.safetensors", 1_192_135_096L, "cd2a512003e2f9f3cd3c32a9c3573f820bb28c940f73c57b1ddaa983d9223eba", "circlestone-labs/Anima", "--llm"),
            (encoder.FileName, encoder.Bytes, encoder.Sha256, encoder.Repo, encoder.Switch));
        // The VAE is Qwen-Image-2512's file byte for byte: one pin for both.
        Assert.Same(PictureKinds.QwenImage.File(PictureFileRole.Vae), AnimaFiles.Vae);
        Assert.Equal(("qwen_image_vae.safetensors", 253_806_246L, "--vae", true), (AnimaFiles.Vae.FileName, AnimaFiles.Vae.Bytes, AnimaFiles.Vae.Switch, AnimaFiles.Vae.Sign.PinnedOnly));
        Assert.Equal("anima", AnimaFiles.Folder);
        Assert.DoesNotContain(AnimaFiles.Folder, ImageFolders.All);                       // never where an SDXL screen lists VAEs
        Assert.DoesNotContain(PictureKinds.All, k => k.Folder == AnimaFiles.Folder);

        var image = Path.Combine(_root, "image");
        Assert.Equal("none", AnimaLibrary.Look(image).State);
        Assert.False(Directory.Exists(AnimaLibrary.FolderOf(image)));                     // looking creates nothing
        Assert.Equal("none", AnimaLibrary.Look(null).State);
        Assert.Equal("Anima checkpoints need two shared files, and neither is on this PC yet.", AnimaFiles.Missing(AnimaLibrary.Look(image)));
        Assert.Equal([PictureFileRole.TextEncoder, PictureFileRole.Vae], AnimaLibrary.Look(image).ToGet);

        var arriving = AnimaLibrary.Look(image, [PictureFileRole.TextEncoder, PictureFileRole.Vae]);
        Assert.Equal("arriving", arriving.State);
        Assert.Equal("Anima’s shared files are still being downloaded (its text encoder and its VAE).", AnimaFiles.Missing(arriving));

        // The text encoder by its header (another size of the right file is said to be untried); the VAE only as the pinned file.
        Write("anima/qwen_3_06b_base.safetensors", TextEncoderTensors);
        Write("anima/qwen_image_vae.safetensors", QwenVaeTensors);
        var look = AnimaLibrary.Look(image);
        Assert.Equal("incomplete", look.State);
        Assert.Equal((PictureKindFileState.Ready, true), (look.Files[0].State, look.Files[0].Unusual));
        Assert.Equal(PictureKindFileState.Wrong, look.Files[1].State);
        Assert.Equal("Anima checkpoints need two shared files, and its VAE isn’t on this PC yet.", AnimaFiles.Missing(look));
        Assert.Empty(look.ToGet);                                                          // a wrong file is deleted first, never downloaded over
        Assert.Single(look.Wrong);

        // A file that is not the encoder under the encoder's name is wrong too.
        Write("anima/qwen_3_06b_base.safetensors", SdxlCheckpoint);
        File.SetLastWriteTimeUtc(Path.Combine(image, "anima", "qwen_3_06b_base.safetensors"), DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(PictureKindFileState.Wrong, AnimaLibrary.Look(image).Files[0].State);

        // Nothing to copy the VAE from: Qwen-Image's folder holds no pinned copy (and a file under its name is not taken on trust).
        File.Delete(Path.Combine(image, "anima", "qwen_image_vae.safetensors"));
        Assert.False(AnimaLibrary.CopyVae(image));
        Write("qwen-image/qwen_image_vae.safetensors", QwenVaeTensors);
        Assert.False(AnimaLibrary.CopyVae(image));
        Assert.False(File.Exists(Path.Combine(image, "anima", "qwen_image_vae.safetensors")));

        // Delete takes the two names and what a download or a copy left, nothing else, and the folder only when empty.
        File.WriteAllText(Path.Combine(image, "anima", "qwen_image_vae.safetensors.part"), "x");
        File.WriteAllText(Path.Combine(image, "anima", "notes.txt"), "mine");
        Assert.Null(AnimaLibrary.Delete(image));
        Assert.Equal(["notes.txt"], Directory.GetFiles(Path.Combine(image, "anima")).Select(Path.GetFileName));
        File.Delete(Path.Combine(image, "anima", "notes.txt"));
        Assert.Null(AnimaLibrary.Delete(image));
        Assert.False(Directory.Exists(Path.Combine(image, "anima")));
        Assert.True(File.Exists(Path.Combine(image, "qwen-image", "qwen_image_vae.safetensors")));
    }

    [Fact]
    public void The_shared_files_download_is_one_job_with_both_pins_and_only_what_is_missing()
    {
        IReadOnlyDictionary<string, IReadOnlyList<RemoteFile>> Listings(Func<PictureKindFile, long>? size = null) =>
            AnimaFiles.Shared.GroupBy(f => f.Repo).ToDictionary(g => g.Key, g => (IReadOnlyList<RemoteFile>)[.. g.Select(f => new RemoteFile(f.RepoPath, size?.Invoke(f) ?? f.Bytes, f.Sha256))]);
        var both = new[] { PictureFileRole.TextEncoder, PictureFileRole.Vae };

        var job = AnimaDownloadJobs.Build(Root, both, Listings());
        Assert.Equal((AnimaFiles.UseCase, @"D:\m\image\anima", "Anima: shared files"), (job.UseCase, job.Folder, job.Title));
        Assert.Equal(["qwen_3_06b_base.safetensors", "qwen_image_vae.safetensors"], job.Parts.Select(p => p.FileName));
        Assert.All(job.Parts.Zip(AnimaFiles.Shared), p => Assert.Equal((p.Second.Sha256, p.Second.Bytes, HuggingFaceClient.ResolveUrl(p.Second.Repo, p.Second.RepoPath)), (p.First.Sha256, p.First.Size, p.First.Url)));
        Assert.All(job.Parts, p => Assert.Equal(64, p.Sha256!.Length));

        // The VAE was copied from Qwen-Image's folder: the encoder alone (1.19 GB).
        var one = AnimaDownloadJobs.Build(Root, [PictureFileRole.TextEncoder], Listings());
        Assert.Equal(["qwen_3_06b_base.safetensors"], one.Parts.Select(p => p.FileName));
        Assert.Equal(["circlestone-labs/Anima"], AnimaDownloadJobs.ReposFor([PictureFileRole.TextEncoder]));

        Assert.Contains("has changed on Hugging Face", Assert.Throws<DownloadRefusedException>(() => AnimaDownloadJobs.Build(Root, both, Listings(f => f.Bytes + 1))).Message);
        Assert.Contains("already on this PC", Assert.Throws<DownloadRefusedException>(() => AnimaDownloadJobs.Build(Root, [], Listings())).Message);
        Assert.Contains("so Anima’s shared files can’t be downloaded", Assert.Throws<DownloadRefusedException>(() =>
            AnimaDownloadJobs.Build(Root, both, new Dictionary<string, IReadOnlyList<RemoteFile>>())).Message);

        // What a job is still bringing; a failed one brings nothing; another use case is none of Anima's.
        job.Status = DownloadStatus.Running;
        Assert.Equal(both, AnimaDownloadJobs.Arriving([job]));
        Assert.Same(job, AnimaDownloadJobs.Unfinished([job]));
        job.Status = DownloadStatus.Failed;
        Assert.Empty(AnimaDownloadJobs.Arriving([job]));
        Assert.Same(job, AnimaDownloadJobs.Unfinished([job]));
        job.Status = DownloadStatus.Done;
        Assert.Null(AnimaDownloadJobs.Unfinished([job]));

        // A finished download never becomes a chat-model record: the app's handler has its branch.
        var app = File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.App", "App.xaml.cs"));
        Assert.Contains("job.UseCase == DogAI.Core.Images.AnimaFiles.UseCase) { }", app);
    }

    // ---- Kept pictures ----

    private static ServiceProvider Open(AppPaths paths)
    {
        return new ServiceCollection().AddSingleton(paths).AddDogData().BuildServiceProvider();
    }

    [Fact]
    public async Task An_anima_picture_is_kept_with_its_three_files_and_draws_again_with_the_same_request_and_model()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        paths.EnsureCreated();
        var card = CheckpointSettings.ForAnima(AnimaVariant.Turbo);
        var request = ImagePrompt.Compose(card, "1girl, solo, elf", [("own/style.safetensors", new LoraSettings("", 0.7))], seed: 9, rating: PictureRating.General)
            .At(PictureQuality.Fine, PictureShape.Tall, PictureSize.Small).ForKeeping();
        var result = new ImageResult([KeptPictureTests.Webp(960, 1440, seed: 4)], ImageFormat.Webp, 9);

        // The row's kind is the file's header's word, never the card's.
        var picture = Picture.Of(PictureOwners.Images, PictureOwners.ImagesOwner, "sub\\anima-turbo.safetensors", AnimaCheckpoint, card, request, result);
        Assert.Equal((PictureModelKind.Anima, "sub/anima-turbo.safetensors", "qwen_3_06b_base.safetensors", "qwen_image_vae.safetensors"),
            (picture.Kind, picture.Checkpoint, picture.TextEncoder, picture.Vae));
        Assert.Empty(picture.Problems());
        var asSdxl = Picture.Of(PictureOwners.Images, PictureOwners.ImagesOwner, "i.safetensors", IllustriousCheckpoint, card, request, result);
        Assert.Equal((PictureModelKind.Sdxl, (string?)null, (string?)null), (asSdxl.Kind, asSdxl.TextEncoder, asSdxl.Vae));

        await using (var services = Open(paths))
        {
            await services.MigrateDogDatabaseAsync();
            var store = services.GetRequiredService<IPictureStore>();
            var kept = await store.AddAsync(picture);
            var back = (await store.GetAsync(kept.Id))!;
            Assert.Equal((PictureModelKind.Anima, "qwen_3_06b_base.safetensors", "qwen_image_vae.safetensors", (double?)null), (back.Kind, back.TextEncoder, back.Vae, back.FlowShift));
            Assert.Equal(SdApi.Body(request, 9).ToJsonString(), SdApi.Body(back.ToRequest(), back.Seed).ToJsonString());
            Assert.Equal(AnimaFiles.ModelFor(Root, "sub/anima-turbo.safetensors"), back.ModelIn(Root));
            Assert.Equal(ImageServer.Arguments(AnimaFiles.ModelFor(Root, "sub/anima-turbo.safetensors"), 1, "b"), ImageServer.Arguments(back.ModelIn(Root), 1, "b"));
            var listed = Assert.Single(await store.ListAsync(PictureOwners.Images, PictureOwners.ImagesOwner));
            Assert.Equal(PictureModelKind.Anima, listed.Kind);
        }

        // What cannot be kept: a full path, a missing file name. An SDXL row still has no text encoder.
        picture.TextEncoder = @"D:\m\image\anima\qwen_3_06b_base.safetensors";
        Assert.Contains("The text encoder must be named by its path inside Anima’s folder.", picture.Problems());
        picture.TextEncoder = "qwen_3_06b_base.safetensors";
        picture.Vae = null;
        Assert.Contains("Anima’s VAE isn’t named.", picture.Problems());
        asSdxl.TextEncoder = "x.safetensors";
        Assert.Contains("An SDXL picture has no separate text encoder.", asSdxl.Problems());
    }

    // ---- Two or more people, grouped ----

    private static readonly TagList Tags = TagList.Read(new StringReader(string.Join('\n',
        "1girl\t6000000", "1boy\t1500000", "2girls\t900000", "solo\t5000000", "elf\t300000", "pointy_ears\t800000",
        "silver_hair\t100000", "long_hair\t500000", "short_hair\t900000", "red_hair\t500000", "black_hair\t900000", "green_eyes\t900000",
        "brown_eyes\t900000", "blue_eyes\t900000", "freckles\t90000", "apron\t100000", "cloak\t50000", "yellow_dress\t20000", "frown\t60000", "smile\t3000000",
        "crossed_arms\t200000", "standing\t900000", "looking_down\t100000", "forest\t90000", "outdoors\t900000", "road\t50000", "sunlight\t300000",
        "anthro\t500000", "fox\t200000", "furry_male\t300000", "orange_fur\t60000", "amber_eyes\t50000", "cat\t400000", "sitting\t900000")));

    private static readonly PersonLooks MaraLooks = new("Mara", new Looks("1girl, elf, pointy ears, long hair, silver hair, green eyes"));
    private static readonly PersonLooks TobinLooks = new("Tobin", new Looks("1boy, short hair, red hair, brown eyes, freckles"));
    private static readonly PersonLooks NellLooks = new("Nell", new Looks("1girl, short hair, black hair, blue eyes"));

    private static ScenePerson Person(string name, string kind, string[] clothing, string[] expression, string[] pose, string[]? looks = null) =>
        new(name, kind, looks ?? [], clothing, expression, pose);

    private static readonly PictureScene TwoScene = new("At the crossroads.",
        [Person("Mara", "girl", [], ["frown"], ["crossed arms", "standing"]), Person("Tobin", "boy", ["apron"], [], ["standing", "looking down"])],
        ["outdoors", "road"], ["sunlight"], ["upper body"]);

    private static PictureOrder Order(CheckpointSettings card, params PersonLooks[] people) =>
        new(card, people, Shape: PictureShape.Wide, Seed: 2001, Rating: PictureRating.General, Size: PictureSize.Normal);

    [Fact]
    public void The_grouped_form_is_the_one_the_check_counted_letter_for_letter()
    {
        // A prompt of M35 step 2's check as its jobs file holds it (case A, plan two-2001, Base), put together again from its parts.
        const string nameless = "masterpiece, best quality, score_7, safe, 1girl, 1boy. A girl: elf, pointy ears, long hair, silver hair, green eyes, frown, standing, crossed arms. " +
            "A boy: short hair, red hair, brown eyes, freckles, apron, green tunic, worried. outdoors, old, road, sunlight, upper body";
        string[] her = ["elf", "pointy ears", "long hair", "silver hair", "green eyes", "frown", "standing", "crossed arms"];
        string[] his = ["short hair", "red hair", "brown eyes", "freckles", "apron", "green tunic", "worried"];
        string[] rest = ["outdoors", "old", "road", "sunlight", "upper body"];
        PersonGroup[] people = [new("girl", "Mara", her), new("boy", "Tobin", his)];
        Assert.Equal(nameless, "masterpiece, best quality, score_7, safe, " + PeopleGroups.Compose(["1girl", "1boy"], people, rest));
        // And the named form M35 step 1 counted (its second plan set, two-2001), the same way.
        Assert.Equal("1girl, 1boy. Mara is a girl: elf, pointy ears, long hair, silver hair, green eyes, frown, crossed arms. " +
            "Tobin is a boy: short hair, red hair, brown eyes, freckles, apron, green tunic, pocket, looking down. outdoors, old, road, sunlight, upper body",
            PeopleGroups.Compose(["1girl", "1boy"],
                [new("girl", "Mara", ["elf", "pointy ears", "long hair", "silver hair", "green eyes", "frown", "crossed arms"]),
                 new("boy", "Tobin", ["short hair", "red hair", "brown eyes", "freckles", "apron", "green tunic", "pocket", "looking down"])],
                ["outdoors", "old", "road", "sunlight", "upper body"], named: true));
    }

    [Fact]
    public void Two_people_are_written_grouped_for_an_anima_card_and_flat_for_every_other()
    {
        var anima = PicturePrompt.Assemble(TwoScene, Order(CheckpointSettings.ForAnima(AnimaVariant.Base), MaraLooks, TobinLooks), Tags);
        Assert.Equal("1girl, 1boy. A girl: elf, pointy ears, long hair, silver hair, green eyes, frown, crossed arms, standing. " +
            "A boy: short hair, red hair, brown eyes, freckles, apron, standing, looking down. outdoors, road, sunlight, upper body", anima.Subject);
        Assert.Equal("masterpiece, best quality, score_7, safe, " + anima.Subject, anima.Request.Prompt);
        Assert.Equal("outdoors, road, sunlight", anima.Place!.Line);

        // An Illustrious card, the same scene: the flat list it always was (a tag stands once, whoever has it).
        var flat = PicturePrompt.Assemble(TwoScene, Order(CheckpointSettings.ForFamily(ImageFamily.Illustrious), MaraLooks, TobinLooks), Tags);
        Assert.Equal("1girl, 1boy, elf, pointy ears, long hair, silver hair, green eyes, frown, crossed arms, standing, short hair, red hair, brown eyes, freckles, apron, looking down, " +
            "outdoors, road, sunlight, upper body", flat.Subject);
        foreach (var family in new[] { ImageFamily.Illustrious, ImageFamily.NoobAI, ImageFamily.Pony })
            Assert.Equal(flat.Subject, PicturePrompt.Assemble(TwoScene, Order(CheckpointSettings.ForFamily(family), MaraLooks, TobinLooks), Tags).Subject);
        // The form with names is only what the check drew beside it: asked for, never the default.
        Assert.Contains("Mara is a girl: elf,", PicturePrompt.Assemble(TwoScene, Order(CheckpointSettings.ForAnima(AnimaVariant.Base), MaraLooks, TobinLooks), Tags, namedGroups: true).Subject);
        Assert.Equal(flat.Subject, PicturePrompt.Assemble(TwoScene, Order(CheckpointSettings.ForFamily(ImageFamily.Illustrious), MaraLooks, TobinLooks), Tags, namedGroups: true).Subject);
    }

    [Fact]
    public void One_person_nobody_and_a_sentence_card_are_written_for_anima_exactly_as_for_illustrious()
    {
        var one = TwoScene with { People = [TwoScene.People[0]] };
        var nobody = TwoScene with { People = [] };
        foreach (var scene in new[] { one, nobody })
        {
            var anima = PicturePrompt.Assemble(scene, Order(CheckpointSettings.ForAnima(AnimaVariant.Aesthetic), MaraLooks), Tags);
            var illustrious = PicturePrompt.Assemble(scene, Order(CheckpointSettings.ForFamily(ImageFamily.Illustrious), MaraLooks), Tags);
            Assert.Equal(illustrious.Subject, anima.Subject);
            Assert.DoesNotContain(". ", anima.Subject);
        }
        Assert.Equal("1girl, solo, elf, pointy ears, long hair, silver hair, green eyes, frown, crossed arms, standing, outdoors, road, sunlight, upper body",
            PicturePrompt.Assemble(one, Order(CheckpointSettings.ForAnima(AnimaVariant.Base), MaraLooks), Tags).Subject);

        // An Anima card the owner set to sentences takes the sentence form like any sentence card.
        var sentences = CheckpointSettings.ForAnima(AnimaVariant.Base) with { Style = PromptStyle.Sentences };
        var plain = CheckpointSettings.ForFamily(ImageFamily.Sdxl);
        Assert.Equal(PicturePrompt.Assemble(TwoScene, Order(plain, MaraLooks, TobinLooks), Tags).Subject,
            PicturePrompt.Assemble(TwoScene, Order(sentences, MaraLooks, TobinLooks), Tags).Subject);
    }

    [Fact]
    public void A_group_holds_every_tag_of_its_person_and_two_of_a_kind_are_told_apart()
    {
        var card = CheckpointSettings.ForAnima(AnimaVariant.Base);
        // Tobin and Nell both have short hair, and all three stand: in a flat list each tag stands once; a group must say it.
        var three = new PictureScene("At the well.",
            [Person("Mara", "girl", [], [], ["standing"]), Person("Tobin", "boy", ["apron"], ["smile"], ["standing"]), Person("Nell", "girl", ["yellow dress", "apron"], ["smile"], ["standing"])],
            ["outdoors", "standing"], ["sunlight"], ["full body"]);
        var planned = PicturePrompt.Assemble(three, Order(card, MaraLooks, TobinLooks, NellLooks), Tags);
        Assert.Equal("2girls, 1boy. The first girl: elf, pointy ears, long hair, silver hair, green eyes, standing. " +
            "A boy: short hair, red hair, brown eyes, freckles, apron, smile, standing. " +
            "The second girl: short hair, black hair, blue eyes, yellow dress, apron, smile, standing. outdoors, sunlight, full body", planned.Subject);
        // The place still never repeats a tag a group holds ("standing" was written as a place too).
        Assert.Equal("outdoors, sunlight", planned.Place!.Line);

        var girls = three with { People = [three.People[2], three.People[0]] };
        Assert.StartsWith("2girls. The first girl: short hair, black hair, blue eyes, yellow dress, apron, smile, standing. The second girl: elf,",
            PicturePrompt.Assemble(girls, Order(card, MaraLooks, NellLooks), Tags).Subject);

        // Someone who is neither (a pet, a creature) is "a character"; someone with no tags at all is counted and gets no group.
        var pet = new PictureScene("", [Person("Mara", "girl", [], [], []), Person("Bit", "other", [], [], ["sitting"], ["cat"])], [], [], []);
        Assert.Equal("1girl, 1other. A girl: elf, pointy ears, long hair, silver hair, green eyes. A character: cat, sitting.",
            PicturePrompt.Assemble(pet, Order(card, MaraLooks), Tags).Subject);
        Assert.Equal("1girl, 1boy. A girl: a.", PeopleGroups.Compose(["1girl", "1boy"], [new("girl", "x", ["a"]), new("boy", "y", [])], []));
        Assert.Equal("The first boy: a. The second boy: b. The third boy: c. x",
            PeopleGroups.Compose([], [new("boy", "", ["a"]), new("boy", "", ["b"]), new("boy", "", ["c"])], ["x"]));
    }

    [Theory]
    [InlineData("Mara", "Mara")]
    [InlineData("  Ser  Tobin\tof the  Forge ", "Ser Tobin of the Forge")]
    [InlineData("Mara (elf:1.4) <lora:x:1>", "Mara elf14 lorax1")]
    [InlineData("A: B. C, D\nE", "A B C D E")]
    [InlineData("Élodie 2", "Élodie 2")]
    [InlineData("(((", null)]
    [InlineData("", null)]
    [InlineData("An Exceedingly Long Name That Goes On And On", "An Exceedingly Long Name That")]
    public void A_name_in_the_named_form_is_letters_digits_and_single_spaces_only(string name, string? cleaned)
    {
        Assert.Equal(cleaned, PeopleGroups.CleanName(name));
        var text = PeopleGroups.Compose(["1girl", "1boy"], [new("girl", name, ["a"]), new("boy", "Tobin", ["b"])], [], named: true);
        Assert.Equal(cleaned is null ? "1girl, 1boy. A girl: a. Tobin is a boy: b." : $"1girl, 1boy. {cleaned} is a girl: a. Tobin is a boy: b.", text);
    }

    [Fact]
    public void A_grouped_prompt_goes_whole_through_everything_that_takes_a_prompt_apart_at_its_commas()
    {
        var card = CheckpointSettings.ForAnima(AnimaVariant.Base);
        var planned = PicturePrompt.Assemble(TwoScene, Order(card, MaraLooks, TobinLooks), Tags);
        var prompt = planned.Request.Prompt;

        // Try again under another rating: only the rating word moves, the groups stay letter for letter.
        var sensitive = PictureRatings.Reapply(planned.Request, card, PictureRating.Sensitive);
        Assert.Equal(prompt.Replace(", safe, ", ", sensitive, "), sensitive.Prompt);
        Assert.Equal(CheckpointSettings.AnimaNegative + ", nsfw, explicit", sensitive.NegativePrompt);
        Assert.Equal(prompt, PictureRatings.Reapply(sensitive, card, PictureRating.General).Prompt);
        Assert.Equal(prompt, PictureRatings.Reapply(planned.Request, card, PictureRating.General).Prompt);

        // Room for bubbles: the tag at the very end, and None gives the prompt back.
        var bubbles = PicturePrompt.Assemble(TwoScene, Order(card, MaraLooks, TobinLooks) with { Bubbles = BubbleChoice.Speech }, Tags).Request.Prompt;
        Assert.Equal(prompt + ", blank speech bubble", bubbles);
        Assert.Equal(BubbleChoice.Speech, BubbleRoom.Of(bubbles));
        Assert.Equal(prompt, BubbleRoom.Set(bubbles, BubbleChoice.Off));
        Assert.Equal(prompt + ", thought bubble", BubbleRoom.Set(bubbles, BubbleChoice.Thought));

        // The place kept with the picture is still found in the prompt, and a typed place builds the same groups.
        Assert.True(planned.Place!.StillIn(prompt));
        var typed = PicturePrompt.Assemble(TwoScene, Order(card, MaraLooks, TobinLooks) with { TypedPlace = new PicturePlace(["a mill (old)"], ["dusk"]) }, Tags);
        Assert.Equal(planned.Subject.Replace("outdoors, road, sunlight", "a mill (old), dusk"), typed.Subject);

        // A kept row holds it and gives it back for a redraw.
        var request = planned.Request.ForKeeping();
        var row = Picture.OfAnima(PictureOwners.Message, 5, "a.safetensors", request, new ImageResult([KeptPictureTests.Webp(1216, 832)], ImageFormat.Webp, 2001));
        Assert.Empty(row.Problems());
        Assert.Equal(SdApi.Body(request, 2001).ToJsonString(), SdApi.Body(row.ToRequest(), row.Seed).ToJsonString());
    }

    [Fact]
    public void A_persons_looks_lora_and_a_style_lora_still_reach_a_grouped_request()
    {
        var card = CheckpointSettings.ForAnima(AnimaVariant.Base);
        var mara = MaraLooks with { Looks = MaraLooks.Looks with { Lora = "own/mara.safetensors", LoraStrength = 0.6 }, Lora = new LoraSettings("mara style", 1) };
        var planned = PicturePrompt.Assemble(TwoScene, Order(card, mara, TobinLooks) with { StyleLoras = [("ink.safetensors", new LoraSettings("ink", 0.8))] }, Tags);
        Assert.StartsWith("masterpiece, best quality, score_7, safe, ink, mara style, 1girl, 1boy. A girl: elf,", planned.Request.Prompt);
        Assert.Equal([new LoraUse("ink.safetensors", 0.8), new LoraUse("own/mara.safetensors", 0.6)], planned.Request.Loras);
    }
}
