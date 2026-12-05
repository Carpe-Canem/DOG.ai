using System.Diagnostics;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Text;

namespace DogAI.Engine.Images;

/// <summary>
/// The picture engine: stable-diffusion.cpp's sd-server, run like the document search model (<see cref="EmbeddingServer"/>).
/// It starts when a checkpoint is loaded or a picture is asked for, listens only on 127.0.0.1 on a random port, dies
/// with DOG.ai (<see cref="ProcessJob"/>), and stops after a few idle minutes; the chosen checkpoint stays chosen, so the
/// next picture starts it again.
/// <para>
/// A checkpoint is loaded by starting the program with it (<c>-m</c>). sd-server's API can also load models, but only
/// files under its own folder layout chosen by a "recipe", and v-prediction and a separate VAE are start options anyway.
/// </para>
/// <para>
/// Privacy: never started with verbose logging (at its normal level it prints no prompt), never told to save files, its
/// built-in web page is replaced by a blank one, finished jobs are dropped from its memory after a minute, and pictures
/// carry no prompt inside them. Its output lines reach the log only through <see cref="Logged"/>, which a
/// <see cref="PictureLogFilter"/> guards; <see cref="Output"/> is everything it prints and must never be logged.
/// </para>
/// </summary>
public sealed class ImageServer : IImageEngine, IDisposable
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);

    private readonly LoopbackHttp _http;
    private readonly SdServerLocator _locator;
    private readonly AppPaths _paths;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _drawing = new(1, 1);
    private readonly ProcessJob _job = new();
    private readonly Queue<string> _recentOutput = new();
    private readonly PictureLogFilter _filter = new();
    private readonly Timer _idleTimer;
    private Process? _process;
    private SdApi? _api;
    private ImageModel? _runningModel;

    /// <summary>The card plan the running program was started with (M33); null for the reserve alone or SDXL.</summary>
    private double? _runningPlan;

    /// <summary>The upscalers folder the running program was started with, or null when it was not given one.</summary>
    private string? _upscalers;
    private CancellationTokenSource? _drawCancel;
    private DateTime _lastUse = DateTime.UtcNow;
    private int _busy;

    public ImageServer(LoopbackHttp http, SdServerLocator locator, AppPaths paths)
    {
        _http = http;
        _locator = locator;
        _paths = paths;
        _idleTimer = new Timer(_ => StopIfIdle(), null, IdleCheck, IdleCheck);
    }

    /// <summary>How often the idle time is looked at; the engine stops at most this long after <see cref="IdleStop"/>.</summary>
    private static readonly TimeSpan IdleCheck = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How long the engine may sit unused, counted from the end of the last picture, before it is stopped. Two minutes:
    /// long enough to look at a picture, change the prompt and draw again without paying for a reload, and short because
    /// keeping it costs 8 GB of graphics memory (a third of a 24 GB card) while getting it back costs about 4 seconds.
    /// The chat model does not wait for this: the card coordinator lets the picture model go as soon as the chat model
    /// needs the room.
    /// </summary>
    public TimeSpan IdleStop { get; set; } = TimeSpan.FromMinutes(2);

    public ImageModel? Model { get; private set; }

    public bool IsBusy => Volatile.Read(ref _busy) > 0;

    /// <summary>True while the program is running (with or without its model in graphics memory yet).</summary>
    public bool IsRunning => _api is not null && _process is { HasExited: false };

    public bool IsStarting { get; private set; }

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

    public string? Error { get; private set; }

    public event Action? Changed;

    /// <summary>Every line the engine prints, unfiltered. For tests; never write these to a log.</summary>
    public event Action<string>? Output;

    /// <summary>
    /// The lines that are safe to log: the engine's status lines, with anything that could carry a prompt held back
    /// (see <see cref="PictureLogFilter"/>). After each picture a line says how many were held back, if any.
    /// </summary>
    public event Action<string>? Logged;

    public async Task LoadAsync(ImageModel model, CancellationToken ct = default)
    {
        Check(model);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Model = model;
            await EnsureStartedLockedAsync(model, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            Changed?.Invoke();
        }
    }

    public async Task UnloadAsync(CancellationToken ct = default)
    {
        // A picture in progress is stopped first; the server refuses to unload while it has work.
        try { _drawCancel?.Cancel(); }
        catch (ObjectDisposedException) { }
        await _drawing.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                Model = null;
                if (_api is { } api && _process is { HasExited: false })
                {
                    // Give the memory back the polite way, then end the program: loading another checkpoint means
                    // starting it again anyway, and an empty server still holds a little graphics memory.
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    try { await api.UnloadAsync(limit.Token).ConfigureAwait(false); }
                    catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
                }
                StopProcess();
            }
            finally
            {
                _gate.Release();
            }
        }
        finally
        {
            _drawing.Release();
        }
        Changed?.Invoke();
    }

    public Task<ImageResult> DrawAsync(ImageRequest request, IProgress<ImageProgress>? progress = null, CancellationToken ct = default) =>
        DrawCoreAsync(request, planned: false, plan: null, progress, ct);

    /// <summary>
    /// Draws with the engine told how much of the card it may use (M33). A program already running with this model
    /// and a plan at least as large is kept (starting it again costs a minute); one with a larger plan than the card now
    /// has is started again with this one, or it would overfill the card.
    /// </summary>
    public Task<ImageResult> DrawPlannedAsync(ImageRequest request, double? cardPlanGiB, IProgress<ImageProgress>? progress = null, CancellationToken ct = default) =>
        DrawCoreAsync(request, planned: true, plan: cardPlanGiB, progress, ct);

    /// <summary>The plan the running program was started with (null: the kind's reserve alone, or SDXL). For tests and the log.</summary>
    public double? RunningPlan => _runningPlan;

    private async Task<ImageResult> DrawCoreAsync(ImageRequest request, bool planned, double? plan, IProgress<ImageProgress>? progress, CancellationToken ct)
    {
        if (request.Problems() is { Count: > 0 } problems) throw new ImageEngineException(string.Join(" ", problems));

        await _drawing.WaitAsync(ct).ConfigureAwait(false);
        Interlocked.Increment(ref _busy);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _drawCancel = cancel;
        Changed?.Invoke();
        try
        {
            SdApi api;
            await _gate.WaitAsync(cancel.Token).ConfigureAwait(false);
            try
            {
                var model = Model ?? throw new ImageEngineException("No picture model is loaded. Choose a checkpoint first.");
                if (PictureKinds.Of(model.Kind)?.Problems(request) is { Count: > 0 } refused) throw new ImageEngineException(string.Join(" ", refused));
                if (LoraProblem(model.LoraFolder, request.Loras) is { } lora) throw new ImageEngineException(lora);
                if (LoraKindProblem(model, request.Loras) is { } otherKind) throw new ImageEngineException(otherKind);
                api = await EnsureStartedLockedAsync(model, cancel.Token, planned, plan).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }

            var seed = request.Seed >= 0 ? request.Seed : Random.Shared.NextInt64(0, uint.MaxValue);
            // Before the request leaves: from here on no line that shares a word with its prompts reaches the log.
            _filter.Sending(request);
            try
            {
                return await api.DrawAsync(request, seed, progress, cancel.Token).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                // The program died (or was stopped) mid-picture. Its output is not quoted: it could follow a prompt.
                await StopAsync().ConfigureAwait(false);
                throw new ImageEngineException("The picture engine stopped while drawing. Try again, and DOG.ai will start it again.");
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && cancel.IsCancellationRequested)
        {
            // Cancelled by UnloadAsync rather than by the caller.
            throw new OperationCanceledException("The picture was canceled because the picture model was unloaded.", null, cancel.Token);
        }
        finally
        {
            _drawCancel = null;
            _lastUse = DateTime.UtcNow;
            Interlocked.Decrement(ref _busy);
            _drawing.Release();
            if (_filter.TakeHeldBack() is > 0 and var held)
                Logged?.Invoke($"({held} of the engine's status lines were not logged because they share a word with a prompt)");
            Changed?.Invoke();
        }
    }

    /// <summary>What the running engine offers (samplers, schedulers, LoRAs found). Starts it if needed.</summary>
    public async Task<SdCapabilities> CapabilitiesAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        SdApi api;
        try
        {
            var model = Model ?? throw new ImageEngineException("No picture model is loaded. Choose a checkpoint first.");
            api = await EnsureStartedLockedAsync(model, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
        _lastUse = DateTime.UtcNow;
        return await api.CapabilitiesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Gives the graphics memory back by ending the program; the checkpoint stays chosen (see <see cref="StopAsync"/>).</summary>
    public Task ReleaseAsync(CancellationToken ct = default) => StopAsync();

    /// <summary>Ends the program. The chosen checkpoint stays chosen; the next picture starts the program again.</summary>
    public async Task StopAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            StopProcess();
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke();
    }

    private static void Check(ImageModel model)
    {
        if (PictureKinds.Of(model.Kind) is { } kind)
        {
            CheckKind(kind, model);
            return;
        }
        if (!File.Exists(model.CheckpointPath))
            throw new ImageEngineException($"The checkpoint file wasn’t found: {model.CheckpointPath}");
        if (!model.CheckpointPath.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase))
            throw new ImageEngineException("Only .safetensors checkpoints can be used. Older .ckpt files can carry program code, so DOG.ai doesn’t open them.");
        // M35: the engine is started one way for an SDXL checkpoint and another for an Anima one, and started the wrong
        // way it fails in its own words or draws nothing. The file's header has the last word (read once per size and date).
        var isAnima = LoraKinds.IsAnima(ImageLibrary.Recognise(new FileInfo(model.CheckpointPath)));
        if (isAnima != (model.Kind == PictureModelKind.Anima))
            throw new ImageEngineException(isAnima
                ? "This file is an Anima checkpoint, not an SDXL one. Pick the checkpoint again."
                : "DOG.ai couldn’t read this file as an Anima checkpoint. Pick the checkpoint again.");
        if (model.Kind == PictureModelKind.Anima)
        {
            foreach (var (file, path) in new[] { (AnimaFiles.TextEncoder, model.TextEncoderPath), (AnimaFiles.Vae, model.VaePath) })
            {
                var what = file.Role == PictureFileRole.TextEncoder ? "text encoder" : "VAE";
                if (path is null || !File.Exists(path))
                    throw new ImageEngineException($"Anima checkpoints need two shared files, and the {what} ({file.FileName}) isn’t on this PC yet.");
                if (!path.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase))
                    throw new ImageEngineException($"Only a .safetensors file can be used as Anima’s {what}.");
            }
            if (model.LoraFolder is { } animaLoras && !Directory.Exists(animaLoras))
                throw new ImageEngineException($"The LoRA folder wasn’t found: {animaLoras}");
            return;
        }
        if (model.VaePath is { } vae && !File.Exists(vae))
            throw new ImageEngineException($"The VAE file wasn’t found: {vae}");
        if (model.VaePath is { } v && !v.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase))
            throw new ImageEngineException("Only .safetensors VAE files can be used.");
        if (model.LoraFolder is { } folder && !Directory.Exists(folder))
            throw new ImageEngineException($"The LoRA folder wasn’t found: {folder}");
    }

    /// <summary>
    /// The files of a kind besides SDXL (M33): each one there, and of an extension DOG.ai lets the engine open for its role.
    /// </summary>
    private static void CheckKind(PictureKind kind, ImageModel model)
    {
        foreach (var (role, path) in new[]
                 {
                     (PictureFileRole.Model, (string?)model.CheckpointPath),
                     (PictureFileRole.TextEncoder, model.TextEncoderPath),
                     (PictureFileRole.Vae, model.VaePath),
                 })
        {
            var file = kind.File(role);
            if (path is null || !File.Exists(path))
                throw new ImageEngineException($"{kind.Name} is missing a file: {path ?? file.FileName}");
            if (!file.Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                throw new ImageEngineException($"{kind.Name} can’t use {Path.GetFileName(path)}: this part must be a {string.Join(" or ", file.Extensions)} file.");
        }
    }

    /// <summary>
    /// Why the engine would refuse these LoRAs, in words, or null. The engine takes a LoRA only by its path inside the
    /// LoRA folder, written exactly as the file is named (letter case included); any other name makes it refuse the whole
    /// picture with "invalid generation parameters". A LoRA ticked before its file moved (renamed, or a folder link
    /// replaced) is still remembered under its old path, so it is named here instead. Public for tests.
    /// </summary>
    public static string? LoraProblem(string? folder, IReadOnlyList<LoraUse>? loras)
    {
        foreach (var lora in loras ?? [])
        {
            var name = Path.GetFileNameWithoutExtension(lora.Path.Replace('\\', '/').Split('/')[^1]);
            var missing = $"The LoRA \"{name}\" wasn’t found in the LoRA folder (DOG.ai remembers it as \"{lora.Path.Replace('\\', '/')}\"). " +
                "Remove it from the LoRAs in use (marked \"(not found)\"), or pick it again in the finder if it moved.";
            if (folder is null) return missing;
            var full = Path.Combine(folder, lora.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return missing;
            // Windows finds the file whatever the letter case; the engine does not.
            var file = Path.GetFileName(full);
            var actual = new DirectoryInfo(Path.GetDirectoryName(full)!).EnumerateFiles(file).FirstOrDefault()?.Name;
            if (!string.Equals(actual, file, StringComparison.Ordinal)) return missing;
        }
        return null;
    }

    /// <summary>
    /// Why these LoRAs cannot be drawn with this model, in words, or null (M35). A LoRA made for the other kind of
    /// checkpoint (an SDXL LoRA with an Anima checkpoint, or the other way round) makes the engine fail the whole picture,
    /// and its message holds the file's full path. So such a request never leaves: this is the last check, whatever the
    /// screen that built the list did. Each LoRA's kind is its own header's word (read once per size and date). The
    /// words name the LoRA as DOG.ai remembers it, never a full path. Public for tests.
    /// </summary>
    public static string? LoraKindProblem(ImageModel model, IReadOnlyList<LoraUse>? loras)
    {
        if (model.LoraFolder is not { } folder || PictureKinds.Of(model.Kind) is not null) return null;
        foreach (var lora in loras ?? [])
        {
            var file = new FileInfo(Path.Combine(folder, lora.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (!file.Exists) continue;
            var facts = ImageLibrary.Recognise(file).Lora;
            if (LoraKinds.Fits(facts, model.Kind)) continue;
            var name = Path.GetFileNameWithoutExtension(file.Name);
            return $"The LoRA \"{name}\" {LoraKinds.OtherKind(facts)}, so it can’t be drawn with this checkpoint.";
        }
        return null;
    }

    /// <summary>The program's start arguments for <paramref name="model"/>. Public for tests.</summary>
    public static IReadOnlyList<string> Arguments(ImageModel model, int port, string blankPage, double? plan = null)
    {
        if (PictureKinds.Of(model.Kind) is { } kind) return KindArguments(kind, model, port, blankPage, plan);
        if (model.Kind == PictureModelKind.Anima) return AnimaArguments(model, port, blankPage);
        var args = new List<string>
        {
            "--listen-ip", "127.0.0.1", "--listen-port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-m", model.CheckpointPath,
            // The built-in web page cannot be switched off; serving a blank page in its place leaves nothing to click.
            "--serve-html-path", blankPage,
            // Finished pictures stay in the engine's memory only briefly; DOG.ai collects them at once.
            "--completed-ttl-seconds", "60",
            "--disable-image-metadata",
        };
        if (model.LoraFolder is { } loras) args.AddRange(["--lora-model-dir", loras]);
        if (model.VaePath is { } vae) args.AddRange(["--vae", vae]);
        if (model.Prediction == ImagePrediction.V) args.AddRange(["--prediction", "v"]);
        // The engine opens every file at the top of this folder, so it is named only when DOG.ai allows all of them.
        if (model.UpscalerFolder is { } upscalers) args.AddRange(["--hires-upscalers-dir", upscalers]);
        return args;
    }

    /// <summary>
    /// The start arguments for an Anima checkpoint (M35), as M35 step 1 started the engine for every picture it counted:
    /// the same listening, page, time-to-live and metadata switches as SDXL's, then the diffusion model, the text encoder
    /// and the VAE, the LoRA folder, and the upscalers folder by SDXL's rule. **No <c>--max-vram</c>, no flow shift, no
    /// scheduler and no prediction switch**: the engine's own defaults for the family are right, and an Anima picture
    /// shares the card as an SDXL one does.
    /// </summary>
    private static IReadOnlyList<string> AnimaArguments(ImageModel model, int port, string blankPage)
    {
        var args = new List<string>
        {
            "--listen-ip", "127.0.0.1", "--listen-port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--serve-html-path", blankPage, "--completed-ttl-seconds", "60", "--disable-image-metadata",
            "--diffusion-model", model.CheckpointPath,
            "--llm", model.TextEncoderPath ?? throw new ImageEngineException($"Anima checkpoints need two shared files, and the text encoder ({AnimaFiles.TextEncoder.FileName}) isn’t on this PC yet."),
            "--vae", model.VaePath ?? throw new ImageEngineException($"Anima checkpoints need two shared files, and the VAE ({AnimaFiles.Vae.FileName}) isn’t on this PC yet."),
        };
        if (model.LoraFolder is { } loras) args.AddRange(["--lora-model-dir", loras]);
        if (model.UpscalerFolder is { } upscalers) args.AddRange(["--hires-upscalers-dir", upscalers]);
        return args;
    }

    /// <summary>
    /// The start arguments for a kind besides SDXL (M33), in the order the M33 trial started the engine: the same
    /// listening, page, time-to-live and metadata switches as SDXL's, its files with the switches its table entry
    /// names, in the entry's order, then the entry's own
    /// switches, and last how much of the card it may use (Qwen-Image: <c>--max-vram -3</c>, the reserve alone, or the
    /// plan DOG.ai worked out from what is free). No LoRA folder: the kinds so far take none. The upscalers folder only
    /// for a kind that takes Enlarge only.
    /// </summary>
    private static IReadOnlyList<string> KindArguments(PictureKind kind, ImageModel model, int port, string blankPage, double? plan)
    {
        var args = new List<string>
        {
            "--listen-ip", "127.0.0.1", "--listen-port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--serve-html-path", blankPage, "--completed-ttl-seconds", "60", "--disable-image-metadata",
        };
        foreach (var file in kind.Files)
        {
            var path = file.Role switch
            {
                PictureFileRole.Model => model.CheckpointPath,
                PictureFileRole.TextEncoder => model.TextEncoderPath,
                _ => model.VaePath,
            } ?? throw new ImageEngineException($"{kind.Name} is missing a file: {file.FileName}");
            args.AddRange([file.Switch, path]);
        }
        if (kind.Takes.Enlarge && model.UpscalerFolder is { } upscalers) args.AddRange(["--hires-upscalers-dir", upscalers]);
        args.AddRange(kind.Switches);
        if (kind.Memory.PlanSwitch is { } planSwitch) args.AddRange([planSwitch, kind.Memory.PlanText(plan)]);
        return args;
    }

    /// <summary>
    /// Enlarges a picture with an upscaler file from the model's upscalers folder. The engine must be running for it
    /// (it is started if needed), but the checkpoint is not read into graphics memory for this.
    /// </summary>
    public async Task<ImageEnlarged> EnlargeAsync(ImageEnlarge request, IProgress<ImageProgress>? progress = null, CancellationToken ct = default)
    {
        if (request.Problems() is { Count: > 0 } problems) throw new ImageEngineException(string.Join(" ", problems));

        await _drawing.WaitAsync(ct).ConfigureAwait(false);
        Interlocked.Increment(ref _busy);
        Changed?.Invoke();
        try
        {
            SdApi api;
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var model = Model ?? throw new ImageEngineException("No picture model is loaded. Choose a checkpoint first.");
                if (ImageLibrary.UpscalerFolderProblem(model.UpscalerFolder) is { } problem) throw new ImageEngineException(problem);
                if (!File.Exists(Path.Combine(model.UpscalerFolder!, request.Upscaler + ".safetensors")))
                    throw new ImageEngineException($"“{request.Upscaler}” isn’t at the top of the upscalers folder anymore.");
                // A program started before the folder could be handed over does not know it: start it again with it.
                if (_upscalers is null) StopProcess();
                api = await EnsureStartedLockedAsync(model, ct).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }

            progress?.Report(new ImageProgress(CardCoordinator.Enlarging, null, null));
            try
            {
                return await api.EnlargeAsync(request, ct).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                await StopAsync().ConfigureAwait(false);
                throw new ImageEngineException("The picture engine stopped while enlarging. Try again, and DOG.ai will start it again.");
            }
        }
        finally
        {
            _lastUse = DateTime.UtcNow;
            Interlocked.Decrement(ref _busy);
            _drawing.Release();
            Changed?.Invoke();
        }
    }

    private async Task<SdApi> EnsureStartedLockedAsync(ImageModel model, CancellationToken ct, bool planned = false, double? plan = null)
    {
        // The upscalers folder is handed over only while every file at its top is one the engine may open. A program
        // that was given it is stopped as soon as that is no longer so (a .pth dropped in), and starts again without.
        var upscalers = ImageLibrary.UpscalerFolderProblem(model.UpscalerFolder) is null ? model.UpscalerFolder : null;
        if (_api is { } ready && _process is { HasExited: false } && _runningModel == model && (_upscalers is null || upscalers is not null) &&
            !(planned && Tighter(plan, _runningPlan))) return ready;
        if (!planned) plan = null;
        StopProcess();
        Check(model);
        IsStarting = true;
        Changed?.Invoke();
        try
        {
            var exe = _locator.Find() ?? throw new ImageEngineException(SdServerLocator.MissingMessage);
            var port = EngineManager.FreePort();
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
            };
            foreach (var arg in Arguments(model with { UpscalerFolder = upscalers }, port, BlankPage(), plan))
                start.ArgumentList.Add(arg);
            EngineEnvironment.Clean(start);

            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => Remember(e.Data);
            process.ErrorDataReceived += (_, e) => Remember(e.Data);
            process.Exited += (_, _) => Changed?.Invoke();
            lock (_recentOutput) _recentOutput.Clear();
            // No Windows error box if a library is missing: the program then ends at once and the reason is said here.
            EngineEnvironment.StartQuietly(process);
            _job.Add(process);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _process = process;

            var api = new SdApi(_http.Client, port);
            var clock = Stopwatch.StartNew();
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (process.HasExited) throw new ImageEngineException(StoppedAtStart(process));
                if (await api.HealthAsync(ct).ConfigureAwait(false)) break;
                if (clock.Elapsed > StartTimeout)
                    throw new ImageEngineException($"The picture engine was still not answering {StartTimeout.TotalSeconds:0} seconds after it started, so DOG.ai stopped it. Try the picture again.");
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
            _api = api;
            Port = port;
            _runningModel = model;
            _runningPlan = plan;
            _upscalers = upscalers;
            _lastUse = DateTime.UtcNow;
            Error = null;
            return api;
        }
        catch (ImageEngineException e)
        {
            StopProcess();
            Error = e.Message;
            throw;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            StopProcess();
            Error = "The picture engine couldn’t start: " + e.Message;
            throw new ImageEngineException(Error);
        }
        catch
        {
            StopProcess();
            throw;
        }
        finally
        {
            IsStarting = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// True when a plan (null: the reserve alone, the whole card) leaves the engine less of the card than the running
    /// program's by more than half a gigabyte. Public for tests.
    /// </summary>
    public static bool Tighter(double? plan, double? running) =>
        (plan ?? double.PositiveInfinity) < (running ?? double.PositiveInfinity) - 0.5;

    /// <summary>A blank page for the engine to serve at its root in place of its own web page.</summary>
    private string BlankPage() => BlankPageIn(_paths);

    /// <summary>The same for any program that is sd-server (the video engine is the same program).</summary>
    internal static string BlankPageIn(AppPaths paths)
    {
        var folder = paths.ImageEngineDirectory;
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "dogai-blank.html");
        const string Page = "<!doctype html><meta charset=\"utf-8\"><title>DOG.ai</title>";
        if (!File.Exists(file) || File.ReadAllText(file) != Page) File.WriteAllText(file, Page);
        return file;
    }

    private void StopIfIdle()
    {
        if (_api is null || IsBusy || DateTime.UtcNow - _lastUse < IdleStop) return;
        _ = StopIfStillIdleAsync();
    }

    /// <summary>
    /// Checks again while holding the start lock: a picture counts as busy before it takes the lock, so one that began
    /// after the timer looked is never cut off. If it takes the lock after this, it starts the program again.
    /// </summary>
    private async Task StopIfStillIdleAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_api is null || IsBusy || DateTime.UtcNow - _lastUse < IdleStop) return;
            StopProcess();
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke();
    }

    private void StopProcess()
    {
        var process = _process;
        _process = null;
        _api = null;
        Port = null;
        _runningModel = null;
        _runningPlan = null;
        _upscalers = null;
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

    private void Remember(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (_recentOutput)
        {
            _recentOutput.Enqueue(line);
            while (_recentOutput.Count > 60) _recentOutput.Dequeue();
        }
        Output?.Invoke(line);
        if (_filter.Allows(line)) Logged?.Invoke(line);
    }

    /// <summary>
    /// Explains a failed start from the program's own lines. Only used while starting, before any prompt was sent, so
    /// nothing quoted can come from a picture request.
    /// </summary>
    /// <summary>Why the program ended before it answered: Windows' reason when it could not start it at all, else its own lines.</summary>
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
        return StartFailure(code) ?? ExitMessage("The picture engine stopped while starting.");
    }

    /// <summary>The message for an exit code Windows gives a program it could not start; null for any other code.</summary>
    public static string? StartFailure(int exitCode) => EngineFailure.StartProblem(exitCode) is { } why
        ? $"The picture engine couldn’t start: {why} Install it again in {ScreenNames.Name(DogAI.Core.Models.ModelsPlaces.EnginesName)}."
        : null;

    private string ExitMessage(string lead)
    {
        string[] lines;
        lock (_recentOutput) lines = _recentOutput.ToArray();
        return EngineFailure.Explain(lead, lines);
    }

    public void Dispose()
    {
        _idleTimer.Dispose();
        StopProcess();
        _job.Dispose();
    }
}
