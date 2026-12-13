using System.Text.RegularExpressions;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Text;
using DogAI.Engine.Images;
using DogAI.Hub;

namespace DogAI.Tests;

/// <summary>
/// Anima checkpoints on the screens (M35 step 3): every place that lists checkpoints asks one rule, a place that draws
/// builds its model and its kept row from the file's own header, and LoRAs are offered and sent only with their kind.
/// The screens themselves are read as text (tests cannot reference the UI).
/// </summary>
public class AnimaScreenTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string Ui => Path.Combine(Root, "src", "DogAI.UI");
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Ui, .. parts]));

    private static IEnumerable<string> UiFiles() =>
        Directory.EnumerateFiles(Ui, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));

    // ---- One rule for every list of checkpoints ----

    [Fact]
    public void Every_screen_that_lists_checkpoints_asks_the_one_rule()
    {
        // No screen filters the folder's checkpoints itself or asks the catalog directly: an Anima checkpoint whose shared
        // files are missing would be offered, and Pick automatically would not know which checkpoints are Anima.
        foreach (var file in UiFiles())
        {
            var text = File.ReadAllText(file);
            var name = Path.GetFileName(file);
            Assert.False(text.Contains(".ChosenAmong(", StringComparison.Ordinal), $"{name} asks the catalog itself: use CheckpointChoices.Chosen.");
            // On this PC › Pictures lists every checkpoint as a row (a waiting Anima one too, with its missing-files line).
            if (name != "ImagesTab.razor")
                Assert.False(text.Contains("ImageFileKind.Checkpoint", StringComparison.Ordinal), $"{name} filters checkpoints itself: use CheckpointChoices.");
        }
        foreach (var screen in new[]
                 {
                     Read("Pages", "ImagesMake.razor"), Read("Components", "Images", "PictureMaker.razor"), Read("Components", "Images", "UpscaleBox.razor"),
                     Read("Components", "Images", "LooksBox.razor"), Read("Components", "Images", "PictureSettings.razor"),
                     Read("Components", "Models", "DefaultsBlock.razor"), Read("Components", "Models", "ImagesTab.razor"), Read("ModelsContext.cs"),
                 })
            Assert.Contains("CheckpointChoices.", screen);
    }

    [Fact]
    public void Every_pick_of_a_checkpoint_is_told_which_ones_are_anima()
    {
        // The holds and Images' memory fall back to Settings' pick: each call passes the choices' own IsAnima, or Pick
        // automatically could land on an Anima checkpoint while an SDXL one is installed.
        var calls = new Regex(@"(MakerChoice\.(Pick|Hold|HoldKind)|MakerCheckpoint\.(Settings|DiffersFromSettings)|(Memory|ImagesChoice)\.(Pick|CheckpointAmong|Follows))\((?<args>[^;]*?)\);?\s*$", RegexOptions.Multiline);
        var seen = 0;
        foreach (var file in UiFiles().Where(f => f.EndsWith(".razor", StringComparison.Ordinal)))
        {
            foreach (var line in File.ReadAllLines(file))
            {
                if (!Regex.IsMatch(line, @"MakerChoice\.(Pick|Hold|HoldKind)\(|MakerCheckpoint\.(Settings|DiffersFromSettings)\(|(Memory|ImagesChoice)\.(Pick|CheckpointAmong|Follows)\(")) continue;
                seen++;
                Assert.True(line.Contains("IsAnima", StringComparison.Ordinal), $"{Path.GetFileName(file)}: {line.Trim()}");
            }
        }
        Assert.True(seen >= 8, $"only {seen} calls found: the pattern no longer matches the screens");
        _ = calls;
    }

    [Fact]
    public void Pick_automatically_stays_on_sdxl_and_never_takes_an_anima_checkpoint_without_its_files()
    {
        ImageFile Found(string name, ImageFileVerdict verdict) => new(ImageFolders.Checkpoints, name, @"C:\m\image\checkpoints\" + name, 4_000_000_000, verdict, null);
        var sdxl = Found("b-sdxl.safetensors", TestCheckpoints.Sdxl);
        var anima = Found("a-anima.safetensors", TestCheckpoints.Anima);
        var catalog = new ImageModelCatalog();

        // With the shared files here both are offered, and nothing chosen means the SDXL one although the Anima one sorts first.
        var ready = new CheckpointChoices([anima, sdxl], [], null);
        Assert.Equal(sdxl.RelativePath, ready.Chosen(catalog));
        Assert.True(ready.IsAnima(anima.RelativePath));
        Assert.False(ready.IsAnima(sdxl.RelativePath));
        // Alone, the Anima one is what Pick automatically takes.
        Assert.Equal(anima.RelativePath, new CheckpointChoices([anima], [], null).Chosen(catalog));
        // Waiting for its shared files it is not offered, found or chosen.
        var waiting = new CheckpointChoices([], [anima], null);
        Assert.Null(waiting.Chosen(catalog));
        Assert.Null(waiting.Find(anima.RelativePath));
        Assert.False(waiting.IsAnima(anima.RelativePath));
    }

    [Fact]
    public void Without_an_anima_checkpoint_the_shared_files_are_never_looked_at()
    {
        // The look hashes a VAE once: a PC with SDXL checkpoints only pays nothing for it.
        var sdxl = new ImageFile(ImageFolders.Checkpoints, "x.safetensors", @"C:\none\image\checkpoints\x.safetensors", 1, TestCheckpoints.Sdxl, null);
        var choices = CheckpointChoices.Of(@"C:\none\image", [sdxl]);
        Assert.Null(choices.Anima);
        Assert.Single(choices.Offered);
        Assert.Empty(choices.Waiting);
        Assert.Equal(1, choices.ModelBytes(sdxl));
    }

    [Fact]
    public void An_anima_checkpoint_waits_while_its_shared_files_are_missing_and_counts_three_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "dogai-anima-" + Guid.NewGuid().ToString("N"));
        var anima = new ImageFile(ImageFolders.Checkpoints, "a.safetensors", Path.Combine(root, "checkpoints", "a.safetensors"), 4_182_230_656, TestCheckpoints.Anima, null);
        var sdxl = new ImageFile(ImageFolders.Checkpoints, "b.safetensors", Path.Combine(root, "checkpoints", "b.safetensors"), 6_900_000_000, TestCheckpoints.Sdxl, null);
        var choices = CheckpointChoices.Of(root, [anima, sdxl]);
        Assert.NotNull(choices.Anima);
        Assert.False(choices.Anima!.Ready);
        Assert.Equal([sdxl], choices.Offered);
        Assert.Equal([anima], choices.Waiting);
        // The memory count takes the three files together, the shared ones at their pinned sizes while they are not here.
        Assert.Equal(4_182_230_656 + AnimaFiles.TextEncoder.Bytes + AnimaFiles.Vae.Bytes, choices.ModelBytes(anima));
        Assert.False(Directory.Exists(root), "looking creates nothing");
    }

    // ---- What draws, and what is kept ----

    [Fact]
    public void A_place_that_draws_builds_the_model_and_the_row_from_the_files_header()
    {
        // Images: the model, the LoRAs that fit, and the try's kind.
        var images = Read("Pages", "ImagesMake.razor");
        Assert.Contains("ImagesDraw.Model(_root, _checkpoint.RelativePath, _checkpoint.Verdict, _card, controls)", images);
        Assert.Contains("ImagesDraw.Fitting(controls, _checkpoint.Verdict", images);
        Assert.Contains("kind: anima ? PictureModelKind.Anima : PictureModelKind.Sdxl", images);
        // The maker: the verdict for a new draw, the try's own kind for a redraw.
        var maker = Read("Components", "Images", "PictureMaker.razor");
        Assert.Equal(2, Regex.Matches(maker, Regex.Escape("_tries.DrawAsync(_root!, _checkpoint!.RelativePath, _checkpoint.Verdict, _settings!")).Count);
        Assert.Contains("PictureTries.ModelFor(_root!, checkpoint, settings, anima)", maker);
        // The test picture and its kept row.
        var tab = Read("Components", "Models", "ImagesTab.razor");
        Assert.Contains("PictureTries.ModelFor(_root, checkpoint.RelativePath, settings, LoraKinds.IsAnima(checkpoint.Verdict))", tab);
        Assert.Contains("Picture.Of(PictureOwners.Test, 0, last.Checkpoint, last.Verdict, last.Settings, last.Request, last.Result)", tab);
        // Upscale: the picture's own model.
        Assert.Contains("Source.ModelIn(root)", Read("Components", "Images", "UpscaleBox.razor"));
        // No screen but Upscale's text-only fallback builds an SDXL model by hand.
        foreach (var file in UiFiles().Where(f => Path.GetFileName(f) != "UpscaleBox.razor"))
            Assert.False(File.ReadAllText(file).Contains("ImageFolders.ModelFor(", StringComparison.Ordinal), Path.GetFileName(file));
    }

    [Fact]
    public void A_try_drawn_with_an_anima_checkpoint_is_kept_as_an_anima_row()
    {
        var request = ImagePrompt.Compose(CheckpointSettings.ForAnima(AnimaVariant.Turbo), "1girl, forest", []).ForKeeping();
        var image = KeptPictureTests.Webp(request.Width, request.Height, 200);
        var @try = new ImagesTry(1, "anima\\turbo.safetensors", null, ImagePrediction.Auto, request with { Seed = 4000000123 }, image, request.Width, request.Height,
            TimeSpan.FromSeconds(3), Kind: PictureModelKind.Anima);
        var row = @try.ToKeep();
        Assert.Equal(PictureModelKind.Anima, row.Kind);
        Assert.Equal(AnimaFiles.TextEncoder.FileName, row.TextEncoder);
        Assert.Equal(AnimaFiles.Vae.FileName, row.Vae);
        Assert.Empty(row.Problems());
        Assert.Equal(AnimaFiles.ModelFor(@"C:\m\image", "anima/turbo.safetensors"), row.ModelIn(@"C:\m\image"));
        // Upscale's source for it loads the same model.
        Assert.Equal(row.ModelIn(@"C:\m\image"), UpscaleSource.Of(@try).ModelIn(@"C:\m\image"));
    }

    [Fact]
    public void Images_leaves_loras_of_the_other_kind_out_of_the_request()
    {
        var card = CheckpointSettings.ForFamily(ImageFamily.Illustrious);
        var sdxlLora = new LoraFacts([], [], ImageFamily.Illustrious, false);
        var animaLora = new LoraFacts([], [], ImageFamily.Anima, false);
        LoraFacts? Facts(string path) => path == "anima.safetensors" ? animaLora : path == "sdxl.safetensors" ? sdxlLora : null;
        var controls = ImagesControls.StartFor(card, PictureSize.Normal) with { Loras = [new LoraUse("sdxl.safetensors", 0.8), new LoraUse("anima.safetensors", 1), new LoraUse("gone.safetensors", 1)] };

        var (forSdxl, leftSdxl) = ImagesDraw.Fitting(controls, TestCheckpoints.Sdxl, Facts);
        Assert.Equal(["sdxl.safetensors", "gone.safetensors"], forSdxl.Loras.Select(l => l.Path));
        Assert.Equal(["anima.safetensors"], leftSdxl.Select(l => l.Path));

        var (forAnima, leftAnima) = ImagesDraw.Fitting(controls, TestCheckpoints.Anima, Facts);
        Assert.Equal(["anima.safetensors", "gone.safetensors"], forAnima.Loras.Select(l => l.Path));
        Assert.Equal(["sdxl.safetensors"], leftAnima.Select(l => l.Path));

        // Nothing left out: the very same controls, so a request built from them is the request of before M35.
        var plain = controls with { Loras = [new LoraUse("sdxl.safetensors", 0.8)] };
        Assert.Same(plain, ImagesDraw.Fitting(plain, TestCheckpoints.Sdxl, Facts).Controls);
    }

    [Fact]
    public void The_finder_lists_only_loras_of_the_checkpoints_kind_where_it_is_told_the_checkpoint()
    {
        var finder = Read("Components", "Images", "LoraFinderBox.razor");
        Assert.Contains("[Parameter] public ImageFileVerdict? Checkpoint { get; set; }", finder);
        Assert.Contains("LoraKinds.Fits(f.Facts, checkpoint)", finder);
        // The kind is part of what makes the list stale, so switching checkpoints lists the other kind's LoRAs at once.
        Assert.Contains("_seenAnima != Anima", finder);
        Assert.Contains("Checkpoint=\"@_checkpoint?.Verdict\"", Read("Pages", "ImagesMake.razor"));
        var tab = Read("Components", "Models", "ImagesTab.razor");
        Assert.Contains("Checkpoint=\"@c.Verdict\"", tab);
        Assert.Contains("Checkpoint=\"@ChosenFile?.Verdict\"", tab);
        // The test picture's LoRA goes when the checkpoint chosen is of the other kind.
        Assert.Contains("DropOtherKindTestLora();", tab);
    }

    // ---- Get models › Pictures ----

    [Fact]
    public void The_recommended_anima_checkpoints_are_pinned_to_the_files_the_trial_drew_with()
    {
        var turbo = ImageDownloads.Anima[0];
        var aesthetic = ImageDownloads.Anima[1];
        Assert.Equal(("circlestone-labs/Anima", "split_files/diffusion_models/anima-turbo-v1.2.safetensors", "anima-turbo-v1.2.safetensors", 4_182_230_656L, "61399914175858db09b03f329a93193277a8e682077695b5ee006c12fb22be21"),
            (turbo.Repo, turbo.File, turbo.SaveAs, turbo.Bytes, turbo.Sha256));
        Assert.Equal(("circlestone-labs/Anima", "split_files/diffusion_models/anima-aesthetic-v1.1.safetensors", "anima-aesthetic-v1.1.safetensors", 4_182_230_656L, "3c1868387a3a1ff504bbb87c33678321965ead381fcf87afbd0264daa600c082"),
            (aesthetic.Repo, aesthetic.File, aesthetic.SaveAs, aesthetic.Bytes, aesthetic.Sha256));
        foreach (var d in ImageDownloads.Anima)
        {
            Assert.Equal(ImageFolders.Checkpoints, d.Folder);
            Assert.Equal(AnimaWords.LicenceName, d.Licence);
            // The saved name says which variant it is, so its card starts with that variant's numbers.
            Assert.Equal(d == turbo ? AnimaVariant.Turbo : AnimaVariant.Aesthetic, AnimaFiles.VariantOf(d.SaveAs));
            Assert.Equal(d.Blurb, ScreenNames.Plain(d.Blurb));
        }
        // SDXL's recommended downloads are not pinned: as before M35, the checksum their repository publishes is trusted.
        Assert.All(ImageDownloads.All, d => Assert.Null(d.Sha256));
    }

    [Fact]
    public void A_pinned_download_is_refused_unless_hugging_face_still_lists_the_very_file()
    {
        var turbo = ImageDownloads.Anima[0];
        RemoteFile Listed(long size, string? sha) => new(turbo.File, size, sha);

        var job = ImageDownloadJobs.Build(@"C:\m\image", turbo, [new RemoteFile("README.md", 10, null), Listed(turbo.Bytes, turbo.Sha256)]);
        Assert.Equal(ImageDownloads.UseCase, job.UseCase);
        Assert.Equal(@"C:\m\image\checkpoints", job.Folder);
        var part = Assert.Single(job.Parts);
        Assert.Equal((turbo.SaveAs, turbo.Bytes, turbo.Sha256), (part.FileName, part.Size, part.Sha256));
        Assert.EndsWith("/circlestone-labs/Anima/resolve/main/" + turbo.File, part.Url);

        // Another checksum, another size, no checksum, or the file gone: nothing is fetched.
        foreach (var listing in new RemoteFile[][] { [Listed(turbo.Bytes, new string('0', 64))], [Listed(turbo.Bytes + 1, turbo.Sha256)], [Listed(turbo.Bytes, null)], [] })
        {
            var refused = Assert.Throws<DownloadRefusedException>(() => ImageDownloadJobs.Build(@"C:\m\image", turbo, listing));
            Assert.Equal(refused.Message, ScreenNames.Plain(refused.Message));
        }
        Assert.Contains("has changed on Hugging Face since DOG.ai was made", Assert.Throws<DownloadRefusedException>(() => ImageDownloadJobs.Build(@"C:\m\image", turbo, [Listed(turbo.Bytes, new string('0', 64))])).Message);

        // An unpinned download takes what the repository publishes, as before.
        var sdxl = ImageDownloads.All[0];
        var plain = ImageDownloadJobs.Build(@"C:\m\image", sdxl, [new RemoteFile(sdxl.File, 123, "abc")]);
        Assert.Equal((sdxl.SaveAs, 123L, "abc"), (plain.Parts[0].FileName, plain.Parts[0].Size, plain.Parts[0].Sha256));
    }

    private static AnimaLook Look(PictureKindFileState encoder, PictureKindFileState vae) => new(@"C:\m\image",
    [
        new PictureKindFileFound(PictureFileRole.TextEncoder, @"C:\m\image\anima\" + AnimaFiles.TextEncoder.FileName, encoder, encoder == PictureKindFileState.Ready ? AnimaFiles.TextEncoder.Bytes : 0, "note"),
        new PictureKindFileFound(PictureFileRole.Vae, @"C:\m\image\anima\" + AnimaFiles.Vae.FileName, vae, vae == PictureKindFileState.Ready ? AnimaFiles.Vae.Bytes : 0, "note"),
    ]);

    [Fact]
    public void The_shared_files_row_says_what_a_download_fetches_and_copies_the_vae_when_it_can()
    {
        const PictureKindFileState Ready = PictureKindFileState.Ready, Missing = PictureKindFileState.Missing;
        var none = Look(Missing, Missing);
        Assert.Equal($"2 files · {Sizes.Gb(AnimaFiles.TextEncoder.Bytes + AnimaFiles.Vae.Bytes)} to download", AnimaWords.SizeLine(none, vaeToCopy: false));
        Assert.Equal("Download", AnimaWords.DownloadLabel(none, false));
        // With Qwen-Image-2512's VAE on this PC only the text encoder is fetched.
        Assert.StartsWith(Sizes.Gb(AnimaFiles.TextEncoder.Bytes) + " to download. DOG.ai copies the VAE", AnimaWords.SizeLine(none, vaeToCopy: true));
        Assert.Equal("Download", AnimaWords.DownloadLabel(none, true));
        // Only the VAE missing, and it can be copied: nothing is downloaded at all.
        var encoderOnly = Look(Ready, Missing);
        Assert.StartsWith("Nothing to download.", AnimaWords.SizeLine(encoderOnly, true));
        Assert.Equal("Copy the VAE", AnimaWords.DownloadLabel(encoderOnly, true));
        Assert.Equal("Download the missing file", AnimaWords.DownloadLabel(encoderOnly, false));
        Assert.Equal("Download the missing file", AnimaWords.DownloadLabel(Look(Missing, Ready), false));
        Assert.Equal("Ready: both files are here and are the right ones.", AnimaWords.StateLine(Look(Ready, Ready)));
        Assert.Equal("Not complete: vae is missing or not the right file.", AnimaWords.StateLine(encoderOnly));
        Assert.Equal("Not on this PC.", AnimaWords.StateLine(none));
        Assert.Contains("isn’t the right file", AnimaWords.WrongLine(Look(PictureKindFileState.Wrong, Ready)));
        // A waiting checkpoint's line is the shared files' own.
        Assert.Equal(AnimaFiles.Missing(none) + " This checkpoint can’t draw until they’re here.", AnimaWords.Waiting(none));
        Assert.True(AnimaWords.WaitingCanGet(none));
        // While a download brings them, the line says so and points nowhere.
        var arriving = Look(PictureKindFileState.Arriving, Ready);
        Assert.StartsWith("Anima’s shared files are still being downloaded", AnimaWords.Waiting(arriving));
        Assert.False(AnimaWords.WaitingCanGet(arriving));
        Assert.Null(AnimaWords.Waiting(Look(Ready, Ready)));
        Assert.Null(AnimaWords.Waiting(null));
    }

    [Fact]
    public void The_license_is_a_visible_line_and_says_both_halves()
    {
        // Read at its source on 2026-12-06 (the repository's LICENSE.md and page): non-commercial for the model, not for its pictures.
        Assert.Contains("non-commercial use only", AnimaWords.Licence);
        Assert.Contains("pictures it draws for anything", AnimaWords.Licence);
        var page = Read("Components", "Models", "PictureDownloads.razor");
        Assert.Contains("<Warn id=\"anima-license\">@AnimaWords.Licence</Warn>", page);
        Assert.Contains("<AnimaShared OnChanged=\"ScanAsync\" />", page);
        Assert.Contains("@foreach (var item in ImageDownloads.Anima)", page);
        Assert.Contains("ImageDownloadJobs.Build(_root, d, await Hf.FilesAsync(d.Repo))", page);
        // The text encoder's own licence, read at its source (Qwen/Qwen3-0.6B-Base on Hugging Face): Apache 2.0.
        Assert.Equal("Apache 2.0", AnimaFiles.TextEncoder.Licence);
    }

    // ---- On this PC › Pictures ----

    [Fact]
    public void On_this_pc_lists_the_shared_files_and_a_waiting_checkpoints_missing_line()
    {
        var tab = Read("Components", "Models", "ImagesTab.razor");
        Assert.Contains("<AnimaShared Here=\"true\"", tab);
        Assert.Contains("class=\"anima-missing\"", tab.Replace("Class=", "class="));
        Assert.Contains("ModelsPlaces.Address(ModelsPlaces.GetPictures)", tab);
        // Not offered while waiting: Draw with this is only for a checkpoint that can draw.
        Assert.Contains("c.RelativePath != _chosen && _choices.Find(c.RelativePath) is not null", tab);
        // The shared files arriving make its checkpoints drawable: the tab reads the folder again.
        Assert.Contains("job.UseCase is ImageDownloads.UseCase or AnimaFiles.UseCase", tab);

        var shared = Read("Components", "Models", "AnimaShared.razor");
        foreach (var id in new[] { "anima-shared", "anima-shared-download", "anima-shared-installed", "anima-shared-files", "anima-shared-wrong", "anima-shared-here", "anima-here-state", "anima-here-files", "anima-here-delete", "anima-here-delete-why", "anima-here-folder", "anima-delete-confirm", "anima-delete-yes", "anima-delete-no" })
            Assert.Contains($"id=\"{id}\"", shared);
        // Deleting is refused in words while a picture is drawn or the files are being downloaded, and lets the engine go first.
        Assert.Contains("Card.IsBusy ? AnimaWords.DeleteWhileDrawing", shared);
        Assert.Contains("Job is not null ? AnimaWords.DeleteWhileDownloading", shared);
        Assert.True(shared.IndexOf("await Card.ReleaseAsync();", StringComparison.Ordinal) < shared.IndexOf("AnimaLibrary.Delete(root)", StringComparison.Ordinal));
        Assert.Contains("Card.Model?.Kind == PictureModelKind.Anima", shared);
        // The copy needs no connection; a download does.
        Assert.Contains("AnimaLibrary.CopyVae(root)", shared);
        Assert.Contains("!Gate.IsOnline && !(_vaeToCopy && _look.ToGet is [PictureFileRole.Vae])", shared);
    }

    [Fact]
    public void A_gguf_file_is_listed_with_its_reason_and_never_drawn_with()
    {
        Assert.True(ImageFileRecognizer.IsModelFile("anima-q8.gguf"));
        var anima = ImageFileRecognizer.Gguf(new Dictionary<string, long[]> { ["llm_adapter.embed.weight"] = [1024, 32128], ["blocks.0.x"] = [4] });
        Assert.Equal(ImageFileKind.Unusable, anima.Kind);
        Assert.StartsWith("An Anima checkpoint as a GGUF file.", anima.Note);
        // The sides in the other order, and ComfyUI's prefix, are the same file to DOG.ai.
        Assert.Equal(anima.Note, ImageFileRecognizer.Gguf(new Dictionary<string, long[]> { ["model.diffusion_model.llm_adapter.embed.weight"] = [32128, 1024] }).Note);
        var other = ImageFileRecognizer.Gguf(new Dictionary<string, long[]> { ["x_embedder.proj.1.weight"] = [68, 2048] });
        Assert.Equal(ImageFileKind.Unusable, other.Kind);
        Assert.StartsWith("A GGUF file.", other.Note);
        Assert.Equal(other.Note, ImageFileRecognizer.Gguf(null).Note);

        // From the disk: in the checkpoints folder it is under Other files (not usable), whatever it holds.
        var root = Path.Combine(Path.GetTempPath(), "dogai-gguf-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "checkpoints"));
            PictureKindModelsTests.WriteTensorGguf(Path.Combine(root, "checkpoints", "anima-q8.gguf"), ("llm_adapter.embed.weight", [1024, 32128]));
            PictureKindModelsTests.WriteTensorGguf(Path.Combine(root, "checkpoints", "other.gguf"), ("blk.0.w", [4, 4]));
            File.WriteAllBytes(Path.Combine(root, "checkpoints", "broken.gguf"), [1, 2, 3]);
            var files = ImageLibrary.Scan(root).ToDictionary(f => f.RelativePath);
            Assert.StartsWith("An Anima checkpoint as a GGUF file.", files["anima-q8.gguf"].Verdict.Note);
            Assert.StartsWith("A GGUF file.", files["other.gguf"].Verdict.Note);
            Assert.Equal(ImageFileKind.Unusable, files["broken.gguf"].Kind);
            Assert.All(files.Values, f => Assert.False(f.Usable));
            Assert.Empty(CheckpointChoices.Of(root, [.. files.Values]).Offered);
            // And it can be deleted from there like any other file DOG.ai lists.
            Assert.Null(ImageLibrary.DeleteFile(root, files["other.gguf"].FullPath));
            Assert.False(File.Exists(files["other.gguf"].FullPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Models_list_of_loras_is_found_by_what_a_lora_was_made_for()
    {
        var anima = new LoraEntry("style-a.safetensors", null, null, false, null, [], "Anima");
        var sdxl = new LoraEntry("style-b.safetensors", null, null, false, null, [], "Illustrious");
        Assert.True(LoraFinder.Matches(anima, "anima"));
        Assert.False(LoraFinder.Matches(sdxl, "anima"));
        Assert.True(LoraFinder.Matches(sdxl, "illu"));
        // The pickers set nothing: a LoRA there is never found by a family's name alone.
        Assert.False(LoraFinder.Matches(anima with { MadeFor = null }, "anima"));
        var tab = Read("Components", "Models", "ImagesTab.razor");
        Assert.Contains("with { MadeFor = MadeFor(f.Facts) }", tab);
        Assert.DoesNotContain("MadeFor =", Read("Components", "Images", "LoraFinderBox.razor"));
    }

    // ---- A checkpoint's card ----

    [Fact]
    public void The_card_says_what_guidance_1_expects_and_that_draft_is_standard_at_few_steps()
    {
        var card = Read("Components", "Models", "CheckpointCard.razor");
        Assert.Contains("@if (Draft.Guidance <= 1)", card);
        Assert.Contains("id=\"card-guidance-one\"", card);
        Assert.Contains("@if (Draft.Steps <= PictureLevels.DraftFloor)", card);
        Assert.Contains("id=\"card-draft-same\"", card);
        Assert.EndsWith("Without one, pictures come out as a gray blur.", AnimaWords.GuidanceOne);
        Assert.Equal("At 16 steps or fewer, Draft draws the same picture as Standard.", ScreenNames.Plain(AnimaWords.DraftSame));
        Assert.Equal(["Draft", "Standard"], ScreenNames.Names(AnimaWords.DraftSame));
        // A help line kept in Core stays within its length (HelpLinesTests' limit for such lines).
        Assert.True(AnimaWords.GuidanceOne.Length <= 105, AnimaWords.GuidanceOne.Length.ToString());
        // Turbo's own card is at guidance 1 and 10 steps: both lines show on it. Base's and SDXL's show neither.
        var turbo = CheckpointSettings.ForAnima(AnimaVariant.Turbo);
        Assert.True(turbo.Guidance <= 1 && turbo.Steps <= PictureLevels.DraftFloor);
        foreach (var plain in new[] { CheckpointSettings.ForAnima(AnimaVariant.Base), CheckpointSettings.ForFamily(ImageFamily.Illustrious), CheckpointSettings.ForFamily(ImageFamily.Pony) })
            Assert.True(plain.Guidance > 1 && plain.Steps > PictureLevels.DraftFloor);

        // An Anima card: its family cannot be changed, its rating line is Anima's, and the three fields it has no use for are hidden, not removed.
        Assert.Contains("[Parameter] public bool Anima { get; set; }", card);
        Assert.Contains("Anima ? AnimaWords.RatingSource : RatingSource(Draft.Family)", card);
        Assert.Equal(3, Regex.Matches(card, "hidden=\"@Anima\"").Count);
        Assert.Contains("Anima=\"@LoraKinds.IsAnima(c.Verdict)\"", Read("Components", "Models", "ImagesTab.razor"));
    }

    [Fact]
    public void The_line_under_a_chosen_picture_model_kind_names_both_kinds_of_checkpoint()
    {
        Assert.EndsWith("Portraits need an SDXL or Anima checkpoint.", PictureKindDownloads.WhereUsed(PictureKinds.QwenImage, null));
    }
}
