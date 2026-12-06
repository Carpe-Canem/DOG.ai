using DogAI.Core.Images;

namespace DogAI.Tests;

/// <summary>
/// For tests written before M35 step 3, which draw with SDXL checkpoints only: the questions every screen now asks with
/// a checkpoint's kind (what its file's header says), answered "SDXL".
/// </summary>
internal static class TestCheckpoints
{
    /// <summary>What a recognised SDXL checkpoint's file says.</summary>
    public static ImageFileVerdict Sdxl { get; } = new(ImageFileKind.Checkpoint, "SDXL checkpoint", ImageFamily.Illustrious);

    /// <summary>What an Anima checkpoint's file says (a made-up verdict, as <c>AnimaFiles.Checkpoint</c> gives one).</summary>
    public static ImageFileVerdict Anima { get; } = new(ImageFileKind.Checkpoint, "Anima checkpoint", ImageFamily.Anima, Anima: AnimaVariant.Base);

    /// <summary>The chosen checkpoint among installed SDXL ones.</summary>
    public static string? ChosenAmong(this ImageModelCatalog catalog, IReadOnlyList<string> installed) =>
        catalog.ChosenAmong(installed, _ => false, sharedReady: true);

    /// <summary>A picture maker's draw with an SDXL checkpoint.</summary>
    public static Task<PictureTry> DrawAsync(this PictureTries tries, string imageRoot, string checkpoint, CheckpointSettings settings, ImageRequest @base,
        PictureQuality quality, PictureShape shape, PictureSize size, string? moment, TagNotes notes, IProgress<ImageProgress>? progress = null,
        CancellationToken ct = default, double scale = PictureLevels.FineScale, PicturePlace? place = null) =>
        tries.DrawAsync(imageRoot, checkpoint, Sdxl, settings, @base, quality, shape, size, moment, notes, progress, ct, scale, place);
}
