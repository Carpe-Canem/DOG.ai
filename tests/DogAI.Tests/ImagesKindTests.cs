using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Settings;
using DogAI.Core.Text;
using DogAI.Core.Voice;
using DogAI.Engine.Images;

namespace DogAI.Tests;

/// <summary>
/// Picture model kinds in Images › Make (M33 step 4): the request the page sends for a kind, Keep and Make one like this,
/// what Images remembers for a kind (and what it leaves alone for the checkpoints), the door held while a kind's idle
/// engine keeps the card, and the words that say so.
/// </summary>
public class ImagesKindTests
{
    private static readonly PictureKind Qwen = PictureKinds.QwenImage;
    private static readonly CheckpointSettings Illustrious = CheckpointSettings.ForFamily(ImageFamily.Illustrious);
    private const string Prompt = "A travel poster with the title \"MOONLIT HARBOR\" across the top.";

    private static string Body(ImageRequest request) => SdApi.Body(request, request.Seed).ToJsonString();

    /// <summary>
    /// The Images request for a kind is the trial's request (<see cref="PictureKind.Request"/>, kept as WebP), field for
    /// field, whatever the shared controls hold for the checkpoints: their LoRAs, hires fix, clip skip and VAE never go out.
    /// </summary>
    [Theory]
    [InlineData("qwen-image")]
    [InlineData("z-image-turbo")]
    [InlineData("qwen-image-2-1")]
    [InlineData("flux2-klein-4b")]
    [InlineData("flux2-klein-9b")]
    public void A_kinds_images_request_is_the_trials_request_and_leaves_the_checkpoints_controls_out(string id)
    {
        var kind = PictureKinds.ById(id)!;
        var start = ImagesControls.StartFor(kind) with { Seed = 1101 };
        var cluttered = start with
        {
            Loras = [new LoraUse("style/ink.safetensors", 0.8)],
            HiresOn = true,
            Sampling = start.Sampling with { ClipSkip = 2, Vae = "sdxl_vae.safetensors" },
        };
        var single = ImagesDraw.Singles(ImagesDraw.Request(Prompt, "", cluttered, kind))[0];
        var trial = kind.Request(Prompt, PictureShape.Tall, 1101).ForKeeping();
        Assert.Equal(Body(trial), Body(single));
        Assert.Empty(kind.Problems(single));
        Assert.Empty(ImagesDraw.Problems(Prompt, "", cluttered, kind));
        Assert.Equal(kind.Sampling.FlowShift, single.FlowShift);
        Assert.Contains("The prompt is empty.", ImagesDraw.Problems("", "", start, kind));
    }

    /// <summary>A kind's model is the one builder's (<see cref="PictureKinds.ModelFor(string, PictureKind)"/>), so the engine keeps its program.</summary>
    [Fact]
    public void A_kinds_model_is_built_in_one_place()
    {
        Assert.Equal(PictureKinds.ModelFor(@"D:\m\image", Qwen), ImagesDraw.Model(@"D:\m\image", Qwen));
        Assert.Null(ImagesDraw.Model(@"D:\m\image", Qwen).UpscalerFolder);
    }

    private static ImagesTry KindTry(PictureKind kind, long seed = 1101)
    {
        var request = ImagesDraw.Singles(ImagesDraw.Request(Prompt, "blurry", ImagesControls.StartFor(kind) with { Seed = seed }, kind))[0];
        return new ImagesTry(1, kind.File(PictureFileRole.Model).FileName, kind.File(PictureFileRole.Vae).FileName, ImagePrediction.Auto, request,
            KeptPictureTests.Webp(832, 1216, 200), 832, 1216, TimeSpan.FromSeconds(27), Kind: kind.Kind);
    }

    /// <summary>Keep writes a kind's row: its kind, its three files, its flow shift; the row draws the same request again with the same model.</summary>
    [Fact]
    public void Keep_writes_a_kinds_row_that_draws_the_same_picture_again()
    {
        var made = KindTry(Qwen);
        var row = made.ToKeep();
        Assert.Equal(PictureModelKind.QwenImage, row.Kind);
        Assert.Equal("qwen-image-2512-Q6_K.gguf", row.Checkpoint);
        Assert.Equal("Qwen2.5-VL-7B-Instruct.Q8_0.gguf", row.TextEncoder);
        Assert.Equal("qwen_image_vae.safetensors", row.Vae);
        Assert.Equal(3.0, row.FlowShift);
        Assert.Empty(row.Problems());
        Assert.Equal(Body(made.Request), Body(row.ToRequest()));
        Assert.Equal(ImagesDraw.Model(@"D:\m\image", Qwen), row.ModelIn(@"D:\m\image"));
        // An SDXL try keeps as before: no kind, no text encoder.
        var sdxl = (made with { Kind = PictureModelKind.Sdxl, Checkpoint = "nova.safetensors", Vae = null }).ToKeep();
        Assert.Equal(PictureModelKind.Sdxl, sdxl.Kind);
        Assert.Null(sdxl.TextEncoder);
    }

    /// <summary>
    /// Make one like this on a kind's picture puts back everything but the seed; with Keep pressed the Draw sends the kept
    /// picture's own request byte for byte. No VAE from the vae folder comes back with it (a kind's VAE is its own file).
    /// </summary>
    [Fact]
    public void Make_one_like_this_with_keep_sends_a_kept_kind_pictures_own_request()
    {
        var picture = KindTry(Qwen, 4242).ToKeep();
        var like = ImagesDraw.Like(picture, ImagesControls.StartFor(Qwen));
        Assert.Null(like.Controls.Seed);
        Assert.Null(like.Controls.Sampling.Vae);
        Assert.Equal(4242, like.Seed);
        var again = ImagesDraw.Singles(ImagesDraw.Request(like.Prompt, like.NegativePrompt, like.Kept, Qwen))[0];
        Assert.Equal(Body(picture.ToRequest()), Body(again));
    }

    /// <summary>Upscale says why a kind's picture cannot be upscaled; an SDXL picture's source says nothing.</summary>
    [Fact]
    public void A_kinds_picture_cannot_be_upscaled_and_says_why()
    {
        var kindSource = UpscaleSource.Of(KindTry(Qwen));
        Assert.Equal(PictureModelKind.QwenImage, kindSource.Kind);
        Assert.Contains("Qwen-Image-2512 doesn’t take", ScreenNames.Plain(kindSource.KindProblem!));
        Assert.Null(UpscaleSource.Of(KindTry(Qwen) with { Kind = PictureModelKind.Sdxl }).KindProblem);
        Assert.Equal(PictureModelKind.QwenImage, UpscaleSource.Of(KindTry(Qwen).ToKeep())!.Kind);
    }

    [Fact]
    public void A_kept_pictures_model_is_named_by_its_kind()
    {
        var row = KindTry(Qwen).ToKeep();
        Assert.Equal("Qwen-Image-2512", ImagesPanels.ModelName(row));
        Assert.Equal("Qwen-Image-2512", ImagesPanels.ModelName(row.Checkpoint));
        Assert.Equal("FLUX.2 klein 9B", ImagesPanels.ModelName("flux-2-klein-9b.safetensors"));
        Assert.Equal("nova_v6", ImagesPanels.ModelName("illustrious/nova_v6.safetensors"));
        Assert.Contains("· Qwen-Image-2512 ·", ImagesPanels.KeptMeta(row, new DateTime(2026, 11, 30, 10, 0, 0)));
    }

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

    /// <summary>
    /// What Images draws with: a kind picked here while ready, else the checkpoint picked here, else Settings' kind while
    /// ready, else Settings' checkpoint. Picking a checkpoint ends the kind; picking a kind keeps the checkpoint for later.
    /// </summary>
    [Fact]
    public async Task Images_picks_its_own_kind_else_its_checkpoint_else_what_settings_chose()
    {
        var documents = new MemoryDocuments();
        var catalog = new ImageModelCatalog(documents);
        var memory = new ImagesMemory(documents);
        string[] installed = ["a.safetensors", "b.safetensors"];
        PictureModelKind[] ready = [PictureModelKind.QwenImage, PictureModelKind.ZImageTurbo];

        Assert.Equal((null, "a.safetensors"), memory.Pick(installed, ready, catalog));
        await catalog.ChooseKindAsync(PictureKinds.ZImageTurbo);
        Assert.Equal((PictureKinds.ZImageTurbo, null), memory.Pick(installed, ready, catalog));
        // Settings' kind with its files gone: Settings' checkpoint.
        Assert.Equal((null, "a.safetensors"), memory.Pick(installed, [PictureModelKind.QwenImage], catalog));

        await memory.ChooseAsync("b.safetensors");
        Assert.Equal((null, "b.safetensors"), memory.Pick(installed, ready, catalog));
        await memory.ChooseKindAsync(Qwen);
        Assert.Equal((Qwen, null), memory.Pick(installed, ready, catalog));
        Assert.Equal("b.safetensors", memory.Checkpoint);
        // Its files gone: the checkpoint picked here again.
        Assert.Equal((null, "b.safetensors"), memory.Pick(installed, [], catalog));
        await memory.ChooseAsync("b.safetensors");
        Assert.Null(memory.Kind);

        // Read back from the document as saved.
        await memory.ChooseKindAsync(Qwen);
        var reread = new ImagesMemory(documents);
        await reread.LoadAsync();
        Assert.Equal("qwen-image", reread.Kind);
        Assert.Null(catalog.ChosenKind == Qwen ? "Settings changed" : null);

        // What Settings' line says: Images follows Settings' kind only when nothing is picked in Images that comes first.
        Assert.True(reread.Follows(Qwen, installed, ready, catalog));
        await reread.ChooseAsync("a.safetensors");
        Assert.False(reread.Follows(PictureKinds.ZImageTurbo, installed, ready, catalog));
        // A deleted set is forgotten here too (as in Settings): getting it again does not make Images draw with it.
        await reread.ChooseKindAsync(Qwen);
        await reread.ForgetKindAsync(PictureKinds.ZImageTurbo);
        Assert.Equal("qwen-image", reread.Kind);
        await reread.ForgetKindAsync(Qwen);
        Assert.Null(reread.Kind);
        Assert.Equal((null, "a.safetensors"), reread.Pick(installed, ready, catalog));
    }

    /// <summary>
    /// A kind's controls are its own (sampling, shape) with the shared seed and count; saving them never touches the
    /// checkpoints' LoRAs, hires fix or size, and a checkpoint's controls read the same before and after.
    /// </summary>
    [Fact]
    public async Task A_kinds_controls_are_remembered_apart_and_leave_the_checkpoints_setup_alone()
    {
        var documents = new MemoryDocuments();
        var memory = new ImagesMemory(documents);
        var sdxl = memory.For("a.safetensors", Illustrious, PictureSize.Small) with
        {
            Loras = [new LoraUse("ink.safetensors", 0.7)],
            HiresOn = true,
        };
        sdxl = sdxl.At(PictureShape.Square, PictureSize.Normal);
        await memory.SaveAsync("a.safetensors", Illustrious, sdxl, PictureSize.Small);
        var before = memory.For("a.safetensors", Illustrious, PictureSize.Small);

        var start = memory.ForKind(Qwen);
        Assert.Equal(ImagesSampling.Of(Qwen), start.Sampling);
        Assert.Equal(Qwen.Size(PictureShape.Tall), (start.Width, start.Height));
        Assert.Empty(start.Loras);
        Assert.False(start.HiresOn);

        var (w, h) = Qwen.Size(PictureShape.Wide);
        await memory.SaveKindAsync(Qwen, start with { Width = w, Height = h, Sampling = start.Sampling with { Steps = 30 }, Count = 2 });
        var kind = memory.ForKind(Qwen);
        Assert.Equal(30, kind.Sampling.Steps);
        Assert.Equal((w, h), (kind.Width, kind.Height));
        Assert.Equal(2, kind.Count);
        Assert.True(memory.KindSamplingChanged(Qwen));
        Assert.False(ChangedMark.Sampling(ImagesSampling.Of(Qwen), Qwen));
        Assert.True(ChangedMark.Sampling(kind.Sampling, Qwen));
        // Another kind keeps its own numbers, at the same shape.
        Assert.Equal(ImagesSampling.Of(PictureKinds.Flux2Klein4B), memory.ForKind(PictureKinds.Flux2Klein4B).Sampling);
        Assert.Equal(PictureKinds.Flux2Klein4B.Size(PictureShape.Wide), (memory.ForKind(PictureKinds.Flux2Klein4B).Width, memory.ForKind(PictureKinds.Flux2Klein4B).Height));

        // The checkpoint's setup is as it was (the count is shared on purpose).
        var after = memory.For("a.safetensors", Illustrious, PictureSize.Small);
        Assert.Equal(before with { Count = 2 }, after with { Loras = before.Loras });
        Assert.Equal(before.Loras.Single(), after.Loras.Single());

        await memory.ResetKindSamplingAsync(Qwen);
        Assert.Equal(ImagesSampling.Of(Qwen), memory.ForKind(Qwen).Sampling);

        // A kind's numbers are never in the checkpoints' dictionary, and an unknown kind's are left out on reading.
        Assert.DoesNotContain("qwen-image", documents.Docs[ImagesMemory.Key].Split("\"Sampling\"")[1].Split("\"KindSampling\"")[0]);
        documents.Docs[ImagesMemory.Key] = documents.Docs[ImagesMemory.Key].Replace("\"KindSampling\":{}", "\"KindSampling\":{\"not-a-kind\":{\"Sampler\":\"euler\",\"Steps\":9,\"Guidance\":1}}");
        Assert.Contains("not-a-kind", documents.Docs[ImagesMemory.Key]);
        var reread = new ImagesMemory(documents);
        await reread.LoadAsync();
        Assert.Equal(PictureKinds.Flux2Klein4B.Size(PictureShape.Wide), (reread.ForKind(PictureKinds.Flux2Klein4B).Width, reread.ForKind(PictureKinds.Flux2Klein4B).Height));
        await reread.SaveKindAsync(PictureKinds.Flux2Klein4B, reread.ForKind(PictureKinds.Flux2Klein4B));
        Assert.DoesNotContain("not-a-kind", documents.Docs[ImagesMemory.Key]);
    }

    [Fact]
    public void The_line_under_the_settings_choice_says_images_and_story_pictures_draw_with_it_and_portraits_do_not()
    {
        // Since M33 step 5 story and chat pictures draw with the kind too; portraits stay on an SDXL checkpoint.
        Assert.Equal("Images and story and chat pictures draw with Qwen-Image-2512. Portraits draw with nova_v6.",
            ScreenNames.Plain(PictureKindDownloads.WhereUsed(Qwen, "nova_v6")));
        Assert.Contains("Portraits need an SDXL checkpoint.", PictureKindDownloads.WhereUsed(Qwen, null));
        Assert.Equal("Story and chat pictures draw with Qwen-Image-2512. Images draws with the model picked there. Pick Qwen-Image-2512 in its Model group to draw with it. Portraits draw with nova_v6.",
            ScreenNames.Plain(PictureKindDownloads.WhereUsed(Qwen, "nova_v6", imagesFollows: false)));
    }

    /// <summary>The door says what it is closed for; a video's words are as they were, letter for letter.</summary>
    [Fact]
    public void The_door_says_whether_a_video_or_a_picture_model_closed_it()
    {
        var door = new CardDoor();
        Assert.Null(door.PictureHolder);
        door.Close("Qwen-Image-2512");
        Assert.True(door.IsClosed);
        Assert.Equal("Qwen-Image-2512", door.PictureHolder);
        Assert.Equal("On the processor while Qwen-Image-2512 has the graphics card", CardGuestWords.SearchOnProcessorNow(door));
        Assert.StartsWith("While Qwen-Image-2512 has the graphics card, DOG.ai writes down", CardGuestWords.SpeechOnProcessorNow(door));
        Assert.Equal("Qwen-Image-2512 has the graphics card, so Chatterbox keeps off it until two minutes after the last picture.",
            CardVoiceModel.Chatterbox.Words.Away(door));
        Assert.NotNull(CardGuestWords.MeanwhileFor("Qwen-Image-2512", true, true, false));
        Assert.Null(CardGuestWords.MeanwhileFor("Qwen-Image-2512", false, false, false));

        // A video meanwhile: its words.
        door.Close();
        Assert.Null(door.PictureHolder);
        Assert.Equal(CardGuestWords.SearchOnProcessor, CardGuestWords.SearchOnProcessorNow(door));
        Assert.Equal(CardVoiceWords.Video, CardVoiceModel.Chatterbox.Words.Away(door));
        door.Open();
        Assert.Equal("Qwen-Image-2512", door.PictureHolder);
        door.Open("Qwen-Image-2512");
        Assert.False(door.IsClosed);
        Assert.Null(door.PictureHolder);
        Assert.Equal(CardGuestWords.SearchAbout, CardGuestWords.SearchAboutNow(door));
        // Still on the processor after the door a kind closed opened: the line under it says why it went there.
        door.Close("Qwen-Image-2512");
        door.Open("Qwen-Image-2512");
        Assert.StartsWith("While Qwen-Image-2512 has the graphics card", CardGuestWords.SearchAboutNow(door));

        Assert.Equal("A video is being made, so Chatterbox keeps off the graphics card until it’s done.", CardVoiceWords.Video);
        Assert.Equal("On the processor while a video is made", CardGuestWords.SearchOnProcessor);
    }
}
