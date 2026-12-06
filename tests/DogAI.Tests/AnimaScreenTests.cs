using System.Text.RegularExpressions;
using DogAI.Core.Images;
using DogAI.Engine.Images;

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
        Assert.Equal(2, Regex.Matches(maker, Regex.Escape("_tries.DrawAsync(_root!, _checkpoint.RelativePath, _checkpoint.Verdict, _settings!")).Count);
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
}
