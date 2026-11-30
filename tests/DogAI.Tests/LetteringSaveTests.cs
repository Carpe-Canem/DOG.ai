using DogAI.Core.Images;
using DogAI.Engine.Images;

namespace DogAI.Tests;

/// <summary>
/// M34 step 4: Save as a file… and the story exports with the lettering baked in, and Leave room for bubbles. The baking
/// itself is the page's (lettering.js bake, checked in the app); these pin the names, where it is offered, and that a
/// picture request is unchanged with the choice off.
/// </summary>
public class LetteringSaveTests
{
    private static readonly CheckpointSettings Illustrious = CheckpointSettings.ForFamily(ImageFamily.Illustrious);
    private static readonly CheckpointSettings Sdxl = CheckpointSettings.ForFamily(ImageFamily.Sdxl);

    private static string Ui(string file) => File.ReadAllText(Path.Combine(LetteringTests.Repo, "src", "DogAI.UI", file));

    private static readonly PictureScene Scene = new("Mara talks by the fire.",
        [new ScenePerson("Mara", "girl", ["silver hair"], ["cloak"], ["smile"], ["sitting"])], ["tavern"], ["firelight"], ["upper body"]);

    // ---- Saving ----

    [Fact]
    public void A_clean_picture_keeps_its_old_name_and_a_lettered_one_is_a_png_beside_it()
    {
        Assert.Equal("picture-4000000123.webp", LetteringSave.CleanFileName(4000000123));
        Assert.Equal("picture-4000000123-lettered.png", LetteringSave.LetteredFileName(4000000123));
        Assert.EndsWith("*.png", LetteringSave.PngFilter);
        Assert.EndsWith("*.webp", LetteringSave.WebpFilter);
    }

    [Fact]
    public void Only_a_layer_with_pieces_is_baked_in()
    {
        Assert.False(LetteringSave.Bakes(null));
        Assert.False(LetteringSave.Bakes(new Lettering(960, 640, [])));
        var piece = LetteringPiece.Of(LetteringKind.Caption, new LetteringBox(0.1, 0.1, 0.3, 0.1), words: "Later that night");
        Assert.True(LetteringSave.Bakes(new Lettering(960, 640, [piece])));
    }

    [Fact]
    public void Every_place_that_saves_a_picture_saves_through_the_one_component()
    {
        foreach (var file in new[] { "Pages/ImagesMake.razor", "Components/Images/KeptPictures.razor", "Components/Images/MessagePictures.razor" })
        {
            var razor = Ui(file);
            Assert.Contains("<PictureSave ", razor);
            Assert.DoesNotContain("$\"picture-{", razor);
            Assert.DoesNotContain("\"WebP picture (*.webp)", razor);
        }
        var save = Ui("Components/Images/PictureSave.razor");
        Assert.Contains("LetteringBake.BakeAsync", save);
        Assert.Contains("LetteringSave.LetteredFileName", save);
        Assert.Contains("LetteringSave.CleanFileName", save);
    }

    [Fact]
    public void The_story_exports_bake_a_lettered_picture_and_keep_the_rest_as_before()
    {
        var story = Ui("Pages/Story.razor");
        Assert.Contains("Letterings.GetAsync(id)", story);
        Assert.Contains("LetteringBake.BakeAsync(JS, webp, layer, LetteringSave.JpegType, LetteringSave.EpubJpegQuality)", story);
        Assert.Contains("LetteringBake.BakeAsync(JS, webp, layer, LetteringSave.PngType)", story);
        // Unlettered: the kept WebP in a web page, toJpeg at 92 in a book, as before M34.
        Assert.Contains("new StoryExport.ExportPicture(webp, \"image/webp\")", story);
        Assert.Contains("\"toJpeg\"", story);
        Assert.Equal(0.92, LetteringSave.EpubJpegQuality);
    }

    [Fact]
    public void Baking_uses_the_screens_own_drawing_and_writes_no_file()
    {
        var js = Ui("wwwroot/js/lettering.js");
        var bake = js[js.IndexOf("export async function bake", StringComparison.Ordinal)..];
        bake = bake[..bake.IndexOf("\n}\n", StringComparison.Ordinal)];
        Assert.Contains("await fonts()", bake);
        Assert.Contains("drawLayer(ctx, layer)", bake);
        Assert.Contains("img.naturalWidth", bake);
        Assert.DoesNotContain("download", bake);
    }

    // ---- Leave room for bubbles ----

    [Fact]
    public void The_choice_is_a_piece_of_the_prompt_and_off_gives_the_box_back()
    {
        const string typed = "masterpiece, 1girl, tavern, ";
        var speech = BubbleRoom.Set(typed, BubbleChoice.Speech);
        Assert.Equal("masterpiece, 1girl, tavern, blank speech bubble, ", speech);
        Assert.Equal(BubbleChoice.Speech, BubbleRoom.Of(speech));
        var thought = BubbleRoom.Set(speech, BubbleChoice.Thought);
        Assert.Equal("masterpiece, 1girl, tavern, thought bubble, ", thought);
        Assert.Equal(BubbleChoice.Thought, BubbleRoom.Of(thought));
        Assert.Equal(typed, BubbleRoom.Set(thought, BubbleChoice.Off));
        Assert.Equal(BubbleChoice.Off, BubbleRoom.Of(typed));
        // Never twice, and a word inside a longer piece is not the choice.
        Assert.Equal(speech, BubbleRoom.Set(speech, BubbleChoice.Speech));
        Assert.Equal(BubbleChoice.Off, BubbleRoom.Of("a blank speech bubble on a sign"));
    }

    [Fact]
    public void The_two_tags_are_tags_the_tag_list_keeps()
    {
        // Check my tags offers no change to what the row put in.
        foreach (var choice in new[] { BubbleChoice.Speech, BubbleChoice.Thought })
            Assert.Empty(TagCheck.Offers(BubbleRoom.Set("", choice), PromptBox.Prompt, TagList.Bundled, new HashSet<string>()));
    }

    [Fact]
    public void It_is_offered_only_for_a_checkpoint_trained_on_tags()
    {
        Assert.True(BubbleRoom.Offered(Illustrious, null));
        Assert.False(BubbleRoom.Offered(Sdxl, null));
        Assert.False(BubbleRoom.Offered(null, null));
        Assert.False(BubbleRoom.Offered(Illustrious, PictureKinds.Default));
    }

    [Fact]
    public void Off_sends_the_request_of_before_byte_for_byte()
    {
        var before = PicturePrompt.Assemble(Scene, new PictureOrder(Illustrious, Shape: PictureShape.Wide, Seed: 7));
        var off = PicturePrompt.Assemble(Scene, new PictureOrder(Illustrious, Shape: PictureShape.Wide, Seed: 7, Bubbles: BubbleChoice.Off));
        Assert.Equal(SdApi.Body(before.Request, 7).ToJsonString(), SdApi.Body(off.Request, 7).ToJsonString());
        Assert.DoesNotContain("bubble", before.Request.Prompt);
    }

    [Fact]
    public void A_choice_puts_its_tag_at_the_very_end_and_leaves_the_rest_alone()
    {
        var before = PicturePrompt.Assemble(Scene, new PictureOrder(Illustrious, Shape: PictureShape.Wide, Seed: 7));
        foreach (var (choice, tag) in new[] { (BubbleChoice.Speech, "blank speech bubble"), (BubbleChoice.Thought, "thought bubble") })
        {
            var with = PicturePrompt.Assemble(Scene, new PictureOrder(Illustrious, Shape: PictureShape.Wide, Seed: 7, Bubbles: choice));
            Assert.Equal(before.Request.Prompt + ", " + tag, with.Request.Prompt);
            Assert.Equal(SdApi.Body(before.Request with { Prompt = with.Request.Prompt }, 7).ToJsonString(), SdApi.Body(with.Request, 7).ToJsonString());
            Assert.Equal(before.Request.NegativePrompt, with.Request.NegativePrompt);
            Assert.Equal(before.Subject, with.Subject);
        }
    }

    [Fact]
    public void A_sentence_checkpoint_never_gets_a_bubble_tag()
    {
        var before = PicturePrompt.Assemble(Scene, new PictureOrder(Sdxl, Seed: 7));
        var with = PicturePrompt.Assemble(Scene, new PictureOrder(Sdxl, Seed: 7, Bubbles: BubbleChoice.Speech));
        Assert.Equal(before.Request.Prompt, with.Request.Prompt);
    }

    [Fact]
    public void Images_and_the_maker_offer_it_only_where_it_was_tried()
    {
        var make = Ui("Pages/ImagesMake.razor");
        Assert.Contains("@if (BubbleRoom.Offered(_card, _kind))", make);
        Assert.Contains("Session.Type(BubbleRoom.Set(Session.Prompt, bubbles), Session.Negative)", make);
        var maker = Ui("Components/Images/PictureMaker.razor");
        // Where pictures can be lettered (WithKinds: story, chat and General pictures), never on portraits; memory only.
        Assert.Contains("BubblesOffered => WithKinds && _checkpoint is not null && BubbleRoom.Offered(_settings, _kind)", maker);
        Assert.Contains("Bubbles: BubblesOffered ? _bubbles : BubbleChoice.Off", maker);
        Assert.Contains("private BubbleChoice _bubbles;", maker);
        // A review's prompt was built with the choice of its plan: the list waits, as the checkpoint list does.
        Assert.Contains("id=\"maker-bubbles\" @bind=\"_bubbles\" disabled=\"@(Busy || _review is not null)\"", maker);
    }
}
