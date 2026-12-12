using DogAI.Core.Images;
using DogAI.Core.Video;

namespace DogAI.Engine.Video;

/// <summary>
/// Makes DOG.ai's copies of LTX-2.3 checkpoints when the owner asks (M38 step 4), one at a time, and keeps how far the
/// one being made is while the Models page is left and opened again: a copy takes about two minutes. A singleton. It
/// writes nothing to the log: what stopped a copy can hold Windows' words, and those name the checkpoint's path.
/// </summary>
public sealed class LtxCopier
{
    private readonly CardCoordinator? _card;
    private readonly Func<string, long>? _freeSpace;
    private readonly object _gate = new();
    private readonly Dictionary<string, string> _problems = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cancel;
    private int _percent = -1;
    private bool _checking;

    /// <param name="card">Asked whether a clip is being made: no copy is started then (the engine may have the old copy open).</param>
    /// <param name="freeSpace">For tests: what the disk has free, for a path.</param>
    public LtxCopier(CardCoordinator? card = null, Func<string, long>? freeSpace = null)
    {
        _card = card;
        _freeSpace = freeSpace;
    }

    /// <summary>Raised when a copy starts, moves on by a whole percent, turns to its check, or ends. From any thread.</summary>
    public event Action? Changed;

    /// <summary>Raised when a copy has ended, whichever way, with the checkpoint's path inside the folder.</summary>
    public event Action<string>? Finished;

    /// <summary>The video models folder of the copy being made, or null.</summary>
    public string? Root { get; private set; }

    /// <summary>The checkpoint whose copy is being made (its path inside the checkpoints folder), or null.</summary>
    public string? Checkpoint { get; private set; }

    /// <summary>The last progress reported, or null before the first.</summary>
    public LtxCopyProgress? Progress { get; private set; }

    public bool IsCopying => Checkpoint is not null;

    /// <summary>True when this checkpoint's copy is being made.</summary>
    public bool IsCopyingOf(string? root, string checkpoint)
    {
        lock (_gate) return Checkpoint is { } now && Root is { } r && SameRoot(r, root) && Same(now, checkpoint);
    }

    /// <summary>The share of the current stage done, 0 to 100.</summary>
    public int Percent => Progress is { Total: > 0 } p ? (int)Math.Min(100, p.Done * 100 / p.Total) : 0;

    /// <summary>What stopped the last copy of this checkpoint, in words, or null (none, it was made, or it was cancelled).</summary>
    public string? ProblemOf(string checkpoint)
    {
        lock (_gate) return _problems.GetValueOrDefault(ImageModelCatalog.Normalise(checkpoint));
    }

    /// <summary>Forgets what stopped a checkpoint's last copy (it was deleted, or the owner tries again).</summary>
    public void Forget(string checkpoint)
    {
        lock (_gate) _problems.Remove(ImageModelCatalog.Normalise(checkpoint));
    }

    /// <summary>Why no copy can be started now, in words, or null.</summary>
    public string? Blocked => _card?.IsMakingVideo == true ? LtxWords.CopyWhileMaking : IsCopying ? LtxWords.CopyWhileCopying : null;

    /// <summary>
    /// Starts the copy of a checkpoint named by its path inside the checkpoints folder, off the caller's thread, and
    /// returns null; or why it was not started. <see cref="Finished"/> says when it has ended, and <see cref="ProblemOf"/>
    /// what stopped it.
    /// </summary>
    public string? Start(string root, string checkpoint)
    {
        var relative = ImageModelCatalog.Normalise(checkpoint);
        CancellationTokenSource cancel;
        lock (_gate)
        {
            if (Blocked is { } why) return why;
            _problems.Remove(relative);
            cancel = _cancel = new CancellationTokenSource();
            (Root, Checkpoint, Progress, _percent, _checking) = (root, relative, null, -1, false);
        }
        Changed?.Invoke();
        _ = Task.Run(() => RunAsync(root, relative, cancel));
        return null;
    }

    /// <summary>Stops the copy being made; what it wrote is deleted.</summary>
    public void Cancel()
    {
        lock (_gate)
        {
            try { _cancel?.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }

    /// <summary>Waits for the copy being made to end (tests).</summary>
    public async Task WaitAsync(TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (IsCopying && DateTime.UtcNow < until) await Task.Delay(20).ConfigureAwait(false);
    }

    private async Task RunAsync(string root, string checkpoint, CancellationTokenSource cancel)
    {
        string? problem;
        try
        {
            problem = await LtxCheckpointLibrary.MakeCopyAsync(root, checkpoint, new Reporter(this), cancel.Token, _freeSpace).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            problem = null;
        }
        catch (Exception e)
        {
            // Nothing may take the app down from here: the page says what happened.
            problem = "DOG.ai couldn’t copy the checkpoint: " + e.Message;
        }
        lock (_gate)
        {
            if (problem is not null) _problems[checkpoint] = problem;
            (Root, Checkpoint, Progress) = (null, null, null);
            _cancel = null;
        }
        cancel.Dispose();
        Changed?.Invoke();
        Finished?.Invoke(checkpoint);
    }

    private void Report(LtxCopyProgress progress)
    {
        bool tell;
        lock (_gate)
        {
            Progress = progress;
            var percent = Percent;
            tell = percent != _percent || progress.Checking != _checking;
            (_percent, _checking) = (percent, progress.Checking);
        }
        if (tell) Changed?.Invoke();
    }

    /// <summary>Reports straight away, on the copying thread (a <see cref="Progress{T}"/> would post to the page's).</summary>
    private sealed class Reporter(LtxCopier owner) : IProgress<LtxCopyProgress>
    {
        public void Report(LtxCopyProgress value) => owner.Report(value);
    }

    private static bool Same(string a, string b) => string.Equals(ImageModelCatalog.Normalise(a), ImageModelCatalog.Normalise(b), StringComparison.OrdinalIgnoreCase);

    private static bool SameRoot(string a, string? b)
    {
        if (b is null) return false;
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
