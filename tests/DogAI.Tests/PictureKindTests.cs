using System.Text;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Privacy;
using DogAI.Core.Video;
using DogAI.Data;
using DogAI.Engine;
using DogAI.Engine.Images;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>
/// The picture model kinds (M33 step 2): SDXL as it was, byte for byte, and Qwen-Image-2512 as one entry of the table:
/// its start switches, its request body, what it refuses, how its files are told by their headers, and its kept pictures.
/// </summary>
public class PictureKindTests
{
    // ---- SDXL is as it was ----

    /// <summary>
    /// SDXL's request bodies written out whole, as the build before M33 (<c>d970811</c>) sent them: every setting, a
    /// plain request, and a redraw larger kept as WebP (tiles, Lanczos). A kind's fields must never reach them.
    /// </summary>
    [Fact]
    public void Sdxl_request_bodies_are_byte_for_byte_those_of_before_M33()
    {
        var full = new ImageRequest("1girl, forest", "lowres", 832, 1216, Seed: 7, Steps: 28, Sampler: "euler_a", Scheduler: "karras",
            Guidance: 5.5, ClipSkip: 2, Loras: [new LoraUse("chars\\maid.safetensors", 0.7)], Hires: new HiresFix(1.5, 14, 0.45),
            Format: ImageFormat.Webp, Quality: 90, Count: 2, Preview: true, PreviewEvery: 4);
        Assert.Equal(
            "{\"prompt\":\"1girl, forest\",\"negative_prompt\":\"lowres\",\"width\":832,\"height\":1216,\"seed\":7,\"batch_count\":2," +
            "\"sample_params\":{\"sample_method\":\"euler_a\",\"sample_steps\":28,\"guidance\":{\"txt_cfg\":5.5},\"scheduler\":\"karras\"}," +
            "\"output_format\":\"webp\",\"embed_image_metadata\":false,\"lora\":[{\"path\":\"chars/maid.safetensors\",\"multiplier\":0.7}]," +
            "\"preview\":\"proj\",\"preview_interval\":4,\"clip_skip\":2,\"output_compression\":90," +
            "\"hires\":{\"enabled\":true,\"scale\":1.5,\"steps\":14,\"denoising_strength\":0.45,\"upscaler\":\"Latent\"}}",
            SdApi.Body(full, 7).ToJsonString());
        Assert.Equal(
            "{\"prompt\":\"x\",\"negative_prompt\":\"\",\"width\":1024,\"height\":1024,\"seed\":1,\"batch_count\":1," +
            "\"sample_params\":{\"sample_method\":\"euler_a\",\"sample_steps\":20,\"guidance\":{\"txt_cfg\":5.5}}," +
            "\"output_format\":\"png\",\"embed_image_metadata\":false,\"lora\":[],\"preview\":\"none\",\"preview_interval\":3}",
            SdApi.Body(new ImageRequest("x"), 1).ToJsonString());
        var tiled = PictureUpscale.Redraw(new ImageRequest("a, b", "c", 832, 1216, Seed: 5), 2).ForKeeping();
        Assert.Equal(
            "{\"prompt\":\"a, b\",\"negative_prompt\":\"c\",\"width\":832,\"height\":1216,\"seed\":5,\"batch_count\":1," +
            "\"sample_params\":{\"sample_method\":\"euler_a\",\"sample_steps\":20,\"guidance\":{\"txt_cfg\":5.5}}," +
            "\"output_format\":\"webp\",\"embed_image_metadata\":false,\"lora\":[],\"preview\":\"none\",\"preview_interval\":3," +
            "\"vae_tiling_params\":{\"enabled\":true},\"output_compression\":90," +
            "\"hires\":{\"enabled\":true,\"scale\":2,\"steps\":10,\"denoising_strength\":0.3,\"upscaler\":\"Lanczos\"}}",
            SdApi.Body(tiled, 5).ToJsonString());
    }

    [Fact]
    public void An_sdxl_model_is_started_as_before_whatever_the_table_holds()
    {
        var model = new ImageModel(@"D:\m\image\checkpoints\c.safetensors", @"D:\m\image\loras", @"D:\m\image\vae\v.safetensors", ImagePrediction.V, @"D:\m\image\upscalers");
        Assert.Equal(PictureModelKind.Sdxl, model.Kind);
        Assert.Null(model.TextEncoderPath);
        Assert.Null(PictureKinds.Of(PictureModelKind.Sdxl));
        Assert.DoesNotContain("--max-vram", ImageServer.Arguments(model, 1, "b.html"));
        Assert.DoesNotContain("--llm", ImageServer.Arguments(model, 1, "b.html"));
    }

    // ---- Qwen-Image-2512's entry ----

    private static readonly PictureKind Qwen = PictureKinds.QwenImage;

    [Fact]
    public void The_entry_holds_the_trials_files_settings_and_licence()
    {
        Assert.Equal(PictureModelKind.QwenImage, Qwen.Kind);
        Assert.Equal("qwen-image", Qwen.Folder);
        Assert.Equal([PictureFileRole.Model, PictureFileRole.TextEncoder, PictureFileRole.Vae], Qwen.Files.Select(f => f.Role));
        Assert.Equal(("qwen-image-2512-Q6_K.gguf", 17_948_936_736L, "05f541bf5c61590fe59cc0e9d9dfa7f75fa8042ab1ff47f22323f782e056d3d9"),
            (Qwen.File(PictureFileRole.Model).FileName, Qwen.File(PictureFileRole.Model).Bytes, Qwen.File(PictureFileRole.Model).Sha256));
        Assert.Equal(("Qwen2.5-VL-7B-Instruct.Q8_0.gguf", 8_098_524_160L, "577bfb3e41f93f00414e594c56a38bbe91207b3b636ab7faf343e34a20aa73ca"),
            (Qwen.File(PictureFileRole.TextEncoder).FileName, Qwen.File(PictureFileRole.TextEncoder).Bytes, Qwen.File(PictureFileRole.TextEncoder).Sha256));
        Assert.Equal(("qwen_image_vae.safetensors", 253_806_246L, "a70580f0213e67967ee9c95f05bb400e8fb08307e017a924bf3441223e023d1f"),
            (Qwen.File(PictureFileRole.Vae).FileName, Qwen.File(PictureFileRole.Vae).Bytes, Qwen.File(PictureFileRole.Vae).Sha256));
        Assert.All(Qwen.Files, f => Assert.Equal("Apache 2.0", f.Licence));
        Assert.Equal(new PictureKindSampling(20, "euler", null, 2.5, 3.0, ""), Qwen.Sampling);
        Assert.Equal(PicturePromptStyle.Prose, Qwen.PromptStyle);
        Assert.False(Qwen.Takes.Loras || Qwen.Takes.Hires || Qwen.Takes.ClipSkip || Qwen.Takes.RatingWords || Qwen.Takes.Small);
        Assert.True(Qwen.Memory.FillsCard);
        Assert.Equal([(832, 1216), (1024, 1024), (1216, 832)], new[] { PictureShape.Tall, PictureShape.Square, PictureShape.Wide }.Select(Qwen.Size));
    }

    /// <summary>
    /// Qwen-Image's start switches, whole, in the order the M33 trial started the engine with: SDXL's listening, page,
    /// time-to-live and metadata switches, its three files, and 3 GB of the card kept back. No LoRA folder, no upscalers
    /// (it takes neither), no verbose logging.
    /// </summary>
    [Fact]
    public void Qwen_images_start_switches_are_pinned()
    {
        var model = PictureKinds.ModelFor(@"D:\m\image", Qwen) with { UpscalerFolder = @"D:\m\image\upscalers", LoraFolder = @"D:\m\image\loras" };
        Assert.Equal(
        [
            "--listen-ip", "127.0.0.1", "--listen-port", "41234",
            "--serve-html-path", @"D:\e\dogai-blank.html",
            "--completed-ttl-seconds", "60",
            "--disable-image-metadata",
            "--diffusion-model", @"D:\m\image\qwen-image\qwen-image-2512-Q6_K.gguf",
            "--llm", @"D:\m\image\qwen-image\Qwen2.5-VL-7B-Instruct.Q8_0.gguf",
            "--vae", @"D:\m\image\qwen-image\qwen_image_vae.safetensors",
            "--max-vram", "-3",
        ], ImageServer.Arguments(model, 41234, @"D:\e\dogai-blank.html"));
    }

    /// <summary>
    /// A Qwen-Image picture's body, whole: the kind's sampling with its flow shift, no negative words, no LoRAs, no clip
    /// skip, no hires fix, kept as WebP at 90. The same fields the M33 trial sent, which drew the same bytes every time.
    /// </summary>
    [Fact]
    public void Qwen_images_request_body_is_pinned()
    {
        var request = Qwen.Request("A travel poster with the title \"MOONLIT HARBOR\".", PictureShape.Tall, 1101).ForKeeping();
        Assert.Empty(request.Problems());
        Assert.Empty(Qwen.Problems(request));
        Assert.Equal(
            "{\"prompt\":\"A travel poster with the title \\u0022MOONLIT HARBOR\\u0022.\",\"negative_prompt\":\"\",\"width\":832,\"height\":1216," +
            "\"seed\":1101,\"batch_count\":1," +
            "\"sample_params\":{\"sample_method\":\"euler\",\"sample_steps\":20,\"guidance\":{\"txt_cfg\":2.5},\"flow_shift\":3}," +
            "\"output_format\":\"webp\",\"embed_image_metadata\":false,\"lora\":[],\"preview\":\"none\",\"preview_interval\":3," +
            "\"output_compression\":90}",
            SdApi.Body(request, 1101).ToJsonString());
    }

    [Fact]
    public void What_the_kind_does_not_take_is_refused_in_words_before_anything_is_sent()
    {
        var plain = Qwen.Request("a lighthouse", PictureShape.Wide, 3);
        Assert.Contains("LoRAs", Assert.Single(Qwen.Problems(plain with { Loras = [new LoraUse("a.safetensors")] })));
        Assert.Contains("hires fix", Assert.Single(Qwen.Problems(plain with { Hires = new HiresFix(1.5, 10, 0.3) })));
        Assert.Contains("clip skip", Assert.Single(Qwen.Problems(plain with { ClipSkip = 2 })));
        Assert.Contains("Flow shift", Assert.Single((plain with { FlowShift = 0 }).Problems()));
        // SDXL's request never carries a flow shift, so its problems are as they were.
        Assert.Empty(new ImageRequest("x").Problems());
    }

    // ---- Telling the files by their headers ----

    [Fact]
    public void The_gguf_files_are_told_by_their_architecture_and_width()
    {
        var model = Qwen.File(PictureFileRole.Model);
        var encoder = Qwen.File(PictureFileRole.TextEncoder);
        Assert.Null(PictureKinds.GgufProblem(model, "qwen_image", null));
        Assert.NotNull(PictureKinds.GgufProblem(model, "qwen2vl", 3584));
        Assert.NotNull(PictureKinds.GgufProblem(model, null, null));
        Assert.Null(PictureKinds.GgufProblem(encoder, "qwen2vl", 3584));
        // Qwen2.5-VL 3B is 2,048 wide; Qwen3-VL (Qwen Image 2.1's encoder) is another architecture.
        Assert.Contains("2048", PictureKinds.GgufProblem(encoder, "qwen2vl", 2048));
        Assert.NotNull(PictureKinds.GgufProblem(encoder, "qwen3vl", 4096));
        Assert.NotNull(PictureKinds.GgufProblem(Qwen.File(PictureFileRole.Vae), "qwen_image", null));
    }

    private static SafetensorsHeader VaeHeader(int channels = 16, bool extra = false)
    {
        var tensors = new Dictionary<string, long[]>
        {
            ["conv1.weight"] = [32, 32, 1, 1, 1],
            ["conv2.weight"] = [16, 16, 1, 1, 1],
            ["decoder.conv1.weight"] = [384, channels, 3, 3, 3],
            ["encoder.conv1.weight"] = [96, 3, 3, 3, 3],
        };
        if (extra) tensors["model.diffusion_model.x"] = [1];
        return new SafetensorsHeader(tensors, new Dictionary<string, string>());
    }

    /// <summary>
    /// Qwen-Image's VAE has the shape of Wan 2.1's (16 channels; M33 found nothing else in its header that differs), so
    /// its header only says it could be the file, and the image folders' recognizer never takes it for an SDXL VAE.
    /// </summary>
    [Fact]
    public void The_vae_is_told_by_its_shape_and_taken_only_as_the_pinned_file()
    {
        var vae = Qwen.File(PictureFileRole.Vae);
        Assert.True(vae.Sign.PinnedOnly);
        Assert.Null(PictureKinds.SafetensorsProblem(vae, VaeHeader()));
        Assert.NotNull(PictureKinds.SafetensorsProblem(vae, VaeHeader(channels: 48)));
        Assert.NotNull(PictureKinds.SafetensorsProblem(vae, VaeHeader(extra: true)));
        Assert.True(PictureKinds.IsPinned(vae, vae.Bytes, vae.Sha256.ToUpperInvariant()));
        Assert.False(PictureKinds.IsPinned(vae, vae.Bytes + 1, vae.Sha256));
        Assert.False(PictureKinds.IsPinned(vae, vae.Bytes, new string('0', 64)));

        var verdict = ImageFileRecognizer.Classify(VaeHeader(), "qwen_image_vae.safetensors");
        Assert.Equal(ImageFileKind.Unusable, verdict.Kind);
        Assert.Contains("Qwen-Image", verdict.Note);
        // The video section still calls such a file another Wan's decoder, as it did.
        Assert.Equal(VideoFileKind.OtherWan, VideoFileRecognizer.Classify(VaeHeader()).Kind);
    }

    [Fact]
    public void Looking_at_the_kinds_folder_finds_each_file_and_takes_the_vae_only_by_its_pin()
    {
        var root = Path.Combine(Path.GetTempPath(), "dogai-kind-" + Guid.NewGuid().ToString("N"));
        try
        {
            var image = Path.Combine(root, "image");
            Assert.False(PictureKindLibrary.Look(image, Qwen).Ready);
            Assert.All(PictureKindLibrary.Look(image, Qwen).Files, f => Assert.Equal(PictureKindFileState.Missing, f.State));
            Assert.False(Directory.Exists(image));

            var folder = PictureKindLibrary.FolderOf(image, Qwen);
            VideoModelsTests.WriteGguf(Path.Combine(folder, Qwen.File(PictureFileRole.Model).FileName), ("general.architecture", "qwen_image"));
            VideoModelsTests.WriteGguf(Path.Combine(folder, Qwen.File(PictureFileRole.TextEncoder).FileName),
                ("general.architecture", "qwen2vl"), ("qwen2vl.embedding_length", 3584u));
            VideoModelsTests.WriteSafetensors(Path.Combine(folder, Qwen.File(PictureFileRole.Vae).FileName),
                VaeHeader().Tensors.Select(t => (t.Key, t.Value)));

            var look = PictureKindLibrary.Look(image, Qwen);
            Assert.Equal(PictureKindFileState.Ready, look.Files[0].State);
            Assert.True(look.Files[0].Unusual);
            Assert.Equal(PictureKindFileState.Ready, look.Files[1].State);
            // A header of the right shape that is not the pinned file is not Qwen-Image's VAE.
            Assert.Equal(PictureKindFileState.Wrong, look.Files[2].State);
            Assert.False(look.Ready);
            Assert.Equal([PictureFileRole.Vae], look.NotReady.Select(f => f.Role));

            // The wrong encoder is said so.
            VideoModelsTests.WriteGguf(Path.Combine(folder, Qwen.File(PictureFileRole.TextEncoder).FileName), ("general.architecture", "llama"));
            Assert.Equal(PictureKindFileState.Wrong, PictureKindLibrary.Look(image, Qwen).Files[1].State);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>Qwen-Image's text encoder is a real Qwen2.5-VL chat model's GGUF: in the image folder it is never offered as a chat model.</summary>
    [Fact]
    public void The_chat_model_list_never_shows_a_gguf_from_the_image_folder()
    {
        var root = Path.Combine(Path.GetTempPath(), "dogai-kindscan-" + Guid.NewGuid().ToString("N"));
        try
        {
            VideoModelsTests.WriteGguf(Path.Combine(root, "image", "qwen-image", "Qwen2.5-VL-7B-Instruct.Q8_0.gguf"), ("general.architecture", "qwen2vl"));
            VideoModelsTests.WriteGguf(Path.Combine(root, "image", "qwen-image", "qwen-image-2512-Q6_K.gguf"), ("general.architecture", "qwen_image"));
            VideoModelsTests.WriteGguf(Path.Combine(root, "chat", "Qwen2.5-VL-7B-Instruct.Q8_0.gguf"), ("general.architecture", "qwen2vl"));
            var found = ModelLibrary.ScanAll([root]);
            Assert.Equal(Path.Combine(root, "chat", "Qwen2.5-VL-7B-Instruct.Q8_0.gguf"), Assert.Single(found).Path);
            // Also when a folder inside the image folder is looked in as well.
            Assert.DoesNotContain(ModelLibrary.ScanAll([root, Path.Combine(root, "image")]), m => m.Path.Contains(@"\image\", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    // ---- The log ----

    [Fact]
    public void The_log_filter_holds_back_engine_lines_that_share_a_word_with_a_prose_prompt()
    {
        var filter = new PictureLogFilter();
        var request = Qwen.Request("A quiet harbor at night; across the top, in large letters, the title \"MOONLIT HARBOR\".", PictureShape.Tall);
        filter.Sending(request);
        Assert.False(filter.Allows("[I] conditioning: moonlit harbor"));
        Assert.True(filter.Allows("[I] loading tensors completed, taking 0.41s"));
    }
}

/// <summary>A kept picture of another kind (M33 step 2): the row's new columns, its redraw, the rebuilt table and the upgrade.</summary>
public sealed class PictureKindStoreTests : IDisposable
{
    private const string Marker = "PLATYPUSHARBORLANTERN";
    private static readonly byte[] ImageMarker = Encoding.ASCII.GetBytes("\u0001KIND-PICTURE-BYTES-BANDICOOT\u0002");
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-kindstore-" + Guid.NewGuid().ToString("N"));
    private const int Rounds = 1000;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private AppPaths Install(string name)
    {
        var paths = new AppPaths(Path.Combine(_root, name));
        paths.EnsureCreated();
        return paths;
    }

    private static ServiceProvider Open(AppPaths paths, byte[]? key)
    {
        var services = new ServiceCollection().AddSingleton(paths);
        if (key is not null) services.AddSingleton(new DatabaseKey(key));
        return services.AddDogData().BuildServiceProvider();
    }

    private static async Task Use(AppPaths paths, byte[]? key, Func<IServiceProvider, Task> work)
    {
        await using (var services = Open(paths, key))
        {
            await services.MigrateDogDatabaseAsync();
            await work(services);
            await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        }
        SqliteConnection.ClearAllPools();
    }

    private static ImageResult Result(int seed = 1) =>
        new([KeptPictureTests.Webp(832, 1216, seed: seed, marker: ImageMarker)], ImageFormat.Webp, 1101 + seed);

    private static Picture QwenPicture(int seed = 1)
    {
        var request = PictureKinds.QwenImage.Request($"A harbor poster that says \"{Marker}\".", PictureShape.Tall).ForKeeping();
        return Picture.Of(PictureOwners.Images, PictureOwners.ImagesOwner, PictureKinds.QwenImage,
            "qwen-image-2512-Q6_K.gguf", "Qwen2.5-VL-7B-Instruct.Q8_0.gguf", "qwen_image_vae.safetensors", request, Result(seed));
    }

    private static List<string> Columns(AppPaths paths, byte[]? key)
    {
        using var db = new SqliteConnection(DatabaseLock.ConnectionString(paths.DatabaseFile, key));
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT name FROM pragma_table_info('Pictures') ORDER BY cid";
        var columns = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) columns.Add(reader.GetString(0));
        return columns;
    }

    [Fact]
    public async Task A_qwen_image_picture_is_kept_with_its_kind_and_files_and_draws_again_with_the_same_request()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            var store = s.GetRequiredService<IPictureStore>();
            var picture = QwenPicture();
            Assert.Empty(picture.Problems());
            var kept = await store.AddAsync(picture);
            var back = (await store.GetAsync(kept.Id))!;
            Assert.Equal(PictureModelKind.QwenImage, back.Kind);
            Assert.Equal("Qwen2.5-VL-7B-Instruct.Q8_0.gguf", back.TextEncoder);
            Assert.Equal(3.0, back.FlowShift);
            Assert.Equal(SdApi.Body(picture.ToRequest(), picture.Seed).ToJsonString(), SdApi.Body(back.ToRequest(), back.Seed).ToJsonString());
            Assert.Contains("\"flow_shift\":3", SdApi.Body(back.ToRequest(), back.Seed).ToJsonString());

            var model = back.ModelIn(@"D:\m\image");
            Assert.Equal(PictureKinds.ModelFor(@"D:\m\image", PictureKinds.QwenImage), model);

            // Lists and pages carry the kind too, without the image.
            var listed = Assert.Single(await store.ListAsync(PictureOwners.Images, PictureOwners.ImagesOwner));
            Assert.Equal((PictureModelKind.QwenImage, "Qwen2.5-VL-7B-Instruct.Q8_0.gguf", (double?)3.0), (listed.Kind, listed.TextEncoder, listed.FlowShift));
            var paged = Assert.Single((await store.PageAsync(PictureQuery.Images())).Pictures);
            Assert.Equal(PictureModelKind.QwenImage, paged.Kind);

            // An SDXL picture stays an SDXL picture with neither.
            var sdxl = await store.AddAsync(Picture.Of(PictureOwners.Test, 0, "nova.safetensors", null, ImagePrediction.Auto,
                new ImageRequest("1girl", Width: 832, Height: 1216, Seed: 3).ForKeeping(), Result(2)));
            var sdxlBack = (await store.GetAsync(sdxl.Id))!;
            Assert.Equal((PictureModelKind.Sdxl, (string?)null, (double?)null), (sdxlBack.Kind, sdxlBack.TextEncoder, sdxlBack.FlowShift));
            Assert.Equal(ImageFolders.ModelFor(@"D:\m\image", "nova.safetensors", null, ImagePrediction.Auto), sdxlBack.ModelIn(@"D:\m\image"));
        });
    }

    /// <summary>
    /// Every kind of the table (M33 step 3: the four optional ones too) is kept with its kind, text encoder and flow shift
    /// (none for the optional ones), and draws again with the same request and the same model.
    /// </summary>
    [Fact]
    public async Task A_picture_of_every_kind_is_kept_and_draws_again_with_the_same_request_and_files()
    {
        var paths = Install("every");
        await Use(paths, null, async s =>
        {
            var store = s.GetRequiredService<IPictureStore>();
            var seed = 0;
            foreach (var kind in PictureKinds.All)
            {
                seed++;
                var request = kind.Request($"A sign that says \"{Marker}\".", PictureShape.Tall, 40 + seed).ForKeeping();
                var picture = Picture.Of(PictureOwners.Images, PictureOwners.ImagesOwner, kind,
                    kind.File(PictureFileRole.Model).FileName, kind.File(PictureFileRole.TextEncoder).FileName, kind.File(PictureFileRole.Vae).FileName,
                    request, Result(seed));
                Assert.Empty(picture.Problems());
                var back = (await store.GetAsync((await store.AddAsync(picture)).Id))!;
                Assert.Equal(kind.Kind, back.Kind);
                Assert.Equal(kind.File(PictureFileRole.TextEncoder).FileName, back.TextEncoder);
                Assert.Equal(kind.Sampling.FlowShift, back.FlowShift);
                Assert.Equal(SdApi.Body(picture.ToRequest(), picture.Seed).ToJsonString(), SdApi.Body(back.ToRequest(), back.Seed).ToJsonString());
                Assert.Equal(PictureKinds.ModelFor(@"D:\m\image", kind), back.ModelIn(@"D:\m\image"));
            }
            Assert.Equal(PictureKinds.All.Count, (await store.ListAsync(PictureOwners.Images, PictureOwners.ImagesOwner)).Count);
        });
    }

    [Fact]
    public void A_picture_of_the_kind_is_refused_without_its_files_or_with_what_the_kind_does_not_take()
    {
        var picture = QwenPicture();
        picture.TextEncoder = @"C:\Users\x\Qwen.gguf";
        Assert.Contains(picture.Problems(), p => p.Contains("text encoder"));
        picture = QwenPicture();
        picture.Vae = null;
        Assert.Contains(picture.Problems(), p => p.Contains("VAE"));
        picture = QwenPicture();
        picture.Loras = [new LoraUse("a.safetensors")];
        Assert.Contains(picture.Problems(), p => p.Contains("LoRAs"));
        picture = QwenPicture();
        picture.Kind = PictureModelKind.Sdxl;
        Assert.Contains(picture.Problems(), p => p.Contains("text encoder"));
    }

    [Fact]
    public async Task The_rebuilt_table_keeps_the_image_last_and_the_preview_before_it()
    {
        var paths = Install("a");
        await Use(paths, null, _ => Task.CompletedTask);
        var columns = Columns(paths, null);
        Assert.Equal(["Kind", "TextEncoder", "FlowShift", "Preview", "Image"], columns.TakeLast(5));
    }

    /// <summary>
    /// A database from M32 (its last migration, <c>ClonedVoices</c>) with SDXL pictures is upgraded with every picture
    /// as it was (an SDXL picture, drawn again by the same request), ids going on where they stopped, the triggers back,
    /// and nothing of the old table's pages left readable; plain and locked.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_database_from_M32_is_upgraded_with_its_pictures_as_they_were(bool locked)
    {
        var paths = Install(locked ? "locked" : "plain");
        byte[]? key = null;
        if (locked)
        {
            var made = LockFile.Create("pw", Rounds);
            made.File.Write(paths.LockFile);
            key = made.DatabaseKey;
        }
        await using (var services = Open(paths, key))
        {
            await using var db = await services.GetRequiredService<IDbContextFactory<DogDbContext>>().CreateDbContextAsync();
            await db.GetService<IMigrator>().MigrateAsync("20261123154203_ClonedVoices");
            for (var i = 1; i <= 3; i++)
            {
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO Pictures (OwnerKind, OwnerId, ImageWidth, ImageHeight, ImageBytes, Checkpoint, Vae, Prediction, Prompt, NegativePrompt, " +
                    "Width, Height, Seed, Steps, Sampler, Scheduler, Guidance, ClipSkip, Loras, Hires, CreatedAt, Preview, Image) VALUES " +
                    "('images', 0, 832, 1216, {0}, 'nova.safetensors', NULL, 0, {1}, 'lowres', 832, 1216, {2}, 28, 'euler', NULL, 5.5, 2, " +
                    "'[{{\"Path\":\"ink.safetensors\",\"Strength\":0.8}}]', NULL, '2026-11-29 10:00:00', NULL, {3})",
                    Result(i).Images[0].Length, $"1girl, {Marker}{i}", 4000 + i, Result(i).Images[0]);
            }
            await db.Database.ExecuteSqlRawAsync("DELETE FROM Pictures WHERE Id = 3");
        }
        SqliteConnection.ClearAllPools();

        await Use(paths, key, async s =>
        {
            var store = s.GetRequiredService<IPictureStore>();
            var pictures = (await store.ListAsync(PictureOwners.Images, PictureOwners.ImagesOwner)).OrderBy(p => p.Id).ToList();
            Assert.Equal([1L, 2L], pictures.Select(p => p.Id));
            foreach (var p in pictures)
            {
                Assert.Equal((PictureModelKind.Sdxl, (string?)null, (double?)null), (p.Kind, p.TextEncoder, p.FlowShift));
                Assert.Equal(Result((int)p.Id).Images[0], await store.ImageAsync(p.Id));
                var expected = new ImageRequest($"1girl, {Marker}{p.Id}", "lowres", 832, 1216, 4000 + p.Id, 28, "euler", null, 5.5, 2,
                    [new LoraUse("ink.safetensors", 0.8)]).ForKeeping();
                Assert.Equal(SdApi.Body(expected, expected.Seed).ToJsonString(), SdApi.Body(p.ToRequest(), p.Seed).ToJsonString());
            }
            // Ids go on where they stopped: the removed third is never given again.
            var next = await store.AddAsync(QwenPicture());
            Assert.Equal(4, next.Id);
            Assert.Equal(PictureModelKind.QwenImage, (await store.GetAsync(next.Id))!.Kind);
        });
        Assert.Equal(["Kind", "TextEncoder", "FlowShift", "Preview", "Image"], Columns(paths, key).TakeLast(5));
        // The triggers are back on the three tables.
        var triggers = Convert.ToInt64(new Func<object?>(() =>
        {
            using var db = new SqliteConnection(DatabaseLock.ConnectionString(paths.DatabaseFile, key));
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'Pictures_%_ad'";
            return command.ExecuteScalar();
        })());
        Assert.Equal(3, triggers);
        SqliteConnection.ClearAllPools();
        // The removed picture's bytes and prompt are gone from the file, and a locked file holds nothing readable.
        var bytes = File.ReadAllBytes(paths.DatabaseFile);
        Assert.Equal(-1, bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Marker + "3")));
        if (locked) Assert.Equal(-1, bytes.AsSpan().IndexOf(ImageMarker));
        // Plain: the two old pictures and the new one, once each (the old table's pages were given back wiped).
        else Assert.Equal(3, Count(bytes, ImageMarker));
    }

    private static int Count(byte[] haystack, byte[] needle)
    {
        var n = 0;
        for (var i = haystack.AsSpan().IndexOf(needle); i >= 0;)
        {
            n++;
            var next = haystack.AsSpan(i + 1).IndexOf(needle);
            i = next < 0 ? -1 : i + 1 + next;
        }
        return n;
    }
}

/// <summary>
/// A picture of a kind that fills the card goes the way a clip does (M33 step 2): the chat model is always set aside,
/// every guest leaves, none comes on meanwhile, and the engine is told what of the card it may use.
/// </summary>
public class PictureKindCardTests
{
    private const long Gb = FakeCard.Gb;
    private static readonly ImageModel Qwen = PictureKinds.ModelFor(@"D:\m\image", PictureKinds.QwenImage);
    private static readonly ImageRequest Picture = PictureKinds.QwenImage.Request("A poster that says \"HELLO\".", PictureShape.Tall) with { Steps = 3 };

    private sealed class Rig
    {
        public List<string> Events { get; } = [];
        public FakeChatModel Chat { get; }
        public FakeImageEngine Images { get; }
        public FakeCard Card { get; }
        public CardDoor Door { get; } = new();
        public DoorGuest Guest { get; }
        public CardCoordinator Coordinator { get; }
        public List<string> Notes { get; } = [];

        public Rig(bool chatLoaded = true, long chatBytes = 8 * Gb)
        {
            Chat = new FakeChatModel { Events = Events };
            if (chatLoaded) Chat.Loaded();
            Images = new FakeImageEngine { Events = Events };
            Card = new FakeCard(Chat, Images) { ChatBytes = chatBytes, PictureBytes = 20 * Gb, FreeRam = 40 * Gb };
            Guest = new DoorGuest("the document search model", Door) { Events = Events };
            Coordinator = new CardCoordinator(Images, Chat, Card, _ => 0, [Guest], door: Door) { PollInterval = TimeSpan.FromMilliseconds(5) };
            Coordinator.Noted += Notes.Add;
        }

        public async Task<Rig> ChosenAsync()
        {
            await Coordinator.LoadAsync(Qwen);
            return this;
        }

        public string Order() { lock (Events) return string.Join(" ", Events); }
    }

    [Fact]
    public async Task The_chat_model_is_set_aside_even_when_an_sdxl_rule_would_keep_it()
    {
        // 8 GB of chat model and 15 GB free: an SDXL picture would have kept it.
        var rig = await new Rig().ChosenAsync();
        await rig.Coordinator.DrawAsync(Picture);
        Assert.Equal("rest draw drawn", rig.Order());
        Assert.True(rig.Chat.IsResting);
        Assert.Equal(CardChoice.SetChatAside, rig.Coordinator.LastDecision!.Choice);
        // Nothing else on the card: the engine measures for itself, with its reserve (as the trial ran it).
        Assert.Equal([(double?)null], rig.Images.Plans);
    }

    [Fact]
    public async Task Another_program_on_the_card_gets_the_engine_a_plan_and_too_much_of_one_is_refused_before_anything_moves()
    {
        var rig = await new Rig(chatLoaded: false).ChosenAsync();
        rig.Card.Other = 6 * Gb;
        await rig.Coordinator.DrawAsync(Picture);
        Assert.Equal([(double?)15.0], rig.Images.Plans);
        Assert.Contains(rig.Notes, n => n.Contains("plan with 15.0 GB", StringComparison.Ordinal));

        // With the engine running its own model, what it holds counts as room: the next picture keeps that plan.
        await rig.Coordinator.DrawAsync(Picture);
        Assert.Equal([(double?)15.0, 15.0], rig.Images.Plans);

        // 10 GB held by another program leaves 14: under the smallest plan (12 GB and the 3 GB reserve).
        var crowded = await new Rig().ChosenAsync();
        crowded.Card.Other = 10 * Gb;
        var refused = await Assert.ThrowsAsync<ImageEngineException>(() => crowded.Coordinator.DrawAsync(Picture));
        Assert.Contains("Another program is using the graphics card", refused.Message);
        Assert.Equal("", crowded.Order());
        // Refused before the engine was asked: nothing is on the card, so the door is not held.
        Assert.False(crowded.Door.IsClosed);
        Assert.False(crowded.Coordinator.HoldsDoorForKind);
        Assert.True(crowded.Chat.IsLoaded);
        Assert.Empty(crowded.Images.Plans);
    }

    /// <summary>
    /// The early refusal cannot see what a guest holds (the reading has no sum for it), so while one is on the card the
    /// guest is let go first and the card measured after decides.
    /// </summary>
    [Fact]
    public async Task With_a_guest_on_the_card_the_refusal_waits_until_the_guest_has_left()
    {
        var rig = await new Rig(chatLoaded: false).ChosenAsync();
        rig.Guest.Use();
        rig.Card.Other = 10 * Gb;
        var refused = await Assert.ThrowsAsync<ImageEngineException>(() => rig.Coordinator.DrawAsync(Picture));
        Assert.Contains("after DOG.ai made room", refused.Message);
        Assert.Contains("let-go", rig.Order());
        Assert.Empty(rig.Images.Plans);
    }

    [Fact]
    public async Task Too_little_ram_is_refused_in_words_and_a_smaller_plan_needs_more()
    {
        var memory = PictureKinds.QwenImage.Memory;
        var rig = await new Rig(chatLoaded: false).ChosenAsync();
        rig.Card.FreeRam = memory.LeastFreeRamBytes - Gb;
        var refused = await Assert.ThrowsAsync<ImageEngineException>(() => rig.Coordinator.DrawAsync(Picture));
        Assert.Contains("free memory (RAM)", refused.Message);
        Assert.Empty(rig.Images.Plans);

        rig.Card.FreeRam = memory.LeastFreeRamBytes + Gb / 2;
        await rig.Coordinator.DrawAsync(Picture);
        Assert.Single(rig.Images.Plans);

        // A plan needs more: beside another program the same RAM is refused, with the program named as the reason.
        rig.Card.Other = 6 * Gb;
        refused = await Assert.ThrowsAsync<ImageEngineException>(() => rig.Coordinator.DrawAsync(Picture));
        Assert.Contains("Another program is using", refused.Message);
        rig.Card.FreeRam = memory.PlanRamBytes;
        await rig.Coordinator.DrawAsync(Picture);
        Assert.Equal(2, rig.Images.Plans.Count);
        Assert.True(memory.RamNeedFor(15.0) > memory.RamNeedFor(null));
    }

    [Fact]
    public async Task Every_guest_leaves_and_none_comes_on_while_the_picture_is_drawn()
    {
        var rig = await new Rig(chatLoaded: false).ChosenAsync();
        rig.Guest.Use();
        Assert.True(rig.Guest.HoldsMemory);
        rig.Images.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drawing = rig.Coordinator.DrawAsync(Picture);
        await rig.Images.Held.Task;
        Assert.False(rig.Guest.HoldsMemory);
        Assert.True(rig.Door.IsClosed);
        // Needed meanwhile, it runs on the processor.
        rig.Guest.Use();
        Assert.True(rig.Guest.OnProcessor);
        rig.Images.Hold.SetResult();
        await drawing;
        // M33 step 4: the door stays closed while the idle engine still holds the model on the card, and opens when it lets go.
        Assert.True(rig.Door.IsClosed);
        Assert.True(rig.Coordinator.HoldsDoorForKind);
        Assert.Equal("Qwen-Image-2512", rig.Door.PictureHolder);
        await rig.Coordinator.ReleaseAsync();
        Assert.False(rig.Door.IsClosed);
        Assert.False(rig.Coordinator.HoldsDoorForKind);
        Assert.Contains(rig.Notes, n => n.Contains("let Qwen-Image-2512 go", StringComparison.Ordinal));
        Assert.StartsWith("guest-card let-go draw guest-processor drawn", rig.Order());
    }

    [Fact]
    public async Task What_the_kind_does_not_take_is_refused_before_the_chat_model_is_moved()
    {
        var rig = await new Rig().ChosenAsync();
        await Assert.ThrowsAsync<ImageEngineException>(() => rig.Coordinator.DrawAsync(Picture with { Loras = [new LoraUse("a.safetensors")] }));
        await Assert.ThrowsAsync<ImageEngineException>(() => rig.Coordinator.DrawAsync(Picture with { Hires = new HiresFix(1.5, 2, 0.3) }));
        Assert.True(rig.Chat.IsLoaded);
        Assert.Equal("", rig.Order());
    }

    [Fact]
    public void Plans_follow_what_is_free_and_a_plan_restarts_the_engine_only_when_it_is_tighter()
    {
        var m = PictureKinds.QwenImage.Memory;
        Assert.Null(m.PlanFor(22 * Gb));
        Assert.Null(m.PlanFor(21 * Gb));
        Assert.Equal(15.9, m.PlanFor((long)(18.95 * Gb)));
        Assert.True(m.RoomEnough(15 * Gb));
        Assert.False(m.RoomEnough((long)(14.8 * Gb)));
        Assert.Equal("-3", m.PlanText(null));
        Assert.Equal("12.4", m.PlanText(12.4));
        Assert.True(ImageServer.Tighter(14, null));
        Assert.True(ImageServer.Tighter(14, 15));
        Assert.False(ImageServer.Tighter(14.6, 15));
        Assert.False(ImageServer.Tighter(null, 15));
        Assert.False(ImageServer.Tighter(null, null));
        Assert.Contains("12.4", ImageServer.Arguments(Qwen, 1, "b.html", 12.4));
        Assert.Equal("-3", ImageServer.Arguments(Qwen, 1, "b.html")[^1]);
    }
}
