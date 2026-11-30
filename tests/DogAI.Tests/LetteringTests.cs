using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Text;

namespace DogAI.Tests;

/// <summary>M34 step 2: the lettering layer, its checks, the bubble finder and the line form.</summary>
public sealed class LetteringTests
{
    // ---- The layer ----

    private static LetteringBox Box(double x = 0.1, double y = 0.1, double w = 0.3, double h = 0.2) => new(x, y, w, h);

    private static FoundInside Inside() => new([new(0.1, 0.1), new(0.4, 0.1), new(0.4, 0.3), new(0.1, 0.3)], new LetteringBox(0.15, 0.15, 0.2, 0.1));

    [Fact]
    public void Each_kind_starts_with_its_own_outline_and_font_and_only_bubbles_take_a_tail()
    {
        var tip = new LetteringPoint(0.5, 0.9);
        Assert.Equal(LetteringShape.Oval, LetteringPiece.Of(LetteringKind.Speech, Box(), tip).Shape);
        Assert.Equal(LetteringShape.Cloud, LetteringPiece.Of(LetteringKind.Thought, Box(), tip).Shape);
        Assert.Equal(LetteringShape.Oval, LetteringPiece.Of(LetteringKind.Whisper, Box(), tip).Shape);
        Assert.True(LetteringPiece.Of(LetteringKind.Whisper, Box()).Font.Italic);
        Assert.Equal(new LetteringFont(LetteringFace.Bangers), LetteringPiece.Of(LetteringKind.Shout, Box(), tip).Font);
        Assert.Equal(LetteringShape.Spiky, LetteringPiece.Of(LetteringKind.Shout, Box(), tip).Shape);
        var caption = LetteringPiece.Of(LetteringKind.Caption, Box(), tip);
        Assert.Equal(LetteringShape.Box, caption.Shape);
        Assert.Null(caption.Tail);
        var sound = LetteringPiece.Of(LetteringKind.Sound, Box(), tip, "KRUNCH!");
        Assert.Equal(LetteringShape.None, sound.Shape);
        Assert.Equal(LetteringFace.Bangers, sound.Font.Face);
        Assert.Null(sound.Tail);
        Assert.Equal(tip, LetteringPiece.Of(LetteringKind.Speech, Box(), tip).Tail);

        var layer = new Lettering(960, 640, Enum.GetValues<LetteringKind>().Select(k => LetteringPiece.Of(k, Box(), tip, "Hello there.")).ToList());
        Assert.Null(layer.Problem());
    }

    public static TheoryData<string, Func<LetteringPiece, LetteringPiece>> Broken => new()
    {
        { "box past the edge", p => p with { Box = new LetteringBox(0.8, 0.1, 0.3, 0.2) } },
        { "box before the edge", p => p with { Box = new LetteringBox(-0.01, 0.1, 0.3, 0.2) } },
        { "box too small", p => p with { Box = new LetteringBox(0.1, 0.1, 0.005, 0.2) } },
        { "box not a number", p => p with { Box = new LetteringBox(double.NaN, 0.1, 0.3, 0.2) } },
        { "tail outside", p => p with { Tail = new LetteringPoint(1.2, 0.5) } },
        { "tail on a caption", p => p with { Kind = LetteringKind.Caption, Shape = LetteringShape.Box, Tail = new LetteringPoint(0.5, 0.5) } },
        { "a caption as a cloud", p => p with { Kind = LetteringKind.Caption, Shape = LetteringShape.Cloud, Tail = null } },
        { "a whisper found", p => p with { Kind = LetteringKind.Whisper, Shape = LetteringShape.Found, Tail = null, Inside = Inside() } },
        { "bold Bangers", p => p with { Font = new LetteringFont(LetteringFace.Bangers, Bold: true) } },
        { "italic Patrick Hand", p => p with { Font = new LetteringFont(LetteringFace.PatrickHand, Italic: true) } },
        { "font too large", p => p with { Font = new LetteringFont(Size: 0.6) } },
        { "font too small", p => p with { Font = new LetteringFont(Size: 0.001) } },
        { "an unknown kind", p => p with { Kind = (LetteringKind)99 } },
        { "an unknown face", p => p with { Font = new LetteringFont((LetteringFace)7) } },
        { "words not cleaned", p => p with { Words = "two  spaces" } },
        { "words with a control character", p => p with { Words = "bell\u0007" } },
        { "speaker not cleaned", p => p with { Speaker = " Mara " } },
        { "found without its inside", p => p with { Shape = LetteringShape.Found, Tail = null } },
        { "found with a tail", p => p with { Shape = LetteringShape.Found, Inside = Inside() } },
        { "an inside on a drawn bubble", p => p with { Inside = Inside() } },
        { "an outline of two points", p => p with { Shape = LetteringShape.Found, Tail = null, Inside = new FoundInside([new(0.1, 0.1), new(0.2, 0.2)], Box()) } },
        { "an outline outside", p => p with { Shape = LetteringShape.Found, Tail = null, Inside = Inside() with { Outline = [new(0.1, 0.1), new(1.4, 0.1), new(0.4, 0.3)] } } },
        { "too many outline points", p => p with { Shape = LetteringShape.Found, Tail = null, Inside = Inside() with { Outline = Enumerable.Range(0, Lettering.MaxOutline + 1).Select(i => new LetteringPoint(0.5, i / 1000.0)).ToList() } } },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void A_piece_out_of_bounds_is_refused(string what, Func<LetteringPiece, LetteringPiece> breakIt)
    {
        var good = LetteringPiece.Of(LetteringKind.Speech, Box(), new LetteringPoint(0.3, 0.6), "Hello.", "Mara");
        Assert.Null(new Lettering(960, 640, [good]).Problem());
        Assert.True(new Lettering(960, 640, [breakIt(good)]).Problem() is not null, what);
    }

    [Fact]
    public void A_layer_holds_at_most_twelve_pieces_for_a_picture_that_can_be()
    {
        var piece = LetteringPiece.Of(LetteringKind.Speech, Box(), words: "Hi.");
        Assert.Null(new Lettering(960, 640, Enumerable.Repeat(piece, Lettering.MaxPieces).ToList()).Problem());
        Assert.NotNull(new Lettering(960, 640, Enumerable.Repeat(piece, Lettering.MaxPieces + 1).ToList()).Problem());
        Assert.NotNull(new Lettering(0, 640, [piece]).Problem());
        Assert.NotNull(new Lettering(960, Lettering.MaxSide + 1, [piece]).Problem());
        Assert.Null(Lettering.Empty(960, 640).Problem());
    }

    [Theory]
    [InlineData("  Hello   there.  ", "Hello there.")]
    [InlineData("Line one\r\nLine two\rLine three", "Line one\nLine two\nLine three")]
    [InlineData("a\n\n\n\nb", "a\n\nb")]
    [InlineData("\n\nlead and trail\n\n", "lead and trail")]
    [InlineData("tab\there", "tab here")]
    [InlineData("bell\u0007 and escape\u001b[31m", "bell and escape[31m")]
    [InlineData("\u202Eevil\u202C \u2066isolate\u2069", "evil isolate")]
    [InlineData("\uFEFFbom", "bom")]
    [InlineData("left\u200Fmark", "left\u200Fmark")]
    [InlineData("1\n2\n3\n4\n5\n6\n7\n8", "1\n2\n3\n4\n5\n6 7 8")]
    [InlineData(null, "")]
    public void Words_from_outside_are_cleaned(string? given, string expected) =>
        Assert.Equal(expected, Lettering.CleanWords(given));

    [Fact]
    public void Words_are_cut_at_the_limit_never_through_a_character()
    {
        var emoji = "😀"; // two chars
        var words = new string('a', Lettering.MaxWordsLength - 1) + emoji;
        var clean = Lettering.CleanWords(words);
        Assert.Equal(new string('a', Lettering.MaxWordsLength - 1), clean);
        Assert.Equal(Lettering.MaxWordsLength, Lettering.CleanWords(new string('b', 1000)).Length);
        Assert.Equal("Mara of the river villages", Lettering.CleanSpeaker("  Mara\nof the\u202E river  villages "));
        Assert.Null(Lettering.CleanSpeaker(" \u0007 "));
        Assert.Equal(Lettering.MaxSpeakerLength, Lettering.CleanSpeaker(new string('n', 200))!.Length);
    }

    [Fact]
    public void A_layer_is_stored_as_text_and_read_back_the_same()
    {
        var layer = new Lettering(960, 640,
        [
            LetteringPiece.Of(LetteringKind.Speech, Box(), new LetteringPoint(0.3, 0.6), "The pass is closed!\nWe go by sea.", "Tobin")
                with { From = WordsFrom.Shortened, Font = new LetteringFont(Bold: true, Size: 0.04) },
            LetteringPiece.Of(LetteringKind.Sound, Box(0.6, 0.6, 0.3, 0.2), null, "KRUNCH!"),
            new LetteringPiece(LetteringKind.Thought, LetteringShape.Found, Box(0.1, 0.5), null, "Ça va ? 大丈夫", new LetteringFont(LetteringFace.PatrickHand), "Ilse", WordsFrom.Written, Inside()),
        ]);
        var json = layer.PiecesJson();
        Assert.Contains("\"kind\":\"Speech\"", json);
        Assert.Contains("\"face\":\"PatrickHand\"", json);
        var back = Lettering.Read(960, 640, json)!;
        Assert.Equal(layer.Width, back.Width);
        Assert.Equal(layer.Pieces.Count, back.Pieces.Count);
        for (var i = 0; i < layer.Pieces.Count; i++)
        {
            var (a, b) = (layer.Pieces[i], back.Pieces[i]);
            Assert.Equal(a with { Inside = null }, b with { Inside = null });
            Assert.Equal(a.Inside?.Outline, b.Inside?.Outline);
            Assert.Equal(a.Inside?.TextBox, b.Inside?.TextBox);
        }
        Assert.Equal(json, back.PiecesJson());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[null]")]
    [InlineData("[{\"kind\":\"Laser\",\"shape\":\"Oval\",\"box\":{\"x\":0.1,\"y\":0.1,\"w\":0.2,\"h\":0.2},\"words\":\"\",\"font\":{}}]")]
    [InlineData("[{\"kind\":\"Speech\",\"shape\":\"Oval\",\"box\":{\"x\":0.9,\"y\":0.1,\"w\":0.2,\"h\":0.2},\"words\":\"\",\"font\":{}}]")]
    [InlineData("[{\"kind\":\"Speech\",\"shape\":\"Oval\",\"box\":{\"x\":0.1,\"y\":0.1,\"w\":0.2,\"h\":0.2},\"words\":\"\",\"font\":{\"face\":\"C:\\\\Windows\\\\Fonts\\\\x.ttf\"}}]")]
    public void A_damaged_or_foreign_row_reads_as_no_lettering(string json) =>
        Assert.Null(Lettering.Read(960, 640, json));

    [Fact]
    public void A_stored_row_is_cleaned_again_when_read()
    {
        var json = "[{\"kind\":\"Speech\",\"shape\":\"Oval\",\"box\":{\"x\":0.1,\"y\":0.1,\"w\":0.2,\"h\":0.2},\"words\":\"  \\u202Ehi\\u0007  there \",\"speaker\":\" Mara\\n\",\"font\":{}}]";
        var piece = Assert.Single(Lettering.Read(960, 640, json)!.Pieces);
        Assert.Equal("hi there", piece.Words);
        Assert.Equal("Mara", piece.Speaker);
        Assert.Equal(WordsFrom.Owner, piece.From);
        Assert.Null(Lettering.Read(960, 640, "[" + string.Join(",", Enumerable.Repeat(json[1..^1], Lettering.MaxPieces + 1)) + "]"));
        Assert.Null(Lettering.Read(960, 640, new string(' ', Lettering.MaxJsonLength + 1)));
    }

    [Fact]
    public void A_redrawn_picture_gets_the_words_with_found_bubbles_made_dogais_own()
    {
        var found = new LetteringPiece(LetteringKind.Speech, LetteringShape.Found, Box(), null, "We leave tonight.", new LetteringFont(), "Mara", WordsFrom.Shortened, Inside());
        var thought = found with { Kind = LetteringKind.Thought, Words = "Hm." };
        var own = LetteringPiece.Of(LetteringKind.Caption, Box(0.5, 0.7), words: "Later…");
        var carried = new Lettering(960, 640, [found, thought, own]).CarriedTo(1216, 832);
        Assert.Equal((1216, 832), (carried.Width, carried.Height));
        Assert.Equal(found with { Shape = LetteringShape.Oval, Inside = null }, carried.Pieces[0]);
        Assert.Equal(LetteringShape.Cloud, carried.Pieces[1].Shape);
        Assert.Null(carried.Pieces[1].Inside);
        Assert.Equal(own, carried.Pieces[2]);
        Assert.Null(carried.Problem());
        Assert.Equal(WordsFrom.Owner, found.WithWords("Mine now").From);
    }

    [Fact]
    public void The_words_go_inside_the_outline()
    {
        var oval = LetteringPiece.Of(LetteringKind.Speech, new LetteringBox(0.2, 0.2, 0.4, 0.2));
        var text = LetteringFit.TextBox(oval, 960, 640);
        Assert.Equal(0.4 / Math.Sqrt(2), text.W, 6);
        Assert.Equal(0.4, text.X + text.W / 2, 6); // centred
        var caption = LetteringPiece.Of(LetteringKind.Caption, new LetteringBox(0, 0, 1, 0.1));
        var inner = LetteringFit.TextBox(caption, 1000, 1000);
        Assert.Equal(0.006, inner.X, 6); // 6% of the shorter side, 100 px
        Assert.Equal(0.006, inner.Y, 6);
        var found = new LetteringPiece(LetteringKind.Speech, LetteringShape.Found, Box(), null, "", new LetteringFont(), Inside: Inside());
        Assert.Equal(Inside().TextBox, LetteringFit.TextBox(found, 960, 640));
    }

    // ---- The bubble finder ----

    private const int W = 960, H = 640;

    /// <summary>A scene of 960 × 640 (a story picture's size): a green, slightly noisy ground (neither light nor dark).</summary>
    private static byte[] Scene(int seed = 1)
    {
        var random = new Random(seed);
        var rgba = new byte[W * H * 4];
        for (var i = 0; i < W * H; i++)
        {
            var n = random.Next(-6, 7);
            rgba[i * 4] = (byte)(90 + n); rgba[i * 4 + 1] = (byte)(160 + n); rgba[i * 4 + 2] = (byte)(100 + n); rgba[i * 4 + 3] = 255;
        }
        return rgba;
    }

    private static void Ellipse(byte[] rgba, double cx, double cy, double rx, double ry, (byte R, byte G, byte B) fill, int outline)
    {
        for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
            {
                double px = x + 0.5 - cx, py = y + 0.5 - cy;
                if (Math.Pow(px / rx, 2) + Math.Pow(py / ry, 2) <= 1) Put(rgba, x, y, fill);
                else if (outline > 0 && Math.Pow(px / (rx + outline), 2) + Math.Pow(py / (ry + outline), 2) <= 1) Put(rgba, x, y, (20, 20, 25));
            }
    }

    private static void Rect(byte[] rgba, int x0, int y0, int w, int h, (byte R, byte G, byte B) colour)
    {
        for (var y = y0; y < y0 + h; y++)
            for (var x = x0; x < x0 + w; x++) Put(rgba, x, y, colour);
    }

    private static void Put(byte[] rgba, int x, int y, (byte R, byte G, byte B) c)
    {
        var p = (y * W + x) * 4;
        rgba[p] = c.R; rgba[p + 1] = c.G; rgba[p + 2] = c.B; rgba[p + 3] = 255;
    }

    private static readonly (byte, byte, byte) Paper = (248, 248, 246);

    [Fact]
    public void An_empty_bubble_with_a_dark_outline_is_found_with_its_inside()
    {
        var rgba = Scene();
        Ellipse(rgba, 300, 200, 120, 80, Paper, 4);
        var bubble = Assert.Single(BubbleFinder.Find(rgba, W, H));
        Assert.InRange(bubble.X, 178, 182);
        Assert.InRange(bubble.W, 236, 242);
        Assert.InRange(bubble.H, 156, 162);
        Assert.Equal(bubble.X / (double)W, bubble.Box.X, 9);

        // The inside's outline covers the ellipse (within a few percent) and stays inside the picture.
        var outline = bubble.Inside.Outline;
        Assert.InRange(outline.Count, 8, Lettering.MaxOutline);
        var area = Math.Abs(outline.Select((p, i) => (p, q: outline[(i + 1) % outline.Count])).Sum(t => t.p.X * W * t.q.Y * H - t.q.X * W * t.p.Y * H)) / 2;
        Assert.InRange(area / (Math.PI * 120 * 80), 0.95, 1.06);

        // The words' box is inside the ellipse and takes most of an inscribed rectangle's room (2ab of πab).
        var t = bubble.Inside.TextBox;
        foreach (var (x, y) in new[] { (t.X, t.Y), (t.Right, t.Y), (t.X, t.Bottom), (t.Right, t.Bottom) })
            Assert.True(Math.Pow((x * W - 300) / 121, 2) + Math.Pow((y * H - 200) / 81, 2) <= 1.05, $"{x},{y}");
        Assert.InRange(t.W * W * t.H * H / (2 * 120 * 80.0), 0.8, 1.02);

        var piece = bubble.ToPiece();
        Assert.Equal(LetteringShape.Found, piece.Shape);
        Assert.Null(new Lettering(W, H, [piece]).Problem());
    }

    [Fact]
    public void Scribbled_lettering_inside_a_bubble_is_part_of_its_inside()
    {
        var rgba = Scene();
        Ellipse(rgba, 500, 300, 150, 100, Paper, 4);
        // Five lines of fake lettering: about 12% of the inside is dark.
        for (var line = 0; line < 5; line++)
            for (var x = 420; x < 580; x += 9) Rect(rgba, x, 250 + line * 22, 5, 8, (30, 30, 30));
        var bubble = Assert.Single(BubbleFinder.Find(rgba, W, H));
        Assert.True(bubble.Inside.TextBox.W * W > 150, "the lettering does not split the place for words");
    }

    [Fact]
    public void A_light_area_without_an_outline_a_face_a_tiny_bubble_and_a_coloured_one_are_not_bubbles()
    {
        // No outline: a white patch on the grass.
        var rgba = Scene();
        Ellipse(rgba, 300, 200, 120, 80, Paper, 0);
        Assert.Empty(BubbleFinder.Find(rgba, W, H));

        // A pale face framed by dark hair: blue eyes and a pink mouth.
        rgba = Scene();
        Ellipse(rgba, 300, 300, 110, 140, (246, 236, 226), 5);
        Rect(rgba, 255, 260, 22, 14, (40, 70, 200));
        Rect(rgba, 325, 260, 22, 14, (40, 70, 200));
        Rect(rgba, 280, 360, 40, 10, (230, 110, 130));
        Assert.Empty(BubbleFinder.Find(rgba, W, H));

        // Under 1.6% of the picture.
        rgba = Scene();
        Ellipse(rgba, 300, 200, 50, 40, Paper, 4);
        Assert.Empty(BubbleFinder.Find(rgba, W, H));

        // Too colourful to be light: a yellow sign.
        rgba = Scene();
        Ellipse(rgba, 300, 200, 120, 80, (240, 220, 90), 4);
        Assert.Empty(BubbleFinder.Find(rgba, W, H));
    }

    [Fact]
    public void A_grey_bubble_in_a_dim_scene_is_found_and_two_bubbles_are_two()
    {
        var rgba = Scene();
        Ellipse(rgba, 250, 180, 130, 90, (208, 208, 208), 4);
        Ellipse(rgba, 700, 420, 140, 95, Paper, 5);
        var found = BubbleFinder.Find(rgba, W, H);
        Assert.Equal(2, found.Count);
        Assert.True(found[0].Y < found[1].Y);
    }

    [Fact]
    public void The_finder_takes_only_bytes_that_match_the_size_and_pictures_it_can_hold()
    {
        Assert.Throws<ArgumentException>(() => BubbleFinder.Find(new byte[10], W, H));
        Assert.Throws<ArgumentException>(() => BubbleFinder.Find(new byte[4], 4096, 4096));
        Assert.Empty(BubbleFinder.Find(new byte[4 * 4], 2, 2));
    }

    [Fact]
    public void The_trace_of_a_block_is_its_four_corners_and_the_largest_box_is_the_block()
    {
        // A 5 × 5 grid with a 3 × 2 block (its border cells empty).
        var mask = new bool[25];
        foreach (var (x, y) in new[] { (1, 1), (2, 1), (3, 1), (1, 2), (2, 2), (3, 2) }) mask[y * 5 + x] = true;
        Assert.Equal([(1, 1), (4, 1), (4, 3), (1, 3)], BubbleFinder.Trace(mask, 5, 5));
        // An L shape: six corners, clockwise.
        mask = new bool[25];
        foreach (var (x, y) in new[] { (1, 1), (1, 2), (2, 2), (3, 2), (1, 3), (2, 3), (3, 3) }) mask[y * 5 + x] = true;
        Assert.Equal([(1, 1), (2, 1), (2, 2), (4, 2), (4, 4), (1, 4)], BubbleFinder.Trace(mask, 5, 5));
        Assert.Equal((1, 2, 3, 2), BubbleFinder.LargestBox(mask, 5, 5));
    }

    [Fact]
    public void The_finder_keeps_the_trials_numbers()
    {
        // Frozen in M34 step 1 (D:\dogai-b-data\m34\finder-frozen.cs.txt): a change means scoring the trial's pictures again.
        Assert.Equal((175, 48, 5, 110), (BubbleFinder.WhiteLevel, BubbleFinder.WhiteSpread, BubbleFinder.Step, BubbleFinder.DarkLevel));
        Assert.Equal((0.016, 0.30, 6, 0.72), (BubbleFinder.MinArea, BubbleFinder.MaxArea, BubbleFinder.OutlineReach, BubbleFinder.MinEnclosed));
        Assert.Equal((0.80, 0.55, 0.35, 0.25, 9.0), (BubbleFinder.MinSolidity, BubbleFinder.MinFill, BubbleFinder.MaxHoles, BubbleFinder.MaxBorderTouch, BubbleFinder.MaxAspect));
        Assert.Equal((60, 0.005), (BubbleFinder.ColourSpread, BubbleFinder.MaxColoured));
    }

    // ---- The line form ----

    private static readonly Dictionary<string, (string About, Pronoun Pronoun)> Cards = new()
    {
        ["Mara"] = ("A scout for the river villages who knows every path through the old forest; an elf with long silver hair and green eyes in a dark blue hooded cloak. Watchful, dry, loyal.", Pronoun.She),
        ["Tobin"] = ("A blacksmith's apprentice who left the forge to see the world; a young man with short red hair and a freckled face. Cheerful, clumsy, brave.", Pronoun.He),
        ["Ilse"] = ("A travelling healer; a young woman with a brown braid and a grey robe, who carries a satchel of herbs. Gentle, careful, stubborn.", Pronoun.She),
    };

    /// <summary>M34's six cases, as the trial asked them (D:\dogai-b-data\m34\tools\Lines\Program.cs).</summary>
    internal static readonly (string Id, string[] Cast, string Passage, int Bubbles, int Limit)[] Cases =
    [
        ("C1", ["Mara"],
            "Mara crouched by the ashes of the fire and pressed her palm to a paw print in the mud. She looked up at the darkening trees and spoke low. " +
            "\"Listen to me, the wolves have been following us since the old mill, and if we do not reach the river before dark we will have to fight them.\"",
            1, 8),
        ("C2", ["Mara", "Tobin"],
            "The innkeeper set down two bowls of stew and left them to it. Tobin leaned across the table, grinning. " +
            "\"I asked around the stables, and a carter says the north bridge is open again, so we could be in Brackwater by Thursday.\" " +
            "Mara did not look up from her bowl. \"A carter who drinks here all day will tell you anything you like if you buy him another cup.\"",
            2, 10),
        ("C3", ["Mara", "Tobin"],
            "Tobin burst through the door with snow in his hair. \"The pass is closed!\" He stamped his boots and threw his gloves on the table. " +
            "\"Rockfall, they say, a whole cliff face came down on the road last night and nobody can get through until spring.\" " +
            "Mara set down her cup slowly. \"Then we go by the sea road, and we leave tonight.\"",
            2, 8),
        ("C4", ["Mara", "Ilse"],
            "Mara and Ilse reached the ford at dusk. The water was high and brown, and the stepping stones were gone under it.\n\n" +
            "She tested the current with her staff and shook her head. \"It is too deep to wade tonight, so we camp on this bank and try again when the water has gone down.\"",
            1, 10),
        ("D1", ["Mara"],
            "After the long climb Mara found the hot spring the shepherds had told her about. She left her pack on a rock, sank into the steaming water up to her shoulders and closed her eyes with a long sigh.",
            1, 8),
        ("D2", ["Mara", "Tobin"],
            "At midday the sun was hot on the sand. Tobin kicked off his boots and ran laughing into the sea, and Mara raced after him, splashing through the waves.",
            2, 8),
    ];

    internal static IReadOnlyList<LetteringPerson> People(string[] cast) => cast.Select(n => new LetteringPerson(n, Cards[n].Pronoun, Cards[n].About)).ToList();

    [Theory]
    [InlineData("C1")]
    [InlineData("C2")]
    [InlineData("C3")]
    [InlineData("C4")]
    [InlineData("D1")]
    [InlineData("D2")]
    public void The_form_is_the_one_the_owner_read_in_the_trial_byte_for_byte(string id)
    {
        var c = Cases.Single(x => x.Id == id);
        var form = LetteringWriter.Form(c.Passage, People(c.Cast), c.Bubbles, c.Limit);
        var sent = $"SYSTEM:\n{form.Instruction}\n\nUSER:\n{form.User}\n\nSCHEMA:\n{form.Schema}\n";
        // The files are the trial's own (lines\run3\*-form.txt); git may give them Windows line ends on checkout.
        Assert.Equal(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Lettering", $"{id}-form.txt")).Replace("\r\n", "\n"), sent);
        Assert.Equal(id.StartsWith('C'), form.Shorten);
    }

    [Fact]
    public void A_passages_lines_are_found_whole_with_a_guess_at_who_says_them()
    {
        var c2 = Cases.Single(x => x.Id == "C2");
        var lines = LetteringWriter.Lines(c2.Passage, People(c2.Cast));
        Assert.Equal(2, lines.Count);
        Assert.Equal(23, LetteringWriter.Words(lines[0].Words)); // no 12-word cap here
        // Found in the trial, kept: two speakers in one paragraph both go to the first. The model checks the guess.
        Assert.All(lines, l => Assert.Equal("Mara", l.Speaker));
        var c4 = Cases.Single(x => x.Id == "C4");
        Assert.Null(Assert.Single(LetteringWriter.Lines(c4.Passage, People(c4.Cast))).Speaker);
        Assert.Equal("Bonjour !", Assert.Single(LetteringWriter.Lines("Elle dit « Bonjour ! »", People(["Mara"]))).Words);
    }

    private sealed class Scripted : IChatEngine
    {
        public readonly Queue<Func<string>> Answers = new();
        public readonly List<IReadOnlyList<PromptMessage>> Prompts = [];
        public readonly List<SamplerPreset> Samplers = [];
        public bool IsReady { get; set; } = true;
        public string? ModelName => "fake";
        public int ContextLength => 8192;
        public Task<int> CountTokensAsync(string text, CancellationToken ct = default) => Task.FromResult(0);
        public Task<string> RenderPromptAsync(IReadOnlyList<PromptMessage> messages, CancellationToken ct = default) => Task.FromResult("");
        public IAsyncEnumerable<ChatDelta> StreamCompletionAsync(string prompt, SamplerPreset sampler, CancellationToken ct = default) => throw new NotSupportedException();

        public IAsyncEnumerable<ChatDelta> StreamChatAsync(IReadOnlyList<PromptMessage> messages, SamplerPreset sampler, CancellationToken ct = default)
        {
            Prompts.Add(messages);
            Samplers.Add(sampler);
            return Stream(Answers.Dequeue(), ct);
        }

        private static async IAsyncEnumerable<ChatDelta> Stream(Func<string> answer, [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            var text = answer(); // may throw, as a dropped connection does part way
            yield return new ChatDelta(text[..(text.Length / 2)], null, null);
            yield return new ChatDelta(text[(text.Length / 2)..], null, null);
        }
    }

    private static string Answer(params (int? Line, string Speaker, string Words)[] bubbles) =>
        new JsonObject
        {
            ["bubbles"] = new JsonArray(bubbles.Select(b =>
            {
                var o = new JsonObject();
                if (b.Line is { } n) o["line"] = n;
                o["speaker"] = b.Speaker;
                o["words"] = b.Words;
                return (JsonNode)o;
            }).ToArray()),
        }.ToJsonString();

    [Fact]
    public async Task A_line_is_asked_without_thinking_with_the_schema_and_kept_when_it_fits()
    {
        var c = Cases.Single(x => x.Id == "C1");
        var engine = new Scripted();
        engine.Answers.Enqueue(() => Answer((1, "Mara", "Mara: \"Listen, wolves follow us to the old mill.\"")));
        var lines = await new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), c.Bubbles, c.Limit);
        var line = Assert.Single(lines.Bubbles);
        Assert.Equal(new WrittenLine("Mara", "Listen, wolves follow us to the old mill.", 1, false), line);
        Assert.True(lines.Shortened);
        Assert.Equal(WordsFrom.Shortened, lines.From);
        Assert.Equal(0, lines.Retries);
        var sampler = Assert.Single(engine.Samplers);
        Assert.False(sampler.Thinking);
        Assert.Equal(0.6, sampler.Temperature);
        Assert.Equal(600, sampler.MaxTokens);
        var form = LetteringWriter.Form(c.Passage, People(c.Cast), c.Bubbles, c.Limit);
        Assert.Equal(form.Schema, sampler.JsonSchema);
        Assert.Equal([("system", form.Instruction), ("user", form.User)], engine.Prompts[0].Select(m => (m.Role, m.Content)));
    }

    [Fact]
    public async Task A_line_too_long_is_shown_to_the_model_with_its_count_then_cut_at_a_clause_end()
    {
        var c = Cases.Single(x => x.Id == "C2");
        var engine = new Scripted();
        var tooLong = Answer((1, "Tobin", "A carter says the north bridge is open, so Brackwater by Thursday."), (2, "Mara", "Don't trust him."));
        engine.Answers.Enqueue(() => tooLong);
        var still = Answer((1, "Tobin", "The north bridge is open again, so we reach Brackwater by Thursday."), (2, "Mara", "Don't trust him."));
        engine.Answers.Enqueue(() => still);
        engine.Answers.Enqueue(() => still);
        var lines = await new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), c.Bubbles, c.Limit);
        Assert.Equal(2, lines.Retries);
        Assert.Equal(3, engine.Prompts.Count);
        // The retry: the model's own answer, then which bubble ran over and by how many words.
        var retry = engine.Prompts[1];
        Assert.Equal(4, retry.Count);
        Assert.Equal(("assistant", tooLong), (retry[2].Role, retry[2].Content));
        Assert.Equal("Too long: \"A carter says the north bridge is open, so Brackwater by Thursday.\" has 12 words. The limit is 10 words a bubble. " +
                     "Write the bubbles again, each a whole sentence of at most 10 words, keeping the point.", retry[3].Content);
        Assert.Equal(new WrittenLine("Tobin", "The north bridge is open again, so we reach Brackwater by Thursday.", 1, false) with
        {
            Words = "The north bridge is open again.",
            Cut = true,
        }, lines.Bubbles[0]);
        Assert.False(lines.Bubbles[1].Cut);
    }

    [Theory]
    [InlineData("A whole cliff face came down on the road last night and more", 8, "A whole cliff face came down on the…")]
    [InlineData("Listen, the wolves follow us, and we fight them at the river.", 8, "Listen, the wolves follow us.")]
    [InlineData("Short one.", 8, "Short one.")]
    public void The_last_resort_cuts_at_a_clause_end(string words, int limit, string expected) =>
        Assert.Equal(expected, LetteringWriter.Cut(words, limit));

    [Fact]
    public async Task Answers_without_letters_or_with_brackets_are_asked_again_and_their_words_never_reach_the_error()
    {
        var c = Cases.Single(x => x.Id == "C4");
        var engine = new Scripted();
        engine.Answers.Enqueue(() => Answer((1, "Mara", "} It is too deep to wade tonight")));
        engine.Answers.Enqueue(() => Answer((1, "Mara", "!!! ...")));
        engine.Answers.Enqueue(() => Answer((1, "Nobody", "Too deep tonight.")));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), c.Bubbles, c.Limit));
        Assert.DoesNotContain("deep", error.Message);
        Assert.Equal(3, engine.Prompts.Count);
        // An answer that cannot be read is asked plainly again, not shown back.
        Assert.All(engine.Prompts, p => Assert.Equal(2, p.Count));

        engine.Answers.Enqueue(() => "{\"bubbles\": [");
        engine.Answers.Enqueue(() => Answer((1, "Ilse", "Too deep tonight. We camp here.")));
        var lines = await new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), c.Bubbles, c.Limit);
        Assert.Equal(("Ilse", 1), (lines.Bubbles[0].Speaker, lines.Retries));
    }

    [Fact]
    public async Task New_lines_from_one_speaker_twice_are_asked_again_while_retries_last_then_kept()
    {
        var c = Cases.Single(x => x.Id == "D2");
        var engine = new Scripted();
        var twice = Answer((null, "Tobin", "Last one in cooks dinner!"), (null, "Tobin", "The water's perfect!"));
        engine.Answers.Enqueue(() => twice);
        engine.Answers.Enqueue(() => Answer((null, "Tobin", "Last one in cooks dinner!"), (null, "Mara", "Not if I catch you first!")));
        var lines = await new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), c.Bubbles, c.Limit);
        Assert.False(lines.Shortened);
        Assert.Equal(WordsFrom.Written, lines.From);
        Assert.Equal(["Tobin", "Mara"], lines.Bubbles.Select(b => b.Speaker));
        Assert.All(lines.Bubbles, b => Assert.Null(b.Line));

        engine.Answers.Enqueue(() => twice);
        engine.Answers.Enqueue(() => twice);
        engine.Answers.Enqueue(() => twice);
        lines = await new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), c.Bubbles, c.Limit);
        Assert.Equal(2, lines.Retries);
        Assert.Equal(["Tobin", "Tobin"], lines.Bubbles.Select(b => b.Speaker));
    }

    [Fact]
    public async Task A_dropped_connection_mid_answer_loads_the_model_again_and_asks_again_on_every_ask()
    {
        var c = Cases.Single(x => x.Id == "C1");
        var engine = new Scripted();
        var recovered = 0;
        engine.Answers.Enqueue(() => throw new HttpRequestException("dropped"));
        engine.Answers.Enqueue(() => Answer((1, "Mara", "Wolves have followed us since the old mill, so we must hurry.")));
        engine.Answers.Enqueue(() => throw new IOException("dropped again"));
        engine.Answers.Enqueue(() => Answer((1, "Mara", "Wolves follow us. Reach the river first.")));
        var lines = await new LetteringWriter(engine, _ => { recovered++; return Task.CompletedTask; })
            .WriteAsync(c.Passage, People(c.Cast), c.Bubbles, c.Limit);
        Assert.Equal(2, recovered);
        Assert.Equal("Wolves follow us. Reach the river first.", lines.Bubbles[0].Words);
        Assert.Equal(1, lines.Retries);

        // At most three drops in a row; then the engine's error goes to the caller.
        for (var i = 0; i < 4; i++) engine.Answers.Enqueue(() => throw new HttpRequestException("gone"));
        await Assert.ThrowsAsync<HttpRequestException>(() => new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), 1, 8));
    }

    [Fact]
    public async Task A_cancel_goes_through_untouched_and_nothing_is_asked_without_a_model_or_people()
    {
        var c = Cases.Single(x => x.Id == "C1");
        var engine = new Scripted();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        engine.Answers.Enqueue(() => "");
        var recovered = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new LetteringWriter(engine, _ => { recovered++; return Task.CompletedTask; }).WriteAsync(c.Passage, People(c.Cast), 1, 8, cancel.Token));
        Assert.Equal(0, recovered);

        engine.IsReady = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), 1, 8));
        engine.IsReady = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new LetteringWriter(engine).WriteAsync(c.Passage, [new LetteringPerson(" \u0007 ")], 1, 8));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), 3, 8));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new LetteringWriter(engine).WriteAsync(c.Passage, People(c.Cast), 1, 1));
        Assert.Single(engine.Prompts); // only the cancelled one was started
    }

    [Fact]
    public void Fewer_lines_than_bubbles_fill_fewer_bubbles()
    {
        var c = Cases.Single(x => x.Id == "C1");
        var form = LetteringWriter.Form(c.Passage, People(["Mara", "Tobin"]), 2, 8);
        Assert.Equal(1, form.Bubbles);
        Assert.Contains("Fill exactly 1 bubble.", form.Instruction);
        Assert.Contains("\"minItems\":1,\"maxItems\":1", form.Schema);
    }

    // ---- Nothing reaches the picture engine ----

    [Fact]
    public void The_lettering_code_never_names_the_picture_engine_or_a_request()
    {
        var core = Path.Combine(Repo, "src", "DogAI.Core", "Images");
        foreach (var file in new[] { "Lettering.cs", "LetteringWriter.cs", "BubbleFinder.cs", "LetteringEdit.cs" })
        {
            var text = File.ReadAllText(Path.Combine(core, file));
            foreach (var name in new[] { "IImageEngine", "SdApi", "ImageServer", "ImageRequest", "CardCoordinator", "Logged", "ILogger", "Console." })
                Assert.False(text.Contains(name, StringComparison.Ordinal), $"{file} names {name}");
        }
        var data = File.ReadAllText(Path.Combine(Repo, "src", "DogAI.Data", "SqliteLetteringStore.cs"));
        Assert.DoesNotContain("Log", data);
        // And nothing that builds or sends a picture request knows about lettering.
        foreach (var file in Directory.GetFiles(Path.Combine(Repo, "src", "DogAI.Engine"), "*.cs", SearchOption.AllDirectories)
                     .Concat([Path.Combine(core, "ImageRequest.cs"), Path.Combine(core, "Picture.cs"), Path.Combine(core, "CardCoordinator.cs"), Path.Combine(core, "PictureTries.cs")]))
            Assert.False(File.ReadAllText(file).Contains("Lettering", StringComparison.Ordinal), file);
    }

    internal static string Repo
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
            return dir!.FullName;
        }
    }
}
