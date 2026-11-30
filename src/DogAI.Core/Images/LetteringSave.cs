using System.Globalization;

namespace DogAI.Core.Images;

/// <summary>
/// Saving a lettered picture (M34 step 4). The lettering is baked into a copy only for <b>Save as a file…</b> and the
/// story exports (HTML, EPUB); the kept picture is never changed, so it still redraws byte for byte. The copy is made in
/// the page, with the same drawing the screen uses (lettering.js <c>bake</c>), and held in memory until it is written.
/// The owner's choices (2026-11-30): a lettered picture is saved as PNG, so the letters stay crisp and the picture is not
/// compressed a second time; the clean WebP stays on offer beside it (<b>Save without lettering…</b>); a picture with no
/// lettering is saved exactly as before.
/// </summary>
public static class LetteringSave
{
    public const string SaveName = "Save as a file…";
    public const string CleanName = "Save without lettering…";

    public const string PngType = "image/png";
    public const string JpegType = "image/jpeg";

    /// <summary>The quality an EPUB's pictures are written at (as before M34: JPEG, which every e-reader shows).</summary>
    public const double EpubJpegQuality = 0.92;

    public const string WebpFilter = "WebP picture (*.webp)|*.webp";
    public const string PngFilter = "PNG picture (*.png)|*.png";

    /// <summary>Whether a layer has anything to bake in.</summary>
    public static bool Bakes(Lettering? layer) => layer is { Pieces.Count: > 0 };

    /// <summary>The name a clean picture is offered under: "picture-123.webp", as before M34.</summary>
    public static string CleanFileName(long seed) => $"picture-{seed.ToString(CultureInfo.InvariantCulture)}.webp";

    /// <summary>The name a lettered picture is offered under: "picture-123-lettered.png".</summary>
    public static string LetteredFileName(long seed) => $"picture-{seed.ToString(CultureInfo.InvariantCulture)}-lettered.png";

    /// <summary>The title of <b>Save as a file…</b>: what it writes.</summary>
    public static string SaveTitle(bool lettered) =>
        lettered ? "Save this picture with its lettering as a PNG file" : "Save this picture as a WebP file";

    public const string CleanTitle = "Save the picture alone, without its lettering, as a WebP file";
}
