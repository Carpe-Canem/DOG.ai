using System.Text.RegularExpressions;
using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Settings;

namespace DogAI.Tests;

/// <summary>
/// M28 step 3: headings, levels and choices across the app. Every group is a card with an icon (item A); the three levels
/// inside a group (group, part, field label) take their size from tokens set per look, never from a component rule of
/// their own (item B); a dot marks a value changed from its default only where the default is known (item E); motion is
/// short and off under reduced motion, with one focus ring (item F).
/// </summary>
public class GroupLevelsTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string Ui(params string[] parts) => File.ReadAllText(Path.Combine([Root, "src", "DogAI.UI", .. parts])).Replace("\r\n", "\n");
    private static string Css => Ui("wwwroot", "css", "app.css");

    /// <summary>Selectors that name one of the three levels, or a group's heading.</summary>
    private static readonly Regex Level = new(
        @"\.fold-name|\.card-name|\.card-title|\.part-label|\.lora-head(?![-\w])|\.group-title|\.list-head h3|\.field-label|\.label-like|\.panel h4|\.settings h3|(^|[\s,>])label(?![-\w])",
        RegexOptions.CultureInvariant);

    /// <summary>Each rule outside the tokens (section 1) as its selector and declarations, comments taken out.</summary>
    private static IEnumerable<(string Selector, string Body)> RulesAfterTokens(string css)
    {
        css = Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);
        foreach (var chunk in css.Split('}'))
        {
            var open = chunk.LastIndexOf('{');
            if (open < 0) continue;
            var selector = chunk[..open].Split('{').Last().Trim();
            yield return (selector, chunk[(open + 1)..]);
        }
    }

    private static string AfterTokens(string css)
    {
        var at = css.IndexOf("───────── 2. Shared components", StringComparison.Ordinal);
        Assert.True(at > 0, "app.css has lost its section 2 heading.");
        return css[at..];
    }

    /// <summary>The rules that set a level's own size: a font-size or font that is not a token.</summary>
    private static List<string> OwnSizes(string css) =>
        [.. RulesAfterTokens(css)
            .Where(r => Level.IsMatch(r.Selector))
            .Where(r => Regex.Matches(r.Body, @"(?<![-\w])font(-size)?\s*:\s*([^;]+)")
                .Any(m => !m.Groups[2].Value.Trim().StartsWith("var(", StringComparison.Ordinal) && m.Groups[2].Value.Trim() != "inherit"))
            .Select(r => r.Selector)];

    [Fact]
    public void No_component_rule_sets_a_headings_own_size()
    {
        var found = OwnSizes(AfterTokens(Css));
        Assert.True(found.Count == 0, "These rules set a level's size themselves; use the --group, --part or --field tokens: " + string.Join(" | ", found));
    }

    [Fact]
    public void The_size_check_catches_a_rule_written_the_old_way()
    {
        // The rules as they were before step 3: each must be caught.
        const string before = "/* ───────── 2. Shared components ───────── */\n" +
            ".list-head h3, .panel h4, .settings h3 { font-size: .78em; font-weight: 600; }\n" +
            ".field-label { font-weight: 600; font-size: .92em; }\n" +
            ".skin-fireside .fold-name { font: italic 1.15em var(--read); }\n" +
            ".editor label, .form-grid label { display: grid; font-size: .92em; }\n" +
            "@media (max-width: 700px) { .lora-head { font-size: .76em; } }\n" +
            ".lora-head-count { font-size: .9em; }\n" +
            ".fold-name { font: var(--group-face); }\n";
        var found = OwnSizes(AfterTokens(before));
        Assert.Equal(5, found.Count);
        Assert.DoesNotContain(".lora-head-count", found);
        Assert.DoesNotContain(".fold-name", found);
    }

    [Fact]
    public void Every_look_sets_the_three_levels()
    {
        var css = Css;
        var tokens = css[..css.IndexOf("───────── 2. Shared components", StringComparison.Ordinal)];
        foreach (var skin in new[] { "workbench", "fireside", "playhouse" })
        {
            var block = Regex.Matches(tokens, @"\.skin-" + skin + @" \{([^}]*)\}").Select(m => m.Groups[1].Value).FirstOrDefault(b => b.Contains("--group-face"));
            Assert.True(block is not null, $"{skin} has no level tokens.");
            foreach (var token in new[] { "--group-face", "--part-size", "--part-weight", "--part-track", "--field-size", "--field-weight" })
                Assert.Contains(token + ":", block);
        }
        foreach (var token in new[] { "--group-colour", "--part-colour", "--field-colour", "--card-bg", "--stripe", "--pill-bg", "--focus-ring", "--motion" })
            Assert.Contains(token + ":", tokens);
    }

    [Fact]
    public void Every_side_panel_has_an_icon_that_is_drawn()
    {
        var icons = Ui("Components", "Icon.razor");
        foreach (var (place, panels) in ChatPanels.Layout)
            foreach (var (panel, _) in panels)
            {
                var icon = ChatPanels.IconOf(place, panel);
                Assert.True(ChatPanels.Icons.ContainsKey(panel), $"{panel} has no icon.");
                Assert.Contains($"[\"{icon}\"] =", icons);
            }
    }

    [Fact]
    public void Every_fold_and_group_heading_names_an_icon_that_exists()
    {
        var icons = Ui("Components", "Icon.razor");
        var ui = Path.Combine(Root, "src", "DogAI.UI");
        var files = Directory.GetFiles(ui, "*.razor", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));
        var folds = 0;
        foreach (var file in files)
        {
            var text = File.ReadAllText(file).Replace("\r\n", "\n");
            foreach (Match fold in Regex.Matches(text, @"<Fold\s[^>]*>"))
            {
                folds++;
                var icon = Regex.Match(fold.Value, @"IconName=""([^""]*)""");
                Assert.True(icon.Success, $"{Path.GetFileName(file)}: a Fold without an icon: {fold.Value[..Math.Min(80, fold.Value.Length)]}");
                if (!icon.Groups[1].Value.StartsWith('@')) Assert.Contains($"[\"{icon.Groups[1].Value}\"] =", icons);
            }
            foreach (Match head in Regex.Matches(text, @"<GroupHead\s[^>]*IconName=""([^""@]*)"""))
                Assert.Contains($"[\"{head.Groups[1].Value}\"] =", icons);
            // A side panel's or Settings' group heading written by hand would miss the card's look.
            Assert.DoesNotMatch(@"<section[^>]*class=""panel[^""]*""[^>]*>\s*<h4>", text);
        }
        Assert.True(folds >= 15, "Fewer folds than expected: the search found " + folds);

        var settings = Ui("Pages", "Settings.razor");
        Assert.DoesNotMatch(@"<section[^>]*>\s*<h3", settings);
    }

    [Fact]
    public void Motion_is_short_and_stops_under_reduced_motion()
    {
        var css = Css;
        var motion = Regex.Match(css, @"--motion:\s*(\d+)ms");
        Assert.True(motion.Success && int.Parse(motion.Groups[1].Value) <= 150, "Motion is at most 150 ms (default 6).");
        Assert.Matches(@"@media \(prefers-reduced-motion: reduce\) \{[^{]*\.fold > \.fold-body[^{]*\{ transition: none", css);
        Assert.Contains(".fold > .fold-body { transition: opacity var(--motion)", css);
        // A transform on a group would make the dialogs inside it (position: fixed) place themselves against it.
        foreach (var (selector, body) in RulesAfterTokens(AfterTokens(css)).Where(r => r.Selector.Contains(".fold-body")))
            Assert.DoesNotMatch(@"(?<![-\w])(transform|translate|scale)\s*:", body);
    }

    [Fact]
    public void There_is_one_focus_ring()
    {
        var after = AfterTokens(Css);
        Assert.DoesNotContain("outline: 2px solid var(--accent)", after);
        Assert.Contains(".shell :focus-visible { outline: var(--focus-ring); outline-offset: var(--focus-offset); }", after);
    }

    [Fact]
    public void A_dot_marks_only_a_value_changed_from_a_known_default()
    {
        var card = CheckpointSettings.ForFamily(ImageFamily.Illustrious);
        var start = ImagesControls.StartFor(card, PictureSize.Small);

        Assert.False(ChangedMark.Sampling(start.Sampling, card));
        Assert.False(ChangedMark.Sampling(start.Sampling with { Scheduler = "  ", Vae = "" }, card));
        Assert.True(ChangedMark.Sampling(start.Sampling with { Steps = start.Sampling.Steps + 2 }, card));

        Assert.False(ChangedMark.Size(start, card, PictureSize.Small));
        Assert.True(ChangedMark.Size(start.At(PictureShape.Wide), card, PictureSize.Small));
        // Normal in Settings: Small is the change, Normal is not.
        Assert.True(ChangedMark.Size(start, card, PictureSize.Normal));
        Assert.False(ChangedMark.Size(start.At(PictureSize.Normal), card, PictureSize.Normal));
        Assert.Equal("832 × 1216, where pictures start", ChangedMark.SizeDefault(card, PictureSize.Normal));

        Assert.False(ChangedMark.Hires(start));
        Assert.True(ChangedMark.Hires(start with { HiresOn = true }));
        Assert.True(ChangedMark.Hires(start with { Hires = start.Hires with { Denoise = 0.5 } }));
        // Hires numbers that follow a changed step count are still the default.
        var steps = start with { Sampling = start.Sampling with { Steps = 40 } };
        Assert.False(ChangedMark.Hires(steps with { Hires = PictureLevels.FineHires(40) }));

        Assert.False(ChangedMark.Faster(false));
        Assert.True(ChangedMark.Faster(true));

        Assert.False(ChangedMark.Thinking(ThinkingLevels.GeneralStart, ThinkingLevels.GeneralStart));
        Assert.True(ChangedMark.Thinking(ThinkingLevel.Short, ThinkingLevels.GeneralStart));
        Assert.False(ChangedMark.Picture(PicturePreferences.Default, p => p.Rating));
        Assert.True(ChangedMark.Picture(PicturePreferences.Default with { Size = PictureSize.Normal }, p => p.Size));
        Assert.False(ChangedMark.Picture(PicturePreferences.Default with { Size = PictureSize.Normal }, p => p.Quality));

        Assert.Equal("Changed from its default (Short)", ChangedMark.Title("Short"));
    }

    [Fact]
    public void The_dot_is_shown_only_where_its_default_is_known()
    {
        var ui = Path.Combine(Root, "src", "DogAI.UI");
        var places = Directory.GetFiles(ui, "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f) is var t && (t.Contains("<ChangedDot ") || t.Contains("ChangedFrom=\"")))
            .Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["Fold.razor", "ImagesMake.razor", "PictureSettings.razor", "Settings.razor", "VideoMake.razor"], places);
        // Every dot is given its default through ChangedMark (the one place that knows them).
        foreach (var name in new[] { "ImagesMake.razor", "VideoMake.razor" })
        {
            var text = Ui("Pages", name);
            foreach (Match m in Regex.Matches(text, @"ChangedFrom=""([^""]*)"""))
                Assert.Contains("ChangedMark.", m.Groups[1].Value);
        }
    }
}
