using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DogAI.Core.Images;

// Lettering (M34): words DOG.ai draws over a picture (speech and thought bubbles, whispers, shouts, captions, sound
// effects), kept as data beside the picture and never painted into it. The kept picture still draws again byte for byte;
// the page draws the layer over it wherever it is shown, and bakes it in only for a saved file and the story exports.
// Nothing here is ever sent to the picture engine.

/// <summary>What a piece of lettering is. Saved by name: keep the names, add new kinds last.</summary>
public enum LetteringKind { Speech, Thought, Whisper, Shout, Caption, Sound }

/// <summary>
/// The outline a piece is drawn with. <see cref="Found"/> is a bubble the picture model drew itself, found by
/// <see cref="BubbleFinder"/>: DOG.ai draws no outline for it, only paints its inside white (<see cref="FoundInside"/>).
/// Saved by name: keep the names, add new shapes last.
/// </summary>
public enum LetteringShape { Oval, Cloud, Spiky, Box, None, Found }

/// <summary>The bundled fonts (M34 decision 3), by a fixed id: never a path or a font name from outside.</summary>
public enum LetteringFace { ComicNeue, Bangers, PatrickHand }

/// <summary>Who wrote a piece's words: the owner, the chat model shortening one of the passage's lines, or the chat model writing a new one.</summary>
public enum WordsFrom { Owner, Shortened, Written }

/// <summary>A point on the picture, as fractions of its width and height (0 to 1), so one layer fits the picture at any size.</summary>
public readonly record struct LetteringPoint(double X, double Y);

/// <summary>A box on the picture, as fractions of its width and height.</summary>
public sealed record LetteringBox(double X, double Y, double W, double H)
{
    [JsonIgnore] public double Right => X + W;
    [JsonIgnore] public double Bottom => Y + H;
}

/// <summary>A piece's font: a bundled face, bold and italic (Comic Neue only: the other two have one style each), and its size as a fraction of the picture's height (null: fitted to the box by the page).</summary>
public sealed record LetteringFont(LetteringFace Face = LetteringFace.ComicNeue, bool Bold = false, bool Italic = false, double? Size = null);

/// <summary>
/// The inside of a bubble the picture model drew (<see cref="LetteringShape.Found"/>): its outline as a closed polygon,
/// which the page fills white (wiping any scribbled lettering), and the largest box inside it, where the words go. Both
/// in fractions of the picture.
/// </summary>
public sealed record FoundInside(IReadOnlyList<LetteringPoint> Outline, LetteringBox TextBox);

/// <summary>One piece of lettering.</summary>
/// <param name="Box">Where the piece is: the bubble's outer box (for a found bubble, its inside's bounding box).</param>
/// <param name="Tail">Where a bubble's tail points (at the speaker), or null for none. Never on a caption, a sound effect or a found bubble (it has its own).</param>
/// <param name="Words">The words, as cleaned by <see cref="Lettering.CleanWords"/>. May be empty while a bubble waits for them.</param>
/// <param name="Speaker">Who says it, as far as anyone knows (a name from the story or chat), or null.</param>
/// <param name="From">Who wrote the words: lines the model wrote are marked so the owner can tell them apart (M34 decision 2).</param>
/// <param name="Inside">Only for <see cref="LetteringShape.Found"/>.</param>
public sealed record LetteringPiece(
    LetteringKind Kind,
    LetteringShape Shape,
    LetteringBox Box,
    LetteringPoint? Tail,
    string Words,
    LetteringFont Font,
    string? Speaker = null,
    WordsFrom From = WordsFrom.Owner,
    FoundInside? Inside = null)
{
    /// <summary>A new piece of a kind, with that kind's usual outline and font.</summary>
    public static LetteringPiece Of(LetteringKind kind, LetteringBox box, LetteringPoint? tail = null, string words = "", string? speaker = null) =>
        new(kind, Lettering.UsualShape(kind), box, Lettering.TakesTail(kind) ? tail : null, Lettering.CleanWords(words),
            Lettering.UsualFont(kind), Lettering.CleanSpeaker(speaker));

    /// <summary>
    /// A bubble the picture drew becomes one of DOG.ai's own at the same place (M34 default 5: a redrawn picture does not
    /// have the old one's bubbles). Its words, speaker and font stay; a thought keeps its cloud. Anything else is as it was.
    /// </summary>
    public LetteringPiece AsOwn() => Shape != LetteringShape.Found
        ? this
        : this with { Shape = Kind == LetteringKind.Thought ? LetteringShape.Cloud : LetteringShape.Oval, Inside = null };

    /// <summary>The owner's own words: the model's mark goes.</summary>
    public LetteringPiece WithWords(string words) => this with { Words = Lettering.CleanWords(words), From = WordsFrom.Owner };
}

/// <summary>
/// The lettering layer of one picture (M34): its pieces in drawing order, made for a picture of
/// <see cref="Width"/> × <see cref="Height"/> pixels (the kept picture's own size). One layer per picture (default 4).
/// Everything read from outside (a stored row, a restored backup) goes through <see cref="Read"/>, which cleans the words
/// and refuses anything out of bounds, as cards' Looks are cleaned on every read.
/// </summary>
public sealed record Lettering(int Width, int Height, IReadOnlyList<LetteringPiece> Pieces)
{
    /// <summary>The most pieces on one picture.</summary>
    public const int MaxPieces = 12;

    /// <summary>The longest a piece's words may be, in characters (a bubble holds a sentence or two, a caption a little more).</summary>
    public const int MaxWordsLength = 300;

    /// <summary>The most lines a piece's words may have (the owner's own line breaks).</summary>
    public const int MaxLines = 6;

    /// <summary>The longest a speaker's name may be, in characters.</summary>
    public const int MaxSpeakerLength = 60;

    /// <summary>The most points a found bubble's outline may have.</summary>
    public const int MaxOutline = 400;

    /// <summary>The smallest a piece's box may be on either side, as a fraction of the picture.</summary>
    public const double MinSide = 0.01;

    /// <summary>The smallest and largest a font size may be, as a fraction of the picture's height.</summary>
    public const double MinFontSize = 0.008, MaxFontSize = 0.4;

    /// <summary>The largest picture side a layer may be made for (the largest a kept picture can be is under this).</summary>
    public const int MaxSide = 16_384;

    /// <summary>The longest a layer may be as stored text; a longer one is not read.</summary>
    public const int MaxJsonLength = 400_000;

    public static Lettering Empty(int width, int height) => new(width, height, []);

    /// <summary>The outline a kind is drawn with when DOG.ai draws it.</summary>
    public static LetteringShape UsualShape(LetteringKind kind) => kind switch
    {
        LetteringKind.Thought => LetteringShape.Cloud,
        LetteringKind.Shout => LetteringShape.Spiky,
        LetteringKind.Caption => LetteringShape.Box,
        LetteringKind.Sound => LetteringShape.None,
        _ => LetteringShape.Oval, // speech, and a whisper (the page draws its outline dashed)
    };

    /// <summary>The font a kind starts with: Bangers for shouts and sound effects, Comic Neue for the rest, a whisper in italics.</summary>
    public static LetteringFont UsualFont(LetteringKind kind) => kind switch
    {
        LetteringKind.Shout or LetteringKind.Sound => new LetteringFont(LetteringFace.Bangers),
        LetteringKind.Whisper => new LetteringFont(LetteringFace.ComicNeue, Italic: true),
        _ => new LetteringFont(),
    };

    /// <summary>Whether a kind can have a tail (bubbles can; captions and sound effects cannot).</summary>
    public static bool TakesTail(LetteringKind kind) => kind is not (LetteringKind.Caption or LetteringKind.Sound);

    /// <summary>The outlines a kind may be drawn with. Only speech and thought bubbles can be ones the picture drew.</summary>
    public static IReadOnlyList<LetteringShape> ShapesFor(LetteringKind kind) => kind switch
    {
        LetteringKind.Speech => [LetteringShape.Oval, LetteringShape.Found],
        LetteringKind.Thought => [LetteringShape.Cloud, LetteringShape.Found],
        LetteringKind.Whisper => [LetteringShape.Oval],
        LetteringKind.Shout => [LetteringShape.Spiky],
        LetteringKind.Caption => [LetteringShape.Box],
        _ => [LetteringShape.None],
    };

    /// <summary>
    /// The same layer for a new picture of another size (M34 default 5, <b>Redraw picture</b>): the words stay where they
    /// were, and bubbles found in the old picture become DOG.ai's own at the same places.
    /// </summary>
    public Lettering CarriedTo(int width, int height) => new(width, height, Pieces.Select(p => p.AsOwn()).ToList());

    /// <summary>What is wrong with the layer for a picture, in words, or null when it can be kept.</summary>
    public string? Problem()
    {
        if (Width < 1 || Height < 1 || Width > MaxSide || Height > MaxSide) return "The lettering’s picture size isn’t one a picture can have.";
        if (Pieces is null) return "The lettering has no list of pieces.";
        if (Pieces.Count > MaxPieces) return $"A picture can have at most {MaxPieces} pieces of lettering.";
        foreach (var piece in Pieces)
            if (PieceProblem(piece) is { } problem) return problem;
        return null;
    }

    private static string? PieceProblem(LetteringPiece? p)
    {
        if (p is null || p.Box is null || p.Font is null) return "A piece of lettering is missing its place or its font.";
        if (!Enum.IsDefined(p.Kind) || !Enum.IsDefined(p.Shape) || !Enum.IsDefined(p.From) || !Enum.IsDefined(p.Font.Face))
            return "A piece of lettering is of a kind DOG.ai doesn’t know.";
        if (!ShapesFor(p.Kind).Contains(p.Shape)) return "A piece of lettering has an outline its kind can’t have.";
        if (!Fraction(p.Box.X) || !Fraction(p.Box.Y) || !Finite(p.Box.W) || !Finite(p.Box.H)
            || p.Box.W < MinSide || p.Box.H < MinSide || p.Box.Right > 1 + 1e-9 || p.Box.Bottom > 1 + 1e-9)
            return "A piece of lettering isn’t inside the picture.";
        if (p.Tail is { } tail && (!TakesTail(p.Kind) || p.Shape == LetteringShape.Found || !Fraction(tail.X) || !Fraction(tail.Y)))
            return "A piece of lettering has a tail it can’t have.";
        if (p.Font.Face != LetteringFace.ComicNeue && (p.Font.Bold || p.Font.Italic))
            return "Only Comic Neue comes in bold and italics.";
        if (p.Font.Size is { } size && (!Finite(size) || size < MinFontSize || size > MaxFontSize))
            return "A piece of lettering’s size is out of bounds.";
        if (p.Words is null || p.Words != CleanWords(p.Words)) return "A piece of lettering’s words aren’t cleaned.";
        if (p.Speaker is not null && p.Speaker != CleanSpeaker(p.Speaker)) return "A piece of lettering’s speaker isn’t cleaned.";
        if (p.Shape == LetteringShape.Found)
        {
            if (p.Inside is not { Outline: { } outline, TextBox: { } text }) return "A found bubble is missing its inside.";
            if (outline.Count < 3 || outline.Count > MaxOutline) return "A found bubble’s outline has too few or too many points.";
            if (outline.Any(q => !Fraction(q.X) || !Fraction(q.Y))) return "A found bubble’s outline isn’t inside the picture.";
            if (!Fraction(text.X) || !Fraction(text.Y) || !Finite(text.W) || !Finite(text.H) || text.W <= 0 || text.H <= 0
                || text.Right > 1 + 1e-9 || text.Bottom > 1 + 1e-9)
                return "A found bubble’s place for words isn’t inside the picture.";
        }
        else if (p.Inside is not null) return "Only a found bubble has an inside of its own.";
        return null;
    }

    private static bool Finite(double v) => double.IsFinite(v);
    private static bool Fraction(double v) => double.IsFinite(v) && v >= 0 && v <= 1;

    // ---- Words from outside ----

    /// <summary>
    /// A piece's words as they may be kept and drawn: from the owner, the chat model or a restored backup alike. Line
    /// ends made plain, no control characters or direction overrides (they could make the words read as something else),
    /// spaces collapsed, each line trimmed, at most one empty line in a row and <see cref="MaxLines"/> lines, at most
    /// <see cref="MaxWordsLength"/> characters (never half a character). The page draws them as text on a canvas, never as markup.
    /// </summary>
    public static string CleanWords(string? words)
    {
        if (string.IsNullOrEmpty(words)) return "";
        var plain = Plain(words.Replace("\r\n", "\n").Replace('\r', '\n'), keepLines: true);
        var lines = new List<string>();
        var blank = false;
        foreach (var raw in plain.Split('\n'))
        {
            var line = Collapse(raw);
            if (line.Length == 0)
            {
                if (lines.Count > 0 && !blank) { lines.Add(""); blank = true; }
                continue;
            }
            lines.Add(line);
            blank = false;
        }
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        if (lines.Count > MaxLines) lines = [.. lines.Take(MaxLines - 1), string.Join(' ', lines.Skip(MaxLines - 1).Where(l => l.Length > 0))];
        return CutAt(string.Join('\n', lines), MaxWordsLength);
    }

    /// <summary>A speaker's name as it may be kept: one line, plain, at most <see cref="MaxSpeakerLength"/> characters; null when nothing is left.</summary>
    public static string? CleanSpeaker(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var clean = CutAt(Collapse(Plain(name, keepLines: false)), MaxSpeakerLength);
        return clean.Length == 0 ? null : clean;
    }

    private static string Plain(string text, bool keepLines)
    {
        var b = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c == '\n') { b.Append(keepLines ? '\n' : ' '); continue; }
            if (c == '\t') { b.Append(' '); continue; }
            if (char.IsControl(c) || IsDirectionControl(c) || c == '﻿') continue;
            b.Append(c);
        }
        return b.ToString();
    }

    /// <summary>Embeddings, overrides and isolates (they can make words show in another order than they are stored). The marks (U+200E, U+200F) stay.</summary>
    private static bool IsDirectionControl(char c) => c is >= '‪' and <= '‮' or >= '⁦' and <= '⁩';

    private static string Collapse(string line) => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim();

    private static string CutAt(string text, int max)
    {
        if (text.Length <= max) return text;
        var end = char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return text[..end].TrimEnd();
    }

    // ---- Stored as text ----

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        MaxDepth = 16,
    };

    /// <summary>The pieces as stored (the size is stored beside them).</summary>
    public string PiecesJson() => JsonSerializer.Serialize(Pieces, Json);

    /// <summary>
    /// A stored layer read back, its words cleaned again; null when it cannot be read or is out of bounds (a damaged row
    /// or a backup from somewhere else shows the picture without lettering, never fails).
    /// </summary>
    public static Lettering? Read(int width, int height, string? piecesJson)
    {
        if (string.IsNullOrEmpty(piecesJson) || piecesJson.Length > MaxJsonLength) return null;
        List<LetteringPiece?>? pieces;
        try
        {
            pieces = JsonSerializer.Deserialize<List<LetteringPiece?>>(piecesJson, Json);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
        if (pieces is null || pieces.Count > MaxPieces || pieces.Any(p => p is null)) return null;
        var layer = new Lettering(width, height, pieces.Select(p => p! with
        {
            Words = CleanWords(p.Words),
            Speaker = CleanSpeaker(p.Speaker),
        }).ToList());
        return layer.Problem() is null ? layer : null;
    }
}

/// <summary>Where a piece's words go inside it: rules that need no font (M34 default 3; the page measures the font and fits the words into this box).</summary>
public static class LetteringFit
{
    /// <summary>
    /// The box the words are fitted into, in fractions of the picture: a found bubble's own box; inside a drawn outline
    /// the part that stays clear of it (an oval's inscribed rectangle, a cloud's and a shout's a little less, a caption
    /// less a margin); a sound effect its whole box. Not measured against a font yet (step 3 draws them).
    /// </summary>
    public static LetteringBox TextBox(LetteringPiece piece, int width, int height)
    {
        if (piece.Shape == LetteringShape.Found && piece.Inside is { } inside) return inside.TextBox;
        var b = piece.Box;
        var share = piece.Shape switch
        {
            LetteringShape.Oval => 1 / Math.Sqrt(2),
            LetteringShape.Cloud => 0.62,
            LetteringShape.Spiky => 0.58,
            _ => 1.0,
        };
        if (piece.Shape == LetteringShape.Box)
        {
            // A margin of 6% of the box's shorter side, in pixels, on every side.
            var margin = 0.06 * Math.Min(b.W * width, b.H * height);
            double mx = margin / width, my = margin / height;
            return new LetteringBox(b.X + mx, b.Y + my, Math.Max(b.W - 2 * mx, 0), Math.Max(b.H - 2 * my, 0));
        }
        double w = b.W * share, h = b.H * share;
        return new LetteringBox(b.X + (b.W - w) / 2, b.Y + (b.H - h) / 2, w, h);
    }
}

/// <summary>A picture's lettering kept beside it (M34 default 1): one row per kept picture, deleted with it by a trigger.</summary>
public sealed class KeptLettering
{
    /// <summary>The kept picture's id (a row of <c>Pictures</c>): the key, so a picture has one layer at most.</summary>
    public long PictureId { get; set; }

    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime ChangedAt { get; set; }

    /// <summary>The pieces as <see cref="Lettering.PiecesJson"/> writes them.</summary>
    public string Pieces { get; set; } = "";
}

/// <summary>
/// Kept pictures' lettering. A layer reaches the disk only beside a kept picture, through <see cref="SetAsync"/>; a try's
/// layer stays in memory with the try. Nothing here is logged.
/// </summary>
public interface ILetteringStore
{
    /// <summary>A picture's layer, cleaned; null when it has none (or its row cannot be read).</summary>
    Task<Lettering?> GetAsync(long pictureId, CancellationToken ct = default);

    /// <summary>Which of these pictures have a layer (for marks on a grid of tiles).</summary>
    Task<IReadOnlySet<long>> LetteredAsync(IReadOnlyCollection<long> pictureIds, CancellationToken ct = default);

    /// <summary>
    /// Keeps a picture's layer, replacing the one it had. Throws <see cref="InvalidOperationException"/> with words when
    /// the layer has a <see cref="Lettering.Problem"/>, the picture is gone, or the layer was made for another size.
    /// An empty layer removes the row.
    /// </summary>
    Task SetAsync(long pictureId, Lettering layer, CancellationToken ct = default);

    /// <summary>Removes a picture's layer; nothing happens when it has none.</summary>
    Task DeleteAsync(long pictureId, CancellationToken ct = default);

    /// <summary>A picture's layer was kept, changed or removed.</summary>
    event Action<long>? Changed;
}
