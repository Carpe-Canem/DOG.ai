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
    /// <param name="checkpoints">
    /// For a checkpoint kind whose shared files are all here (M38 step 5: LTX-2.3's text encoder): how many usable
    /// checkpoints are in its folder. Such a kind still makes no clip without one whose copy is made, and that is said
    /// with a link to On this PC › Video, where checkpoints are listed and copies made.
    /// </param>
    public static PlaceLine Missing(IReadOnlyList<VideoLook> looks, int checkpoints = 0)
    {
        var place = (ModelsPlaces.GetVideoName, ModelsPlaces.Address(ModelsPlaces.GetVideo));
        if (looks.Where(l => l.State == "arriving").Select(l => VideoKinds.TitleOf(l.Kind)).ToList() is { Count: > 0 } arriving)
            return new($"{VideoDownloads.Join(arriving)} {(arriving.Count == 1 ? "is" : "are")} being downloaded. {(arriving.Count == 1 ? "Its" : "Their")} progress is in", place.Item1, place.Item2);
        if (looks.FirstOrDefault(l => l.Ready && VideoKinds.Of(l.Kind) is { FromCheckpoint: true }) is { } shared)
            return LtxWords.Missing(VideoKinds.Of(shared.Kind)!, checkpoints);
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
            return $"Requires an NVIDIA graphics card with {kind.SmallestCard}. No graphics card was found on this PC, so it isn’t offered.";
        if (!Offered(kind, total))
            return $"Requires a graphics card with {kind.SmallestCard}. This one has {Sizes.Gb(total)}.";
        var memory = $"A clip also needs about {Sizes.Gb(m.RamNeed)} of free memory (RAM), {Sizes.Gb(m.RamNeed + m.RamFirstLora)} with {(kind.TwoExperts ? "a LoRA pair" : "a LoRA")}.";
        const string aside = "DOG.ai sets the chat model aside while a clip is made.";
        if (!m.CardCanMake(total, loras: true))
            return $"Fits this PC for clips without a LoRA. This card has {Sizes.Gb(total)}. A clip needs about {Sizes.Gb(m.LeastCardFree)} of it free, and {Sizes.Gb(m.LoraLeastCardFree)} with a LoRA, which this card doesn’t have. {memory} {aside} {kind.Untried}";
        return IsUntriedCard(kind, total)
            ? $"Fits this PC. This card has {Sizes.Gb(total)}, and a clip needs about {Sizes.Gb(m.LeastCardFree)} of it free, {Sizes.Gb(m.LoraLeastCardFree)} with a LoRA. {memory} {aside} {kind.Untried}"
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
    public static string SizeLine(VideoKind kind) => $"{kind.Own.Count} {(kind.Own.Count == 1 ? "file" : "files")} · {Sizes.Gb(kind.OwnBytes)} · {Licences(kind.Own)}";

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
    public static string StateLine(VideoLook look) => VideoKinds.Of(look.Kind) is { FromCheckpoint: true } ? LtxWords.EncoderState(look) : look.State switch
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
        VideoFileRole.TextEncoder => k.FromCheckpoint ? $"Reads the sentence, for every {k.Title} checkpoint." : "Reads the sentence.",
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
        VideoLoraKind.Ltx => "Made for " + VideoKinds.Ltx23.Title,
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

/// <summary>
/// The words about LTX-2.3 checkpoints in the Models section (M38 step 4): the row in Get models › Video, and each
/// checkpoint's state in On this PC › Video. Pure: the pages hand over what <c>LtxCheckpointLibrary</c> found.
/// </summary>
public static class LtxWords
{
    /// <summary>The state of the text encoder every checkpoint reads sentences with, under the set's heading.</summary>
    public static string EncoderState(VideoLook look) => look.State switch
    {
        "ready" => "Its text encoder, Gemma 3 12B, is here and is the right file.",
        "arriving" => "Its text encoder is being downloaded. Its progress is in the downloads button above.",
        "incomplete" => "Its text encoder isn’t the right file. Delete it, then download it again in " + Text.ScreenNames.Name(ModelsPlaces.GetVideoName) + ".",
        _ => "Its text encoder, Gemma 3 12B, isn’t on this PC. Get it in " + Text.ScreenNames.Name(ModelsPlaces.GetVideoName) + ".",
    };

    /// <summary>Said before the checkpoints folder's path, in Get models › Video.</summary>
    public const string AddLine = "Add a checkpoint you have by putting its .safetensors file in this folder:";

    /// <summary>What happens to a checkpoint once it is added, with the copy's usual size.</summary>
    public static string CopyLine(VideoKind kind) =>
        $"Before a checkpoint is used, DOG.ai makes its own copy of it and runs that. The sound parts go into a file of their own beside the copy. Together they’re almost as large as the checkpoint (about {Sizes.Gb(kind.CheckpointBytes)} for a usual one). They’re made when you press **Make the copy** in {Text.ScreenNames.Name(ModelsPlaces.VideoName)}.";

    /// <summary>How many checkpoints are in the folder and how many have their copy, in Get models › Video.</summary>
    public static string CountLine(int usable, int ready, int other) =>
        usable == 0 ? other == 0 ? "No checkpoint is in the folder yet." : "No LTX-2.3 checkpoint is in the folder yet."
        : ready == usable ? usable == 1 ? "1 checkpoint is here, with DOG.ai’s copy made." : $"{usable} checkpoints are here, each with DOG.ai’s copy made."
        : usable == 1 ? "1 checkpoint is here. DOG.ai’s copy of it isn’t made yet."
        : $"{usable} checkpoints are here, {ready} of them with DOG.ai’s copy made.";

    /// <summary>A checkpoint's state in one word, for the page and for checks: ready, copy, stale, copying, checking or unusable.</summary>
    public static string StateOf(bool usable, LtxCopyState copy, bool copying, bool checking) =>
        !usable ? "unusable" : copying ? checking ? "checking" : "copying" : copy switch
        {
            LtxCopyState.Ready => "ready",
            LtxCopyState.Stale => "stale",
            _ => "copy",
        };

    /// <summary>The word beside a checkpoint's name.</summary>
    public static string Word(string state) => state switch
    {
        "ready" => "Ready",
        "copying" or "checking" => "Making its copy",
        "unusable" => "Not usable",
        _ => "Copy needed",
    };

    /// <summary>The line under a checkpoint's name: what its state means, or why it isn't used (<paramref name="note"/>, the header's verdict).</summary>
    public static string Line(string state, string note, int percent) => state switch
    {
        "ready" => "DOG.ai’s copy of it is made and checked.",
        "copying" => $"Making DOG.ai’s copy: {percent}%. You can leave this page meanwhile.",
        "checking" => $"Checking DOG.ai’s copy: {percent}%.",
        "stale" => "The checkpoint has changed since DOG.ai made its copy, so the copy has to be made again. Press **Make the copy** to make it.",
        "unusable" => note,
        _ => "DOG.ai runs a copy of this checkpoint. Press **Make the copy** to make it. For a usual checkpoint it takes about two minutes.",
    };

    /// <summary>
    /// The line about a checkpoint's sound file (M40 step 3), under its state once its copy is made: made (with its size),
    /// or made by DOG.ai the first time a clip with sound needs it (a copy made before M40); a checkpoint without sound
    /// parts makes silent clips.
    /// </summary>
    /// <param name="bytes">The sound file's size when it is made and current; null when it isn't.</param>
    public static string SoundLine(bool hasSound, long? bytes) =>
        !hasSound ? LtxCheckpoints.NoSound
        : bytes is { } made ? $"Its sound file ({Sizes.Gb(made)}) is made too, so its clips can have sound."
        : "Its sound file isn’t made yet. DOG.ai makes it the first time a clip with sound is made, in a few seconds.";

    /// <summary>True when the disk has room for the copy (its size and <see cref="LtxCheckpoints.DiskMargin"/>).</summary>
    public static bool DiskEnough(long copyBytes, long free) => free >= copyBytes + LtxCheckpoints.DiskMargin;

    /// <summary>Said before a copy is started: what it takes of the disk, and what the disk has.</summary>
    public static string DiskLine(long copyBytes, long free) => DiskEnough(copyBytes, free)
        ? $"The copy needs about {Sizes.Gb(copyBytes)} on the disk, and {Sizes.Gb(free)} is free there."
        : LtxCheckpoints.TooLittleDisk(copyBytes, free) + " Make room on that disk first.";

    public const string CopyWhileMaking = "A video is being made. Make the copy when it has finished.";

    public const string CopyWhileCopying = "DOG.ai is making the copy of another checkpoint. It makes one at a time.";

    public const string DeleteWhileCopying = "DOG.ai is making the copy of this checkpoint. Press **Cancel** to stop it first.";

    /// <summary>What deleting a checkpoint does, for the confirmation (its name is shown above it).</summary>
    /// <param name="withSound">True when DOG.ai's copy has its sound file beside it (M40), counted in <paramref name="copyBytes"/>.</param>
    public static string DeleteCheckpoint(long size, long? copyBytes, bool withSound = false) => copyBytes is { } copy
        ? $"This permanently deletes the checkpoint ({Sizes.Gb(size)}) and DOG.ai’s copy of it{(withSound ? " with its sound file" : "")} ({Sizes.Gb(copy)}) from the checkpoints folder. They don’t go to the Recycle Bin."
        : $"This permanently deletes the checkpoint ({Sizes.Gb(size)}) from the checkpoints folder. It doesn’t go to the Recycle Bin.";

    /// <summary>Said under that: the owner's own file cannot be fetched again by DOG.ai.</summary>
    public const string DeleteNotBack = "DOG.ai can’t download this checkpoint again. Keep a copy somewhere else if you want it back. Kept clips stay.";

    /// <summary>What deleting LTX-2.3's set deletes: only the text encoder.</summary>
    public static string DeleteEncoder(long bytes) =>
        $"This permanently deletes the text encoder, Gemma 3 12B ({Sizes.Gb(bytes)}). It doesn’t go to the Recycle Bin. Your checkpoints and DOG.ai’s copies of them stay. Making clips with them requires the text encoder again, and you can download it again later.";

    /// <summary>Said of an LTX-2.3 checkpoint found among the other files of the video folder.</summary>
    public const string InWrongFolder = "To use it, move it into the checkpoints folder.";

    /// <summary>
    /// The Video page's line when the text encoder is here and no checkpoint has its copy made (M38 step 5), with a
    /// link to On this PC › Video: none in the folder, or none copied yet.
    /// </summary>
    public static PlaceLine Missing(VideoKind kind, int checkpoints) => checkpoints == 0
        ? new($"{kind.Title}’s text encoder is here. Making clips with it requires a checkpoint you add. Where to put one is in", ModelsPlaces.VideoName, ModelsPlaces.Address(ModelsPlaces.Video))
        : checkpoints == 1
            ? new($"DOG.ai makes clips from its own copy of your {kind.Title} checkpoint, and that copy isn’t made yet. Make it in", ModelsPlaces.VideoName, ModelsPlaces.Address(ModelsPlaces.Video))
            : new($"DOG.ai makes clips from its own copy of a checkpoint, and none of your {kind.Title} checkpoints has one yet. Make one in", ModelsPlaces.VideoName, ModelsPlaces.Address(ModelsPlaces.Video));

    /// <summary>
    /// The line before Draw on the Video page while the checkpoint chosen can't be used yet (M38 step 5), or null
    /// when its copy is made: being made now, not made, or made from the checkpoint as it was. The words of
    /// <see cref="LtxCheckpoints.CopyProblem"/>, then where the copy is made (the page links that place).
    /// </summary>
    public static string? BeforeDraw(LtxCopyState copy, bool copyingThis, int percent) =>
        copyingThis ? $"DOG.ai is making its copy of this checkpoint ({percent}%). **Draw** can be pressed once it’s made."
        : copy switch
        {
            LtxCopyState.Ready => null,
            LtxCopyState.Stale => LtxCheckpoints.Stale + " Press **Make the copy** in",
            _ => LtxCheckpoints.NotCopied + " Press **Make the copy** in",
        };

    /// <summary>Said before Draw while the copy of another checkpoint is being made: the clip is made, slower perhaps (both read and write the disk).</summary>
    public const string CopyingAnother = "DOG.ai is making the copy of another checkpoint meanwhile. A clip made now may take longer.";

    /// <summary>The ⓘ beside the checkpoints folder's path.</summary>
    public const string FolderMore = "DOG.ai keeps its copies in the folder .running inside it. When a checkpoint is deleted, also outside DOG.ai, DOG.ai deletes its copy too.";
}
