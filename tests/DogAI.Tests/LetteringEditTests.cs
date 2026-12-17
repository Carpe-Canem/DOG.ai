using System.Security.Cryptography;
using DogAI.Core.Images;
using DogAI.Core.Text;

namespace DogAI.Tests;

/// <summary>
/// The <b>Letter…</b> editor (M34 step 3): the rules the page's changes go through (adding, moving, kinds, which bubbles
/// <b>Write the lines</b> fills and how its lines land), a try's lettering in memory, the bundled fonts, and where the
/// button and the drawn layer are.
/// </summary>
public sealed class LetteringEditTests
{
    private static Lettering Wide(params LetteringPiece[] pieces) => new(960, 640, pieces);

    private static LetteringPiece Found(double x = 0.5, double y = 0.4) =>
        new(LetteringKind.Speech, LetteringShape.Found, new LetteringBox(x, y, 0.1, 0.3), null, "", Lettering.UsualFont(LetteringKind.Speech),
            Inside: new FoundInside([new(x, y), new(x + 0.1, y), new(x + 0.1, y + 0.3), new(x, y + 0.3)], new LetteringBox(x + 0.01, y + 0.05, 0.08, 0.2)));

    // ---- Places ----

    [Theory]
    [InlineData(-0.5, -1, 0.3, 0.2)]
    [InlineData(0.9, 0.95, 0.3, 0.2)]
    [InlineData(0.2, 0.2, 0.0001, 3)]
    [InlineData(double.NaN, 0.1, double.PositiveInfinity, 0.2)]
    public void A_box_from_the_page_is_made_to_fit_the_picture(double x, double y, double w, double h)
    {
        var box = LetteringEdit.Clamp(new LetteringBox(x, y, w, h));
        Assert.InRange(box.W, Lettering.MinSide, 1);
        Assert.InRange(box.H, Lettering.MinSide, 1);
        Assert.InRange(box.X, 0, 1 - box.W + 1e-12);
        Assert.InRange(box.Y, 0, 1 - box.H + 1e-12);
        var layer = Wide(LetteringPiece.Of(LetteringKind.Speech, new LetteringBox(0.1, 0.1, 0.2, 0.2), new LetteringPoint(0.2, 0.5)));
        var placed = LetteringEdit.Place(layer, 0, new LetteringBox(x, y, w, h), new LetteringPoint(2, -1));
        Assert.Null(placed.Problem());
        Assert.Equal(new LetteringPoint(1, 0), placed.Pieces[0].Tail);
    }

    [Fact]
    public void A_bubble_the_picture_drew_stays_where_it_is()
    {
        var layer = Wide(Found());
        Assert.Same(layer, LetteringEdit.Place(layer, 0, new LetteringBox(0, 0, 0.5, 0.5), null));
        Assert.Same(layer, LetteringEdit.Place(layer, 5, new LetteringBox(0, 0, 0.5, 0.5), null));
    }

    [Fact]
    public void A_bubble_without_a_tail_gets_none_by_being_moved()
    {
        var layer = Wide(LetteringPiece.Of(LetteringKind.Speech, new LetteringBox(0.1, 0.1, 0.2, 0.2)));
        Assert.Null(LetteringEdit.Place(layer, 0, new LetteringBox(0.3, 0.3, 0.2, 0.2), new LetteringPoint(0.5, 0.9)).Pieces[0].Tail);
    }

    // ---- Kinds ----

    [Fact]
    public void A_found_bubble_stays_the_pictures_as_speech_or_a_thought_and_becomes_dogais_own_as_anything_else()
    {
        var found = Found();
        var thought = LetteringEdit.ChangeKind(found, LetteringKind.Thought);
        Assert.Equal((LetteringKind.Thought, LetteringShape.Found), (thought.Kind, thought.Shape));
        Assert.NotNull(thought.Inside);
        var caption = LetteringEdit.ChangeKind(found, LetteringKind.Caption);
        Assert.Equal((LetteringShape.Box, (FoundInside?)null, (LetteringPoint?)null), (caption.Shape, caption.Inside, caption.Tail));
        var shout = LetteringEdit.ChangeKind(found, LetteringKind.Shout);
        Assert.Equal(LetteringShape.Spiky, shout.Shape);
        Assert.NotNull(shout.Tail);
        Assert.Equal(LetteringFace.Bangers, shout.Font.Face);
        foreach (var kind in Enum.GetValues<LetteringKind>())
            Assert.Null(Wide(LetteringEdit.ChangeKind(found, kind)).Problem());
    }

    [Fact]
    public void A_kind_change_takes_the_kinds_outline_and_font_and_keeps_the_size()
    {
        var speech = LetteringPiece.Of(LetteringKind.Speech, new LetteringBox(0.1, 0.1, 0.2, 0.2), new LetteringPoint(0.2, 0.6), "Hi") with
        {
            Font = new LetteringFont(LetteringFace.ComicNeue, Bold: true, Size: 0.06),
        };
        var sound = LetteringEdit.ChangeKind(speech, LetteringKind.Sound);
        Assert.Equal((LetteringShape.None, (LetteringPoint?)null, LetteringFace.Bangers, false, (double?)0.06),
            (sound.Shape, sound.Tail, sound.Font.Face, sound.Font.Bold, sound.Font.Size));
        var back = LetteringEdit.ChangeKind(sound, LetteringKind.Speech);
        Assert.NotNull(back.Tail);
        Assert.Equal("Hi", back.Words);
        foreach (var from in Enum.GetValues<LetteringKind>())
        foreach (var to in Enum.GetValues<LetteringKind>())
            Assert.Null(Wide(LetteringEdit.ChangeKind(LetteringPiece.Of(from, new LetteringBox(0.1, 0.1, 0.3, 0.2), new LetteringPoint(0.3, 0.8)), to)).Problem());
    }

    [Fact]
    public void Bold_and_italics_go_with_a_face_that_has_none()
    {
        var font = new LetteringFont(LetteringFace.ComicNeue, true, true, 0.05);
        Assert.Equal(new LetteringFont(LetteringFace.Bangers, false, false, 0.05), LetteringEdit.WithFace(font, LetteringFace.Bangers));
        Assert.Equal(font with { Face = LetteringFace.ComicNeue }, LetteringEdit.WithFace(font, LetteringFace.ComicNeue));
    }

    // ---- Adding ----

    [Theory]
    [InlineData(960, 640)]
    [InlineData(640, 960)]
    [InlineData(768, 768)]
    [InlineData(1216, 832)]
    [InlineData(2432, 1664)]
    public void Every_kind_can_be_added_until_the_picture_is_full(int width, int height)
    {
        var layer = Lettering.Empty(width, height);
        var kinds = Enum.GetValues<LetteringKind>();
        for (var i = 0; i < Lettering.MaxPieces; i++)
        {
            layer = LetteringEdit.Add(layer, kinds[i % kinds.Length])!;
            Assert.NotNull(layer);
            Assert.Null(layer.Problem());
        }
        Assert.Null(LetteringEdit.Add(layer, LetteringKind.Speech));
        // A new bubble points down from its middle; a caption and a sound effect have no tail.
        Assert.All(layer.Pieces, p => Assert.Equal(Lettering.TakesTail(p.Kind), p.Tail is not null));
        Assert.All(layer.Pieces.Where(p => p.Tail is not null), p => Assert.True(p.Tail!.Value.Y >= p.Box.Bottom - 1e-9));
    }

    [Fact]
    public void Add_bubbles_puts_one_along_the_top_for_each_speaker_who_has_none()
    {
        var (layer, added) = LetteringEdit.AddForSpeakers(Lettering.Empty(960, 640), ["Mara", "Tobin", "mara"]);
        Assert.Equal(2, added);
        Assert.Equal(["Mara", "Tobin"], layer.Pieces.Select(p => p.Speaker));
        Assert.All(layer.Pieces, p => Assert.True(p.Box.Y < 0.1 && p.Tail is not null && p.Kind == LetteringKind.Speech && p.Words == ""));
        Assert.True(layer.Pieces[0].Box.Right <= layer.Pieces[1].Box.X);
        Assert.Null(layer.Problem());
        Assert.Equal(0, LetteringEdit.AddForSpeakers(layer, ["Mara", "Tobin"]).Added);
        var (alone, one) = LetteringEdit.AddForSpeakers(Lettering.Empty(640, 960), []);
        Assert.Equal(1, one);
        Assert.Null(alone.Pieces[0].Speaker);
        Assert.Null(alone.Problem());
    }

    [Fact]
    public void Find_bubbles_adds_what_is_not_there_already_and_stops_when_full()
    {
        var bubble = new FoundBubble(480, 256, 96, 192, new LetteringBox(0.5, 0.4, 0.1, 0.3), Found().Inside!);
        var other = new FoundBubble(96, 64, 96, 192, new LetteringBox(0.1, 0.1, 0.1, 0.3), Found(0.1, 0.1).Inside!);
        var (layer, added) = LetteringEdit.AddFound(Lettering.Empty(960, 640), [bubble, other]);
        Assert.Equal(2, added);
        Assert.Null(layer.Problem());
        Assert.Equal(0, LetteringEdit.AddFound(layer, [bubble, other]).Added);
        // One of DOG.ai's own bubbles over a found one keeps it out too.
        var own = Wide(LetteringPiece.Of(LetteringKind.Speech, new LetteringBox(0.48, 0.38, 0.14, 0.34)));
        Assert.Equal(1, LetteringEdit.AddFound(own, [bubble, other]).Added);
        var full = new Lettering(960, 640, Enumerable.Range(0, Lettering.MaxPieces).Select(_ => LetteringPiece.Of(LetteringKind.Caption, new LetteringBox(0.9, 0.9, 0.05, 0.05))).ToList());
        Assert.Equal(0, LetteringEdit.AddFound(full, [bubble]).Added);
    }

    [Theory]
    [InlineData(960, 640, 960, 640)]
    [InlineData(640, 960, 640, 960)]
    [InlineData(768, 768, 768, 768)]
    [InlineData(1216, 832, 948, 648)]
    [InlineData(2432, 1664, 948, 648)]
    [InlineData(1280, 1856, 651, 944)]
    public void Find_bubbles_judges_a_picture_at_the_pixels_it_was_measured_at(int w, int h, int fw, int fh)
    {
        var (gw, gh) = LetteringEdit.FinderSize(w, h);
        Assert.Equal((fw, fh), (gw, gh));
        Assert.True((long)gw * gh <= BubbleFinder.MaxPixels);
    }

    // ---- Write the lines ----

    [Fact]
    public void Write_the_lines_fills_empty_bubbles_first_then_the_models_and_never_the_owners()
    {
        var box = new LetteringBox(0.1, 0.1, 0.2, 0.2);
        var mine = LetteringPiece.Of(LetteringKind.Speech, box, words: "My own words");
        var model = LetteringPiece.Of(LetteringKind.Speech, box, words: "The model's") with { From = WordsFrom.Written };
        var empty = LetteringPiece.Of(LetteringKind.Thought, box);
        var caption = LetteringPiece.Of(LetteringKind.Caption, box);
        Assert.Equal([3, 1], LetteringEdit.ToFill(Wide(mine, model, caption, empty)));
        Assert.Equal([1], LetteringEdit.ToFill(Wide(mine, model, caption)));
        Assert.Empty(LetteringEdit.ToFill(Wide(mine, caption)));
        Assert.Equal([0, 1], LetteringEdit.ToFill(Wide(empty, empty, empty)));
    }

    [Fact]
    public void The_word_limit_is_the_smallest_room_within_the_forms_bounds()
    {
        Assert.Equal(7, LetteringEdit.Limit([12, 7]));
        Assert.Equal(LetteringEdit.MostWords, LetteringEdit.Limit([80]));
        Assert.InRange(LetteringEdit.MostWords, LetteringWriter.MinLimit, LetteringWriter.MaxLimit);
        Assert.Null(LetteringEdit.Limit([12, 1]));
        Assert.Null(LetteringEdit.Limit([]));
    }

    [Fact]
    public void The_models_lines_go_to_the_speakers_bubble_and_are_marked_until_the_owner_types()
    {
        var box = new LetteringBox(0.1, 0.1, 0.2, 0.2);
        var layer = Wide(LetteringPiece.Of(LetteringKind.Speech, box, speaker: "Mara"), LetteringPiece.Of(LetteringKind.Speech, box, speaker: "Tobin"));
        var lines = new WrittenLines([new WrittenLine("Tobin", "I thought you had it!", 2, false), new WrittenLine("Mara", "Did you bring the map?", 1, false)], Shortened: true, 0);
        var filled = LetteringEdit.Fill(layer, [0, 1], lines);
        Assert.Equal(("Did you bring the map?", "I thought you had it!"), (filled.Pieces[0].Words, filled.Pieces[1].Words));
        Assert.All(filled.Pieces, p => Assert.Equal(WordsFrom.Shortened, p.From));
        Assert.Null(filled.Problem());
        Assert.Equal(WordsFrom.Owner, filled.Pieces[0].WithWords("Mine now").From);
        // A line with nobody's bubble takes the next one; fewer lines than bubbles leave the rest as they were.
        var one = LetteringEdit.Fill(Wide(LetteringPiece.Of(LetteringKind.Speech, box), LetteringPiece.Of(LetteringKind.Speech, box)), [0, 1],
            new WrittenLines([new WrittenLine("Ilse", "Hold still.", null, false)], Shortened: false, 1));
        Assert.Equal(("Hold still.", "Ilse", WordsFrom.Written, ""), (one.Pieces[0].Words, one.Pieces[0].Speaker, one.Pieces[0].From, one.Pieces[1].Words));
    }

    // ---- Chat replies (only story passages were tried in step 2) ----

    [Fact]
    public void A_chat_replys_lines_are_found_past_its_actions_and_markdown()
    {
        var mara = new[] { new LetteringPerson("Mara", Pronoun.She) };
        var lines = LetteringWriter.Lines("*Mara raises a hand and listens to the trees.* \"Stay close, the forest is listening,\" she whispers. \"Now.\"", mara);
        Assert.Equal(["Stay close, the forest is listening,", "Now."], lines.Select(l => l.Words));
        // A quote wrapped in bold (**"Now."**) is not found, as the speech colours do not colour it (Quotations' rule):
        // it is left as it is, so colour and lettering keep agreeing.
        Assert.Single(LetteringWriter.Lines("\"Stay close.\" **\"Now.\"**", mara));
        Assert.All(lines, l => Assert.Equal("Mara", l.Speaker));
        // A group reply as the prompt shows it ("Name: …") keeps its quoted line.
        Assert.Single(LetteringWriter.Lines("Tobin: *grins* \"Race you there!\"", [new LetteringPerson("Tobin", Pronoun.He)]));
        // A reply that speaks without quotation marks has no spoken lines: the form for new lines is used.
        var unquoted = LetteringWriter.Form("Stay close. The forest is listening.", mara, 1, 8);
        Assert.False(unquoted.Shorten);
    }

    // ---- For the page ----

    [Fact]
    public void The_page_gets_each_pieces_word_box_worked_out_here_and_nothing_else_of_a_found_inside()
    {
        var layer = Wide(LetteringPiece.Of(LetteringKind.Caption, new LetteringBox(0.1, 0.1, 0.3, 0.1), words: "Later…"), Found());
        var json = LetteringEdit.PageJson(layer);
        Assert.Contains("\"kind\":\"Caption\"", json);
        Assert.Contains("\"shape\":\"Found\"", json);
        Assert.Contains("\"text\":{", json);
        Assert.Contains("\"outline\":[[", json);
        Assert.DoesNotContain("\"inside\"", json);
        Assert.Contains($"\"smallest\":{LetteringEdit.SmallestFit}", json);
    }

    // ---- A try's lettering ----

    [Fact]
    public void A_tries_lettering_follows_its_picture_bytes_and_goes_when_emptied()
    {
        var held = new TryLettering();
        var image = new byte[] { 1, 2, 3 };
        var changes = 0;
        held.Changed += () => changes++;
        Assert.Null(held.Of(image));
        var layer = Wide(LetteringPiece.Of(LetteringKind.Speech, new LetteringBox(0.1, 0.1, 0.2, 0.2)));
        held.Set(image, layer);
        Assert.Same(layer, held.Of(image));
        Assert.Null(held.Of(new byte[] { 1, 2, 3 })); // another try's picture, even with the same bytes
        held.Set(image, Lettering.Empty(960, 640));
        Assert.Null(held.Of(image));
        Assert.Equal(2, changes);
    }

    // ---- The fonts ----

    [Theory]
    [InlineData("ComicNeue-Regular.ttf", 57_248, "a0ee5a37c8b27c4db0700137d928598b1e23b0089e1546a8961909176b779360")]
    [InlineData("ComicNeue-Bold.ttf", 55_716, "3e7e5fccfd7e0788f317b43312151c1bd5cf058c9697a8d83eac3939050bd61e")]
    [InlineData("ComicNeue-Italic.ttf", 54_392, "e06bfd1552f5c9464c5665733ffd69239b0593885dbb9e059688a5900f78cf98")]
    [InlineData("ComicNeue-BoldItalic.ttf", 55_928, "5c312c2a2fa64eee82f3b87fcfab8f3b12a5e59b043124401d322eb323cfbf16")]
    [InlineData("Bangers-Regular.ttf", 93_148, "4160a7311de9342674cce9160cde9fcbb30f48190397d86ff1b70b455af65824")]
    [InlineData("PatrickHand-Regular.ttf", 214_772, "0f173b3e6cb6d1af25babf7f0057c5ac4ee11f9992b0469bb817e967ef4ad0fc")]
    public void The_fonts_are_the_ones_whose_licence_was_read_unchanged(string file, long bytes, string sha256)
    {
        var path = Path.Combine(LetteringTests.Repo, "src", "DogAI.UI", "wwwroot", "fonts", file);
        var data = File.ReadAllBytes(path);
        Assert.Equal(bytes, data.LongLength);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(data)));
        var css = File.ReadAllText(Path.Combine(LetteringTests.Repo, "src", "DogAI.UI", "wwwroot", "css", "app.css"));
        Assert.Contains($"url(\"../fonts/{file}\")", css);
        var notices = File.ReadAllText(Path.Combine(LetteringTests.Repo, "src", "DogAI.App", "licenses", "THIRD-PARTY-NOTICES.txt"));
        Assert.Contains("SIL Open Font License, Version 1.1", notices);
        Assert.Contains(file.StartsWith("ComicNeue") ? "ComicNeue-*.ttf" : file, notices);
    }

    [Fact]
    public void The_fonts_are_bundled_and_nothing_is_loaded_from_outside()
    {
        var css = File.ReadAllText(Path.Combine(LetteringTests.Repo, "src", "DogAI.UI", "wwwroot", "css", "app.css"));
        Assert.DoesNotContain("url(http", css);
        Assert.DoesNotContain("url(\"http", css);
        var js = File.ReadAllText(Path.Combine(LetteringTests.Repo, "src", "DogAI.UI", "wwwroot", "js", "lettering.js"));
        foreach (var bad in new[] { "fetch(", "http", "innerHTML", "XMLHttpRequest", "localStorage" })
            Assert.DoesNotContain(bad, js);
    }

    // ---- Where Letter… is ----

    private static string Ui(string file) => File.ReadAllText(Path.Combine(LetteringTests.Repo, "src", "DogAI.UI", file));

    [Fact]
    public void Letter_is_on_images_kept_pictures_and_story_and_chat_pictures_and_never_on_portraits()
    {
        Assert.Contains("id=\"images-letter\"", Ui("Pages/ImagesMake.razor"));
        Assert.Contains("id=\"kept-letter\"", Ui("Components/Images/KeptPictures.razor"));
        Assert.Contains("id=\"picture-letter\"", Ui("Components/Images/MessagePictures.razor"));
        foreach (var portrait in new[] { "Pages/CharacterEditor.razor", "Pages/Personas.razor", "Components/Images/PictureMaker.razor", "Components/Images/LooksBox.razor" })
        {
            var text = Ui(portrait);
            Assert.DoesNotContain("LetteringEditor", text);
            Assert.DoesNotContain("Add text…", text);
        }
    }

    [Theory]
    [InlineData("Components/Images/KeptPictures.razor")]
    [InlineData("Components/Images/MessagePictures.razor")]
    [InlineData("Pages/ImagesMake.razor")]
    public void Each_host_draws_again_after_the_editors_save(string file)
    {
        // The editor calls OnSave as a plain Func, which does not draw its host again: without StateHasChanged the
        // dialog stayed open after Save in Kept pictures (seen in the app, M34 step 3).
        var text = Ui(file).Replace("\r\n", "\n");
        var at = text.IndexOf("Task<string?> SaveLetteringAsync(", StringComparison.Ordinal);
        Assert.True(at >= 0, file);
        var body = text[at..text.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
        Assert.Contains("StateHasChanged();", body);
    }

    [Theory]
    [InlineData("Components/Stories/StoryThread.razor", "<img src=\"@src\" alt=\"Picture of this passage\" />")]
    [InlineData("Components/Chat/ChatThread.razor", "<img src=\"@src\" alt=\"Picture of this reply\" />")]
    [InlineData("Components/Images/MessagePictures.razor", "id=\"picture-large\"")]
    [InlineData("Components/Images/KeptPictures.razor", "id=\"kept-large\"")]
    [InlineData("Components/Images/KeptPictures.razor", "loading=\"lazy\" />")]
    [InlineData("Pages/ImagesMake.razor", "<img id=\"images-picture\"")]
    public void The_layer_is_drawn_right_after_every_picture_it_belongs_to(string file, string img)
    {
        var lines = Ui(file).Replace("\r\n", "\n").Split('\n');
        var at = Array.FindIndex(lines, l => l.Contains(img, StringComparison.Ordinal));
        Assert.True(at >= 0, $"{img} not in {file}");
        Assert.Contains("<LetteringLayer ", lines[at + 1]);
    }
}
