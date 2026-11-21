using DogAI.Core.Images;

namespace DogAI.Tests;

/// <summary>
/// M27 step 1: the card's body in the scene planner. Each person's card gets room of its own, the people block says it is
/// for how they look, the scene form's looks ask for the body (with the anthro rule), and a person with Looks gets those
/// Looks first and exactly as typed, then a few checked features the planner read in their card, never one the Looks hold.
/// </summary>
public sealed class CardBodyTests
{
    private static readonly CheckpointSettings Illustrious = CheckpointSettings.ForFamily(ImageFamily.Illustrious);
    private static readonly CheckpointSettings Sdxl = CheckpointSettings.ForFamily(ImageFamily.Sdxl);

    private static readonly TagList Tags = TagList.Read(new StringReader(string.Join('\n',
        "1girl\t6000000", "1boy\t1500000", "solo\t5000000",
        "long_hair\t500000", "blonde_hair\t1600000\tblond_hair yellow_hair", "red_hair\t700000", "green_eyes\t900000", "grey_eyes\t100000",
        "scar_on_cheek\t8000", "freckles\t200000", "muscular\t140000", "tall\t1600", "petite\t18000", "elf\t70000", "pointy_ears\t900000",
        "anthro\t3000000", "wolf\t7000", "beard\t80000", "ponytail\t300000", "apron\t100000", "smile\t3000000", "standing\t900000", "forest\t90000")));

    private static ScenePerson Person(string name, string kind, params string[] looks) => new(name, kind, looks, ["apron"], ["smile"], ["standing"]);

    private static PictureScene Scene(params ScenePerson[] people) => new("A moment.", people, ["forest"], [], ["cowboy shot"]);

    // ---- The form ----

    [Fact]
    public void The_scene_form_asks_for_the_body_with_the_anthro_rule_and_only_additions_for_people_with_looks()
    {
        var cast = new[] { new CastEntry("Brenna", true, "A smith.", "1girl, red hair"), new CastEntry("Tavik", false, "A ferryman.") };
        var form = PictureWriter.SceneInstruction(PromptStyle.Tags, cast, 2, portrait: false);

        Assert.Contains(PictureWriter.SceneLooksTags, form);
        Assert.Contains("build, height and apparent age (\"muscular\", \"tall\", \"petite\", \"slim\", \"mature female\", \"old man\")", form);
        Assert.Contains("what they are when not human (\"elf\", \"anthro\", \"wolf\", \"robot\")", form);
        Assert.Contains("    " + PictureWriter.AnthroPerson + PictureWriter.AnthroLooksKind + "\n", form);
        // No sentence on animals on four legs: with one, a passing cat became a person four to six times as often.
        Assert.DoesNotContain("four legs", form);
        Assert.Equal(PictureWriter.AnthroLooksKind + "An animal that stands on four legs, a pet or a wild animal, has the kind \"other\", and its looks start with its animal (\"dog\", \"cat\", \"horse\") and \"feral\".\n",
            PictureWriter.AnthroLooks);
        Assert.Contains(PictureWriter.AddToLooks(["Brenna"]), form);
        Assert.Contains("For Brenna: their known looks are given with who they are", form);
        Assert.Contains($"at most {PictureWriter.MaxAddedToLooks}, what they are and their build and height first", form);
        Assert.Contains("no other hair or eye colour", form);
        Assert.DoesNotContain("Leave it empty for", form);
        Assert.DoesNotContain("hair, eyes, skin and other lasting features", form);

        var sentences = PictureWriter.SceneInstruction(PromptStyle.Sentences, cast, 2, portrait: false);
        Assert.Contains(PictureWriter.SceneLooksSentences, sentences);
        Assert.Contains(PictureWriter.AddToLooks(["Brenna"]), sentences);
    }

    [Fact]
    public void A_portraits_form_is_as_before()
    {
        var form = PictureWriter.SceneInstruction(PromptStyle.Tags, [new CastEntry("Mara", true)], 1, portrait: true);
        Assert.Contains("  - looks: hair, eyes, skin and other lasting features. Leave it empty: Mara's looks are already known and are added for you.\n", form);
        Assert.DoesNotContain(PictureWriter.SceneLooksTags, form);
        Assert.DoesNotContain(PictureWriter.AnthroLooksKind, form);

        var without = PictureWriter.SceneInstruction(PromptStyle.Tags, [new CastEntry("Mara", false)], 1, portrait: true);
        Assert.Contains("  - looks: hair, eyes, skin and other lasting features.\n", without);
    }

    [Fact]
    public void A_scene_entry_with_looks_but_without_their_words_is_still_left_alone()
    {
        var form = PictureWriter.SceneInstruction(PromptStyle.Tags, [new CastEntry("Mara", true), new CastEntry("Ben", false)], 2, portrait: false);
        Assert.Contains("Leave it empty for Mara: their looks are already known", form);
        Assert.DoesNotContain("For Mara: their known looks", form);
    }

    // ---- The people block and its cut ----

    [Fact]
    public void Each_card_gets_two_thousand_characters_on_one_line_under_a_heading_about_how_they_look()
    {
        Assert.Equal(2000, PictureWriter.MaxCastAboutLength);
        var filler = string.Concat(Enumerable.Repeat("She mends nets by the river.\n", 60)); // 1,740 characters
        var about = filler + "She is very tall and heavily muscled. " + string.Concat(Enumerable.Repeat("She likes rain. ", 40)) + "LASTWORD";
        Assert.True(about.IndexOf("very tall", StringComparison.Ordinal) is > 1700 and < 1800);

        var block = PictureWriter.CastBlock([new CastEntry("Brenna", false, about), new CastEntry("Nobody", false)]);

        Assert.StartsWith("Who these people are (use it for how they look, and for what they wear when the passage does not say):\n- Brenna: She mends nets by the river. She mends", block);
        Assert.Contains("She is very tall and heavily muscled.", block);
        Assert.DoesNotContain("LASTWORD", block);
        Assert.DoesNotContain("\n- Nobody", block);
        var line = block.Split('\n')[1];
        Assert.InRange(line.Length, "- Brenna: ".Length + 1940, "- Brenna: ".Length + 2000);
        Assert.EndsWith("She likes", line); // cut at a space, not inside "rain"
        Assert.EndsWith("\n\n", block);
    }

    [Fact]
    public void A_person_with_looks_has_them_shown_as_known_and_nobody_with_neither_is_listed()
    {
        var block = PictureWriter.CastBlock([new CastEntry("Mara", true, null, "1girl, Silver Hair"), new CastEntry("Ben", false, "A cook.")]);
        Assert.Equal(
            "Who these people are (use it for how they look, and for what they wear when the passage does not say):\n" +
            "- Mara: (Nothing is written about them.)\n" +
            "  Their known looks, added to the picture for you as they are: 1girl, Silver Hair\n" +
            "- Ben: A cook.\n\n", block);
        Assert.Equal("", PictureWriter.CastBlock([new CastEntry("Ben", false)]));
    }

    // ---- Looks plus the card ----

    [Fact]
    public void Looks_go_first_exactly_as_typed_and_the_additions_after_them_checked_and_never_repeating_a_looks_tag()
    {
        // "blond hair" is "blonde hair" to the tag check; "long hair" is in the Looks as written; "1girl" is a count tag.
        var scene = Scene(Person("Lysa", "girl", "blond hair", "long hair", "1girl", "elf", "Petite", "scar on cheek", "green eyes", "beard", "ponytail"));
        var looks = new Looks("1girl, Blonde Hair,  long_hair , (pointy ears:1.2)");

        var picture = PicturePrompt.Assemble(scene, new PictureOrder(Illustrious, [new PersonLooks("Lysa", looks)]), Tags);

        Assert.Equal("1girl, solo, Blonde Hair, long_hair, (pointy ears:1.2), elf, petite, scar on cheek, green eyes, apron, smile, standing, forest, cowboy shot", picture.Subject);
    }

    [Fact]
    public void An_addition_never_repeats_a_looks_tag_in_any_spelling_the_tag_check_reads_alike()
    {
        var scene = Scene(Person("Brenna", "girl", "blonde hair", "red_hair", "Muscular", "tall"));
        var picture = PicturePrompt.Assemble(scene, new PictureOrder(Illustrious, [new PersonLooks("Brenna", new Looks("1girl, blond hair, red hair, muscular"))]), Tags);

        Assert.Equal("1girl, solo, blond hair, red hair, muscular, tall, apron, smile, standing, forest, cowboy shot", picture.Subject);
    }

    [Fact]
    public void With_three_people_at_most_three_are_added_and_someone_without_looks_keeps_the_planners_looks()
    {
        var scene = Scene(
            Person("Ann", "girl", "elf", "tall", "freckles", "green eyes", "scar on cheek"),
            Person("Bo", "boy", "beard", "muscular"),
            Person("Cy", "girl", "red hair", "grey eyes"));
        var order = new PictureOrder(Illustrious, [new PersonLooks("Ann", new Looks("1girl, long hair")), new PersonLooks("Bo", new Looks("1boy, Blonde Hair"))]);

        var subject = PicturePrompt.Assemble(scene, order, Tags).Subject;

        // Ann: three added, the fourth and fifth not; Bo: his two; Cy has no Looks, so the planner's are hers (up to six).
        // (Bo's apron, smile and standing are Ann's already: one prompt names a tag once.)
        Assert.Equal("2girls, 1boy, long hair, elf, tall, freckles, apron, smile, standing, Blonde Hair, beard, muscular, red hair, grey eyes, forest, cowboy shot", subject);
    }

    [Fact]
    public void An_addition_never_gives_hair_eyes_fur_or_skin_another_colour_than_the_looks_do()
    {
        var scene = Scene(Person("Tavik", "boy", "blue hair", "brown eyes", "white fur", "anthro", "long hair", "pale skin"));
        var subject = PicturePrompt.Assemble(scene, new PictureOrder(Illustrious, [new PersonLooks("Tavik", new Looks("1boy, (grey eyes:1.1), Silver_Hair"))]), Tags).Subject;
        // Hair and eyes are settled; fur, skin and a hair length are not.
        Assert.StartsWith("1boy, solo, (grey eyes:1.1), Silver_Hair, ", subject);
        Assert.DoesNotContain("blue hair", subject);
        Assert.DoesNotContain("brown eyes", subject);

        Assert.Equal(["eyes", "hair"], PicturePrompt.ColouredParts(["a woman with long Silver hair and grey eyes"]).Order());
        Assert.Empty(PicturePrompt.ColouredParts(["long hair", "pointy ears", "scar on cheek"]));
        Assert.True(PicturePrompt.Recolours("short dark red hair", ["hair"]));
        Assert.False(PicturePrompt.Recolours("grey fur", ["hair", "eyes"]));

        var sentences = PicturePrompt.Assemble(Scene(Person("Ann", "girl", "jet black hair", "very tall")),
            new PictureOrder(Sdxl, [new PersonLooks("Ann", new Looks("a woman with long silver hair"))]), Tags).Subject;
        Assert.Equal("cowboy shot, a woman with long silver hair, very tall, apron, smile, standing, forest", sentences);
    }

    [Fact]
    public void A_person_count_written_as_looks_is_never_added()
    {
        var scene = Scene(Person("Tavik", "boy", "1boy", "solo", "2girls", "anthro", "wolf"));
        var subject = PicturePrompt.Assemble(scene, new PictureOrder(Illustrious, [new PersonLooks("Tavik", new Looks("1boy, grey eyes"))]), Tags).Subject;
        Assert.Equal("1boy, solo, grey eyes, anthro, wolf, apron, smile, standing, forest, cowboy shot", subject);
    }

    [Fact]
    public void For_sentences_the_looks_stay_as_typed_and_new_phrases_follow_them()
    {
        var scene = Scene(Person("Brenna", "girl", "short red hair", "very tall", "heavily muscled", "freckles", "grey eyes", "big hands"));
        var subject = PicturePrompt.Assemble(scene, new PictureOrder(Sdxl, [new PersonLooks("Brenna", new Looks("a woman with Short Red Hair and grey eyes"))]), Tags).Subject;

        Assert.Equal("cowboy shot, a woman with Short Red Hair and grey eyes, very tall, heavily muscled, freckles, big hands, apron, smile, standing, forest", subject);
    }
}
