namespace DogAI.Core.Models;

/// <summary>
/// How fast this PC's memory (RAM) is read, measured once per PC and kept (M24). The speed guess for a model that
/// runs partly from RAM divides the bytes read per token by it. Before M24 every PC was taken for 60 GB a second
/// (<see cref="FitBudget.RamGbps"/>); this PC reads 78 to 82, and a PC with slower or single-channel memory far less.
/// <para>
/// Kept as the document <see cref="Key"/> with the PC it was measured on (<see cref="PcOf"/>), so a data folder
/// carried to another PC, a restored backup, or new memory in the same PC is measured again and never trusted.
/// </para>
/// </summary>
public sealed class RamSpeed(IDocumentStore? documents = null)
{
    public const string Key = "ram-speed";

    /// <summary>Below this a figure is no measurement (single-channel DDR3 reads about 10).</summary>
    public const double Least = 2;

    /// <summary>Above this neither (eight-channel workstation memory reads about 300).</summary>
    public const double Most = 1000;

    /// <summary>The figure when it is one a PC could have, else null.</summary>
    public static double? Usable(double? gbps) => gbps is { } g && double.IsFinite(g) && g >= Least && g <= Most ? g : null;

    /// <summary>
    /// What tells one PC from another for this: the processor's name and the memory fitted, in whole gigabytes.
    /// More memory in the same PC is another PC here (other modules, other speed).
    /// </summary>
    public static string PcOf(string? cpuName, long ramTotalBytes) =>
        $"{(cpuName ?? "").Trim()} · {Math.Round(ramTotalBytes / (double)Sizes.GiB):0} GB";

    /// <summary>The speed measured on this PC, or null when there is none yet.</summary>
    public double? Gbps { get; private set; }

    /// <summary>Raised when a speed was read or measured: what judges fit by it measures again.</summary>
    public event Action? Changed;

    /// <summary>
    /// For checks only (DOGAI_TEST_RAM_GBPS): takes this speed for this run, measuring nothing and keeping nothing.
    /// The guide's pictures are made this way, at 60: a measured speed differs a little from run to run, and the
    /// guessed speeds in the pictures would move with it.
    /// </summary>
    public void Use(double gbps)
    {
        if (Usable(gbps) is not { } usable) return;
        Gbps = usable;
        Changed?.Invoke();
    }

    /// <summary>
    /// Reads what was kept and takes it when it was measured on <paramref name="pc"/>. Otherwise measures with
    /// <paramref name="measure"/> (off the caller's thread: it reads half a gigabyte of memory a few times) and keeps
    /// the result. A measurement that failed leaves the speed unknown, and the next start tries again.
    /// </summary>
    public async Task EnsureAsync(string pc, Func<double?> measure, CancellationToken ct = default)
    {
        Document? kept = null;
        try
        {
            if (documents is not null) kept = await documents.LoadAsync<Document>(Key, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Unreadable: measured again below.
        }
        if (kept is not null && kept.Pc == pc && Usable(kept.Gbps) is { } known)
        {
            Gbps = known;
            Changed?.Invoke();
            return;
        }
        if (Usable(await Task.Run(measure, ct).ConfigureAwait(false)) is not { } measured) return;
        Gbps = Math.Round(measured, 1);
        if (documents is not null)
            await documents.SaveAsync(Key, new Document { Gbps = Gbps.Value, Pc = pc }, ct).ConfigureAwait(false);
        Changed?.Invoke();
    }

    /// <summary>What is kept: one number and the PC it belongs to.</summary>
    public sealed class Document
    {
        public double Gbps { get; set; }
        public string Pc { get; set; } = "";
    }
}
