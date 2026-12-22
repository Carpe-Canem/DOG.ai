using System.Text;
using System.Text.RegularExpressions;
using DogAI.Core.Text;

namespace DogAI.Core.Images;

/// <summary>What words are for in a picture: a line someone says, a sound effect, a title, words written on a sign.</summary>
public enum WordsKind { Speech, Sound, Title, Sign }

/// <summary>
/// Words to be written into a picture by a picture model that can write (M33 step 5): the words exactly as they are to
/// appear, what they are, and for a line who says it (a name of someone who may be in the picture), or null when nobody
/// is known.
/// </summary>
public sealed record WordsToShow(string Words, WordsKind Kind, string? Speaker = null);

/// <summary>A quoted line of a passage or reply, offered in the picture maker's <b>Words in the picture</b>.</summary>
/// <param name="Speaker">Who says it as <see cref="SpeakerGuess"/> pinned it, or null when it could not be pinned.</param>
public sealed record OfferedLine(string Words, string? Speaker);

/// <summary>
/// The prompt for a picture model that writes words (M33 step 5): the planned scene written out as plain prose by code,
/// each person said by their own Looks, and the words to show in double quotes. The way the M33 trial wrote its story
/// prompts (prose read as well as or better than phrases for every model), moved into Core. The chat model still only
/// fills the form; it never writes the prompt.
/// </summary>
public static partial class PictureProse
{
    /// <summary>
    /// The style sentence every story and chat picture starts with: the drawn anime look of the owner's checkpoints, as
    /// the M33 trial put it. Its counts (a line 19 of 20, two lines 16 of 20) were made with it.
    /// </summary>
    public const string Style = "An anime illustration with clean line art and cel shading.";

    /// <summary>The longest line offered (M33 step 1: lines of 12 words came out right 10 of 10, of 16 words 6 of 10).</summary>
    public const int MaxLineWords = 12;

    /// <summary>The most lines that may be ticked at once (M33 counted two characters with a line each, not more).</summary>
    public const int MaxLines = 2;

    /// <summary>The longest a typed sound effect or title may be, in characters.</summary>
    public const int MaxTypedLength = 80;

    /// <summary>The number of words in a line, as the trial counted them.</summary>
    public static int WordCount(string words) =>
        words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));

    /// <summary>
    /// The words as they go between the prompt's double quotes: one line, inner double quotes made single (a double
    /// quote inside would end the quotation early), the markdown marks of a chat's actions taken off the ends.
    /// </summary>
    public static string Clean(string words)
    {
        var text = string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        text = text.Replace('"', '\'').Replace('“', '\'').Replace('”', '\'').Replace('«', '\'').Replace('»', '\'');
        // A line broken off by its speech tag ("Then we'll be the first," Mara said.) keeps no comma at its end.
        return text.Trim().Trim('*', '_').Trim().TrimEnd(',', ';', ':').TrimEnd();
    }

    /// <summary>
    /// The quoted lines of <paramref name="text"/> that may be offered, in order, each once: without the quotation marks,
    /// at most <see cref="MaxLineWords"/> words, with the speaker <see cref="SpeakerGuess"/> pins (null when unsure; the
    /// owner can change it). Paragraphs are read in order, as the speech colours read them.
    /// </summary>
    /// <param name="tooLong">How many quoted lines were longer than <see cref="MaxLineWords"/> words (not offered).</param>
    public static IReadOnlyList<OfferedLine> Lines(string text, IReadOnlyList<Person> people, out int tooLong)
    {
        tooLong = 0;
        var lines = new List<OfferedLine>();
        var guess = new SpeakerGuess(people, asTried: true);
        foreach (var paragraph in Regex.Split(text ?? "", @"\r?\n"))
        {
            if (paragraph.Trim().Length == 0) continue;
            var parts = Quotations.Split(paragraph);
            var speakers = guess.IsEmpty ? parts.Where(p => p.Quoted).Select(_ => (int?)null).ToList() : guess.Assign(parts);
            var q = 0;
            foreach (var part in parts)
            {
                if (!part.Quoted) continue;
                var who = speakers[q++] is { } n ? people[n].Name.Trim() : null;
                var words = Clean(Unquote(part.Text));
                if (WordCount(words) == 0) continue;
                if (WordCount(words) > MaxLineWords)
                {
                    tooLong++;
                    continue;
                }
                if (lines.Any(l => l.Words == words)) continue;
                lines.Add(new OfferedLine(words, who));
            }
        }
        return lines;
    }

    private static string Unquote(string quoted)
    {
        var t = quoted.Trim();
        if (t.Length > 0 && t[0] is '"' or '“' or '«') t = t[1..];
        if (t.Length > 0 && t[^1] is '"' or '”' or '»') t = t[..^1];
        return t;
    }

    /// <summary>
    /// The scene's people with every speaker of <paramref name="words"/> in it (M33 step 5): a speaker the planner left out
    /// is added (with nothing planned for them: their Looks say how they look), at most <paramref name="maxPeople"/>; with
    /// no room, the last person who says nothing gives way. A line is never drawn coming from someone not in the picture.
    /// </summary>
    public static IReadOnlyList<ScenePerson> WithSpeakers(IReadOnlyList<ScenePerson> people, IReadOnlyList<WordsToShow> words, int maxPeople)
    {
        var list = people.Take(maxPeople).ToList();
        var speakers = words.Where(w => w.Kind == WordsKind.Speech && w.Speaker is { Length: > 0 })
            .Select(w => w.Speaker!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(maxPeople).ToList();
        foreach (var speaker in speakers)
        {
            if (list.Any(p => Same(p.Name, speaker))) continue;
            var person = new ScenePerson(speaker, "other", [], [], [], []);
            if (list.Count < maxPeople)
            {
                list.Add(person);
                continue;
            }
            var quiet = list.FindLastIndex(p => !speakers.Any(s => Same(s, p.Name)));
            if (quiet >= 0) list[quiet] = person;
        }
        return list;
    }

    private static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The prompt: <see cref="Style"/>, the moment, each person introduced by name with their Looks exactly as typed (someone
    /// without Looks by what the planner wrote, "a young woman: …") and what they wear and do, the place and light, the framing, then each of
    /// <paramref name="words"/> in double quotes. Returns the place and light that went in, kept with the picture.
    /// </summary>
    /// <param name="typed">The place and light the owner typed in the review: used as written in place of the scene's.</param>
    public static (string Prompt, PicturePlace? Place) Build(PictureScene scene, IReadOnlyList<PersonLooks> known, IReadOnlyList<WordsToShow> words,
        int maxPeople, PicturePlace? typed = null)
    {
        var text = new StringBuilder(Style);
        // Double quotes in the prompt are kept for the words to show: anything the planner quoted (a line in the moment) or
        // the owner typed in Looks is made single, so the model writes only the words ticked.
        if (NoQuotes(scene.Moment).Trim() is { Length: > 0 } moment) text.Append(' ').Append(Sentence(moment));
        foreach (var person in WithSpeakers(scene.People, words, maxPeople))
        {
            var own = known.FirstOrDefault(k => Same(k.Name, person.Name));
            var someone = person.Name.Trim() is var n && (n.Length == 0 || Same(n, PictureScene.SomeoneElse));
            var name = someone ? "Someone else" : person.Name.Trim();
            var kind = KindOf(person.Kind, own?.Looks);
            if (own is { Looks.Tags.Length: > 0 })
            {
                // The owner's Looks exactly as typed, after the name ("Mara: 1girl, elf, pointy ears, …"): M33 step 5's first
                // pass drew them as well as or better than the same words said in English by code (8 of 8 against 7 of 8).
                // M27: a few things the planner read in their card that the Looks do not already say, never another colour.
                var settled = PicturePrompt.ColouredParts(own.Looks.Pieces());
                var added = person.Looks.Select(Phrase).Where(p => p.Length > 0
                        && !own.Looks.Tags.Contains(p, StringComparison.OrdinalIgnoreCase) && !PicturePrompt.Recolours(p, settled))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(PictureWriter.MaxAddedToLooks);
                var asTyped = string.Join(' ', NoQuotes(own.Looks.Tags).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd(',', '.').Trim();
                text.Append(' ').Append(name).Append(": ").Append(string.Join(", ", new[] { asTyped }.Concat(added))).Append('.');
            }
            else
            {
                var looks = person.Looks.Select(Phrase).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
                text.Append(' ').Append(name).Append(" is ").Append(Noun(kind, looks));
                text.Append(looks.Count > 0 ? ": " + string.Join(", ", looks) + "." : ".");
            }
            var doing = person.Clothing.Select(Phrase).Where(p => p.Length > 0).Select(p => "wears " + Bare(p))
                .Concat(person.Expression.Concat(person.Pose).Select(Phrase).Where(p => p.Length > 0)).Take(8).ToList();
            if (doing.Count > 0) text.Append(' ').Append(Pronoun(kind)).Append(' ').Append(string.Join(", ", doing)).Append('.');
        }
        PicturePlace? place;
        if (typed is not null)
        {
            place = typed.IsEmpty ? null : typed;
        }
        else
        {
            var (where, light) = scene.PlaceAndLight();
            var p = where.Select(Phrase).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(PicturePlace.MaxPlace).ToList();
            var l = light.Select(Phrase).Where(x => x.Length > 0 && !p.Contains(x, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(PicturePlace.MaxLight).ToList();
            place = p.Count + l.Count > 0 ? new PicturePlace(p, l) : null;
        }
        if (place is not null) text.Append(" The scene: ").Append(string.Join(", ", place.Place.Concat(place.Light))).Append('.');
        var framing = scene.FramingForPrompt();
        if (framing.Count > 0) text.Append(" Framing: ").Append(string.Join(", ", framing)).Append('.');
        foreach (var w in words) text.Append(' ').Append(Clause(w));
        return (text.ToString(), place);
    }

    /// <summary>
    /// One piece of words: a speech bubble and a sound effect as the M33 trial wrote them (the speaker by name: named
    /// speakers 8 of 10, as described ones); a title as the trial's, without "the story's" (chats have titles too).
    /// </summary>
    public static string Clause(WordsToShow w)
    {
        var words = Clean(w.Words);
        return w.Kind switch
        {
            WordsKind.Speech when w.Speaker is { Length: > 0 } who => $"A speech bubble from {who.Trim()} says \"{words}\".",
            WordsKind.Speech => $"A speech bubble says \"{words}\".",
            WordsKind.Sound => $"A large comic sound effect in bold letters reads \"{words}\".",
            WordsKind.Sign => $"A sign in the picture reads \"{words}\".",
            _ => $"Across the top is the title in large decorative letters: \"{words}\".",
        };
    }

    /// <summary>"girl", "boy" or "other": a count tag in the Looks wins over the planner's kind.</summary>
    private static string KindOf(string planned, Looks? looks)
    {
        foreach (var piece in looks?.Pieces() ?? [])
            if (CountTag().Match(piece) is { Success: true } m) return m.Groups[1].Value.ToLowerInvariant();
        return planned;
    }

    [GeneratedRegex(@"^\s*1\s?(girl|boy|other)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountTag();

    private static readonly string[] AgeWords = ["old", "elderly", "aged", "mature", "child", "kid", "teen", "young", "little", "middle-aged", "adult"];

    /// <summary>"a young woman", "a young man", "a character"; without "young" when the Looks say an age themselves.</summary>
    private static string Noun(string kind, IReadOnlyList<string> looks)
    {
        var aged = looks.Any(l => l.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries).Any(w => AgeWords.Contains(w, StringComparer.OrdinalIgnoreCase)));
        return kind switch
        {
            "girl" => aged ? "a woman" : "a young woman",
            "boy" => aged ? "a man" : "a young man",
            _ => "a character",
        };
    }

    private static string Pronoun(string kind) => kind switch { "girl" => "She", "boy" => "He", _ => "They" };

    /// <summary>Double quotation marks made single (see <see cref="Build"/>).</summary>
    private static string NoQuotes(string s) => s.Replace('"', '\'').Replace('“', '\'').Replace('”', '\'').Replace('«', '\'').Replace('»', '\'');

    /// <summary>A piece as a phrase: trimmed, underscores as spaces (tag spellings), brackets of weight syntax off, double quotes single.</summary>
    private static string Phrase(string s) =>
        NoQuotes(s).Replace('_', ' ').Trim().Trim(',', '.').Trim().Trim('(', ')', '[', ']', '{', '}').Trim();

    /// <summary>"a long red dress" stays; "wearing a coat" becomes "a coat" (it follows "wears").</summary>
    private static string Bare(string clothing) =>
        clothing.StartsWith("wearing ", StringComparison.OrdinalIgnoreCase) ? clothing[8..] : clothing.StartsWith("wears ", StringComparison.OrdinalIgnoreCase) ? clothing[6..] : clothing;

    private static string Sentence(string s)
    {
        s = s.Trim();
        return s.EndsWith('.') || s.EndsWith('!') || s.EndsWith('?') ? s : s + ".";
    }
}
