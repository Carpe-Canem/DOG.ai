using System.Collections.Concurrent;
using DogAI.Core.Images;
using DogAI.Core.Video;

namespace DogAI.Engine.Video;

/// <summary>
/// Finds and recognises the files in the video LoRA folder (the video models folder's <c>loras</c>; M37), as
/// <see cref="VideoLibrary"/> does for a model's files: each .safetensors file's header is read (opened read only,
/// shared), never its weights; the old pickle formats are listed as refused without being opened. Results are kept
/// per file and read again only when its size or date changes. Looking creates nothing.
/// </summary>
public static class VideoLoraLibrary
{
    private static readonly ConcurrentDictionary<string, (long Size, DateTime Written, VideoLoraVerdict Verdict)> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The LoRA folder under the video models folder, created when it is missing.</summary>
    public static string Ensure(string root)
    {
        var folder = VideoFolders.LoraFolder(root);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// Every LoRA-like file in the folder and its subfolders, each with what its header says it is for, by path.
    /// A missing folder is simply empty.
    /// </summary>
    public static IReadOnlyList<VideoLoraFile> Look(string? root)
    {
        if (root is null) return [];
        var folder = VideoFolders.LoraFolder(root);
        if (!Directory.Exists(folder)) return [];
        List<string> paths;
        try
        {
            paths = Directory.EnumerateFiles(folder, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
                MaxRecursionDepth = 4,
            }).Where(f => f.EndsWith(VideoLoras.Extension, StringComparison.OrdinalIgnoreCase) || ImageFileRecognizer.RefusedExtensions.Contains(Path.GetExtension(f))).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
        var files = new List<VideoLoraFile>();
        foreach (var path in paths)
        {
            var info = new FileInfo(path);
            files.Add(new VideoLoraFile(Path.GetRelativePath(folder, path).Replace('\\', '/'), path, info.Length, info.LastWriteTimeUtc, Recognise(info)));
        }
        return [.. files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>What the file is for, by its header. Never throws, and never opens a refused format.</summary>
    public static VideoLoraVerdict Recognise(FileInfo file)
    {
        if (ImageFileRecognizer.RefusedExtensions.Contains(file.Extension))
            return new VideoLoraVerdict(VideoLoraKind.Unusable, ImageFileRecognizer.RefusedNote);
        if (!file.Name.EndsWith(VideoLoras.Extension, StringComparison.OrdinalIgnoreCase))
            return new VideoLoraVerdict(VideoLoraKind.Unusable, "Not a .safetensors file.");
        if (Known.TryGetValue(file.FullName, out var known) && known.Size == file.Length && known.Written == file.LastWriteTimeUtc)
            return known.Verdict;
        VideoLoraVerdict verdict;
        try
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
            verdict = VideoLoraRecognizer.Classify(SafetensorsHeader.Read(stream));
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or NotSupportedException)
        {
            verdict = new VideoLoraVerdict(VideoLoraKind.Unusable, "Not a readable LoRA file (damaged, or still being copied).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // In use by another program: try again on the next look.
            return new VideoLoraVerdict(VideoLoraKind.Unusable, "DOG.ai couldn’t open this file: " + e.Message);
        }
        Known[file.FullName] = (file.Length, file.LastWriteTimeUtc, verdict);
        return verdict;
    }

    /// <summary>
    /// Deletes one file of the LoRA folder, named by its path inside it; refuses anything that could leave the folder
    /// or is not a LoRA-like file. Returns why it failed, or null. The owner's note on it is the caller's to forget
    /// (<see cref="VideoLoraCatalog.ForgetAsync"/>).
    /// </summary>
    public static string? Delete(string root, string lora)
    {
        var relative = ImageModelCatalog.Normalise(lora);
        if (!ImageRequest.IsSafeRelativePath(relative)) return "That file isn’t in the video LoRA folder.";
        var folder = Path.GetFullPath(VideoFolders.LoraFolder(root)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return "That file isn’t in the video LoRA folder.";
        if (!path.EndsWith(VideoLoras.Extension, StringComparison.OrdinalIgnoreCase) && !ImageFileRecognizer.RefusedExtensions.Contains(Path.GetExtension(path)))
            return "That isn’t a LoRA file.";
        try
        {
            if (File.Exists(path)) File.Delete(path);
            Known.TryRemove(path, out _);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"Couldn’t delete {Path.GetFileName(path)}: {e.Message}";
        }
    }
}
