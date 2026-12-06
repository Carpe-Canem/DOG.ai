using System.Text.RegularExpressions;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Settings;
using DogAI.Core.Text;

namespace DogAI.Tests;

/// <summary>
/// Anima checkpoints everywhere pictures are drawn (M35 step 4): Images keeps the LoRAs in use per kind of checkpoint,
/// the Looks box's finder lists only the LoRAs of the kind Settings draws with and says so, and the picture maker says
/// when a card at guidance 1 cannot hold a rating by its negative words. The screens are read as text (tests cannot
/// reference the UI).
/// </summary>
public class AnimaDrawsTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root, "src", "DogAI.UI", .. parts]));

    private static readonly CheckpointSettings Illustrious = CheckpointSettings.ForFamily(ImageFamily.Illustrious);
    private static readonly CheckpointSettings Turbo = CheckpointSettings.ForAnima(AnimaVariant.Turbo);

    private sealed class MemoryDocuments : IDocumentStore
    {
        public readonly Dictionary<string, string> Docs = [];

        public Task<T?> LoadAsync<T>(string key, CancellationToken ct = default) where T : class =>
            Task.FromResult(Docs.TryGetValue(key, out var json) ? System.Text.Json.JsonSerializer.Deserialize<T>(json) : null);

        public Task SaveAsync<T>(string key, T value, CancellationToken ct = default) where T : class
        {
            Docs[key] = System.Text.Json.JsonSerializer.Serialize(value);
            return Task.CompletedTask;
        }
    }

    // ---- Images: a list of LoRAs in use per kind of checkpoint ----

    /// <summary>
    /// The claim itself: an SDXL setup, then an Anima checkpoint picked and given a LoRA, then the SDXL checkpoint again:
    /// its LoRAs are as they were, also after DOG.ai is started again; and the other way round.
    /// </summary>
    [Fact]
    public async Task Picking_an_anima_checkpoint_never_undoes_an_sdxl_setup()
    {
        var documents = new MemoryDocuments();
        var memory = new ImagesMemory(documents);
        var sdxl = memory.For("a.safetensors", Illustrious, PictureSize.Small) with
        {
            Loras = [new LoraUse("ink.safetensors", 0.7), new LoraUse("style/wash.safetensors", 1)],
        };
        await memory.SaveAsync("a.safetensors", Illustrious, sdxl, PictureSize.Small);
        var before = memory.For("a.safetensors", Illustrious, PictureSize.Small);
        Assert.Equal(2, before.Loras.Count);

        // The Anima checkpoint starts with none in use, and gets its own.
        var anima = memory.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true);
        Assert.Empty(anima.Loras);
        await memory.SaveAsync("anima/turbo.safetensors", Turbo, anima with { Loras = [new LoraUse("anima\\mara.safetensors", 0.9)] }, PictureSize.Small, anima: true);
        Assert.Equal([new LoraUse("anima/mara.safetensors", 0.9)], memory.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true).Loras);

        // Back on the SDXL checkpoint: its two, in their order, at their strengths.
        Assert.Equal(before.Loras, memory.For("a.safetensors", Illustrious, PictureSize.Small).Loras);
        // Another Anima checkpoint shares the Anima list, as SDXL checkpoints share theirs.
        Assert.Equal("anima/mara.safetensors", memory.For("anima/base.safetensors", CheckpointSettings.ForAnima(AnimaVariant.Base), PictureSize.Small, anima: true).Loras.Single().Path);

        // After a restart.
        var reread = new ImagesMemory(documents);
        await reread.LoadAsync();
        Assert.Equal(before.Loras, reread.For("a.safetensors", Illustrious, PictureSize.Small).Loras);
        Assert.Equal([new LoraUse("anima/mara.safetensors", 0.9)], reread.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true).Loras);

        // Clear all on the SDXL checkpoint leaves Anima's, and the other way round.
        await reread.SaveAsync("a.safetensors", Illustrious, reread.For("a.safetensors", Illustrious, PictureSize.Small) with { Loras = [] }, PictureSize.Small);
        Assert.Empty(reread.For("a.safetensors", Illustrious, PictureSize.Small).Loras);
        Assert.Single(reread.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true).Loras);
        await reread.SaveAsync("a.safetensors", Illustrious, reread.For("a.safetensors", Illustrious, PictureSize.Small) with { Loras = [new LoraUse("ink.safetensors", 0.5)] }, PictureSize.Small);
        await reread.SaveAsync("anima/turbo.safetensors", Turbo, reread.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true) with { Loras = [] }, PictureSize.Small, anima: true);
        Assert.Empty(reread.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true).Loras);
        Assert.Equal([new LoraUse("ink.safetensors", 0.5)], reread.For("a.safetensors", Illustrious, PictureSize.Small).Loras);
    }

    [Fact]
    public async Task What_is_shared_stays_shared_and_a_kind_touches_neither_list()
    {
        var documents = new MemoryDocuments();
        var memory = new ImagesMemory(documents);
        await memory.SaveAsync("a.safetensors", Illustrious, memory.For("a.safetensors", Illustrious, PictureSize.Small) with { Loras = [new LoraUse("ink.safetensors", 0.7)], Count = 3 }, PictureSize.Small);
        var anima = memory.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true);
        // The count, the size and the hires fix are one setting for every checkpoint, as before.
        Assert.Equal(3, anima.Count);
        await memory.SaveAsync("anima/turbo.safetensors", Turbo, anima.At(PictureShape.Wide, PictureSize.Normal) with { Loras = [new LoraUse("mara.safetensors", 1)], HiresOn = true }, PictureSize.Small, anima: true);
        var sdxl = memory.For("a.safetensors", Illustrious, PictureSize.Small);
        Assert.True(sdxl.HiresOn);
        Assert.Equal((1216, 832), (sdxl.Width, sdxl.Height));
        Assert.Equal("ink.safetensors", sdxl.Loras.Single().Path);

        // A picture model that writes words takes no LoRAs and changes neither list.
        var kind = PictureKinds.Default;
        Assert.Empty(memory.ForKind(kind).Loras);
        await memory.SaveKindAsync(kind, memory.ForKind(kind) with { Count = 2 });
        Assert.Equal("ink.safetensors", memory.For("a.safetensors", Illustrious, PictureSize.Small).Loras.Single().Path);
        Assert.Equal("mara.safetensors", memory.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true).Loras.Single().Path);
    }

    [Fact]
    public async Task A_document_from_before_reads_as_no_anima_loras_and_a_damaged_list_is_cleaned()
    {
        // Written by the build before this step: one list, used with every checkpoint.
        var documents = new MemoryDocuments();
        documents.Docs[ImagesMemory.Key] = """{"Checkpoint":"a.safetensors","Sampling":{},"KindSampling":{},"SizeChosen":true,"Loras":[{"Path":"ink.safetensors","Strength":0.7}],"HiresOn":false}""";
        var memory = new ImagesMemory(documents);
        await memory.LoadAsync();
        Assert.Equal("ink.safetensors", memory.For("a.safetensors", Illustrious, PictureSize.Small).Loras.Single().Path);
        Assert.Empty(memory.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true).Loras);

        // The new list is cleaned by the old list's rule: no full path, no path out of the folder, no wild strength, none twice.
        documents.Docs[ImagesMemory.Key] = """{"Loras":[{"Path":"ink.safetensors","Strength":0.7}],"AnimaLoras":[{"Path":"C:\\x\\evil.safetensors","Strength":1},{"Path":"..\\up.safetensors","Strength":1},{"Path":"mara.safetensors","Strength":99},{"Path":"anima\\mara.safetensors","Strength":0.9},{"Path":"anima/mara.safetensors","Strength":0.4},null]}""";
        var cleaned = new ImagesMemory(documents);
        await cleaned.LoadAsync();
        Assert.Equal([new LoraUse("anima/mara.safetensors", 0.9)], cleaned.For("anima/turbo.safetensors", Turbo, PictureSize.Small, anima: true).Loras);
        Assert.Equal("ink.safetensors", cleaned.For("a.safetensors", Illustrious, PictureSize.Small).Loras.Single().Path);

        // The document names both lists, and still no prompt and no seed.
        var fields = typeof(ImagesMemory.ImagesDocument).GetProperties().Select(p => p.Name).ToList();
        Assert.Contains("Loras", fields);
        Assert.Contains("AnimaLoras", fields);
        Assert.DoesNotContain(fields, f => f.Contains("Prompt", StringComparison.Ordinal) || f.Contains("Seed", StringComparison.Ordinal));
    }

    [Fact]
    public void Images_reads_and_saves_the_list_of_the_checkpoints_kind()
    {
        var images = Read("Pages", "ImagesMake.razor");
        // Every read and the one save say which kind of checkpoint is in use, by its file's header.
        Assert.Equal(3, Regex.Matches(images, @"Memory\.For\([^;]*, IsAnima\);").Count);
        Assert.Equal(3, Regex.Matches(images, @"Memory\.For\(").Count);
        Assert.Contains("await Memory.SaveAsync(_checkpoint.RelativePath, _card, next, Catalog.Preferences.Size, anima: IsAnima);", images);
        Assert.Single(Regex.Matches(images, @"Memory\.SaveAsync\("));
        Assert.Contains("private bool IsAnima => _kind is null && _checkpoint is { } c && LoraKinds.IsAnima(c.Verdict);", images);
        // The net for a list written before the step stays: a LoRA of the other kind is shown as left out and never sent.
        Assert.Contains("images-lora-other", images);
        Assert.Contains("ImagesDraw.Fitting(controls, _checkpoint.Verdict", images);
        // LoRAs on this PC, none of this kind: a line, not a finder with nothing in it.
        Assert.Contains("id=\"images-loras-none-fit\"", images);
        Assert.Equal("None of your LoRAs was made for Anima checkpoints.", ImagesPanels.NoLorasFit(anima: true));
        Assert.Equal("None of your LoRAs was made for SDXL checkpoints.", ImagesPanels.NoLorasFit(anima: false));
    }

    // ---- The Looks box ----

    [Fact]
    public void The_looks_box_lists_the_loras_of_the_kind_settings_draws_with_and_keeps_one_of_the_other_kind_chosen()
    {
        var looks = Read("Components", "Images", "LooksBox.razor");
        // The finder is told the checkpoint, as every other finder is, and is handed every file (it filters itself).
        Assert.Contains("<LoraFinderBox Id=\"looks-lora\" Loras=\"@_loraFiles\" InUse=\"@LoraInUse\" Family=\"@_family\" Checkpoint=\"@_checkpoint\"", looks);
        Assert.Contains("_checkpoint = chosen.Verdict;", looks);
        // "Not in the loras folder" is judged against every LoRA file, so one of the other kind is never called missing.
        Assert.Contains("_loraPaths = new HashSet<string>(_loraFiles.Select(f => f.Path)", looks);
        // A chosen LoRA of the other kind stays chosen (it is the saved card's) with a warning under it, never behind an ⓘ.
        Assert.Contains("<Warn id=\"looks-lora-other\">@AnimaWords.LooksLoraOther(other.Facts)</Warn>", looks);
        Assert.DoesNotContain("Lora = null", looks.Replace("OnRemove=\"() => Set(Value with { Lora = null, LoraStrength = null })\"", ""));
        // The list says which kind it holds while it holds some back.
        Assert.Contains("id=\"looks-lora-kind\"", looks);

        var animaLora = new LoraFacts([], [], ImageFamily.Anima, false);
        var sdxlLora = new LoraFacts([], [], ImageFamily.Illustrious, false);
        Assert.Equal("This LoRA was made for Anima checkpoints. A picture drawn with an SDXL checkpoint leaves it out.", AnimaWords.LooksLoraOther(animaLora));
        Assert.Equal("This LoRA was made for SDXL checkpoints. A picture drawn with an Anima checkpoint leaves it out.", AnimaWords.LooksLoraOther(sdxlLora));
        Assert.Equal("This list has the LoRAs for SDXL checkpoints, the kind chosen in Settings › Pictures.", ScreenNames.Plain(AnimaWords.LooksLorasListed(anima: false)));
        Assert.Equal("This list has the LoRAs for Anima checkpoints, the kind chosen in Settings › Pictures.", ScreenNames.Plain(AnimaWords.LooksLorasListed(anima: true)));
    }

    // ---- The picture maker ----

    [Fact]
    public void The_maker_says_when_a_card_at_guidance_one_cannot_hold_the_rating()
    {
        var baseCard = CheckpointSettings.ForAnima(AnimaVariant.Base);
        foreach (var rating in new[] { PictureRating.General, PictureRating.Sensitive, PictureRating.Questionable })
        {
            Assert.True(PictureRatings.SaysGuidanceOne(Turbo, rating), rating.ToString());
            Assert.False(PictureRatings.SaysGuidanceOne(baseCard, rating), rating.ToString());
            Assert.False(PictureRatings.SaysGuidanceOne(Illustrious, rating), rating.ToString());
            // Any card the owner set to guidance 1 for a turbo LoRA, an SDXL one too.
            Assert.True(PictureRatings.SaysGuidanceOne(Illustrious with { Guidance = 1 }, rating), rating.ToString());
        }
        // Explicit has no level above it to keep out.
        Assert.False(PictureRatings.SaysGuidanceOne(Turbo, PictureRating.Explicit));
        Assert.Equal("This checkpoint draws at guidance 1 and ignores negative words, so only the plan keeps the picture to this rating.", PictureRatings.GuidanceOneLine);

        var maker = Read("Components", "Images", "PictureMaker.razor");
        Assert.Contains("if (_settings is { } card && PictureRatings.SaysGuidanceOne(card, _prefs.Rating)) line += \" · \" + PictureRatings.GuidanceOneLine;", maker);
    }
}
