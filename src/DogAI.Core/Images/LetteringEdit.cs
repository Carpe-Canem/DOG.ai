using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DogAI.Core.Images;

/// <summary>
/// What the <b>Letter…</b> editor does to a layer (M34 step 3), as pure rules: adding bubbles, moving and resizing them
/// (clamped inside the picture), changing a piece's kind, choosing which bubbles <b>Write the lines</b> fills and putting
/// the model's lines into them. The page measures the fonts and draws; everything it hands back goes through here, so a
/// layer the editor saves never has a <see cref="Lettering.Problem"/>.
/// </summary>
public static class LetteringEdit
{
    /// <summary>
    /// The smallest size words are read at comfortably, as a share of the picture's height (20 px on a picture 640 high).
    /// <b>Write the lines</b> works out a bubble's word limit at this size with the page's own font.
    /// </summary>
    public const double ReadableSize = 0.032;

    /// <summary>The sizes fitting the words to a bubble tries, as shares of the picture's height: never smaller, never larger.</summary>
    public const double SmallestFit = 0.022, LargestFit = 0.075;

    /// <summary>The sizes the editor offers, as shares of the picture's height; null fits the words to the bubble.</summary>
    public static readonly IReadOnlyList<(string Name, double? Size)> Sizes =
        [("Fit to the bubble", null), ("Small", 0.03), ("Medium", 0.045), ("Large", 0.06), ("Very large", 0.09)];

    /// <summary>The kinds as the editor names them.</summary>
    public static string KindName(LetteringKind kind) => kind switch
    {
        LetteringKind.Speech => "Speech bubble",
        LetteringKind.Thought => "Thought bubble",
        LetteringKind.Whisper => "Whisper",
        LetteringKind.Shout => "Shout",
        LetteringKind.Caption => "Caption",
        _ => "Sound effect",
    };

    public static string FaceName(LetteringFace face) => face switch
    {
        LetteringFace.Bangers => "Bangers",
        LetteringFace.PatrickHand => "Patrick Hand",
        _ => "Comic Neue",
    };

    /// <summary>The kinds whose pieces are bubbles someone says or thinks (the ones <b>Write the lines</b> fills).</summary>
    public static bool IsBubble(LetteringKind kind) => kind is LetteringKind.Speech or LetteringKind.Thought or LetteringKind.Whisper or LetteringKind.Shout;

    // ---- Places ----

    /// <summary>A box made to fit the picture: at least <see cref="Lettering.MinSide"/> on each side, never past an edge.</summary>
    public static LetteringBox Clamp(LetteringBox box)
    {
        double w = Math.Clamp(Finite(box.W, 0.2), Lettering.MinSide, 1), h = Math.Clamp(Finite(box.H, 0.2), Lettering.MinSide, 1);
        double x = Math.Clamp(Finite(box.X, 0), 0, 1 - w), y = Math.Clamp(Finite(box.Y, 0), 0, 1 - h);
        return new LetteringBox(x, y, w, h);
    }

    public static LetteringPoint Clamp(LetteringPoint p) => new(Math.Clamp(Finite(p.X, 0.5), 0, 1), Math.Clamp(Finite(p.Y, 0.5), 0, 1));

    private static double Finite(double v, double otherwise) => double.IsFinite(v) ? v : otherwise;

    /// <summary>
    /// A piece moved or resized in the page. A bubble the picture drew stays where the picture has it (its white inside
    /// belongs to the picture's own outline); every other piece takes the new place, clamped, and its tail if it has one.
    /// </summary>
    public static Lettering Place(Lettering layer, int index, LetteringBox box, LetteringPoint? tail)
    {
        if (index < 0 || index >= layer.Pieces.Count) return layer;
        var p = layer.Pieces[index];
        if (p.Shape == LetteringShape.Found) return layer;
        var placed = p with
        {
            Box = Clamp(box),
            Tail = p.Tail is null || tail is null || !Lettering.TakesTail(p.Kind) ? p.Tail : Clamp(tail.Value),
        };
        return Replace(layer, index, placed);
    }

    public static Lettering Replace(Lettering layer, int index, LetteringPiece piece)
    {
        if (index < 0 || index >= layer.Pieces.Count) return layer;
        var pieces = layer.Pieces.ToList();
        pieces[index] = piece;
        return layer with { Pieces = pieces };
    }

    public static Lettering Remove(Lettering layer, int index)
    {
        if (index < 0 || index >= layer.Pieces.Count) return layer;
        var pieces = layer.Pieces.ToList();
        pieces.RemoveAt(index);
        return layer with { Pieces = pieces };
    }

    /// <summary>
    /// A piece made another kind: that kind's outline and font (its size kept), and no tail where the kind takes none. A
    /// bubble the picture drew stays the picture's while it becomes speech or a thought; as anything else it becomes one of
    /// DOG.ai's own at the same place.
    /// </summary>
    public static LetteringPiece ChangeKind(LetteringPiece p, LetteringKind kind)
    {
        if (p.Kind == kind) return p;
        if (p.Shape == LetteringShape.Found && Lettering.ShapesFor(kind).Contains(LetteringShape.Found))
            return p with { Kind = kind };
        var own = p.AsOwn();
        var font = Lettering.UsualFont(kind) with { Size = p.Font.Size };
        LetteringPoint? tail = Lettering.TakesTail(kind) ? own.Tail ?? TailUnder(own.Box) : null;
        return own with { Kind = kind, Shape = Lettering.UsualShape(kind), Font = font, Tail = tail };
    }

    /// <summary>The tail a new bubble starts with: pointing down from its middle, toward where a face usually is.</summary>
    public static LetteringPoint TailUnder(LetteringBox box) => Clamp(new LetteringPoint(box.X + box.W / 2, Math.Min(1, box.Bottom + Math.Max(0.08, box.H * 0.7))));

    /// <summary>Whether a piece's bold and italics can be set (only Comic Neue has them).</summary>
    public static bool HasStyles(LetteringFace face) => face == LetteringFace.ComicNeue;

    /// <summary>A piece set in another face: bold and italics go where the face has none.</summary>
    public static LetteringFont WithFace(LetteringFont font, LetteringFace face) =>
        HasStyles(face) ? font with { Face = face } : font with { Face = face, Bold = false, Italic = false };

    // ---- Adding ----

    /// <summary>
    /// One new piece of a kind, at the top left (a sound effect in the middle), a little further along for each piece of
    /// that kind already there; null when the picture already has <see cref="Lettering.MaxPieces"/>.
    /// </summary>
    public static Lettering? Add(Lettering layer, LetteringKind kind)
    {
        if (layer.Pieces.Count >= Lettering.MaxPieces) return null;
        var same = layer.Pieces.Count(p => p.Kind == kind);
        var step = 0.035 * (same % 6);
        var box = DefaultBox(kind, layer.Width, layer.Height, step);
        var piece = LetteringPiece.Of(kind, box, Lettering.TakesTail(kind) ? TailUnder(box) : null);
        return layer with { Pieces = [.. layer.Pieces, piece] };
    }

    /// <summary>The box a new piece of a kind starts in: a shape that looks right on a picture of any shape.</summary>
    public static LetteringBox DefaultBox(LetteringKind kind, int width, int height, double step = 0)
    {
        var aspect = height > 0 ? (double)width / height : 1.5;
        // Width as a share of the picture's width, and the shape as width ÷ height in pixels.
        var (w, ratio, x, y) = kind switch
        {
            LetteringKind.Caption => (0.36, 4.5, 0.03, 0.03),
            LetteringKind.Sound => (0.26, 2.6, 0.37, 0.55),
            LetteringKind.Shout => (0.3, 1.45, 0.06, 0.05),
            LetteringKind.Thought => (0.28, 1.4, 0.06, 0.05),
            _ => (0.27, 1.5, 0.06, 0.05),
        };
        if (aspect < 1) w = Math.Min(0.7, w * 1.45); // a tall picture: the same bubble is a larger share of its width
        var h = w * aspect / ratio;
        return Clamp(new LetteringBox(x + step, y + step, w, h));
    }

    /// <summary>
    /// <b>Add bubbles</b> (M34's first version): one speech bubble for each speaker who has none yet, side by side along the
    /// top, its tail pointing down, for the owner to drag; one bubble with nobody's name when there are no speakers. Gives
    /// how many were added (0 when every speaker already has one, or the picture is full).
    /// </summary>
    public static (Lettering Layer, int Added) AddForSpeakers(Lettering layer, IReadOnlyList<string> speakers)
    {
        var names = speakers.Select(Lettering.CleanSpeaker).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => !layer.Pieces.Any(p => string.Equals(p.Speaker, n, StringComparison.OrdinalIgnoreCase))).Take(3).ToList();
        if (names.Count == 0 && speakers.Count > 0) return (layer, 0);
        var slots = names.Count == 0 ? [null] : names.Cast<string?>().ToList();
        var room = Lettering.MaxPieces - layer.Pieces.Count;
        slots = slots.Take(Math.Max(0, room)).ToList();
        var pieces = layer.Pieces.ToList();
        var template = DefaultBox(LetteringKind.Speech, layer.Width, layer.Height);
        var w = Math.Min(template.W, 0.9 / Math.Max(1, slots.Count));
        var h = template.H * (w / template.W);
        for (var i = 0; i < slots.Count; i++)
        {
            var cx = (i + 0.5) / slots.Count;
            var box = Clamp(new LetteringBox(cx - w / 2, 0.04, w, h));
            pieces.Add(LetteringPiece.Of(LetteringKind.Speech, box, TailUnder(box), "", slots[i]));
        }
        return (layer with { Pieces = pieces }, slots.Count);
    }

    /// <summary>
    /// <b>Find bubbles</b>: the bubbles the picture drew become pieces, except where a piece already is (found before, or
    /// one of DOG.ai's own over it), up to <see cref="Lettering.MaxPieces"/>. Gives how many were added.
    /// </summary>
    public static (Lettering Layer, int Added) AddFound(Lettering layer, IReadOnlyList<FoundBubble> found)
    {
        var pieces = layer.Pieces.ToList();
        var added = 0;
        foreach (var bubble in found)
        {
            if (pieces.Count >= Lettering.MaxPieces) break;
            if (pieces.Any(p => Overlap(p.Box, bubble.Box) > 0.3)) continue;
            pieces.Add(bubble.ToPiece());
            added++;
        }
        return (layer with { Pieces = pieces }, added);
    }

    /// <summary>The shared area of two boxes as a share of the smaller one.</summary>
    public static double Overlap(LetteringBox a, LetteringBox b)
    {
        var w = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
        var h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
        if (w <= 0 || h <= 0) return 0;
        var smaller = Math.Min(a.W * a.H, b.W * b.H);
        return smaller <= 0 ? 0 : w * h / smaller;
    }

    /// <summary>
    /// The size <b>Find bubbles</b> judges a picture at: as it is up to the pixels of 960 × 640 (where the finder was
    /// measured: its reach and steps are in pixels), else made smaller to that many pixels, its shape kept. A Normal or
    /// Fine picture, or one made larger, is judged at the size the rule was tuned at, not at its own.
    /// </summary>
    public static (int Width, int Height) FinderSize(int width, int height)
    {
        const double measured = 960 * 640;
        if (width < 1 || height < 1) return (0, 0);
        var pixels = (double)width * height;
        if (pixels <= measured) return (width, height);
        var s = Math.Sqrt(measured / pixels);
        return (Math.Max(1, (int)Math.Round(width * s)), Math.Max(1, (int)Math.Round(height * s)));
    }

    // ---- Write the lines ----

    /// <summary>
    /// The bubbles <b>Write the lines</b> fills, at most <see cref="LetteringWriter.MaxBubbles"/>, in the layer's order:
    /// empty bubbles first, then bubbles whose words the model wrote. Words the owner typed are never written over.
    /// </summary>
    public static IReadOnlyList<int> ToFill(Lettering layer)
    {
        var bubbles = layer.Pieces.Select((p, i) => (p, i)).Where(x => IsBubble(x.p.Kind)).ToList();
        return bubbles.Where(x => x.p.Words.Length == 0)
            .Concat(bubbles.Where(x => x.p.Words.Length > 0 && x.p.From != WordsFrom.Owner))
            .Take(LetteringWriter.MaxBubbles).Select(x => x.i).ToList();
    }

    /// <summary>
    /// The most words a bubble is asked for, however large it is: a bubble is read at a glance, and the line form was
    /// trialled at 8 and 10 words (M34 step 1). A larger bubble gets larger letters, not more words.
    /// </summary>
    public const int MostWords = 12;

    /// <summary>
    /// The one word limit for an ask (the line form takes one): the smallest of the bubbles' room at
    /// <see cref="ReadableSize"/>, at most <see cref="MostWords"/>; null when a bubble holds fewer than
    /// <see cref="LetteringWriter.MinLimit"/> words.
    /// </summary>
    public static int? Limit(IReadOnlyList<int> wordsThatFit)
    {
        if (wordsThatFit.Count == 0) return null;
        var least = wordsThatFit.Min();
        return least < LetteringWriter.MinLimit ? null : Math.Min(least, MostWords);
    }

    /// <summary>
    /// The model's lines put into the chosen bubbles: a bubble that already names the line's speaker takes it, else the
    /// next one in order. Each takes the words, the speaker and the mark of who wrote them; a bubble left over keeps what it had.
    /// </summary>
    public static Lettering Fill(Lettering layer, IReadOnlyList<int> chosen, WrittenLines lines)
    {
        var free = chosen.Where(i => i >= 0 && i < layer.Pieces.Count).ToList();
        var pieces = layer.Pieces.ToList();
        foreach (var line in lines.Bubbles)
        {
            if (free.Count == 0) break;
            var slot = free.FirstOrDefault(i => string.Equals(pieces[i].Speaker, line.Speaker, StringComparison.OrdinalIgnoreCase), -1);
            if (slot < 0) slot = free[0];
            free.Remove(slot);
            pieces[slot] = pieces[slot] with
            {
                Words = Lettering.CleanWords(line.Words),
                Speaker = Lettering.CleanSpeaker(line.Speaker),
                From = lines.From,
            };
        }
        return layer with { Pieces = pieces };
    }

    // ---- For the page ----

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// The layer as the page draws it: each piece with the box its words are fitted into (<see cref="LetteringFit.TextBox"/>,
    /// worked out here so the rule is in one place) and the fitting sizes. Never logged.
    /// </summary>
    public static string PageJson(Lettering layer) => JsonSerializer.Serialize(new
    {
        w = layer.Width,
        h = layer.Height,
        smallest = SmallestFit,
        readable = ReadableSize,
        largest = LargestFit,
        pieces = layer.Pieces.Select(p => new
        {
            kind = p.Kind,
            shape = p.Shape,
            box = p.Box,
            tail = p.Tail is { } t ? new { x = t.X, y = t.Y } : null,
            words = p.Words,
            font = p.Font,
            from = p.From,
            outline = p.Inside?.Outline.Select(q => new[] { q.X, q.Y }),
            text = LetteringFit.TextBox(p, layer.Width, layer.Height),
        }),
    }, Json);
}

/// <summary>
/// A try's lettering while DOG.ai is open (M34 step 3): memory only, like the try itself, held by the try's picture bytes
/// (they stay the same when a try is marked kept, so the layer follows it), and gone when the try is. It reaches the disk
/// only when the try is kept, through <see cref="ILetteringStore.SetAsync"/>.
/// </summary>
public sealed class TryLettering
{
    private readonly ConditionalWeakTable<byte[], Lettering> _layers = new();

    public Lettering? Of(byte[]? image) => image is not null && _layers.TryGetValue(image, out var layer) ? layer : null;

    /// <summary>Holds a try's layer; an empty one or null lets it go.</summary>
    public void Set(byte[] image, Lettering? layer)
    {
        if (layer is null || layer.Pieces.Count == 0) _layers.Remove(image);
        else _layers.AddOrUpdate(image, layer);
        Changed?.Invoke();
    }

    public event Action? Changed;
}
