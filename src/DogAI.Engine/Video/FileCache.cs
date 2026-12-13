using System.Diagnostics;
using DogAI.Core.Video;

namespace DogAI.Engine.Video;

/// <summary>
/// How much of a video model's files Windows still holds in its file cache (M41 step 3). A clip starts in seconds when
/// it does and reads up to 25 GB from the disk when it does not, and nothing DOG.ai remembers says which: a clip made
/// before DOG.ai was last opened counts, and what another program or another video model read since pushes it out.
/// So the files are asked: a few small reads spread over each, timed. A block Windows holds comes back in 3 to 9
/// millionths of a second on this PC and one from the disk in 130 or more, so the line between them is wide.
/// The reads are 4 KB each, without reading ahead, so asking leaves the cache as it was.
/// </summary>
public static class FileCache
{
    /// <summary>Reads per file: enough for a tenth either way, and a fortieth of a second a file from a slow disk.</summary>
    public const int Reads = 32;

    /// <summary>Under this many millionths of a second a block came from memory.</summary>
    public const double FromMemoryMicroseconds = 40;

    private const int Block = 4096;

    /// <summary>
    /// The share, 0 to 1, of the files that Windows holds, each file counted by its size; null when one of them can't
    /// be read (nothing is then known). Call it off the page's thread.
    /// </summary>
    public static double? HeldShare(IEnumerable<string> paths)
    {
        double held = 0, all = 0;
        var buffer = new byte[Block];
        try
        {
            foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.RandomAccess);
                var length = RandomAccess.GetLength(file);
                if (length < Block * (long)Reads) continue; // Too small to matter beside the models.
                var fast = 0;
                for (var i = 0; i < Reads; i++)
                {
                    // Whole blocks spread over the file, each at a new place every time: the block read here is held
                    // from now on, and asked again it would say so of itself and not of the file.
                    var at = Math.Min((long)((i + Random.Shared.NextDouble()) / Reads * length), length - Block) / Block * Block;
                    var start = Stopwatch.GetTimestamp();
                    _ = RandomAccess.Read(file, buffer, at);
                    if (Stopwatch.GetElapsedTime(start).TotalMicroseconds < FromMemoryMicroseconds) fast++;
                }
                held += length * (double)fast / Reads;
                all += length;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
        return all > 0 ? held / all : null;
    }

    /// <summary>The large files a clip of this model reads at its start: the model (both experts of a two-expert kind) and its text encoder.</summary>
    public static IReadOnlyList<string> FilesOf(VideoModel model) =>
        [.. new[] { model.DiffusionPath, model.HighNoisePath, model.TextEncoderPath }.Where(p => !string.IsNullOrEmpty(p)).Select(p => p!)];
}
