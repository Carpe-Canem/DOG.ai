using DogAI.Core.Chat;
using DogAI.Core.Models;

namespace DogAI.Core.Video;

/// <summary>
/// The words beside a video model's set of files in the Models section (M37 step 3): whether this PC is offered a
/// kind's download, what it takes, where a set stands and what deleting it leaves. Pure: the pages hand over what
/// <c>VideoLibrary.Look</c> found. The 5B's own lines stay in <see cref="VideoDownloads"/>, as they were.
/// </summary>
public static class VideoKindDownloads
{
    /// <summary>
    /// The smallest graphics card a kind's download is offered on, as the fit line names it. The rule itself is the
    /// coordinator's (<see cref="VideoKindMemory.CardCanMake"/>): 15.5 GB of the card free since M38 step 2, which a
    /// 16 GB card never has (it reports a little under 16 GB, and Windows keeps about 1 GB of it), so the line says "more than".
    /// </summary>
    public const int SmallestCardGb = 16;

    /// <summary>A set's name in the Models section: the kind's <see cref="VideoKind.SetTitle"/>, or the 5B's title.</summary>
    public static string TitleOf(VideoModelKind kind) => VideoKinds.Of(kind)?.SetTitle ?? VideoDownloads.Title;

    /// <summary>
    /// The line said where a clip would need a video model and none is all here (M37 step 4: the Video page's line
    /// knows both models). A set that is being downloaded is said first; then every set that is here in part, by its
    /// name and what it lacks; with nothing of either, that making clips requires one.
    /// </summary>
    /// <param name="looks">Each model's set as <c>VideoLibrary.Look</c> found it, none of them ready.</param>
    public static PlaceLine Missing(IReadOnlyList<VideoLook> looks)
    {
        var place = (ModelsPlaces.GetVideoName, ModelsPlaces.Address(ModelsPlaces.GetVideo));
        if (looks.Where(l => l.State == "arriving").Select(l => VideoKinds.TitleOf(l.Kind)).ToList() is { Count: > 0 } arriving)
            return new($"{VideoDownloads.Join(arriving)} {(arriving.Count == 1 ? "is" : "are")} being downloaded. {(arriving.Count == 1 ? "Its" : "Their")} progress is in", place.Item1, place.Item2);
        var partly = looks.Where(l => l.State == "incomplete").ToList();
        if (partly.Count == 0) return new("Making clips requires a video model. Get one in", place.Item1, place.Item2);
        var lacks = partly.Select(l => $"{VideoKinds.TitleOf(l.Kind)} is missing {VideoDownloads.Join(l.NotReady.Select(r => VideoDownloads.TitleOf(r, l.Kind).ToLowerInvariant()))}.");
        return new(string.Join(" ", lacks) + (partly.Sum(l => l.NotReady.Count) == 1 ? " Get it in" : " Get them in"), place.Item1, place.Item2);
    }

    /// <summary>The download list's title for a kind's job, by which a job is known as that kind's (<c>VideoDownloadJobs</c>).</summary>
    public static string JobTitleOf(VideoModelKind kind) => VideoKinds.TitleOf(kind) + " (video)";

    /// <summary>
    /// Whether this PC is offered the kind's download: a graphics card that can make its clip at all, by the rule the
    /// coordinator refuses with. By the card only, as for every other download; the memory a clip needs is said
    /// beside it (<see cref="FitText"/>, <see cref="RamWarning"/>).
    /// </summary>
    public static bool Offered(VideoKind kind, long? cardBytes) => cardBytes is { } total && kind.Memory.CardCanMake(total);

    /// <summary>The line beside a kind's download that says whether it fits, in words.</summary>
    public static string FitText(VideoKind kind, long? cardBytes)
    {
        var m = kind.Memory;
        if (cardBytes is not { } total)
            return $"Requires an NVIDIA graphics card with more than {SmallestCardGb} GB. No graphics card was found on this PC, so it isn’t offered.";
        if (!Offered(kind, total))
            return $"Requires a graphics card with more than {SmallestCardGb} GB. This one has {Sizes.Gb(total)}.";
        var memory = $"A clip also needs about {Sizes.Gb(m.RamNeed)} of free memory (RAM), {Sizes.Gb(m.RamNeed + m.RamFirstLora)} with a LoRA pair.";
        const string aside = "DOG.ai sets the chat model aside while a clip is made.";
        if (!m.CardCanMake(total, loras: true))
            return $"Fits this PC for clips without a LoRA. This card has {Sizes.Gb(total)}. A clip needs about {Sizes.Gb(m.LeastCardFree)} of it free, and {Sizes.Gb(m.LoraLeastCardFree)} with a LoRA, which this card doesn’t have. {memory} {aside} {Untried}";
        return IsUntriedCard(kind, total)
            ? $"Fits this PC. This card has {Sizes.Gb(total)}, and a clip needs about {Sizes.Gb(m.LeastCardFree)} of it free, {Sizes.Gb(m.LoraLeastCardFree)} with a LoRA. {memory} {aside} {Untried}"
            : $"Fits this PC. A clip needs about {Sizes.Gb(m.LeastCardFree)} of graphics memory free, {Sizes.Gb(m.LoraLeastCardFree)} with a LoRA, and this card has {Sizes.Gb(total)}. {memory} {aside}";
    }

    /// <summary>
    /// True for a card that makes the kind's clips but never has the room the engine places the model in by itself
    /// (<see cref="VideoKindMemory.WholeCardFree"/>): every card under 24 GB. DOG.ai was run on one 24 GB card.
    /// </summary>
    public static bool IsUntriedCard(VideoKind kind, long? cardBytes) =>
        cardBytes is { } total && Offered(kind, total) && total - VideoMemory.WindowsHolds + VideoMemory.CardSizeSlack < kind.Memory.WholeCardFree;

    /// <summary>Said on a card DOG.ai was never run on. The times are M37 step 2's, with another program holding part of a 24 GB card.</summary>
    public const string Untried =
        "DOG.ai hasn’t been tried with this model on a graphics card of this size. On a 24 GB card with another program holding part of it, a clip took about 2 to 2¾ minutes, and up to 3¼ with a LoRA pair.";

    /// <summary>
    /// A warning for a PC that can never have the free memory a clip needs, because it has less than that in all.
    /// The download is still offered (it is offered by the card); the warning is always visible beside it. Null otherwise.
    /// </summary>
    public static string? RamWarning(VideoKind kind, long? ramTotalBytes) => ramTotalBytes is { } ram && ram > 0 && ram < kind.Memory.RamNeed
        ? $"A clip needs about {Sizes.Gb(kind.Memory.RamNeed)} of free memory (RAM), and this PC has {Sizes.Gb(ram)} in all. This model can’t make a clip on this PC."
        : null;

    /// <summary>"Apache 2.0 and MIT": the licences of a set's files, each once, in the files' order.</summary>
    public static string Licences(IEnumerable<VideoDownload> files) => VideoDownloads.Join(files.Select(f => f.Licence).Distinct(StringComparer.Ordinal));

    /// <summary>The kind's own files in a line: "3 files · 18.0 GB · Apache 2.0 and MIT".</summary>
    public static string SizeLine(VideoKind kind) => $"{kind.Own.Count} files · {Sizes.Gb(kind.OwnBytes)} · {Licences(kind.Own)}";

    /// <summary>
    /// What is said of the file a kind shares with the 5B (the text encoder): that it is here already, or that it
    /// comes with the download. Null for a kind that shares none.
    /// </summary>
    public static string? SharedLine(VideoKind kind, VideoLook? look)
    {
        if (kind.Files.FirstOrDefault(f => f.Shared) is not { } shared) return null;
        var found = look?.Files.FirstOrDefault(f => f.Role == shared.Role);
        var what = $"This model reads sentences with the text encoder {VideoDownloads.Title} uses ({Sizes.Gb(shared.Bytes)}).";
        return found?.Status switch
        {
            VideoFileStatus.Ready => what + " That file is already on this PC.",
            VideoFileStatus.Arriving => what + " That file is being downloaded.",
            VideoFileStatus.Wrong => what + " A different file is in its place.",
            _ => what + " DOG.ai downloads that file too.",
        };
    }

    /// <summary>The download button's words: "Download", or "Download the missing file" when part of the set is here.</summary>
    public static string DownloadLabel(VideoLook? look) =>
        look is { AnyThere: true } && look.ToDownload.Count is > 0 and var n && n < look.Files.Count
            ? n == 1 ? "Download the missing file" : $"Download the {n} missing files"
            : "Download";

    /// <summary>Where a set stands, in one line, for On this PC › Video.</summary>
    public static string StateLine(VideoLook look) => look.State switch
    {
        "ready" => $"Ready: all {(look.Files.Count == 4 ? "four" : look.Files.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))} files are here and are the right ones.",
        "arriving" => "Being downloaded. Its progress is in the downloads button above.",
        "incomplete" => $"Not complete: {VideoDownloads.Join(look.NotReady.Select(r => VideoDownloads.TitleOf(r, look.Kind).ToLowerInvariant()))} {(look.NotReady.Count == 1 ? "is" : "are")} missing or not the right file.",
        _ => "Not on this PC.",
    };

    /// <summary>What each file of a set does, in one line.</summary>
    public static string AboutOf(VideoFileRole role, VideoModelKind kind) => VideoKinds.Of(kind) is not { } k ? VideoDownloads.AboutOf(role) : role switch
    {
        VideoFileRole.HighNoiseModel => $"Draws the clip’s first {k.HighNoiseSteps} steps.",
        VideoFileRole.Model => $"Draws the clip’s last {k.Steps} steps.",
        VideoFileRole.TextEncoder => "Reads the sentence.",
        _ => "Reads the first frame and turns the clip into frames.",
    };

    /// <summary>A file's state in the list beside the download.</summary>
    public static string StatusWord(VideoFileFound f) => f.Status switch
    {
        VideoFileStatus.Ready => "on this PC",
        VideoFileStatus.Arriving => "downloading",
        VideoFileStatus.Wrong => "a different file is in its place",
        _ => "not on this PC",
    };

    /// <summary>What is said of files that are under a set's names and are not the right ones.</summary>
    public static string WrongLine(IReadOnlyList<VideoFileFound> wrong) => wrong.Count == 1
        ? $"{wrong[0].Download.FileName} is in the video folder but isn’t the right file. {wrong[0].Note}"
        : $"{VideoDownloads.Join(wrong.Select(w => w.Download.FileName))} are in the video folder but aren’t the right files.";

    /// <summary>The other models whose sets name this file too, by their titles.</summary>
    public static IReadOnlyList<string> AlsoUsedBy(VideoDownload file, VideoModelKind kind) =>
        [.. Enum.GetValues<VideoModelKind>().Where(k => k != kind && VideoDownloads.FilesOf(k).Any(o => string.Equals(o.PartName, file.PartName, StringComparison.OrdinalIgnoreCase)))
            .Select(VideoKinds.TitleOf)];

    /// <summary>
    /// Said on a file's row while another model's set keeps it here (<see cref="VideoFileFound.Lent"/>): it stays
    /// when this set is deleted. Null for any other file.
    /// </summary>
    public static string? LentLine(VideoFileFound file) => file.Lent && file.There
        ? $"{VideoDownloads.Join(AlsoUsedBy(file.Download, file.Kind))} uses this file too, so it stays when this model is deleted."
        : null;

    /// <summary>What deleting a set leaves behind, for the confirmation, or null when everything of it goes.</summary>
    public static string? StaysLine(VideoLook look) => look.Stays is { Count: > 0 } stays
        ? $"{VideoDownloads.Join(stays.Select(f => VideoDownloads.TitleOf(f.Role, look.Kind).Replace("Its ", "The ", StringComparison.Ordinal)))} {(stays.Count == 1 ? "stays" : "stay")}, because {VideoDownloads.Join(stays.SelectMany(f => AlsoUsedBy(f.Download, look.Kind)).Distinct())} uses {(stays.Count == 1 ? "it" : "them")} too."
        : null;

    /// <summary>Why no set may be deleted while a video download is in the list: one set's download may be bringing the file both share.</summary>
    public const string DeleteWhileDownloading = "A video model is in the download list. Cancel it there (the downloads button above) to delete.";

    public const string DeleteWhileMaking = "A video is being made. Delete when it has finished.";
}

/// <summary>The words on a video LoRA's row and in its settings (M37 step 3). Pure.</summary>
public static class VideoLoraWords
{
    /// <summary>The line under the heading of the LoRAs part.</summary>
    public const string About = "A video LoRA adds a motion, a look or a subject on top of a video model.";

    public const string AboutMore = "A LoRA works with the model it was made for. For Wan 2.2 I2V 14B, a LoRA is often two files, one for each of its two models. DOG.ai pairs them by the words “high” and “low” in their names and shows them as one LoRA.";

    /// <summary>The model a LoRA goes with, as its row says it.</summary>
    public static string ForLine(VideoLoraKind kind) => kind switch
    {
        VideoLoraKind.Wan14B => "For " + VideoKinds.I2vA14B.Title,
        VideoLoraKind.Wan21I2v => "Made for Wan 2.1 I2V 14B, used with " + VideoKinds.I2vA14B.Title,
        VideoLoraKind.Wan5B => "For " + VideoDownloads.Title,
        _ => "Not usable",
    };

    /// <summary>A two-expert model's expert, as the screen names it.</summary>
    public static string RoleName(VideoLoraRole role) => role switch
    {
        VideoLoraRole.High => "the high-noise model",
        VideoLoraRole.Low => "the low-noise model",
        _ => "both models",
    };

    /// <summary>How the files of an item are used: a pair, one file for both models, or one file for one of them. Null for the 5B's (it has one model).</summary>
    public static string? UseLine(VideoLoraItem item) => VideoLoraKinds.ModelOf(item.Kind) != VideoModelKind.Wan22I2vA14B ? null
        : item.IsPair ? "Two files, one for each of the two models"
        : item.Role == VideoLoraRole.Both ? "One file, used for both models"
        : $"One file, used for {RoleName(item.Role)} only";

    /// <summary>
    /// Always visible on a file that is one half of a pair with no other half here (<see cref="VideoLoraItem.HalfOnly"/>):
    /// a clip would get half of what the LoRA was made to do.
    /// </summary>
    public static string HalfOnly(VideoLoraItem item) =>
        $"This file is for {RoleName(item.Role)} only, and no other half was found for it. DOG.ai applies it to that model alone. To apply it to both, change **Used for** in **Settings**.";

    /// <summary>The options of a file's **Used for** list: following its name first, then each choice.</summary>
    public static IReadOnlyList<(string Value, string Title)> RoleOptions(string path) =>
    [
        ("", $"By its name ({RoleName(VideoLoraPairs.RoleOf(path))})"),
        (nameof(VideoLoraRole.High), "The high-noise model"),
        (nameof(VideoLoraRole.Low), "The low-noise model"),
        (nameof(VideoLoraRole.Both), "Both models"),
    ];

    public const string ByNames = "By their names";
    public const string NoOtherHalf = "None";

    public const string WordsHint = "Video LoRA files carry no trigger words. Type the ones its maker gives, with commas between them.";

    public static readonly string StrengthHint = $"1 is the LoRA as trained. The most is {VideoLoras.MaxStrength:0}.";

    public const string RoleHint = "Nothing in a file says which model it’s for, so DOG.ai goes by its name. Change it here when the name is wrong.";

    /// <summary>What a deleted LoRA leaves in DOG.ai, for the confirmation.</summary>
    public const string DeleteKeeps = "Videos you kept stay, and so do its name, group and settings in DOG.ai, in case you put it back.";

    /// <summary>The facts under a LoRA's name: what it is for, how its files are used, its group, size, strength and words.</summary>
    public static string Meta(VideoLoraItem item, VideoLoraNote note, string? group)
    {
        var parts = new List<string> { ForLine(item.Kind) };
        if (UseLine(item) is { } use) parts.Add(use);
        if (group is not null) parts.Add(group);
        parts.Add(Sizes.Gb(item.File.Size + (item.Low?.Size ?? 0)));
        if (item.File.Verdict.Rank > 0) parts.Add($"rank {item.File.Verdict.Rank}");
        parts.Add($"strength {(note.Strength ?? 1).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}");
        if (note.Words is { Length: > 0 } words) parts.Add(words);
        return string.Join(" · ", parts);
    }
}
