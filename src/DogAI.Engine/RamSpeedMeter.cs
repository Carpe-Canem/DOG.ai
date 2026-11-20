using System.Diagnostics;

namespace DogAI.Engine;

/// <summary>
/// Measures how fast this PC's memory is read (M24): several threads each read a block far larger than the
/// processor's caches, and the best round counts. The M24 trial read 4 GB this way: 26 to 28 GB a second on one
/// thread, 67 to 74 on four, 78 to 82 on eight or more, the same whatever else was locked away. Here the blocks are
/// 64 MB a thread (half a gigabyte together, given back afterwards) and the whole thing takes about a quarter of a
/// second, once per PC (<see cref="DogAI.Core.Models.RamSpeed"/> keeps the result).
/// </summary>
public static class RamSpeedMeter
{
    /// <summary>More threads than this read no faster on the PC measured.</summary>
    public const int MaxThreads = 8;

    private const int BlockBytes = 64 << 20;

    /// <summary>The best round counts; there are enough of them for the processor to come up to speed.</summary>
    private const int Rounds = 24;

    /// <summary>GB (10⁹ bytes) a second, or null when it could not be measured (too little memory free).</summary>
    public static double? Measure()
    {
        var threads = Math.Clamp(Environment.ProcessorCount, 1, MaxThreads);
        long[][] blocks;
        try
        {
            blocks = new long[threads][];
            for (var t = 0; t < threads; t++)
            {
                blocks[t] = GC.AllocateUninitializedArray<long>(BlockBytes / sizeof(long));
                // Written once, so every page is really in memory before the clock starts.
                Array.Fill(blocks[t], t + 1L);
            }
        }
        catch (OutOfMemoryException)
        {
            return null;
        }

        var best = 0.0;
        var found = new int[threads];
        for (var round = 0; round < Rounds; round++)
        {
            var clock = Stopwatch.StartNew();
            Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads }, t => found[t] = Read(blocks[t]));
            var seconds = clock.Elapsed.TotalSeconds;
            if (seconds > 0) best = Math.Max(best, (double)BlockBytes * threads / seconds / 1e9);
        }
        GC.KeepAlive(found);
        return best > 0 ? best : null;
    }

    /// <summary>
    /// The same, at a quiet moment: after <paramref name="settle"/> and once <paramref name="busy"/> says no (for at
    /// most two minutes), the best of three measurements two seconds apart: what is measured is kept for good, and
    /// a start (the page, a model loading for it) keeps the memory busy. Blocks its thread meanwhile: call it off the
    /// main one.
    /// </summary>
    /// <param name="busy">True while something of DOG.ai's own keeps the memory busy: a model loading, a picture or a clip being made.</param>
    public static double? MeasureWhenQuiet(Func<bool>? busy, TimeSpan settle, TimeSpan? between = null)
    {
        Thread.Sleep(settle);
        for (var waited = 0; waited < 120 && busy?.Invoke() == true; waited++) Thread.Sleep(1000);
        double? best = null;
        for (var i = 0; i < 3; i++)
        {
            if (i > 0) Thread.Sleep(between ?? TimeSpan.FromSeconds(2));
            if (Measure() is { } now && now > (best ?? 0)) best = now;
        }
        return best;
    }

    /// <summary>
    /// Reads the whole block, by looking through it for a number that is not there. The looking is .NET's own, which
    /// is as fast in a debug build as in a release one; a loop written here was not, and a debug build of DOG.ai read
    /// 58 GB a second on a PC that reads 80 (M24 step 2: the processor was the limit there, not the memory).
    /// </summary>
    private static int Read(long[] block) => block.AsSpan().IndexOf(long.MinValue);
}
