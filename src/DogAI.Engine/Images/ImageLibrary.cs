using System.Collections.Concurrent;
using DogAI.Core.Images;

namespace DogAI.Engine.Images;

/// <summary>One file in the image models folder and what it is.</summary>
/// <param name="Folder">The subfolder it is in ("checkpoints", "loras"…), or "" for the image folder itself.</param>
/// <param name="RelativePath">Its path inside that subfolder, with forward slashes.</param>
/// <param name="Misplaced">The folder it belongs in, when it is in another one (sd-server reads LoRAs only from the loras folder).</param>
public sealed record ImageFile(string Folder, string RelativePath, string FullPath, long SizeBytes, ImageFileVerdict Verdict, string? Misplaced)
{
    public string Name => Path.GetFileNameWithoutExtension(RelativePath);
    public ImageFileKind Kind => Verdict.Kind;

    /// <summary>
    /// Usable from where it is: the right kind in the right folder. An upscaler must also sit at the top of its folder
    /// (the picture engine does not look inside its subfolders).
    /// </summary>
    /// <remarks>
    /// An Anima checkpoint (M35) is usable as a file; whether it can draw now also depends on Anima's two shared files:
    /// every list of checkpoints goes through <see cref="CheckpointChoices"/>, which knows.
    /// </remarks>
    public bool Usable => Misplaced is null &&
        (Kind is ImageFileKind.Checkpoint or ImageFileKind.Lora or ImageFileKind.Vae || (Kind == ImageFileKind.Upscaler && !RelativePath.Contains('/')));
}

/// <summary>
/// Finds and recognises the files in the image models folder. Reads only each .safetensors file's header (opened
/// read-only, shared), never the weights; old pickle formats are listed as refused without being opened. Results are
/// kept per file and read again only when the file's size or date changes.
/// </summary>
public static class ImageLibrary
{
    private static readonly ConcurrentDictionary<string, (long Size, DateTime Written, ImageFileVerdict Verdict)> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the image models folder and its subfolders when they are missing. Returns the folder.</summary>
    public static string Ensure(string root)
    {
        foreach (var folder in ImageFolders.All) Directory.CreateDirectory(Path.Combine(root, folder));
        return root;
    }

    /// <summary>Every model file in the image folder and its subfolders. Missing folders are simply empty.</summary>
    public static IReadOnlyList<ImageFile> Scan(string? root)
    {
        var result = new List<ImageFile>();
        if (root is null || !Directory.Exists(root)) return result;
        foreach (var file in Files(root, recursive: false)) result.Add(Read(root, "", file));
        foreach (var folder in ImageFolders.All)
        {
            var dir = Path.Combine(root, folder);
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Files(dir, recursive: true)) result.Add(Read(dir, folder, file));
        }
        return result.OrderBy(f => f.Folder, StringComparer.Ordinal).ThenBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static IEnumerable<string> Files(string dir, bool recursive)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*", new EnumerationOptions
            {
                RecurseSubdirectories = recursive,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
                MaxRecursionDepth = 4,
            }).Where(f => ImageFileRecognizer.IsModelFile(f)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static ImageFile Read(string dir, string folder, string path)
    {
        var info = new FileInfo(path);
        var relative = Path.GetRelativePath(dir, path).Replace('\\', '/');
        var verdict = Recognise(info);
        var home = ImageFolders.For(verdict.Kind);
        var misplaced = home is not null && !string.Equals(home, folder, StringComparison.OrdinalIgnoreCase) ? home : null;
        return new ImageFile(folder, relative, path, info.Length, verdict, misplaced);
    }

    /// <summary>
    /// The upscaler files Upscale can use: ESRGAN .safetensors files at the top of the upscalers folder (the picture
    /// engine does not look inside its subfolders).
    /// </summary>
    public static IReadOnlyList<ImageFile> Upscalers(IEnumerable<ImageFile> files) =>
        [.. files.Where(f => f.Kind == ImageFileKind.Upscaler && f.Usable && string.Equals(f.Folder, ImageFolders.Upscalers, StringComparison.OrdinalIgnoreCase))];

    /// <summary>
    /// Why the picture engine must not be pointed at this upscalers folder, in words for the owner, or null when it may.
    /// The engine opens every .safetensors, .pth and .gguf file at the top of the folder it is given (seen in the M16
    /// step 5 trial: each time it lists what it can do), and DOG.ai lets no program open the old pickle formats. So a
    /// folder holding one is not handed over at all.
    /// </summary>
    public static string? UpscalerFolderProblem(string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return "There’s no upscalers folder yet.";
        try
        {
            var refused = Directory.EnumerateFiles(folder)
                .Where(f => ImageFileRecognizer.RefusedExtensions.Contains(Path.GetExtension(f)))
                .Select(Path.GetFileName)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return refused.Count == 0 ? null
                : $"Move {refused[0]}{(refused.Count > 1 ? $" and {refused.Count - 1} more like it" : "")} out of the upscalers folder first. " +
                  "The picture engine opens every file at the top of that folder, and DOG.ai doesn’t let it open old .pth-style files, because they can carry program code.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "The upscalers folder couldn’t be read: " + e.Message;
        }
    }

    /// <summary>
    /// Deletes one file of the image models folder (a checkpoint, a LoRA, a VAE, an upscaler or a file DOG.ai cannot use),
    /// with what a download of it left beside it (<c>.part</c>, <c>.part.segments</c>). Refuses anything outside the image
    /// folder, and the folders of picture models that write words (each is deleted whole, <see cref="PictureKindLibrary.DeleteSet"/>).
    /// Returns why it failed, in words, or null.
    /// </summary>
    public static string? DeleteFile(string root, string fullPath)
    {
        string folder, path;
        try
        {
            folder = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            path = Path.GetFullPath(fullPath);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return "That file isn’t in the image models folder.";
        }
        if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return "That file isn’t in the image models folder.";
        if (PictureKinds.All.Any(k => path.StartsWith(Path.Combine(folder, k.Folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            return "That file belongs to a picture model that writes words. Delete that model whole.";
        if (!ImageFileRecognizer.IsModelFile(path)) return "That isn’t a model file.";
        try
        {
            foreach (var p in new[] { path, path + ".part", path + ".part.segments" })
                if (File.Exists(p)) File.Delete(p);
            Known.TryRemove(path, out _);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"Couldn’t delete {Path.GetFileName(path)}: {e.Message}";
        }
    }

    /// <summary>A GGUF file's tensors, or null when its header cannot be read (the file is then only said to be a GGUF file).</summary>
    private static IReadOnlyDictionary<string, long[]>? GgufTensors(Stream stream)
    {
        try { return GgufReader.TensorShapes(stream); }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or NotSupportedException or OverflowException or ArgumentException) { return null; }
    }

    /// <summary>What the file is. Never throws: a file that cannot be read is said to be unusable, with why.</summary>
    public static ImageFileVerdict Recognise(FileInfo file)
    {
        if (ImageFileRecognizer.RefusedExtensions.Contains(file.Extension))
            return new ImageFileVerdict(ImageFileKind.Refused, ImageFileRecognizer.RefusedNote);
        if (Known.TryGetValue(file.FullName, out var known) && known.Size == file.Length && known.Written == file.LastWriteTimeUtc)
            return known.Verdict;
        ImageFileVerdict verdict;
        try
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
            // A .gguf is never drawn with from this folder (M35 step 3): only its list of tensors is read, to say what it is.
            verdict = ImageFileRecognizer.IsGguf(file.Name)
                ? ImageFileRecognizer.Gguf(GgufTensors(stream))
                : ImageFileRecognizer.Classify(SafetensorsHeader.Read(stream), file.Name);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException)
        {
            verdict = new ImageFileVerdict(ImageFileKind.Unusable, "Not a readable safetensors file (damaged, or still downloading).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // In use by another program, for example a browser still saving it: try again on the next look.
            return new ImageFileVerdict(ImageFileKind.Unusable, "DOG.ai couldn’t open this file: " + e.Message);
        }
        Known[file.FullName] = (file.Length, file.LastWriteTimeUtc, verdict);
        return verdict;
    }
}
