using DogAI.Core.Images;

namespace DogAI.Engine.Images;

/// <summary>
/// Finds Anima's two shared files (M35) at the top of their own folder inside the image models folder
/// (<c>image\anima</c>). The text encoder is told by its header; the VAE, whose header names no model, only as the pinned
/// file (its SHA-256 read once per size and date: call <see cref="Look"/> off the page's thread). Files are opened read
/// only and shared; looking creates nothing.
/// </summary>
public static class AnimaLibrary
{
    /// <summary>The shared files' folder inside the image models folder.</summary>
    public static string FolderOf(string imageRoot) => Path.Combine(imageRoot, AnimaFiles.Folder);

    /// <summary>
    /// The shared files as they are now. <paramref name="arriving"/> are the roles a download in the list is still
    /// bringing: such a file that is not there yet is Arriving, not Missing.
    /// </summary>
    public static AnimaLook Look(string? imageRoot, IReadOnlyCollection<PictureFileRole>? arriving = null)
    {
        if (imageRoot is null) return new AnimaLook(null, []);
        var folder = FolderOf(imageRoot);
        return new AnimaLook(imageRoot, [.. AnimaFiles.Shared.Select(f => Find(folder, f, arriving?.Contains(f.Role) == true))]);
    }

    /// <summary>Creates the folder (before a download or a copy, or Open folder).</summary>
    public static void Ensure(string imageRoot) => Directory.CreateDirectory(FolderOf(imageRoot));

    /// <summary>
    /// Copies the VAE from Qwen-Image-2512's folder when the pinned file is there and Anima's folder has none: it is the
    /// same file byte for byte, so nothing needs downloading for it. The copy is written beside its place and moved in
    /// one step, then read back as the pinned file. True when Anima's folder holds the pinned VAE afterwards.
    /// </summary>
    public static bool CopyVae(string imageRoot)
    {
        var vae = AnimaFiles.Vae;
        var target = new FileInfo(Path.Combine(FolderOf(imageRoot), vae.FileName));
        if (target.Exists) return PictureKindLibrary.Recognise(target, vae).State == PictureKindFileState.Ready;
        var source = new FileInfo(Path.Combine(PictureKindLibrary.FolderOf(imageRoot, PictureKinds.QwenImage), vae.FileName));
        if (!source.Exists || PictureKindLibrary.Recognise(source, vae).State != PictureKindFileState.Ready) return false;
        var part = target.FullName + ".copy";
        try
        {
            Ensure(imageRoot);
            File.Copy(source.FullName, part, overwrite: true);
            File.Move(part, target.FullName);
            target.Refresh();
            if (PictureKindLibrary.Recognise(target, vae).State == PictureKindFileState.Ready) return true;
            File.Delete(target.FullName);
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { if (File.Exists(part)) File.Delete(part); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    /// <summary>
    /// Deletes the two shared files: only their own names and what an unfinished download or copy left beside them.
    /// The folder goes only when it is empty afterwards. Null, or why a file could not be deleted.
    /// </summary>
    public static string? Delete(string imageRoot)
    {
        var folder = FolderOf(imageRoot);
        foreach (var file in AnimaFiles.Shared)
        {
            foreach (var path in new[] { "", ".part", ".part.segments", ".copy" }.Select(end => Path.Combine(folder, file.FileName + end)))
            {
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return $"Couldn’t delete {Path.GetFileName(path)}: {e.Message}";
                }
            }
        }
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An empty folder left behind is harmless.
        }
        return null;
    }

    private static PictureKindFileFound Find(string folder, PictureKindFile file, bool arriving)
    {
        var path = Path.Combine(folder, file.FileName);
        var info = new FileInfo(path);
        if (!info.Exists) return arriving
            ? new PictureKindFileFound(file.Role, path, PictureKindFileState.Arriving, 0, "Being downloaded.")
            : new PictureKindFileFound(file.Role, path, PictureKindFileState.Missing, 0, "Not on this PC.");
        var (state, note, unusual) = PictureKindLibrary.Recognise(info, file);
        return new PictureKindFileFound(file.Role, path, state, info.Length, note, unusual);
    }
}
