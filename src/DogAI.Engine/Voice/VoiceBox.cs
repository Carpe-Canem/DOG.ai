using System.Runtime.Versioning;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using DogAI.Core.Settings;
using DogAI.Core.Voice;
using SherpaOnnx;

namespace DogAI.Engine.Voice;

/// <summary>
/// Speaks with Kokoro, Piper and Supertonic voices (sherpa-onnx, on the processor) and with the voices that come with Windows.
/// A downloaded voice is loaded the first time it speaks and let go after ten idle minutes. One piece of text is
/// turned into sound at a time. Chatterbox (M30 step 3) is handed to the speech server on the graphics card
/// (<see cref="ICardSpeech"/>); when it cannot be on the card, another voice says the piece and <see cref="StandIn"/>
/// says why.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class VoiceBox : ISpeechSynthesizer, IDisposable
{
    private static readonly TimeSpan IdleUnload = TimeSpan.FromMinutes(10);
    private const int WindowsSampleRate = 22_050;

    private readonly ISettingsStore _settings;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (OfflineTts Tts, DateTime LastUse)> _loaded = [];
    private readonly Timer _idleTimer;
    private IReadOnlyList<VoiceOption>? _windowsVoices;
    private (string? Folder, DateTime At, IReadOnlyList<VoicePack> Packs)? _packs;
    private readonly ICardSpeech? _card;
    private readonly ICardSpeech? _cloned;
    private readonly IClonedVoiceStore? _clones;
    private readonly Dictionary<long, byte[]> _clips = [];
    private volatile string? _standIn;
    private readonly VoiceSpeeds? _speeds;

    /// <param name="card">Speaks Chatterbox on the graphics card; null where there is none (tests): it then always stands aside.</param>
    /// <param name="cloned">Speaks the owner's cloned voices on the graphics card (Qwen3-TTS, M30 step 4); null the same way.</param>
    /// <param name="clones">The owner's cloned voices (names and clips); null where there are none (tests).</param>
    /// <param name="speeds">Every voice's own speed (M36); null: every voice speaks at the general speed (tests).</param>
    public VoiceBox(ISettingsStore settings, ICardSpeech? card = null, ICardSpeech? cloned = null, IClonedVoiceStore? clones = null,
        VoiceSpeeds? speeds = null)
    {
        _settings = settings;
        _card = card;
        _cloned = cloned;
        _clones = clones;
        _speeds = speeds;
        if (clones is not null) clones.Changed += ForgetClips;
        _idleTimer = new Timer(_ => UnloadIdle(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public async Task<IReadOnlyList<VoiceOption>> VoicesAsync(CancellationToken ct = default)
    {
        var packs = await PacksAsync(ct).ConfigureAwait(false);
        // The owner's cloned voices are listed while Qwen3-TTS is on this PC: without it they cannot speak.
        var cloned = packs.Any(p => p.Kind == VoiceKind.Cloned) && _clones is not null
            ? (await _clones.ListAsync(ct).ConfigureAwait(false))
                .Select(v => new VoiceOption(VoiceId.Cloned(v.Id), v.Name, ClonedVoices.Group, null, CardVoices.Mark(VoiceKind.Cloned))).ToList()
            : [];
        return await Task.Run(() => packs.SelectMany(VoiceLibrary.Options).Concat(cloned).Concat(WindowsVoices()).ToList(), ct).ConfigureAwait(false);
    }

    /// <summary>A cloned voice's clip is held in memory once it has spoken, until a voice is added, renamed or deleted.</summary>
    private void ForgetClips()
    {
        lock (_clips) _clips.Clear();
    }

    private async Task<byte[]?> ClipAsync(VoiceId voice, CancellationToken ct)
    {
        if (voice.ClonedId is not { } id || _clones is null) return null;
        lock (_clips)
            if (_clips.TryGetValue(id, out var held)) return held;
        var clip = await _clones.ClipAsync(id, ct).ConfigureAwait(false);
        if (clip is not null) lock (_clips) _clips[id] = clip;
        return clip;
    }

    /// <summary>Forget the remembered list of downloaded voices (after a download or delete).</summary>
    public void Refresh() => _packs = null;

    /// <summary>The downloaded voice packs, looked up again at most every 20 seconds.</summary>
    public async Task<IReadOnlyList<VoicePack>> PacksAsync(CancellationToken ct = default)
    {
        var folder = (await _settings.LoadAsync(ct).ConfigureAwait(false)).VoiceFolder();
        if (_packs is { } p && p.Folder == folder && DateTime.UtcNow - p.At < TimeSpan.FromSeconds(20)) return p.Packs;
        var packs = await Task.Run(() => VoiceLibrary.Packs(folder), ct).ConfigureAwait(false);
        _packs = (folder, DateTime.UtcNow, packs);
        return packs;
    }

    /// <summary>
    /// Why the last piece meant for a card voice was said by another, with the voice that said it, or null once a card
    /// voice has spoken again.
    /// </summary>
    public string? StandIn => _standIn;

    public async Task<VoiceId?> ResolveAsync(VoiceId? wanted, CancellationToken ct = default)
    {
        var settings = await _settings.LoadAsync(ct).ConfigureAwait(false);
        var voices = await VoicesAsync(ct).ConfigureAwait(false);
        bool Has(VoiceId? id) => id is not null && voices.Any(v => v.Id == id);
        if (Has(wanted)) return wanted;
        var chosen = VoiceId.Parse(settings.Voice);
        if (Has(chosen)) return chosen;
        // Without a choice: Kokoro's preferred voice, then any downloaded voice, then Windows. A voice on the graphics
        // card is never picked by itself (M30 step 3): it holds 2.5 GB of the card, so only the owner's choice puts it there.
        var processor = voices.Where(v => !CardVoices.OnCard(v.Id.Kind)).ToList();
        return processor.FirstOrDefault(v => v.Id is { Kind: VoiceKind.Kokoro, Speaker: KokoroVoices.Preferred })?.Id
               ?? processor.FirstOrDefault(v => v.Id.Kind != VoiceKind.Windows)?.Id
               ?? processor.FirstOrDefault()?.Id;
    }

    /// <summary>
    /// The speed a voice speaks at for a piece (M36): its own (<see cref="VoiceSpeeds"/>), else the general speed. Asked
    /// for the voice that actually says the piece, so a stand-in speaks at its own speed, never the absent voice's.
    /// </summary>
    internal static float SpeedOf(VoiceSpeeds? speeds, VoiceId voice, float general) =>
        speeds?.For(voice, general) ?? Math.Clamp(float.IsFinite(general) ? general : 1f, 0.5f, 2f);

    /// <param name="speed">The general speed (Settings › Voice's <b>Speed</b>): a voice with a speed of its own speaks at that instead.</param>
    public async Task<AudioClip> SynthesizeAsync(string text, VoiceId voice, float speed, CancellationToken ct = default)
    {
        var general = Math.Clamp(float.IsFinite(speed) ? speed : 1f, 0.5f, 2f);
        speed = SpeedOf(_speeds, voice, general);
        switch (voice.Kind)
        {
            case VoiceKind.Windows:
                return await Task.Run(() => SpeakWithWindows(text, voice.Model, speed), ct).ConfigureAwait(false);
            case VoiceKind.Chatterbox or VoiceKind.Cloned:
                return await OnCardAsync(text, voice, general, ct).ConfigureAwait(false);
            case VoiceKind.Kokoro or VoiceKind.Piper or VoiceKind.Supertonic:
                break;
            default:
                throw new VoiceUnavailableException($"DOG.ai can’t speak with the voice \"{voice.Describe()}\".");
        }

        var pack = (await PacksAsync(ct).ConfigureAwait(false)).FirstOrDefault(p => p.Name.Equals(voice.Model, StringComparison.OrdinalIgnoreCase))
                   ?? throw new VoiceUnavailableException($"The voice \"{VoiceCatalog.Title(voice.Model)}\" isn’t downloaded anymore.");
        var speaker = pack.Kind switch
        {
            VoiceKind.Kokoro => pack.Speakers.ToList().IndexOf(voice.Speaker ?? ""),
            VoiceKind.Supertonic => SupertonicVoices.Sid(voice.Speaker ?? ""),
            VoiceKind.Piper => 0,
            _ => throw new VoiceUnavailableException($"The voice \"{VoiceCatalog.Title(pack.Name)}\" isn’t a sherpa-onnx voice."),
        };
        if (speaker < 0) throw new VoiceUnavailableException($"The voice pack has no voice called {voice.Speaker}.");

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                var tts = Load(pack, voice.Speaker);
                // When the voice cannot pronounce the text, sherpa-onnx returns an empty result whose properties throw.
                try
                {
                    var audio = pack.Kind == VoiceKind.Supertonic
                        ? tts.GenerateWithConfig(text, SupertonicRequest(voice.Speaker ?? "", speaker, speed), (_, _, _, _) => 1)
                        : tts.Generate(text, speed, speaker);
                    if (audio is null || audio.NumSamples <= 0 || audio.SampleRate <= 0)
                        throw new VoiceUnavailableException($"The voice \"{VoiceCatalog.Title(pack.Name)}\" couldn’t say that text.");
                    return new AudioClip(audio.Samples, audio.SampleRate);
                }
                catch (NullReferenceException e)
                {
                    throw new VoiceUnavailableException($"The voice \"{VoiceCatalog.Title(pack.Name)}\" couldn’t say that text.", e);
                }
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// A piece for a voice on the graphics card. When the card voice cannot be there now (no voice engine, a video being
    /// made, no room, a failed start), the stand-in voice says it, and <see cref="StandIn"/> says why.
    /// <para>
    /// The engine refuses a speed for these voices, so the finished piece has its pace changed here (M36,
    /// <see cref="VoicePace"/>, held to <see cref="CardVoices.PaceRange"/>); what is sent to the engine never changes.
    /// A stand-in is handed the general speed and speaks at its own: its piece is never changed here.
    /// </para>
    /// </summary>
    private async Task<AudioClip> OnCardAsync(string text, VoiceId voice, float general, CancellationToken ct)
    {
        var model = voice.Kind == VoiceKind.Cloned ? CardVoiceModel.Cloned : CardVoiceModel.Chatterbox;
        var (pack, reference) = await CardPackAsync(voice, ct).ConfigureAwait(false);
        if (pack is null) throw new VoiceUnavailableException($"The voice \"{voice.Describe()}\" isn’t downloaded anymore.");
        if (voice.Kind == VoiceKind.Cloned && reference is null) throw new VoiceUnavailableException(model.Words.Gone);
        try
        {
            var speech = voice.Kind == VoiceKind.Cloned ? _cloned : _card;
            if (speech is null) throw new CardVoiceAwayException(model.Words.NoEngine);
            var clip = await speech.SpeakAsync(pack.Folder, text, reference, ct).ConfigureAwait(false);
            _standIn = null;
            // At 1 the engine's own clip goes on as it is.
            return VoicePace.Change(clip, CardVoices.PaceFor(SpeedOf(_speeds, voice, general)));
        }
        catch (Exception e) when (e is CardVoiceAwayException or VoiceUnavailableException)
        {
            // Away (no engine, a video, no room, a failed start), or this one piece could not be said: another voice
            // says it, so a reading never stops for a card voice.
            var why = e is CardVoiceAwayException ? e.Message : model.Words.OnePiece;
            var standIn = await StandInVoiceAsync(ct).ConfigureAwait(false)
                          ?? throw new VoiceUnavailableException(why, e);
            _standIn = CardVoiceWords.StandingIn(why, standIn);
            return await SynthesizeAsync(text, standIn, general, ct).ConfigureAwait(false);
        }
    }

    public async Task WarmUpAsync(VoiceId voice, CancellationToken ct = default)
    {
        var speech = voice.Kind == VoiceKind.Cloned ? _cloned : _card;
        if (speech is null || !CardVoices.OnCard(voice.Kind)) return;
        try
        {
            var (pack, reference) = await CardPackAsync(voice, ct).ConfigureAwait(false);
            // A cloned voice that was deleted starts nothing: its pieces are read by another voice.
            if (pack is null || (voice.Kind == VoiceKind.Cloned && reference is null)) return;
            await speech.WarmUpAsync(pack.Folder, reference, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Never thrown on (nobody waits for a warm-up): the first piece meets the same reason, the database's
            // included, and has another voice say it or says why.
        }
    }

    /// <summary>
    /// A card voice's model folder, and a cloned voice's clip: Chatterbox by its folder; a cloned voice by the Qwen3-TTS
    /// folder (any one: its voices are the owner's, not the folder's) and the clip kept in the database.
    /// </summary>
    private async Task<(VoicePack? Pack, byte[]? Clip)> CardPackAsync(VoiceId voice, CancellationToken ct)
    {
        var packs = await PacksAsync(ct).ConfigureAwait(false);
        if (voice.Kind == VoiceKind.Cloned)
            return (packs.FirstOrDefault(p => p.Kind == VoiceKind.Cloned), await ClipAsync(voice, ct).ConfigureAwait(false));
        return (packs.FirstOrDefault(p => p.Kind == voice.Kind && p.Name.Equals(voice.Model, StringComparison.OrdinalIgnoreCase)), null);
    }

    /// <summary>
    /// Who reads while a card voice cannot: the default voice from settings when it is not a card voice itself, else
    /// Kokoro's preferred voice, else any downloaded voice on the processor, else a Windows voice.
    /// </summary>
    public async Task<VoiceId?> StandInVoiceAsync(CancellationToken ct = default)
    {
        var settings = await _settings.LoadAsync(ct).ConfigureAwait(false);
        var voices = (await VoicesAsync(ct).ConfigureAwait(false)).Where(v => !CardVoices.OnCard(v.Id.Kind)).ToList();
        var chosen = VoiceId.Parse(settings.Voice);
        if (chosen is not null && voices.Any(v => v.Id == chosen)) return chosen;
        return voices.FirstOrDefault(v => v.Id is { Kind: VoiceKind.Kokoro, Speaker: KokoroVoices.Preferred })?.Id
               ?? voices.FirstOrDefault(v => v.Id.Kind != VoiceKind.Windows)?.Id
               ?? voices.FirstOrDefault()?.Id;
    }

    /// <summary>Gets a loaded voice, loading it if needed. Called under the gate.</summary>
    private OfflineTts Load(VoicePack pack, string? speaker)
    {
        var language = pack.Kind == VoiceKind.Kokoro ? KokoroVoices.Language(speaker ?? "") ?? "en-us" : "";
        var key = pack.Folder + "|" + language;
        if (_loaded.TryGetValue(key, out var entry))
        {
            _loaded[key] = (entry.Tts, DateTime.UtcNow);
            return entry.Tts;
        }
        // Keep at most two voices loaded; each Kokoro pack holds a few hundred MB.
        while (_loaded.Count >= 2)
        {
            var oldest = _loaded.MinBy(kv => kv.Value.LastUse);
            oldest.Value.Tts.Dispose();
            _loaded.Remove(oldest.Key);
        }
        var config = pack.Kind switch
        {
            VoiceKind.Kokoro => KokoroConfig(pack, language),
            VoiceKind.Supertonic => SupertonicConfig(pack),
            VoiceKind.Piper => PiperConfig(pack),
            _ => throw new VoiceUnavailableException($"The voice \"{VoiceCatalog.Title(pack.Name)}\" isn’t a sherpa-onnx voice."),
        };
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 4, 2, 8);
        config.Model.Provider = "cpu";
        config.MaxNumSentences = 1;
        OfflineTts tts;
        try
        {
            tts = new OfflineTts(config);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new VoiceUnavailableException($"The voice \"{VoiceCatalog.Title(pack.Name)}\" couldn’t be loaded: {e.Message}", e);
        }
        if (tts.SampleRate <= 0)
        {
            tts.Dispose();
            throw new VoiceUnavailableException($"The voice \"{VoiceCatalog.Title(pack.Name)}\" couldn’t be loaded. Its files may be incomplete.");
        }
        if (pack.Kind == VoiceKind.Supertonic && tts.NumSpeakers != SupertonicVoices.Names.Count)
        {
            var found = tts.NumSpeakers;
            tts.Dispose();
            throw new VoiceUnavailableException(
                $"The voice \"{VoiceCatalog.Title(pack.Name)}\" holds {found} voices where DOG.ai expects {SupertonicVoices.Names.Count}. Download it again in " + DogAI.Core.Text.ScreenNames.Name(DogAI.Core.Models.ModelsPlaces.GetVoiceName) + ".");
        }
        _loaded[key] = (tts, DateTime.UtcNow);
        return tts;
    }

    /// <summary>
    /// Supertonic's package (M30 step 2): four int8 models, its settings, its character table and the ten voices'
    /// styles. It is asked through <see cref="SupertonicRequest"/>, never through Generate's plain speed and speaker.
    /// </summary>
    private static OfflineTtsConfig SupertonicConfig(VoicePack pack)
    {
        string In(string name) => Path.Combine(pack.Folder, name);
        var config = new OfflineTtsConfig();
        config.Model.Supertonic.DurationPredictor = In("duration_predictor.int8.onnx");
        config.Model.Supertonic.TextEncoder = In("text_encoder.int8.onnx");
        config.Model.Supertonic.VectorEstimator = In("vector_estimator.int8.onnx");
        config.Model.Supertonic.Vocoder = In("vocoder.int8.onnx");
        config.Model.Supertonic.TtsJson = In("tts.json");
        config.Model.Supertonic.UnicodeIndexer = In("unicode_indexer.bin");
        config.Model.Supertonic.VoiceStyle = In("voice.bin");
        return config;
    }

    /// <summary>One sentence for Supertonic: its voice number, eight steps, English, and the voice's own pace times the
    /// owner's speed (so every voice speaks at Kokoro's pace at the owner's 1.0).</summary>
    internal static OfflineTtsGenerationConfig SupertonicRequest(string name, int sid, float ownerSpeed)
    {
        var request = new OfflineTtsGenerationConfig
        {
            Sid = sid,
            NumSteps = SupertonicVoices.Steps,
            Speed = SupertonicVoices.Speed(name, ownerSpeed),
        };
        request.Extra["lang"] = SupertonicVoices.Language;
        return request;
    }

    private static OfflineTtsConfig KokoroConfig(VoicePack pack, string language)
    {
        string In(string name) => Path.Combine(pack.Folder, name);
        // English voices read words from the pack's pronunciation lists (American or British), Chinese ones from the
        // Chinese list; everything else, and words not in a list, goes through espeak-ng.
        var lexicons = language switch
        {
            "en-us" => new[] { "lexicon-us-en.txt", "lexicon-zh.txt" },
            "en" => ["lexicon-gb-en.txt", "lexicon-zh.txt"],
            "cmn" => ["lexicon-zh.txt", "lexicon-us-en.txt"],
            _ => [],
        };
        var config = new OfflineTtsConfig();
        config.Model.Kokoro.Model = pack.ModelFile;
        config.Model.Kokoro.Voices = In("voices.bin");
        config.Model.Kokoro.Tokens = In("tokens.txt");
        config.Model.Kokoro.DataDir = In("espeak-ng-data");
        if (Directory.Exists(In("dict"))) config.Model.Kokoro.DictDir = In("dict");
        config.Model.Kokoro.Lexicon = string.Join(',', lexicons.Select(In).Where(File.Exists));
        config.Model.Kokoro.Lang = language;
        if (language == "cmn")
            config.RuleFsts = string.Join(',', new[] { "phone-zh.fst", "date-zh.fst", "number-zh.fst" }.Select(In).Where(File.Exists));
        return config;
    }

    private static OfflineTtsConfig PiperConfig(VoicePack pack)
    {
        var config = new OfflineTtsConfig();
        config.Model.Vits.Model = pack.ModelFile;
        config.Model.Vits.Tokens = Path.Combine(pack.Folder, "tokens.txt");
        config.Model.Vits.DataDir = Path.Combine(pack.Folder, "espeak-ng-data");
        return config;
    }

    private IReadOnlyList<VoiceOption> WindowsVoices()
    {
        if (_windowsVoices is not null) return _windowsVoices;
        try
        {
            using var synth = new SpeechSynthesizer();
            _windowsVoices = synth.GetInstalledVoices()
                .Where(v => v.Enabled)
                .Select(v => new VoiceOption(new VoiceId(VoiceKind.Windows, v.VoiceInfo.Name),
                    $"{v.VoiceInfo.Name.Replace("Microsoft ", "")} ({v.VoiceInfo.Culture.DisplayName}, {v.VoiceInfo.Gender.ToString().ToLowerInvariant()})",
                    "Windows voices", v.VoiceInfo.Culture.Name))
                .ToList();
        }
        catch (Exception e) when (e is PlatformNotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            _windowsVoices = [];
        }
        return _windowsVoices;
    }

    private static AudioClip SpeakWithWindows(string text, string name, float speed)
    {
        try
        {
            using var synth = new SpeechSynthesizer();
            synth.SelectVoice(name);
            // Windows' rate runs from -10 to 10; each step is roughly 1.1 times faster or slower.
            synth.Rate = Math.Clamp((int)Math.Round(Math.Log(speed) / Math.Log(1.1)), -10, 10);
            using var stream = new MemoryStream();
            synth.SetOutputToAudioStream(stream, new SpeechAudioFormatInfo(WindowsSampleRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            synth.Speak(text);
            synth.SetOutputToNull();
            var bytes = stream.ToArray();
            var samples = new float[bytes.Length / 2];
            for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
            return new AudioClip(samples, WindowsSampleRate);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException)
        {
            throw new VoiceUnavailableException($"The Windows voice \"{name}\" couldn’t speak: {e.Message}", e);
        }
    }

    private void UnloadIdle()
    {
        if (!_gate.Wait(0)) return;
        try
        {
            foreach (var key in _loaded.Where(kv => DateTime.UtcNow - kv.Value.LastUse > IdleUnload).Select(kv => kv.Key).ToList())
            {
                _loaded[key].Tts.Dispose();
                _loaded.Remove(key);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        if (_clones is not null) _clones.Changed -= ForgetClips;
        _idleTimer.Dispose();
        _gate.Wait();
        foreach (var entry in _loaded.Values) entry.Tts.Dispose();
        _loaded.Clear();
    }
}
