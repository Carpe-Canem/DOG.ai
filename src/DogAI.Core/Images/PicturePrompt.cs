using System.Text.RegularExpressions;

namespace DogAI.Core.Images;

/// <summary>A person who may be in a picture, with how they look.</summary>
/// <param name="Looks">From their card or persona; <see cref="Images.Looks.None"/> when they have none.</param>
/// <param name="Lora">The settings card of the LoRA their looks name, or null when they name none or the file is not installed.</param>
public sealed record PersonLooks(string Name, Looks Looks, LoraSettings? Lora = null);

/// <summary>Everything a picture needs besides the scene: the checkpoint's card, the people, LoRAs, shape, quality, seed, rating.</summary>
/// <param name="StyleLoras">The checkpoint's style LoRAs, which apply to every picture drawn with it.</param>
/// <param name="Rating">The rating from Settings → Pictures; null adds no rating words (see <see cref="ImagePrompt.Compose"/>).</param>
/// <param name="TypedPlace">The place and light as the owner typed them in the review ("Show me the prompt before drawing"):
/// when set, they replace the scene's and are used exactly as written, never checked or cut.</param>
public sealed record PictureOrder(
    CheckpointSettings Settings,
    IReadOnlyList<PersonLooks>? People = null,
    IReadOnlyList<(string Path, LoraSettings Settings)>? StyleLoras = null,
    PictureShape Shape = PictureShape.Tall,
    PictureQuality Quality = PictureQuality.Standard,
    long Seed = -1,
    PictureRating? Rating = null,
    PictureSize Size = PictureSize.Small,
    PicturePlace? TypedPlace = null,
    BubbleChoice Bubbles = BubbleChoice.Off);

/// <summary>A picture ready to draw.</summary>
/// <param name="Request">What goes to the picture engine.</param>
/// <param name="Subject">The part of the prompt that describes this picture, without quality words and LoRA triggers.</param>
/// <param name="Notes">What the tag check corrected and left out.</param>
/// <param name="Place">The place and light words that went into the prompt (unescaped); null when there are none.</param>
public sealed record PlannedPicture(ImageRequest Request, string Subject, TagNotes Notes, PicturePlace? Place = null);

/// <summary>
/// Builds the prompt from a planned scene. Code does this, not the chat model: the checkpoint's quality words, each
/// person's looks from their own card, the scene's slots in the order tag checkpoints expect, and the checkpoint's
/// negative prompt. Every tag the model wrote is checked against the bundled tag list first.
/// </summary>
public static partial class PicturePrompt
{
    /// <summary>Most tags kept per slot, for one or two people, and for three (the prompt must stay short).</summary>
    /// <remarks><c>Added</c> is what the planner may add to a person's own Looks (M27).</remarks>
    private static readonly (int Looks, int Added, int Clothing, int Expression, int Pose)
        Few = (8, PictureWriter.MaxAddedToLooks, 5, 2, 3), Many = (6, PictureWriter.MaxAddedToLooksOfThree, 3, 1, 2);
    private const int MaxPlace = PicturePlace.MaxPlace, MaxLight = PicturePlace.MaxLight;

    [GeneratedRegex(@"^1\s?(girl|boy|other)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountTag();

    /// <summary>True for "1girl", "1boy" and "1other": tags that say what a person is, which code counts and writes itself.</summary>
    public static bool IsCountTag(string tag) => CountTag().IsMatch(TagList.Normalise(tag));

    /// <param name="namedGroups">
    /// Only for an Anima card with two or more people (M35): each person's group starts with their name ("Mara is a
    /// girl: …") in place of "A girl: …". The form DOG.ai writes is the one without names; this is the form M35 step 2's
    /// check drew beside it.
    /// </param>
    public static PlannedPicture Assemble(PictureScene scene, PictureOrder order, TagList? tags = null, bool namedGroups = false)
    {
        var settings = order.Settings;
        var known = order.People ?? [];
        var people = scene.People.Take(PictureScene.MaxPeople)
            .Select(p => (Scene: p, Own: known.FirstOrDefault(k => k.Name.Trim().Equals(p.Name.Trim(), StringComparison.OrdinalIgnoreCase))))
            .ToList();

        var (subject, notes, place) = settings.Style == PromptStyle.Tags
            ? InTags(scene, people, tags ?? TagList.Current, order.TypedPlace, grouped: settings.Family == ImageFamily.Anima, namedGroups)
            : InSentences(scene, people, order.TypedPlace);

        // The checkpoint's style LoRAs, then each person's own; a LoRA named twice is used once, at the person's strength.
        var loras = new List<(string Path, LoraSettings Settings)>();
        foreach (var (path, card) in (order.StyleLoras ?? []).Concat(people
                     .Where(p => p.Own is { Lora: not null, Looks.Lora: not null })
                     .Select(p => (p.Own!.Looks.Lora!, p.Own.Lora! with { Strength = p.Own.Looks.LoraStrength ?? p.Own.Lora!.Strength }))))
        {
            loras.RemoveAll(l => ImageModelCatalog.Normalise(l.Path).Equals(ImageModelCatalog.Normalise(path), StringComparison.OrdinalIgnoreCase));
            loras.Add((path, card));
        }

        var request = ImagePrompt.Compose(settings, subject, loras, seed: order.Seed, rating: order.Rating).At(order.Quality, order.Shape, order.Size);
        // Leave room for bubbles (M34 step 4): the tag at the very end, where the trial drew it; off adds nothing.
        if (settings.Style == PromptStyle.Tags && order.Bubbles != BubbleChoice.Off)
            request = request with { Prompt = BubbleRoom.Set(request.Prompt, order.Bubbles) };
        return new PlannedPicture(request, subject, notes, place);
    }

    private static (string, TagNotes, PicturePlace?) InTags(PictureScene scene, List<(ScenePerson Scene, PersonLooks? Own)> people, TagList list,
        PicturePlace? typed, bool grouped = false, bool namedGroups = false)
    {
        var limit = people.Count >= 3 ? Many : Few;
        var kinds = new List<string>();
        // M35: an Anima checkpoint reads sentences as well as tags, and in one flat list it cannot tell whose tags are
        // whose (hair and ears wander between two people). So with two or more people each person's tags are a group of
        // their own. One person, and every other family, stay the flat list they were.
        var groups = grouped && people.Count >= 2;
        var everyone = new HashSet<string>(StringComparer.Ordinal);
        var notes = TagNotes.None;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int> { ["girl"] = 0, ["boy"] = 0, ["other"] = 0 };
        var perPerson = new List<List<string>>();

        IReadOnlyList<string> Kept(IEnumerable<string> written, int max)
        {
            var (kept, n) = list.Check(written, max, seen);
            foreach (var tag in kept) seen.Add(tag);
            notes = notes.Plus(n);
            return kept;
        }

        // A checked tag gets its brackets escaped; the owner's own looks are left exactly as typed.
        IReadOnlyList<string> Checked(IEnumerable<string> written, int max) => Kept(written, max).Select(TagList.ForPrompt).ToList();

        foreach (var (person, own) in people)
        {
            // In the flat list a tag stands once, whoever it belongs to. A group is one person's own: it holds every tag
            // of theirs, also one somebody else has ("short hair" on two people; seen while the check's jobs were written).
            if (groups) seen = new HashSet<string>(StringComparer.Ordinal);
            var mine = new List<string>();
            var kind = person.Kind;
            if (own is { Looks.Tags.Length: > 0 })
            {
                // The owner's own words: used as written, never checked or cut. A count tag among them says what the
                // person is, and is counted with everyone else's.
                foreach (var piece in own.Looks.Pieces())
                {
                    if (CountTag().Match(piece) is { Success: true } m) kind = m.Groups[1].Value.ToLowerInvariant();
                    else if (seen.Add(TagList.Normalise(piece))) mine.Add(piece);
                }
                // M27: after them, what the planner read in their card about their body that the Looks do not say: checked,
                // a few at most, never a tag the Looks hold, as written or as the tag check reads it ("blond hair" is
                // "blonde hair"). The Looks themselves stay as typed.
                foreach (var piece in own.Looks.Pieces())
                    foreach (var tag in list.Resolve(piece))
                        seen.Add(tag);
                var settled = ColouredParts(own.Looks.Pieces());
                mine.AddRange(Checked(person.Looks.Where(t => !IsCountTag(t) && !PictureWriter.IsPersonCount(t) && !Recolours(t, settled)), limit.Added));
            }
            else
            {
                mine.AddRange(Checked(person.Looks.Where(t => !IsCountTag(t)), limit.Looks));
            }
            kind = counts.ContainsKey(kind) ? kind : "other";
            counts[kind]++;
            kinds.Add(kind);
            mine.AddRange(Checked(person.Clothing, limit.Clothing));
            mine.AddRange(Checked(person.Expression, limit.Expression));
            mine.AddRange(Checked(person.Pose, limit.Pose));
            perPerson.Add(mine);
            everyone.UnionWith(seen);
        }
        // The place and light never repeat a tag anyone's group holds, as in the flat list.
        if (groups) seen = everyone;

        var pieces = new List<string>();
        foreach (var kind in new[] { "girl", "boy", "other" })
            if (counts[kind] > 0) pieces.Add(counts[kind] == 1 ? $"1{kind}" : $"{Math.Min(counts[kind], 6)}{kind}s");
        if (people.Count == 1) pieces.Add("solo");
        if (people.Count == 0) pieces.Add("no humans");
        var countPieces = pieces.Count;
        if (!groups) foreach (var mine in perPerson) pieces.AddRange(mine);
        PicturePlace? place;
        if (typed is not null)
        {
            // The owner's own words from the review: as written, like their Looks.
            place = typed.IsEmpty ? null : typed;
            if (people.Count == 0 && typed.Place.Count > 0) pieces.Add("scenery");
            foreach (var word in typed.Place.Concat(typed.Light))
                if (seen.Add(TagList.Normalise(word))) pieces.Add(word);
        }
        else
        {
            var (where, light) = scene.PlaceAndLight();
            if (people.Count == 0 && where.Count > 0) pieces.Add("scenery");
            var keptPlace = Kept(SplitPlaces(where, list), MaxPlace);
            var keptLight = Kept(light, MaxLight);
            pieces.AddRange(keptPlace.Concat(keptLight).Select(TagList.ForPrompt));
            place = keptPlace.Count + keptLight.Count > 0 ? new PicturePlace(keptPlace, keptLight) : null;
        }
        // Framing comes from a closed list; anything else the model wrote there is dropped without a second look.
        pieces.AddRange(scene.FramingForPrompt());
        if (groups)
            return (PeopleGroups.Compose(pieces.Take(countPieces).ToList(),
                people.Select((p, i) => new PersonGroup(kinds[i], p.Scene.Name, perPerson[i])).ToList(),
                pieces.Skip(countPieces).ToList(), namedGroups), notes, place);
        return (string.Join(", ", pieces), notes, place);
    }

    private static readonly HashSet<string> Colours = new(StringComparer.Ordinal)
    {
        "red", "orange", "yellow", "green", "blue", "aqua", "teal", "purple", "violet", "pink", "brown", "black", "white", "grey", "gray",
        "silver", "blonde", "blond", "platinum", "amber", "golden", "gold", "auburn", "ginger", "dark", "light", "pale", "tan", "tanned",
        "multicolored", "multicoloured", "two-tone", "streaked", "gradient",
    };

    private static readonly string[] ColouredPartNames = ["hair", "eyes", "fur", "skin"];

    /// <summary>
    /// The parts whose colour some words give: "red hair" gives hair, "a woman with long silver hair and grey eyes" hair and
    /// eyes ("long hair" gives none). A colour counts up to three words before its part.
    /// </summary>
    public static HashSet<string> ColouredParts(IEnumerable<string> looks)
    {
        var parts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var text in looks)
        {
            var words = TagList.Normalise(text).Split([' ', ',', '.', ';'], StringSplitOptions.RemoveEmptyEntries);
            for (var i = 1; i < words.Length; i++)
                if (ColouredPartNames.Contains(words[i]) && words[Math.Max(0, i - 3)..i].Any(Colours.Contains)) parts.Add(words[i]);
        }
        return parts;
    }

    /// <summary>True when an addition would give a part another colour than the Looks give it (M27: the Looks win).</summary>
    public static bool Recolours(string written, HashSet<string> settled) => ColouredParts([written]).Overlaps(settled);

    /// <summary>
    /// Place words that are two tags in one ("forest floor", "kitchen table") become both: the tag check would keep only
    /// the last word as "the thing" and lose the place (seen in step 3: "forest floor" became "floor"). Only for the
    /// place, and only when the two words together are no tag and each is one.
    /// </summary>
    public static IEnumerable<string> SplitPlaces(IEnumerable<string> place, TagList list)
    {
        foreach (var written in place)
        {
            var tag = TagList.Normalise(written);
            if (tag.Split(' ') is [var first, var second] && !list.Contains(tag) && list.Contains(first) && list.Contains(second))
            {
                yield return first;
                yield return second;
            }
            else
            {
                yield return written;
            }
        }
    }

    /// <summary>
    /// For checkpoints that read sentences: the same slots as short phrases, strung together. Nothing is checked
    /// against the tag list, which means nothing to these checkpoints.
    /// </summary>
    private static (string, TagNotes, PicturePlace?) InSentences(PictureScene scene, List<(ScenePerson Scene, PersonLooks? Own)> people, PicturePlace? typed)
    {
        static string Phrase(string s) => s.Trim().Trim(',', '.').Trim();
        var pieces = new List<string>();
        pieces.AddRange(scene.FramingForPrompt());
        var added = people.Count >= 3 ? Many.Added : Few.Added;
        foreach (var (person, own) in people)
        {
            // Own Looks as typed, then (M27) a few phrases the planner read in their card that the Looks do not hold already.
            var looks = own is { Looks.Tags.Length: > 0 }
                ? string.Join(", ", new[] { own.Looks.Tags.Trim() }.Concat(person.Looks.Select(Phrase)
                    .Where(p => p.Length > 0 && !own.Looks.Tags.Contains(p, StringComparison.OrdinalIgnoreCase) && !Recolours(p, ColouredParts([own.Looks.Tags])))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(added)))
                : string.Join(", ", person.Looks.Select(Phrase).Where(p => p.Length > 0).Take(Few.Looks));
            if (looks.Length == 0) looks = person.Kind switch { "girl" => "a woman", "boy" => "a man", _ => "a person" };
            pieces.Add(looks);
            pieces.AddRange(person.Clothing.Concat(person.Expression).Concat(person.Pose).Select(Phrase).Where(p => p.Length > 0).Take(8));
        }
        PicturePlace? place;
        if (typed is not null)
        {
            place = typed.IsEmpty ? null : typed;
        }
        else
        {
            var (where, light) = scene.PlaceAndLight();
            var p = where.Select(Phrase).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxPlace).ToList();
            var l = light.Select(Phrase).Where(x => x.Length > 0 && !p.Contains(x, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxLight).ToList();
            place = p.Count + l.Count > 0 ? new PicturePlace(p, l) : null;
        }
        if (place is not null) pieces.AddRange(place.Place.Concat(place.Light));
        return (string.Join(", ", pieces.Distinct(StringComparer.OrdinalIgnoreCase)), TagNotes.None, place);
    }
}

/// <summary>One person of a grouped prompt (M35).</summary>
/// <param name="Kind">"girl", "boy" or "other", as the count tags count them.</param>
/// <param name="Name">Their name: written only in the named form, cleaned first.</param>
/// <param name="Tags">Their looks, clothing, expression and pose, as they would stand in the flat list.</param>
public sealed record PersonGroup(string Kind, string Name, IReadOnlyList<string> Tags);

/// <summary>
/// Two or more people written for an Anima checkpoint (M35): the count tags, then each person's tags as a group of
/// their own, then the place, light and framing: "1girl, 1boy. A girl: elf, long hair, …. A boy: short hair, …. forest,
/// sunlight, upper body". The one place this form is written: <see cref="PicturePrompt"/> calls it, and so did the
/// tool that drew M35 step 2's check, so the form counted is the form shipped. Change it only with such a count
/// (20 pictures a case, read blind).
/// </summary>
public static class PeopleGroups
{
    /// <summary>A name in the named form is at most this long.</summary>
    public const int MaxNameLength = 30;

    private static readonly string[] Ordinals = ["first", "second", "third", "fourth", "fifth", "sixth"];

    /// <param name="counts">The count tags ("1girl", "1boy").</param>
    /// <param name="people">Everyone in the picture, in the scene's order. Someone without tags is counted and gets no group.</param>
    /// <param name="rest">Place, light and framing.</param>
    /// <param name="named">"Mara is a girl: …" in place of "A girl: …".</param>
    public static string Compose(IReadOnlyList<string> counts, IReadOnlyList<PersonGroup> people, IReadOnlyList<string> rest, bool named = false)
    {
        var ofKind = people.GroupBy(p => Noun(p.Kind)).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var met = new Dictionary<string, int>(StringComparer.Ordinal);
        var parts = new List<string>();
        if (counts.Count > 0) parts.Add(string.Join(", ", counts));
        foreach (var person in people)
        {
            var noun = Noun(person.Kind);
            var nth = met[noun] = met.GetValueOrDefault(noun) + 1;
            if (person.Tags.Count == 0) continue;
            var label = named && CleanName(person.Name) is { } name ? $"{name} is a {noun}"
                : ofKind[noun] == 1 ? $"A {noun}"
                : $"The {Ordinals[Math.Min(nth, Ordinals.Length) - 1]} {noun}";
            parts.Add($"{label}: {string.Join(", ", person.Tags)}");
        }
        var text = string.Join(". ", parts) + ".";
        return rest.Count > 0 ? $"{text} {string.Join(", ", rest)}" : text;
    }

    /// <summary>What a person is called in a group. A kind that is neither a girl nor a boy is "a character".</summary>
    public static string Noun(string kind) => kind switch { "girl" => "girl", "boy" => "boy", _ => "character" };

    /// <summary>
    /// A name fit for a prompt: letters, digits and single spaces only, at most <see cref="MaxNameLength"/> characters.
    /// Null when nothing is left. A card's name is text from outside, and the engine reads brackets, colons and angle
    /// brackets in a prompt as its own syntax.
    /// </summary>
    public static string? CleanName(string? name)
    {
        var kept = new System.Text.StringBuilder();
        foreach (var c in name ?? "")
        {
            if (char.IsLetterOrDigit(c)) kept.Append(c);
            else if (char.IsWhiteSpace(c) && kept.Length > 0 && kept[^1] != ' ') kept.Append(' ');
        }
        var text = kept.ToString().Trim();
        if (text.Length > MaxNameLength) text = text[..MaxNameLength].Trim();
        return text.Length == 0 ? null : text;
    }
}
