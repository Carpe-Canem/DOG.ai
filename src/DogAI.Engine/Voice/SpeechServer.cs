using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Voice;

namespace DogAI.Engine.Voice;

/// <summary>
/// Finds the voice engine (M30 step 3): an explicit override for tests, then DOG.ai's own copy in
/// <see cref="AppPaths.VoiceEngineDirectory"/>, installed from Models › Engines. Never the chat engine, winget's or one
/// on PATH: the stable llama.cpp the chat engine runs cannot speak, and the voice engine is the build the trial tried.
/// </summary>
/// <param name="readOverride">False in tests that must not see a voice engine set for another test.</param>
public sealed class VoiceServerLocator(AppPaths paths, bool readOverride = true)
{
    public const string OverrideVariable = "DOGAI_VOICE_SERVER";
    public const string FileName = "llama-server.exe";

    public string? Find()
    {
        if (readOverride && Environment.GetEnvironmentVariable(OverrideVariable) is { Length: > 0 } explicitPath && File.Exists(explicitPath)) return explicitPath;
        var own = Path.Combine(paths.VoiceEngineDirectory, FileName);
        return File.Exists(own) ? own : null;
    }
}

/// <summary>
/// A speech server (M30 step 3; one per card voice model since step 4, the owner's decision 12: Chatterbox Turbo, and
/// Qwen3-TTS for the owner's cloned voices): the voice engine's llama-server with one model loaded, on the graphics card,
/// on its own loopback port with a key of its own. It starts with the first piece a card voice is asked to say and
/// stays loaded beside the chat model while voices are in use (the owner's decision 6): it stops after
/// <see cref="IdleStop"/> without a piece. It is a <see cref="ICardGuest"/>: when a picture or a returning chat model
/// needs the room it is let go if idle, a video sends it off once the piece being said is done, and "Unload
/// everything" lets it go; the next piece brings it back. It asks at the <see cref="CardDoor"/> for every piece (each
/// takes working memory) and measures the card before it starts. When it cannot be on the card it throws
/// <see cref="CardVoiceAwayException"/>, and another voice reads meanwhile. It never runs on the processor (the trial
/// put it past the speed bar there). What it is told to say is never logged, and it never fetches anything
/// (<c>--offline</c>, local files only).
/// </summary>
public sealed partial class SpeechServer : ICardSpeech, ICardGuest, IDisposable
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan IdleCheck = TimeSpan.FromSeconds(15);

    private readonly LoopbackHttp _http;
    private readonly VoiceServerLocator _locator;
    private readonly ICardMeter? _meter;
    private readonly CardDoor? _door;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ProcessJob _job = new();
    private readonly Queue<string> _recentOutput = new();
    private readonly Timer _idleTimer;
    private Process? _process;
    private int _port;
    private string? _key;
    private string? _runningFolder;
    private DateTime _lastUse = DateTime.UtcNow;
    private int _busy;
    private int _answering;
    private int _warmed;
    private readonly CardVoiceModel _voice;

    /// <param name="meter">Measures the card before the voice comes onto it; null where nothing is measured (tests).</param>
    /// <param name="door">Asked before every piece; null where nothing shares the card (tests).</param>
    /// <param name="voice">The model it speaks; Chatterbox when not given.</param>
    public SpeechServer(LoopbackHttp http, VoiceServerLocator locator, ICardMeter? meter = null, CardDoor? door = null, CardVoiceModel? voice = null)
    {
        _voice = voice ?? CardVoiceModel.Chatterbox;
        _http = http;
        _locator = locator;
        _meter = meter;
        _door = door;
        _idleTimer = new Timer(_ => StopIfIdle(), null, IdleCheck, IdleCheck);
    }

    /// <summary>
    /// How long the voice stays loaded after its last piece: ten minutes, as the processor voices. Long enough to stay
    /// between replies of a chat that is read aloud; short enough to give its 2.5 GB back when voices are not in use.
    /// </summary>
    public TimeSpan IdleStop { get; set; } = TimeSpan.FromMinutes(10);

    public bool IsRunning => _process is { } p && Alive(p);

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

    /// <summary>True while a piece is being said: it must not be let go.</summary>
    public bool IsBusy => Volatile.Read(ref _busy) > 0;

    /// <summary>The model it speaks.</summary>
    public CardVoiceModel Voice => _voice;

    string ICardGuest.Name => _voice.GuestName;

    bool ICardGuest.HoldsMemory => IsRunning;

    /// <summary>Raised when the server starts or stops. May come from a background thread.</summary>
    public event Action? Changed;

    /// <summary>The start arguments, pinned by a test: the trial's (M30 step 1, "about 2.5 GB" was measured with them), with <c>--offline</c>.</summary>
    public static IReadOnlyList<string> Arguments(string model, string projector, int port) =>
    [
        "-m", model, "--mmproj", projector,
        "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture),
        "-c", "8192", "--no-webui", "--offline",
    ];

    /// <summary>
    /// The start arguments for a model, pinned by a test: Chatterbox's as above; Qwen3-TTS's the same with one server
    /// slot (<c>-np 1</c>, M30 step 4: the engine keeps about 1.2 GB of RAM per slot and opened four, 7.4 GB; with one,
    /// 3.8 GB, and DOG.ai asks one piece at a time).
    /// </summary>
    public static IReadOnlyList<string> Arguments(CardVoiceModel voice, string model, string projector, int port) =>
        voice.Kind == VoiceKind.Cloned ? [.. Arguments(model, projector, port), "-np", "1"] : Arguments(model, projector, port);

    /// <summary>
    /// The request for one piece of a cloned voice (M30 step 4), pinned by a test: the clip as kept, in base64 in the
    /// body (never a path, so nothing is written for it), 16-bit sound streamed, a cap on its length
    /// (<see cref="QwenTts.FramesFor"/>) and the trial's seed. No speed (the engine refuses one for Qwen3-TTS), no voice
    /// name and no transcript (its projector clones from the sound alone: the owner's decision 13).
    /// </summary>
    public static string ClonedRequestBody(string text, byte[] clip, int? frames = null) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["input"] = text,
        ["speaker_ref_b64"] = Convert.ToBase64String(clip),
        ["response_format"] = "pcm16",
        ["stream"] = true,
        ["n_predict"] = frames ?? QwenTts.FramesFor(text),
        ["seed"] = 1234,
    });

    /// <summary>
    /// The request for one piece, pinned by a test: its one voice, 16-bit sound streamed as it is made, a cap on its
    /// length (<see cref="Chatterbox.FramesFor"/>) and the trial's seed. No speed (Chatterbox refuses one) and never a
    /// speaker reference (cloning is step 4, and not with this model).
    /// </summary>
    public static string RequestBody(string text) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["input"] = text,
        ["voice"] = Chatterbox.Speaker,
        ["response_format"] = "pcm16",
        ["stream"] = true,
        ["n_predict"] = Chatterbox.FramesFor(text),
        ["seed"] = 1234,
    });

    public Task<AudioClip> SpeakAsync(string folder, string text, CancellationToken ct = default) => SpeakAsync(folder, text, null, ct);

    /// <param name="clip">A cloned voice's clip (Qwen3-TTS); not used by Chatterbox.</param>
    public async Task<AudioClip> SpeakAsync(string folder, string text, byte[]? clip, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new VoiceUnavailableException($"{_voice.Who} could not say that text.");
        if (_voice.Kind == VoiceKind.Cloned && clip is null) throw new VoiceUnavailableException(_voice.Words.Gone);
        Interlocked.Increment(ref _busy);
        try
        {
            // Every piece takes working memory on the card, so it asks at the door each time; a video that is asked
            // for meanwhile waits for the piece, then sends the voice off the card.
            IDisposable? entry = null;
            if (_door is not null && (entry = _door.Enter()) is null) throw new CardVoiceAwayException(_voice.Words.Video);
            using (entry)
            {
                for (var attempt = 0; ; attempt++)
                {
                    var (port, key) = await EnsureStartedAsync(folder, ct).ConfigureAwait(false);
                    try
                    {
                        Interlocked.Increment(ref _answering);
                        try
                        {
                            return await AskAsync(port, key, Body(text, clip), ct).ConfigureAwait(false);
                        }
                        finally
                        {
                            Interlocked.Decrement(ref _answering);
                            _lastUse = DateTime.UtcNow;
                        }
                    }
                    catch (Exception e) when (e is HttpRequestException or IOException && attempt == 0 && !ct.IsCancellationRequested)
                    {
                        // The program stopped between two pieces (let go for a picture) or while it spoke (it died):
                        // start it once more.
                        await StopAsync(port).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is HttpRequestException or IOException && !ct.IsCancellationRequested)
                    {
                        await StopAsync(port).ConfigureAwait(false);
                        throw new CardVoiceAwayException(_voice.Words.Failed("it stopped answering (" + e.Message + ")."), e);
                    }
                }
            }
        }
        finally
        {
            Interlocked.Decrement(ref _busy);
        }
    }

    /// <summary>For the real-engine test only: a cloned piece with a cap far above <see cref="QwenTts.FramesFor"/>, to see that the cap cuts nothing.</summary>
    internal async Task<AudioClip> AskUncappedAsync(string folder, string text, byte[] clip, CancellationToken ct = default)
    {
        var (port, key) = await EnsureStartedAsync(folder, ct).ConfigureAwait(false);
        return await AskAsync(port, key, ClonedRequestBody(text, clip, frames: 2000), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts the engine ahead of the first piece (read-aloud asks while the reply's first sentence is being written),
    /// when it can be on the card now. Any reason it cannot is said by the piece itself.
    /// </summary>
    public Task WarmUpAsync(string folder, CancellationToken ct = default) => WarmUpAsync(folder, null, ct);

    /// <summary>
    /// The same for a cloned voice: after the start, one tiny piece is said and thrown away, since the first piece after
    /// a load took twice as long as the rest (M30 step 4: 1.43 s against 0.7 s).
    /// </summary>
    public async Task WarmUpAsync(string folder, byte[]? clip, CancellationToken ct = default)
    {
        Interlocked.Increment(ref _busy);
        try
        {
            using var entry = _door?.Enter();
            if (_door is not null && entry is null) return;
            var (port, key) = await EnsureStartedAsync(folder, ct).ConfigureAwait(false);
            if (_voice.Kind == VoiceKind.Cloned && clip is not null && Interlocked.Exchange(ref _warmed, 1) == 0)
            {
                Interlocked.Increment(ref _answering);
                try { await AskAsync(port, key, ClonedRequestBody("Hello.", clip, frames: 12), ct).ConfigureAwait(false); }
                finally { Interlocked.Decrement(ref _answering); }
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Never thrown on: the first piece meets the same reason and has another voice say it.
        }
        finally
        {
            Interlocked.Decrement(ref _busy);
        }
    }

    [GeneratedRegex(@"rate=(\d+)")]
    private static partial Regex RatePattern();

    [GeneratedRegex(@"channels=(\d+)")]
    private static partial Regex ChannelsPattern();

    private string Body(string text, byte[]? clip) =>
        _voice.Kind == VoiceKind.Cloned && clip is not null ? ClonedRequestBody(text, clip) : RequestBody(text);

    private async Task<AudioClip> AskAsync(int port, string key, string body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/tts")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await _http.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            // A refused text (the engine says why in its answer, which holds no piece of the text).
            throw new VoiceUnavailableException($"{_voice.Who} could not say that text (the voice engine answered {(int)response.StatusCode}).");
        }
        var type = response.Content.Headers.ContentType?.ToString() ?? "";
        var rate = RatePattern().Match(type) is { Success: true } r ? int.Parse(r.Groups[1].Value, CultureInfo.InvariantCulture) : 24_000;
        var channels = ChannelsPattern().Match(type) is { Success: true } c ? Math.Max(1, int.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture)) : 1;
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes, ct).ConfigureAwait(false);
        var samples = Pcm16(bytes.GetBuffer().AsSpan(0, (int)bytes.Length), channels);
        if (samples.Length == 0) throw new VoiceUnavailableException($"{_voice.Who} could not say that text.");
        return new AudioClip(samples, rate);
    }

    /// <summary>16-bit little-endian sound as mono samples between -1 and 1 (several channels are averaged).</summary>
    public static float[] Pcm16(ReadOnlySpan<byte> data, int channels)
    {
        var frame = 2 * Math.Max(1, channels);
        var samples = new float[data.Length / frame];
        for (var i = 0; i < samples.Length; i++)
        {
            var sum = 0;
            for (var ch = 0; ch < channels; ch++) sum += BitConverter.ToInt16(data.Slice(i * frame + 2 * ch, 2));
            samples[i] = sum / (32768f * channels);
        }
        return samples;
    }

    /// <summary>
    /// One voice server measures the card and starts at a time, across both (M30 step 5): read-aloud warms a story's
    /// narrator and its characters' voices together, and two servers measuring at the same moment would both see the
    /// room only one of them has. The second measures once the first has loaded.
    /// </summary>
    private static readonly SemaphoreSlim StartTurn = new(1, 1);

    private async Task<(int Port, string Key)> EnsureStartedAsync(string folder, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        var startTurn = false;
        try
        {
            if (_process is { } running && Alive(running) && _key is { } k && string.Equals(_runningFolder, folder, StringComparison.OrdinalIgnoreCase))
                return (_port, k);
            StopProcess();

            var exe = _locator.Find() ?? throw new CardVoiceAwayException(_voice.Words.NoEngine);
            var pack = VoiceLibrary.ReadPack(folder);
            if (pack is null || pack.Kind != _voice.Kind || pack.Projector is not { } projector)
                throw new VoiceUnavailableException(_voice.Kind == VoiceKind.Cloned
                    ? $"The voice \"{QwenTts.Title}\" is not downloaded any more."
                    : $"The voice \"{Chatterbox.Title}\" is not downloaded any more.");

            // Measured before it comes on: with too little free, llama.cpp would spill into Windows' shared memory
            // and every piece would crawl. Another voice reads instead.
            await StartTurn.WaitAsync(ct).ConfigureAwait(false);
            startTurn = true;
            if (_meter is not null && await _meter.ReadAsync(ct).ConfigureAwait(false) is { } card && card.FreeBytes < _voice.NeedBytes)
                throw new CardVoiceAwayException(_voice.Words.NoRoom(card.FreeBytes));

            IsStarting = true;
            Changed?.Invoke();
            var port = EngineManager.FreePort();
            var key = Guid.NewGuid().ToString("N");
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
            };
            foreach (var arg in Arguments(_voice, pack.ModelFile, projector, port)) start.ArgumentList.Add(arg);
            EngineEnvironment.Clean(start);
            start.Environment["LLAMA_API_KEY"] = key;

            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => Remember(e.Data);
            process.ErrorDataReceived += (_, e) => Remember(e.Data);
            lock (_recentOutput) _recentOutput.Clear();
            EngineEnvironment.StartQuietly(process);
            _job.Add(process);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _process = process;

            var api = new LlamaApi(_http.Client, port, key);
            var clock = Stopwatch.StartNew();
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (process.HasExited)
                {
                    var why = EngineFailure.StartProblem(process.ExitCode) ?? ExitMessage("the voice engine stopped while starting.");
                    StopProcess();
                    throw new CardVoiceAwayException(_voice.Words.Failed(why));
                }
                if (await api.HealthAsync(ct).ConfigureAwait(false) == true) break;
                if (clock.Elapsed > StartTimeout)
                {
                    StopProcess();
                    throw new CardVoiceAwayException(_voice.Words.Failed("it took too long to start."));
                }
                await Task.Delay(150, ct).ConfigureAwait(false);
            }
            _port = port;
            _key = key;
            _runningFolder = folder;
            _warmed = 0;
            _lastUse = DateTime.UtcNow;
            return (port, key);
        }
        catch (OperationCanceledException)
        {
            if (_key is null) StopProcess();
            throw;
        }
        catch (Exception e) when (e is not (CardVoiceAwayException or VoiceUnavailableException or OutOfMemoryException))
        {
            // A program Windows will not start (damaged, blocked, not a program at all), a port taken, a refused
            // health check: the voice is away, and another voice reads.
            StopProcess();
            throw new CardVoiceAwayException(_voice.Words.Failed(e.Message), e);
        }
        finally
        {
            if (startTurn) StartTurn.Release();
            IsStarting = false;
            _gate.Release();
            Changed?.Invoke();
        }
    }

    public Task StopAsync() => StopAsync(null);

    /// <param name="only">Stop it only if it still runs on this port; null stops whatever runs.</param>
    private async Task StopAsync(int? only)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (only is { } port && port != _port) return;
            StopProcess();
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke();
    }

    /// <summary>Gives its graphics memory back for a picture, a chat model or "Unload everything". False while a piece is being said.</summary>
    public async Task<bool> LetGoAsync()
    {
        if (IsBusy) return false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (IsBusy) return false;
            StopProcess();
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Leaves the card for a video: the piece being said is finished (never cut off; the door makes a video wait for
    /// it), then the program stops. The next piece finds the door closed, and another voice reads until the video is done.
    /// </summary>
    public async Task<bool> StepOffAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            while (Volatile.Read(ref _answering) > 0) await Task.Delay(20, ct).ConfigureAwait(false);
            StopProcess();
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke();
        return true;
    }

    private void StopIfIdle()
    {
        if (_process is null || IsBusy || DateTime.UtcNow - _lastUse < IdleStop) return;
        _ = LetGoAsync();
    }

    private void StopProcess()
    {
        var process = _process;
        _process = null;
        _key = null;
        _runningFolder = null;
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

    private static bool Alive(Process process)
    {
        try { return !process.HasExited; }
        catch (InvalidOperationException) { return false; }
    }

    // The engine's lines stay in memory, only to explain a failed start; they are never written to the log.
    private void Remember(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (_recentOutput)
        {
            _recentOutput.Enqueue(line);
            while (_recentOutput.Count > 40) _recentOutput.Dequeue();
        }
    }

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

/// <summary>
/// The two speech servers (M30 step 4, the owner's decision 12): Chatterbox's and the cloned voices' (Qwen3-TTS). Each
/// loads its model when its voices are first used and lets it go when idle, so a story with Chatterbox as narrator and
/// a cloned voice for a character switches between them with no load. What stops one stops both where the voice engine
/// itself changes (a chat engine update, a voice engine install).
/// </summary>
public sealed class SpeechServers(SpeechServer chatterbox, SpeechServer cloned) : IDisposable
{
    public SpeechServer Chatterbox { get; } = chatterbox;

    public SpeechServer Cloned { get; } = cloned;

    public IReadOnlyList<SpeechServer> All => [Chatterbox, Cloned];

    /// <summary>Raised when either starts or stops. May come from a background thread.</summary>
    public event Action? Changed
    {
        add { Chatterbox.Changed += value; Cloned.Changed += value; }
        remove { Chatterbox.Changed -= value; Cloned.Changed -= value; }
    }

    public bool IsRunning => Chatterbox.IsRunning || Cloned.IsRunning;

    public bool IsStarting => Chatterbox.IsStarting || Cloned.IsStarting;

    public bool IsBusy => Chatterbox.IsBusy || Cloned.IsBusy;

    /// <summary>The one that speaks a voice of this kind.</summary>
    public SpeechServer For(VoiceKind kind) => kind == VoiceKind.Cloned ? Cloned : Chatterbox;

    public async Task StopAsync()
    {
        await Chatterbox.StopAsync().ConfigureAwait(false);
        await Cloned.StopAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        Chatterbox.Dispose();
        Cloned.Dispose();
    }
}
