using System.Text.Json;
using System.Text.RegularExpressions;
using DogAI.Core.Text;

namespace DogAI.Tests;

/// <summary>
/// M39 step 3 (decision 7): the tour in docs/tour says when it has fallen behind the app. Every spot of spots.json
/// names a control a .razor file has, words.json and spots.json agree spot for spot, and every **bold name** in the
/// words is a label on screen by <see cref="ScreenNamesTests"/>' own rule and lists.
/// </summary>
public class TourTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static readonly string Tour = Path.Combine(Root, "docs", "tour");

    private sealed record Spot(string Shot, string Selector, string Words);

    private static IReadOnlyList<Spot> Words()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Tour, "words.json")));
        var list = new List<Spot>();
        foreach (var chapter in doc.RootElement.GetProperty("chapters").EnumerateArray())
            foreach (var shot in chapter.GetProperty("shots").EnumerateArray())
                foreach (var spot in shot.GetProperty("spots").EnumerateArray())
                    list.Add(new Spot(shot.GetProperty("shot").GetString()!, spot[0].GetString()!, spot[1].GetString()!));
        return list;
    }

    private static IReadOnlyList<(string Shot, string Page, string Selector)> Spots()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Tour, "spots.json")));
        var list = new List<(string, string, string)>();
        foreach (var shot in doc.RootElement.EnumerateObject())
            foreach (var spot in shot.Value.GetProperty("spots").EnumerateArray())
                list.Add((shot.Name, shot.Value.GetProperty("page").GetString()!, spot.GetProperty("sel").GetString()!));
        return list;
    }

    private static IEnumerable<(string Chapter, string Shot)> Chapters()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Tour, "words.json")));
        foreach (var chapter in doc.RootElement.GetProperty("chapters").EnumerateArray())
            foreach (var shot in chapter.GetProperty("shots").EnumerateArray())
                yield return (chapter.GetProperty("id").GetString()!, shot.GetProperty("shot").GetString()!);
    }

    [Fact]
    public void Words_and_spots_agree_spot_for_spot()
    {
        var words = Words().Select(w => (w.Shot, w.Selector)).ToList();
        var spots = Spots().Select(s => (s.Shot, s.Selector)).ToList();
        Assert.Equal(words.Count, words.Distinct().Count());
        var noWords = spots.Except(words).Select(s => $"{s.Shot}: {s.Selector}").ToList();
        var noSpot = words.Except(spots).Select(s => $"{s.Shot}: {s.Selector}").ToList();
        Assert.True(noWords.Count == 0, "Spots without words in words.json (a retaken shot needs its words):\n" + string.Join("\n", noWords));
        Assert.True(noSpot.Count == 0, "Words without a spot in spots.json:\n" + string.Join("\n", noSpot));
    }

    [Fact]
    public void Every_shot_is_in_the_shot_list_and_its_picture_is_in_its_chapter()
    {
        using var list = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "tools", "tour-shots.json")));
        var listed = list.RootElement.GetProperty("shots").EnumerateArray().Select(s => s.GetProperty("name").GetString()!).ToHashSet();
        var pages = Spots().GroupBy(s => s.Shot).ToDictionary(g => g.Key, g => g.First().Page, StringComparer.Ordinal);
        foreach (var (chapter, shot) in Chapters())
        {
            Assert.True(listed.Contains(shot), $"{shot} is in words.json but not in tools/tour-shots.json.");
            Assert.True(File.Exists(Path.Combine(Tour, "img", chapter, shot + ".png")), $"img/{chapter}/{shot}.png is missing.");
            Assert.True(pages.TryGetValue(shot, out var page) && page == chapter, $"{shot}'s chapter in spots.json is not {chapter}.");
        }
    }

    private static readonly Lazy<string> Razor = new(() => string.Join("\n",
        Directory.GetFiles(Path.Combine(Root, "src", "DogAI.UI"), "*.razor", SearchOption.AllDirectories).Select(File.ReadAllText)));

    /// <summary>
    /// The class names .razor files give: every word inside a class="…" or Class="…" value (a value built with
    /// @(…) gives its quoted words too), and literal "words" in markup that become classes in code.
    /// </summary>
    private static readonly Lazy<HashSet<string>> Classes = new(() =>
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(Razor.Value, @"\b[Cc]lass=""((?:[^""@]|@\([^)]*\)|@[\w.]+)*)"""))
            foreach (Match w in Regex.Matches(m.Groups[1].Value, @"(?<![@\w.-])[a-z][\w-]*"))
                found.Add(w.Value);
        // class="@(x ? "on" : "")" ends the value at the inner quote: take the words of every string literal too.
        foreach (Match m in Regex.Matches(Razor.Value, @"""([a-z][\w-]*(?: [a-z][\w-]*)*)\s?"""))
            foreach (var w in m.Groups[1].Value.Split(' ')) found.Add(w);
        // Markup Core writes for the page (MarkdownRenderer's cite buttons): class=\"cite\" in a C# string.
        foreach (var path in Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories))
            foreach (Match m in Regex.Matches(File.ReadAllText(path), @"class=\\""([\w -]+)\\"""))
                foreach (var w in m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)) found.Add(w);
        return found;
    });

    private static readonly Lazy<HashSet<string>> CsLiterals = new(() =>
        Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"""([^""\\]+)""").Select(m => m.Groups[1].Value)).ToHashSet(StringComparer.Ordinal));

    /// <summary>Attribute names written in .razor files (data-model, data-tab, href, type…).</summary>
    private static readonly Lazy<HashSet<string>> Attributes = new(() =>
        Regex.Matches(Razor.Value, @"\s([a-z][\w-]*)=""").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal));

    /// <summary>
    /// An id a .razor file has: written out (id="x", Id="x" handed to a component) or built in code (id="@($"default-{m}")",
    /// id="kind-@k.Id-download"), as GuideTests reads the guide's shot list.
    /// </summary>
    private static bool HasId(string id)
    {
        var razor = Razor.Value;
        // Written out: id="x", Id="x" handed to a component, or a component's default (Id { get; set; } = "x").
        if (razor.Contains($"id=\"{id}\"") || razor.Contains($"Id=\"{id}\"") || razor.Contains($"= \"{id}\";")) return true;
        // Built from a template: id="@($"fold-{Id}")", id="kind-@(kind.Id)-fit", id="kind-here-@kind.Id", or a
        // C# template in a .razor file's code ($"video-kind-{k.Id}-{part}", for id="@IdOf(kind, "fit")").
        var built = Regex.Matches(razor, @"\b[iI]d=""@\(\$""([^""]*)""\)""").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(razor, @"\b[iI]d=""(?!@\(\$)([^""]*@[^""]*)""").Select(m => m.Groups[1].Value))
            .Concat(Regex.Matches(razor, @"\$""([a-z][\w-]*\{[^""]*)""").Select(m => m.Groups[1].Value));
        foreach (var template in built)
        {
            var parts = Regex.Split(template, @"\{[^}]*}|@\([^)]*\)|@[\w.]+");
            // id="@Id" (a component's own) says nothing by itself: a pattern needs a written part.
            if (!parts.Any(p => Regex.IsMatch(p, "[a-z]"))) continue;
            var pattern = string.Join(@"[\w-]+", parts.Select(Regex.Escape));
            if (Regex.IsMatch(id, "^" + pattern + "$")) return true;
        }
        // An id kept as a literal in a .razor file's code (GetVideoTab's FiveBIds: ["fit"] = "video-fit").
        if (razor.Contains($"\"{id}\"")) return true;
        // A component given Id="x" makes ids that start x- (SeedRow, LoraFinderBox…).
        return Regex.Matches(razor, @"\bId=""([\w-]+)""").Any(m => id.StartsWith(m.Groups[1].Value + "-", StringComparison.Ordinal));
    }

    private static readonly HashSet<string> Tags = ["a", "button", "input", "textarea", "select", "details", "summary", "img", "label", "span", "div"];

    /// <summary>What in a selector no .razor file has: an id, a class, an attribute name or a tag.</summary>
    private static IEnumerable<string> Missing(string selector)
    {
        var plain = Regex.Replace(selector, @"\[[^\]]*\]|:[\w-]+(\([^)]*\))?", " ");
        foreach (Match m in Regex.Matches(selector, @"#([\w-]+)"))
            if (!HasId(m.Groups[1].Value)) yield return "#" + m.Groups[1].Value;
        foreach (Match m in Regex.Matches(plain, @"\.([\w-]+)"))
            if (!Classes.Value.Contains(m.Groups[1].Value)) yield return "." + m.Groups[1].Value;
        foreach (Match m in Regex.Matches(selector, @"\[([\w-]+)"))
            if (!Attributes.Value.Contains(m.Groups[1].Value)) yield return "[" + m.Groups[1].Value + "]";
        // A link's address ([href$='/edit'], .nav a[href='general']) is in a .razor file or a C# literal (Core's Modes).
        // data-model holds a file name, which is the made-up folder's, not the source's.
        foreach (Match m in Regex.Matches(selector, @"\[(?<name>[\w-]+)[\^$*]?=['""]?(?<value>[^'""\]]+)"))
            if (m.Groups["name"].Value == "href" && !Razor.Value.Contains(m.Groups["value"].Value) && !CsLiterals.Value.Contains(m.Groups["value"].Value))
                yield return $"[href {m.Groups["value"].Value}]";
        foreach (Match m in Regex.Matches(plain, @"(?:^|[\s>+~])([a-z]+)\b"))
            if (!Tags.Contains(m.Groups[1].Value)) yield return m.Groups[1].Value;
    }

    [Fact]
    public void Every_spot_names_what_a_razor_file_has()
    {
        var wrong = Spots().Where(s => !StaleSelectors.Contains(s.Selector)).Select(s => (s.Shot, s.Selector, Missing: Missing(s.Selector).ToList()))
            .Where(s => s.Missing.Count > 0).Select(s => $"{s.Shot}: {s.Selector} ({string.Join(", ", s.Missing)})").ToList();
        Assert.True(wrong.Count == 0, "Spots naming what no .razor file has (an id, class or attribute gone or renamed):\n" +
            string.Join("\n", wrong));
    }

    [Fact]
    public void The_selector_check_finds_what_is_gone()
    {
        Assert.Empty(Missing("#composer-send"));
        Assert.Empty(Missing(".msg.ai .msg-actions"));
        Assert.Empty(Missing(".nav a[href='general']"));
        Assert.Empty(Missing("#images-seed-number"));
        Assert.Equal(["#composer-sendd"], Missing("#composer-sendd"));
        Assert.Equal([".msg-actionz"], Missing(".msg.ai .msg-actionz"));
        Assert.Equal(["[data-modell]"], Missing("[data-modell='x'] .load-btn"));
        Assert.Equal(["[href /edittt]"], Missing("a[href$='/edittt']"));
        Assert.Empty(Missing("a[href^='story/new?character']"));
    }

    /// <summary>
    /// Labels the tour names that DOG.ai builds in code, so neither the guide walk's screen-labels.txt nor a .razor
    /// literal holds them as written (a button whose words change with its state, a constant in Core). Each was read on
    /// its tour picture (M39 step 3) and names the file that writes it; the test checks the file still holds the words.
    /// </summary>
    private static readonly Dictionary<string, string> BuiltInCode = new()
    {
        ["Read aloud"] = "src/DogAI.UI/Components/Chat/ReadAloudButton.razor",
        ["Animate…"] = "src/DogAI.UI/Components/Video/AnimateButton.razor",
        ["Illustrate"] = "src/DogAI.UI/Components/Chat/ChatThread.razor",
        ["Regenerate picture"] = "src/DogAI.UI/Components/Chat/ChatThread.razor",
        ["Lore"] = "src/DogAI.UI/Pages/Characters.razor",
        ["Speed"] = "src/DogAI.UI/Components/Voice/VoiceSettings.razor",
        ["Speed of this voice"] = "src/DogAI.Core/Voice/VoiceSpeedWords.cs",
        ["Use the general speed"] = "src/DogAI.Core/Voice/VoiceSpeedWords.cs",
        ["Other choices"] = "src/DogAI.UI/Components/Stories/StoryThread.razor",
        ["Dice roll"] = "src/DogAI.UI/Components/Stories/StoryThread.razor",
        ["Bubbles"] = "src/DogAI.Core/Images/BubbleRoom.cs",
        ["Export without text…"] = "src/DogAI.Core/Images/LetteringSave.cs",
        ["Join with previous"] = "src/DogAI.Core/Video/VideoSession.cs",
    };

    /// <summary>
    /// What the tour still says or points at from before M42 removed Fireside, Playhouse and the Look and Light or dark
    /// choices. The tour is changed only when the owner asks (logged in the plan under "Guide changes waiting"), so these are
    /// tolerated until then; the entry goes when the tour's words and its Settings picture are brought up to date.
    /// </summary>
    private static readonly HashSet<string> StaleSelectors = ["#look-label", "#theme-label"];
    private static readonly HashSet<string> StaleNames = ["Workbench", "Fireside", "Playhouse"];

    [Fact]
    public void Every_label_built_in_code_is_still_in_its_file()
    {
        foreach (var (label, file) in BuiltInCode)
            Assert.True(File.ReadAllText(Path.Combine(Root, file)) is var text &&
                (text.Contains($"\"{label}\"", StringComparison.Ordinal) || text.Contains($">{label}", StringComparison.Ordinal)),
                $"{file} no longer writes \"{label}\": read the tour's words that name it again.");
    }

    [Fact]
    public void Every_bold_name_in_the_words_is_a_label_on_screen()
    {
        var labels = ScreenNamesTests.Labels();
        labels.UnionWith(BuiltInCode.Keys);
        labels.UnionWith(StaleNames);
        var wrong = new List<string>();
        foreach (var w in Words())
        {
            var problem = ScreenNames.Problem(w.Words);
            if (problem is not null) wrong.Add($"{w.Shot}: {w.Selector}: {problem}");
            foreach (var name in ScreenNames.Names(w.Words))
                if (!ScreenNamesTests.IsLabel(name, labels)) wrong.Add($"{w.Shot}: {w.Selector}: **{name}**");
        }
        Assert.True(wrong.Count == 0, "Bold names in docs/tour/words.json that no screen shows (write each exactly as its " +
            "label reads; a made-up name or a model given as an option is plain):\n" + string.Join("\n", wrong));
    }
}
