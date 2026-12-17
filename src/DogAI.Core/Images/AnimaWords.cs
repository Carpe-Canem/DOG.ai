using DogAI.Core.Models;
using DogAI.Core.Text;
using DogAI.Core.Video;

namespace DogAI.Core.Images;

/// <summary>
/// What the Models section says about Anima (M35 step 3): its shared files' row in Get models › Pictures and on
/// On this PC › Pictures, the licence line, a waiting checkpoint's line, and the two lines on a checkpoint's card.
/// Written by <c>docs/wording.md</c>; a control's name is set apart with <see cref="ScreenNames"/>.
/// </summary>
public static class AnimaWords
{
    /// <summary>The licence's name beside a download.</summary>
    public const string LicenceName = "CircleStone Labs Non-Commercial License";

    /// <summary>
    /// The licence in a visible line (read at its source, the repository's LICENSE.md and model page, 2026-12-06): the
    /// model is for non-commercial use, and the restriction does not reach the pictures.
    /// </summary>
    public const string Licence = "Anima is licensed for non-commercial use only. You may use the pictures it draws for anything, commercial use too.";

    /// <summary>The section's one line in Get models › Pictures.</summary>
    public const string About = "Anime and illustration checkpoints that read tags, sentences or both.";

    /// <summary>Behind that line's ⓘ.</summary>
    public const string More =
        "An Anima checkpoint is one file of about 4 GB. Every Anima checkpoint draws with the same two shared files, so you download those once. " +
        "DOG.ai checks each file against the checksum it was tried with. Anima LoRAs work only with Anima checkpoints, and SDXL LoRAs only with SDXL checkpoints.";

    /// <summary>The shared files' row title.</summary>
    public const string SharedTitle = "Anima: shared files";

    /// <summary>The line under that title.</summary>
    public const string SharedBlurb = "The two files every Anima checkpoint draws with. You need them once, whichever checkpoints you use.";

    /// <summary>A shared file's role in a few words (the text encoder is a small language model; the VAE is Qwen-Image's).</summary>
    public static string AboutOf(PictureFileRole role) => role == PictureFileRole.TextEncoder
        ? "Reads the prompt (Qwen3 0.6B)."
        : "Turns the drawing into a picture (the Qwen-Image VAE).";

    /// <summary>
    /// What a download would fetch, in a line: both files, or the text encoder alone when the VAE can be copied from
    /// Qwen-Image-2512's folder (<paramref name="vaeToCopy"/>: that folder holds the pinned file, and Anima's has none).
    /// </summary>
    public static string SizeLine(AnimaLook look, bool vaeToCopy)
    {
        var get = look.ToGet;
        if (get.Count == 0) return $"2 files · {Sizes.Gb(AnimaFiles.Shared.Sum(f => f.Bytes))}";
        var copied = vaeToCopy && get.Contains(PictureFileRole.Vae);
        var bytes = AnimaFiles.Shared.Where(f => get.Contains(f.Role) && !(copied && f.Role == PictureFileRole.Vae)).Sum(f => f.Bytes);
        return copied
            ? bytes == 0
                ? "Nothing to download. DOG.ai copies the VAE from Qwen-Image-2512’s folder, where the same file already is."
                : $"{Sizes.Gb(bytes)} to download. DOG.ai copies the VAE from Qwen-Image-2512’s folder, where the same file already is."
            : $"{(get.Count == 1 ? "1 file" : "2 files")} · {Sizes.Gb(bytes)} to download";
    }

    /// <summary>The Download button's words.</summary>
    public static string DownloadLabel(AnimaLook look, bool vaeToCopy)
    {
        var get = look.ToGet;
        if (vaeToCopy && get.Count == 1 && get[0] == PictureFileRole.Vae) return "Copy the VAE";
        return get.Count == 1 || look.Files.Any(f => f.State == PictureKindFileState.Ready) ? "Download the missing file" : "Download";
    }

    /// <summary>The line under the shared files' name on On this PC › Pictures.</summary>
    public static string StateLine(AnimaLook look) => look.State switch
    {
        "ready" => "Ready: both files are here and are the right ones.",
        "arriving" => "Being downloaded. Its progress is in the downloads button above.",
        "incomplete" => $"Not complete: {VideoDownloads.Join(look.NotReady.Select(f => PictureKindDownloads.TitleOf(f.Role).ToLowerInvariant()))} {(look.NotReady.Count == 1 ? "is" : "are")} missing or not the right file.",
        _ => "Not on this PC.",
    };

    /// <summary>Said when a file in Anima's folder is not the right one: it is deleted first, never downloaded over.</summary>
    public static string WrongLine(AnimaLook look) => look.Wrong.Count == 1
        ? $"{ScreenNames.Value(Path.GetFileName(look.Wrong[0].FullPath))} is in the anima folder but isn’t the right file. {look.Wrong[0].Note}"
        : "Both files in the anima folder aren’t the right files.";

    /// <summary>
    /// Under an Anima checkpoint that cannot draw yet: what is missing (<see cref="AnimaFiles.Missing"/>) and what that
    /// means. After it on the page comes a link to where the files are downloaded, unless a download already brings them
    /// (<see cref="WaitingCanGet"/>).
    /// </summary>
    public static string? Waiting(AnimaLook? look) =>
        look is null || AnimaFiles.Missing(look) is not { } missing ? null : missing + " This checkpoint can’t draw until they’re here.";

    /// <summary>True when the waiting line should point to Get models › Pictures: nothing is on its way yet.</summary>
    public static bool WaitingCanGet(AnimaLook? look) => look is { Ready: false } && look.State != "arriving";

    /// <summary>What deleting the shared files means, for the dialog.</summary>
    public static string DeleteAbout(int checkpoints) =>
        "They don’t go to the Recycle Bin. " +
        (checkpoints == 0 ? "" : checkpoints == 1 ? "Your Anima checkpoint can’t draw until they’re here again. " : $"Your {checkpoints} Anima checkpoints can’t draw until they’re here again. ") +
        "Checkpoints, LoRAs and saved pictures stay. You can download the files again later.";

    /// <summary>Why the shared files may not be deleted now.</summary>
    public const string DeleteWhileDrawing = "A picture is being drawn. Delete when it has finished.";
    public const string DeleteWhileDownloading = "Anima’s shared files are in the download list. Cancel that download first (the downloads button above).";

    /// <summary>After a delete.</summary>
    public const string Deleted = "Deleted Anima’s shared files.";

    /// <summary>After the VAE was copied and nothing was left to download.</summary>
    public const string Copied = "Copied the VAE from Qwen-Image-2512’s folder. Anima’s shared files are ready.";

    /// <summary>When the copy failed (the disk, or the file there is not the pinned one any more).</summary>
    public const string CopyFailed = "DOG.ai couldn’t copy the VAE from Qwen-Image-2512’s folder, so it downloads it instead.";

    // ---- A checkpoint's card ----

    /// <summary>
    /// Under Guidance on any card at guidance 1 or less (M35 step 1: guidance 1 without a turbo checkpoint or turbo LoRA
    /// is a gray blur; negative words do nothing there).
    /// </summary>
    public const string GuidanceOne = "Guidance 1 is for a turbo checkpoint or a turbo LoRA. Without one, pictures come out as a gray blur.";

    /// <summary>Behind its ⓘ.</summary>
    public const string GuidanceOneMore =
        "At guidance 1 the negative prompt does nothing, so the words that hold a picture to a rating don’t work. Only the chat model’s plan keeps a picture to the rating then.";

    /// <summary>Under Steps on a card of <see cref="PictureLevels.DraftFloor"/> steps or fewer: Draft cannot go lower.</summary>
    public static readonly string DraftSame = $"At {PictureLevels.DraftFloor} steps or fewer, {ScreenNames.Name("Draft")} draws the same picture as {ScreenNames.Name("Standard")}.";

    /// <summary>The line under an Anima card's rating words.</summary>
    /// <summary>
    /// Under a person's Looks LoRA that was made for the other kind of checkpoint than the one Settings › Pictures draws
    /// with (M35 step 4). A warning, always visible: the LoRA stays chosen (it is the saved card's), and every picture
    /// drawn with the other kind of checkpoint leaves it out.
    /// </summary>
    public static string LooksLoraOther(LoraFacts? lora) => LoraKinds.IsAnima(lora)
        ? "This LoRA was made for Anima checkpoints. A picture drawn with an SDXL checkpoint leaves it out."
        : "This LoRA was made for SDXL checkpoints. A picture drawn with an Anima checkpoint leaves it out.";

    /// <summary>
    /// Under the Looks box's finder while it holds back LoRAs of the other kind (M35 step 4): which kind it lists, and
    /// what decides that.
    /// </summary>
    public static string LooksLorasListed(bool anima) =>
        $"This list has the LoRAs for {(anima ? "Anima" : "SDXL")} checkpoints, the kind chosen in **Settings › Pictures**.";

    public const string RatingSource ="Anima’s own rating words, from its makers’ page.";

    /// <summary>What an Anima card says in place of the fields it has no use for.</summary>
    public const string CardShared = "An Anima checkpoint draws with Anima’s own text encoder and VAE, so it has no VAE, clip skip or prediction to set.";
}
