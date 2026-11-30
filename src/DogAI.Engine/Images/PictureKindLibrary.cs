using System.Collections.Concurrent;
using System.Security.Cryptography;
using DogAI.Core.Images;
using DogAI.Core.Text;

namespace DogAI.Engine.Images;

/// <summary>
/// Finds and recognises a picture model kind's files (M33 step 2) at the top of its folder inside the image models
/// folder (<c>image\qwen-image</c>). A GGUF file is told by its header's architecture and width; a file the header cannot
/// tell from another model's (Qwen-Image's VAE has the shape of Wan 2.1's) only by its pinned size and SHA-256. Files are
/// opened read only and shared; a result is kept per file and read again only when its size or date changes.
/// </summary>
public static class PictureKindLibrary
{
    private static readonly ConcurrentDictionary<string, (long Size, DateTime Written, PictureKindFileState State, string Note, bool Unusual)> Known =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The kind's folder inside the image models folder.</summary>
    public static string FolderOf(string imageRoot, PictureKind kind) => Path.Combine(imageRoot, kind.Folder);

    /// <summary>
    /// The kind's files as they are now. <paramref name="arriving"/> are the roles a download in the list is still
    /// bringing (M33 step 3): such a file that is not there yet is Arriving, not Missing. Looking creates nothing.
    /// </summary>
    public static PictureKindLook Look(string? imageRoot, PictureKind kind, IReadOnlyCollection<PictureFileRole>? arriving = null)
    {
        if (imageRoot is null) return new PictureKindLook(kind, null, []);
        var folder = FolderOf(imageRoot, kind);
        return new PictureKindLook(kind, imageRoot, [.. kind.Files.Select(f => Find(folder, f, arriving?.Contains(f.Role) == true))]);
    }

    /// <summary>The kinds whose files are all here and right (the ones that may be chosen to draw with).</summary>
    public static IReadOnlyList<PictureModelKind> Ready(string? imageRoot) =>
        imageRoot is null ? [] : [.. PictureKinds.All.Where(k => Look(imageRoot, k).Ready).Select(k => k.Kind)];

    /// <summary>Creates the kind's folder (before a download, or Open folder).</summary>
    public static void Ensure(string imageRoot, PictureKind kind) => Directory.CreateDirectory(FolderOf(imageRoot, kind));

    /// <summary>
    /// Deletes the kind's files: only the names its table gives, and their unfinished downloads (".part",
    /// ".part.segments"). Nothing else in the folder is touched; the folder goes only when it is empty afterwards.
    /// Null, or why a file could not be deleted.
    /// </summary>
    public static string? DeleteSet(string imageRoot, PictureKind kind)
    {
        var folder = FolderOf(imageRoot, kind);
        foreach (var file in kind.Files)
        {
            foreach (var path in new[] { file.FileName, file.FileName + ".part", file.FileName + ".part.segments" }.Select(n => Path.Combine(folder, n)))
            {
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                    Known.TryRemove(path, out _);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return $"Couldn’t delete {ScreenNames.Value(Path.GetFileName(path))}: {e.Message}";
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
        var (state, note, unusual) = Recognise(info, file);
        return new PictureKindFileFound(file.Role, path, state, info.Length, note, unusual);
    }

    /// <summary>What the file is for its role. Never throws.</summary>
    public static (PictureKindFileState State, string Note, bool Unusual) Recognise(FileInfo info, PictureKindFile file)
    {
        if (Known.TryGetValue(info.FullName, out var known) && known.Size == info.Length && known.Written == info.LastWriteTimeUtc)
            return (known.State, known.Note, known.Unusual);
        (PictureKindFileState, string, bool) verdict;
        try
        {
            verdict = Read(info, file);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or NotSupportedException)
        {
            verdict = (PictureKindFileState.Wrong, "Not a readable model file (damaged, or still downloading).", false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // In use by another program: looked at again next time.
            return (PictureKindFileState.Wrong, "DOG.ai couldn’t open this file: " + e.Message, false);
        }
        Known[info.FullName] = (info.Length, info.LastWriteTimeUtc, verdict.Item1, verdict.Item2, verdict.Item3);
        return verdict;
    }

    private static (PictureKindFileState, string, bool) Read(FileInfo info, PictureKindFile file)
    {
        if (!file.Extensions.Contains(info.Extension, StringComparer.OrdinalIgnoreCase))
            return (PictureKindFileState.Wrong, $"This part must be a {string.Join(" or ", file.Extensions)} file.", false);
        if (file.Sign.PinnedOnly)
        {
            if (info.Length != file.Bytes) return (PictureKindFileState.Wrong, "This isn’t the file DOG.ai knows: its size is different.", false);
            using var stream = Open(info, 1 << 20);
            var sha = Convert.ToHexStringLower(SHA256.HashData(stream));
            return PictureKinds.IsPinned(file, info.Length, sha)
                ? (PictureKindFileState.Ready, "The file DOG.ai knows.", false)
                : (PictureKindFileState.Wrong, "This isn’t the file DOG.ai knows: its checksum is different.", false);
        }
        string? problem;
        if (info.Extension.Equals(".gguf", StringComparison.OrdinalIgnoreCase))
        {
            using var stream = Open(info, 1 << 16);
            var header = GgufReader.Read(stream);
            IReadOnlyDictionary<string, long[]>? shapes = null;
            if (file.Sign.GgufTensor is not null)
            {
                stream.Position = 0;
                shapes = GgufReader.TensorShapes(stream);
            }
            problem = PictureKinds.GgufProblem(file, header.Architecture, header.EmbeddingLength, name => shapes?.GetValueOrDefault(name));
        }
        else
        {
            using var stream = Open(info, 4096);
            problem = PictureKinds.SafetensorsProblem(file, SafetensorsHeader.Read(stream));
        }
        if (problem is not null) return (PictureKindFileState.Wrong, problem, false);
        var unusual = info.Length != file.Bytes;
        return (PictureKindFileState.Ready, unusual ? "The right kind of file at another size than the one DOG.ai was tried with." : "The file DOG.ai knows.", unusual);
    }

    private static FileStream Open(FileInfo info, int buffer) =>
        new(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, buffer, FileOptions.SequentialScan);
}
