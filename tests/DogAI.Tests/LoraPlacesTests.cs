using DogAI.Core.Images;

namespace DogAI.Tests;

/// <summary>
/// M25 step 3: Models' list of LoRAs (find, sort, count, several into a group), a LoRA's Settings (own name, group, star,
/// the card saved only when its words or strength changed), and the finder in a checkpoint's style LoRAs, the Test
/// picture and the Looks box in place of their lists.
/// </summary>
public sealed class LoraPlacesTests
{
    private static LoraEntry L(string path, string? name = null, string? group = null, bool star = false, params string[] words) =>
        new(path, name, group ?? LoraNotes.FolderGroup(path), star, null, words);

    private static LoraShelfRow R(LoraEntry entry, long bytes, int day) => new(entry, bytes, new DateTime(2026, 11, day, 0, 0, 0, DateTimeKind.Utc));

    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root, "src", "DogAI.UI", .. parts]));

    // ---- Models' list ----

    [Fact]
    public void The_list_in_models_finds_by_the_finder_s_rule_and_keeps_the_sort_chosen()
    {
        LoraShelfRow[] rows =
        [
            R(L("zebra.safetensors", star: true), 300, 1),
            R(L("RetroAnime90s.safetensors"), 100, 3),
            R(L("ink_wash.safetensors", name: "Ink"), 200, 2),
            R(L("style/neon.safetensors", words: ["retro glow"]), 50, 4),
        ];

        string Names(IEnumerable<LoraShelfRow> list) => string.Join(',', list.Select(r => r.Entry.FileName));

        // The favourite first, as in every finder; then by the name shown ("Ink" for ink_wash), the newest file or the largest.
        Assert.Equal("zebra,ink_wash,neon,RetroAnime90s", Names(LoraFinder.Shelf(rows, null, LoraSort.Name)));
        Assert.Equal("zebra,neon,RetroAnime90s,ink_wash", Names(LoraFinder.Shelf(rows, "", LoraSort.Newest)));
        Assert.Equal("zebra,ink_wash,RetroAnime90s,neon", Names(LoraFinder.Shelf(rows, null, LoraSort.Size)));
        Assert.Equal("ink_wash,neon", Names(LoraFinder.Shelf(rows[1..].Append(R(L("zebra.safetensors"), 300, 1)), "", LoraSort.Name).Take(2)));

        // Found as the finder finds: a word start of the file, the own name, the group or the trigger words.
        Assert.Equal("neon,RetroAnime90s", Names(LoraFinder.Shelf(rows, "retro", LoraSort.Name)));
        Assert.Equal("RetroAnime90s", Names(LoraFinder.Shelf(rows, "anime 90", LoraSort.Size)));
        Assert.Equal("neon", Names(LoraFinder.Shelf(rows, "style", LoraSort.Name)));
        Assert.Equal("ink_wash", Names(LoraFinder.Shelf(rows, "ink", LoraSort.Name)));
        Assert.Empty(LoraFinder.Shelf(rows, "nime", LoraSort.Name));
        foreach (var typed in new[] { "retro", "ink", "style", "zz", "anime 90" })
            Assert.Equal(rows.Count(r => LoraFinder.Matches(r.Entry, typed)), LoraFinder.Shelf(rows, typed, LoraSort.Newest).Count);
    }

    [Fact]
    public void The_count_says_how_many_and_how_many_of_them_were_found()
    {
        Assert.Equal("89 LoRAs", LoraFinder.ShelfCount(89, 89, typed: false));
        Assert.Equal("1 LoRA", LoraFinder.ShelfCount(1, 1, typed: false));
        Assert.Equal("1,200 LoRAs", LoraFinder.ShelfCount(1200, 1200, typed: false));
        Assert.Equal("12 of 89", LoraFinder.ShelfCount(12, 89, typed: true));
        Assert.Equal("0 of 89", LoraFinder.ShelfCount(0, 89, typed: true));
        Assert.Equal([LoraSort.Name, LoraSort.Newest, LoraSort.Size], LoraFinder.Sorts.Select(s => s.Sort));
    }

    // ---- A LoRA's Settings ----

    [Fact]
    public void The_groups_offered_are_the_owner_s_the_folders_and_the_suggested_each_once()
    {
        var offered = LoraNotes.GroupsOffered(["style", "Faces"], ["ink", null, "Ink", "  "]);
        Assert.Equal(["Character", "Detail", "Faces", "ink", "style"], offered);
        Assert.Equal(LoraNotes.Suggested.Order(StringComparer.InvariantCultureIgnoreCase), LoraNotes.GroupsOffered([], []));
    }

    [Fact]
    public void Only_a_changed_word_or_strength_saves_the_card()
    {
        Assert.False(LoraNotes.CardEdited("inkstyle, lineart", 0.8, "inkstyle, lineart", 0.8));
        Assert.False(LoraNotes.CardEdited("inkstyle", 1, " inkstyle ", 1));
        Assert.True(LoraNotes.CardEdited("inkstyle", 1, "inkstyle, wash", 1));
        Assert.True(LoraNotes.CardEdited("inkstyle", 1, "inkstyle", 0.75));
        Assert.True(LoraNotes.CardEdited("", 1, null, 0.5));
        Assert.False(LoraNotes.CardEdited("", 1, null, 1));
    }

    [Fact]
    public async Task Naming_and_grouping_from_the_settings_leave_the_card_untouched()
    {
        var catalog = new ImageModelCatalog();
        const string lora = "ink_wash.safetensors";
        var facts = new LoraFacts(["inkstyle"], [], ImageFamily.Illustrious, false);
        var before = catalog.LoraToDraw(lora, facts);

        // What Save does when only the name and the group were typed.
        await catalog.SetLoraNameAsync(lora, "Ink");
        await catalog.SetLoraGroupAsync([lora], "Style");
        if (LoraNotes.CardEdited("inkstyle", before.Strength, "inkstyle", before.Strength))
            await catalog.SaveLoraAsync(lora, new LoraSettings("inkstyle", before.Strength));

        Assert.False(catalog.IsLoraChanged(lora));
        Assert.Equal(before, catalog.LoraToDraw(lora, facts));
        Assert.Equal("Ink", catalog.NameOf(lora));
        Assert.Equal("Style", catalog.GroupOf(lora));

        // Several at once, then back to their folders' groups.
        await catalog.SetLoraGroupAsync(["a.safetensors", "faces/b.safetensors"], "style");
        Assert.Equal("Style", catalog.GroupOf("a.safetensors"));
        Assert.Equal("Style", catalog.GroupOf("faces/b.safetensors"));
        await catalog.SetLoraGroupAsync(["a.safetensors", "faces/b.safetensors"], null);
        Assert.Null(catalog.GroupOf("a.safetensors"));
        Assert.Equal("faces", catalog.GroupOf("faces/b.safetensors"));
    }

    [Fact]
    public void The_settings_save_the_card_only_when_it_was_edited()
    {
        var tab = Read("Components", "Models", "ImagesTab.razor");
        var save = tab[tab.IndexOf("private async Task SaveLoraAsync(ImageFile l)", StringComparison.Ordinal)..];
        save = save[..save.IndexOf("catch", StringComparison.Ordinal)];
        Assert.Contains("Catalog.SetLoraNameAsync(l.RelativePath, d.Name)", save);
        Assert.Contains("Catalog.SetLoraGroupAsync([l.RelativePath], d.Group)", save);
        Assert.Contains("if (LoraNotes.CardEdited(d.ShownWords, d.ShownStrength, d.TriggerWords, d.Strength))\n                await Catalog.SaveLoraAsync(", save.Replace("\r\n", "\n"));
        Assert.Equal(1, save.Split("SaveLoraAsync(").Length - 2);
        foreach (var id in new[] { "loras-find", "loras-sort", "loras-count", "loras-group-bar", "loras-group-name", "loras-group-set", "loras-group-clear", "lora-own-name", "lora-group", "lora-save" })
            Assert.Contains($"id=\"{id}\"", tab);
        Assert.Contains("LoraFinder.Shelf(", tab);
        Assert.Contains("<LoraName Path=\"@entry.Path\" Own=\"@entry.OwnName\" />", tab);
    }

    // ---- The finder in the other places ----

    [Fact]
    public void Style_loras_the_test_picture_and_the_looks_box_use_the_finder_and_the_drop_downs_are_gone()
    {
        var tab = Read("Components", "Models", "ImagesTab.razor");
        Assert.Contains("<LoraFinderBox Id=\"style-finder\"", tab);
        Assert.Contains("<LoraFinderBox Id=\"test-lora\"", tab);
        Assert.DoesNotContain("<select class=\"field\" id=\"test-lora\"", tab);
        Assert.DoesNotContain("type=\"checkbox\" data-style-lora", tab);
        Assert.Contains("<LoraChosen @key=\"style\" Path=\"@style\"", tab);

        var looks = Read("Components", "Images", "LooksBox.razor");
        Assert.Contains("<LoraFinderBox Id=\"looks-lora\"", looks);
        Assert.Contains("<LoraChosen Path=\"@chosen\"", looks);
        Assert.DoesNotContain("<select class=\"field\" id=\"looks-lora\"", looks);
        Assert.DoesNotContain("GetFileNameWithoutExtension(lora)", looks);
        Assert.DoesNotContain("GetFileNameWithoutExtension(missing)", looks);

        // A LoRA's own name, wherever the Models tab names one.
        Assert.Contains("styles.Select(Catalog.NameOf)", tab);
        Assert.Contains("Catalog.NameOf(l.RelativePath)", tab);
        Assert.Contains("_styleLoras.Select(l => ScreenNames.Value(Catalog.NameOf(l.Path)))", Read("Components", "Images", "PictureMaker.razor"));
        // Another LoRA taken, or the one chosen taken away: the strength typed for the last one goes with it.
        Assert.Contains("Set(Value with { Lora = e.Path, LoraStrength = null })", looks);
        Assert.Contains("Set(Value with { Lora = null, LoraStrength = null })", looks);

        // The chosen row names with the one component and draws again when a name or star changes.
        var chosen = Read("Components", "Images", "LoraChosen.razor");
        Assert.Contains("<LoraName Path=\"@Path\" Own=\"@Note.Name\" />", chosen);
        Assert.Contains("Catalog.LoraNotesChanged += Changed", chosen);
    }
}
