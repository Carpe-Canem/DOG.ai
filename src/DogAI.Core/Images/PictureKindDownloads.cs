using DogAI.Core.Models;
using DogAI.Core.Text;
using DogAI.Core.Video;

namespace DogAI.Core.Images;

/// <summary>
/// The picture model kinds as downloads (M33 step 3): each kind's files are one set, downloaded together into its own
/// folder inside the image models folder and checked against their pinned SHA-256, as the video model's four are. The
/// words Get models › Pictures and On this PC › Pictures show for them, and whether this PC is offered one.
/// </summary>
public static class PictureKindDownloads
{
    /// <summary>The use case a kind's download carries, so it never becomes a chat-model record.</summary>
    public const string UseCase = "picture-kind";

    /// <summary>
    /// Whether this PC is offered a kind: a graphics card that can hold its smallest plan and reserve once DOG.ai made way
    /// (<see cref="PictureKindMemory.LeastRoomBytes"/>, 15 GB), judged as the video model's offer is (the card's total
    /// less what Windows holds, with half a gigabyte of slack for a card that reports a little under its size). A 16 GB
    /// card is offered; every card under 24 GB is told it was not tried on one that size.
    /// </summary>
    public static bool Offered(PictureKind kind, long? cardBytes) =>
        cardBytes is { } total && total - VideoMemory.WindowsHolds + VideoMemory.CardSizeSlack >= kind.Memory.LeastRoomBytes;

    /// <summary>True when the card would hold the kind with nothing else on it (no plan): 24 GB here.</summary>
    public static bool WholeCard(PictureKind kind, long cardBytes) =>
        cardBytes - VideoMemory.WindowsHolds + VideoMemory.CardSizeSlack >= kind.Memory.WholeCardFreeBytes;

    /// <summary>The line beside the download that says whether it fits, in words.</summary>
    public static string FitText(PictureKind kind, long? cardBytes)
    {
        var memory = kind.Memory;
        var least = $"{(memory.LeastRoomBytes + VideoMemory.WindowsHolds) >> 30} GB";
        if (cardBytes is not { } total)
            return $"Requires an NVIDIA graphics card with {least} or more. No graphics card was found on this PC, so it isn’t offered.";
        if (!Offered(kind, total))
            return $"Requires a graphics card with {least} or more. This one has {Sizes.Gb(total)}.";
        var ram = $"While it draws, it requires {Sizes.Gb(memory.LeastFreeRamBytes)} of free memory (RAM).";
        return WholeCard(kind, total)
            ? $"Fits this PC. DOG.ai sets the chat model aside for each picture. {ram}"
            : $"Fits this PC, but DOG.ai hasn’t been tried on a graphics card of this size ({Sizes.Gb(total)}). Each picture takes longer here and requires {Sizes.Gb(memory.PlanRamBytes)} of free memory (RAM). DOG.ai sets the chat model aside for each picture.";
    }

    /// <summary>A file's role in a few words.</summary>
    public static string TitleOf(PictureFileRole role) => role switch
    {
        PictureFileRole.Model => "Diffusion model",
        PictureFileRole.TextEncoder => "Text encoder",
        _ => "VAE",
    };

    /// <summary>What a file does, in one line.</summary>
    public static string AboutOf(PictureFileRole role) => role switch
    {
        PictureFileRole.Model => "Draws the picture.",
        PictureFileRole.TextEncoder => "Reads the prompt.",
        _ => "Turns the drawing into a picture.",
    };

    /// <summary>A file's state in a word or two, for a list.</summary>
    public static string StatusWord(PictureKindFileState state) => state switch
    {
        PictureKindFileState.Ready => "on this PC",
        PictureKindFileState.Arriving => "downloading",
        PictureKindFileState.Wrong => "a different file is in its place",
        _ => "not on this PC",
    };

    /// <summary>The line under a set's name on On this PC › Pictures.</summary>
    public static string StateLine(PictureKindLook look) => look.State switch
    {
        "ready" => "Ready: all three files are here and are the right ones.",
        "arriving" => "Being downloaded. Its progress is in the downloads button above.",
        "incomplete" => $"Not complete: {VideoDownloads.Join(look.NotReady.Select(f => TitleOf(f.Role).ToLowerInvariant()))} {(look.NotReady.Count == 1 ? "is" : "are")} missing or not the right file.",
        _ => "Not on this PC.",
    };

    /// <summary>The line said when files of the set are in its folder and are not the right ones.</summary>
    public static string WrongLine(PictureKindLook look) => look.Wrong.Count == 1
        ? $"{ScreenNames.Value(Path.GetFileName(look.Wrong[0].FullPath))} is in the {look.Kind.Name} folder but isn’t the right file. {look.Wrong[0].Note}"
        : $"{VideoDownloads.Join(look.Wrong.Select(w => ScreenNames.Value(Path.GetFileName(w.FullPath))))} are in the {look.Kind.Name} folder but aren’t the right files.";

    /// <summary>The Download button's words: "Download", or "Download the missing file" when some of the set is here.</summary>
    public static string DownloadLabel(PictureKindLook look) =>
        look.AnyThere && look.ToDownload.Count is > 0 and var n && n < look.Kind.Files.Count
            ? n == 1 ? "Download the missing file" : $"Download the {n} missing files"
            : "Download";

    /// <summary>
    /// Behind the gated line's ⓘ: the model file can also be put in by hand (the owner has klein 9B's). The row then
    /// offers the other files ("Download the 2 missing files") and the file is checked like a downloaded one.
    /// </summary>
    public static string ByHand(PictureKind kind, string? imageRoot) =>
        $"You can also put {kind.Files.First(f => f.Gated).FileName} into {(imageRoot is null ? "the " + kind.Folder + " folder of the image models folder" : Path.Combine(imageRoot, kind.Folder))} yourself. DOG.ai checks it against the file it was tried with, and offers the other files.";

    /// <summary>The line under a gated set (FLUX.2 klein 9B).</summary>
    public const string GatedNote = "Requires your Hugging Face token. Accept its license on its Hugging Face page first, then add your token under **Connection**.";

    /// <summary>
    /// The line under the Pictures choice while a kind is chosen (M33 step 3; since step 4 <b>Images</b> draws with it,
    /// since step 5 story and chat pictures too). Portraits stay on an SDXL checkpoint (M33 step 5).
    /// </summary>
    /// <param name="checkpoint">The SDXL checkpoint portraits draw with, or null when there is none.</param>
    /// <param name="imagesFollows">
    /// Whether Images draws with this kind now (<see cref="ImagesMemory.Follows"/>). A model picked in Images itself comes
    /// before Settings' choice, so when one is, the line says so and how to pick this one there.
    /// </param>
    public static string WhereUsed(PictureKind kind, string? checkpoint, bool imagesFollows = true) =>
        (imagesFollows
            ? $"**Images**, story pictures and chat pictures use {kind.Name}. "
            : $"Story pictures and chat pictures use {kind.Name}. **Images** uses the model picked there. To use {kind.Name} there too, pick it in the **Model** group. ") +
        (checkpoint is null
            ? "Portraits need an SDXL or Anima checkpoint."
            : $"Portraits use {ScreenNames.Value(checkpoint)}.");
}
