using DogAI.Core;

namespace DogAI.Hub;

/// <summary>
/// Removing DOG.ai's own copy of an engine (asked for by the owner, 2026-11-30): only folders inside this data folder are
/// touched, never a program found elsewhere (winget's llama-server, or one named by a DOGAI_* variable for a check). Each
/// engine's folder goes with what its install leaves beside it in the data folder (the download it keeps to pick up an
/// interrupted install, and the staging folders of a swap).
/// </summary>
public static class EngineRemoval
{
    /// <summary>How much a folder holds, files in its subfolders included (but not those of the folders kept).</summary>
    public static long Bytes(string folder, IReadOnlyCollection<string>? keep = null)
    {
        if (!Directory.Exists(folder)) return 0;
        long total = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)) total += new FileInfo(file).Length;
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                if (keep?.Contains(Path.GetFileName(dir), StringComparer.OrdinalIgnoreCase) == true) continue;
                foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) total += new FileInfo(file).Length;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return total;
    }

    /// <summary>
    /// Deletes a folder, keeping the subfolders named in <paramref name="keep"/> (the chat engine's folder holds the picture
    /// and voice engines), and deletes each leftover folder whole. Refuses a folder outside <paramref name="root"/>.
    /// Returns why it failed, in words, or null.
    /// </summary>
    public static string? Remove(AppPaths paths, string folder, IReadOnlyCollection<string> keep, params string[] leftovers)
    {
        var root = Path.GetFullPath(paths.Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var f in leftovers.Prepend(folder))
            if (!Path.GetFullPath(f).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return "That engine isn’t in DOG.ai’s data folder, so DOG.ai leaves it alone.";
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)) File.Delete(file);
                foreach (var dir in Directory.EnumerateDirectories(folder))
                    if (!keep.Contains(Path.GetFileName(dir), StringComparer.OrdinalIgnoreCase)) Directory.Delete(dir, recursive: true);
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
            foreach (var leftover in leftovers)
                if (Directory.Exists(leftover)) Directory.Delete(leftover, recursive: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "Some of its files couldn’t be deleted: " + e.Message + " If it’s running, try again in a moment.";
        }
    }
}
