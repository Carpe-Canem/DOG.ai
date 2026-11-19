using System.Text.Json;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Data;
using DogAI.Engine.Images;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>
/// M25 step 1: the LoRA finder's rule and order, what is kept beside the LoRA cards (the owner's name, a star, a group,
/// when last drawn with), the "made for another model family" mark, taking a trigger word out of a prompt, and the pins:
/// none of it makes a card "your settings" or changes a request.
/// </summary>
public sealed class LoraFinderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dogai-lorafinder-" + Guid.NewGuid().ToString("N"));

    public LoraFinderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static LoraEntry L(string path, string? name = null, string? group = null, bool star = false, DateTime? drawn = null, params string[] words) =>
        new(path, name, group ?? LoraNotes.FolderGroup(path), star, drawn, words);

    // ---- The find rule ----

    [Fact]
    public void Words_start_at_separators_at_capitals_and_at_numbers()
    {
        Assert.Equal(["retroanime90s", "anime90s", "90s"], LoraFinder.Starts("RetroAnime90s"));
        Assert.Equal(["retro", "anime", "v2", "2", "final"], LoraFinder.Starts("retro_anime-v2.final"));
        // A run of capitals is one word; a capital that begins a capitalised word after it starts another.
        Assert.Equal(["ilxlstyle", "style"], LoraFinder.Starts("ILXLStyle"));
        Assert.Equal(["sdxl"], LoraFinder.Starts("SDXL"));
        Assert.Equal(["ponyxl", "xl"], LoraFinder.Starts("PonyXL"));
        Assert.Equal(["lora", "ra"], LoraFinder.Starts("LoRA"));
        // A number followed by letters stays one word.
        Assert.Equal(["90s"], LoraFinder.Starts("90s"));
        Assert.Empty(LoraFinder.Starts(" _-. "));
        Assert.Empty(LoraFinder.Starts(null));
    }

    [Theory]
    [InlineData("anime", true)]
    [InlineData("90", true)]
    [InlineData("retro", true)]
    [InlineData("RETROANIME", true)] // a typed word may run on across a change of case
    [InlineData("retro 90", true)]
    [InlineData("ANIME retro", true)]
    [InlineData("nime", false)] // must start a word
    [InlineData("0s", false)]
    [InlineData("safe", false)] // ".safetensors" is not searched
    [InlineData("anime pony", false)] // every typed word must be found
    public void Every_typed_word_must_start_a_word(string typed, bool found) =>
        Assert.Equal(found, LoraFinder.Matches(L("RetroAnime90s.safetensors"), typed));

    [Fact]
    public void A_lora_is_found_by_its_file_name_own_name_group_and_trigger_words()
    {
        var lora = L("style/ink_wash_v3.safetensors", name: "Brush painting", words: ["sumi-e", "inkstyle"]);
        Assert.True(LoraFinder.Matches(lora, "wash")); // file name
        Assert.True(LoraFinder.Matches(lora, "brush")); // own name
        Assert.True(LoraFinder.Matches(lora, "style")); // its folder's group
        Assert.True(LoraFinder.Matches(lora, "sumi")); // a trigger word
        Assert.True(LoraFinder.Matches(lora, "e")); // "sumi-e": "-" starts a word
        Assert.True(LoraFinder.Matches(lora, "brush ink")); // words may come from different places
        Assert.True(LoraFinder.Matches(lora, ""));
        Assert.True(LoraFinder.Matches(lora, "  -  "));
        Assert.False(LoraFinder.Matches(lora, "oil"));
        Assert.Equal("Brush painting", lora.Shown);
        Assert.Equal("ink_wash_v3", lora.FileName);
    }

    // ---- The order of the list ----

    [Fact]
    public void Nothing_typed_lists_favourites_then_used_lately_then_groups_then_all()
    {
        var t = new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc);
        var loras = new List<LoraEntry>
        {
            L("zebra.safetensors", star: true),
            L("apple.safetensors", star: true, drawn: t.AddMinutes(9)), // starred: not repeated under Used lately
            L("old.safetensors", drawn: t),
            L("new.safetensors", drawn: t.AddMinutes(5)),
            L("chars/Mara.safetensors"), // folder group "chars"
            L("detail.safetensors", group: "Detail"),
            L("hands.safetensors", group: "detail"), // the same group, any case
            L("plain.safetensors"),
        };
        for (var i = 0; i < 10; i++) loras.Add(L($"many{i:00}.safetensors", drawn: t.AddMinutes(-i - 1)));

        var listing = LoraFinder.List(loras, "  ");

        Assert.False(listing.Typed);
        Assert.Equal(18, listing.Total);
        Assert.Equal(
            [LoraSectionKind.Favourites, LoraSectionKind.Lately, LoraSectionKind.Group, LoraSectionKind.Group, LoraSectionKind.All],
            listing.Sections.Select(s => s.Kind));
        Assert.Equal(["apple", "zebra"], listing.Sections[0].Items.Select(l => l.FileName));
        // At most eight, newest first.
        Assert.Equal(["new", "old", "many00", "many01", "many02", "many03", "many04", "many05"], listing.Sections[1].Items.Select(l => l.FileName));
        Assert.Equal(LoraFinder.LatelyMax, listing.Sections[1].Items.Count);
        Assert.Equal(["chars", "Detail"], listing.Sections.Where(s => s.Kind == LoraSectionKind.Group).Select(s => s.Title));
        Assert.Equal(["detail", "hands"], listing.Sections[3].Items.Select(l => l.FileName));
        // All of them, by name; the page shows the first ten until "Show all".
        Assert.Equal(18, listing.Sections[^1].Items.Count);
        Assert.Equal("apple", listing.Sections[^1].Items[0].FileName);
        Assert.Equal("Show all 18", LoraFinder.ShowAll(listing.Total));
        Assert.Equal(10, LoraFinder.AllFirst);
    }

    [Fact]
    public void Typed_lists_every_match_favourites_first_then_found_by_name()
    {
        var loras = new[]
        {
            L("b_anime_style.safetensors"),
            L("a_anime_style.safetensors"),
            L("zz_lineart.safetensors", words: ["anime coloring"]), // found by a trigger word only
            L("z_anime_eyes.safetensors", star: true),
            L("chars/kana.safetensors", name: "Anime Kana"),
            L("realistic.safetensors"),
        };

        var listing = LoraFinder.List(loras, "anime");

        Assert.True(listing.Typed);
        Assert.Equal(5, listing.Found);
        Assert.Equal(["z_anime_eyes", "a_anime_style", "kana", "b_anime_style", "zz_lineart"], listing.Sections.Single().Items.Select(l => l.FileName));
        Assert.Equal("z_anime_eyes", listing.First!.FileName); // what Enter ticks
        Assert.Equal("5 of 6", LoraFinder.FoundOf(listing.Found, listing.Total));
        Assert.Empty(LoraFinder.List(loras, "oil").Sections.Single().Items);
        Assert.Null(LoraFinder.List(loras, "oil").First);
        Assert.Empty(LoraFinder.List([], "").Sections);
    }

    [Fact]
    public void Two_loras_of_the_same_name_keep_one_order()
    {
        var loras = new[] { L("b.safetensors", name: "Same"), L("a.safetensors", name: "Same") };
        Assert.Equal(["a.safetensors", "b.safetensors"], LoraFinder.List(loras, null).Sections.Single().Items.Select(l => l.Path));
    }

    // ---- What is kept beside the cards ----

    [Fact]
    public void Names_and_groups_are_one_short_line()
    {
        Assert.Equal("My ink", LoraNotes.Clean("  My\n\t ink \u200B "));
        Assert.Null(LoraNotes.Clean(" \r\n "));
        Assert.Null(LoraNotes.NameProblem(new string('a', 60)));
        Assert.NotNull(LoraNotes.NameProblem(new string('a', 61)));
        Assert.NotNull(LoraNotes.GroupProblem(new string('a', 41)));
        Assert.Equal("ink", LoraNotes.FolderGroup("style\\ink\\a.safetensors"));
        Assert.Null(LoraNotes.FolderGroup("a.safetensors"));
        Assert.Equal("Retro_Anime", LoraNotes.FileName("style/Retro_Anime.safetensors"));
        Assert.Equal(["Style", "Character", "Detail"], LoraNotes.Suggested);
    }

    [Fact]
    public async Task A_document_from_before_reads_as_nothing_set_and_keeps_everything_else()
    {
        var store = new MemoryDocumentStore();
        // The image-models document as M24's build wrote it: no LoraNotes.
        const string before = """
            {"Checkpoints":{},"Loras":{"style/ink.safetensors":{"TriggerWords":"inkstyle","Strength":0.6}},
             "StyleLoras":{"il.safetensors":["style/ink.safetensors"]},"Chosen":"il.safetensors",
             "Preferences":{"Quality":1,"ShowPromptFirst":true,"Rating":0,"Size":1}}
            """;
        await store.SaveAsync(ImageModelCatalog.Key, System.Text.Json.Nodes.JsonNode.Parse(before)!);
        var catalog = new ImageModelCatalog(store);
        await catalog.LoadAsync();

        Assert.Equal(LoraNote.None, catalog.NoteFor("style/ink.safetensors"));
        Assert.Equal("ink", catalog.NameOf("style/ink.safetensors"));
        Assert.Equal("style", catalog.GroupOf("style/ink.safetensors"));
        Assert.Empty(catalog.OwnGroups);

        await catalog.SetLoraStarAsync("style/ink.safetensors", true);
        var again = new ImageModelCatalog(store);
        await again.LoadAsync();
        Assert.True(again.NoteFor("STYLE\\ink.safetensors").Starred);
        Assert.Equal(new LoraSettings("inkstyle", 0.6), again.LoraFor("style/ink.safetensors", null));
        Assert.Equal(["style/ink.safetensors"], again.StyleLorasFor("il.safetensors"));
        Assert.Equal("il.safetensors", again.Chosen);
        Assert.Equal(new PicturePreferences(PictureQuality.Standard, true, PictureRating.General, PictureSize.Normal), again.Preferences);
    }

    [Fact]
    public async Task Name_star_group_and_drawn_with_round_trip_and_an_empty_note_is_forgotten()
    {
        var store = new MemoryDocumentStore();
        var catalog = new ImageModelCatalog(store);
        await catalog.LoadAsync();
        var raised = 0;
        var changed = 0;
        catalog.LoraNotesChanged += () => raised++;
        catalog.Changed += () => changed++;
        var t = new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc);

        await catalog.SetLoraNameAsync("style\\ink.safetensors", "  Ink\nwash ");
        await catalog.SetLoraGroupAsync(["style/ink.safetensors", "b.safetensors"], " Look ");
        await catalog.SetLoraGroupAsync(["c.safetensors"], "LOOK"); // takes the spelling already there
        await catalog.SetLoraStarAsync("b.safetensors", true);
        await catalog.DrewWithAsync(new ImageRequest("x", Loras: [new LoraUse("c.safetensors", 1), new LoraUse("d.safetensors", 0.5)]), t);
        await catalog.DrewWithAsync(new ImageRequest("x"), t); // no LoRA: nothing written
        Assert.Equal(5, raised);
        Assert.Equal(0, changed); // nothing a card or a picture is drawn with changed

        var again = new ImageModelCatalog(store);
        await again.LoadAsync();
        Assert.Equal(new LoraNote("Ink wash", false, "Look"), again.NoteFor("style/ink.safetensors"));
        Assert.Equal("Ink wash", again.NameOf("style/ink.safetensors"));
        Assert.Equal("Look", again.GroupOf("c.safetensors"));
        Assert.Equal(["Look"], again.OwnGroups);
        Assert.Equal(new LoraNote(null, false, "Look", t), again.NoteFor("c.safetensors"));
        Assert.Equal(t, again.NoteFor("d.safetensors").DrawnAt);
        var entry = again.EntryFor(@"style\ink.safetensors", ["w"]);
        Assert.Equal(("style/ink.safetensors", "Ink wash", "Look", false, (DateTime?)null, "w"), (entry.Path, entry.OwnName, entry.Group, entry.Starred, entry.DrawnAt, entry.Words.Single()));

        // Undone one by one, a LoRA's note goes, and its folder is its group again.
        await again.SetLoraNameAsync("style/ink.safetensors", " ");
        await again.SetLoraGroupAsync(["style/ink.safetensors"], null);
        Assert.Equal(LoraNote.None, again.NoteFor("style/ink.safetensors"));
        Assert.Equal("style", again.GroupOf("style/ink.safetensors"));
        Assert.Equal("ink", again.NameOf("style/ink.safetensors"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetLoraNameAsync("a.safetensors", new string('n', 61)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetLoraGroupAsync(["a.safetensors"], new string('g', 41)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetLoraStarAsync(@"..\..\x.safetensors", true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => again.SetLoraStarAsync(@"C:\x.safetensors", true));
    }

    [Fact]
    public async Task Notes_are_kept_in_the_database_without_full_paths()
    {
        var paths = new AppPaths(Path.Combine(_dir, "data"));
        paths.EnsureCreated();
        using (var services = new ServiceCollection().AddSingleton(paths).AddDogData().BuildServiceProvider())
        {
            await services.MigrateDogDatabaseAsync();
            var catalog = new ImageModelCatalog(services.GetRequiredService<IDocumentStore>());
            await catalog.LoadAsync();
            await catalog.SetLoraNameAsync("style/ink.safetensors", "Ink wash");
            await catalog.SetLoraStarAsync("style/ink.safetensors", true);
            await catalog.SetLoraGroupAsync(["style/ink.safetensors"], "Style");
            await catalog.DrewWithAsync(new ImageRequest("x", Loras: [new LoraUse("style/ink.safetensors", 1)]), DateTime.UtcNow);

            var again = new ImageModelCatalog(services.GetRequiredService<IDocumentStore>());
            await again.LoadAsync();
            var note = again.NoteFor("style/ink.safetensors");
            Assert.Equal(("Ink wash", true, "Style"), (note.Name, note.Starred, note.Group));
            Assert.NotNull(note.DrawnAt);
        }
        SqliteConnection.ClearAllPools();
        using var db = new SqliteConnection(DatabaseLock.ConnectionString(paths.DatabaseFile, null));
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Json FROM Settings WHERE Key = $k";
        cmd.Parameters.AddWithValue("$k", ImageModelCatalog.Key);
        var json = (string)cmd.ExecuteScalar()!;
        Assert.Contains("LoraNotes", json);
        Assert.DoesNotContain("IsEmpty", json);
        Assert.DoesNotContain(":\\\\", json);
        Assert.DoesNotContain(_dir.Replace("\\", "\\\\"), json);
    }

    // ---- The pins of "Settled already" ----

    [Fact]
    public async Task Starring_naming_grouping_and_drawing_never_make_a_card_yours_or_change_a_request()
    {
        var store = new MemoryDocumentStore();
        var catalog = new ImageModelCatalog(store);
        await catalog.LoadAsync();
        const string lora = "style/ink.safetensors";
        var facts = new LoraFacts(["inkstyle", @"C:\Users\maker\train\10_inkstyle", "ink wash", "<lora:other:1>"], [], ImageFamily.Pony, false);
        var card = CheckpointSettings.ForFamily(ImageFamily.Illustrious);
        var controls = ImagesControls.StartFor(card, PictureSize.Small) with { Loras = [new LoraUse(lora, 0.8)], Seed = 1234 };

        string Requests(ImageModelCatalog c)
        {
            var made = ImagesDraw.Request("1girl, forest", "blurry", controls);
            var composed = ImagePrompt.Compose(card, "1girl", [(lora, c.LoraToDraw(lora, facts))], seed: 99, rating: PictureRating.General);
            return SdApi.Body(made, 7).ToJsonString() + "\n" + SdApi.Body(composed, 99).ToJsonString();
        }
        var before = Requests(catalog);

        await catalog.SetLoraNameAsync(lora, "Markername Qzx");
        await catalog.SetLoraStarAsync(lora, true);
        await catalog.SetLoraGroupAsync([lora], "Markergroup Qzy");
        await catalog.DrewWithAsync(ImagesDraw.Request("1girl", "", controls), DateTime.UtcNow);

        foreach (var c in new[] { catalog, await Reloaded(store) })
        {
            Assert.False(c.IsLoraChanged(lora));
            Assert.Equal(new LoraSettings(string.Join(", ", LoraChips.FromFile(facts.Triggers).Words)), c.LoraToDraw(lora, facts));
            Assert.DoesNotContain("maker", c.LoraToDraw(lora, facts).TriggerWords);
            var after = Requests(c);
            Assert.Equal(before, after);
            Assert.DoesNotContain("Markername", after);
            Assert.DoesNotContain("Markergroup", after);
            Assert.DoesNotContain("Qz", after);
        }
    }

    private static async Task<ImageModelCatalog> Reloaded(IDocumentStore store)
    {
        var c = new ImageModelCatalog(store);
        await c.LoadAsync();
        return c;
    }

    [Fact]
    public async Task Used_lately_counts_only_a_draw_in_images()
    {
        // The picture maker, the test picture and Upscale write no "drawn with": only Images › Make calls DrewWithAsync.
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var callers = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor") || f.EndsWith(".cs")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("DrewWithAsync("))
            .Select(f => Path.GetFileName(f)).Order().ToList();
        Assert.Equal(["ImageModelCatalog.cs", "ImagesMake.razor"], callers);
        await Task.CompletedTask;
    }

    // ---- The family mark ----

    [Fact]
    public void A_lora_made_for_another_family_is_marked_and_nothing_else_is()
    {
        static LoraFacts For(ImageFamily? f) => new([], [], f, false);

        var mark = LoraFamilyMark.For(For(ImageFamily.Pony), ImageFamily.Illustrious);
        Assert.NotNull(mark);
        Assert.Equal("Made for Pony", mark.Short);
        Assert.Contains("Pony checkpoints", mark.About);
        Assert.Contains("the checkpoint in use is Illustrious", mark.About);
        Assert.Equal("Made for Illustrious", LoraFamilyMark.For(For(ImageFamily.Illustrious), ImageFamily.Pony)!.Short);
        Assert.Equal("Made for NoobAI", LoraFamilyMark.For(For(ImageFamily.NoobAI), ImageFamily.Pony)!.Short);

        // The same family, Illustrious with NoobAI (one is built on the other), and anything not known: no mark.
        Assert.Null(LoraFamilyMark.For(For(ImageFamily.Pony), ImageFamily.Pony));
        Assert.Null(LoraFamilyMark.For(For(ImageFamily.Illustrious), ImageFamily.NoobAI));
        Assert.Null(LoraFamilyMark.For(For(ImageFamily.NoobAI), ImageFamily.Illustrious));
        Assert.Null(LoraFamilyMark.For(For(ImageFamily.Pony), ImageFamily.Sdxl));
        Assert.Null(LoraFamilyMark.For(For(ImageFamily.Sdxl), ImageFamily.Pony));
        Assert.Null(LoraFamilyMark.For(For(null), ImageFamily.Pony));
        Assert.Null(LoraFamilyMark.For(null, ImageFamily.Pony));
        Assert.Null(LoraFamilyMark.For(For(ImageFamily.Pony), null));
    }

    // ---- A chip pressed again ----

    [Theory]
    [InlineData("1girl, forest")]
    [InlineData("1girl, (forest:1.2)\nsmile")]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("a, b")]
    [InlineData("a, b, ")] // a box while tags are being typed
    [InlineData("a\n")]
    [InlineData("a, \n")]
    [InlineData("  a  ")]
    [InlineData("  1girl ,  forest  ")]
    [InlineData(" \n ")]
    [InlineData("inkstyle_x")]
    [InlineData("ink, a (b) c, <lora:x:1>")] // "ink" is another word than "inkstyle"
    public void A_chip_pressed_twice_leaves_the_prompt_as_it_was(string typed)
    {
        var once = PromptPieces.Insert(typed, "inkstyle");
        Assert.True(PromptPieces.Has(once, "inkstyle"));
        var twice = PromptPieces.Remove(once, "inkstyle");
        Assert.Equal(typed, twice);
        Assert.False(PromptPieces.Has(twice, "inkstyle"));
    }

    [Fact]
    public void A_chip_goes_before_what_ends_the_box_and_never_twice()
    {
        Assert.Equal("a, b, inkstyle, ", PromptPieces.Insert("a, b, ", "inkstyle"));
        Assert.Equal("a, inkstyle\n", PromptPieces.Insert("a\n", "inkstyle"));
        Assert.Equal("inkstyle", PromptPieces.Insert(null, " inkstyle "));
        Assert.Equal("a, inkstyle", PromptPieces.Insert("a, inkstyle", "inkstyle"));
        Assert.Equal("a", PromptPieces.Insert("a", " , "));
        // A comma at the end with no space after it comes back with one.
        Assert.Equal("a, ", PromptPieces.Remove(PromptPieces.Insert("a,", "inkstyle"), "inkstyle"));
        Assert.Equal("a, \n", PromptPieces.Remove(PromptPieces.Insert("a,\n", "inkstyle"), "inkstyle"));
    }

    [Fact]
    public void Taking_a_word_out_takes_every_copy_with_its_brackets_and_weight_and_nothing_else()
    {
        Assert.Equal("1girl, smile", PromptPieces.Remove("ink style, 1girl, (ink_style:1.3), smile, [Ink Style]", "ink_style"));
        Assert.Equal("1girl, smile", PromptPieces.Remove("1girl, inkstyle, smile", "INKSTYLE"));
        Assert.Equal("1girl\nsmile", PromptPieces.Remove("1girl\ninkstyle, smile", "inkstyle"));
        // A shared group keeps its brackets and weight.
        Assert.Equal("(blue eyes:1.2), smile", PromptPieces.Remove("(blue eyes, inkstyle:1.2), smile", "inkstyle"));
        Assert.Equal("(blue eyes:1.2), smile", PromptPieces.Remove("(inkstyle, blue eyes:1.2), smile", "inkstyle"));
        Assert.Equal("(a, b)", PromptPieces.Remove("(a, inkstyle, b)", "inkstyle"));
        // A word inside a longer piece is not touched; nor is anything when the word is not there.
        Assert.Equal("inkstyle art, ink", PromptPieces.Remove("inkstyle art, ink", "inkstyle"));
        Assert.Equal("  1girl ,  forest  ", PromptPieces.Remove("  1girl ,  forest  ", "inkstyle"));
        Assert.Equal("a, b", PromptPieces.Remove("a, b", " "));
        Assert.Equal("", PromptPieces.Remove(null, "inkstyle"));
        Assert.Equal("", PromptPieces.Remove("inkstyle", "inkstyle"));
    }
}
