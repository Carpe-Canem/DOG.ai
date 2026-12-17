using System.Security.Cryptography;
using DogAI.Core;
using DogAI.Core.Privacy;
using DogAI.Core.Settings;
using DogAI.Core.Voice;
using DogAI.Data;
using DogAI.Engine.Voice;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>
/// A speed for every voice (M36 step 2): DOG.ai's own change of pace for Chatterbox and cloned voices
/// (<see cref="VoicePace"/>), the speeds' document (<see cref="VoiceSpeeds"/>), the speed worked out in the voice box for
/// the voice that actually speaks, and the document kept through the lock, a backup and a restore, and a deleted voice.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class VoiceSpeedTests : IDisposable
{
    private const int Rate = 24_000;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-speeds-" + Guid.NewGuid().ToString("N"));

    public VoiceSpeedTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    /// <summary>A made-up voiced sound: a pitch of <paramref name="hz"/> with five harmonics and a slow swell, the way a vowel is.</summary>
    private static float[] Voiced(double seconds, double hz, int rate = Rate)
    {
        var n = (int)(seconds * rate);
        var x = new float[n];
        for (var i = 0; i < n; i++)
        {
            var t = i / (double)rate;
            double v = 0;
            for (var h = 1; h <= 5; h++) v += Math.Sin(2 * Math.PI * hz * h * t + h) / h;
            x[i] = (float)(0.3 * v * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 1.3 * t)));
        }
        return x;
    }

    /// <summary>The period in the middle of a piece, by the best autocorrelation between 65 and 400 Hz, refined between samples.</summary>
    private static double PitchOf(float[] x, int rate = Rate)
    {
        var start = x.Length / 3;
        var len = Math.Min(x.Length / 3, rate / 5);
        double Corr(int lag)
        {
            double s = 0;
            for (var i = 0; i < len; i++) s += x[start + i] * x[start + i + lag];
            return s;
        }
        // The first peak nearly as strong as the strongest: a lag of two or three periods correlates as well as one.
        var lo = rate / 400; var hi = rate / 65;
        var corr = new double[hi + 2];
        for (var lag = lo - 1; lag <= hi + 1; lag++) corr[lag] = Corr(lag);
        var strongest = corr[lo..(hi + 1)].Max();
        var best = lo;
        for (var lag = lo; lag <= hi; lag++)
            if (corr[lag] >= 0.9 * strongest && corr[lag] >= corr[lag - 1] && corr[lag] >= corr[lag + 1]) { best = lag; break; }
        // A parabola through the peak and its neighbours.
        double a = Corr(best - 1), b = Corr(best), c2 = Corr(best + 1);
        var shift = (a - c2) / (2 * (a - 2 * b + c2));
        return rate / (best + shift);
    }

    private static readonly double[] Speeds = [0.5, 0.75, 0.9, 0.95, 1.05, 1.1, 1.15, 1.2, 1.25, 1.5, 2];

    // ---- The change of pace ----

    [Fact]
    public void A_piece_comes_out_its_length_over_the_speed_to_the_sample()
    {
        var x = Voiced(2.0, 140);
        foreach (var speed in Speeds)
        {
            var y = VoicePace.Change(x, Rate, speed);
            Assert.Equal((int)Math.Round(x.Length / speed), y.Length);
        }
    }

    [Fact]
    public void At_exactly_one_the_piece_is_the_same_array_and_the_same_clip()
    {
        var x = Voiced(1.0, 180);
        Assert.Same(x, VoicePace.Change(x, Rate, 1));
        var clip = new AudioClip(x, Rate);
        Assert.Same(clip, VoicePace.Change(clip, 1));
        Assert.Same(clip, VoicePace.Change(clip, CardVoices.PaceFor(1f)));
        Assert.NotSame(clip, VoicePace.Change(clip, 1.1));
    }

    [Theory]
    [InlineData(110)]
    [InlineData(200)]
    [InlineData(260)]
    public void The_pitch_stays_within_one_percent_at_every_speed(double hz)
    {
        var x = Voiced(2.0, hz);
        var before = PitchOf(x);
        Assert.InRange(before, hz * 0.995, hz * 1.005);
        foreach (var speed in Speeds)
        {
            var after = PitchOf(VoicePace.Change(x, Rate, speed));
            Assert.True(Math.Abs(after / before - 1) < 0.01, $"{hz} Hz at {speed}: {after:0.0} Hz against {before:0.0} Hz");
        }
    }

    [Fact]
    public void Silence_stays_silence_and_a_piece_too_short_to_search_is_passed_on_untouched()
    {
        foreach (var speed in Speeds)
            Assert.All(VoicePace.Change(new float[Rate], Rate, speed), s => Assert.Equal(0f, s));

        Assert.Equal(1476, VoicePace.ShortestChanged(Rate));
        var shortPiece = Voiced(0.06, 150);
        Assert.True(shortPiece.Length < VoicePace.ShortestChanged(Rate));
        Assert.Same(shortPiece, VoicePace.Change(shortPiece, Rate, 1.25));
        var justLongEnough = Voiced(VoicePace.ShortestChanged(Rate) / (double)Rate, 150);
        Assert.Equal(VoicePace.ShortestChanged(Rate), justLongEnough.Length);
        Assert.Equal((int)Math.Round(justLongEnough.Length / 1.25), VoicePace.Change(justLongEnough, Rate, 1.25).Length);
    }

    /// <summary>
    /// The port was compared with the trial's own output, as the owner heard it: all 39 pieces at the seven trial speeds
    /// came out byte for byte the same (<c>D:\dogai-b-data\m36s2\tools\PortCheck</c>). These hashes hold that output for a
    /// made-up piece, so an edit that moves one sample fails here. Change them only with a new listening round.
    /// </summary>
    [Theory]
    [InlineData(0.9, "4367bf39d7c6b85a78f71d5b77fffb185a09c495d587d4e95c343a75f7c9d1c1")]
    [InlineData(1.1, "f934abab7db534b42e4d5be4bc9da6b96bc86c4b106f45e18b1957a9db8f6909")]
    [InlineData(1.25, "00ca36970838c422d53d2e671ad8e8379a5740ac8d14e50b97893455ee5247f5")]
    [InlineData(0.5, "af783b79d35991bfd9d614ab197839cbca2da965eab50b523d2bec55256e2e20")]
    [InlineData(2.0, "52ce7c6fe51ff1aab89b1c43f16c761459f9c5b3c652f30045b8aea4e39cf2f2")]
    public void The_change_of_pace_is_the_one_the_owner_heard(double speed, string sha256)
    {
        var y = VoicePace.Change(Voiced(1.5, 155), Rate, speed);
        var bytes = new byte[y.Length * 4];
        Buffer.BlockCopy(y, 0, bytes, 0, bytes.Length);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [Fact]
    public void A_card_voice_takes_0_9_to_1_25_snapped_to_the_trials_own_numbers()
    {
        Assert.Equal((0.9, 1.25), CardVoices.PaceRange);
        Assert.Equal(1.1, CardVoices.PaceFor(1.1f)); // the double the trial used, not 1.100000023841858
        Assert.Equal(0.95, CardVoices.PaceFor(0.95f));
        Assert.Equal(1.25, CardVoices.PaceFor(1.25f));
        Assert.Equal(0.9, CardVoices.PaceFor(0.5));
        Assert.Equal(1.25, CardVoices.PaceFor(2));
        Assert.Equal(1, CardVoices.PaceFor(1f));
        Assert.Equal(1, CardVoices.PaceFor(double.NaN));
    }

    // ---- The speeds' document ----

    [Fact]
    public async Task A_voice_has_its_own_speed_or_the_general_one_and_it_is_saved_at_once()
    {
        var docs = new MemoryDocumentStore();
        var speeds = new VoiceSpeeds(docs);
        await speeds.LoadAsync();
        var heart = new VoiceId(VoiceKind.Kokoro, "kokoro-multi-lang-v1_0", "af_heart");
        var bria = VoiceId.Cloned(7);
        var changes = 0;
        speeds.Changed += () => changes++;

        Assert.Null(speeds.Own(heart));
        Assert.Equal(1.3f, speeds.For(heart, 1.3f));
        Assert.Equal(2f, speeds.For(heart, 5f));

        await speeds.SetAsync(heart, 1.2);
        await speeds.SetAsync(bria, 1.0); // 1 is a speed like any other: it is kept, whatever the general speed
        Assert.Equal(2, changes);
        Assert.Equal(1.2f, speeds.For(heart, 0.7f));
        Assert.Equal(1f, speeds.For(bria, 1.5f));

        var again = new VoiceSpeeds(docs);
        await again.LoadAsync();
        Assert.Equal(1.2, again.Own(heart));
        Assert.Equal(1.0, again.Own(bria));
        Assert.Equal(2, again.All.Count);

        await again.SetAsync(heart, null);
        Assert.Null(again.Own(heart));
        await again.RemoveAsync(new VoiceId(VoiceKind.Piper, "never-set")); // nothing to remove: nothing written
        var third = new VoiceSpeeds(docs);
        await third.LoadAsync();
        Assert.Equal([bria.ToString()], third.All.Keys);
    }

    [Fact]
    public async Task Speeds_are_held_to_each_kinds_range_on_the_0_05_grid()
    {
        var speeds = new VoiceSpeeds(new MemoryDocumentStore());
        var chatterbox = new VoiceId(VoiceKind.Chatterbox, Chatterbox.Folder, Chatterbox.Speaker);
        var supertonic = new VoiceId(VoiceKind.Supertonic, SupertonicVoices.Package, "M5");
        var windows = new VoiceId(VoiceKind.Windows, "Microsoft Zira Desktop");

        await speeds.SetAsync(chatterbox, 0.5);
        Assert.Equal(0.9, speeds.Own(chatterbox));
        await speeds.SetAsync(chatterbox, 2);
        Assert.Equal(1.25, speeds.Own(chatterbox));
        await speeds.SetAsync(VoiceId.Cloned(3), 1.13);
        Assert.Equal(1.15, speeds.Own(VoiceId.Cloned(3)));
        await speeds.SetAsync(windows, 3);
        Assert.Equal(2, speeds.Own(windows));
        await speeds.SetAsync(windows, 0.1);
        Assert.Equal(0.5, speeds.Own(windows));
        // Supertonic keeps 0.5 to 2: its pace table and its cap of 1.4 come after (SupertonicVoices.Speed).
        await speeds.SetAsync(supertonic, 1.8);
        Assert.Equal(1.8, speeds.Own(supertonic));
        Assert.Equal(SupertonicVoices.MaxSpeed, SupertonicVoices.Speed("M5", speeds.For(supertonic, 1f)));
        Assert.Equal(SupertonicVoices.Speed("M3", 1f), SupertonicVoices.Speed("M3", 1f)); // unchanged table
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => speeds.SetAsync(windows, double.NaN));
    }

    [Fact]
    public async Task A_damaged_document_keeps_only_voice_ids_with_a_number_and_a_change_never_writes_over_one_not_read()
    {
        var docs = new MemoryDocumentStore();
        var bria = VoiceId.Cloned(7).ToString();
        await docs.SaveAsync(VoiceSpeeds.Key, new VoiceSpeedsDocument
        {
            Speeds = new() { [bria] = 1.7, ["not a voice"] = 1.2, ["kokoro:a/af_heart"] = 1.234, ["windows:Zira"] = 9 },
        });

        // Never loaded: a change reads the document first, so the stored entries survive.
        var speeds = new VoiceSpeeds(docs);
        await speeds.SetAsync(new VoiceId(VoiceKind.Piper, "en_US-amy"), 0.8);
        Assert.Equal(1.25, speeds.Own(VoiceId.Cloned(7))); // held to the card voices' range
        Assert.Equal(1.25, speeds.Own(new VoiceId(VoiceKind.Kokoro, "a", "af_heart")));
        Assert.Equal(2, speeds.Own(new VoiceId(VoiceKind.Windows, "Zira")));
        Assert.Equal(0.8, speeds.Own(new VoiceId(VoiceKind.Piper, "en_US-amy")));
        Assert.Equal(4, speeds.All.Count);
        Assert.DoesNotContain("not a voice", speeds.All.Keys);
    }

    [Fact]
    public async Task A_speed_written_as_text_is_left_out_and_every_other_voice_keeps_its_speed()
    {
        // Found by step 4's review: read as numbers, one value of another kind made the whole document unreadable, and
        // the next change wrote over every other voice's speed.
        var docs = new MemoryDocumentStore();
        await docs.SaveAsync(VoiceSpeeds.Key, System.Text.Json.Nodes.JsonNode.Parse(
            """{"Speeds":{"kokoro:a/af_heart":"1.2","cloned:3":1.1,"windows:Zira":null,"piper:en_US-amy":[1]}}""")!.AsObject());
        var speeds = new VoiceSpeeds(docs);
        await speeds.SetAsync(new VoiceId(VoiceKind.Windows, "Zira"), 1.5);

        Assert.Equal(1.1, speeds.Own(VoiceId.Cloned(3)));
        Assert.Null(speeds.Own(new VoiceId(VoiceKind.Kokoro, "a", "af_heart")));
        Assert.Equal(2, speeds.All.Count);
        // And what was written back holds the cloned voice's speed.
        var again = new VoiceSpeeds(docs);
        await again.LoadAsync();
        Assert.Equal(1.1, again.Own(VoiceId.Cloned(3)));
        Assert.Equal(1.5, again.Own(new VoiceId(VoiceKind.Windows, "Zira")));
    }

    // ---- The voice box: the voice that speaks, at its own speed ----

    /// <summary>A card voice that answers every piece with one second of a made-up voice, and remembers the clip it gave.</summary>
    private sealed class VoicedCard(string? away = null) : ICardSpeech
    {
        public AudioClip? Last { get; private set; }

        public Task<AudioClip> SpeakAsync(string folder, string text, CancellationToken ct = default) => SpeakAsync(folder, text, null, ct);

        public Task<AudioClip> SpeakAsync(string folder, string text, byte[]? clip, CancellationToken ct = default)
        {
            if (away is not null) throw new CardVoiceAwayException(away);
            return Task.FromResult(Last = new AudioClip(Voiced(1.0, 150), Rate));
        }

        public Task StopAsync() => Task.CompletedTask;

        public Task WarmUpAsync(string folder, CancellationToken ct = default) => Task.CompletedTask;
    }

    private (VoiceFlowTests.MemorySettings Settings, VoiceId Chatterbox) ChatterboxHere()
    {
        var models = Path.Combine(_root, "models");
        CardVoiceTests.ChatterboxFolder(Path.Combine(models, "voice"));
        return (new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models }),
            new VoiceId(VoiceKind.Chatterbox, Chatterbox.Folder, Chatterbox.Speaker));
    }

    [Fact]
    public async Task A_card_voice_piece_has_its_pace_changed_after_the_engine_at_its_own_speed_or_the_general_one()
    {
        var (settings, chatterbox) = ChatterboxHere();
        var card = new VoicedCard();
        var speeds = new VoiceSpeeds(new MemoryDocumentStore());
        using var box = new VoiceBox(settings, card, speeds: speeds);

        // At the general speed of 1 the engine's own clip goes on as it is.
        var plain = await box.SynthesizeAsync("Hello there.", chatterbox, 1f);
        Assert.Same(card.Last, plain);

        // The general speed reaches it now (the owner's decision 3), held to 0.9 to 1.25.
        Assert.Equal((int)Math.Round(Rate / 1.1), (await box.SynthesizeAsync("Hello there.", chatterbox, 1.1f)).Samples.Length);
        Assert.Equal((int)Math.Round(Rate / 1.25), (await box.SynthesizeAsync("Hello there.", chatterbox, 2f)).Samples.Length);
        Assert.Equal((int)Math.Round(Rate / 0.9), (await box.SynthesizeAsync("Hello there.", chatterbox, 0.5f)).Samples.Length);

        // Its own speed wins over the general one.
        await speeds.SetAsync(chatterbox, 1.25);
        Assert.Equal((int)Math.Round(Rate / 1.25), (await box.SynthesizeAsync("Hello there.", chatterbox, 0.7f)).Samples.Length);
        await speeds.SetAsync(chatterbox, 1.0);
        var own1 = await box.SynthesizeAsync("Hello there.", chatterbox, 1.5f);
        Assert.Same(card.Last, own1);

        // Without the speeds (tests, older callers) the general speed alone decides, as before for every other voice.
        using var bare = new VoiceBox(settings, card);
        Assert.Equal((int)Math.Round(Rate / 1.2), (await bare.SynthesizeAsync("Hello there.", chatterbox, 1.2f)).Samples.Length);
    }

    [Fact]
    public async Task A_cloned_voice_piece_is_changed_by_its_own_speed()
    {
        var models = Path.Combine(_root, "models");
        ClonedVoiceTests.QwenFolder(Path.Combine(models, "voice"));
        var settings = new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models });
        var clones = new SpeedClones();
        var cloned = new VoicedCard();
        var speeds = new VoiceSpeeds(new MemoryDocumentStore());
        using var box = new VoiceBox(settings, new VoicedCard(), cloned, clones, speeds);
        var bria = VoiceId.Cloned(1);
        await speeds.SetAsync(bria, 0.9);
        Assert.Equal((int)Math.Round(Rate / 0.9), (await box.SynthesizeAsync("Hello there.", bria, 1f)).Samples.Length);
        await speeds.SetAsync(bria, 1.25);
        Assert.Equal((int)Math.Round(Rate / 1.25), (await box.SynthesizeAsync("Hello there.", bria, 1f)).Samples.Length);
    }

    private sealed class SpeedClones : IClonedVoiceStore
    {
        public event Action? Changed { add { } remove { } }

        public Task<IReadOnlyList<ClonedVoice>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ClonedVoice>>([new ClonedVoice { Id = 1, Name = "Bria", Seconds = 8 }]);

        public Task<byte[]?> ClipAsync(long id, CancellationToken ct = default) => Task.FromResult<byte[]?>(id == 1 ? ClonedVoiceTests.AClip() : null);

        public Task<ClonedVoice> AddAsync(string name, byte[] clip, CancellationToken ct = default) => throw new NotSupportedException();

        public Task RenameAsync(long id, string name, CancellationToken ct = default) => Task.CompletedTask;

        public Task DeleteAsync(long id, CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public void The_speed_is_asked_for_the_voice_that_speaks()
    {
        var speeds = new VoiceSpeeds();
        Assert.Equal(1.3f, VoiceBox.SpeedOf(null, VoiceId.Cloned(1), 1.3f));
        Assert.Equal(2f, VoiceBox.SpeedOf(null, VoiceId.Cloned(1), 4f));
        Assert.Equal(1f, VoiceBox.SpeedOf(speeds, VoiceId.Cloned(1), float.NaN));
        Assert.Equal(0.8f, VoiceBox.SpeedOf(speeds, new VoiceId(VoiceKind.Windows, "Zira"), 0.8f));
    }

    [Fact]
    public async Task A_stand_in_speaks_at_its_own_speed_and_its_piece_is_never_changed_again()
    {
        var (settings, chatterbox) = ChatterboxHere();
        var speeds = new VoiceSpeeds(new MemoryDocumentStore());
        using var box = new VoiceBox(settings, new VoicedCard(CardVoiceWords.Video), speeds: speeds);
        var standIn = await box.StandInVoiceAsync();
        if (standIn is null) return; // a PC without a single Windows voice: nothing can stand in
        Assert.Equal(VoiceKind.Windows, standIn.Kind);

        const string text = "The quick brown fox jumps over the lazy dog.";
        await speeds.SetAsync(standIn, 2);
        await speeds.SetAsync(chatterbox, 0.9);
        var direct = await box.SynthesizeAsync(text, standIn, 1f);
        var through = await box.SynthesizeAsync(text, chatterbox, 1f);
        Assert.NotNull(box.StandIn);
        // The stand-in at its own 2×, not Chatterbox's 0.9, and not changed a second time by Chatterbox's pace.
        Assert.Equal(direct.Samples.Length, through.Samples.Length);
        Assert.Equal(direct.SampleRate, through.SampleRate);

        // Without a speed of its own, the stand-in speaks at the general speed it was handed.
        await speeds.SetAsync(standIn, null);
        var generalDirect = await box.SynthesizeAsync(text, standIn, 1.5f);
        var generalThrough = await box.SynthesizeAsync(text, chatterbox, 1.5f);
        Assert.Equal(generalDirect.Samples.Length, generalThrough.Samples.Length);
        Assert.NotEqual(direct.Samples.Length, generalDirect.Samples.Length);
    }

    // ---- Storage: a deleted cloned voice, the lock, a backup and a restore ----

    private AppPaths Install(string name)
    {
        var paths = new AppPaths(Path.Combine(_root, name));
        paths.EnsureCreated();
        return paths;
    }

    private (AppPaths Paths, byte[] Key) LockedInstall(string name, string password)
    {
        var paths = Install(name);
        var made = LockFile.Create(password, 1000);
        made.File.Write(paths.LockFile);
        return (paths, made.DatabaseKey);
    }

    private static async Task Use(AppPaths paths, byte[]? key, Func<IServiceProvider, Task> work)
    {
        var services = new ServiceCollection().AddSingleton(paths);
        if (key is not null) services.AddSingleton(new DatabaseKey(key));
        await using (var provider = services.AddDogData().BuildServiceProvider())
        {
            await provider.MigrateDogDatabaseAsync();
            await provider.GetRequiredService<VoiceSpeeds>().LoadAsync();
            await work(provider);
            await provider.GetRequiredService<DatabaseTidy>().SettledAsync();
        }
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task A_deleted_cloned_voice_takes_its_speed_with_it_and_the_others_stay()
    {
        var paths = Install("a");
        long kept = 0, gone = 0;
        var heart = new VoiceId(VoiceKind.Kokoro, "kokoro", "af_heart");
        await Use(paths, null, async sp =>
        {
            var store = sp.GetRequiredService<IClonedVoiceStore>();
            var speeds = sp.GetRequiredService<VoiceSpeeds>();
            kept = (await store.AddAsync("Saved", ClonedVoiceTests.AClip(seed: 2))).Id;
            gone = (await store.AddAsync("Gone", ClonedVoiceTests.AClip(seed: 3))).Id;
            await speeds.SetAsync(VoiceId.Cloned(kept), 1.1);
            await speeds.SetAsync(VoiceId.Cloned(gone), 1.2);
            await speeds.SetAsync(heart, 1.5);
            await store.DeleteAsync(gone);
            Assert.Null(speeds.Own(VoiceId.Cloned(gone)));
        });
        await Use(paths, null, sp =>
        {
            var speeds = sp.GetRequiredService<VoiceSpeeds>();
            Assert.Null(speeds.Own(VoiceId.Cloned(gone)));
            Assert.Equal(1.1, speeds.Own(VoiceId.Cloned(kept)));
            Assert.Equal(1.5, speeds.Own(heart));
            Assert.Equal(2, speeds.All.Count);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task The_speeds_are_locked_with_the_database()
    {
        var (paths, key) = LockedInstall("a", "pw");
        var marker = new VoiceId(VoiceKind.Windows, "Zqxvoicemarker");
        await Use(paths, key, sp => sp.GetRequiredService<VoiceSpeeds>().SetAsync(marker, 1.35));
        Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
        Assert.False(Holds(paths.Root, "Zqxvoicemarker"u8.ToArray()));
        await Use(paths, key, sp =>
        {
            Assert.Equal(1.35, sp.GetRequiredService<VoiceSpeeds>().Own(marker));
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_backup_and_restore_bring_the_speeds_with_them(bool backupLocked, bool hereLocked)
    {
        var (source, sourceKey) = backupLocked ? LockedInstall("source", "backup password") : (Install("source"), null);
        var heart = new VoiceId(VoiceKind.Kokoro, "kokoro", "af_heart");
        await Use(source, sourceKey, async sp =>
        {
            await sp.GetRequiredService<VoiceSpeeds>().SetAsync(heart, 1.3);
            await sp.GetRequiredService<VoiceSpeeds>().SetAsync(VoiceId.Cloned(4), 0.95);
        });
        var zip = Path.Combine(_root, "backup.zip");
        await DatabaseBackup.CreateAsync(source, zip, "1.0.0", key: sourceKey);

        var (here, hereKey) = hereLocked ? LockedInstall("here", "my password") : (Install("here"), null);
        await Use(here, hereKey, sp => sp.GetRequiredService<VoiceSpeeds>().SetAsync(heart, 0.6));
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
        // The voices' speeds travel with a backup, as Voice and VoiceSpeed do: this PC's own 0.6 is replaced.
        await Use(here, key, sp =>
        {
            var speeds = sp.GetRequiredService<VoiceSpeeds>();
            Assert.Equal(1.3, speeds.Own(heart));
            Assert.Equal(0.95, speeds.Own(VoiceId.Cloned(4)));
            return Task.CompletedTask;
        });
    }

    private static bool Holds(string path, byte[] bytes) =>
        Directory.GetFiles(path, "*", SearchOption.AllDirectories).Any(f =>
        {
            try
            {
                using var stream = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var all = new byte[stream.Length];
                stream.ReadExactly(all);
                return all.AsSpan().IndexOf(bytes) >= 0;
            }
            catch (IOException)
            {
                return false;
            }
        });
}
