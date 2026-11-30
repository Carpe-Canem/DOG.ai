using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Stories;
using DogAI.Core.Text;

namespace DogAI.Tests;

/// <summary>M33 step 5: story and chat pictures with a picture model that writes words.</summary>
public sealed class StoryKindPictureTests
{
    private static readonly PictureKind Qwen = PictureKinds.QwenImage;
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([Root, "src", .. parts]));

    private static readonly IReadOnlyList<Person> MaraTobin = [new("Mara", Pronoun.She), new("Tobin", Pronoun.He)];

    // ---- The lines offered ----

    [Fact]
    public void Quoted_lines_are_offered_with_the_speaker_the_speech_colours_give_them()
    {
        var lines = PictureProse.Lines(
            "At the crossroads Mara pulled up short and looked at Tobin. \"Did you bring the map?\" she asked. Tobin patted every pocket of his apron, then went pale. \"I thought you had it!\"",
            MaraTobin, out var tooLong);
        Assert.Equal(0, tooLong);
        Assert.Equal([new OfferedLine("Did you bring the map?", "Mara"), new OfferedLine("I thought you had it!", "Tobin")], lines);
    }

    [Fact]
    public void A_line_nobody_can_be_pinned_to_is_offered_without_a_speaker()
    {
        var lines = PictureProse.Lines("“Who goes there?” called a voice from the dark.", MaraTobin, out _);
        Assert.Equal([new OfferedLine("Who goes there?", null)], lines);
        // With nobody known (General), every line is offered without one.
        Assert.Null(Assert.Single(PictureProse.Lines("Mara said, \"Run!\"", [], out _)).Speaker);
    }

    [Fact]
    public void Lines_over_twelve_words_are_not_offered_and_are_counted()
    {
        var lines = PictureProse.Lines(
            "\"One two three four five six seven eight nine ten eleven twelve thirteen.\" Mara said. \"Short one.\" \"Short one.\"",
            MaraTobin, out var tooLong);
        Assert.Equal(1, tooLong);
        // The same line twice is offered once.
        Assert.Equal("Short one.", Assert.Single(lines).Words);
        Assert.Equal(12, PictureProse.WordCount("One two three four five six seven eight nine ten eleven twelve."));
    }

    [Fact]
    public void Words_go_between_the_prompts_double_quotes_on_one_line_without_double_quotes_of_their_own()
    {
        Assert.Equal("He said 'no' twice.", PictureProse.Clean("He said \"no\"\n twice."));
        Assert.Equal("Run!", PictureProse.Clean("*Run!*"));
        Assert.Equal("Then we'll be the first", PictureProse.Clean("Then we'll be the first,"));
        Assert.Equal("A speech bubble from Mara says \"It's 'fine'.\".", PictureProse.Clause(new WordsToShow("It's “fine”.", WordsKind.Speech, "Mara")));
        Assert.Equal("A speech bubble says \"Hello?\".", PictureProse.Clause(new WordsToShow("Hello?", WordsKind.Speech)));
        Assert.Equal("A large comic sound effect in bold letters reads \"KRUNCH!\".", PictureProse.Clause(new WordsToShow("KRUNCH!", WordsKind.Sound)));
        Assert.Equal("Across the top is the title in large decorative letters: \"The Salt Road\".", PictureProse.Clause(new WordsToShow("The Salt Road", WordsKind.Title)));
        Assert.Equal("A sign in the picture reads \"Fresh Bread Daily\".", PictureProse.Clause(new WordsToShow("Fresh Bread Daily", WordsKind.Sign)));
        // Words on a sign bring nobody into the picture.
        Assert.Empty(PictureProse.WithSpeakers([], [new("Fresh Bread Daily", WordsKind.Sign, "Mara")], 2));
    }

    // ---- The prose ----

    private static PictureScene Scene(params ScenePerson[] people) =>
        new("Mara raises a hand at the edge of the forest.", people, ["edge of a forest", "outdoors"], ["daylight"], ["upper body", "straight on"]);

    private static ScenePerson Person(string name, string kind = "girl", string[]? looks = null, string[]? clothing = null) =>
        new(name, kind, looks ?? [], clothing ?? [], ["serious"], ["standing"]);

    [Fact]
    public void Tag_looks_go_in_as_typed_after_the_name_and_the_words_follow_in_quotes()
    {
        var known = new[] { new PersonLooks("Mara", new Looks("1girl, elf, pointy ears, long hair, silver hair, green eyes")) };
        var (prompt, place) = PictureProse.Build(Scene(Person("Mara", clothing: ["a dark blue hooded cloak"])), known,
            [new WordsToShow("Stay close, the forest is listening.", WordsKind.Speech, "Mara")], 2);
        Assert.Equal(
            "An anime illustration with clean line art and cel shading. Mara raises a hand at the edge of the forest. " +
            "Mara: 1girl, elf, pointy ears, long hair, silver hair, green eyes. She wears a dark blue hooded cloak, serious, standing. " +
            "The scene: edge of a forest, outdoors, daylight. Framing: upper body. " +
            "A speech bubble from Mara says \"Stay close, the forest is listening.\".", prompt);
        Assert.Equal("edge of a forest, outdoors, daylight", place!.Line);
    }

    [Fact]
    public void An_age_in_the_looks_drops_young_and_someone_without_looks_gets_the_planners()
    {
        var (prompt, _) = PictureProse.Build(Scene(Person("Bram", "boy", ["an old man", "a white beard"]), Person(PictureScene.SomeoneElse, "other", ["a tall knight"]),
            Person("Ada", "girl", ["red hair"])), [], [], 3);
        Assert.Contains("Bram is a man: an old man, a white beard. He ", prompt);
        Assert.Contains("Someone else is a character: a tall knight. They ", prompt);
        Assert.Contains("Ada is a young woman: red hair. She ", prompt);
    }

    [Fact]
    public void The_looks_win_over_the_planners_colours_and_a_few_card_features_are_added()
    {
        var known = new[] { new PersonLooks("Mara", new Looks("1girl, silver hair, green eyes")) };
        var (prompt, _) = PictureProse.Build(Scene(Person("Mara", looks: ["red hair", "tall", "a scar on her cheek"])), known, [], 2);
        Assert.Contains("Mara: 1girl, silver hair, green eyes, tall, a scar on her cheek.", prompt);
        Assert.DoesNotContain("red hair", prompt);
    }

    [Fact]
    public void A_speaker_the_planner_left_out_is_put_in_and_the_two_person_limit_holds()
    {
        var words = new[] { new WordsToShow("I thought you had it!", WordsKind.Speech, "Tobin") };
        // Room left: Tobin is added.
        Assert.Equal(["Mara", "Tobin"], PictureProse.WithSpeakers([Person("Mara")], words, 2).Select(p => p.Name));
        // No room: the last person who says nothing gives way, never a speaker.
        var both = new[] { new WordsToShow("Did you bring the map?", WordsKind.Speech, "Mara"), words[0] };
        Assert.Equal(["Mara", "Tobin"], PictureProse.WithSpeakers([Person("Mara"), Person("Pip")], both, 2).Select(p => p.Name));
        Assert.Equal(["Mara", "Tobin"], PictureProse.WithSpeakers([Person("Mara"), Person("Pip")], words, 2).Select(p => p.Name));
        // A sound effect, a title and a line nobody is pinned to bring nobody in.
        Assert.Equal(["Mara"], PictureProse.WithSpeakers([Person("Mara")],
            [new("KRUNCH!", WordsKind.Sound), new("Hello?", WordsKind.Speech)], 2).Select(p => p.Name));
        var (prompt, _) = PictureProse.Build(Scene(Person("Mara")), [new PersonLooks("Tobin", new Looks("1boy, red hair"))], words, 2);
        Assert.Contains("Tobin: 1boy, red hair.", prompt);
        // A count tag in the Looks says what they are, whatever the planner thought (he, not they).
        Assert.Contains("Tobin: 1boy, red hair. He ", PictureProse.Build(Scene(Person("Tobin", "other")), [new PersonLooks("Tobin", new Looks("1boy, red hair"))], [], 2).Prompt);
    }

    [Fact]
    public void A_picture_without_words_ticked_has_no_quotes()
    {
        var (prompt, _) = PictureProse.Build(Scene(Person("Mara")), [], [], 2);
        Assert.DoesNotContain("\"", prompt);
        Assert.DoesNotContain("speech bubble", prompt);

        // A line the planner quoted in the moment, or quotes in the owner's Looks, are not words to show: made single.
        var quoted = new PictureScene("Mara whispers \"Stay close\" to Tobin.", [Person("Mara")], [], [], []);
        var (again, _) = PictureProse.Build(quoted, [new PersonLooks("Mara", new Looks("1girl, a “moon” tattoo"))], [], 2);
        Assert.DoesNotContain("\"", again);
        Assert.Contains("Mara whispers 'Stay close' to Tobin.", again);
        Assert.Contains("Mara: 1girl, a 'moon' tattoo.", again);
    }

    // ---- The rating ----

    [Fact]
    public void The_rating_is_held_by_a_negative_prompt_only_for_a_kind_with_real_guidance()
    {
        Assert.Contains("nudity", PictureRatings.KindNegative(Qwen, PictureRating.General));
        // General only (the owner, 2026-11-30): the other levels were not tried, so they send none.
        Assert.Equal("", PictureRatings.KindNegative(PictureKinds.QwenImage21, PictureRating.Sensitive));
        Assert.Equal("", PictureRatings.KindNegative(Qwen, PictureRating.Questionable));
        Assert.Equal("", PictureRatings.KindNegative(Qwen, PictureRating.Explicit));
        Assert.True(PictureRatings.KindHoldsByNegative(Qwen, PictureRating.General));
        Assert.False(PictureRatings.KindHoldsByNegative(Qwen, PictureRating.Sensitive));
        foreach (var kind in new[] { PictureKinds.ZImageTurbo, PictureKinds.Flux2Klein4B, PictureKinds.Flux2Klein9B })
        {
            Assert.False(PictureRatings.KindHoldsByNegative(kind));
            Assert.Equal("", PictureRatings.KindNegative(kind, PictureRating.General));
        }
        // No rating words in the prompt for any kind: it takes none.
        Assert.All(PictureKinds.All, k => Assert.False(k.Takes.RatingWords));
    }

    // ---- The tries ----

    [Fact]
    public async Task A_kinds_try_sends_the_kinds_own_request_and_keeps_a_kind_row_that_draws_it_again()
    {
        var engine = new PortraitTests.WebpEngine();
        var tries = new PictureTries(engine);
        var @base = Qwen.Request("A fox says \"Hi\".", PictureShape.Wide, -1, PictureRatings.KindNegative(Qwen, PictureRating.General));
        var made = await tries.DrawKindAsync(@"C:\models\image", Qwen, @base, PictureShape.Tall, "a moment");

        // The kind's model, its own size for the shape asked (Tall), WebP as kept pictures are, its flow shift, no LoRAs or hires fix.
        Assert.Equal(PictureKinds.ModelFor(@"C:\models\image", Qwen), engine.Model);
        var sent = Assert.Single(engine.Requests);
        Assert.Equal((Qwen.Size(PictureShape.Tall).Width, Qwen.Size(PictureShape.Tall).Height), (sent.Width, sent.Height));
        Assert.Equal(Qwen.Request(@base.Prompt, PictureShape.Tall, -1, @base.NegativePrompt).ForKeeping() with { Preview = false, PreviewEvery = 4 }, sent);
        Assert.Equal(sent with { Seed = made.Base.Seed, Preview = false }, made.Request with { PreviewEvery = 4 });
        Assert.Same(Qwen, made.Kind);
        Assert.Equal("Qwen-Image-2512", made.ModelName);

        var row = made.ToKeep(PictureOwners.Message, 7);
        Assert.Equal(PictureModelKind.QwenImage, row.Kind);
        Assert.Equal(Qwen.File(PictureFileRole.TextEncoder).FileName, row.TextEncoder);
        Assert.Empty(row.Problems());
        // A kept row reads its LoRAs back as an empty list where the try had none: the same request, field for field.
        Assert.Empty(row.ToRequest().Loras!);
        Assert.Equal(made.Request, row.ToRequest() with { Loras = null });

        // Taken back in (the passage's picture reopened): its own request and kind, never an SDXL card's.
        row.Image = made.Image;
        row.Id = 3;
        var adopted = tries.Adopt(row, CheckpointSettings.ForFamily(ImageFamily.Illustrious));
        Assert.Same(Qwen, adopted.Kind);
        Assert.Equal(made.Request, adopted.Request with { Loras = null });
        Assert.Equal(PictureShape.Tall, adopted.Shape);

        // Try again: the same prompt with a new seed; Edit and redraw: the prompt and shape, the seed kept.
        var again = await tries.TryAgainAsync(@"C:\models\image", made);
        Assert.Equal(-1, engine.Requests[^1].Seed);
        Assert.Equal(made.Base.Prompt, again.Base.Prompt);
        var redrawn = await tries.RedrawAsync(@"C:\models\image", made, "Another prompt.", PictureQuality.Fine, PictureShape.Square, PictureSize.Small);
        Assert.Equal((Qwen.Size(PictureShape.Square).Width, Qwen.Size(PictureShape.Square).Height, made.Base.Seed, (object?)null),
            (engine.Requests[^1].Width, engine.Requests[^1].Height, engine.Requests[^1].Seed, (object?)engine.Requests[^1].Hires));
        Assert.Same(Qwen, redrawn.Kind);
        await Assert.ThrowsAsync<InvalidOperationException>(() => tries.MakeLargerAsync(@"C:\models\image", made, 1.5));
    }

    // ---- What the maker draws with ----

    private static readonly IReadOnlyList<string> Installed = ["a.safetensors", "c.safetensors"];
    private static readonly IReadOnlyList<PictureModelKind> Ready = [PictureModelKind.QwenImage, PictureModelKind.Flux2Klein4B];

    [Fact]
    public async Task Story_and_chat_makers_follow_the_settings_kind_and_portraits_never_get_one()
    {
        var catalog = new ImageModelCatalog(new MemoryDocumentStore());
        await catalog.ChooseAsync("c.safetensors");
        await catalog.ChooseKindAsync(Qwen);
        var held = new MakerCheckpoint();
        Assert.Equal((Qwen, (string?)null), held.Pick(Installed, catalog, Ready, withKinds: true));
        Assert.Equal(((PictureKind?)null, "c.safetensors"), held.Pick(Installed, catalog, Ready, withKinds: false));
        // The kind's files not ready: the checkpoint.
        Assert.Equal(((PictureKind?)null, "c.safetensors"), held.Pick(Installed, catalog, [], withKinds: true));
    }

    [Fact]
    public async Task A_kind_picked_in_a_maker_is_held_and_picking_what_settings_gives_lets_it_go()
    {
        var catalog = new ImageModelCatalog(new MemoryDocumentStore());
        await catalog.ChooseAsync("c.safetensors");
        var held = new MakerCheckpoint();
        held.HoldKind(PictureKinds.Flux2Klein4B, Installed, catalog, Ready);
        Assert.Equal(PictureKinds.Flux2Klein4B, held.HeldKind);
        Assert.Null(held.Held);
        Assert.Equal((PictureKinds.Flux2Klein4B, (string?)null), held.Pick(Installed, catalog, Ready, withKinds: true));
        // Portraits are not moved by it: they draw with Settings' checkpoint.
        Assert.Equal(((PictureKind?)null, "c.safetensors"), held.Pick(Installed, catalog, Ready, withKinds: false));
        Assert.Equal("c.safetensors", held.Among(Installed, catalog));
        Assert.Null(held.Held);

        // A checkpoint picked in a portrait's maker never takes story makers off their kind.
        held.Hold("a.safetensors", Installed, catalog);
        Assert.Equal("a.safetensors", held.Held);
        Assert.Equal((PictureKinds.Flux2Klein4B, (string?)null), held.Pick(Installed, catalog, Ready, withKinds: true));
        Assert.Equal(((PictureKind?)null, "a.safetensors"), held.Pick(Installed, catalog, Ready, withKinds: false));

        // A checkpoint picked in a story maker while Settings chose a kind: held for stories (it is not what Settings gives
        // there), and the portraits' hold is not touched.
        await catalog.ChooseKindAsync(Qwen);
        held.Hold("c.safetensors", Installed, catalog, Ready, withKinds: true);
        Assert.Equal("c.safetensors", held.HeldForStories);
        Assert.Null(held.HeldKind);
        Assert.Equal("a.safetensors", held.Held);
        Assert.Equal(((PictureKind?)null, "c.safetensors"), held.Pick(Installed, catalog, Ready, withKinds: true));
        // Picking Settings' kind again lets the hold go.
        held.HoldKind(Qwen, Installed, catalog, Ready);
        Assert.Null(held.HeldKind);
        Assert.Null(held.HeldForStories);
        Assert.Equal((Qwen, (string?)null), held.Pick(Installed, catalog, Ready, withKinds: true));
    }

    [Fact]
    public void Only_the_story_and_chat_maker_offers_the_kinds()
    {
        var pictures = Source("DogAI.UI", "Components", "Images", "MessagePictures.razor");
        Assert.Contains("WithKinds=\"true\"", pictures);
        foreach (var page in new[] { "CharacterEditor.razor", "Personas.razor" })
            Assert.DoesNotContain("WithKinds", Source("DogAI.UI", "Pages", page));
        // A kind's picture never goes through the SDXL start-size check (it would answer Small), nor PicturePrompt.Assemble.
        var maker = Source("DogAI.UI", "Components", "Images", "PictureMaker.razor");
        Assert.Contains("PictureProse.Build(", maker);
        Assert.Contains("_tries.DrawKindAsync(", maker);
    }
}
