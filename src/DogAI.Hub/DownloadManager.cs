using System.Diagnostics;
using System.Text.Json.Serialization;
using DogAI.Core.Models;
using DogAI.Core.Net;

namespace DogAI.Hub;

public enum DownloadStatus
{
    Queued,
    Running,
    Paused,
    Verifying,
    Done,
    Failed,
}

public sealed class DownloadPart
{
    public required string Url { get; init; }

    /// <summary>File name inside the job's folder.</summary>
    public required string FileName { get; init; }

    public long Size { get; init; }
    public string? Sha256 { get; init; }
    public bool Done { get; set; }
}

/// <summary>One model being downloaded: one file, or all parts of a split model.</summary>
public sealed class DownloadJob
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Repo { get; init; }
    public required string Title { get; init; }
    public string? Quant { get; init; }

    /// <summary>Curated use case it was picked for, if any; copied to the library record.</summary>
    public string? UseCase { get; init; }

    public required string Folder { get; init; }
    public required List<DownloadPart> Parts { get; init; }

    /// <summary>
    /// The last part is the model's projector, fetched with it so the model can see pictures (M17 step 3). The model's
    /// own file stays the first part: <see cref="MainPath"/>, the library record and the download button go by it.
    /// </summary>
    public bool WithProjector { get; init; }

    /// <summary>The chat model a projector fetched on its own is for (Get picture input), by its path; null for anything else.</summary>
    public string? ForModel { get; init; }

    /// <summary>
    /// The single part is an archive to unpack once it has passed its check (a voice from GitHub, M30 step 2); null for
    /// every other download. The job is Done only after it is unpacked and the archive deleted.
    /// </summary>
    public ArchiveUnpack? Unpack { get; init; }

    /// <summary>True while the archive is being unpacked (the status stays Verifying).</summary>
    [JsonIgnore] public bool Unpacking { get; internal set; }

    /// <summary>How many of the parts are the model itself.</summary>
    public int ModelParts => Parts.Count - (WithProjector && Parts.Count > 1 ? 1 : 0);
    public DownloadStatus Status { get; set; }

    /// <summary>Why it failed or paused, in plain words.</summary>
    public string? Message { get; set; }

    [JsonIgnore] public long BytesDone { get; internal set; }
    [JsonIgnore] public double BytesPerSecond { get; internal set; }

    /// <summary>While verifying: bytes of the current file checked so far.</summary>
    [JsonIgnore] public long BytesVerified { get; internal set; }

    public long TotalBytes => Parts.Sum(p => p.Size);
    public string MainPath => Path.Combine(Folder, Parts[0].FileName);
    public bool IsActive => Status is DownloadStatus.Running or DownloadStatus.Verifying;
    public double Fraction => TotalBytes <= 0 ? 0 : Math.Clamp(BytesDone / (double)TotalBytes, 0, 1);

    public TimeSpan? Remaining => BytesPerSecond > 1 && Status == DownloadStatus.Running
        ? TimeSpan.FromSeconds((TotalBytes - BytesDone) / BytesPerSecond)
        : null;
}

/// <summary>Thrown when a download cannot be queued, e.g. for lack of disk space.</summary>
public sealed class DownloadRefusedException(string message) : Exception(message);

/// <summary>
/// Downloads models one at a time. Each file goes to a ".part" file next to its final name and is only
/// renamed once its SHA-256 matches the one Hugging Face publishes. Pausing keeps the partial file,
/// and resuming continues from it. The queue is saved, so it survives a restart (paused).
/// </summary>
public sealed class DownloadManager : IDisposable
{
    private const string StoreKey = "downloads";

    /// <summary>Kept free on the target drive on top of the download itself.</summary>
    public const long DiskMargin = 2 * Sizes.GiB;

    private readonly HttpClient _http;

    /// <summary>How big files are fetched (several connections at once). Tests lower the size limit.</summary>
    internal TransferOptions Transfer { get; set; } = TransferOptions.Default;
    private readonly IDocumentStore _store;
    private readonly OnlineSession _online;
    private readonly HfToken _token;
    private readonly object _lock = new();
    private readonly List<DownloadJob> _jobs = [];
    private readonly Func<string, long?> _freeSpace;
    private DownloadJob? _current;
    private CancellationTokenSource? _currentCts;
    private bool _removing;

    public DownloadManager(HubHttp hub, IDocumentStore store, OnlineSession online, HfToken token)
        : this(hub.Client, store, online, token, FreeSpace)
    {
    }

    /// <param name="freeSpace">Free bytes on the drive holding a folder; replaced in tests.</param>
    public DownloadManager(HttpClient http, IDocumentStore store, OnlineSession online, HfToken token, Func<string, long?> freeSpace)
    {
        _http = http;
        _store = store;
        _online = online;
        _token = token;
        _freeSpace = freeSpace;
        _online.Closed += OnOffline;
    }

    /// <summary>The gate only checks new requests, so a transfer already streaming is stopped here.</summary>
    private void OnOffline()
    {
        CancellationTokenSource? cts;
        lock (_lock)
        {
            if (_current is null) return;
            _stoppedForOffline = true;
            cts = _currentCts;
        }
        try { cts?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private bool _stoppedForOffline;

    /// <summary>Raised when anything changes, including progress (at most a few times a second). May come from a background thread.</summary>
    public event Action? Changed;

    /// <summary>Raised when a model has finished downloading and passed its check.</summary>
    public event Action<DownloadJob>? Completed;

    public IReadOnlyList<DownloadJob> Jobs
    {
        get { lock (_lock) return _jobs.ToList(); }
    }

    public bool HasPending => Jobs.Any(j => j.Status is DownloadStatus.Queued or DownloadStatus.Running or DownloadStatus.Verifying);

    /// <summary>
    /// Whether a finished download is still on this PC: every file of the model itself (its projector left out, which
    /// may be deleted on its own), or the folder an archive was unpacked into. A finished job is kept in the list across
    /// restarts, so it is history, never proof the files are there: the files may have been deleted since, in DOG.ai or
    /// outside it. Anything that says "Installed" because of a finished job asks this first.
    /// </summary>
    public static bool StillThere(DownloadJob job)
    {
        if (job.Status != DownloadStatus.Done) return false;
        try
        {
            if (job.Unpack is { } unpack) return Directory.Exists(Path.Combine(job.Folder, unpack.Into));
            return job.Parts.Take(job.ModelParts).All(p => File.Exists(Path.Combine(job.Folder, p.FileName)));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Restores the saved queue. Anything that was running is paused until the user resumes it online.</summary>
    public async Task LoadAsync(CancellationToken ct = default)
    {
        var saved = await _store.LoadAsync<List<DownloadJob>>(StoreKey, ct).ConfigureAwait(false) ?? [];
        lock (_lock)
        {
            _jobs.Clear();
            foreach (var job in saved)
            {
                if (job.Status is DownloadStatus.Running or DownloadStatus.Verifying or DownloadStatus.Queued)
                {
                    job.Status = DownloadStatus.Paused;
                    job.Message = null;
                }
                job.BytesDone = BytesOnDisk(job);
                _jobs.Add(job);
            }
        }
        Changed?.Invoke();
    }

    /// <summary>Adds a model to the queue and starts it if nothing else is downloading.</summary>
    public async Task<DownloadJob> EnqueueAsync(DownloadJob job)
    {
        lock (_lock)
        {
            if (_jobs.Any(j => j.Status != DownloadStatus.Done && SamePath(j.MainPath, job.MainPath)))
                throw new DownloadRefusedException("That file is already in the download list.");
        }
        if (job.Parts.All(p => File.Exists(Path.Combine(job.Folder, p.FileName))))
            throw new DownloadRefusedException("That model is already downloaded.");

        var needed = job.TotalBytes - BytesOnDisk(job) + DiskMargin;
        var queuedOnSameDrive = Jobs.Where(j => j.Status != DownloadStatus.Done && SameDrive(j.Folder, job.Folder))
            .Sum(j => j.TotalBytes - j.BytesDone);
        if (_freeSpace(job.Folder) is { } free && free < needed + queuedOnSameDrive)
            throw new DownloadRefusedException(
                $"Not enough free space on {DriveName(job.Folder)}. This needs {Sizes.Gb(needed + queuedOnSameDrive)} " +
                $"(other queued downloads and room to spare included), and {Sizes.Gb(free)} is free.");

        job.Status = DownloadStatus.Queued;
        job.BytesDone = BytesOnDisk(job);
        lock (_lock) _jobs.Add(job);
        await SaveAsync().ConfigureAwait(false);
        Changed?.Invoke();
        Pump();
        return job;
    }

    public void Pause(Guid id)
    {
        var job = Find(id);
        if (job is null) return;
        lock (_lock)
        {
            if (job.Status == DownloadStatus.Queued) job.Status = DownloadStatus.Paused;
            else if (ReferenceEquals(job, _current)) _currentCts?.Cancel();
        }
        _ = SaveAsync();
        Changed?.Invoke();
    }

    public void Resume(Guid id)
    {
        var job = Find(id);
        if (job is null || job.Status is not (DownloadStatus.Paused or DownloadStatus.Failed)) return;
        job.Status = DownloadStatus.Queued;
        job.Message = null;
        _ = SaveAsync();
        Changed?.Invoke();
        Pump();
    }

    /// <summary>Removes a job from the list. Unfinished downloads also lose their partial files.</summary>
    public async Task RemoveAsync(Guid id)
    {
        var job = Find(id);
        if (job is null) return;
        Task? running = null;
        lock (_lock)
        {
            if (ReferenceEquals(job, _current))
            {
                _removing = true;
                _currentCts?.Cancel();
                running = _runner;
            }
        }
        if (running is not null)
        {
            try { await running.ConfigureAwait(false); } catch { /* reported on the job, which is going away */ }
        }
        lock (_lock) _jobs.Remove(job);
        if (job.Status != DownloadStatus.Done)
        {
            foreach (var part in job.Parts.Where(p => !p.Done))
                FileTransfer.DeletePart(Path.Combine(job.Folder, part.FileName) + ".part");
            // An archive that arrived but was not unpacked yet is only the download's own leftover.
            if (job.Unpack is not null)
                foreach (var part in job.Parts.Where(p => p.Done)) TryDelete(Path.Combine(job.Folder, part.FileName));
        }
        await SaveAsync().ConfigureAwait(false);
        Changed?.Invoke();
        Pump();
    }

    /// <summary>Drops finished downloads from the list (the files stay).</summary>
    public async Task ClearFinishedAsync()
    {
        lock (_lock) _jobs.RemoveAll(j => j.Status == DownloadStatus.Done);
        await SaveAsync().ConfigureAwait(false);
        Changed?.Invoke();
    }

    /// <summary>Waits for the download in progress, if any. For tests.</summary>
    public async Task IdleAsync()
    {
        while (true)
        {
            Task runner;
            lock (_lock) runner = _runner ?? Task.CompletedTask;
            await runner.ConfigureAwait(false);
            lock (_lock)
            {
                if (_current is null && ReferenceEquals(runner, _runner ?? Task.CompletedTask)) return;
            }
            await Task.Delay(10).ConfigureAwait(false);
        }
    }

    private Task? _runner;

    private void Pump()
    {
        DownloadJob? next;
        CancellationToken ct;
        lock (_lock)
        {
            if (_current is not null) return;
            next = _jobs.FirstOrDefault(j => j.Status == DownloadStatus.Queued);
            if (next is null) return;
            _current = next;
            _currentCts = new CancellationTokenSource();
            _stoppedForOffline = false;
            next.Status = DownloadStatus.Running;
            ct = _currentCts.Token;
        }
        // Hold the connection for the next job before the previous job lets go of it, so the gate
        // does not close in between when the user has left the Models section. Taken outside _lock:
        // the session raises Closed under its own lock order.
        var work = _online.BeginWork();
        var runner = Task.Run(() => RunAsync(next, ct, work));
        lock (_lock) _runner = runner;
    }

    private async Task RunAsync(DownloadJob job, CancellationToken ct, IDisposable work)
    {
        Changed?.Invoke();
        try
        {
            long finished = job.Parts.Where(p => p.Done).Sum(p => p.Size);
            foreach (var part in job.Parts)
            {
                if (part.Done) continue;
                var final = Path.Combine(job.Folder, part.FileName);
                var temp = final + ".part";
                job.Status = DownloadStatus.Running;
                var speed = new SpeedMeter();
                var throttle = Stopwatch.StartNew();
                await FileTransfer.DownloadAsync(_http, part.Url, temp, part.Size, _token.Value, written =>
                {
                    job.BytesDone = finished + written;
                    job.BytesPerSecond = speed.Add(written);
                    if (throttle.ElapsedMilliseconds < 250) return;
                    throttle.Restart();
                    Changed?.Invoke();
                }, ct, Transfer).ConfigureAwait(false);

                job.Status = DownloadStatus.Verifying;
                job.BytesVerified = 0;
                Changed?.Invoke();
                var hash = await FileTransfer.Sha256Async(temp, read =>
                {
                    job.BytesVerified = read;
                    Changed?.Invoke();
                }, ct).ConfigureAwait(false);
                if (!FileTransfer.HashMatches(hash, part.Sha256))
                {
                    FileTransfer.DeletePart(temp);
                    throw new HubException($"{part.FileName} arrived damaged (its checksum didn’t match), so it was deleted. Try the download again.");
                }

                File.Move(temp, final, overwrite: true);
                part.Done = true;
                finished += part.Size;
                job.BytesDone = finished;
                await SaveAsync().ConfigureAwait(false);
            }

            if (job.Unpack is { } unpack)
            {
                job.Status = DownloadStatus.Verifying;
                job.Unpacking = true;
                Changed?.Invoke();
                try
                {
                    await Task.Run(() => ArchiveUnpacker.Install(Path.Combine(job.Folder, job.Parts[0].FileName), job.Folder, unpack, ct), ct)
                        .ConfigureAwait(false);
                }
                finally
                {
                    job.Unpacking = false;
                }
            }

            job.Status = DownloadStatus.Done;
            job.Message = null;
            job.BytesPerSecond = 0;
            await SaveAsync().ConfigureAwait(false);
            Completed?.Invoke(job);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            job.Status = DownloadStatus.Paused;
            job.Message = _stoppedForOffline ? OfflineMessage : null;
        }
        catch (OfflineException)
        {
            job.Status = DownloadStatus.Paused;
            job.Message = OfflineMessage;
        }
        catch (Exception e) when (e is HubException or HttpRequestException or IOException or HostNotAllowedException or UnauthorizedAccessException)
        {
            job.Status = DownloadStatus.Failed;
            job.Message = FailureText(e, job.Folder);
        }
        finally
        {
            job.BytesPerSecond = 0;
            bool removing;
            lock (_lock)
            {
                removing = _removing;
                _current = null;
                _currentCts?.Dispose();
                _currentCts = null;
                _removing = false;
            }
            if (!removing) await SaveAsync().ConfigureAwait(false);
            Changed?.Invoke();
            Pump();
            work.Dispose();
        }
    }

    private DownloadJob? Find(Guid id)
    {
        lock (_lock) return _jobs.FirstOrDefault(j => j.Id == id);
    }

    private async Task SaveAsync()
    {
        List<DownloadJob> snapshot;
        lock (_lock) snapshot = _jobs.ToList();
        await _store.SaveAsync(StoreKey, snapshot).ConfigureAwait(false);
    }

    private static long BytesOnDisk(DownloadJob job) => job.Parts.Sum(p =>
    {
        if (p.Done) return p.Size;
        return FileTransfer.BytesOnDisk(Path.Combine(job.Folder, p.FileName) + ".part", p.Size);
    });

    private static long? FreeSpace(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            return root is null ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string DriveName(string folder) => Path.GetPathRoot(Path.GetFullPath(folder))?.TrimEnd('\\') ?? folder;

    private static bool SameDrive(string a, string b) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private const string OfflineMessage = "Paused because DOG.ai went offline. Press **Go online** in **Models** to continue.";

    /// <summary>
    /// What the downloads list says about a failure. Windows' own "Access to the path '…' is denied" names the partial
    /// file and not what to do, so a refused write gets words of its own; other messages are already the app's or plain.
    /// </summary>
    internal static string FailureText(Exception e, string folder) => e switch
    {
        UnauthorizedAccessException =>
            $"Windows didn’t let DOG.ai write the file in {folder}. Check that the folder isn’t read-only and that nothing else is using the file, then press **Retry**.",
        HttpRequestException => "The connection failed: " + e.Message,
        _ => e.Message,
    };

    public void Dispose()
    {
        _online.Closed -= OnOffline;
        _currentCts?.Cancel();
    }

    /// <summary>Download speed over the last few seconds.</summary>
    private sealed class SpeedMeter
    {
        private readonly Queue<(long Ticks, long Bytes)> _samples = new();

        public double Add(long bytes)
        {
            var now = Stopwatch.GetTimestamp();
            _samples.Enqueue((now, bytes));
            while (_samples.Count > 2 && Stopwatch.GetElapsedTime(_samples.Peek().Ticks, now) > TimeSpan.FromSeconds(5))
                _samples.Dequeue();
            var (firstTicks, firstBytes) = _samples.Peek();
            var seconds = Stopwatch.GetElapsedTime(firstTicks, now).TotalSeconds;
            return seconds < 0.5 ? 0 : (bytes - firstBytes) / seconds;
        }
    }
}
