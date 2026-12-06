using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace DogAI.Core.Images;

/// <summary>
/// What DOG.ai keeps about a LoRA beside its settings card (M25): the owner's own name for it, a star, a group, and
/// when Images › Make last drew with it. Kept in the <c>image-models</c> document (<see cref="ImageModelDocument.LoraNotes"/>),
/// never inside <see cref="LoraSettings"/>: a saved card means "the owner changed its words" (<see cref="ImageModelCatalog.IsLoraChanged"/>),
/// and starring or naming a LoRA must not stop its file's words being sent cleaned. None of it is ever in a prompt, a
/// request or the log.
/// </summary>
/// <param name="Name">The owner's own name (one line, at most <see cref="LoraNotes.MaxName"/>), or null for the file name.</param>
/// <param name="Group">The owner's group label, or null: then a file in a subfolder is in that folder's group (<see cref="LoraNotes.FolderGroup"/>).</param>
/// <param name="DrawnAt">When Images › Make last drew with it ticked (UTC), or null.</param>
public sealed record LoraNote(string? Name = null, bool Starred = false, string? Group = null, DateTime? DrawnAt = null)
{
    public static LoraNote None { get; } = new();

    /// <summary>Nothing set: such a note is not kept.</summary>
    [JsonIgnore]
    public bool IsEmpty => Name is null && !Starred && Group is null && DrawnAt is null;
}

/// <summary>The rules for a LoRA's own name and group (M25 defaults 1 and 6).</summary>
public static class LoraNotes
{
    public const int MaxName = 60;
    public const int MaxGroup = 40;

    /// <summary>The groups offered before the owner has made any.</summary>
    public static IReadOnlyList<string> Suggested { get; } = ["Style", "Character", "Detail"];

    /// <summary>
    /// A name or group as it is kept: control characters and line breaks become spaces, runs of spaces one, trimmed.
    /// Null when nothing is left (an empty name goes back to the file name).
    /// </summary>
    public static string? Clean(string? text)
    {
        if (text is null) return null;
        var b = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var space = char.IsWhiteSpace(c) || char.IsControl(c) || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
            if (space) { if (b.Length > 0 && b[^1] != ' ') b.Append(' '); }
            else b.Append(c);
        }
        var cleaned = b.ToString().Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>What is wrong with a name the owner typed, or null.</summary>
    public static string? NameProblem(string? name) =>
        Clean(name) is { Length: > MaxName } ? $"A LoRA's name can be at most {MaxName} characters." : null;

    /// <summary>What is wrong with a group the owner typed, or null.</summary>
    public static string? GroupProblem(string? group) =>
        Clean(group) is { Length: > MaxGroup } ? $"A group's name can be at most {MaxGroup} characters." : null;

    /// <summary>
    /// The group of a file that sits in a subfolder of the loras folder: the name of the folder it is in
    /// ("style/ink/a.safetensors" → "ink"). Null for a file at the top. Nothing is ever moved (default 1).
    /// </summary>
    public static string? FolderGroup(string lora)
    {
        var path = ImageModelCatalog.Normalise(lora);
        var cut = path.LastIndexOf('/');
        if (cut <= 0) return null;
        var folder = path[..cut];
        return Clean(folder[(folder.LastIndexOf('/') + 1)..]);
    }

    /// <summary>
    /// The small line under a LoRA's name: under the owner's own name, the file's name (with its folder, when it sits in
    /// one); under a file name, "in &lt;folder&gt;" for a file in a subfolder, so two files of one name are told apart;
    /// nothing for a file at the top of the loras folder shown by its file name.
    /// </summary>
    public static string? Under(string lora, bool hasOwnName)
    {
        var path = ImageModelCatalog.Normalise(lora);
        var cut = path.LastIndexOf('/');
        var folder = cut > 0 ? path[..cut] : null;
        if (hasOwnName) return folder is null ? FileName(path) : $"{folder}/{FileName(path)}";
        return folder is null ? null : $"in {folder}";
    }

    /// <summary>
    /// A name cut where a line may break (item 3: names are never cut, they wrap): after every "_", "-" and "." that
    /// has something behind it, and after a space. Joined, the pieces are the name exactly ("Retro_Anime-v2" →
    /// "Retro_", "Anime-", "v2"). A piece with none of them still breaks anywhere when it must (the style sheet's part).
    /// </summary>
    public static IReadOnlyList<string> Breaks(string? name)
    {
        var pieces = new List<string>();
        name ??= "";
        var from = 0;
        for (var i = 0; i < name.Length - 1; i++)
        {
            if (name[i] is not ('_' or '-' or '.' or ' ')) continue;
            pieces.Add(name[from..(i + 1)]);
            from = i + 1;
        }
        if (from < name.Length) pieces.Add(name[from..]);
        return pieces;
    }

    /// <summary>
    /// The groups a LoRA's Settings offers to pick from (M25 default 1: "pick one or type a new one"): the owner's own
    /// labels, the folders LoRAs sit in, and the suggested three, each once (first spelling kept), by name.
    /// </summary>
    public static IReadOnlyList<string> GroupsOffered(IEnumerable<string> own, IEnumerable<string?> folders) =>
        own.Concat(folders.OfType<string>()).Concat(Suggested).Select(Clean).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.InvariantCultureIgnoreCase).ToList();

    /// <summary>
    /// Whether a LoRA's card was edited in its Settings: its trigger words (spaces at the ends aside) or its strength.
    /// Only then is the card saved, which makes it "your settings" (<see cref="ImageModelCatalog.IsLoraChanged"/>): a
    /// name, a group or a star given in the same Settings never does.
    /// </summary>
    public static bool CardEdited(string shownWords, double shownStrength, string? words, double strength) =>
        !string.Equals(shownWords.Trim(), (words ?? "").Trim(), StringComparison.Ordinal) || Math.Abs(shownStrength - strength) > 1e-9;

    /// <summary>The file's name without its folder and without ".safetensors" ("style/Retro_Anime.safetensors" → "Retro_Anime").</summary>
    public static string FileName(string lora)
    {
        var path = ImageModelCatalog.Normalise(lora);
        var name = path[(path.LastIndexOf('/') + 1)..];
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }
}

/// <summary>A LoRA file as a place hands it to a finder: its path inside the loras folder, and what its header says (null when unread).</summary>
public sealed record LoraFile(string Path, LoraFacts? Facts);

/// <summary>One LoRA as a finder lists it.</summary>
/// <param name="Path">Its path inside the loras folder: how it is known everywhere.</param>
/// <param name="OwnName">The owner's name for it, or null.</param>
/// <param name="Group">The owner's group, else its folder's (<see cref="LoraNotes.FolderGroup"/>), else null.</param>
/// <param name="Words">Its trigger words as shown (the card's, else the file's cleaned by <see cref="LoraChips"/>): searched too.</param>
/// <param name="MadeFor">
/// What the LoRA was made for, as its row says it ("Anima", "Pony", "SDXL"): set only by Models' list of LoRAs (M35 step
/// 3), which is then found by it too. The pickers leave it null: they list one kind of LoRA already.
/// </param>
public sealed record LoraEntry(string Path, string? OwnName, string? Group, bool Starred, DateTime? DrawnAt, IReadOnlyList<string> Words, string? MadeFor = null)
{
    /// <summary>The file's name without folder and extension.</summary>
    public string FileName => LoraNotes.FileName(Path);

    /// <summary>What it is called on screen: the owner's name, else the file name.</summary>
    public string Shown => OwnName ?? FileName;
}

/// <summary>Which part of a finder's list a section is.</summary>
public enum LoraSectionKind { Found, Favourites, Lately, Group, All }

/// <summary>A heading and the LoRAs under it. For <see cref="LoraSectionKind.All"/> the list is whole: show <see cref="LoraFinder.AllFirst"/> until "Show all".</summary>
public sealed record LoraSection(LoraSectionKind Kind, string Title, IReadOnlyList<LoraEntry> Items);

/// <summary>What a finder shows: its sections in order, and how many LoRAs there are in all.</summary>
public sealed record LoraListing(IReadOnlyList<LoraSection> Sections, int Total, bool Typed)
{
    /// <summary>The first LoRA listed: what Enter ticks when something is typed (default 8).</summary>
    public LoraEntry? First => Sections.SelectMany(s => s.Items).FirstOrDefault();

    /// <summary>How many were found when something is typed.</summary>
    public int Found => Typed ? Sections.Sum(s => s.Items.Count) : Total;
}

/// <summary>How Models' list of LoRAs is sorted (M25 item 4).</summary>
public enum LoraSort { Name, Newest, Size }

/// <summary>One row of Models' list of LoRAs: the LoRA as a finder knows it, and its file's size and date (UTC).</summary>
public sealed record LoraShelfRow(LoraEntry Entry, long Bytes, DateTime Written);

/// <summary>What a finder offers beside the LoRAs in use: the list of the others, and how many in use the typed words also found.</summary>
public sealed record LoraOffer(LoraListing Listing, int InUseFound);

/// <summary>
/// The trigger words of each LoRA as they are shown (<see cref="LoraChips"/>), worked out once per LoRA and again only
/// when its card or the tag list in use changes: a page that lists LoRAs renders on every key, and cleaning a file's
/// words looks each one up in the tag list. One per page or component; memory only.
/// </summary>
public sealed class LoraShelf
{
    private readonly Dictionary<string, (string Words, bool Saved, TagList Tags, (IReadOnlyList<string> Chips, int Hidden) Chips)> _held = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A LoRA's trigger words as chips, and how many words from its file are not shown: the words on its card
    /// (Models › On this PC › Pictures › LoRAs), else the ones found in the file, cleaned first (they come from the file's maker).
    /// </summary>
    public (IReadOnlyList<string> Chips, int Hidden) Chips(ImageModelCatalog catalog, string lora, LoraFacts? facts, TagList? tags = null)
    {
        var path = ImageModelCatalog.Normalise(lora);
        var words = catalog.LoraFor(path, facts).TriggerWords;
        var saved = catalog.IsLoraChanged(path);
        tags ??= TagList.Current;
        if (_held.TryGetValue(path, out var held) && held.Words == words && held.Saved == saved && ReferenceEquals(held.Tags, tags)) return held.Chips;
        var chips = LoraChips.ForLora(words, saved, facts?.Triggers, tags);
        _held[path] = (words, saved, tags, chips);
        return chips;
    }

    /// <summary>A LoRA as a finder lists it, found by the words its chips show.</summary>
    public LoraEntry Entry(ImageModelCatalog catalog, string lora, LoraFacts? facts, TagList? tags = null) =>
        catalog.EntryFor(lora, Chips(catalog, lora, facts, tags).Chips);
}

/// <summary>
/// The LoRA finder's rule and order (M25, items 2, 5, 6, 9 and default 4), one piece used by every place that lists
/// LoRAs. A LoRA is found by its file name, the owner's name for it, its group and its trigger words; every typed word
/// must start a word of one of them (any case). "_", "-", ".", a space, a change from small to capital letters, from a
/// capital run to a capitalised word ("ILXLStyle": "ILXL", "Style") and from a letter to a number start a new word, so
/// "RetroAnime90s" is found by "retro", "anime", "90" and "retroanime" (a typed word may run on across such a change).
/// A number followed by letters stays one word ("90s").
/// </summary>
public static class LoraFinder
{
    /// <summary>At most this many "Used lately" when nothing is typed.</summary>
    public const int LatelyMax = 8;

    /// <summary>"All" shows this many until "Show all".</summary>
    public const int AllFirst = 10;

    public const string FavouritesTitle = "Favorites";
    public const string LatelyTitle = "Recently used";
    public const string AllTitle = "All";
    public const string FoundTitle = "Found";

    /// <summary>"Show all 89".</summary>
    public static string ShowAll(int total) => $"Show all {total.ToString("N0", CultureInfo.InvariantCulture)}";

    /// <summary>"12 of 89".</summary>
    public static string FoundOf(int found, int total) =>
        $"{found.ToString("N0", CultureInfo.InvariantCulture)} of {total.ToString("N0", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// The places in a text where a word starts, each as the rest of its run of letters and digits, in lower case:
    /// "RetroAnime90s" → "retroanime90s", "anime90s", "90s".
    /// </summary>
    public static IReadOnlyList<string> Starts(string? text)
    {
        var starts = new List<string>();
        text ??= "";
        var i = 0;
        while (i < text.Length)
        {
            if (!char.IsLetterOrDigit(text[i])) { i++; continue; }
            var end = i;
            while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;
            var run = text[i..end];
            for (var k = 0; k < run.Length; k++)
                if (k == 0 || StartsWord(run, k)) starts.Add(run[k..].ToLowerInvariant());
            i = end;
        }
        return starts;
    }

    private static bool StartsWord(string run, int k)
    {
        char p = run[k - 1], c = run[k];
        if (char.IsLower(p) && char.IsUpper(c)) return true;
        if (char.IsLetter(p) && char.IsDigit(c)) return true;
        // "ILXLStyle": the capital that begins a capitalised word after a run of capitals.
        return char.IsUpper(p) && char.IsUpper(c) && k + 1 < run.Length && char.IsLower(run[k + 1]);
    }

    /// <summary>The typed words, in lower case: runs of letters and digits.</summary>
    public static IReadOnlyList<string> Typed(string? typed)
    {
        var words = new List<string>();
        var lower = (typed ?? "").ToLowerInvariant();
        var start = -1;
        for (var i = 0; i <= lower.Length; i++)
        {
            var inWord = i < lower.Length && char.IsLetterOrDigit(lower[i]);
            if (inWord && start < 0) start = i;
            if (inWord || start < 0) continue;
            words.Add(lower[start..i]);
            start = -1;
        }
        return words;
    }

    /// <summary>True when every typed word starts a word of the LoRA's names, group or trigger words. Nothing typed matches all.</summary>
    public static bool Matches(LoraEntry lora, string? typed) => Matches(lora, Typed(typed));

    private static bool Matches(LoraEntry lora, IReadOnlyList<string> words)
    {
        if (words.Count == 0) return true;
        var all = Starts(string.Join(' ', [lora.FileName, lora.OwnName, lora.Group, lora.MadeFor, .. lora.Words]));
        return words.All(w => all.Any(s => s.StartsWith(w, StringComparison.Ordinal)));
    }

    /// <summary>True when every typed word starts a word of the file name or the owner's name.</summary>
    private static bool ByName(LoraEntry lora, IReadOnlyList<string> words)
    {
        var names = Starts($"{lora.FileName} {lora.OwnName}");
        return words.All(w => names.Any(s => s.StartsWith(w, StringComparison.Ordinal)));
    }

    /// <summary>
    /// What a finder lists. With something typed: one section of every match, starred ones first, then those found
    /// by a name before those found only by group or trigger words, then by the name shown. With nothing typed
    /// (default 4): favourites, then at most <see cref="LatelyMax"/> used lately (newest first, favourites not repeated),
    /// then each group with its LoRAs, then all of them by name.
    /// </summary>
    public static LoraListing List(IReadOnlyList<LoraEntry> loras, string? typed)
    {
        var words = Typed(typed);
        if (words.Count > 0)
        {
            var found = loras.Where(l => Matches(l, words))
                .OrderBy(l => l.Starred ? 0 : 1)
                .ThenBy(l => ByName(l, words) ? 0 : 1)
                .ThenBy(l => l, ByShown)
                .ToList();
            return new LoraListing([new LoraSection(LoraSectionKind.Found, FoundTitle, found)], loras.Count, true);
        }

        var sections = new List<LoraSection>();
        var favourites = loras.Where(l => l.Starred).Order(ByShown).ToList();
        if (favourites.Count > 0) sections.Add(new LoraSection(LoraSectionKind.Favourites, FavouritesTitle, favourites));
        var lately = loras.Where(l => !l.Starred && l.DrawnAt is not null)
            .OrderByDescending(l => l.DrawnAt).ThenBy(l => l, ByShown).Take(LatelyMax).ToList();
        if (lately.Count > 0) sections.Add(new LoraSection(LoraSectionKind.Lately, LatelyTitle, lately));
        foreach (var group in loras.Where(l => l.Group is not null)
                     .GroupBy(l => l.Group!, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => g.Key, StringComparer.InvariantCultureIgnoreCase))
        {
            var members = group.Order(ByShown).ToList();
            sections.Add(new LoraSection(LoraSectionKind.Group, members[0].Group!, members));
        }
        if (loras.Count > 0) sections.Add(new LoraSection(LoraSectionKind.All, AllTitle, loras.Order(ByShown).ToList()));
        return new LoraListing(sections, loras.Count, false);
    }

    /// <summary>
    /// What a finder offers in a place that shows the LoRAs in use above it (M25 item 1): <see cref="List"/> of the ones
    /// not in use, so nothing is listed twice, and how many of the ones in use the typed words would have found, so a
    /// LoRA that is not in the list is not taken for missing. The rule and the order are <see cref="List"/>'s.
    /// </summary>
    public static LoraOffer Offer(IReadOnlyList<LoraEntry> loras, IReadOnlyCollection<string> inUse, string? typed)
    {
        var used = inUse.Select(ImageModelCatalog.Normalise).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rest = used.Count == 0 ? loras : loras.Where(l => !used.Contains(l.Path)).ToList();
        var listing = List(rest, typed);
        return new LoraOffer(listing, listing.Typed ? loras.Count(l => used.Contains(l.Path) && Matches(l, typed)) : 0);
    }

    /// <summary>
    /// Models › On this PC › Pictures › LoRAs (M25 item 4): the LoRAs the find box finds (<see cref="Matches"/>, the
    /// finder's own rule): favourites first, as in every finder, then in the order the owner chose there, whether or
    /// not something is typed.
    /// </summary>
    public static IReadOnlyList<LoraShelfRow> Shelf(IEnumerable<LoraShelfRow> rows, string? typed, LoraSort sort)
    {
        var words = Typed(typed);
        var found = rows.Where(r => Matches(r.Entry, words)).OrderBy(r => r.Entry.Starred ? 0 : 1);
        var byName = Comparer<LoraShelfRow>.Create((a, b) => ByShown.Compare(a.Entry, b.Entry));
        return (sort switch
        {
            LoraSort.Newest => found.ThenByDescending(r => r.Written).ThenBy(r => r, byName),
            LoraSort.Size => found.ThenByDescending(r => r.Bytes).ThenBy(r => r, byName),
            _ => found.ThenBy(r => r, byName),
        }).ToList();
    }

    /// <summary>The count over the shelf: "89 LoRAs", "1 LoRA", and "12 of 89" while something is typed.</summary>
    public static string ShelfCount(int shown, int total, bool typed) =>
        typed ? FoundOf(shown, total) : total == 1 ? "1 LoRA" : $"{total.ToString("N0", CultureInfo.InvariantCulture)} LoRAs";

    /// <summary>The sorts the shelf offers, with their words.</summary>
    public static IReadOnlyList<(LoraSort Sort, string Title)> Sorts { get; } =
        [(LoraSort.Name, "By name"), (LoraSort.Newest, "Newest file first"), (LoraSort.Size, "Largest first")];

    /// <summary>The find box's own words.</summary>
    public const string Placeholder = "Find a LoRA…";

    /// <summary>What the find box is for, for a screen reader and as its tooltip.</summary>
    public const string About = "Find a LoRA by its name, its group or its trigger words. Enter takes the first one found. Escape empties the box.";

    /// <summary>
    /// The line under the find box while something is typed: "3 of 86 · Enter takes the first", "None of 86 has a word
    /// that starts with that.", and "1 more is in use above" when the words would also have found a LoRA already in use.
    /// </summary>
    public static string FoundLine(LoraOffer offer)
    {
        var listing = offer.Listing;
        var none = listing.Found == 0;
        var line = !none ? $"{FoundOf(listing.Found, listing.Total)} · Enter takes the first"
            : listing.Total == 0 ? "Every LoRA is in use."
            : $"None of {listing.Total.ToString("N0", CultureInfo.InvariantCulture)} has a word that starts with that.";
        return offer.InUseFound switch
        {
            0 => line,
            1 => none ? line + " One that does is in use above." : line + " · 1 more is in use above",
            var n => none ? line + $" {n} that do are in use above." : line + $" · {n} more are in use above",
        };
    }

    /// <summary>By the name shown (any case, as people sort: "a_b" before "an"), then by path, so two LoRAs of the same name keep one order.</summary>
    public static IComparer<LoraEntry> ByShown { get; } = Comparer<LoraEntry>.Create((a, b) =>
    {
        var byName = string.Compare(a.Shown, b.Shown, StringComparison.InvariantCultureIgnoreCase);
        return byName != 0 ? byName : string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
    });
}

/// <summary>The mark "made for another model family" and its words (M25 item 8). A mark only: nothing is hidden or refused.</summary>
/// <param name="Short">The mark itself: "Made for Pony".</param>
/// <param name="About">What it means, in a sentence or two.</param>
public sealed record LoraFamilyMark(string Short, string About)
{
    /// <summary>
    /// The mark for a LoRA drawn with a checkpoint of <paramref name="checkpoint"/>'s family, or null. Only when the LoRA's
    /// file says what it was made for (<see cref="LoraFacts.MadeFor"/>) and both families are known and differ. Illustrious
    /// and NoobAI count as one line (NoobAI is built on Illustrious, and LoRAs of one are commonly used with the other);
    /// plain SDXL on either side is "not known", never marked.
    /// </summary>
    public static LoraFamilyMark? For(LoraFacts? lora, ImageFamily? checkpoint)
    {
        if (lora?.MadeFor is not { } made || checkpoint is not { } used) return null;
        // Anima is no line of SDXL's: a LoRA of the other kind is never drawn with at all (LoraKinds.Fits), so no mark invites trying it.
        if (made == ImageFamily.Anima || used == ImageFamily.Anima) return null;
        if (Line(made) is not { } a || Line(used) is not { } b || a == b) return null;
        return new LoraFamilyMark(
            $"Made for {FamilyNames.Title(made)}",
            $"Its file says it was made for {FamilyNames.Title(made)} checkpoints, and the checkpoint in use is {FamilyNames.Title(used)}. " +
            "It may change the picture less than it should, or spoil it. Nothing stops you trying it.");
    }

    private static int? Line(ImageFamily family) => family switch
    {
        ImageFamily.Illustrious or ImageFamily.NoobAI => 1,
        ImageFamily.Pony => 2,
        _ => null,
    };
}
