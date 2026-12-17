using System.Globalization;
using DogAI.Core.Images;

namespace DogAI.Core.Video;

/// <summary>
/// One LoRA in use on the Video page (M37 step 4): the LoRA as the owner picked it (a pair or one file, known by its
/// file's path inside the video LoRA folder; a pair by its high-noise file's) and its strength. What is sent for it
/// is worked out from the files as they are matched now (<see cref="VideoLoraUses.Rows"/>), so what the row shows is
/// what the clip gets.
/// </summary>
public sealed record VideoLoraUse(string Path, double Strength = 1);

/// <summary>A LoRA in use as the page shows it: the use, and the LoRA it stands for now.</summary>
/// <param name="Item">The LoRA among the files in the folder; null when its file is not there anymore.</param>
/// <param name="OtherModel">True for a LoRA made for the other video model: shown, and never sent.</param>
public sealed record VideoLoraRow(VideoLoraUse Use, VideoLoraItem? Item, bool OtherModel = false)
{
    /// <summary>Its file is not in the folder: shown as not found, and never sent.</summary>
    public bool Missing => Item is null;

    /// <summary>True when the clip is made with it.</summary>
    public bool Sent => Item is not null && !OtherModel;
}

/// <summary>
/// The rules for the LoRAs in use on the Video page (M37 step 4). Pure: the page hands over the files as
/// <see cref="VideoLoraPairs.Match"/> gave them. A LoRA that is gone or made for the other model stays in the list,
/// shown as such, and is left out of every request.
/// </summary>
public static class VideoLoraUses
{
    /// <summary>The smallest strength the page's box takes, and its step.</summary>
    public const double LeastStrength = 0.05;

    /// <summary>
    /// The LoRAs in use as rows, in the order they were taken. A use stands for the LoRA that holds its file now
    /// (the file may have become one half of a pair since, or stand alone again). Two uses that have become one
    /// LoRA are one row, the first.
    /// </summary>
    /// <param name="items">Every usable LoRA in the folder, whichever model it is for.</param>
    public static IReadOnlyList<VideoLoraRow> Rows(IReadOnlyList<VideoLoraUse> uses, IReadOnlyList<VideoLoraItem> items, VideoModelKind model)
    {
        var rows = new List<VideoLoraRow>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var use in uses)
        {
            var item = ItemOf(items, use.Path);
            if (!seen.Add(item?.Path ?? ImageModelCatalog.Normalise(use.Path))) continue;
            rows.Add(new VideoLoraRow(use, item, item is not null && !VideoLoraKinds.Fits(item.Kind, model)));
        }
        return rows;
    }

    /// <summary>The LoRA whose file (either file of a pair) is at this path, or null.</summary>
    public static VideoLoraItem? ItemOf(IReadOnlyList<VideoLoraItem> items, string path)
    {
        var normal = ImageModelCatalog.Normalise(path);
        return items.FirstOrDefault(i => Same(i.File.Path, normal) || (i.Low is { } low && Same(low.Path, normal)));
    }

    private static bool Same(string a, string b) => string.Equals(ImageModelCatalog.Normalise(a), b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The request's LoRA list for these rows: each LoRA that is here and fits the model, a pair as its two files,
    /// in the rows' order (<see cref="VideoLoraItem.ToRequest"/>). Null for none.
    /// </summary>
    public static IReadOnlyList<VideoLora>? Request(IReadOnlyList<VideoLoraRow> rows, VideoModelKind model)
    {
        var list = rows.Where(r => r.Sent).SelectMany(r => r.Item!.ToRequest(r.Use.Strength, model)).ToList();
        return list.Count == 0 ? null : list;
    }

    /// <summary>How many LoRA files the rows send (a pair is two).</summary>
    public static int Files(IReadOnlyList<VideoLoraRow> rows, VideoModelKind model) => Request(rows, model)?.Count ?? 0;

    /// <summary>Why this LoRA cannot be taken as well, in words, or null: a clip takes at most <see cref="VideoLoras.MaxFiles"/> files.</summary>
    public static string? AddProblem(IReadOnlyList<VideoLoraRow> rows, VideoLoraItem item, VideoModelKind model) =>
        Files(rows, model) + item.ToRequest(1, model).Count > VideoLoras.MaxFiles ? Full : null;

    /// <summary>Said when one more LoRA would pass the most a clip takes.</summary>
    public static readonly string Full = $"A clip takes at most {VideoLoras.MaxFiles} LoRA files, and a pair is two. Take one out to use another.";

    /// <summary>The uses with this LoRA after the others, at the strength given (held to what a clip takes). One already in use stays where it is.</summary>
    public static IReadOnlyList<VideoLoraUse> Add(IReadOnlyList<VideoLoraUse> uses, VideoLoraItem item, double strength) =>
        uses.Any(u => Same(u.Path, ImageModelCatalog.Normalise(item.Path))) ? uses : [.. uses, new VideoLoraUse(ImageModelCatalog.Normalise(item.Path), Held(strength))];

    public static IReadOnlyList<VideoLoraUse> Remove(IReadOnlyList<VideoLoraUse> uses, string path) =>
        [.. uses.Where(u => !Same(u.Path, ImageModelCatalog.Normalise(path)))];

    /// <summary>
    /// The uses without the LoRA this row stands for: every use of either of its files, so two uses that have become
    /// one LoRA (two single files paired since) go with one press of its ×.
    /// </summary>
    public static IReadOnlyList<VideoLoraUse> Remove(IReadOnlyList<VideoLoraUse> uses, VideoLoraRow row, IReadOnlyList<VideoLoraItem> items) =>
        row.Item is not { } item ? Remove(uses, row.Use.Path) : [.. uses.Where(u => ItemOf(items, u.Path) != item)];

    public static IReadOnlyList<VideoLoraUse> WithStrength(IReadOnlyList<VideoLoraUse> uses, string path, double strength) =>
        [.. uses.Select(u => Same(u.Path, ImageModelCatalog.Normalise(path)) ? u with { Strength = Held(strength) } : u)];

    /// <summary>A strength as the box holds it: above nothing and at most <see cref="VideoLoras.MaxStrength"/>; anything that is no number is 1.</summary>
    public static double Held(double strength) =>
        double.IsNaN(strength) ? 1 : Math.Round(Math.Clamp(strength, LeastStrength, VideoLoras.MaxStrength), 2);

    /// <summary>
    /// A clip's own LoRA list as uses (Make one like this, Continue the clip): each file's LoRA as the files are
    /// matched now, once, in the list's order. A file that is not in the folder stays as a use of its own, so its row
    /// says it was not found.
    /// </summary>
    public static IReadOnlyList<VideoLoraUse> FromRequest(IReadOnlyList<VideoLora>? loras, IReadOnlyList<VideoLoraItem> items)
    {
        var uses = new List<VideoLoraUse>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = loras ?? [];
        for (var i = 0; i < list.Count; i++)
        {
            var lora = list[i];
            var item = ItemOf(items, lora.Path);
            // A pair whose two files are both gone was sent as its high file then its low file, at one strength: it is
            // one LoRA the owner chose, so one use (by its high file, as a pair is known), not two "not found" rows.
            if (item is null && lora.Role == VideoLoraRole.High && i + 1 < list.Count && list[i + 1] is { Role: VideoLoraRole.Low } low
                && ItemOf(items, low.Path) is null && Math.Abs(low.Strength - lora.Strength) < 1e-9)
                i++;
            var path = ImageModelCatalog.Normalise(item?.Path ?? lora.Path);
            if (seen.Add(path)) uses.Add(new VideoLoraUse(path, Held(lora.Strength)));
        }
        return uses;
    }

    /// <summary>
    /// True when two LoRA lists make the same clip: the same files, strengths and experts in the same order. Asked
    /// before a note promises "the same clip" after a put-back (a LoRA may be gone, or matched another way since).
    /// </summary>
    public static bool Same(IReadOnlyList<VideoLora>? a, IReadOnlyList<VideoLora>? b, VideoModelKind model) =>
        VideoLoras.Entries(a, model).SequenceEqual(VideoLoras.Entries(b, model), EntryComparer.Instance);

    private sealed class EntryComparer : IEqualityComparer<(string Path, double Multiplier, bool HighNoise)>
    {
        public static readonly EntryComparer Instance = new();

        public bool Equals((string Path, double Multiplier, bool HighNoise) x, (string Path, double Multiplier, bool HighNoise) y) =>
            string.Equals(x.Path, y.Path, StringComparison.OrdinalIgnoreCase) && Math.Abs(x.Multiplier - y.Multiplier) < 1e-9 && x.HighNoise == y.HighNoise;

        public int GetHashCode((string Path, double Multiplier, bool HighNoise) e) => StringComparer.OrdinalIgnoreCase.GetHashCode(e.Path);
    }
}

/// <summary>
/// What the Video page's LoRA finder lists (M37 step 4): the LoRAs that fit the model, found and ordered by the one
/// finder rule (<see cref="LoraFinder.Offer"/>), as every place that picks a LoRA.
/// </summary>
public static class VideoLoraFinder
{
    /// <summary>The LoRAs of the folder that the model takes (<see cref="VideoLoraKinds.Fits"/>).</summary>
    public static IReadOnlyList<VideoLoraItem> Fitting(IReadOnlyList<VideoLoraItem> items, VideoModelKind model) =>
        [.. items.Where(i => VideoLoraKinds.Fits(i.Kind, model))];

    /// <summary>
    /// A LoRA as the finder knows it: found by its file's name, the owner's name and group and the trigger words the
    /// owner typed. A pair without a name of the owner's goes by the name its two files share.
    /// </summary>
    public static LoraEntry Entry(VideoLoraItem item, VideoLoraCatalog catalog)
    {
        var note = catalog.NoteFor(item);
        var words = (note.Words ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new LoraEntry(ImageModelCatalog.Normalise(item.Path), note.Name ?? (item.IsPair ? VideoLoraPairs.SharedName(item.Path) : null),
            catalog.GroupOf(item), note.Starred, note.UsedAt, words);
    }

    /// <summary>The finder's list: the LoRAs not in use, and how many of those in use the typed words would also have found.</summary>
    /// <param name="inUse">The paths of the LoRAs shown above the finder (<see cref="VideoLoraItem.Path"/>).</param>
    public static LoraOffer Offered(IReadOnlyList<VideoLoraItem> fitting, VideoLoraCatalog catalog, IReadOnlyCollection<string> inUse, string? typed) =>
        LoraFinder.Offer([.. fitting.Select(i => Entry(i, catalog))], inUse, typed);
}

/// <summary>What a clip's LoRAs are called in its facts (M37 step 4), by the owner's own names.</summary>
public static class VideoLoraNames
{
    /// <summary>
    /// The LoRAs of a clip's own list, each once and in its order: a pair (a file for each expert at one strength,
    /// whose names differ only by high and low, or which the owner named as halves of one another) as one name. A name
    /// is the owner's, else the file's (a pair's: the name its two files share). Works for a file that is gone: the
    /// names are kept beside the files, not in them.
    /// </summary>
    public static IReadOnlyList<(string Name, double Strength)> Of(IReadOnlyList<VideoLora>? loras, VideoLoraCatalog? catalog)
    {
        var list = (loras ?? []).ToList();
        var names = new List<(string, double)>();
        var done = new HashSet<int>();
        for (var i = 0; i < list.Count; i++)
        {
            if (!done.Add(i)) continue;
            var lora = list[i];
            var own = catalog?.NoteFor(lora.Path).Name;
            var partner = -1;
            for (var k = i + 1; k < list.Count && partner < 0 && lora.Role != VideoLoraRole.Both; k++)
                if (!done.Contains(k) && IsOtherHalf(lora, list[k], catalog)) partner = k;
            if (partner > i)
            {
                done.Add(partner);
                var high = lora.Role == VideoLoraRole.High ? lora : list[partner];
                names.Add((own ?? catalog?.NoteFor(list[partner].Path).Name ?? VideoLoraPairs.SharedName(high.Path), lora.Strength));
            }
            else
            {
                names.Add((own ?? LoraNotes.FileName(lora.Path), lora.Strength));
            }
        }
        return names;
    }

    private static bool IsOtherHalf(VideoLora a, VideoLora b, VideoLoraCatalog? catalog)
    {
        if (b.Role == VideoLoraRole.Both || b.Role == a.Role || Math.Abs(a.Strength - b.Strength) > 1e-9) return false;
        var (pa, pb) = (ImageModelCatalog.Normalise(a.Path), ImageModelCatalog.Normalise(b.Path));
        if (string.Equals(catalog?.NoteFor(pa).Partner, pb, StringComparison.OrdinalIgnoreCase)) return true;
        return VideoLoraPairs.Key(pa) is { } key && string.Equals(key, VideoLoraPairs.Key(pb), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Kestrel", "Kestrel at 0.8": a LoRA in a line of facts, its strength said when it is not 1.</summary>
    public static string Fact((string Name, double Strength) lora) =>
        Math.Abs(lora.Strength - 1) < 0.0005 ? lora.Name : $"{lora.Name} at {lora.Strength.ToString("0.##", CultureInfo.InvariantCulture)}";

    /// <summary>"LoRA Kestrel", "LoRAs Kestrel at 0.8 and Saltmere": the LoRAs of a clip in its facts, or null for none.</summary>
    public static string? Facts(IReadOnlyList<VideoLora>? loras, VideoLoraCatalog? catalog)
    {
        var names = Of(loras, catalog);
        return names.Count == 0 ? null : (names.Count == 1 ? "LoRA " : "LoRAs ") + VideoDownloads.Join(names.Select(Fact));
    }

    /// <summary>"1 LoRA", "2 LoRAs": how many LoRAs a list holds, a pair as one; null for none.</summary>
    public static string? Count(IReadOnlyList<VideoLora>? loras, VideoLoraCatalog? catalog = null) => Of(loras, catalog).Count switch
    {
        0 => null,
        1 => "1 LoRA",
        var n => $"{n.ToString(CultureInfo.InvariantCulture)} LoRAs",
    };
}

/// <summary>
/// The one place the Video page's clip is put together from what it shows (M37 step 4): Draw, Add to queue and a
/// queue's own clips all ask here, so the three can never differ.
/// </summary>
public static class VideoRequests
{
    /// <summary>
    /// The request for the model chosen: a kind's own clip (one level: the sentence, the shape, the seed, the first
    /// frame and the LoRAs are the owner's), or the 5B's as ever, with the LoRAs when there are any.
    /// </summary>
    /// <param name="quality">The 5B's quality; a kind has none.</param>
    /// <param name="faster">The 5B's choice "Faster"; it does nothing for a kind and is not passed on to one.</param>
    /// <param name="checkpoint">A checkpoint kind's checkpoint (M38 step 5: LTX-2.3), by its path inside the checkpoints folder; ignored for any other model.</param>
    /// <param name="seconds">
    /// How long the video is (M41), one of the model's <see cref="VideoLengths"/> (else its nearest shorter). For a
    /// length made in pieces this is the <b>first</b> piece's request, and <see cref="VideoLength.Pieces"/> says how many
    /// there are: <see cref="VideoSession.MakeAsync"/> makes the rest and joins them.
    /// </param>
    /// <param name="sound">With sound (M40), for a model that makes any; ignored for the others.</param>
    /// <param name="lead">
    /// The last second of the clip this one goes on from (M40 step 3: Continue the clip, a clip put back), used only with
    /// <paramref name="sound"/>. The clip is then made in one go, at most <see cref="VideoLengths.MostWithLead"/>
    /// seconds: a longer length is held to that. <paramref name="startFrame"/> stays (it is that second's last frame, shown
    /// and kept) and the engine is not sent it. Off, or for a model without sound, the clip goes on from the frame alone.
    /// </param>
    public static VideoRequest For(VideoModelKind model, string sentence, VideoQuality quality, PictureShape shape, long seed = -1,
        byte[]? startFrame = null, bool faster = false, IReadOnlyList<VideoLora>? loras = null, string? checkpoint = null, int seconds = VideoLengths.Default, bool sound = false,
        VideoLead? lead = null)
    {
        var length = VideoLengths.Of(model, seconds);
        if (VideoKinds.Of(model) is { } kind)
        {
            if (sound && kind.HasSound && lead is not null) length = VideoLengths.OfWithLead(model, seconds, lead.PartFrames);
            var asked = kind.Request(sentence, shape, seed, startFrame, loras, checkpoint) with { Frames = length.Frames };
            if (!sound || !kind.HasSound) return asked;
            return lead is not null ? asked with { Sound = true, Lead = lead }
                : asked with { Sound = true, Piece = length.InPieces ? new VideoPiece(1, length.Pieces) : null };
        }
        var frames = length.Frames;
        var request = VideoRequest.For(sentence, quality, shape, seed, startFrame, faster) with { Frames = frames };
        return loras is { Count: > 0 } ? request with { Loras = [.. loras] } : request;
    }

    /// <summary>The size a clip of this model, quality and shape has.</summary>
    public static (int Width, int Height) SizeOf(VideoModelKind model, VideoQuality quality, PictureShape shape) =>
        VideoKinds.Of(model) is null ? VideoRequest.SizeOf(quality, shape) : VideoKind.SizeOf(shape);
}

/// <summary>
/// A LoRA's trigger words in the sentence (M37 step 4): a chip under a LoRA in use puts its word at the end of the
/// sentence and takes it out again. A sentence is not a list of tags, so the word is added after a space, not a comma.
/// </summary>
public static class VideoSentence
{
    /// <summary>True when the sentence holds the word (any case), as whole words.</summary>
    public static bool Has(string? sentence, string word) => Find(sentence ?? "", word) >= 0;

    /// <summary>The sentence with the word at its end.</summary>
    public static string Add(string? sentence, string word)
    {
        word = (word ?? "").Trim();
        var text = sentence ?? "";
        if (word.Length == 0 || Has(text, word)) return text;
        var end = text.TrimEnd();
        return end.Length == 0 ? word : end + " " + word;
    }

    /// <summary>The sentence without the word, wherever it stands, and without the space or comma that held it apart.</summary>
    public static string Remove(string? sentence, string word)
    {
        word = (word ?? "").Trim();
        var text = sentence ?? "";
        if (word.Length == 0) return text;
        for (var at = Find(text, word); at >= 0; at = Find(text, word))
        {
            var (start, end) = (at, at + word.Length);
            // A comma right after it goes with it, then one run of spaces: before it when there is one, else after.
            if (end < text.Length && text[end] == ',') end++;
            if (start > 0 && text[start - 1] == ' ') while (start > 0 && text[start - 1] == ' ') start--;
            else while (end < text.Length && text[end] == ' ') end++;
            text = text[..start] + text[end..];
        }
        return text;
    }

    public static string Toggle(string? sentence, string word) => Has(sentence, word) ? Remove(sentence, word) : Add(sentence, word);

    /// <summary>What a trigger chip says when the pointer rests on it.</summary>
    public static string ChipTitle(string word, bool inSentence) =>
        inSentence ? $"“{word}” is in the sentence. Press to take it out." : $"Put “{word}” at the end of the sentence";

    private static int Find(string text, string word)
    {
        word = word.Trim();
        if (word.Length == 0) return -1;
        for (var from = 0; from <= text.Length - word.Length;)
        {
            var at = text.IndexOf(word, from, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return -1;
            var before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
            var after = at + word.Length >= text.Length || !char.IsLetterOrDigit(text[at + word.Length]);
            if (before && after) return at;
            from = at + 1;
        }
        return -1;
    }
}
