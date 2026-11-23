using System.Formats.Tar;
using ICSharpCode.SharpZipLib.BZip2;

namespace DogAI.Hub;

/// <summary>
/// What to take out of a downloaded .tar.bz2 archive (M30 step 2): the named files from its top folder, into
/// <see cref="Into"/>, a folder inside the job's folder.
/// </summary>
public sealed class ArchiveUnpack
{
    /// <summary>The folder the files end up in, by its name inside the job's folder.</summary>
    public required string Into { get; init; }

    /// <summary>The file names taken out (no folders); every other entry is left in the archive.</summary>
    public required IReadOnlyList<string> Files { get; init; }

    /// <summary>The files that must be there, or nothing is installed. The rest of <see cref="Files"/> may be missing.</summary>
    public IReadOnlyList<string> Required { get; init; } = [];
}

/// <summary>
/// Unpacks a .tar.bz2 that has already passed its checksum. Only plain files named in the list are written, each by its
/// own name with the archive's folders taken off, so nothing can land outside the target folder; links, devices and
/// anything else are skipped. Files go to a staging folder first (".unpacking" beside the target, which the voice
/// library skips) and are moved into place in one step once all of them are there; then the archive is deleted.
/// </summary>
public static class ArchiveUnpacker
{
    /// <summary>The staging folder's name, inside the job's folder. Its name starts with a dot so no library takes it for a model.</summary>
    public const string Staging = ".unpacking";

    /// <summary>The largest single file taken out (the largest Supertonic file is 78 MB).</summary>
    public const long MaxFileBytes = 512L * 1024 * 1024;

    public static void Install(string archive, string folder, ArchiveUnpack unpack, CancellationToken ct = default)
    {
        if (unpack.Into.Length == 0 || unpack.Into.StartsWith('.') || unpack.Into.IndexOfAny(['/', '\\', ':']) >= 0)
            throw new HubException($"\"{unpack.Into}\" is not a folder name DOG.ai unpacks into.");
        var target = Path.Combine(folder, unpack.Into);
        if (!File.Exists(archive))
        {
            // Unpacked already, and stopped before the download was marked finished.
            if (unpack.Required.All(f => File.Exists(Path.Combine(target, f)))) return;
            throw new HubException("The downloaded archive is missing, so it cannot be unpacked. Remove the download and try again.");
        }

        var staging = Path.Combine(folder, Staging, unpack.Into);
        DeleteFolder(staging);
        Directory.CreateDirectory(staging);
        try
        {
            var wanted = new HashSet<string>(unpack.Files, StringComparer.OrdinalIgnoreCase);
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var file = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            using (var bz = new BZip2InputStream(file))
            using (var tar = new TarReader(bz))
            {
                while (tar.GetNextEntry() is { } entry)
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) continue;
                    // The archive's top folder, or none: a file further down is not one of the model's.
                    var parts = entry.Name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
                        .Where(p => p != ".").ToArray();
                    if (parts.Length is 0 or > 2 || parts.Contains("..")) continue;
                    var name = parts[^1];
                    if (!wanted.Contains(name) || !written.Add(name)) continue;
                    if (entry.Length > MaxFileBytes) throw new HubException($"{name} in the archive is larger than DOG.ai expects, so nothing was installed.");
                    using var output = new FileStream(Path.Combine(staging, name), FileMode.CreateNew, FileAccess.Write);
                    entry.DataStream?.CopyTo(output);
                }
            }
            var missing = unpack.Required.Where(f => !written.Contains(f)).ToList();
            if (missing.Count > 0)
                throw new HubException($"The archive does not hold {string.Join(", ", missing)}, so nothing was installed.");

            ct.ThrowIfCancellationRequested();
            DeleteFolder(target);
            Directory.Move(staging, target);
        }
        catch (Exception e) when (e is InvalidDataException or FormatException or EndOfStreamException
                                      or ICSharpCode.SharpZipLib.SharpZipBaseException)
        {
            throw new HubException("The downloaded archive could not be unpacked: " + e.Message);
        }
        finally
        {
            DeleteFolder(staging);
            DeleteEmpty(Path.Combine(folder, Staging));
        }
        try { File.Delete(archive); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void DeleteFolder(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }

    private static void DeleteEmpty(string path)
    {
        try
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
