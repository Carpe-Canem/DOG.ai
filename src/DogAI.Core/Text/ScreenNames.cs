using System.Text;

namespace DogAI.Core.Text;

/// <summary>
/// Names of controls set apart inside wording shown on screen (M32 step 2, the style sheet's rule 8). A button, tab,
/// option, setting or place named inside a help line, a warning, a note or an error is written <c>**Keep**</c> in a
/// string DOG.ai keeps, and the screen shows it in the names' own look (<c>Marked</c> in the UI, never through
/// <see cref="MarkdownRenderer"/>, which would read a file name's underscores as italics). This is DOG.ai's own markup
/// for its own strings only: nothing else is read (no links, no HTML, no other emphasis), and a value filled in from
/// outside (a card's name, a file's) goes through <see cref="Value"/> so it can never open or close a name.
/// Where a string cannot show a look (a title, an aria-label, the log, a Windows dialog), <see cref="Plain"/> gives it
/// without the marks.
/// </summary>
public static class ScreenNames
{
    /// <summary>What opens and closes a name.</summary>
    public const string Mark = "**";

    /// <summary>One piece of a line: plain words, or a name to set apart.</summary>
    public readonly record struct Piece(string Text, bool IsName);

    /// <summary><paramref name="name"/> set apart, for building a line in code.</summary>
    public static string Name(string name) => Mark + name + Mark;

    /// <summary>
    /// A value from outside (a character's or a file's name, a model's words) made safe to fill into a marked line:
    /// every <c>*</c> is written <c>\*</c>, which <see cref="Pieces"/> and <see cref="Plain"/> give back as <c>*</c>.
    /// </summary>
    public static string Value(string? value) => (value ?? "").Replace("*", "\\*");

    /// <summary>The line in pieces, names apart. A line with a mark left open shows that mark as written.</summary>
    public static IReadOnlyList<Piece> Pieces(string? text)
    {
        var pieces = new List<Piece>();
        if (string.IsNullOrEmpty(text)) return pieces;
        var plain = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] == '*') { plain.Append('*'); i += 2; continue; }
            if (IsMark(text, i) && ClosingMark(text, i + Mark.Length) is { } close && close > i + Mark.Length)
            {
                if (plain.Length > 0) { pieces.Add(new Piece(plain.ToString(), false)); plain.Clear(); }
                pieces.Add(new Piece(Unescape(text[(i + Mark.Length)..close]), true));
                i = close + Mark.Length;
                continue;
            }
            plain.Append(text[i]);
            i++;
        }
        if (plain.Length > 0) pieces.Add(new Piece(plain.ToString(), false));
        return pieces;
    }

    /// <summary>The line without its marks, for a place that shows no look (a title, the log).</summary>
    public static string Plain(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        if (!text.Contains('*')) return text;
        var all = new StringBuilder(text.Length);
        foreach (var piece in Pieces(text)) all.Append(piece.Text);
        return all.ToString();
    }

    /// <summary>The names a line sets apart.</summary>
    public static IEnumerable<string> Names(string? text) => Pieces(text).Where(p => p.IsName).Select(p => p.Text);

    /// <summary>
    /// What is wrong with a line's marks, or null: a mark with no partner, an empty name, a name across a line break,
    /// a name with a space at either end, or a run of more than two stars. A lone star is only a star.
    /// </summary>
    public static string? Problem(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var i = 0;
        var open = -1;
        while (i < text.Length)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] == '*') { i += 2; continue; }
            if (text[i] != '*') { i++; continue; }
            var run = 0;
            while (i + run < text.Length && text[i + run] == '*') run++;
            if (run == 1) { i++; continue; } // a lone star is a star ("3 * 4")
            if (run != Mark.Length) return $"a run of {run} stars at {i} (a name is set apart with exactly two on each side)";
            if (open < 0) open = i + run;
            else
            {
                var name = text[open..i];
                if (name.Length == 0) return $"an empty name at {i}";
                if (name.Contains('\n') || name.Contains('\r')) return $"a name across a line break at {open}";
                if (name != name.Trim()) return $"the name \"{name}\" starts or ends with a space";
                open = -1;
            }
            i += run;
        }
        return open >= 0 ? $"the name opened at {open - Mark.Length} is never closed" : null;
    }

    private static bool IsMark(string text, int at) =>
        at + Mark.Length <= text.Length && text[at] == '*' && text[at + 1] == '*'
        && (at + 2 >= text.Length || text[at + 2] != '*');

    private static int? ClosingMark(string text, int from)
    {
        for (var j = from; j < text.Length; j++)
        {
            if (text[j] == '\\' && j + 1 < text.Length && text[j + 1] == '*') { j++; continue; }
            if (text[j] == '\n') return null;
            if (IsMark(text, j)) return j;
        }
        return null;
    }

    private static string Unescape(string name) => name.Replace("\\*", "*");
}
