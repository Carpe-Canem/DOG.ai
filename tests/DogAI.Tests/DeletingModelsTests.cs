using DogAI.Core.Images;
using DogAI.Engine.Images;
using DogAI.Hub;

namespace DogAI.Tests;

/// <summary>
/// Deleting installed models, and a model deleted outside DOG.ai no longer counting as installed (asked for by the owner,
/// 2026-11-30, between M33 and M34). Seen before the fix: a finished download kept in the download list made Recommended
/// say "Installed" after the file was deleted, through DOG.ai's own Delete as well as outside it, and after a restart;
/// the Models page read the disk only when Models opened, so Measure again and another tab changed nothing.
/// </summary>
public sealed class DeletingModelsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dogai-delete-" + Guid.NewGuid().ToString("N"));

    public DeletingModelsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private DownloadJob Job(DownloadStatus status, bool withProjector = false, ArchiveUnpack? unpack = null, params string[] files) => new()
    {
        Repo = "someone/Made-Up-GGUF",
        Title = "Q8_0",
        Folder = _dir,
        WithProjector = withProjector,
        Unpack = unpack,
        Status = status,
        Parts = [.. files.Select(f => new DownloadPart { Url = "https://huggingface.co/x/" + f, FileName = f, Size = 1, Done = status == DownloadStatus.Done })],
    };

    private string Touch(string name)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1]);
        return path;
    }

    [Fact]
    public void A_finished_download_counts_as_installed_only_while_its_files_are_there()
    {
        var file = Touch("model-Q8_0.gguf");
        var job = Job(DownloadStatus.Done, files: "model-Q8_0.gguf");
        Assert.True(DownloadManager.StillThere(job));

        File.Delete(file);
        Assert.False(DownloadManager.StillThere(job));
    }

    [Fact]
    public void Every_part_of_a_split_model_must_be_there()
    {
        Touch("big-00001-of-00002.gguf");
        var job = Job(DownloadStatus.Done, files: ["big-00001-of-00002.gguf", "big-00002-of-00002.gguf"]);
        Assert.False(DownloadManager.StillThere(job));
        Touch("big-00002-of-00002.gguf");
        Assert.True(DownloadManager.StillThere(job));
    }

    [Fact]
    public void A_projector_removed_on_its_own_leaves_the_model_installed()
    {
        Touch("model-Q8_0.gguf");
        var job = Job(DownloadStatus.Done, withProjector: true, files: ["model-Q8_0.gguf", "mmproj-F16.gguf"]);
        Assert.True(DownloadManager.StillThere(job));
    }

    [Fact]
    public void An_unpacked_download_is_there_while_its_folder_is()
    {
        var unpack = new ArchiveUnpack { Into = "voice-pack", Files = ["model.onnx"] };
        var job = Job(DownloadStatus.Done, unpack: unpack, files: "voice-pack.tar.bz2");
        Assert.False(DownloadManager.StillThere(job));
        Directory.CreateDirectory(Path.Combine(_dir, "voice-pack"));
        Assert.True(DownloadManager.StillThere(job));
    }

    /// <summary>
    /// M35 step 3: Anima's downloads need nothing new here. The shared files' job (the text encoder alone when the VAE was
    /// copied) and a pinned checkpoint's job are judged by their folder and files like any other, so after Delete… the
    /// downloads list says "Deleted since it was downloaded".
    /// </summary>
    [Fact]
    public void Animas_finished_downloads_count_only_while_their_files_are_there()
    {
        var image = Path.Combine(_dir, "image");
        var encoder = AnimaFiles.TextEncoder;
        var shared = AnimaDownloadJobs.Build(image, [PictureFileRole.TextEncoder], new Dictionary<string, IReadOnlyList<DogAI.Core.Models.RemoteFile>>
        {
            [encoder.Repo] = [new(encoder.RepoPath, encoder.Bytes, encoder.Sha256)],
        });
        var turbo = ImageDownloads.Anima[0];
        var checkpoint = ImageDownloadJobs.Build(image, turbo, [new(turbo.File, turbo.Bytes, turbo.Sha256)]);
        foreach (var job in new[] { shared, checkpoint })
        {
            job.Status = DownloadStatus.Done;
            Assert.False(DownloadManager.StillThere(job));
            var file = Path.Combine(job.Folder, job.Parts[0].FileName);
            Directory.CreateDirectory(job.Folder);
            File.WriteAllBytes(file, [1]);
            Assert.True(DownloadManager.StillThere(job));
            File.Delete(file);
            Assert.False(DownloadManager.StillThere(job));
        }
        Assert.Equal(Path.Combine(image, AnimaFiles.Folder), shared.Folder);
        Assert.Equal(Path.Combine(image, ImageFolders.Checkpoints), checkpoint.Folder);
    }

    [Fact]
    public void An_unfinished_download_is_never_installed()
    {
        Touch("model-Q8_0.gguf");
        foreach (var status in new[] { DownloadStatus.Queued, DownloadStatus.Running, DownloadStatus.Paused, DownloadStatus.Verifying, DownloadStatus.Failed })
            Assert.False(DownloadManager.StillThere(Job(status, files: "model-Q8_0.gguf")));
    }

    [Fact]
    public void A_picture_file_is_deleted_with_what_its_download_left()
    {
        var root = Path.Combine(_dir, "image");
        var checkpoint = Touch(Path.Combine("image", "checkpoints", "sub", "made-up.safetensors"));
        Touch(Path.Combine("image", "checkpoints", "sub", "made-up.safetensors.part"));
        Touch(Path.Combine("image", "checkpoints", "sub", "made-up.safetensors.part.segments"));
        var other = Touch(Path.Combine("image", "checkpoints", "sub", "other.safetensors"));

        Assert.Null(ImageLibrary.DeleteFile(root, checkpoint));
        Assert.False(File.Exists(checkpoint));
        Assert.False(File.Exists(checkpoint + ".part"));
        Assert.False(File.Exists(checkpoint + ".part.segments"));
        Assert.True(File.Exists(other));
        // Gone already (deleted outside DOG.ai meanwhile): nothing to do, nothing wrong.
        Assert.Null(ImageLibrary.DeleteFile(root, checkpoint));
        // A refused format DOG.ai lists without opening can go too.
        var pickle = Touch(Path.Combine("image", "loras", "old.ckpt"));
        Assert.Null(ImageLibrary.DeleteFile(root, pickle));
        Assert.False(File.Exists(pickle));
    }

    [Fact]
    public void Deleting_a_picture_file_refuses_anything_outside_the_image_folder()
    {
        var root = Path.Combine(_dir, "image");
        Directory.CreateDirectory(root);
        var outside = Touch("elsewhere.safetensors");
        var sneaky = Path.Combine(root, "..", "elsewhere.safetensors");
        var kindFile = Touch(Path.Combine("image", PictureKinds.All[0].Folder, "model.safetensors"));
        var notAModel = Touch(Path.Combine("image", "checkpoints", "notes.txt"));

        Assert.NotNull(ImageLibrary.DeleteFile(root, outside));
        Assert.NotNull(ImageLibrary.DeleteFile(root, sneaky));
        Assert.NotNull(ImageLibrary.DeleteFile(root, kindFile));
        Assert.NotNull(ImageLibrary.DeleteFile(root, notAModel));
        Assert.True(File.Exists(outside));
        Assert.True(File.Exists(kindFile));
        Assert.True(File.Exists(notAModel));
    }

    /// <summary>A data folder with all three engines installed by DOG.ai and their saved downloads.</summary>
    private DogAI.Core.AppPaths Engines()
    {
        var paths = new DogAI.Core.AppPaths(Path.Combine(_dir, "data"));
        Touch(Path.Combine("data", "engine", "llama-server.exe"));
        Touch(Path.Combine("data", "engine", "dogai-engine.txt"));
        Touch(Path.Combine("data", "engine", "lib", "ggml-cuda.dll"));
        Touch(Path.Combine("data", "engine", "images", "sd-server.exe"));
        Touch(Path.Combine("data", "engine", "voice", "llama-server.exe"));
        Touch(Path.Combine("data", "engine-download", "llama.zip"));
        Touch(Path.Combine("data", "image-engine-download", "sd.zip"));
        Touch(Path.Combine("data", "voice-engine-download", "voice.zip"));
        return paths;
    }

    [Fact]
    public void Removing_the_chat_engine_leaves_the_picture_and_voice_engines()
    {
        var paths = Engines();
        var updater = new EngineUpdater(new HttpClient(), paths);
        Assert.True(updater.IsInstalled);
        Assert.Equal(3, updater.InstalledBytes);

        Assert.Null(updater.Remove());
        Assert.False(updater.IsInstalled);
        Assert.Null(updater.InstalledTag);
        Assert.False(File.Exists(Path.Combine(paths.EngineDirectory, "lib", "ggml-cuda.dll")));
        Assert.False(Directory.Exists(Path.Combine(paths.Root, "engine-download")));
        Assert.True(new ImageEngineUpdater(new HttpClient(), paths).IsInstalled);
        Assert.True(new VoiceEngineUpdater(new HttpClient(), paths).IsInstalled);
        Assert.True(File.Exists(Path.Combine(paths.Root, "image-engine-download", "sd.zip")));
    }

    [Fact]
    public void Removing_the_picture_or_voice_engine_takes_only_its_own_folder()
    {
        var paths = Engines();
        var pictures = new ImageEngineUpdater(new HttpClient(), paths);
        Assert.Null(pictures.Remove());
        Assert.False(pictures.IsInstalled);
        Assert.False(Directory.Exists(paths.ImageEngineDirectory));
        Assert.False(Directory.Exists(Path.Combine(paths.Root, "image-engine-download")));

        var voice = new VoiceEngineUpdater(new HttpClient(), paths);
        Assert.Null(voice.Remove());
        Assert.False(voice.IsInstalled);
        Assert.False(Directory.Exists(Path.Combine(paths.Root, "voice-engine-download")));

        Assert.True(new EngineUpdater(new HttpClient(), paths).IsInstalled);
        // Removing what is not there is nothing to do.
        Assert.Null(pictures.Remove());
    }

    [Fact]
    public void An_engine_outside_the_data_folder_is_left_alone()
    {
        var paths = Engines();
        var elsewhere = Touch(Path.Combine("winget", "llama-server.exe"));
        Assert.NotNull(EngineRemoval.Remove(paths, Path.GetDirectoryName(elsewhere)!, []));
        Assert.True(File.Exists(elsewhere));
    }

    [Fact]
    public void The_engines_have_remove_with_a_confirmation_and_stop_first()
    {
        var tab = Ui("Components", "Models", "EngineTab.razor");
        Assert.Contains("<EngineRemove Id=\"chat-engine-remove\"", tab);
        Assert.Contains("await Engine.UnloadAsync();\r\n            await SearchModel.StopAsync();\r\n            var problem = await Task.Run(Updater.Remove);".Replace("\r\n", tab.Contains("\r\n") ? "\r\n" : "\n"), tab);
        var pictures = Ui("Components", "Models", "PictureEngineBox.razor");
        Assert.Contains("<EngineRemove Id=\"picture-engine-remove\"", pictures);
        Assert.Contains("await Pictures.StopAsync();", pictures);
        var voice = Ui("Components", "Models", "VoiceEngineBox.razor");
        Assert.Contains("<EngineRemove Id=\"voice-engine-remove\"", voice);
        Assert.Contains("await Speech.StopAsync();", voice);
        var remove = Ui("Components", "Models", "EngineRemove.razor");
        Assert.Contains("It doesn’t go to the Recycle Bin.", remove);
        Assert.Contains("{Id}-yes", remove);
    }

    private static string Ui(params string[] parts)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DogAI.sln"))) root = root.Parent;
        Assert.NotNull(root);
        return File.ReadAllText(Path.Combine([root!.FullName, "src", "DogAI.UI", .. parts]));
    }

    [Fact]
    public void Installed_comes_from_the_disk_not_from_a_finished_download()
    {
        var button = Ui("Components", "Models", "DownloadButton.razor");
        Assert.Contains("DownloadManager.StillThere(", button);
        Assert.DoesNotContain("Job?.Status == DownloadStatus.Done", button);
        // The tray says when a finished download's files are gone.
        Assert.Contains("DownloadManager.StillThere(j)", Ui("Components", "Models", "DownloadsList.razor"));
    }

    [Fact]
    public void The_models_page_reads_the_disk_again_on_measure_again_and_on_another_tab()
    {
        var models = Ui("Pages", "Models.razor");
        Assert.Contains("Ctx.Changed += OnContext;", models);
        Assert.Contains("await ScanAsync();", models[models.IndexOf("private void OnContext()")..]);
        Assert.Contains("_scannedFor != Place.Id) _ = ScanAsync();", models);
        // The On this PC tabs that list files read them again too (Chat models did already).
        foreach (var tab in new[] { "LibraryTab.razor", "ImagesTab.razor", "KindsOnPc.razor", "VideoTab.razor", "VideoLorasPart.razor", "GetVideoTab.razor", "PictureDownloads.razor", "KindDownloads.razor", "AnimaShared.razor" })
            Assert.Matches(@"Ctx\.Changed \+= On(Context)?;", Ui("Components", "Models", tab).Replace("OnContext;", "On;"));
    }

    [Fact]
    public void Every_kind_of_model_on_this_PC_can_be_deleted()
    {
        var images = Ui("Components", "Models", "ImagesTab.razor");
        // Checkpoints, LoRAs and the other files (VAEs, upscalers, files DOG.ai can't use) each have Delete on their row.
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(images, "data-act=\"delete\"").Count);
        Assert.Contains("ImageLibrary.DeleteFile(", images);
        // The picture engine has the files open while it runs: it is let go first.
        Assert.Contains("if (Coordinator.IsRunning) await Coordinator.ReleaseAsync();", images);
        Assert.Contains("id=\"image-delete-yes\"", images);
        Assert.Contains("It doesn’t go to the Recycle Bin.", images);

        Assert.Contains("data-act=\"delete\"", Ui("Components", "Models", "LibraryTab.razor"));
        // Each video model's set has its own Delete (the 5B's is still #video-delete; M37 step 3), and so has each video LoRA.
        var video = Ui("Components", "Models", "VideoTab.razor");
        Assert.Contains("id=\"@IdOf(kind, \"delete\")\"", video);
        Assert.Contains("[\"delete\"] = \"video-delete\"", video);
        Assert.Contains("VideoLibrary.DeleteModel(root, whole.Kind)", video);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(Ui("Components", "Models", "VideoLorasPart.razor"), "data-act=\"delete\"").Count);
        Assert.Contains("DeleteAsync", Ui("Components", "Models", "VoiceTab.razor"));
        Assert.Contains("-delete\"", Ui("Components", "Models", "KindsOnPc.razor"));
        Assert.Contains("id=\"extra-tags-remove\"", Ui("Components", "Images", "ExtraTagsBox.razor"));
    }
}
