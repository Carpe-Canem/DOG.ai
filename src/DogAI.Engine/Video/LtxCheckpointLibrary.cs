using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using DogAI.Core.Images;
using DogAI.Core.Video;

namespace DogAI.Engine.Video;

/// <summary>A file in the video checkpoints folder as found (M38).</summary>
/// <param name="Path">Its path inside the checkpoints folder, with forward slashes.</param>
/// <param name="Copy">Where DOG.ai's copy of it stands; <see cref="LtxCopyState.Missing"/> for a file that is not usable.</param>
public sealed record LtxCheckpointFile(string Path, string FullPath, long Size, DateTime Written, LtxCheckpointVerdict Verdict, LtxCopyState Copy);

/// <summary>How far a copy is.</summary>
/// <param name="Checking">False while the checkpoint is copied, true while the copy is read back and checked.</param>
public sealed record LtxCopyProgress(bool Checking, long Done, long Total);

/// <summary>
/// The video checkpoints folder (<c>&lt;models&gt;\video\checkpoints</c>; M38): LTX-2.3 checkpoints the owner adds, read
/// by header only (opened read only, shared; the old pickle formats listed and never opened), and DOG.ai's copy of each
/// without its sound parts (<see cref="LtxCheckpoints"/>). A copy is the checkpoint's own header written anew without
/// those tensors and every other tensor's bytes as they are, nothing converted; it is written to a <c>.part</c> file,
/// read back and checked, and only then given its name and its stamp. One copy is made at a time. The sound parts go the
/// same way into a file of their own beside the copy (M40: <see cref="EnsureSoundAsync"/>), which only a clip with sound
/// is made with.
/// </summary>
public static class LtxCheckpointLibrary
{
    private static readonly ConcurrentDictionary<string, (long Size, DateTime Written, LtxCheckpointVerdict Verdict)> Known = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Copying = new(1, 1);

    /// <summary>Who writes a checkpoint's copy or sound file, by the copy's path: the two are never written twice at once.</summary>
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> ByCheckpoint = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The bytes read and written at a time.</summary>
    private const int Chunk = 16 << 20;

    /// <summary>Every checkpoint-like file in the folder and its subfolders (never DOG.ai's own copies), each with what its header says, by path.</summary>
    public static IReadOnlyList<LtxCheckpointFile> Look(string? root)
    {
        if (root is null) return [];
        var folder = VideoFolders.CheckpointFolder(root);
        if (!Directory.Exists(folder)) return [];
        List<string> paths;
        try
        {
            paths = Checkpoints(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
        var files = new List<LtxCheckpointFile>();
        foreach (var path in paths)
        {
            var relative = System.IO.Path.GetRelativePath(folder, path).Replace('\\', '/');
            // DOG.ai's copies (and any folder whose name starts with a dot) are never checkpoints: a copy would be copied again.
            if (relative.Split('/').Any(part => part.StartsWith('.'))) continue;
            try
            {
                var info = new FileInfo(path);
                var verdict = Recognise(info);
                var copy = verdict.Usable ? LtxCheckpoints.StateOf(path, LtxCheckpoints.CopyPath(root, relative)) : LtxCopyState.Missing;
                files.Add(new LtxCheckpointFile(relative, path, info.Length, info.LastWriteTimeUtc, verdict, copy));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Gone between the folder's listing and its reading (deleted or moved meanwhile): not listed.
            }
        }
        return [.. files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The checkpoint-like files in the folder, by full path; throws when the folder cannot be read.</summary>
    private static List<string> Checkpoints(string folder) => [.. Directory.EnumerateFiles(folder, "*", new EnumerationOptions
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        MaxRecursionDepth = 4,
    }).Where(f => VideoModel.IsOpenable(f) || ImageFileRecognizer.RefusedExtensions.Contains(System.IO.Path.GetExtension(f)))];

    /// <summary>What the file is, by its header. Never throws, and never opens a refused format.</summary>
    public static LtxCheckpointVerdict Recognise(FileInfo file)
    {
        if (ImageFileRecognizer.RefusedExtensions.Contains(file.Extension)) return new(false, ImageFileRecognizer.RefusedNote);
        if (!file.Name.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase)) return new(false, "DOG.ai takes LTX-2.3 checkpoints as .safetensors files.");
        if (Known.TryGetValue(file.FullName, out var known) && known.Size == file.Length && known.Written == file.LastWriteTimeUtc) return known.Verdict;
        LtxCheckpointVerdict verdict;
        try
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
            verdict = LtxCheckpoints.Classify(SafetensorsHeader.Read(stream)) ?? new(false, "Not an LTX-2.3 checkpoint.");
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or NotSupportedException)
        {
            verdict = new(false, "Not a readable checkpoint (damaged, or still being copied).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(false, "DOG.ai couldn’t open this file: " + e.Message);
        }
        Known[file.FullName] = (file.Length, file.LastWriteTimeUtc, verdict);
        return verdict;
    }

    private static readonly ConcurrentDictionary<string, (long Size, DateTime Written, long? Bytes)> CopySizes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// How large DOG.ai's copy of this checkpoint will be (M38 step 4: said before a copy starts), worked out from its
    /// header alone, as the copy is: the header written anew and every tensor, the sound parts in a file of their own. Null for a file that
    /// is not a readable checkpoint. Kept per file until its size or date changes.
    /// </summary>
    public static long? CopyBytes(FileInfo file)
    {
        // Read afresh: the file may have gone since the page listed it (deleted a moment ago), and a gone file has no length.
        file.Refresh();
        if (!file.Exists) return null;
        if (CopySizes.TryGetValue(file.FullName, out var known) && known.Size == file.Length && known.Written == file.LastWriteTimeUtc) return known.Bytes;
        long? bytes;
        try
        {
            using var stream = Open(file.FullName);
            bytes = ReadPlan(stream, stream.Length, keep: name => !LtxCheckpoints.IsSound(name)).CopyBytes;
            // The sound parts are made into a file of their own with it.
            stream.Position = 0;
            if (ReadPlan(stream, stream.Length, keep: LtxCheckpoints.IsSound) is { Kept.Count: > 0 } sound) bytes += sound.CopyBytes;
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or JsonException or OverflowException or InvalidOperationException)
        {
            bytes = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        try
        {
            CopySizes[file.FullName] = (file.Length, file.LastWriteTimeUtc, bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return bytes;
    }

    /// <summary>
    /// What the disk has free for a copy of this checkpoint: its free space, and what a copy of it already holds there
    /// (stale, or cut short), which goes before a new one is written. Null when the disk cannot be read.
    /// </summary>
    public static long? RoomFor(string root, string checkpoint, Func<string, long>? freeSpace = null)
    {
        try
        {
            var copy = LtxCheckpoints.CopyPath(root, ImageModelCatalog.Normalise(checkpoint));
            var free = freeSpace?.Invoke(copy) ?? new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(copy))!).AvailableFreeSpace;
            var sound = LtxCheckpoints.SoundFileOf(copy);
            return free + SizeOf(copy) + SizeOf(copy + ".part") + SizeOf(sound) + SizeOf(sound + ".part");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }

        static long SizeOf(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;
    }

    /// <summary>
    /// Makes DOG.ai's copy of a checkpoint named by its path inside the checkpoints folder, and returns null, or what
    /// stopped it in words (the checkpoint is not usable, the disk has too little room, the file is damaged or changed
    /// while it was copied). A copy already made from the checkpoint as it is now is left as it is. Its sound file is made
    /// with it (M40).
    /// </summary>
    public static Task<string?> MakeCopyAsync(string root, string checkpoint, IProgress<LtxCopyProgress>? progress = null, CancellationToken ct = default, Func<string, long>? freeSpace = null) =>
        MakeAsync(root, checkpoint, copy: true, progress, ct, freeSpace);

    /// <summary>
    /// Makes the sound file of a checkpoint whose copy was made before DOG.ai made sounds (M40): its sound parts alone
    /// (348 MB for the trial's, seconds), as the copy is made. Nothing happens when it is there already. Returns null, or
    /// what stopped it in words.
    /// </summary>
    public static Task<string?> EnsureSoundAsync(string root, string checkpoint, IProgress<LtxCopyProgress>? progress = null, CancellationToken ct = default, Func<string, long>? freeSpace = null) =>
        MakeAsync(root, checkpoint, copy: false, progress, ct, freeSpace);

    private static async Task<string?> MakeAsync(string root, string checkpoint, bool copy, IProgress<LtxCopyProgress>? progress, CancellationToken ct, Func<string, long>? freeSpace)
    {
        var relative = ImageModelCatalog.Normalise(checkpoint);
        // Never a file in a folder whose name starts with a dot (DOG.ai's own copies live in one): as Delete refuses it.
        if (!ImageRequest.IsSafeRelativePath(relative) || relative.Split('/').Any(p => p.StartsWith('.'))) return "That file isn’t in the video checkpoints folder.";
        var folder = System.IO.Path.GetFullPath(VideoFolders.CheckpointFolder(root));
        var source = new FileInfo(System.IO.Path.Combine(folder, relative.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        if (!source.FullName.StartsWith(folder.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return "That file isn’t in the video checkpoints folder.";
        if (!source.Exists) return LtxCheckpoints.Gone;
        var verdict = Recognise(source);
        // While a clip is asked for (the sound file alone) no words of Windows' are passed on: they name the file.
        if (!verdict.Usable) return copy ? verdict.Note : LtxCheckpoints.SoundNotMade;
        if (!copy && !verdict.HasSound) return LtxCheckpoints.NoSound;

        var copyPath = LtxCheckpoints.CopyPath(root, relative);
        var soundPath = LtxCheckpoints.SoundFileOf(copyPath);
        // One copy at a time; a sound file waits only for work on its own checkpoint, never minutes for another's copy.
        var own = ByCheckpoint.GetOrAdd(copyPath, _ => new SemaphoreSlim(1, 1));
        if (copy) await Copying.WaitAsync(ct).ConfigureAwait(false);
        try { await own.WaitAsync(ct).ConfigureAwait(false); }
        catch
        {
            if (copy) Copying.Release();
            throw;
        }
        try
        {
            source.Refresh();
            // What is to be made: the copy, the sound file, or both. Each is left as it is when it is ready.
            var wanted = new List<(string Path, Func<string, bool> Keep)>();
            if (copy && LtxCheckpoints.StateOf(source.FullName, copyPath) != LtxCopyState.Ready) wanted.Add((copyPath, name => !LtxCheckpoints.IsSound(name)));
            if (verdict.HasSound && LtxCheckpoints.StateOf(source.FullName, soundPath) != LtxCopyState.Ready) wanted.Add((soundPath, LtxCheckpoints.IsSound));
            if (wanted.Count == 0) return null;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(copyPath)!);
            foreach (var (path, _) in wanted)
            {
                // A stamp goes first: a copy whose stamp is gone is never taken for a good one. The old copy (stale, or
                // cut short) goes too, before the disk's room is judged: it is of no use, and it is as large as the new one.
                DeleteQuietly(LtxCheckpoints.StampPath(path));
                DeleteQuietly(path);
            }
            var (size, written) = (source.Length, source.LastWriteTimeUtc);

            var plans = new List<(string Path, Plan Plan)>();
            await using (var input = Open(source.FullName))
            {
                try
                {
                    foreach (var (path, keep) in wanted) plans.Add((path, ReadPlan(input, size, keep)));
                }
                catch (Exception e) when (IsDamaged(e)) { return copy ? "The checkpoint can’t be copied: " + e.Message : LtxCheckpoints.SoundNotMade; }

                // What the disk has free (a test may say), and what a copy cut short already holds there.
                var needs = plans.Sum(p => p.Plan.CopyBytes);
                var free = (freeSpace?.Invoke(copyPath) ?? new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(copyPath))!).AvailableFreeSpace)
                    + plans.Sum(p => File.Exists(p.Path + ".part") ? new FileInfo(p.Path + ".part").Length : 0);
                if (free < needs + LtxCheckpoints.DiskMargin) return copy ? LtxCheckpoints.TooLittleDisk(needs, free) : LtxCheckpoints.TooLittleDiskForSound(needs, free);

                var total = plans.Sum(p => p.Plan.DataBytes);
                long done = 0;
                var hashes = new List<byte[]>();
                foreach (var (path, plan) in plans)
                {
                    hashes.Add(await WriteAsync(input, plan, path + ".part", n => progress?.Report(new LtxCopyProgress(false, done + n, total)), ct).ConfigureAwait(false));
                    done += plan.DataBytes;
                }
                // Read back: the header must be the one planned, and the data what was read from the checkpoint.
                done = 0;
                for (var i = 0; i < plans.Count; i++)
                {
                    var (path, plan) = plans[i];
                    if (await CheckAsync(path + ".part", plan, hashes[i], n => progress?.Report(new LtxCopyProgress(true, done + n, total)), ct).ConfigureAwait(false) is { } wrong)
                        return !copy ? LtxCheckpoints.SoundNotMade : "DOG.ai’s copy of the checkpoint didn’t come out right, so it was deleted: " + wrong;
                    done += plan.DataBytes;
                }
            }
            source.Refresh();
            if (source.Length != size || source.LastWriteTimeUtc != written) return !copy ? LtxCheckpoints.SoundNotMade : "The checkpoint changed while DOG.ai was copying it. Try again once it’s finished copying.";
            foreach (var (path, plan) in plans)
            {
                File.Move(path + ".part", path, overwrite: true);
                var stamp = LtxCheckpoints.StampPath(path);
                File.WriteAllText(stamp + ".part", LtxCheckpoints.StampJson(new LtxCopyStamp(LtxCopyStamp.CurrentFormat, size, written.Ticks, plan.CopyBytes)));
                File.Move(stamp + ".part", stamp, overwrite: true);
            }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return copy ? "DOG.ai couldn’t copy the checkpoint: " + e.Message : LtxCheckpoints.SoundNotMade;
        }
        finally
        {
            // Nothing half made stays: after a success there is none.
            DeleteQuietly(copyPath + ".part");
            DeleteQuietly(soundPath + ".part");
            own.Release();
            if (copy) Copying.Release();
        }
    }

    /// <summary>Writes a planned copy and returns the hash of the weights read from the checkpoint.</summary>
    private static async Task<byte[]> WriteAsync(FileStream input, Plan plan, string part, Action<long> said, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.SequentialScan | FileOptions.Asynchronous);
        output.Write(BitConverter.GetBytes((long)plan.Header.Length));
        output.Write(plan.Header);
        var buffer = new byte[Chunk];
        long done = 0;
        foreach (var tensor in plan.Kept)
        {
            input.Position = plan.DataStart + tensor.Begin;
            var left = tensor.End - tensor.Begin;
            while (left > 0)
            {
                var read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(left, buffer.Length)), ct).ConfigureAwait(false);
                if (read == 0) throw new EndOfStreamException();
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                left -= read;
                done += read;
                said(done);
            }
        }
        await output.FlushAsync(ct).ConfigureAwait(false);
        output.Flush(flushToDisk: true);
        return hash.GetHashAndReset();
    }

    /// <summary>
    /// What reading a header that is not as it should be throws (M38 step 6, from the review): DOG.ai's own words, and
    /// what the JSON reader and the checked sums throw on a header they cannot read. Anything else goes on up.
    /// </summary>
    private static bool IsDamaged(Exception e) =>
        e is InvalidDataException or System.Text.Json.JsonException or InvalidOperationException or FormatException or OverflowException or KeyNotFoundException;

    private static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan | FileOptions.Asynchronous);

    private static async Task<string?> CheckAsync(string part, Plan plan, byte[] copied, Action<long> said, CancellationToken ct)
    {
        await using var stream = Open(part);
        if (stream.Length != plan.CopyBytes) return "it has the wrong size.";
        Plan again;
        try { again = ReadPlan(stream, stream.Length, keep: _ => true); }
        catch (Exception e) when (IsDamaged(e)) { return e.Message; }
        if (!again.Header.AsSpan().SequenceEqual(plan.Header)) return "its header isn’t the one written.";
        if (again.Kept.Count != plan.Kept.Count) return "it doesn’t hold the tensors planned.";
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        stream.Position = again.DataStart;
        var buffer = new byte[Chunk];
        long done = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            done += read;
            said(done);
        }
        return hash.GetHashAndReset().AsSpan().SequenceEqual(copied) ? null : "its weights aren’t the checkpoint’s.";
    }

    private sealed record Tensor(string Name, string Type, long[] Shape, long Begin, long End);

    /// <param name="Header">The copy's header as written, padded to eight bytes.</param>
    /// <param name="DataStart">Where the source's data starts.</param>
    /// <param name="Kept">The tensors copied, in the source's order, with their places in the source.</param>
    private sealed record Plan(byte[] Header, long DataStart, IReadOnlyList<Tensor> Kept, long DataBytes, long CopyBytes);

    private static readonly IReadOnlyDictionary<string, int> TypeBytes = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["F64"] = 8, ["I64"] = 8, ["U64"] = 8,
        ["F32"] = 4, ["I32"] = 4, ["U32"] = 4,
        ["F16"] = 2, ["BF16"] = 2, ["I16"] = 2, ["U16"] = 2,
        ["F8_E4M3"] = 1, ["F8_E5M2"] = 1, ["I8"] = 1, ["U8"] = 1, ["BOOL"] = 1,
    };

    /// <summary>
    /// Reads a safetensors file's header (untrusted: every place and size checked against the file) and plans the copy
    /// of the tensors <paramref name="keep"/> takes: the metadata as it is, each kept tensor with its new place, in the
    /// source's order.
    /// </summary>
    private static Plan ReadPlan(Stream stream, long fileLength, Func<string, bool> keep)
    {
        Span<byte> size = stackalloc byte[8];
        stream.Position = 0;
        stream.ReadExactly(size);
        var length = BitConverter.ToInt64(size);
        if (length is <= 1 or > SafetensorsHeader.MaxHeaderBytes || 8 + length > fileLength) throw new InvalidDataException("it isn’t a safetensors file.");
        var json = new byte[length];
        stream.ReadExactly(json);
        var dataStart = 8 + length;
        var dataLength = fileLength - dataStart;

        using var doc = JsonDocument.Parse(json.AsMemory().TrimEnd((byte)' '), new JsonDocumentOptions { MaxDepth = 16 });
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("its header isn’t readable.");
        JsonElement? metadata = null;
        var tensors = new List<Tensor>();
        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            if (entry.Name == "__metadata__")
            {
                metadata = entry.Value.Clone();
                continue;
            }
            var v = entry.Value;
            if (v.ValueKind != JsonValueKind.Object || !v.TryGetProperty("dtype", out var dt) || dt.GetString() is not { } type || !TypeBytes.TryGetValue(type, out var bytes)
                || !v.TryGetProperty("shape", out var sh) || sh.ValueKind != JsonValueKind.Array || !v.TryGetProperty("data_offsets", out var off) || off.GetArrayLength() != 2)
                throw new InvalidDataException("its header isn’t readable.");
            var shape = sh.EnumerateArray().Select(d => d.TryGetInt64(out var n) && n >= 0 ? n : throw new InvalidDataException("its header isn’t readable.")).ToArray();
            long count = 1;
            foreach (var d in shape) count = checked(count * d);
            var (begin, end) = (off[0].GetInt64(), off[1].GetInt64());
            if (begin < 0 || end < begin || end > dataLength || checked(count * bytes) != end - begin) throw new InvalidDataException("its tensors’ sizes don’t add up.");
            tensors.Add(new Tensor(entry.Name, type, shape, begin, end));
        }
        tensors.Sort((a, b) => a.Begin.CompareTo(b.Begin));
        for (var i = 1; i < tensors.Count; i++)
            if (tensors[i].Begin < tensors[i - 1].End) throw new InvalidDataException("its tensors overlap.");

        var kept = tensors.Where(t => keep(t.Name)).ToList();
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            if (metadata is { } m)
            {
                writer.WritePropertyName("__metadata__");
                m.WriteTo(writer);
            }
            long at = 0;
            foreach (var t in kept)
            {
                writer.WriteStartObject(t.Name);
                writer.WriteString("dtype", t.Type);
                writer.WriteStartArray("shape");
                foreach (var d in t.Shape) writer.WriteNumberValue(d);
                writer.WriteEndArray();
                writer.WriteStartArray("data_offsets");
                writer.WriteNumberValue(at);
                writer.WriteNumberValue(at + (t.End - t.Begin));
                writer.WriteEndArray();
                writer.WriteEndObject();
                at += t.End - t.Begin;
            }
            writer.WriteEndObject();
        }
        var header = buffer.ToArray();
        // Padded with spaces to eight bytes, as safetensors files are.
        var padded = new byte[(header.Length + 7) / 8 * 8];
        header.CopyTo(padded, 0);
        padded.AsSpan(header.Length).Fill((byte)' ');
        var data = kept.Sum(t => t.End - t.Begin);
        return new Plan(padded, dataStart, kept, data, 8 + padded.Length + data);
    }

    /// <summary>DOG.ai's copy of a checkpoint, its sound file and their stamps go (the checkpoint stays). Returns why it failed, or null.</summary>
    public static string? DeleteCopy(string root, string checkpoint)
    {
        var copy = LtxCheckpoints.CopyPath(root, checkpoint);
        var sound = LtxCheckpoints.SoundFileOf(copy);
        return DeleteAll([.. new[] { copy, sound }.SelectMany(path => new[] { path, path + ".part", LtxCheckpoints.StampPath(path), LtxCheckpoints.StampPath(path) + ".part" })]);
    }

    /// <summary>
    /// Deletes a checkpoint named by its path inside the folder, and DOG.ai's copy of it; refuses anything that could
    /// leave the folder. Returns why it failed, or null.
    /// </summary>
    public static string? Delete(string root, string checkpoint)
    {
        var relative = ImageModelCatalog.Normalise(checkpoint);
        if (!ImageRequest.IsSafeRelativePath(relative)) return "That file isn’t in the video checkpoints folder.";
        var folder = System.IO.Path.GetFullPath(VideoFolders.CheckpointFolder(root)).TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, relative.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || relative.Split('/').Any(p => p.StartsWith('.'))) return "That file isn’t in the video checkpoints folder.";
        var copy = DeleteCopy(root, relative);
        var own = DeleteAll([path]);
        Known.TryRemove(path, out _);
        return own ?? copy;
    }

    /// <summary>
    /// Deletes every copy (and half-made copy) in DOG.ai's folder whose checkpoint is no longer in the folder, and says
    /// how many files went. A checkpoint that is there keeps its copy whatever its header says now (M38 step 4): a file
    /// another program has open reads as not usable for a moment, and its copy took two minutes to make.
    /// </summary>
    public static int DeleteOrphans(string root)
    {
        var running = System.IO.Path.Combine(VideoFolders.CheckpointFolder(root), LtxCheckpoints.RunningFolder);
        if (!Directory.Exists(running)) return 0;
        // The folder is read here and not through Look, which reads a folder it cannot open as empty: that would take
        // every copy with it.
        var folder = VideoFolders.CheckpointFolder(root);
        HashSet<string> wanted;
        try
        {
            // Every file of every kind and attribute, and an unreadable subfolder throws (M38 step 6, from the review):
            // Look's own listing skips hidden files and folders it cannot open, and their checkpoints' copies went.
            wanted = Directory.EnumerateFiles(folder, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = false,
                    AttributesToSkip = 0,
                    MaxRecursionDepth = 8,
                })
                .Select(f => System.IO.Path.GetRelativePath(folder, f).Replace('\\', '/'))
                .Where(relative => !relative.Split('/').Any(part => part.StartsWith('.')))
                .Select(relative => System.IO.Path.GetFileNameWithoutExtension(LtxCheckpoints.CopyName(relative)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
        var gone = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(running))
            {
                var name = System.IO.Path.GetFileName(file);
                var id = name.Split('.')[0];
                if (wanted.Contains(id)) continue;
                if (DeleteAll([file]) is null) gone++;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // DOG.ai's folder went or was locked meanwhile: what is left is tidied the next time.
        }
        return gone;
    }

    private static string? DeleteAll(IEnumerable<string> paths)
    {
        var problems = new List<string>();
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problems.Add(e.Message);
            }
        }
        return problems.Count == 0 ? null : "Couldn’t delete: " + string.Join("; ", problems);
    }

    private static void DeleteQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
