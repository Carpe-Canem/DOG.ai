using System.Text;

namespace DogAI.Core.Voice;

/// <summary>
/// Where in a text being read aloud a click landed. The page gives the text it shows and the character clicked; what is
/// said differs from it (no code, addresses or source numbers) and is cut into pieces in one way while it is written and in
/// another once it is whole. So a place is counted in spoken letters: how many letters and digits are said before it.
/// </summary>
public static class ReadingPlace
{
    /// <summary>A piece with fewer letters than this is only looked for right where the one before it ended.</summary>
    private const int ShortPiece = 12;

    /// <summary>
    /// How many spoken letters come before the sentence clicked, or null when nothing there (or after it) is said. A tag
    /// after a line belongs to its sentence: a click on "she said" in “Hi!” she said. starts at the line.
    /// </summary>
    /// <param name="spoken">The pieces said for the text, in order, as words.</param>
    /// <param name="shown">The text on screen.</param>
    /// <param name="at">The character of <paramref name="shown"/> right after the click.</param>
    public static int? Find(IReadOnlyList<string> spoken, string shown, int at)
    {
        if (Target(shown, at) is not { } target) return null;
        var screen = LettersOf(shown);
        var clicked = Letters(shown.AsSpan(0, target));

        // Where each piece is on screen. One that is not there as it is said (an address was left out of it) lies between
        // its neighbours.
        var starts = new int?[spoken.Count];
        var lengths = new int[spoken.Count];
        var cursor = 0;
        for (var i = 0; i < spoken.Count; i++)
        {
            var piece = LettersOf(spoken[i]);
            lengths[i] = piece.Length;
            if (piece.Length == 0) continue;
            var found = screen.IndexOf(piece, cursor, StringComparison.Ordinal);
            if (found < 0 || (found > cursor && piece.Length < ShortPiece)) continue;
            starts[i] = found;
            cursor = found + piece.Length;
        }

        var before = 0; // spoken letters before piece i
        var end = 0;    // where the piece before i ends on screen
        for (var i = 0; i < spoken.Count; i++)
        {
            if (lengths[i] == 0) continue;
            var start = starts[i] ?? end;
            var next = starts[i] is { } known ? known + lengths[i] : NextStart(starts, i) ?? screen.Length;
            if (clicked < next)
            {
                // Before the piece: the click was on something that is not said, so reading goes on with what comes next.
                var inside = Math.Clamp(clicked - start, 0, lengths[i] - 1);
                return SentenceStart(string.Join(" ", spoken), before + inside);
            }
            before += lengths[i];
            end = next;
        }
        return null;
    }

    /// <summary>
    /// What is left of a piece when the first <paramref name="skip"/> spoken letters are left out; null when nothing is.
    /// <paramref name="skip"/> goes down by what this piece held.
    /// </summary>
    public static string? After(string words, ref int skip)
    {
        if (skip <= 0) return words;
        var letters = Letters(words);
        if (letters <= skip)
        {
            skip -= letters;
            return null;
        }
        var i = 0;
        for (; skip > 0; i++)
            if (char.IsLetterOrDigit(words[i])) skip--;
        // The end of the sentence left out: its full stop, and the mark that closed its quotation.
        while (i < words.Length && (char.IsWhiteSpace(words[i]) || words[i] is '.' or ',' or ';' or ':' or '!' or '?' or '…' or '”' or '’' or '»' or ')'
                                    || (words[i] == '"' && i + 1 < words.Length && char.IsWhiteSpace(words[i + 1])))) i++;
        return words[i..];
    }

    public static int Letters(ReadOnlySpan<char> text)
    {
        var count = 0;
        foreach (var c in text)
            if (char.IsLetterOrDigit(c)) count++;
        return count;
    }

    private static string LettersOf(string text)
    {
        var letters = new StringBuilder(text.Length);
        foreach (var c in text)
            if (char.IsLetterOrDigit(c)) letters.Append(c);
        return letters.ToString();
    }

    private static int? NextStart(int?[] starts, int i)
    {
        for (var n = i + 1; n < starts.Length; n++)
            if (starts[n] is { } start) return start;
        return null;
    }

    /// <summary>The letter meant by a click: the one there, else the one a mark there opens (“Hi), else the one before it.</summary>
    private static int? Target(string shown, int at)
    {
        at = Math.Clamp(at, 0, shown.Length);
        for (var i = at; i < shown.Length && !char.IsWhiteSpace(shown[i]); i++)
            if (char.IsLetterOrDigit(shown[i])) return i;
        for (var i = at - 1; i >= 0; i--)
            if (char.IsLetterOrDigit(shown[i])) return i;
        for (var i = at; i < shown.Length; i++)
            if (char.IsLetterOrDigit(shown[i])) return i;
        return null;
    }

    /// <summary>The spoken letters before the sentence that holds letter number <paramref name="letter"/> of <paramref name="text"/>.</summary>
    private static int SentenceStart(string text, int letter)
    {
        var at = 0;
        for (var seen = 0; at < text.Length; at++)
            if (char.IsLetterOrDigit(text[at]) && seen++ == letter) break;
        for (var i = at - 1; i >= 0; i--)
            if (EndsSentence(text, i)) return Letters(text.AsSpan(0, i));
        return 0;
    }

    private static bool EndsSentence(string text, int i)
    {
        if (!SentenceSplitter.EndsSentenceAt(text, i)) return false;
        var next = i + 1;
        while (next < text.Length && !char.IsWhiteSpace(text[next])) next++;
        var closed = next > i + 1 || text[i] == '…' || (i > 0 && text[i - 1] == '.');
        while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
        // “Hi!” she said. and "Well... maybe." are one sentence.
        return !(closed && next < text.Length && char.IsLower(text[next]));
    }
}
