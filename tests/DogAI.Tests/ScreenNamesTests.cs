using System.Text;
using System.Text.RegularExpressions;
using DogAI.Core.Models;
using DogAI.Core.Search;
using DogAI.Core.Settings;
using DogAI.Core.Text;

namespace DogAI.Tests;

/// <summary>
/// M32 step 2: names of controls set apart inside wording shown on screen (the style sheet's rule 8). A string DOG.ai
/// keeps writes a name <c>**Keep**</c> (<see cref="ScreenNames"/>, rendered by <c>Marked</c>); <c>.razor</c> text writes
/// <c>&lt;UiName&gt;Keep&lt;/UiName&gt;</c>. These tests hold the markup and say every name set apart is a real label.
/// </summary>
public class ScreenNamesTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    // ───────── The markup ─────────

    [Fact]
    public void A_line_comes_apart_into_words_and_names()
    {
        var pieces = ScreenNames.Pieces("Press **Keep** under **Seed** for its own seed (42).");
        Assert.Equal(
            [new("Press ", false), new("Keep", true), new(" under ", false), new("Seed", true), new(" for its own seed (42).", false)],
            pieces);
        Assert.Equal("Press Keep under Seed for its own seed (42).", ScreenNames.Plain("Press **Keep** under **Seed** for its own seed (42)."));
        Assert.Equal(["Keep", "Seed"], ScreenNames.Names("Press **Keep** under **Seed**."));
        Assert.Equal("**Models › Engines**", ScreenNames.Name("Models › Engines"));
    }

    [Fact]
    public void A_line_without_marks_is_given_back_as_it_is()
    {
        foreach (var line in new[] { "", "Nothing to set apart.", @"C:\Models\file_name_v2.safetensors", "3 * 4 = 12", "a*b" })
        {
            Assert.Equal(line, ScreenNames.Plain(line));
            Assert.Null(ScreenNames.Problem(line));
            Assert.DoesNotContain(ScreenNames.Pieces(line), p => p.IsName);
        }
    }

    [Theory]
    [InlineData("Press **Same seed under Seed.", "never closed")]
    [InlineData("Press **** now.", "run of 4")]
    [InlineData("Press ***Keep*** now.", "run of 3")]
    [InlineData("Press ** Keep** now.", "space")]
    [InlineData("Press **Keep\nit** now.", "line break")]
    public void Unbalanced_or_odd_marks_are_a_problem(string line, string why)
    {
        var problem = ScreenNames.Problem(line);
        Assert.NotNull(problem);
        Assert.Contains(why, problem);
    }

    [Fact]
    public void A_mark_left_open_shows_as_written_and_sets_nothing_apart()
    {
        Assert.Equal([new("Press **Keep now.", false)], ScreenNames.Pieces("Press **Keep now."));
    }

    [Fact]
    public void A_value_from_outside_can_never_open_or_close_a_name()
    {
        // A character's or a LoRA's name holding stars, filled into a marked line.
        foreach (var outside in new[] { "**Evil**", "a**b", "***", "*", @"back\*slash", "**" })
        {
            var line = $"The LoRA {ScreenNames.Value(outside)} is gone. Press **Remove**.";
            Assert.Null(ScreenNames.Problem(line));
            Assert.Equal(["Remove"], ScreenNames.Names(line));
            Assert.Equal($"The LoRA {outside} is gone. Press Remove.", ScreenNames.Plain(line));
        }
    }

    // ───────── Every string in the source ─────────

    /// <summary>
    /// Files whose literals hold markdown stars that are not DOG.ai's names: they read or write how a model labels a
    /// speaker ("**Name:**"), or strip markdown from a model card.
    /// </summary>
    private static readonly Dictionary<string, string> ModelMarkdown = new()
    {
        ["DogAI.Core/Characters/CharacterPrompt.cs"] = "a model's draft starts \"**Name:**\"; the label is taken off",
        ["DogAI.Core/Chat/ChatService.cs"] = "stop strings for a line a model labels \"**Name:**\"",
        ["DogAI.Core/Models/ModelCard.cs"] = "a Hugging Face model card's markdown stars are stripped",
        ["DogAI.Core/Search/ChatExport.cs"] = "an exported chat is markdown: each speaker in bold",
        ["DogAI.Core/Text/ScreenNames.cs"] = "the markup itself",
    };

    private static IEnumerable<(string File, int Line, string Text)> SourceLiterals()
    {
        var src = Path.Combine(Root, "src");
        foreach (var path in Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, path).Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/") || rel.Contains("/Migrations/") || ModelMarkdown.ContainsKey(rel)) continue;
            foreach (var (line, text) in CSharpLiterals.Read(File.ReadAllText(path))) yield return (rel, line, text);
        }
        // Strings inside .razor files: a double-quoted span holding a mark (code and attributes alike).
        foreach (var path in Directory.GetFiles(Path.Combine(src, "DogAI.UI"), "*.razor", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, path).Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/")) continue;
            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("@*") || lines[i].TrimStart().StartsWith("//") || lines[i].TrimStart().StartsWith("///")) continue;
                foreach (Match m in Regex.Matches(lines[i], "\"([^\"]*\\*\\*[^\"]*)\"")) yield return (rel, i + 1, m.Groups[1].Value);
            }
        }
    }

    [Fact]
    public void Every_string_in_the_source_has_balanced_marks()
    {
        var literals = SourceLiterals().ToList();
        Assert.True(literals.Count > 3000, $"Only {literals.Count} literals read: the reader lost its way");
        var bad = literals.Where(l => l.Text.Contains("**") && ScreenNames.Problem(l.Text) is not null)
            .Select(l => $"{l.File}:{l.Line}: {ScreenNames.Problem(l.Text)}: {l.Text}").ToList();
        Assert.True(bad.Count == 0, "Marks that do not pair up (write a name **Like this**, all in one literal):\n" + string.Join("\n", bad));
    }

    // ───────── Every name is a label ─────────

    /// <summary>
    /// Labels no walk reaches and no .razor file writes as a literal: built from Core at run time, or on a screen only a
    /// model at work, a download or the lock shows. Each says where it is.
    /// </summary>
    private static readonly Dictionary<string, string> Unwalked = new()
    {
        ["Stop after this clip"] = "Video, the queue panel while a queue runs (VideoQueuePanel, the label is built in code)",
        ["Retry"] = "Models, the downloads tray on a failed download (DownloadsList, the label is built in code)",
        ["Resume"] = "Models, the downloads tray on a paused download (DownloadsList, the label is built in code)",
        ["Animate…"] = "Images › Create, Saved pictures and Video › Create, beside a picture (AnimateButton, shown only when a video model is installed); the scratch folder has none",
        ["Faster"] = "Video › Create, the Faster group with the 5B model (VideoPanels, built in code); the scratch folder has no video model",
        ["Quick"] = "Video › Create, the Quality group with the 5B model (VideoPanels, built in code); the scratch folder has no video model",
        ["Better"] = "Video › Create, the Quality group with the 5B model (VideoPanels, built in code); the scratch folder has no video model",
        ["Speech"] = "Images › Make, the Bubbles row under Prompt for a checkpoint trained on tags (BubbleRoom.Name, built in code)",
        ["Thought"] = "Images › Make, the Bubbles row under Prompt for a checkpoint trained on tags (BubbleRoom.Name, built in code)",
        ["Update"] = "Models › Engines, the picture engine's button while DOG.ai's copy is another build than the pin (PictureEngineBox, the label is built in code; M38 step 2)",
        ["Used for"] = "Models › Installed › Video › LoRAs, in a LoRA's Settings (VideoLorasPart: the label holds its list, and the walk does not open that part)",
    };

    public static HashSet<string> Labels()
    {
        var labels = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in SettingsCatalog.Categories) labels.Add(c.Title);
        foreach (var e in SettingsCatalog.Entries) labels.Add(e.Title);
        foreach (var g in ModelsPlaces.Groups)
        {
            labels.Add(g.Title);
            foreach (var p in g.Places) labels.Add(p.Title);
        }
        foreach (var p in ModelsPlaces.PictureParts) labels.Add(p.Title);
        foreach (var s in QuickJump.Screens) labels.Add(s.Title);
        foreach (var l in RazorLabels()) labels.Add(l);
        foreach (var l in File.ReadAllLines(Path.Combine(Root, "tests", "DogAI.Tests", "Wording", "screen-labels.txt")))
            if (l.Length > 0 && !l.StartsWith('#')) labels.Add(l);
        foreach (var l in Unwalked.Keys) labels.Add(l);
        // A label ending in "…" opens a dialog; a line names it with or without the dots.
        foreach (var l in labels.Where(l => l.EndsWith('…')).ToList()) labels.Add(l.TrimEnd('…').TrimEnd());
        return labels;
    }

    private static readonly Regex LabelElement = new(
        @"<(?<tag>button|a|label|option|legend|h1|h2|h3|h4|th|summary)\b(?:""[^""]*""|[^>""])*>(?<inner>.*?)</\k<tag>>",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex LabelAttribute = new(@"\b(Title|Label|PickTitle)=""(?<v>[^""@]+)""", RegexOptions.CultureInvariant);

    /// <summary>Labels written as literals in .razor files: a button's, link's, label's, option's or heading's own words.</summary>
    private static IEnumerable<string> RazorLabels()
    {
        foreach (var path in Directory.GetFiles(Path.Combine(Root, "src", "DogAI.UI"), "*.razor", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(path);
            foreach (Match m in LabelElement.Matches(text))
            {
                var inner = Regex.Replace(m.Groups["inner"].Value, @"<[^>]*>", " ");
                inner = Regex.Replace(inner, @"\s+", " ").Trim();
                if (inner.Length == 0 || inner.Contains('@') || inner.Length > 60) continue;
                yield return inner;
            }
            foreach (Match m in LabelAttribute.Matches(text)) yield return m.Groups["v"].Value.Trim();
        }
    }

    private static readonly Regex UiNameTag = new(@"<UiName>(?<name>[^<]*)</UiName>", RegexOptions.CultureInvariant);

    /// <summary>Every name set apart: in strings (Core, Engine, Hub, App, UI code) and with UiName in .razor text.</summary>
    public static IEnumerable<(string Where, string Name)> NamesSetApart()
    {
        foreach (var (file, line, text) in SourceLiterals())
            foreach (var name in ScreenNames.Names(text))
                if (!name.Contains('{')) yield return ($"{file}:{line}", name);
        var ui = Path.Combine(Root, "src", "DogAI.UI");
        foreach (var path in Directory.GetFiles(ui, "*.razor", SearchOption.AllDirectories))
        {
            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
                foreach (Match m in UiNameTag.Matches(lines[i]))
                    if (!m.Groups["name"].Value.Contains('@')) // a name filled in at run time (NoAnswerNote's @Again) is a label by itself
                        yield return ($"{Path.GetRelativePath(ui, path).Replace('\\', '/')}:{i + 1}", m.Groups["name"].Value.Trim());
        }
    }

    /// <summary>
    /// A name is a label as written, or a place written as a path ("Models › Get models › Voice", "Settings › Pictures")
    /// whose every part is one.
    /// </summary>
    public static bool IsLabel(string name, HashSet<string> labels) =>
        labels.Contains(name) || (name.Contains(" › ") && name.Split(" › ").All(part => part == "Settings" || labels.Contains(part)));

    [Fact]
    public void Every_name_set_apart_is_a_label_on_some_screen()
    {
        var labels = Labels();
        Assert.Contains("Save", labels);
        Assert.Contains("Models › Engines", labels);
        var wrong = NamesSetApart().Where(n => !IsLabel(n.Name, labels)).Select(n => $"{n.Where}: {n.Name}").ToList();
        Assert.True(wrong.Count == 0,
            "Set apart but no screen shows a control by that name (write it exactly as its label reads; a label on a " +
            "screen the walk does not reach goes into Unwalked, with where it is):\n" + string.Join("\n", wrong));
    }

    [Fact]
    public void A_name_that_is_no_label_fails_the_check()
    {
        var labels = Labels();
        Assert.False(IsLabel("Keeep", labels));
        Assert.False(IsLabel("Models › Engins", labels));
        Assert.True(IsLabel("Models › Installed › Pictures › LoRAs", labels));
        Assert.True(IsLabel("Settings › Pictures", labels));
    }

    [Fact]
    public void The_names_look_is_two_tokens_in_one_place()
    {
        var css = File.ReadAllText(Path.Combine(Root, "src", "DogAI.UI", "wwwroot", "css", "app.css"));
        Assert.Single(Regex.Matches(css, @"--name-weight:"));
        Assert.Single(Regex.Matches(css, @"--name-colour:"));
        Assert.Contains(".ui-name { font-weight: var(--name-weight); color: var(--name-colour); }", css);
        // Both components draw the same element and never read the line as markup.
        foreach (var file in new[] { "Marked.razor", "UiName.razor" })
        {
            var razor = File.ReadAllText(Path.Combine(Root, "src", "DogAI.UI", "Components", file));
            Assert.Contains("<b class=\"ui-name\">", razor);
            Assert.DoesNotContain("(MarkupString)", razor);
        }
    }
}

/// <summary>Reads the string literals of a C# file (regular, verbatim, interpolated and raw), holes as "{…}".</summary>
internal static class CSharpLiterals
{
    public static IEnumerable<(int Line, string Text)> Read(string code)
    {
        var found = new List<(int, string)>();
        var i = 0;
        Code(code, ref i, found, untilBrace: false);
        return found;
    }

    private static int LineAt(string code, int at)
    {
        var n = 1;
        for (var k = 0; k < at && k < code.Length; k++) if (code[k] == '\n') n++;
        return n;
    }

    /// <summary>Walks code, collecting literals, until the end (or the brace that closes a hole).</summary>
    private static void Code(string code, ref int i, List<(int, string)> found, bool untilBrace)
    {
        var depth = 0;
        while (i < code.Length)
        {
            var c = code[i];
            if (c == '/' && i + 1 < code.Length && code[i + 1] == '/') { while (i < code.Length && code[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < code.Length && code[i + 1] == '*') { var end = code.IndexOf("*/", i + 2, StringComparison.Ordinal); i = end < 0 ? code.Length : end + 2; continue; }
            if (c == '\'') { i++; while (i < code.Length && code[i] != '\'') { if (code[i] == '\\') i++; i++; } i++; continue; }
            if (untilBrace && c == '{') { depth++; i++; continue; }
            if (untilBrace && c == '}') { if (depth == 0) { i++; return; } depth--; i++; continue; }
            if (c == '"' || ((c == '$' || c == '@') && Starts(code, i)))
            {
                var start = i;
                var text = Literal(code, ref i, found);
                found.Add((LineAt(code, start), text));
                continue;
            }
            i++;
        }
    }

    private static bool Starts(string code, int i)
    {
        var k = i;
        while (k < code.Length && (code[k] == '$' || code[k] == '@')) k++;
        return k > i && k < code.Length && code[k] == '"' && (i == 0 || !char.IsLetterOrDigit(code[i - 1]) && code[i - 1] != '_');
    }

    private static string Literal(string code, ref int i, List<(int, string)> found)
    {
        var dollars = 0;
        var verbatim = false;
        while (code[i] == '$' || code[i] == '@') { if (code[i] == '$') dollars++; else verbatim = true; i++; }
        var quotes = 0;
        while (i + quotes < code.Length && code[i + quotes] == '"') quotes++;
        var text = new StringBuilder();
        if (quotes >= 3)
        {
            // A raw string: ends at the same run of quotes. Holes are {…} with as many braces as dollars.
            i += quotes;
            var close = new string('"', quotes);
            var end = code.IndexOf(close, i, StringComparison.Ordinal);
            if (end < 0) end = code.Length;
            text.Append(code, i, end - i);
            i = end + quotes;
            return text.ToString();
        }
        i++; // the opening quote
        if (quotes == 2) return ""; // an empty literal ""
        while (i < code.Length)
        {
            var c = code[i];
            if (verbatim && c == '"' && i + 1 < code.Length && code[i + 1] == '"') { text.Append('"'); i += 2; continue; }
            if (c == '"') { i++; break; }
            if (!verbatim && c == '\\' && i + 1 < code.Length) { text.Append(Escape(code[i + 1])); i += 2; continue; }
            if (!verbatim && c == '\n') break; // a literal never spans lines; the reader lost its way
            if (dollars > 0 && c == '{')
            {
                if (i + 1 < code.Length && code[i + 1] == '{') { text.Append('{'); i += 2; continue; }
                i++;
                Code(code, ref i, found, untilBrace: true);
                text.Append("{…}");
                continue;
            }
            if (dollars > 0 && c == '}' && i + 1 < code.Length && code[i + 1] == '}') { text.Append('}'); i += 2; continue; }
            text.Append(c);
            i++;
        }
        return text.ToString();
    }

    private static string Escape(char c) => c switch { 'n' => "\n", 'r' => "\r", 't' => "\t", '0' => "\0", _ => c.ToString() };
}
