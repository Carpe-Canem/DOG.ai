using System.Diagnostics;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Text;
using DogAI.Core.Video;
using DogAI.Engine.Images;

namespace DogAI.Engine.Video;

/// <summary>
/// The video engine: the picture engine's own program (stable-diffusion.cpp's sd-server) started with a video model
/// in place of a checkpoint. It listens only on 127.0.0.1 on a random port and dies with DOG.ai (<see cref="ProcessJob"/>).
/// <para>
/// <b>The program lives for one clip.</b> It is started when a clip is asked for (it answers after a second and reads
/// the model only then) and ended as soon as the clip has been collected, cancelled or has failed. So nothing is left
/// on the graphics card afterwards, a cancel always takes within seconds (the model's own decoder cannot be
/// interrupted any other way), and the decoder, which the engine decides at start, is always the one asked for.
/// </para>
/// <para>
/// Privacy, as measured in the M20 trial: the engine writes nothing to disk, and the clip exists only in its reply.
/// Two things keep it so. It is always started with <c>--disable-image-metadata</c>: without it the prompt, the
/// negative prompt and the model's file names are written inside every clip, and the request cannot ask for that.
/// Every clip is therefore checked by structure before it is handed on (<see cref="VideoClips.Problem"/>): one with
/// tags in it is refused. And its output lines reach the log only through <see cref="Logged"/>, which a
/// <see cref="PictureLogFilter"/> guards; <see cref="Output"/> is everything it prints and must never be logged.
/// </para>
/// </summary>
public sealed class VideoServer : IVideoEngine, IDisposable
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);

    private readonly LoopbackHttp _http;
    private readonly SdServerLocator _locator;
    private readonly AppPaths _paths;
    private readonly SemaphoreSlim _making = new(1, 1);
    private readonly ProcessJob _job = new();
    private readonly Queue<string> _recentOutput = new();
    private readonly PictureLogFilter _filter = new();
    private readonly object _processLock = new();
    private Process? _process;
    private int _busy;

    public VideoServer(LoopbackHttp http, SdServerLocator locator, AppPaths paths)
    {
        _http = http;
        _locator = locator;
        _paths = paths;
    }

    public bool IsBusy => Volatile.Read(ref _busy) > 0;

    public bool IsRunning => ProcessId is not null;

    /// <summary>Process id of the running program, for measuring its graphics memory.</summary>
    public int? ProcessId
    {
        get
        {
            try { return _process is { HasExited: false } p ? p.Id : null; }
            catch (InvalidOperationException) { return null; }
        }
    }

    /// <summary>The port the running program listens on (tests only).</summary>
    internal int? Port { get; private set; }

    /// <summary>Why the program last failed to start, in plain words. Cleared when it starts.</summary>
    public string? Error { get; private set; }

    /// <summary>When the last clip was finished (UTC), or null. Soon after, the model's files are still in Windows' cache and the next clip starts faster.</summary>
    public DateTime? LastMadeAt { get; private set; }

    /// <summary>The model that clip was made with (M37 step 4): another model's clip reads other files, so it does not start warm.</summary>
    public VideoModelKind? LastMadeKind { get; private set; }

    /// <summary>The checkpoint that clip was made with (M38 step 5), or null: another checkpoint is other files too. Never logged.</summary>
    public string? LastMadeCheckpoint { get; private set; }

    public event Action? Changed;

    /// <summary>Every line the engine prints, unfiltered. For tests; never write these to a log.</summary>
    public event Action<string>? Output;

    /// <summary>The lines that are safe to log (see <see cref="PictureLogFilter"/>): status lines that share no word with a sentence sent.</summary>
    public event Action<string>? Logged;

    /// <summary>
    /// The program's start arguments for a video model. Public for tests, which pin the list: no checkpoint
    /// (<c>-m</c>), no LoRA or upscaler folder, and never <c>--offload-to-cpu</c> or <c>--mmap</c> (with 32 GB of RAM
    /// they left 2.7 GB free and were slower; measured again in M24 on 64, 32 and 16 GB: neither made a clip faster
    /// at any size, and with 16 GB the first ended the engine, out of memory).
    /// </summary>
    /// <param name="plan">The <c>--max-vram</c> value (<see cref="VideoMemory.EnginePlan(long?, VideoRequest)"/>): <c>-3</c> unless part of the card is in use.</param>
    /// <param name="faster">
    /// The clip was asked for with <see cref="VideoRequest.Faster"/>: the engine's sage attention, which only a start
    /// switch can ask for (the program lives for one clip, so it can differ from clip to clip). Without it the list
    /// is exactly M20's.
    /// </param>
    public static IReadOnlyList<string> Arguments(VideoModel model, VideoDecoder decoder, int port, string blankPage, string plan = VideoMemory.WholeCardPlan, bool faster = false)
    {
        var args = new List<string>
        {
            "--listen-ip", "127.0.0.1", "--listen-port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--diffusion-model", model.DiffusionPath,
            "--vae", model.VaePath,
            "--t5xxl", model.TextEncoderPath,
            // The fast decoder is always loaded: it makes the previews, and the clip itself unless told otherwise below.
            "--taesd", model.FastDecoderPath,
        };
        // The model's own decoder for the clip; the fast one then only makes the previews.
        if (decoder == VideoDecoder.Own) args.Add("--taesd-preview-only");
        args.AddRange(
        [
            // The built-in web page cannot be switched off; serving a blank page in its place leaves nothing to click.
            "--serve-html-path", blankPage,
            // A finished clip stays in the engine's memory only briefly; DOG.ai collects it at once and ends the program.
            "--completed-ttl-seconds", "60",
            // Without this the prompt is written inside the clip. The request cannot ask for it; only this switch can.
            "--disable-image-metadata",
        ]);
        // Faster attention inside the model (M21: 14 to 17% by itself, a third at Quick together with the request's cache).
        if (faster) args.Add("--sage-attn");
        args.AddRange(
        [
            // Keep 3 GB of the card free: without it the first clip of a fresh program once overflowed the card. When
            // part of the card is in use, a plan in GiB that DOG.ai worked out: the engine does not see what others hold.
            "--max-vram", plan,
        ]);
        return args;
    }

    /// <summary>
    /// The start arguments for a clip (M37): the 5B's list as it always was; a two-expert kind's own list. For a
    /// 5B clip with a LoRA, and only then, the LoRA folder and <c>--lora-apply-mode at_runtime</c> go before
    /// <c>--max-vram</c>: left to itself the engine merges a LoRA into the 5B's unquantized weights when the model is
    /// loaded and then counts the model twice (18.9 GB of weights), so a clip of full size finds no room to draw in
    /// and fails (M37 step 2; applied at run time the same clip is made, 13 s later than without a LoRA).
    /// </summary>
    public static IReadOnlyList<string> Arguments(VideoModel model, VideoRequest request, int port, string blankPage, string plan = VideoMemory.WholeCardPlan)
    {
        var withLoras = request.Loras is { Count: > 0 } && model.LoraFolder is not null;
        if (VideoKinds.Of(model.Kind) is { } kind)
            return kind.FromCheckpoint ? CheckpointArguments(kind, model, withLoras, request.Sound, port, blankPage, plan) : KindArguments(kind, model, withLoras, port, blankPage, plan);
        var args = Arguments(model, request.Decoder, port, blankPage, plan, request.Faster);
        if (!withLoras) return args;
        var list = args.ToList();
        // Still last: --max-vram.
        list.InsertRange(list.Count - 2, ["--lora-model-dir", model.LoraFolder!, "--lora-apply-mode", "at_runtime"]);
        return list;
    }

    /// <summary>
    /// A two-expert kind's start list (M37; pinned whole by a test), the one that passed the trial: the low-noise
    /// expert as the diffusion model and the high-noise one beside it, the text encoder, the fast decoder for the
    /// first frame and the clip alike (no <c>--vae</c>, never <c>--taesd-preview-only</c>), the LoRA folder only for
    /// a clip with a LoRA, the kind's own switches, and <c>--max-vram</c> last. Never <c>--lora-apply-mode</c>
    /// (the engine applies a LoRA at run time on these quantized files by itself, and <c>immediately</c> ends it),
    /// <c>--offload-to-cpu</c> or <c>--mmap</c>.
    /// </summary>
    private static List<string> KindArguments(VideoKind kind, VideoModel model, bool withLoras, int port, string blankPage, string plan)
    {
        var args = new List<string>
        {
            "--listen-ip", "127.0.0.1", "--listen-port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--diffusion-model", model.DiffusionPath,
            "--high-noise-diffusion-model", model.HighNoisePath ?? "",
            "--t5xxl", model.TextEncoderPath,
            "--taesd", model.FastDecoderPath,
        };
        // Only a file name inside this folder is ever in a request.
        if (withLoras) args.AddRange(["--lora-model-dir", model.LoraFolder!]);
        args.AddRange(["--serve-html-path", blankPage, "--completed-ttl-seconds", "60", "--disable-image-metadata"]);
        args.AddRange(kind.Switches);
        args.AddRange(["--max-vram", plan]);
        return args;
    }

    /// <summary>
    /// A checkpoint kind's start list (M38: LTX-2.3; pinned whole by a test), the one the trial ran: DOG.ai's copy of
    /// the checkpoint as the whole model (<c>-m</c>: it holds its decoder, connectors and text projection) and Gemma as
    /// <c>--llm</c>; for a clip with a LoRA the folder and <c>--lora-apply-mode forward</c> (the pinned build's name for
    /// applying it at run time, as the trial applied the owner's LoRAs); the kind's own switches; <c>--max-vram</c>
    /// last. Never <c>--diffusion-model</c>, <c>--vae</c>, <c>--taesd</c>, <c>--offload-to-cpu</c> or <c>--mmap</c>.
    /// <para>
    /// For a clip with sound, and only then (M40): the sound file as <c>--audio-vae</c>, without which the engine
    /// refuses to read it ("file model read denied"; <c>--model-dir</c> with its folder would do too, and opens more),
    /// and <c>--no-media-view</c>. Never <c>--autodl</c>: with it a script could download.
    /// </para>
    /// </summary>
    private static List<string> CheckpointArguments(VideoKind kind, VideoModel model, bool withLoras, bool sound, int port, string blankPage, string plan)
    {
        var args = new List<string>
        {
            "--listen-ip", "127.0.0.1", "--listen-port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-m", model.DiffusionPath,
            "--llm", model.TextEncoderPath,
        };
        if (sound) args.AddRange(["--audio-vae", model.SoundPath!]);
        if (withLoras) args.AddRange(["--lora-model-dir", model.LoraFolder!, "--lora-apply-mode", "forward"]);
        args.AddRange(["--serve-html-path", blankPage, "--completed-ttl-seconds", "60", "--disable-image-metadata"]);
        if (sound) args.Add("--no-media-view");
        args.AddRange(kind.Switches);
        args.AddRange(["--max-vram", plan]);
        return args;
    }

    /// <summary>
    /// What stops a clip's LoRAs from being sent, in words, or null (M37): a file that is not in the folder, or one
    /// made for another model, which would fail the whole clip in the engine with a message that holds its full
    /// path. Asked before the program is started. Files are named by file name only.
    /// </summary>
    public static string? LoraProblem(VideoModel model, VideoRequest request)
    {
        if (request.Loras is not { Count: > 0 } loras) return null;
        if (model.LoraFolder is not { } folder) return "This video model was given no LoRA folder.";
        foreach (var lora in loras)
        {
            var file = new FileInfo(Path.Combine(folder, lora.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (!file.Exists) return VideoKindWords.LoraMissing(lora.Path);
            var verdict = VideoLoraLibrary.Recognise(file);
            if (!VideoLoraKinds.Fits(verdict.Kind, request.Kind)) return VideoKindWords.LoraOtherModel(lora.Path, verdict.Kind, request.Kind);
        }
        return null;
    }

    /// <inheritdoc />
    public async Task PrepareAsync(VideoModel model, VideoRequest request, IProgress<VideoProgress>? progress, CancellationToken ct)
    {
        if (!request.Sound || LtxCheckpoints.SoundProblem(model) is null || model.CheckpointPath is not { } checkpoint) return;
        // No sound file is written for a clip the engine would refuse anyway (M40 step 4, from the review).
        if (_locator.Find() is { } engine && PictureEngine.LtxProblem(SdServerLocator.TagBeside(engine)) is { } old)
            throw new VideoEngineException(old);
        progress?.Report(new VideoProgress(VideoStages.SoundFile));
        // <video>\checkpoints\.running\<copy>: the folder the checkpoint is named inside is two up, the root one more.
        var folder = Path.GetDirectoryName(Path.GetDirectoryName(model.DiffusionPath))!;
        if (await LtxCheckpointLibrary.EnsureSoundAsync(Path.GetDirectoryName(folder)!, Path.GetRelativePath(folder, checkpoint), ct: ct).ConfigureAwait(false) is { } problem)
            throw new VideoEngineException(problem);
    }

    public Task<VideoResult> MakeAsync(VideoModel model, VideoRequest request, IProgress<VideoProgress>? progress = null, CancellationToken ct = default) =>
        MakeAsync(model, request, null, progress, ct);

    public Task<VideoResult> MakeAsync(VideoModel model, VideoRequest request, long? cardFreeBytes, IProgress<VideoProgress>? progress, CancellationToken ct) =>
        MakeAsync(model, request, cardFreeBytes, null, progress, ct);

    public async Task<VideoResult> MakeAsync(VideoModel model, VideoRequest request, long? cardFreeBytes, long? freeRamBytes, IProgress<VideoProgress>? progress, CancellationToken ct)
    {
        if (request.Problems() is { Count: > 0 } problems) throw new VideoEngineException(string.Join(" ", problems));
        if (model.Problem() is { } missing) throw new VideoEngineException(missing);
        if (model.Kind != request.Kind) throw new VideoEngineException("The video model isn’t the one this clip was asked of.");
        if (LoraProblem(model, request) is { } lora) throw new VideoEngineException(lora);
        // LTX-2.3 needs the pinned picture engine (M38 step 6): an older build ends on its weights with its own words.
        if (VideoKinds.Of(request.Kind) is { FromCheckpoint: true } && _locator.Find() is { } engine && PictureEngine.LtxProblem(SdServerLocator.TagBeside(engine)) is { } old)
            throw new VideoEngineException(old);
        await PrepareAsync(model, request, progress, ct).ConfigureAwait(false);

        await _making.WaitAsync(ct).ConfigureAwait(false);
        Interlocked.Increment(ref _busy);
        Changed?.Invoke();
        try
        {
            progress?.Report(new VideoProgress(VideoStages.Starting));
            // What showing the last clip left behind goes before the engine takes its share of the PC's memory.
            OwnMemory.GiveBack();
            var plan = VideoMemory.EnginePlan(cardFreeBytes, request, freeRamBytes);
            var api = await StartAsync(model, request, plan, ct).ConfigureAwait(false);
            try
            {
                var result = await MakeWithAsync(api, request, progress, ct, planned: plan != VideoMemory.WholeCardPlan, model).ConfigureAwait(false);
                LastMadeAt = DateTime.UtcNow;
                LastMadeKind = request.Kind;
                LastMadeCheckpoint = request.Checkpoint;
                return result;
            }
            catch (HttpRequestException)
            {
                // The program died (or was stopped) mid-clip. Its output is not quoted: it could follow a sentence.
                throw new VideoEngineException("The video engine stopped while making the video. Try again, and DOG.ai will start it again.");
            }
            catch (VideoEngineException) when (RanOutOfRam)
            {
                // The engine's own reason is a line about shapes that says nothing to the owner (M37: seen with
                // 20 GB of RAM free and with 12); its log line says what happened.
                throw new VideoEngineException(VideoKindWords.OutOfRam);
            }
        }
        finally
        {
            // Finished, cancelled or failed: the program goes, and with it everything it held on the card. A cancel
            // that the engine had not acted on (its own decoder cannot be interrupted) takes here.
            StopProcess();
            Interlocked.Decrement(ref _busy);
            _making.Release();
            if (_filter.TakeHeldBack() is > 0 and var held)
                Logged?.Invoke($"({held} of the engine's status lines were not logged because they share a word with a sentence)");
            Changed?.Invoke();
            // A clip leaves a few hundred megabytes of short-lived copies behind in DOG.ai itself (previews, answers).
            var took = OwnMemory.GiveBack();
            Logged?.Invoke($"DOG.ai gave its own unused memory back to Windows ({took.TotalMilliseconds:0} ms)");
        }
    }

    /// <summary>
    /// The clip itself, with the program already answering: the log filter is told the sentence before the request
    /// leaves, and the file is checked before it is handed on. Internal so tests can run it against a pretend engine.
    /// </summary>
    /// <param name="planned">The program was started with a plan: the request then says how the frames are cut (<see cref="SdApi.VideoBody"/>).</param>
    /// <param name="model">The model's files, which a clip with sound names in its script (M40); not needed for any other.</param>
    internal async Task<VideoResult> MakeWithAsync(SdApi api, VideoRequest request, IProgress<VideoProgress>? progress, CancellationToken ct, bool planned = false, VideoModel? model = null)
    {
        var seed = request.Seed >= 0 ? request.Seed : Random.Shared.NextInt64(0, uint.MaxValue);
        // Before the request leaves: from here on no line that shares a word with the sentence reaches the log.
        _filter.Sending(request.Prompt);
        if (request.Sound) return await MakeSoundWithAsync(api, model ?? throw new ArgumentNullException(nameof(model)), request, seed, progress, ct).ConfigureAwait(false);
        var made = await api.MakeVideoAsync(request, seed, progress, ct, planned).ConfigureAwait(false);
        // One with tags in it (an engine started without its metadata switch) or of another size is never shown or kept.
        if (VideoClips.Problem(made.File, request) is { } problem)
            throw new VideoEngineException("The video engine made a file DOG.ai doesn’t show or keep. " + problem);
        var info = WebmInfo.Read(made.File)!.Value;
        return new VideoResult(made.File, info.Width, info.Height, info.Frames, request.Fps, seed);
    }

    /// <summary>
    /// A clip with its sound (M40): the silent file, the sound and the model's data for its last second, each checked
    /// before any of it is handed on. A clip that went on from another's last second begins with that second: its
    /// frames are cut off again, and its sound stays in front (<see cref="ClipSound.LeadIn"/>) for a join.
    /// </summary>
    private static async Task<VideoResult> MakeSoundWithAsync(SdApi api, VideoModel model, VideoRequest request, long seed, IProgress<VideoProgress>? progress, CancellationToken ct)
    {
        const string refused = "The video engine made a file DOG.ai doesn’t show or keep. ";
        var made = await api.MakeSoundVideoAsync(model, request, seed, progress, ct).ConfigureAwait(false);
        if (VideoClips.Problem(made.File, request.Width, request.Height, request.EngineFrames) is { } problem) throw new VideoEngineException(refused + problem);
        var file = made.File;
        if (request.Lead is not null)
            file = WebmJoin.Cut(file, SoundData.LeadFrames - 1, out var uncut) ?? throw new VideoEngineException(refused + uncut);
        var sound = new ClipSound(made.Sound!, request.Lead is null ? 0 : ClipSound.LeadSamples);
        if (sound.Problem(request.Frames, request.Fps) is { } wrong) throw new VideoEngineException(refused + wrong);
        var end = SoundData.Lead(made.SoundData, request.EngineFrames, request.Fps, out var unread) ?? throw new VideoEngineException(refused + unread);
        return new VideoResult(file, request.Width, request.Height, request.Frames, request.Fps, seed, sound, end);
    }

    /// <summary>Ends the program. A clip being made fails with a message; the next clip starts the program again.</summary>
    public Task StopAsync()
    {
        StopProcess();
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    private async Task<SdApi> StartAsync(VideoModel model, VideoRequest request, string plan, CancellationToken ct)
    {
        StopProcess();
        Changed?.Invoke();
        try
        {
            var exe = _locator.Find() ?? throw new VideoEngineException("Videos are made by the picture engine. " + SdServerLocator.MissingMessage);
            var port = EngineManager.FreePort();
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
            };
            foreach (var arg in Arguments(model, request, port, ImageServer.BlankPageIn(_paths), plan))
                start.ArgumentList.Add(arg);
            EngineEnvironment.Clean(start);

            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => Remember(e.Data);
            process.ErrorDataReceived += (_, e) => Remember(e.Data);
            process.Exited += (_, _) => Changed?.Invoke();
            lock (_recentOutput) _recentOutput.Clear();
            _outOfRam = false;
            // No Windows error box if a library is missing: the program then ends at once and the reason is said here.
            EngineEnvironment.StartQuietly(process);
            _job.Add(process);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            lock (_processLock) _process = process;

            var api = new SdApi(_http.Client, port);
            var clock = Stopwatch.StartNew();
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (process.HasExited) throw new VideoEngineException(StoppedAtStart(process));
                if (await api.HealthAsync(ct).ConfigureAwait(false)) break;
                if (clock.Elapsed > StartTimeout)
                    throw new VideoEngineException($"The video engine was still not answering {StartTimeout.TotalSeconds:0} seconds after it started, so DOG.ai stopped it. Try the video again.");
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
            Port = port;
            Error = null;
            Changed?.Invoke();
            return api;
        }
        catch (VideoEngineException e)
        {
            StopProcess();
            Error = e.Message;
            throw;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            StopProcess();
            Error = "The video engine couldn’t start: " + e.Message;
            throw new VideoEngineException(Error);
        }
    }

    private void StopProcess()
    {
        Process? process;
        lock (_processLock)
        {
            process = _process;
            _process = null;
            Port = null;
        }
        if (process is null) return;
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
        process.Dispose();
    }

    /// <summary>The engine's own words when it finds no RAM for the model on its way to the card.</summary>
    public const string OutOfRamMark = "RAM graph capacity exceeded";

    /// <summary>True when the program running now, or the one that ran last, said it ran out of RAM.</summary>
    internal bool RanOutOfRam => _outOfRam;

    private volatile bool _outOfRam;

    /// <summary>Internal so tests can feed it the lines a program would print.</summary>
    internal void Remember(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (_recentOutput)
        {
            _recentOutput.Enqueue(line);
            while (_recentOutput.Count > 60) _recentOutput.Dequeue();
        }
        Output?.Invoke(line);
        if (line.Contains(OutOfRamMark, StringComparison.OrdinalIgnoreCase)) _outOfRam = true;
        // The engine's line about an applied LoRA names the file by its full path (M37): only its count is logged.
        if (AppliedLoras(line) is { } applied) Logged?.Invoke(applied);
        else if (_filter.Allows(line)) Logged?.Invoke(line);
    }

    /// <summary>
    /// The engine's "(800 / 960) LoRA tensors have been applied, lora_file_path = …" line without its path, or null
    /// for any other line. Public for tests.
    /// </summary>
    public static string? AppliedLoras(string line)
    {
        var at = line.IndexOf(PictureLogFilter.LoraPathMark, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        var open = line.IndexOf('(');
        var close = open < 0 ? -1 : line.IndexOf(')', open);
        var count = close > open && close < at ? line[(open + 1)..close].Replace(" ", "") : null;
        // Only digits and a slash are taken from the line: nothing a file name could be.
        return count is not null && count.Length <= 16 && count.All(c => char.IsAsciiDigit(c) || c == '/')
            ? $"a LoRA was applied ({count.Replace("/", " of ")} tensors)"
            : "a LoRA was applied";
    }

    /// <summary>
    /// Why the program ended before it answered: Windows' reason when it could not start it at all, else its own
    /// lines. Only used while starting: this program was never sent a sentence, so nothing quoted can come from one.
    /// </summary>
    private string StoppedAtStart(Process process)
    {
        int code;
        try
        {
            code = process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            code = 0;
        }
        if (EngineFailure.StartProblem(code) is { } why)
            return $"The video engine couldn’t start: {why} It’s the picture engine’s program, so install that again in {ScreenNames.Name(ModelsPlaces.EnginesName)}.";
        string[] lines;
        lock (_recentOutput) lines = _recentOutput.ToArray();
        return EngineFailure.Explain("The video engine stopped while starting.", lines);
    }

    public void Dispose()
    {
        StopProcess();
        _job.Dispose();
    }
}
