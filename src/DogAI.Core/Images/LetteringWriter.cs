using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DogAI.Core.Chat;
using DogAI.Core.Text;

namespace DogAI.Core.Images;

/// <summary>Someone who may be in the picture: their name, as the story or chat knows them, and a line about them (a card's description and personality).</summary>
public sealed record LetteringPerson(string Name, Pronoun Pronoun = Pronoun.Unknown, string? About = null);

/// <summary>A spoken line of the passage, without its quotation marks, and who <see cref="SpeakerGuess"/> pinned it to (null when it could not).</summary>
public sealed record PassageLine(string Words, string? Speaker);

/// <summary>A bubble's words as the model gave them, checked.</summary>
/// <param name="Line">The passage line it shortened (1-based), or null for a line written new.</param>
/// <param name="Cut">The model's line was still too long after the retries, so DOG.ai cut it at a clause end.</param>
public sealed record WrittenLine(string Speaker, string Words, int? Line, bool Cut);

/// <summary>The bubbles' words: shortened from the passage's lines, or written new when it has none (M34 decision 2).</summary>
/// <param name="Retries">How many times the model was asked again (at most <see cref="LetteringWriter.MaxRetries"/>).</param>
public sealed record WrittenLines(IReadOnlyList<WrittenLine> Bubbles, bool Shortened, int Retries)
{
    /// <summary>Who wrote the words, for the layer's mark.</summary>
    public WordsFrom From => Shortened ? WordsFrom.Shortened : WordsFrom.Written;
}

/// <summary>
/// Writes the words for a picture's bubbles with the chat model (M34, <b>Write the lines</b>). The form is the one the
/// owner read and passed in M34's trial (step 1, run 3: 120 answers of 120, every bubble within its limit, the speaker and
/// the point kept, new lines fitting the scene): <b>change it only with such a run, 20 answers a case, read by the owner.</b>
/// <list type="bullet">
/// <item>no thinking, a schema of exactly as many bubbles as asked (a passage line's number, a speaker from a fixed list, the words), temperature 0.6;</item>
/// <item>a passage's lines found with <see cref="Quotations"/> and <see cref="SpeakerGuess"/>, with no word cap, the speaker given only as a guess the model checks;</item>
/// <item>"count the words: the limit is strict", whole sentences, the point of the line kept;</item>
/// <item>a retry that shows the model its own answer and which bubble ran over, by how many words, at most twice; then a cut at a clause end;</item>
/// <item>answers without letters, or with brackets, refused.</item>
/// </list>
/// Like DOG.ai's other model jobs it never thinks and checks the answer; nothing it is given or answers is logged, and no
/// error it throws holds the model's words.
/// </summary>
/// <param name="recover">
/// Called when the engine drops the connection in the middle of an answer (it does now and then): the caller loads the
/// model again. Every ask, retries included, is guarded; without it the ask is simply tried again.
/// </param>
public sealed class LetteringWriter(IChatEngine engine, Func<CancellationToken, Task>? recover = null)
{
    /// <summary>The most bubbles one ask fills: the trial asked for one and two.</summary>
    public const int MaxBubbles = 2;

    /// <summary>The smallest and largest word limit a bubble may be given (the trial used 8 and 10).</summary>
    public const int MinLimit = 2, MaxLimit = 30;

    /// <summary>How many times the model is asked again when a bubble runs over or the answer cannot be read.</summary>
    public const int MaxRetries = 2;

    /// <summary>How many times one ask is tried again after the engine dropped the connection.</summary>
    public const int MaxDrops = 3;

    public const int MaxTokens = 600;
    public const double Temperature = 0.6;

    /// <summary>The longest passage and description given to the model, in characters.</summary>
    public const int MaxPassageLength = 8000, MaxAboutLength = 2000;

    /// <summary>
    /// The passage's spoken lines, in order, each without its quotation marks, with the speaker
    /// <see cref="SpeakerGuess"/> pins, paragraph by paragraph (as M34's trial found them; <see cref="PictureProse.Lines"/>
    /// leaves out long lines, which are the ones that need shortening, so it is not used here).
    /// </summary>
    public static IReadOnlyList<PassageLine> Lines(string passage, IReadOnlyList<LetteringPerson> people)
    {
        var persons = people.Select(p => new Person(p.Name, p.Pronoun)).ToList();
        var guess = new SpeakerGuess(persons, asTried: true);
        var lines = new List<PassageLine>();
        foreach (var paragraph in Regex.Split(passage ?? "", @"\r?\n"))
        {
            if (paragraph.Trim().Length == 0) continue;
            var parts = Quotations.Split(paragraph);
            var who = guess.IsEmpty ? parts.Where(p => p.Quoted).Select(_ => (int?)null).ToList() : guess.Assign(parts);
            var q = 0;
            foreach (var part in parts)
            {
                if (!part.Quoted) continue;
                var speaker = who[q++] is { } i ? persons[i].Name : null;
                var words = part.Text.Trim().Trim('"', '“', '”', '«', '»').Trim();
                if (words.Length > 0) lines.Add(new PassageLine(words, speaker));
            }
        }
        return lines;
    }

    /// <summary>The words in a bubble, as the trial counted them (everything between spaces).</summary>
    public static int Words(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>
    /// Fills <paramref name="bubbles"/> bubbles of at most <paramref name="limit"/> words each for a picture of the passage.
    /// With spoken lines, the model shortens them (never more bubbles than lines: with fewer lines, fewer bubbles come
    /// back); without, it writes new ones. Throws <see cref="InvalidOperationException"/> in words when it cannot
    /// (no model, nobody in the picture, an answer it could not read three times).
    /// </summary>
    /// <param name="people">Who may be in the picture: the names the model may choose from (at least one).</param>
    public async Task<WrittenLines> WriteAsync(string passage, IReadOnlyList<LetteringPerson> people, int bubbles, int limit, CancellationToken ct = default)
    {
        var cast = Cast(people);
        if (cast.Count == 0) throw new InvalidOperationException("Nobody is in the picture to say the lines.");
        if (bubbles < 1 || bubbles > MaxBubbles) throw new ArgumentOutOfRangeException(nameof(bubbles));
        if (limit < MinLimit || limit > MaxLimit) throw new ArgumentOutOfRangeException(nameof(limit));
        passage = PictureWriter.CutStart(passage, MaxPassageLength);
        var form = Form(passage, cast, bubbles, limit);
        var names = cast.Select(p => p.Name).ToList();

        var answer = await AskAsync(form, null, null, ct).ConfigureAwait(false);
        var reply = Check(answer, form, names);
        var retries = 0;
        while (retries < MaxRetries && !Fits(reply, form))
        {
            retries++;
            var longOnes = reply.Bubbles?.Where(b => Words(b.Words) > limit).Select(b => $"\"{b.Words}\" has {Words(b.Words)} words").ToList();
            answer = longOnes is { Count: > 0 }
                ? await AskAsync(form, answer, TooLong(longOnes, limit), ct).ConfigureAwait(false)
                : await AskAsync(form, null, null, ct).ConfigureAwait(false);
            // As in the trial, the newest answer is the one kept. Two new lines said by one person are asked again only
            // while retries are left; after them they are kept (M34's trial never saw it).
            reply = Check(answer, form, names);
        }
        if (reply.Bubbles is null) throw new InvalidOperationException("The model’s answer couldn’t be read as lines for the bubbles. Try again, or try another model.");
        return new WrittenLines(
            reply.Bubbles.Select(b => Words(b.Words) <= limit ? b : b with { Words = Cut(b.Words, limit), Cut = true }).ToList(),
            form.Shorten, retries);
    }

    /// <summary>The people the model may name: each name once, cleaned, in order.</summary>
    private static List<LetteringPerson> Cast(IReadOnlyList<LetteringPerson> people)
    {
        var cast = new List<LetteringPerson>();
        foreach (var p in people ?? [])
        {
            if (Lettering.CleanSpeaker(p.Name) is not { } name) continue;
            if (cast.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
            cast.Add(p with { Name = name });
        }
        return cast;
    }

    // ---- The form (as M34's trial sent it, run 3) ----

    /// <summary>What is asked: the instruction, the passage with the people (and its lines), the schema, and the limits.</summary>
    public sealed record LinesForm(string Instruction, string User, string Schema, bool Shorten, int Bubbles, int Limit, IReadOnlyList<PassageLine> Lines);

    /// <summary>The form for a passage: the shortening form when it has spoken lines, else the form for new lines.</summary>
    public static LinesForm Form(string passage, IReadOnlyList<LetteringPerson> people, int bubbles, int limit)
    {
        var lines = Lines(passage, people);
        var shorten = lines.Count > 0;
        if (shorten) bubbles = Math.Min(bubbles, lines.Count);
        var names = people.Select(p => p.Name).ToList();
        var who = string.Join("\n", people.Select(p => $"- {p.Name}: {About(p.About)}"));
        string instruction, user;
        if (shorten)
        {
            instruction =
                "You write the words for the speech bubbles of one comic panel. The panel shows a moment from the passage you are given.\n" +
                $"The passage's spoken lines are listed with who says them. Fill exactly {bubbles} bubble{(bubbles == 1 ? "" : "s")}. " +
                $"For each bubble, pick one listed line, say who says it, and shorten it to at most {limit} words: that limit is strict, so count the words. " +
                "Keep the point of the line (what the speaker warns, asks, tells or decides) and how that person talks; when it does not all fit, keep what matters most to this moment, not simply the start. " +
                "Write whole short sentences, never one cut off in the middle. " +
                "When there are more lines than bubbles, pick the lines that matter most to this moment. Never add anything the line does not say. " +
                "Who says each line is only guessed: check it against the passage. " +
                "Write in the passage's language. Do not use quotation marks.";
            var list = string.Join("\n", lines.Select((l, i) =>
                $"{i + 1}. ({(l.Speaker is null ? $"not known who says it; one of {string.Join(", ", names)}" : $"probably {l.Speaker}")}) {l.Words}"));
            user = $"The people in the panel:\n{who}\n\nThe passage:\n{passage}\n\nIts spoken lines:\n{list}";
        }
        else
        {
            instruction =
                "You write the words for the speech bubbles of one comic panel. The panel shows a moment from the passage you are given, which has no spoken lines.\n" +
                $"Fill exactly {bubbles} bubble{(bubbles == 1 ? "" : "s")} with what the people in the panel say at this moment: one line per bubble, at most {limit} words, " +
                "said by one of the people listed, in their own voice and in the mood of the moment. Count the words: the limit is strict. " +
                (bubbles > 1 && people.Count > 1 ? "Each bubble is said by a different person. " : "") +
                "The words must fit what is happening in the passage and add no event that does not happen in it. " +
                "Write in the passage's language. Do not use quotation marks.";
            user = $"The people in the panel:\n{who}\n\nThe passage:\n{passage}";
        }
        var speaker = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(names.Select(n => (JsonNode)n!).ToArray()) };
        var item = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = shorten
                ? new JsonObject { ["line"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = lines.Count }, ["speaker"] = speaker, ["words"] = new JsonObject { ["type"] = "string" } }
                : new JsonObject { ["speaker"] = speaker, ["words"] = new JsonObject { ["type"] = "string" } },
            ["required"] = shorten ? new JsonArray("line", "speaker", "words") : new JsonArray("speaker", "words"),
        };
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["bubbles"] = new JsonObject { ["type"] = "array", ["minItems"] = bubbles, ["maxItems"] = bubbles, ["items"] = item } },
            ["required"] = new JsonArray("bubbles"),
        }.ToJsonString();
        return new LinesForm(instruction, user, schema, shorten, bubbles, limit, lines);
    }

    /// <summary>A person's line in the form: one line, at most <see cref="MaxAboutLength"/> characters.</summary>
    private static string About(string? about)
    {
        var text = string.Join(' ', (about ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length <= MaxAboutLength) return text;
        var cut = text[..MaxAboutLength];
        var space = cut.LastIndexOf(' ');
        return (space > MaxAboutLength / 2 ? cut[..space] : cut).TrimEnd() + "…";
    }

    /// <summary>What the model is told when a bubble ran over: its own words, how many words each took, and the limit again.</summary>
    public static string TooLong(IReadOnlyList<string> longOnes, int limit) =>
        $"Too long: {string.Join("; ", longOnes)}. The limit is {limit} words a bubble. Write the bubbles again, each a whole sentence of at most {limit} words, keeping the point.";

    // ---- Asking ----

    private async Task<string> AskAsync(LinesForm form, string? before, string? tooLong, CancellationToken ct)
    {
        for (var drops = 0; ; drops++)
        {
            try
            {
                return await AskOnceAsync(form, before, tooLong, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException or IOException && !ct.IsCancellationRequested && drops < MaxDrops)
            {
                // The engine dropped the connection in the middle of an answer: load it again and ask again.
                if (recover is not null) await recover(ct).ConfigureAwait(false);
            }
        }
    }

    private async Task<string> AskOnceAsync(LinesForm form, string? before, string? tooLong, CancellationToken ct)
    {
        if (!engine.IsReady) throw new InvalidOperationException("No model is loaded. Load one first.");
        var preset = SamplerPresets.Get(SamplerPresets.DefaultId) with
        {
            Temperature = Temperature,
            MaxTokens = MaxTokens,
            JsonSchema = form.Schema,
            Thinking = false,
        };
        var prompt = new List<PromptMessage> { new("system", form.Instruction), new("user", form.User) };
        // A retry shows the model its own answer and which lines were too long, by how many words.
        if (before is not null && tooLong is not null)
        {
            prompt.Add(new("assistant", before));
            prompt.Add(new("user", tooLong));
        }
        var text = new StringBuilder();
        await foreach (var delta in engine.StreamChatAsync(prompt, preset, ct).WithCancellation(ct).ConfigureAwait(false))
            if (delta.Content is not null) text.Append(delta.Content);
        return text.ToString();
    }

    // ---- Checking the answer ----

    /// <summary>An answer read: its bubbles when they can be used, and what is wrong (in words for the log, never holding the model's words).</summary>
    internal sealed record Reply(IReadOnlyList<WrittenLine>? Bubbles, string? Problem);

    /// <summary>Whether every bubble is within the limit and nothing else is wrong.</summary>
    private static bool Fits(Reply reply, LinesForm form) =>
        reply.Bubbles is not null && reply.Problem is null && reply.Bubbles.All(b => Words(b.Words) <= form.Limit);

    /// <summary>
    /// Reads an answer as the trial did: exactly the bubbles asked for, each speaker one of the names, the words cleaned
    /// ("Mara:" and quotation marks off the ends, spaces collapsed), with at least one letter and no brackets. New lines
    /// in two bubbles of a cast of two are said by two people (asked again while retries are left).
    /// </summary>
    internal static Reply Check(string answer, LinesForm form, IReadOnlyList<string> names)
    {
        var start = answer.IndexOf('{');
        var end = answer.LastIndexOf('}');
        if (start < 0 || end <= start) return new Reply(null, "no answer");
        JsonArray? array;
        try
        {
            array = (JsonNode.Parse(answer[start..(end + 1)]) as JsonObject)?["bubbles"] as JsonArray;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException)
        {
            return new Reply(null, "unreadable");
        }
        if (array is null) return new Reply(null, "no bubbles");
        if (array.Count != form.Bubbles) return new Reply(null, $"{array.Count} bubbles");
        var got = new List<WrittenLine>();
        foreach (var node in array)
        {
            if (node is not JsonObject bubble) return new Reply(null, "not a bubble");
            if (bubble["speaker"] is not JsonValue sv || !sv.TryGetValue<string>(out var speaker) || !names.Contains(speaker))
                return new Reply(null, "speaker not listed");
            if (bubble["words"] is not JsonValue wv || !wv.TryGetValue<string>(out var raw)) return new Reply(null, "no words");
            var words = Clean(raw, names);
            if (words.Length == 0) return new Reply(null, "empty");
            if (!Regex.IsMatch(words, @"\p{L}") || Regex.IsMatch(words, @"[{}\[\]<>]")) return new Reply(null, "not words");
            int? line = null;
            if (form.Shorten)
            {
                if (bubble["line"] is not JsonValue lv || !lv.TryGetValue<int>(out var n) || n < 1 || n > form.Lines.Count)
                    return new Reply(null, "no line");
                line = n;
            }
            got.Add(new WrittenLine(speaker, words, line, false));
        }
        if (!form.Shorten && form.Bubbles > 1 && names.Count > 1 && got.Select(g => g.Speaker).Distinct().Count() < got.Count)
            return new Reply(got, "same speaker twice");
        return new Reply(got, null);
    }

    /// <summary>The words as the trial cleaned them, then as the layer keeps them (one line).</summary>
    internal static string Clean(string s, IEnumerable<string> names)
    {
        var t = s.Trim();
        foreach (var n in names) t = Regex.Replace(t, "^" + Regex.Escape(n) + @"\s*:\s*", "");
        t = t.Trim().Trim('"', '“', '”', '\'').Trim();
        t = Regex.Replace(t, @"\s+", " ");
        return Lettering.CleanWords(t);
    }

    /// <summary>
    /// The last resort when a bubble is still too long (the trial needed it for 3 answers of 120): at the last clause end
    /// within the limit (a comma, a full stop, a question or exclamation mark, a semicolon), else at the limit with "…".
    /// </summary>
    public static string Cut(string s, int limit)
    {
        var w = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (w.Length <= limit) return s;
        for (var k = limit; k >= 3; k--)
            if (w[k - 1].EndsWith(',') || w[k - 1].EndsWith('.') || w[k - 1].EndsWith('!') || w[k - 1].EndsWith('?') || w[k - 1].EndsWith(';'))
                return string.Join(' ', w.Take(k)).TrimEnd(',', ';') + (w[k - 1].EndsWith(',') || w[k - 1].EndsWith(';') ? "." : "");
        return string.Join(' ', w.Take(limit)).TrimEnd(',', ';', ':') + "…";
    }
}
