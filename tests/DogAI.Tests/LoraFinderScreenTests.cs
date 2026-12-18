using DogAI.Core.Images;

namespace DogAI.Tests;

/// <summary>
/// M25 step 2: what the shared finder component and the LoRAs fold in Images › Make stand on: where a name may wrap, the
/// offer beside the LoRAs in use, the words kept per LoRA, the fold's own words, and that the screens use the one rule.
/// </summary>
public sealed class LoraFinderScreenTests
{
    private static LoraEntry L(string path, string? name = null, string? group = null, bool star = false, DateTime? drawn = null, params string[] words) =>
        new(path, name, group ?? LoraNotes.FolderGroup(path), star, drawn, words);

    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root, "src", "DogAI.UI", .. parts]));

    // ---- Names wrap ----

    [Theory]
    [InlineData("Retro_Anime-v2", "Retro_|Anime-|v2")]
    [InlineData("RetroAnime90s", "RetroAnime90s")]
    [InlineData("ink.wash style", "ink.|wash |style")]
    [InlineData("a__b", "a_|_|b")]
    [InlineData("ends_", "ends_")] // nothing behind it: no break at the very end
    [InlineData("", "")]
    public void A_name_may_break_after_an_underscore_a_dash_a_dot_and_a_space(string name, string pieces)
    {
        var breaks = LoraNotes.Breaks(name);
        Assert.Equal(pieces.Length == 0 ? [] : pieces.Split('|'), breaks);
        // Joined, the pieces are the name exactly: nothing is added or lost.
        Assert.Equal(name, string.Concat(breaks));
        Assert.Empty(LoraNotes.Breaks(null));
    }

    [Fact]
    public void The_small_line_under_a_name_tells_two_files_of_one_name_apart()
    {
        Assert.Null(LoraNotes.Under("ink.safetensors", hasOwnName: false));
        Assert.Equal("in style/old", LoraNotes.Under("style\\old\\ink.safetensors", hasOwnName: false));
        Assert.Equal("ink", LoraNotes.Under("ink.safetensors", hasOwnName: true));
        Assert.Equal("style/ink", LoraNotes.Under("style/ink.safetensors", hasOwnName: true));
    }

    [Fact]
    public void No_style_rule_cuts_a_lora_name()
    {
        var css = Read("wwwroot", "css", "app.css");
        foreach (var rule in css.Split('}').Where(r => r.Contains(".lora-name") || r.Contains(".images-lora-name") || r.Contains(".lora-pick") || r.Contains(".lora-head-name") || r.Contains(".lora-chosen-name")))
        {
            Assert.DoesNotContain("ellipsis", rule);
            Assert.DoesNotContain("nowrap", rule.Replace(".images-lora-gone { flex: none; white-space: nowrap", "").Replace(".lora-chosen-gone { flex: none; white-space: nowrap", ""));
        }
        // Every place that names a LoRA in this step writes it with the one component.
        Assert.Contains("<LoraName ", Read("Pages", "ImagesMake.razor"));
        Assert.Contains("<LoraName ", Read("Components", "Images", "LoraFinderBox.razor"));
        var maker = Read("Components", "Images", "PictureMaker.razor");
        Assert.Contains("<LoraName Path=\"@lora.Path\" Own=\"@Catalog.NoteFor(lora.Path).Name\" />", maker);
        Assert.DoesNotContain("GetFileNameWithoutExtension(lora.Path)", maker);
    }

    // ---- The offer beside the LoRAs in use ----

    [Fact]
    public void The_offer_leaves_out_what_is_in_use_and_keeps_the_list_s_own_order()
    {
        var t = new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc);
        LoraEntry[] all =
        [
            L("ink.safetensors", star: true), L("pen.safetensors", star: true), L("wash.safetensors", drawn: t),
            L("style/retro.safetensors"), L("style/neon.safetensors"), L("zebra.safetensors"),
        ];

        var offer = LoraFinder.Offer(all, ["PEN.safetensors", "style\\retro.safetensors"], null);
        Assert.Equal(0, offer.InUseFound);
        Assert.Equal(4, offer.Listing.Total);
        Assert.Equal(
            [(LoraSectionKind.Favourites, "ink"), (LoraSectionKind.Lately, "wash"), (LoraSectionKind.Group, "neon"), (LoraSectionKind.All, "ink,neon,wash,zebra")],
            offer.Listing.Sections.Select(s => (s.Kind, string.Join(',', s.Items.Select(i => i.FileName)))));

        // With nothing in use the offer is the list itself.
        var plain = LoraFinder.Offer(all, [], null);
        Assert.Equal(LoraFinder.List(all, null).Sections.Select(s => (s.Kind, s.Title, s.Items.Count)), plain.Listing.Sections.Select(s => (s.Kind, s.Title, s.Items.Count)));
    }

    [Fact]
    public void A_lora_in_use_that_the_typed_words_find_is_counted_not_listed()
    {
        LoraEntry[] all = [L("RetroAnime.safetensors"), L("retro_ink.safetensors", star: true), L("pen.safetensors", words: ["retro style"]), L("neon.safetensors")];

        var offer = LoraFinder.Offer(all, ["RetroAnime.safetensors"], "retro");
        Assert.Equal(["retro_ink", "pen"], offer.Listing.Sections.Single().Items.Select(i => i.FileName));
        Assert.Equal("retro_ink", offer.Listing.First?.FileName);
        Assert.Equal(1, offer.InUseFound);
        Assert.Equal("2 of 3 · Enter takes the first · 1 more is in use above", LoraFinder.FoundLine(offer));

        var none = LoraFinder.Offer(all, ["RetroAnime.safetensors"], "anime");
        Assert.Null(none.Listing.First);
        Assert.Equal("None of 3 has a word that starts with that. One that does is in use above.", LoraFinder.FoundLine(none));

        Assert.Equal("None of 3 has a word that starts with that.", LoraFinder.FoundLine(LoraFinder.Offer(all, ["RetroAnime.safetensors"], "zzz")));
        Assert.Equal("1 of 4 · Enter takes the first", LoraFinder.FoundLine(LoraFinder.Offer(all, [], "neon")));
        Assert.Equal("Every LoRA is in use. 2 that do are in use above.",
            LoraFinder.FoundLine(LoraFinder.Offer(all.Take(2).ToArray(), ["RetroAnime.safetensors", "retro_ink.safetensors"], "retro")));
    }

    // ---- The words kept per LoRA ----

    [Fact]
    public async Task The_shelf_cleans_a_lora_s_words_once_and_again_when_its_card_changes()
    {
        var catalog = new ImageModelCatalog(new MemoryDocumentStore());
        await catalog.LoadAsync();
        var facts = new LoraFacts(["inkstyle", @"C:\train\set", "http://example.test/x"], [], null, false);
        var shelf = new LoraShelf();
        var tags = TagList.Bundled;

        var first = shelf.Chips(catalog, "ink.safetensors", facts, tags);
        Assert.Equal(["inkstyle"], first.Chips);
        Assert.Equal(2, first.Hidden);
        // The same answer, not worked out again, whichever way the path is written.
        Assert.Same(first.Chips, shelf.Chips(catalog, "INK.safetensors", facts, tags).Chips);

        // The finder is given the words the chips show, and the notes kept beside the card.
        await catalog.SetLoraNameAsync("ink.safetensors", "Ink wash");
        await catalog.SetLoraStarAsync("ink.safetensors", true);
        var entry = shelf.Entry(catalog, "ink.safetensors", facts, tags);
        Assert.Equal(("ink.safetensors", "Ink wash", true), (entry.Path, entry.OwnName, entry.Starred));
        Assert.Equal(["inkstyle"], entry.Words);
        Assert.Same(first.Chips, entry.Words); // a star and a name change no words

        // The owner's own words on the card are shown as typed; the file's are still cleaned.
        await catalog.SaveLoraAsync("ink.safetensors", new LoraSettings("inkstyle, my own word", 0.8));
        Assert.Equal(["inkstyle", "my own word"], shelf.Chips(catalog, "ink.safetensors", facts, tags).Chips);
    }

    // ---- The fold's own words ----

    [Fact]
    public void The_fold_names_what_is_in_use_and_offers_a_lora_s_own_strength_only_when_it_differs()
    {
        Assert.Equal("None", ImagesPanels.LorasSummary([]));
        Assert.Equal("Ink", ImagesPanels.LorasSummary(["Ink"]));
        Assert.Equal("Ink, Pen and 1 more", ImagesPanels.LorasSummary(["Ink", "Pen", "Wash"]));
        Assert.Equal("In use", ImagesPanels.LorasInUse(1));
        Assert.Equal("3 in use", ImagesPanels.LorasInUse(3));

        Assert.False(ImagesPanels.StrengthDiffers(0.8, 0.8));
        Assert.False(ImagesPanels.StrengthDiffers(0.1 + 0.2, 0.3)); // a rounding slip is not a difference
        Assert.True(ImagesPanels.StrengthDiffers(0.85, 0.8));
        Assert.Equal("Back to its own strength (0.8)", ImagesPanels.OwnStrength(0.8));
        Assert.Equal("Back to its own strength (1)", ImagesPanels.OwnStrength(1.0));

        Assert.Equal("Add “inkstyle” to the prompt", ImagesPanels.ChipTitle("inkstyle", false));
        Assert.Contains("Remove “inkstyle”", ImagesPanels.ChipTitle("inkstyle", true));
    }

    // ---- The screens use the one rule ----

    [Fact]
    public void Only_the_finder_component_lists_loras_and_the_page_hands_it_the_files()
    {
        var ui = Path.Combine(Root, "src", "DogAI.UI");
        var listers = Directory.EnumerateFiles(ui, "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("LoraFinder.List(") || text.Contains("LoraFinder.Offer(") || text.Contains("LoraFinder.Matches(")))
            .Select(Path.GetFileName).ToList();
        Assert.Equal(["LoraFinderBox.razor"], listers);

        var page = Read("Pages", "ImagesMake.razor");
        Assert.Contains("<LoraFinderBox Id=\"images-finder\"", page);
        // In use at the card's strength (default 8), after the others: the order of the request is the order ticked.
        Assert.Contains("Catalog.LoraFor(file.Path, file.Facts).Strength", page);
        Assert.Contains("[.. controls.Loras, new LoraUse(entry.Path, strength)]", page);
        // The finder is found by the words the chips show, never the file's raw words.
        var box = Read("Components", "Images", "LoraFinderBox.razor");
        Assert.Contains("_shelf.Entry(Catalog, f.Path, f.Facts", box);
        Assert.DoesNotContain(".Triggers", box);
        // A star is the catalog's note, never a card.
        Assert.Contains("Catalog.SetLoraStarAsync(Path, !Starred)", Read("Components", "Images", "LoraStar.razor"));
    }

    [Fact]
    public void A_chip_is_a_switch_and_the_prompt_changes_only_through_the_session()
    {
        var page = Read("Pages", "ImagesMake.razor");
        Assert.Contains("PromptPieces.Has(Session.Prompt, chip) ? PromptPieces.Remove(Session.Prompt, chip) : PromptPieces.Insert(Session.Prompt, TagList.Literal(chip))", page);
        Assert.Contains("private void ToggleChip(string chip) => Session.Type(", page);
        Assert.Contains("aria-pressed=\"@(inPrompt ? \"true\" : \"false\")\"", page);
        // A chip is never switched off for being in the prompt: that was the only way out of it.
        var chip = page[page.IndexOf("class=\"images-chip ", StringComparison.Ordinal)..];
        Assert.DoesNotContain("disabled", chip[..chip.IndexOf("</button>", StringComparison.Ordinal)]);

        // Pressed twice, the box is as it was.
        foreach (var box in new[] { "", "1girl", "1girl, forest, ", "1girl,\nforest\n", "(1girl:1.2), forest" })
        {
            var with = PromptPieces.Insert(box, "inkstyle");
            Assert.True(PromptPieces.Has(with, "inkstyle"));
            Assert.Equal(box, PromptPieces.Remove(with, "inkstyle"));
        }
    }

    [Fact]
    public void Escape_empties_the_find_box_before_it_closes_the_drawer()
    {
        var box = Read("Components", "Images", "LoraFinderBox.razor");
        Assert.Contains("data-escape=\"empties\"", box);
        Assert.Contains("e.target.dataset.escape === 'empties' && e.target.value", Read("wwwroot", "js", "chat.js"));
        // What is typed is the component's own, so a key renders the finder and not the page around it.
        Assert.Contains("value=\"@_typed\" @oninput=\"OnTyped\"", box);
    }
}
