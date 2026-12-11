using System.Collections.Concurrent;
using DogAI.Core.Images;
using DogAI.Core.Video;

namespace DogAI.Engine.Video;

/// <summary>
/// Finds and recognises the files in the video models folder (<c>&lt;models&gt;\video</c>, M20 step 3), in the way
/// <see cref="Images.ImageLibrary"/> does for pictures: each .safetensors file's header and the text encoder's GGUF
/// header are read (opened read only, shared), never the weights; the old pickle formats are listed as refused without
/// being opened. Results are kept per file and read again only when its size or date changes.
/// </summary>
public static class VideoLibrary
{
    private static readonly ConcurrentDictionary<string, (long Size, DateTime Written, VideoFileVerdict Verdict)> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the video models folder and its subfolders when they are missing. Returns the folder.</summary>
    public static string Ensure(string root)
    {
        foreach (var folder in VideoFolders.All) Directory.CreateDirectory(Path.Combine(root, folder));
        return root;
    }

    /// <summary>
    /// What is in the folder: each of the recommended set's four files (ready, missing, arriving or wrong) and every other
    /// model file in the folder and its three subfolders. <paramref name="arriving"/> says which roles a download in the
    /// list is still bringing. A missing folder is simply empty.
    /// </summary>
    public static VideoLook Look(string? root, IReadOnlyCollection<VideoFileRole>? arriving = null) => Look(root, VideoModelKind.Wan22Ti2v5B, arriving);

    /// <summary>
    /// The same for any model kind (M37): the kind's own files, each ready, missing, arriving or wrong. The files of
    /// every other kind are not "other files" either, and the LoRA folder is not looked into (<see cref="VideoLoraLibrary"/>).
    /// </summary>
    public static VideoLook Look(string? root, VideoModelKind kind, IReadOnlyCollection<VideoFileRole>? arriving = null)
    {
        if (root is null) return VideoLook.Nothing(null, kind);
        return Look(root, kind, VideoDownloads.FilesOf(kind), arriving);
    }

    /// <summary>The same against a given list of files: for tests, whose made-up experts cannot have the real ones' first bytes.</summary>
    internal static VideoLook Look(string root, VideoModelKind kind, IReadOnlyList<VideoDownload> set, IReadOnlyCollection<VideoFileRole>? arriving = null)
    {
        // A file another model's set keeps here (the text encoder, while that model has files of its own) counts as that set's.
        var found = set.Select(d => Find(d, kind, set, Path.Combine(root, d.PartName), arriving?.Contains(d.Role) == true) with { Lent = UsedByAnother(root, d, kind) }).ToList();
        // Compared as full paths: the folder may be written another way than Windows spells it (a "/" or a ".." in it).
        return new VideoLook(root, found, Others(root, EverySet(root)), kind);
    }

    /// <summary>The full paths of every model kind's files: none of them is listed as another file.</summary>
    private static HashSet<string> EverySet(string root) =>
        Enum.GetValues<VideoModelKind>().SelectMany(VideoDownloads.FilesOf).Select(d => Path.GetFullPath(Path.Combine(root, d.PartName))).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static VideoFileFound Find(VideoDownload d, VideoModelKind kind, IReadOnlyList<VideoDownload> set, string path, bool arriving)
    {
        var file = new FileInfo(path);
        if (arriving) return new VideoFileFound(d.Role, path, VideoFileStatus.Arriving, file.Exists ? file.Length : 0, "Being downloaded.", Kind: kind);
        if (!file.Exists) return new VideoFileFound(d.Role, path, VideoFileStatus.Missing, 0, "Not on this PC.", Kind: kind);
        var verdict = Recognise(file);
        if (verdict.Kind != VideoFileVerdict.KindFor(d.Role, kind))
        {
            var why = verdict.Kind is VideoFileKind.Unknown or VideoFileKind.OtherWan or VideoFileKind.Refused
                // Said of the 5B's fast decoder as it was before M37 knew the other one by name.
                ? verdict.Note
                : verdict.Kind == VideoFileKind.Wan21FastDecoder && kind == VideoModelKind.Wan22Ti2v5B
                    ? "A fast decoder for 16 channels (another model's). Wan 2.2 needs taew2_2."
                    : $"This is {Article(verdict)}, not {VideoDownloads.TitleOf(d.Role, kind).ToLowerInvariant()}.";
            return new VideoFileFound(d.Role, path, VideoFileStatus.Wrong, file.Length, why, Kind: kind);
        }
        // A file whose header cannot say which file it is (a two-expert kind's experts) is told by its first bytes:
        // only DOG.ai's own two files are used, each under its own name.
        if (d.HeadSha256 is { } head && HeadOf(file) is var read && !string.Equals(read, head, StringComparison.OrdinalIgnoreCase))
        {
            var swapped = set.FirstOrDefault(o => o != d && string.Equals(o.HeadSha256, read, StringComparison.OrdinalIgnoreCase));
            var why = swapped is not null
                ? $"This is {VideoDownloads.TitleOf(swapped.Role, kind).ToLowerInvariant()} under {VideoDownloads.TitleOf(d.Role, kind).ToLowerInvariant()}’s name. The two would be swapped, so DOG.ai doesn’t use it."
                : read is null
                    ? "DOG.ai couldn’t read this file."
                    : "A model of Wan 2.2 I2V 14B that isn’t the one DOG.ai downloads. Nothing in such a file says whether it’s the high-noise or the low-noise one, so DOG.ai uses only its own two.";
            return new VideoFileFound(d.Role, path, VideoFileStatus.Wrong, file.Length, why, Kind: kind);
        }
        var unusual = file.Length != d.Bytes;
        return new VideoFileFound(d.Role, path, VideoFileStatus.Ready, file.Length,
            unusual ? verdict.Note + " This file isn’t the size of the recommended one. It may work, but DOG.ai hasn’t tried it." : verdict.Note, unusual, kind);
    }

    private static readonly ConcurrentDictionary<string, (long Size, DateTime Written, string? Head)> Heads = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The SHA-256 of a file's first <see cref="VideoDownload.HeadLength"/> bytes, in small hex letters, kept per file
    /// until its size or date changes; null when it cannot be read. Four megabytes: nothing to wait for.
    /// </summary>
    public static string? HeadOf(FileInfo file)
    {
        if (Heads.TryGetValue(file.FullName, out var known) && known.Size == file.Length && known.Written == file.LastWriteTimeUtc) return known.Head;
        string? head;
        try
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            var buffer = new byte[VideoDownload.HeadLength];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            head = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(buffer.AsSpan(0, read)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        Heads[file.FullName] = (file.Length, file.LastWriteTimeUtc, head);
        return head;
    }

    private static string Article(VideoFileVerdict v) => v.Kind switch
    {
        VideoFileKind.Wan22Model => "the model",
        VideoFileKind.Wan22Vae => "Wan 2.2's own decoder",
        VideoFileKind.Umt5Encoder => "the text encoder",
        VideoFileKind.Wan22FastDecoder => "the fast decoder",
        VideoFileKind.Wan22I2vExpert => "a model of Wan 2.2 I2V 14B",
        VideoFileKind.Wan21FastDecoder => "the fast decoder for 16 channels (taew2_1)",
        VideoFileKind.Gemma3Encoder => "Gemma 3 12B, LTX-2.3’s text encoder",
        VideoFileKind.LtxCheckpoint => "an LTX-2.3 checkpoint",
        _ => "another file",
    };

    /// <summary>Every model file in the video folder (top and its three subfolders) that is not one of the four.</summary>
    private static List<VideoOtherFile> Others(string root, HashSet<string> four)
    {
        var result = new List<VideoOtherFile>();
        if (!Directory.Exists(root)) return result;
        foreach (var path in Files(root, recursive: false)) Add("", root, path);
        foreach (var folder in VideoFolders.All)
        {
            var dir = Path.Combine(root, folder);
            if (!Directory.Exists(dir)) continue;
            foreach (var path in Files(dir, recursive: true)) Add(folder, dir, path);
        }
        return [.. result.OrderBy(f => f.Folder, StringComparer.Ordinal).ThenBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)];

        void Add(string folder, string dir, string path)
        {
            if (four.Contains(Path.GetFullPath(path))) return;
            var info = new FileInfo(path);
            result.Add(new VideoOtherFile(folder, Path.GetRelativePath(dir, path).Replace('\\', '/'), path, info.Length, Recognise(info)));
        }
    }

    /// <summary>Model files only: what the engine could be given, and the formats DOG.ai refuses (listed, never opened).</summary>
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
            }).Where(f => VideoModel.IsOpenable(f) || ImageFileRecognizer.RefusedExtensions.Contains(Path.GetExtension(f))).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>What the file is, by its header. Never throws, and never opens a refused format.</summary>
    public static VideoFileVerdict Recognise(FileInfo file)
    {
        if (ImageFileRecognizer.RefusedExtensions.Contains(file.Extension))
            return new VideoFileVerdict(VideoFileKind.Refused, ImageFileRecognizer.RefusedNote);
        if (!VideoModel.IsOpenable(file.Name))
            return new VideoFileVerdict(VideoFileKind.Unknown, "Not a .safetensors or .gguf file.");
        if (Known.TryGetValue(file.FullName, out var known) && known.Size == file.Length && known.Written == file.LastWriteTimeUtc)
            return known.Verdict;
        VideoFileVerdict verdict;
        try
        {
            if (file.Extension.Equals(".gguf", StringComparison.OrdinalIgnoreCase))
            {
                using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
                var info = GgufReader.Read(stream);
                if (string.Equals(info.Architecture, "wan", StringComparison.OrdinalIgnoreCase))
                {
                    // A Wan model as GGUF (M37): what it is stands in its tensor list, read from the start again.
                    stream.Position = 0;
                    verdict = VideoFileRecognizer.ClassifyWanGguf(GgufReader.TensorShapes(stream));
                }
                else verdict = VideoFileRecognizer.ClassifyGguf(info.Architecture, info.EmbeddingLength, info.Name, info.BaseName, file.Name);
            }
            else
            {
                using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
                verdict = VideoFileRecognizer.Classify(SafetensorsHeader.Read(stream));
            }
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or NotSupportedException)
        {
            verdict = new VideoFileVerdict(VideoFileKind.Unknown, "Not a readable model file (damaged, or still downloading).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // In use by another program: try again on the next look.
            return new VideoFileVerdict(VideoFileKind.Unknown, "DOG.ai couldn’t open this file: " + e.Message);
        }
        Known[file.FullName] = (file.Length, file.LastWriteTimeUtc, verdict);
        return verdict;
    }

    /// <summary>
    /// Deletes the recommended set's four files from the folder (and any unfinished download of them), nothing else.
    /// Returns what could not be deleted, in words, or null.
    /// </summary>
    public static string? DeleteModel(string root) => DeleteModel(root, VideoModelKind.Wan22Ti2v5B);

    /// <summary>
    /// The same for any model kind (M37). A file that another kind uses too (the text encoder) stays while one of
    /// that kind's own files is there.
    /// </summary>
    public static string? DeleteModel(string root, VideoModelKind kind)
    {
        var problems = new List<string>();
        foreach (var d in VideoDownloads.FilesOf(kind))
        {
            if (UsedByAnother(root, d, kind)) continue;
            var path = Path.Combine(root, d.PartName);
            foreach (var p in new[] { path, path + ".part", path + ".part.segments" })
            {
                try
                {
                    if (File.Exists(p)) File.Delete(p);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"{d.FileName}: {e.Message}");
                }
            }
            Known.TryRemove(path, out _);
        }
        return problems.Count == 0 ? null : "Couldn’t delete " + string.Join("; ", problems);
    }

    /// <summary>True when another kind names this file too and has one of its own files on this PC.</summary>
    private static bool UsedByAnother(string root, VideoDownload file, VideoModelKind kind) =>
        Enum.GetValues<VideoModelKind>().Where(k => k != kind).Any(other =>
        {
            var set = VideoDownloads.FilesOf(other);
            return set.Any(o => string.Equals(o.PartName, file.PartName, StringComparison.OrdinalIgnoreCase))
                && set.Any(o => !string.Equals(o.PartName, file.PartName, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(root, o.PartName)));
        });

    /// <summary>Deletes one other file in the video folder; refuses anything outside it. Returns why it failed, or null.</summary>
    public static string? DeleteOther(string root, string fullPath)
    {
        var folder = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(fullPath);
        if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return "That file isn’t in the video models folder.";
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
