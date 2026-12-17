using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using DogAI.Core;
using DogAI.Core.Privacy;
using DogAI.Core.Settings;
using DogAI.Core.Voice;
using DogAI.Data;
using DogAI.Engine;
using DogAI.Engine.Voice;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>
/// Cloned voices (M30 step 4): the clip's rules, the saved name of a voice, Qwen3-TTS's files, switches and request, the
/// voice box sending a cloned voice to its own server with its clip, the microphone at 24 kHz, and the table: kept only
/// in the database, locked with it, carried by backups, and gone from the disk when deleted.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class ClonedVoiceTests : IDisposable
{
    private const int Rounds = 1000;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-cloned-" + Guid.NewGuid().ToString("N"));

    public ClonedVoiceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Sound with no quiet moment (so a piece of it is found only where the clip is), at any rate.</summary>
    internal static float[] Noise(double seconds, int rate, int seed = 1)
    {
        var random = new Random(seed);
        var samples = new float[(int)(seconds * rate)];
        for (var i = 0; i < samples.Length; i++) samples[i] = (float)(0.1 + 0.3 * random.NextDouble()) * (i % 2 == 0 ? 1 : -1);
        return samples;
    }

    internal static byte[] AClip(double seconds = 8, int seed = 1) => ClonedVoices.Clip(Noise(seconds, ClonedVoices.SampleRate, seed), ClonedVoices.SampleRate);

    /// <summary>64 bytes from the middle of a clip's sound: what a search of the disk looks for.</summary>
    private static byte[] Piece(byte[] clip) => clip.AsSpan(clip.Length / 2, 64).ToArray();

    // ---- The clip ----

    [Fact]
    public void A_clip_of_any_rate_is_written_anew_at_24_khz_and_cut_to_30_seconds()
    {
        var from16 = ClonedVoices.Clip(Noise(40, 16_000), 16_000);
        Assert.Null(ClonedVoices.Problem(from16));
        Assert.Equal(30, ClonedVoices.SecondsOf(from16), 3);
        Assert.Equal(44 + 30 * 24_000 * 2, from16.Length);

        var from48 = ClonedVoices.Clip(Noise(10, 48_000), 48_000);
        Assert.Null(ClonedVoices.Problem(from48));
        Assert.Equal(10, ClonedVoices.SecondsOf(from48), 3);
        Assert.Equal(24_000, Wav.Read(from48).SampleRate);
        Assert.Equal("0:10", ClonedVoices.Length(ClonedVoices.SecondsOf(from48)));
    }

    [Fact]
    public void Only_a_plain_wav_of_5_to_30_seconds_with_sound_in_it_may_be_a_clip()
    {
        Assert.Null(ClonedVoices.Problem(AClip(5)));
        Assert.Null(ClonedVoices.Problem(AClip(30)));
        Assert.Contains("at least 5 seconds", ClonedVoices.Problem(AClip(4.5)));
        Assert.Contains("30 seconds at most", ClonedVoices.Problem(Wav.Write(new AudioClip(Noise(31, 24_000), 24_000))));
        Assert.Contains("silent", ClonedVoices.Problem(Wav.Write(new AudioClip(new float[24_000 * 8], 24_000))));
        Assert.NotNull(ClonedVoices.Problem(Wav.Write(new AudioClip(Noise(8, 16_000), 16_000))));
        Assert.NotNull(ClonedVoices.Problem(null));
        Assert.NotNull(ClonedVoices.Problem([1, 2, 3]));
        // Anything after the sound (a tag, a second chunk) is refused: only what DOG.ai wrote is kept.
        Assert.NotNull(ClonedVoices.Problem([.. AClip(), .. "LIST\u0004\0\0\0INFO"u8.ToArray()]));
        var stereo = AClip();
        BinaryPrimitives.WriteInt16LittleEndian(stereo.AsSpan(22), 2);
        Assert.NotNull(ClonedVoices.Problem(stereo));
    }

    [Fact]
    public void A_name_is_one_line_of_at_most_40_letters()
    {
        Assert.Equal("Grandad reading", ClonedVoices.CleanName("  Grandad \r\n  reading "));
        Assert.Null(ClonedVoices.CleanName(" \n "));
        Assert.Equal("Give the voice a name.", ClonedVoices.NameProblem(""));
        Assert.NotNull(ClonedVoices.NameProblem(new string('a', 41)));
        Assert.Null(ClonedVoices.NameProblem(new string('a', 40)));
        Assert.Contains("your own", ClonedVoices.Consent);
    }

    // ---- The voice's saved name, and its mark ----

    [Fact]
    public void A_cloned_voice_is_saved_by_its_row_and_marked_as_using_the_card()
    {
        var id = VoiceId.Cloned(12);
        Assert.Equal("cloned:12", id.ToString());
        Assert.Equal(id, VoiceId.Parse("cloned:12"));
        Assert.Equal(12, id.ClonedId);
        Assert.Null(new VoiceId(VoiceKind.Kokoro, "k", "af_heart").ClonedId);
        foreach (var bad in new[] { "cloned:", "cloned:0", "cloned:-3", "cloned:x", "cloned:1/2", "cloned:1.5" })
            Assert.Null(VoiceId.Parse(bad));
        Assert.Equal("A cloned voice", id.Describe());
        Assert.True(CardVoices.OnCard(VoiceKind.Cloned));
        Assert.Equal("Uses the graphics card · about 4.6 GB", CardVoices.Mark(VoiceKind.Cloned));
    }

    [Fact]
    public void Its_words_name_the_cloned_voice_and_chatterboxs_stay_as_they_were()
    {
        var words = CardVoiceModel.Cloned.Words;
        Assert.Equal("A video is being made, so the cloned voice keeps off the graphics card until it’s done.", words.Video);
        Assert.Equal("The graphics card has no room for the cloned voice now (about 2.7 GB free, and it needs about 5.0 GB).", words.NoRoom((long)(2.7 * 1024 * 1024 * 1024)));
        Assert.StartsWith("The cloned voice requires the voice engine", words.NoEngine);
        Assert.Equal("The cloned voice couldn’t say one piece of the text.", words.OnePiece);
        // Step 3's words, letter for letter, as reworded in M32 step 3 (the owner's approval, 2026-11-25).
        Assert.Equal("A video is being made, so Chatterbox keeps off the graphics card until it’s done.", CardVoiceWords.Video);
        Assert.Equal("The graphics card has no room for Chatterbox now (about 2.7 GB free, and it needs about 3.0 GB).", CardVoiceWords.NoRoom((long)(2.7 * 1024 * 1024 * 1024)));
        Assert.Equal("Chatterbox couldn’t start: x", CardVoiceWords.Failed("x"));
        Assert.Equal("Chatterbox couldn’t say one piece of the text.", CardVoiceWords.OnePiece);
        Assert.StartsWith("Chatterbox requires the voice engine, which isn’t installed.", CardVoiceWords.NoEngine);
    }

    // ---- Qwen3-TTS: files, switches, request ----

    [Fact]
    public void Qwen3_tts_is_pinned_as_the_trial_had_it()
    {
        Assert.Equal(["Qwen3-TTS-12Hz-1.7B-Base-Q8_0.gguf", "mmproj-Qwen3-TTS-12Hz-1.7B-Base-Q8_0.gguf"], QwenTts.Files.Select(f => f.Name));
        Assert.Equal(1_847_874_400, QwenTts.Model.Bytes);
        Assert.Equal("ac7931aeb2e7aad1a6ed6602d353a5679c9d096b18ce8204ac730a8408d572e1", QwenTts.Model.Sha256);
        Assert.Equal(446_422_912, QwenTts.Projector.Bytes);
        Assert.Equal("6fd65188839bcd6ecc91b277ad471e22a0edfada4699a0fe82f1165c18cfcce2", QwenTts.Projector.Sha256);
        var listed = Assert.Single(VoiceCatalog.All, d => d.Kind == VoiceKind.Cloned);
        Assert.Equal("ggml-org/Qwen3-TTS-12Hz-1.7B-Base-GGUF", listed.Repo);
        Assert.Equal(QwenTts.Files, listed.Pinned);
        Assert.Equal(QwenTts.Folder, listed.Target);
    }

    [Fact]
    public void Its_server_has_one_slot_and_each_piece_brings_the_clip_and_nothing_else()
    {
        Assert.Equal(["-m", "m.gguf", "--mmproj", "p.gguf", "--host", "127.0.0.1", "--port", "5123", "-c", "8192", "--no-webui", "--offline", "-np", "1"],
            SpeechServer.Arguments(CardVoiceModel.Cloned, "m.gguf", "p.gguf", 5123));
        // Chatterbox's switches are step 3's, whichever way they are asked for.
        Assert.Equal(SpeechServer.Arguments("m.gguf", "p.gguf", 5123), SpeechServer.Arguments(CardVoiceModel.Chatterbox, "m.gguf", "p.gguf", 5123));

        var clip = AClip();
        var body = JsonDocument.Parse(SpeechServer.ClonedRequestBody("Hello there.", clip)).RootElement;
        Assert.Equal(["input", "speaker_ref_b64", "response_format", "stream", "n_predict", "seed"], body.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Hello there.", body.GetProperty("input").GetString());
        Assert.Equal(clip, Convert.FromBase64String(body.GetProperty("speaker_ref_b64").GetString()!));
        Assert.Equal("pcm16", body.GetProperty("response_format").GetString());
        Assert.Equal(84, body.GetProperty("n_predict").GetInt32());
        Assert.Equal(1234, body.GetProperty("seed").GetInt32());

        Assert.Equal(60, QwenTts.FramesFor(""));
        Assert.Equal(494, QwenTts.FramesFor(new string('a', 217))); // took 141 frames in the measurement
        Assert.Equal(1500, QwenTts.FramesFor(new string('a', 5000)));
    }

    /// <summary>Qwen3-TTS's two files as headers only, with the keys DOG.ai knows them by.</summary>
    internal static string QwenFolder(string voiceFolder, bool speakerEncoder = true)
    {
        var dir = Path.Combine(voiceFolder, QwenTts.Folder);
        VideoModelsTests.WriteGguf(Path.Combine(dir, QwenTts.Model.Name), ("general.architecture", "qwen3tts"), ("general.type", "model"));
        VideoModelsTests.WriteGguf(Path.Combine(dir, QwenTts.Projector.Name), speakerEncoder
            ? [("general.architecture", "clip"), ("general.type", "mmproj"), ("clip.gen.audio.projector_type", "qwen3tts_gen"), ("clip.audio.projector_type", "qwen3tts_spkenc")]
            : [("general.architecture", "clip"), ("general.type", "mmproj"), ("clip.gen.audio.projector_type", "qwen3tts_gen")]);
        return dir;
    }

    [Fact]
    public void Qwen3_tts_is_known_by_its_headers_and_only_with_its_speaker_encoder()
    {
        var voice = Path.Combine(_root, "voice");
        var dir = QwenFolder(voice);
        var pack = Assert.Single(VoiceLibrary.Packs(voice));
        Assert.Equal(VoiceKind.Cloned, pack.Kind);
        Assert.Equal(Path.Combine(dir, QwenTts.Projector.Name), pack.Projector);
        Assert.Empty(VoiceLibrary.Options(pack)); // its voices are the owner's, from the database

        var blind = Path.Combine(_root, "blind");
        QwenFolder(blind, speakerEncoder: false);
        Assert.Empty(VoiceLibrary.Packs(blind));
    }

    // ---- The voice box ----

    private sealed class MemoryClones : IClonedVoiceStore
    {
        public readonly List<ClonedVoice> Rows = [];
        public event Action? Changed;

        public Task<IReadOnlyList<ClonedVoice>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ClonedVoice>>(Rows.Select(r => new ClonedVoice { Id = r.Id, Name = r.Name, Seconds = r.Seconds }).ToList());

        public Task<byte[]?> ClipAsync(long id, CancellationToken ct = default) => Task.FromResult(Rows.FirstOrDefault(r => r.Id == id)?.Clip);

        public Task<ClonedVoice> AddAsync(string name, byte[] clip, CancellationToken ct = default)
        {
            var row = new ClonedVoice { Id = Rows.Count + 1, Name = name, Seconds = ClonedVoices.SecondsOf(clip), Clip = clip };
            Rows.Add(row);
            Changed?.Invoke();
            return Task.FromResult(row);
        }

        public Task RenameAsync(long id, string name, CancellationToken ct = default) => Task.CompletedTask;

        public Task DeleteAsync(long id, CancellationToken ct = default)
        {
            Rows.RemoveAll(r => r.Id == id);
            Changed?.Invoke();
            return Task.CompletedTask;
        }
    }

    private sealed class HeardCard(string? away = null) : ICardSpeech
    {
        public readonly List<(string Folder, string Text, byte[]? Clip)> Heard = [];
        public readonly List<byte[]?> Warmed = [];

        public Task<AudioClip> SpeakAsync(string folder, string text, CancellationToken ct = default) => SpeakAsync(folder, text, null, ct);

        public Task<AudioClip> SpeakAsync(string folder, string text, byte[]? clip, CancellationToken ct = default)
        {
            Heard.Add((folder, text, clip));
            if (away is not null) throw new CardVoiceAwayException(away);
            return Task.FromResult(new AudioClip(new float[2400], 24_000));
        }

        public Task WarmUpAsync(string folder, CancellationToken ct = default) => WarmUpAsync(folder, null, ct);

        public Task WarmUpAsync(string folder, byte[]? clip, CancellationToken ct = default)
        {
            Warmed.Add(clip);
            return Task.CompletedTask;
        }

        public Task StopAsync() => Task.CompletedTask;
    }

    [Fact]
    public async Task A_cloned_voice_is_listed_while_qwen_is_here_and_speaks_on_its_own_server_with_its_clip()
    {
        var models = Path.Combine(_root, "models");
        var settings = new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models });
        var clones = new MemoryClones();
        var clip = AClip();
        var made = await clones.AddAsync("Grandad", clip);
        var chatterbox = new HeardCard();
        var cloned = new HeardCard();
        using var box = new VoiceBox(settings, chatterbox, cloned, clones);
        var id = VoiceId.Cloned(made.Id);

        // Without Qwen3-TTS it cannot speak, so it is not offered.
        Assert.DoesNotContain(await box.VoicesAsync(), v => v.Id.Kind == VoiceKind.Cloned);

        var dir = QwenFolder(Path.Combine(models, "voice"));
        box.Refresh();
        var option = Assert.Single(await box.VoicesAsync(), v => v.Id.Kind == VoiceKind.Cloned);
        Assert.Equal((id, "Grandad", "Your voices", "Uses the graphics card · about 4.6 GB"), (option.Id, option.Label, option.Group, option.Card));
        // Never picked by itself (decision 11): it holds 4.6 GB of the card.
        var automatic = await box.ResolveAsync(null);
        Assert.True(automatic is null || !CardVoices.OnCard(automatic.Kind));
        Assert.Equal(id, await box.ResolveAsync(id));

        await box.WarmUpAsync(id);
        Assert.Equal(clip, Assert.Single(cloned.Warmed));
        await box.SynthesizeAsync("Hello there.", id, 1.5f);
        var heard = Assert.Single(cloned.Heard);
        Assert.Equal((dir, "Hello there.", clip), heard);
        Assert.Empty(chatterbox.Heard);
        Assert.Null(box.StandIn);

        // Deleted: it is not listed, and a saved choice of it falls back to the default.
        await clones.DeleteAsync(made.Id);
        Assert.DoesNotContain(await box.VoicesAsync(), v => v.Id.Kind == VoiceKind.Cloned);
        Assert.NotEqual(id, await box.ResolveAsync(id));
        Assert.Equal("That cloned voice isn’t in DOG.ai anymore.",
            (await Assert.ThrowsAsync<VoiceUnavailableException>(() => box.SynthesizeAsync("Again.", id, 1f))).Message);
        // A warm-up for it starts nothing (M30 step 5: it used to start the 4.6 GB server with no clip).
        await box.WarmUpAsync(id);
        Assert.Single(cloned.Warmed);
    }

    [Fact]
    public async Task A_storys_narrator_and_its_characters_voices_on_the_card_are_all_warmed_before_the_first_piece()
    {
        // The owner's decision 12: a Chatterbox narrator and a cloned character switch without a load, so read-aloud
        // starts both servers while the passage's first sentence is still being written (M30 step 5).
        var narrator = new VoiceId(VoiceKind.Chatterbox, Chatterbox.Folder, Chatterbox.Speaker);
        var cloned = VoiceId.Cloned(7);
        var kokoro = new VoiceId(VoiceKind.Kokoro, "kokoro", "am_michael");
        var voice = new WarmedVoice();
        using var reader = new ReadAloud(voice, new VoiceFlowTests.FakeSpeakers(), new VoiceFlowTests.MemorySettings());
        var cast = new VoiceCast([new DogAI.Core.Text.Person("Ann"), new DogAI.Core.Text.Person("Bo"), new DogAI.Core.Text.Person("Cy")], [cloned, kokoro, cloned]);
        // The narrator's first, and the characters' only once it is over: the servers start one at a time, and the
        // first piece is nearly always the narrator's.
        voice.Hold = new TaskCompletionSource();
        reader.Speak("story", "The rain fell. \"Hello,\" said Ann.", narrator, cast);
        for (var i = 0; i < 200 && voice.Count() == 0; i++) await Task.Delay(10);
        await Task.Delay(200);
        Assert.Equal([narrator], voice.Snapshot());
        voice.Hold.SetResult();
        await reader.IdleAsync();
        for (var i = 0; i < 200 && voice.Count() < 2; i++) await Task.Delay(10);
        // Each card voice once (Cy's is Ann's), Kokoro's never (it is on the processor).
        Assert.Equal([narrator, cloned], voice.Snapshot());
    }

    private sealed class WarmedVoice : ISpeechSynthesizer
    {
        public readonly List<VoiceId> Warmed = [];

        public Task<IReadOnlyList<VoiceOption>> VoicesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<VoiceOption>>([]);

        public Task<VoiceId?> ResolveAsync(VoiceId? wanted, CancellationToken ct = default) => Task.FromResult(wanted);

        public void Refresh() { }

        public Task<AudioClip> SynthesizeAsync(string text, VoiceId voice, float speed, CancellationToken ct = default) =>
            Task.FromResult(new AudioClip(new float[text.Length], 1000));

        public TaskCompletionSource? Hold { get; set; }

        public int Count() { lock (Warmed) return Warmed.Count; }

        public List<VoiceId> Snapshot() { lock (Warmed) return [.. Warmed]; }

        public Task WarmUpAsync(VoiceId voice, CancellationToken ct = default)
        {
            bool first;
            lock (Warmed) { first = Warmed.Count == 0; Warmed.Add(voice); }
            return first && Hold is { } hold ? hold.Task : Task.CompletedTask;
        }
    }

    [Fact]
    public async Task While_a_cloned_voice_cannot_be_on_the_card_another_voice_reads_and_says_why()
    {
        var models = Path.Combine(_root, "models");
        QwenFolder(Path.Combine(models, "voice"));
        var settings = new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models });
        var clones = new MemoryClones();
        var made = await clones.AddAsync("Grandad", AClip());
        var away = new HeardCard(CardVoiceModel.Cloned.Words.Video);
        using var box = new VoiceBox(settings, new HeardCard(), away, clones);
        var standIn = await box.StandInVoiceAsync();
        if (standIn is null) return; // a PC without a single Windows voice: nothing can stand in
        Assert.True((await box.SynthesizeAsync("Hello there.", VoiceId.Cloned(made.Id), 1f)).Samples.Length > 0);
        Assert.Single(away.Heard);
        Assert.Equal($"{CardVoiceModel.Cloned.Words.Video} {standIn.Describe()} reads meanwhile.", box.StandIn);
    }

    [Fact]
    public async Task A_cloned_voices_server_without_the_voice_engine_says_so_in_its_own_words()
    {
        var voice = Path.Combine(_root, "voice");
        var dir = QwenFolder(voice);
        var paths = new AppPaths(Path.Combine(_root, "data"));
        using var http = new LoopbackHttp();
        using var server = new SpeechServer(http, new VoiceServerLocator(paths, readOverride: false), voice: CardVoiceModel.Cloned);
        Assert.Equal(CardVoiceModel.Cloned.Words.NoEngine,
            (await Assert.ThrowsAsync<CardVoiceAwayException>(() => server.SpeakAsync(dir, "Hello.", AClip()))).Message);
        // Without a clip there is nothing to clone: never its own random voice.
        await Assert.ThrowsAsync<VoiceUnavailableException>(() => server.SpeakAsync(dir, "Hello."));
    }

    // ---- The microphone at 24 kHz ----

    [Fact]
    public async Task The_test_microphone_records_a_clip_at_24_khz_and_refuses_the_other_rate_meanwhile()
    {
        var wav = Path.Combine(_root, "mic.wav");
        await File.WriteAllBytesAsync(wav, Wav.Write(new AudioClip(Noise(2, 16_000), 16_000)));
        var mic = new RecordingMicrophone(wav);
        var pieces = new List<int>();
        var got = new TaskCompletionSource();
        mic.Samples += s => { lock (pieces) { pieces.Add(s.Length); if (pieces.Count == 12) got.TrySetResult(); } };
        await mic.StartAsync(ClonedVoices.SampleRate);
        Assert.Equal(24_000, mic.SampleRate);
        await got.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(IMicrophone.InUse, (await Assert.ThrowsAsync<VoiceUnavailableException>(() => mic.StartAsync())).Message);
        mic.Stop();
        lock (pieces) Assert.All(pieces, n => Assert.Equal(1200, n)); // 50 ms at 24 kHz
        await mic.StartAsync();
        Assert.Equal(16_000, mic.SampleRate);
        mic.Stop();
    }

    // ---- The table ----

    private AppPaths Install(string name)
    {
        var paths = new AppPaths(Path.Combine(_root, name));
        paths.EnsureCreated();
        return paths;
    }

    private (AppPaths Paths, byte[] Key) LockedInstall(string name, string password)
    {
        var paths = Install(name);
        var made = LockFile.Create(password, Rounds);
        made.File.Write(paths.LockFile);
        return (paths, made.DatabaseKey);
    }

    private static ServiceProvider Open(AppPaths paths, byte[]? key)
    {
        var services = new ServiceCollection().AddSingleton(paths);
        if (key is not null) services.AddSingleton(new DatabaseKey(key));
        return services.AddDogData().BuildServiceProvider();
    }

    private static async Task Use(AppPaths paths, byte[]? key, Func<IClonedVoiceStore, Task> work)
    {
        await using (var services = Open(paths, key))
        {
            await services.MigrateDogDatabaseAsync();
            await work(services.GetRequiredService<IClonedVoiceStore>());
            await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        }
        SqliteConnection.ClearAllPools();
    }

    private static byte[] Bytes(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (FileNotFoundException)
        {
            return [];
        }
    }

    private static bool Holds(string path, byte[] bytes) =>
        (Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories) : [path]).Any(f => Bytes(f).AsSpan().IndexOf(bytes) >= 0);

    [Fact]
    public async Task A_voice_is_kept_listed_without_its_clip_renamed_and_deleted()
    {
        var paths = Install("a");
        var clip = AClip(12);
        var changes = 0;
        await Use(paths, null, async store =>
        {
            store.Changed += () => changes++;
            var made = await store.AddAsync("  Grandad   reading ", clip);
            Assert.Equal("Grandad reading", made.Name);
            Assert.Equal(12, made.Seconds, 2);
            var listed = Assert.Single(await store.ListAsync());
            Assert.Null(listed.Clip);
            Assert.Equal(clip, await store.ClipAsync(made.Id));

            await store.RenameAsync(made.Id, "Grandad");
            Assert.Equal("Grandad", Assert.Single(await store.ListAsync()).Name);
            Assert.Equal(clip, await store.ClipAsync(made.Id));

            await Assert.ThrowsAsync<InvalidOperationException>(() => store.AddAsync("Silent", Wav.Write(new AudioClip(new float[24_000 * 6], 24_000))));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.AddAsync(" ", clip));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.RenameAsync(made.Id, new string('a', 41)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.RenameAsync(999, "Nobody"));

            await store.DeleteAsync(made.Id);
            Assert.Empty(await store.ListAsync());
            Assert.Null(await store.ClipAsync(made.Id));

            // An id is never given again (M30 step 5): a character that kept a deleted voice's id must not speak in
            // the next voice made.
            var next = await store.AddAsync("Someone else", clip);
            Assert.True(next.Id > made.Id);
        });
        Assert.Equal(4, changes);
    }

    [Fact]
    public async Task The_clip_is_the_last_column_of_the_table()
    {
        var paths = Install("a");
        await Use(paths, null, _ => Task.CompletedTask);
        using var db = new SqliteConnection(DatabaseLock.ConnectionString(paths.DatabaseFile, null));
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT name FROM pragma_table_info('ClonedVoices') ORDER BY cid";
        var columns = new List<string>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) columns.Add(reader.GetString(0));
        Assert.Equal(["Id", "Name", "Seconds", "CreatedAt", "Clip"], columns);
    }

    [Fact]
    public async Task A_database_from_before_step_4_is_upgraded_with_everything_intact()
    {
        var paths = Install("a");
        await using (var services = Open(paths, null))
        {
            var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            await db.GetService<IMigrator>().MigrateAsync("20261120042252_TunedExpertLayers");
            await db.Database.ExecuteSqlRawAsync("INSERT INTO Settings (Key, Json) VALUES ('kept-before', '{{\"a\":1}}')");
        }
        SqliteConnection.ClearAllPools();
        await Use(paths, null, async store =>
        {
            Assert.Empty(await store.ListAsync());
            var made = await store.AddAsync("After", AClip());
            Assert.NotNull(await store.ClipAsync(made.Id));
        });
        await using (var services = Open(paths, null))
            Assert.Equal(1, (await services.GetRequiredService<DogAI.Core.Models.IDocumentStore>().LoadAsync<Dictionary<string, int>>("kept-before"))!["a"]);
    }

    [Fact]
    public async Task A_deleted_voices_clip_and_a_renamed_voices_old_name_leave_the_data_folder()
    {
        var paths = Install("a");
        var doomed = AClip(10, seed: 7);
        var staying = AClip(10, seed: 8);
        var oldName = "Pademelon Quokkaby";
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        var store = services.GetRequiredService<IClonedVoiceStore>();
        var gone = await store.AddAsync("Doomed", doomed);
        var kept = await store.AddAsync(oldName, staying);
        Assert.True(Holds(paths.Root, Piece(doomed)));

        await store.DeleteAsync(gone.Id);
        await store.RenameAsync(kept.Id, "Saved");
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();

        Assert.False(Holds(paths.Root, Piece(doomed)));
        Assert.False(Holds(paths.Root, System.Text.Encoding.UTF8.GetBytes(oldName)));
        Assert.True(Holds(paths.Root, Piece(staying)));
        Assert.Equal(staying, await store.ClipAsync(kept.Id));
    }

    [Fact]
    public async Task A_clip_in_a_locked_database_never_touches_the_disk_in_the_clear()
    {
        var (paths, key) = LockedInstall("a", "pw");
        var clip = AClip(9, seed: 3);
        long id = 0;
        await Use(paths, key, async store =>
        {
            id = (await store.AddAsync("Locked one", clip)).Id;
            Assert.False(Holds(paths.Root, Piece(clip)));
        });
        Assert.False(Holds(paths.Root, Piece(clip)));
        Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
        await Use(paths, key, async store => Assert.Equal(clip, await store.ClipAsync(id)));
        await Assert.ThrowsAsync<SqliteException>(() => Use(paths, null, store => store.ListAsync()));

        // Turning the lock off and on keeps it byte for byte.
        DatabaseLock.Decrypt(paths.DatabaseFile, key);
        await Use(paths, null, async store => Assert.Equal(clip, await store.ClipAsync(id)));
        DatabaseLock.Encrypt(paths.DatabaseFile, key);
        Assert.False(Holds(paths.Root, Piece(clip)));
        await Use(paths, key, async store => Assert.Equal(clip, await store.ClipAsync(id)));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task A_backup_and_restore_bring_the_voices_back(bool backupLocked, bool hereLocked)
    {
        var (source, sourceKey) = backupLocked ? LockedInstall("source", "backup password") : (Install("source"), null);
        var clip = AClip(7, seed: 5);
        await Use(source, sourceKey, store => store.AddAsync("Backed up", clip));
        var zip = Path.Combine(_root, "backup.zip");
        await DatabaseBackup.CreateAsync(source, zip, "1.0.0", key: sourceKey);
        var unpacked = Path.Combine(_root, "unpacked");
        ZipFile.ExtractToDirectory(zip, unpacked);
        Assert.Equal(!backupLocked, Holds(unpacked, Piece(clip)));
        Directory.Delete(unpacked, true);

        var (here, hereKey) = hereLocked ? LockedInstall("here", "my password") : (Install("here"), null);
        await Use(here, hereKey, _ => Task.CompletedTask);
        await DatabaseBackup.StageAsync(here, zip, key: hereKey, backupPassword: backupLocked ? "backup password" : null);
        Assert.NotNull(DatabaseBackup.ApplyPending(here));
        byte[]? key = null;
        if (backupLocked || hereLocked)
        {
            Assert.Equal(DataLockState.Locked, DataLock.Look(here, out var file));
            key = file!.OpenWithPassword(hereLocked ? "my password" : "backup password")!;
            DataLock.Settle(here, file, key);
        }
        DatabaseBackup.FinishRestore(here, key);
        await Use(here, key, async store =>
        {
            var voice = Assert.Single(await store.ListAsync());
            Assert.Equal("Backed up", voice.Name);
            Assert.Equal(clip, await store.ClipAsync(voice.Id));
        });
        if (backupLocked || hereLocked) Assert.False(Holds(here.Root, Piece(clip)));
    }
}
