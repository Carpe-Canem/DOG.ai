using System.Text;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Text;
using DogAI.Core.Video;
using DogAI.Engine;
using DogAI.Engine.Images;
using DogAI.Hub;

namespace DogAI.Tests;

/// <summary>
/// The picture model kinds in the Models section (M33 step 3): the table's five entries, their downloads as one set each,
/// what is found in their folders (arriving included), deleting a set, the fit line, and choosing a kind in Settings
/// without any SDXL place drawing with it.
/// </summary>
public class PictureKindModelsTests
{
    private const long Gb = 1L << 30;

    // ---- The table ----

    [Fact]
    public void Every_kind_has_its_own_folder_and_pinned_files_and_the_default_comes_first()
    {
        Assert.Same(PictureKinds.QwenImage, PictureKinds.Default);
        Assert.Same(PictureKinds.QwenImage, PictureKinds.All[0]);
        Assert.False(PictureKinds.Default.Optional);
        Assert.Equal(["z-image-turbo", "qwen-image-2-1", "flux2-klein-4b", "flux2-klein-9b"], PictureKinds.Optionals.Select(k => k.Id));
        Assert.Equal(PictureKinds.All.Count, PictureKinds.All.Select(k => k.Kind).Distinct().Count());
        Assert.Equal(PictureKinds.All.Count, PictureKinds.All.Select(k => k.Folder.ToLowerInvariant()).Distinct().Count());
        // A kind's folder is never one of the SDXL folders, the tags folder or another kind's.
        foreach (var kind in PictureKinds.All)
        {
            Assert.DoesNotContain(kind.Folder, new[] { ImageFolders.Checkpoints, ImageFolders.Loras, ImageFolders.Vae, ImageFolders.Upscalers, "tags" });
            Assert.Equal([PictureFileRole.Model, PictureFileRole.TextEncoder, PictureFileRole.Vae], kind.Files.Select(f => f.Role));
            Assert.Equal(3, kind.Files.Select(f => f.FileName.ToLowerInvariant()).Distinct().Count());
            Assert.All(kind.Files, f =>
            {
                Assert.Matches("^[0-9a-f]{64}$", f.Sha256);
                Assert.True(f.Bytes > 0);
                Assert.False(f.FileName.Contains('/') || f.FileName.Contains('\\'));
                Assert.Contains(Path.GetExtension(f.FileName), f.Extensions);
                Assert.False(string.IsNullOrWhiteSpace(f.Licence));
            });
            Assert.Same(kind, PictureKinds.ById(kind.Id));
            // The id is in element ids and selectors (#kind-<id>-download): letters, digits and dashes only.
            Assert.Matches("^[a-z0-9-]+$", kind.Id);
            Assert.Same(kind, PictureKinds.Of(kind.Kind));
            Assert.False(kind.Takes.Loras || kind.Takes.Hires || kind.Takes.ClipSkip);
            Assert.True(kind.Memory.FillsCard);
            Assert.False(string.IsNullOrWhiteSpace(kind.Blurb));
        }
        // Only klein 9B's model is gated; the research and non-commercial licences are said beside the button.
        Assert.Equal(["flux2-klein-9b"], PictureKinds.All.Where(k => k.Gated).Select(k => k.Id));
        Assert.Equal(["qwen-image-2-1", "flux2-klein-9b"], PictureKinds.All.Where(k => k.LicenceWarning is not null).Select(k => k.Id));
        Assert.Contains("research or evaluation only", PictureKinds.QwenImage21.LicenceWarning);
        // The trial's counts, as they were: klein was not counted.
        Assert.Contains("20 of 20", PictureKinds.QwenImage.Counts);
        Assert.Contains("3 of 20", PictureKinds.ZImageTurbo.Counts);
        Assert.Contains("15 of 20", PictureKinds.QwenImage21.Counts);
        Assert.Null(PictureKinds.Flux2Klein4B.Counts);
        Assert.Null(PictureKinds.Flux2Klein9B.Counts);
    }

    /// <summary>Each optional kind's start switches, whole: SDXL's common ones, its three files with their switches, the reserve last.</summary>
    [Theory]
    [InlineData("z-image-turbo", "z_image_turbo-Q8_0.gguf", "Qwen3-4B-Instruct-2507-Q8_0.gguf", "ae.safetensors")]
    [InlineData("qwen-image-2-1", "qwen_image_2.1-Q8_0.gguf", "Qwen3VL-8B-Instruct-Q8_0.gguf", "qwen_image_2.1_vae_bf16.safetensors")]
    [InlineData("flux2-klein-4b", "flux-2-klein-4b-Q8_0.gguf", "Qwen3-4B-Q8_0.gguf", "flux2-vae.safetensors")]
    [InlineData("flux2-klein-9b", "flux-2-klein-9b.safetensors", "Qwen3-8B-Q8_0.gguf", "flux2-vae.safetensors")]
    public void Each_optional_kinds_start_switches_are_pinned(string id, string model, string encoder, string vae)
    {
        var kind = PictureKinds.ById(id)!;
        var folder = @"D:\m\image\" + kind.Folder + @"\";
        Assert.Equal(
        [
            "--listen-ip", "127.0.0.1", "--listen-port", "41234",
            "--serve-html-path", @"D:\e\dogai-blank.html",
            "--completed-ttl-seconds", "60",
            "--disable-image-metadata",
            "--diffusion-model", folder + model,
            "--llm", folder + encoder,
            "--vae", folder + vae,
            "--max-vram", "-3",
        ], ImageServer.Arguments(PictureKinds.ModelFor(@"D:\m\image", kind), 41234, @"D:\e\dogai-blank.html"));
        Assert.Equal(["--max-vram", "12.0"], ImageServer.Arguments(PictureKinds.ModelFor(@"D:\m\image", kind), 41234, @"D:\e\dogai-blank.html", 12.0).TakeLast(2));
    }

    /// <summary>Each optional kind's request body, whole: its page's steps and guidance, no flow shift, no negative words, no LoRAs.</summary>
    [Theory]
    [InlineData("z-image-turbo", 8, "1")]
    [InlineData("qwen-image-2-1", 20, "6")]
    [InlineData("flux2-klein-4b", 4, "1")]
    [InlineData("flux2-klein-9b", 4, "1")]
    public void Each_optional_kinds_request_body_is_pinned(string id, int steps, string guidance)
    {
        var kind = PictureKinds.ById(id)!;
        var request = kind.Request("A sign that says \"OPEN\".", PictureShape.Wide, 7).ForKeeping();
        Assert.Empty(request.Problems());
        Assert.Empty(kind.Problems(request));
        Assert.Equal(
            "{\"prompt\":\"A sign that says \\u0022OPEN\\u0022.\",\"negative_prompt\":\"\",\"width\":1216,\"height\":832," +
            "\"seed\":7,\"batch_count\":1," +
            $"\"sample_params\":{{\"sample_method\":\"euler\",\"sample_steps\":{steps},\"guidance\":{{\"txt_cfg\":{guidance}}}}}," +
            "\"output_format\":\"webp\",\"embed_image_metadata\":false,\"lora\":[],\"preview\":\"none\",\"preview_interval\":3," +
            "\"output_compression\":90}",
            SdApi.Body(request, 7).ToJsonString());
    }

    // ---- Telling the files by their headers ----

    /// <summary>A GGUF with no metadata and the tensors given (name, dimensions as the file lists them), as leejet's picture GGUFs are.</summary>
    internal static void WriteTensorGguf(string path, params (string Name, long[] Dims)[] tensors)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var w = new BinaryWriter(File.Create(path), Encoding.UTF8);
        void Str(string s) { var b = Encoding.UTF8.GetBytes(s); w.Write((ulong)b.Length); w.Write(b); }
        w.Write(Encoding.ASCII.GetBytes("GGUF"));
        w.Write(3u);
        w.Write((ulong)tensors.Length);
        w.Write(0UL);
        ulong offset = 0;
        foreach (var (name, dims) in tensors)
        {
            Str(name);
            w.Write((uint)dims.Length);
            foreach (var d in dims) w.Write((ulong)d);
            w.Write(0u);
            w.Write(offset);
            offset += 64;
        }
        w.Write(new byte[64 * Math.Max(1, tensors.Length)]);
    }

    [Fact]
    public void Picture_ggufs_without_metadata_are_told_by_one_tensors_shape()
    {
        var root = Path.Combine(Path.GetTempPath(), "dogai-kindsign-" + Guid.NewGuid().ToString("N"));
        try
        {
            var image = Path.Combine(root, "image");
            var z = PictureKinds.ZImageTurbo;
            var q21 = PictureKinds.QwenImage21;
            var k4 = PictureKinds.Flux2Klein4B;
            WriteTensorGguf(Path.Combine(image, z.Folder, z.File(PictureFileRole.Model).FileName), ("x_embedder.weight", [64, 3840]), ("cap_embedder.1.weight", [2560, 3840]));
            WriteTensorGguf(Path.Combine(image, q21.Folder, q21.File(PictureFileRole.Model).FileName), ("img_in.weight", [64, 4096]));
            // Qwen-Image-2512's own tensor shape, named as 2.1's file: not 2.1's model.
            WriteTensorGguf(Path.Combine(image, k4.Folder, k4.File(PictureFileRole.Model).FileName), ("img_in.weight", [64, 3072]));
            Assert.Equal(PictureKindFileState.Ready, PictureKindLibrary.Look(image, z).Files[0].State);
            Assert.Equal(PictureKindFileState.Ready, PictureKindLibrary.Look(image, q21).Files[0].State);
            Assert.Equal(PictureKindFileState.Wrong, PictureKindLibrary.Look(image, k4).Files[0].State);
            Assert.Null(PictureKinds.GgufProblem(z.File(PictureFileRole.Model), null, null, n => n == "cap_embedder.1.weight" ? [2560, 3840] : null));
            Assert.NotNull(PictureKinds.GgufProblem(z.File(PictureFileRole.Model), null, null, _ => null));
            Assert.NotNull(PictureKinds.GgufProblem(q21.File(PictureFileRole.Model), "qwen_image", null, n => n == "img_in.weight" ? [64, 3072] : null));
            // Qwen-Image-2512's sign is still its architecture: a file without one is not its model.
            Assert.NotNull(PictureKinds.GgufProblem(PictureKinds.QwenImage.File(PictureFileRole.Model), null, null, n => n == "img_in.weight" ? [64, 4096] : null));
            // The encoders by architecture and width: Z-Image's and klein 4B's are both Qwen3 4B (2,560 wide), klein 9B's Qwen3 8B.
            Assert.Null(PictureKinds.GgufProblem(z.File(PictureFileRole.TextEncoder), "qwen3", 2560));
            Assert.Null(PictureKinds.GgufProblem(k4.File(PictureFileRole.TextEncoder), "qwen3", 2560));
            Assert.NotNull(PictureKinds.GgufProblem(PictureKinds.Flux2Klein9B.File(PictureFileRole.TextEncoder), "qwen3", 2560));
            Assert.Null(PictureKinds.GgufProblem(q21.File(PictureFileRole.TextEncoder), "qwen3vl", 4096));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public void Klein_9b_is_told_by_its_safetensors_header_and_every_vae_only_by_its_pin()
    {
        var model = PictureKinds.Flux2Klein9B.File(PictureFileRole.Model);
        var tensors = new Dictionary<string, long[]> { ["txt_in.weight"] = [4096, 12288], ["img_in.weight"] = [4096, 128], ["double_blocks.0.x"] = [1] };
        Assert.Null(PictureKinds.SafetensorsProblem(model, new SafetensorsHeader(tensors, new Dictionary<string, string>())));
        tensors["txt_in.weight"] = [3072, 7680];
        Assert.NotNull(PictureKinds.SafetensorsProblem(model, new SafetensorsHeader(tensors, new Dictionary<string, string>())));
        tensors["txt_in.weight"] = [4096, 12288];
        tensors["model.diffusion_model.x"] = [1];
        Assert.NotNull(PictureKinds.SafetensorsProblem(model, new SafetensorsHeader(tensors, new Dictionary<string, string>())));
        Assert.All(PictureKinds.All, k => Assert.True(k.File(PictureFileRole.Vae).Sign.PinnedOnly));
    }

    // ---- What is in a kind's folder, and deleting it ----

    [Fact]
    public void A_download_on_its_way_shows_its_files_arriving_and_delete_takes_only_the_sets_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "dogai-kindset-" + Guid.NewGuid().ToString("N"));
        try
        {
            var image = Path.Combine(root, "image");
            var kind = PictureKinds.QwenImage;
            var none = PictureKindLibrary.Look(image, kind);
            Assert.Equal("none", none.State);
            Assert.Equal([PictureFileRole.Model, PictureFileRole.TextEncoder, PictureFileRole.Vae], none.ToDownload);
            Assert.Equal("Download", PictureKindDownloads.DownloadLabel(none));

            var arriving = PictureKindLibrary.Look(image, kind, [PictureFileRole.Model, PictureFileRole.Vae]);
            Assert.Equal("arriving", arriving.State);
            Assert.Equal([PictureFileRole.TextEncoder], arriving.ToDownload);
            Assert.Equal(PictureKindFileState.Arriving, arriving.Files[0].State);

            var folder = PictureKindLibrary.FolderOf(image, kind);
            VideoModelsTests.WriteGguf(Path.Combine(folder, kind.File(PictureFileRole.TextEncoder).FileName),
                ("general.architecture", "qwen2vl"), ("qwen2vl.embedding_length", 3584u));
            File.WriteAllBytes(Path.Combine(folder, kind.File(PictureFileRole.Model).FileName + ".part"), new byte[16]);
            File.WriteAllBytes(Path.Combine(folder, "owners-notes.txt"), new byte[3]);
            var some = PictureKindLibrary.Look(image, kind);
            Assert.Equal("incomplete", some.State);
            Assert.True(some.AnyThere);
            Assert.Equal("Download the 2 missing files", PictureKindDownloads.DownloadLabel(some));
            Assert.Contains("diffusion model and vae are missing", PictureKindDownloads.StateLine(some));

            Assert.Null(PictureKindLibrary.DeleteSet(image, kind));
            Assert.Equal("none", PictureKindLibrary.Look(image, kind).State);
            Assert.False(File.Exists(Path.Combine(folder, kind.File(PictureFileRole.Model).FileName + ".part")));
            // A file the table does not name stays, and so does the folder that holds it.
            Assert.True(File.Exists(Path.Combine(folder, "owners-notes.txt")));
            File.Delete(Path.Combine(folder, "owners-notes.txt"));
            PictureKindLibrary.Ensure(image, kind);
            Assert.Null(PictureKindLibrary.DeleteSet(image, kind));
            Assert.False(Directory.Exists(folder));
            Assert.Empty(PictureKindLibrary.Ready(image));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    // ---- Downloads ----

    private static IReadOnlyDictionary<string, IReadOnlyList<RemoteFile>> Listings(PictureKind kind, Func<PictureKindFile, string?>? sha = null, Func<PictureKindFile, long>? size = null) =>
        kind.Files.GroupBy(f => f.Repo).ToDictionary(g => g.Key, g => (IReadOnlyList<RemoteFile>)[.. g.Select(f => new RemoteFile(f.RepoPath, size?.Invoke(f) ?? f.Bytes, sha is null ? f.Sha256 : sha(f)))]);

    [Fact]
    public void A_sets_download_is_one_job_into_its_folder_with_every_part_pinned()
    {
        var kind = PictureKinds.QwenImage;
        var all = kind.Files.Select(f => f.Role).ToList();
        Assert.Equal(["unsloth/Qwen-Image-2512-GGUF", "mradermacher/Qwen2.5-VL-7B-Instruct-GGUF", "Comfy-Org/Qwen-Image_ComfyUI"], PictureKindDownloadJobs.ReposFor(kind, all));
        var job = PictureKindDownloadJobs.Build(@"D:\m\image", kind, all, Listings(kind));
        Assert.Equal(PictureKindDownloads.UseCase, job.UseCase);
        Assert.Equal(@"D:\m\image\qwen-image", job.Folder);
        Assert.Equal(kind.Files.Select(f => f.FileName), job.Parts.Select(p => p.FileName));
        Assert.All(job.Parts.Zip(kind.Files), p =>
        {
            Assert.Equal(p.Second.Sha256, p.First.Sha256);
            Assert.Equal(p.Second.Bytes, p.First.Size);
            Assert.Equal(HuggingFaceClient.ResolveUrl(p.Second.Repo, p.Second.RepoPath), p.First.Url);
        });
        Assert.Equal("Qwen-Image-2512 (pictures)", job.Title);

        // Only what is missing.
        var one = PictureKindDownloadJobs.Build(@"D:\m\image", kind, [PictureFileRole.Vae], Listings(kind));
        Assert.Equal(["qwen_image_vae.safetensors"], one.Parts.Select(p => p.FileName));

        // A file that changed on Hugging Face, or is gone, is refused before anything is fetched.
        var changed = Assert.Throws<DownloadRefusedException>(() => PictureKindDownloadJobs.Build(@"D:\m\image", kind, all, Listings(kind, sha: f => f.Role == PictureFileRole.TextEncoder ? new string('0', 64) : f.Sha256)));
        Assert.Contains("has changed on Hugging Face", changed.Message);
        Assert.Throws<DownloadRefusedException>(() => PictureKindDownloadJobs.Build(@"D:\m\image", kind, all, Listings(kind, size: f => f.Bytes + 1)));
        Assert.Contains("no longer on Hugging Face", Assert.Throws<DownloadRefusedException>(() =>
            PictureKindDownloadJobs.Build(@"D:\m\image", kind, all, new Dictionary<string, IReadOnlyList<RemoteFile>>())).Message);
        // A hidden checksum is taken only from a gated repository.
        Assert.Throws<DownloadRefusedException>(() => PictureKindDownloadJobs.Build(@"D:\m\image", kind, all, Listings(kind, sha: _ => null)));
        Assert.Throws<DownloadRefusedException>(() => PictureKindDownloadJobs.Build(@"D:\m\image", kind, [], Listings(kind)));
    }

    [Fact]
    public void Klein_9b_from_its_gated_repository_is_checked_by_size_first_and_by_its_pin_once_it_arrives()
    {
        var kind = PictureKinds.Flux2Klein9B;
        var all = kind.Files.Select(f => f.Role).ToList();
        // Its VAE comes from the Apache 2.0 klein 4B repository (Comfy-Org's klein 9B one is non-commercial as a whole).
        Assert.Equal("Comfy-Org/Flux-2-Klein-4B", kind.File(PictureFileRole.Vae).Repo);
        Assert.Equal((PictureKinds.Flux2Klein4B.File(PictureFileRole.Vae).RepoPath, PictureKinds.Flux2Klein4B.File(PictureFileRole.Vae).Sha256),
            (kind.File(PictureFileRole.Vae).RepoPath, kind.File(PictureFileRole.Vae).Sha256));
        var masked = Listings(kind, sha: f => f.Gated ? new string('*', 64) : f.Sha256);
        var job = PictureKindDownloadJobs.Build(@"D:\m\image", kind, all, masked);
        Assert.Equal(kind.File(PictureFileRole.Model).Sha256, job.Parts[0].Sha256);
        Assert.Equal("0975d6b77b5f510b99547d6724a208e36527df654e8f6134f59ece3f9f30da58", job.Parts[0].Sha256);
        Assert.Throws<DownloadRefusedException>(() => PictureKindDownloadJobs.Build(@"D:\m\image", kind, all, Listings(kind, sha: f => f.Gated ? new string('*', 64) : f.Sha256, size: f => f.Gated ? f.Bytes - 1 : f.Bytes)));
        // The encoder's repository is not gated: a hidden checksum there is refused.
        Assert.Throws<DownloadRefusedException>(() => PictureKindDownloadJobs.Build(@"D:\m\image", kind, all, Listings(kind, sha: _ => new string('*', 64))));
    }

    [Fact]
    public void Arriving_files_and_an_unfinished_job_are_told_per_kind_and_a_failed_job_brings_nothing()
    {
        var kind = PictureKinds.QwenImage;
        var job = PictureKindDownloadJobs.Build(@"D:\m\image", kind, [PictureFileRole.Model, PictureFileRole.Vae], Listings(kind));
        job.Parts[1].Done = true;
        List<DownloadJob> jobs = [job];
        Assert.Equal([PictureFileRole.Model], PictureKindDownloadJobs.Arriving(jobs, @"D:\m\image", kind));
        Assert.Same(job, PictureKindDownloadJobs.Unfinished(jobs, @"D:\m\image", kind));
        // Another kind's folder, or another models folder, is not this job's.
        Assert.Empty(PictureKindDownloadJobs.Arriving(jobs, @"D:\m\image", PictureKinds.ZImageTurbo));
        Assert.Null(PictureKindDownloadJobs.Unfinished(jobs, @"D:\other\image", kind));
        job.Status = DownloadStatus.Failed;
        Assert.Empty(PictureKindDownloadJobs.Arriving(jobs, @"D:\m\image", kind));
        Assert.Same(job, PictureKindDownloadJobs.Unfinished(jobs, @"D:\m\image", kind));
        job.Status = DownloadStatus.Done;
        Assert.Null(PictureKindDownloadJobs.Unfinished(jobs, @"D:\m\image", kind));
    }

    /// <summary>A finished set is no chat model: the app's download handler has its own empty branch for it.</summary>
    [Fact]
    public void A_finished_set_makes_no_chat_model_record()
    {
        var app = File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.App", "App.xaml.cs"));
        Assert.Contains("else if (job.UseCase == DogAI.Core.Images.PictureKindDownloads.UseCase) { }", app);
    }

    // ---- The fit line ----

    [Fact]
    public void A_kind_is_offered_on_a_card_that_holds_its_smallest_plan_and_a_card_under_24_gb_is_told_it_was_not_tried()
    {
        var kind = PictureKinds.QwenImage;
        Assert.False(PictureKindDownloads.Offered(kind, null));
        Assert.Contains("No graphics card was found", PictureKindDownloads.FitText(kind, null));
        Assert.False(PictureKindDownloads.Offered(kind, 12_276L << 20));
        Assert.Contains("Requires a graphics card with 16 GB or more", PictureKindDownloads.FitText(kind, 12_276L << 20));
        // A 16 GB card reports a little under 16 GB.
        Assert.True(PictureKindDownloads.Offered(kind, 16_376L << 20));
        Assert.Contains("hasn’t been tried on a graphics card of this size", PictureKindDownloads.FitText(kind, 16_376L << 20));
        Assert.Contains("31.5 GB", PictureKindDownloads.FitText(kind, 16_376L << 20));
        // This PC's 4090.
        Assert.True(PictureKindDownloads.Offered(kind, 24_564L << 20));
        Assert.True(PictureKindDownloads.WholeCard(kind, 24_564L << 20));
        Assert.Equal("Fits this PC. DOG.ai sets the chat model aside for each picture. While it draws, it requires 14.5 GB of free memory (RAM).",
            PictureKindDownloads.FitText(kind, 24_564L << 20));
    }

    // ---- Choosing a kind ----

    [Fact]
    public async Task Choosing_a_kind_keeps_the_checkpoint_for_every_sdxl_place_and_is_saved()
    {
        var docs = new MemoryDocuments();
        var catalog = new ImageModelCatalog(docs);
        await catalog.ChooseAsync("nova.safetensors");
        await catalog.ChooseKindAsync(PictureKinds.QwenImage);
        // Every SDXL place still gets the checkpoint (or the first one, picked automatically).
        Assert.Equal("nova.safetensors", catalog.Chosen);
        Assert.Equal("nova.safetensors", catalog.ChosenAmong(["a.safetensors", "nova.safetensors"]));
        Assert.Equal("a.safetensors", catalog.ChosenAmong(["a.safetensors"]));
        Assert.Same(PictureKinds.QwenImage, catalog.ChosenKind);
        // Only while its files are ready; never picked by itself.
        Assert.Same(PictureKinds.QwenImage, catalog.ChosenKindAmong([PictureModelKind.QwenImage, PictureModelKind.ZImageTurbo]));
        Assert.Null(catalog.ChosenKindAmong([PictureModelKind.ZImageTurbo]));
        Assert.Null(new ImageModelCatalog(new MemoryDocuments()).ChosenKindAmong([PictureModelKind.QwenImage]));

        var again = new ImageModelCatalog(docs);
        await again.LoadAsync();
        Assert.Same(PictureKinds.QwenImage, again.ChosenKind);
        Assert.Equal("nova.safetensors", again.Chosen);

        // Choosing a checkpoint, or Pick automatically, ends the kind's choice.
        await again.ChooseAsync("a.safetensors");
        Assert.Null(again.ChosenKind);
        await again.ChooseKindAsync(PictureKinds.ZImageTurbo);
        await again.ChooseAsync(null);
        Assert.Null(again.ChosenKind);
        Assert.Null(again.Chosen);
    }

    [Fact]
    public void The_line_under_the_choice_says_what_draws_meanwhile()
    {
        // Since M33 step 5 Images and story and chat pictures draw with the kind; portraits with the checkpoint (ImagesKindTests has the words).
        Assert.Equal("Images, story pictures and chat pictures use Qwen-Image-2512. Portraits use nova_v6.",
            ScreenNames.Plain(PictureKindDownloads.WhereUsed(PictureKinds.QwenImage, "nova_v6")));
        Assert.Contains("Portraits need an SDXL or Anima checkpoint.", PictureKindDownloads.WhereUsed(PictureKinds.QwenImage, null));
    }

    private sealed class MemoryDocuments : IDocumentStore
    {
        private readonly Dictionary<string, string> _docs = [];

        public Task<T?> LoadAsync<T>(string key, CancellationToken ct = default) where T : class =>
            Task.FromResult(_docs.TryGetValue(key, out var json) ? System.Text.Json.JsonSerializer.Deserialize<T>(json) : null);

        public Task SaveAsync<T>(string key, T value, CancellationToken ct = default) where T : class
        {
            _docs[key] = System.Text.Json.JsonSerializer.Serialize(value);
            return Task.CompletedTask;
        }
    }
}
