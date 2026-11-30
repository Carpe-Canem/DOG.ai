using System.Text.RegularExpressions;
using System.IO.Compression;
using System.Text.Json;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Settings;
using DogAI.Core.Voice;
using DogAI.Engine;
using DogAI.Engine.Voice;
using DogAI.Hub;

namespace DogAI.Tests;

/// <summary>
/// The voice engine and Chatterbox Turbo (M30 step 3): the pinned engine and files, the chat engine's update carrying the
/// voice engine across, recognition, the speech server's switches and requests, the card it asks at, and another voice
/// reading while Chatterbox cannot be on the card.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class CardVoiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-cardvoice-" + Guid.NewGuid().ToString("N"));

    public CardVoiceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    /// <summary>A folder holding Chatterbox's two files as headers only, with the keys DOG.ai knows them by.</summary>
    internal static string ChatterboxFolder(string voiceFolder, string name = Chatterbox.Folder, string model = "chatterbox-turbo-Q8_0.gguf")
    {
        var dir = Path.Combine(voiceFolder, name);
        VideoModelsTests.WriteGguf(Path.Combine(dir, model), ("general.architecture", "gpt2"), ("general.type", "model"), ("general.name", "chatterbox-turbo"));
        VideoModelsTests.WriteGguf(Path.Combine(dir, "mmproj-chatterbox-turbo-F16.gguf"), ("general.architecture", "clip"), ("general.type", "mmproj"),
            ("general.name", "chatterbox-turbo"), ("clip.gen.audio.projector_type", "chatterbox"));
        return dir;
    }

    [Fact]
    public void Its_voice_is_saved_by_folder_and_named_in_lists_with_the_card_it_uses()
    {
        var id = new VoiceId(VoiceKind.Chatterbox, Chatterbox.Folder, Chatterbox.Speaker);
        Assert.Equal("chatterbox:chatterbox-turbo-GGUF/default", id.ToString());
        Assert.Equal(id, VoiceId.Parse(id.ToString()));
        Assert.Null(VoiceId.Parse("chatterbox:a/b/default"));
        Assert.Equal("Chatterbox (English)", id.Describe());
        Assert.True(CardVoices.OnCard(VoiceKind.Chatterbox));
        Assert.Equal("Uses the graphics card · about 2.5 GB", CardVoices.Mark(VoiceKind.Chatterbox));
        foreach (var kind in new[] { VoiceKind.Windows, VoiceKind.Kokoro, VoiceKind.Piper, VoiceKind.Supertonic })
        {
            Assert.False(CardVoices.OnCard(kind));
            Assert.Null(CardVoices.Mark(kind));
        }
    }

    [Fact]
    public void The_files_and_the_engine_are_pinned_as_the_trial_had_them()
    {
        Assert.Equal(["chatterbox-turbo-Q8_0.gguf", "mmproj-chatterbox-turbo-F16.gguf"], Chatterbox.Files.Select(f => f.Name));
        Assert.Equal(481_791_712, Chatterbox.Model.Bytes);
        Assert.Equal("c3b93d3c65327ef5affbdf6c7975475782bb29bc70357c7e863e2d564cadf70f", Chatterbox.Model.Sha256);
        Assert.Equal(555_371_392, Chatterbox.Projector.Bytes);
        Assert.Equal("de86b2ead959ba7ffc487ac2ba278e99aed0ef3b5bd04f083352b36c9b86738f", Chatterbox.Projector.Sha256);
        var listed = Assert.Single(VoiceCatalog.All, d => d.Kind == VoiceKind.Chatterbox);
        Assert.Equal(Chatterbox.Repo, listed.Repo);
        Assert.Equal(Chatterbox.Files, listed.Pinned);
        Assert.Equal(Chatterbox.Folder, listed.Target);

        Assert.Equal("b12651", VoiceEngine.Tag);
        Assert.Equal("5ad87e0771f3a129f6461b5fc706d8c2c5e5b71b2bd1f953a4221ca4d7797fef", VoiceEngine.Program.Sha256);
        Assert.Equal("c2bf4cc202bfbaaa7a0b75f5082457c3811326947bb216059b72839d844e9cba", VoiceEngine.Runtime.Sha256);
        Assert.Equal("https://github.com/ggml-org/llama.cpp/releases/download/b12651/llama-b12651-bin-win-cuda-13.5-x64.zip", VoiceEngine.UrlOf(VoiceEngine.Program));
        Assert.Null(VoiceEngine.Unsuitable(new Version(13, 5)));
        Assert.Contains("CUDA 13.5", VoiceEngine.Unsuitable(new Version(12, 8)));
        Assert.Contains("NVIDIA", VoiceEngine.Unsuitable(null));
    }

    [Fact]
    public void The_download_takes_exactly_the_pinned_files_and_refuses_any_other_form()
    {
        var d = VoiceCatalog.All.Single(x => x.Kind == VoiceKind.Chatterbox);
        IReadOnlyList<RemoteFile> listing =
        [
            new(".gitattributes", 10, null),
            new("chatterbox-turbo-F16.gguf", 900_000_000, "sha256:" + new string('a', 64)),
            new(Chatterbox.Model.Name, Chatterbox.Model.Bytes, Chatterbox.Model.Sha256),
            new(Chatterbox.Projector.Name, Chatterbox.Projector.Bytes, "sha256:" + Chatterbox.Projector.Sha256.ToUpperInvariant()),
        ];
        var job = VoiceDownloadJobs.Pinned(d, @"C:\m\voice", listing, "voice");
        Assert.Equal(Path.Combine(@"C:\m\voice", Chatterbox.Folder), job.Folder);
        Assert.Equal("voice", job.UseCase);
        Assert.Equal(Chatterbox.Files.Select(f => f.Name), job.Parts.Select(p => p.FileName));
        Assert.All(job.Parts, p => Assert.False(string.IsNullOrEmpty(p.Sha256)));
        Assert.All(job.Parts, p => Assert.StartsWith("https://huggingface.co/ggml-org/chatterbox-turbo-GGUF/", p.Url));

        var changed = listing.Select(f => f.Path == Chatterbox.Model.Name ? f with { Sha256 = new string('b', 64) } : f).ToList();
        Assert.Contains("has changed", Assert.Throws<DownloadRefusedException>(() => VoiceDownloadJobs.Pinned(d, @"C:\m\voice", changed, "voice")).Message);
        var bigger = listing.Select(f => f.Path == Chatterbox.Projector.Name ? f with { Size = f.Size + 1 } : f).ToList();
        Assert.Throws<DownloadRefusedException>(() => VoiceDownloadJobs.Pinned(d, @"C:\m\voice", bigger, "voice"));
        var gone = listing.Where(f => f.Path != Chatterbox.Projector.Name).ToList();
        Assert.Contains("no longer", Assert.Throws<DownloadRefusedException>(() => VoiceDownloadJobs.Pinned(d, @"C:\m\voice", gone, "voice")).Message);
    }

    private static EngineUpdater.ApiRelease Release(string tag = VoiceEngine.Tag, Func<PinnedFile, (long Size, string Sha)>? change = null)
    {
        EngineUpdater.ApiAsset Asset(PinnedFile f)
        {
            var (size, sha) = change?.Invoke(f) ?? (f.Bytes, f.Sha256);
            return new EngineUpdater.ApiAsset(f.Name, size, "sha256:" + sha, VoiceEngine.UrlOf(f));
        }
        return new EngineUpdater.ApiRelease(tag, new DateTime(2026, 11, 23), [
            new EngineUpdater.ApiAsset("llama-b12651-bin-win-cuda-12.4-x64.zip", 1, "sha256:" + new string('c', 64), "https://x"),
            Asset(VoiceEngine.Program), Asset(VoiceEngine.Runtime)]);
    }

    [Fact]
    public void The_voice_engine_is_the_pinned_build_or_nothing()
    {
        var picked = VoiceEngineUpdater.Pick(Release());
        Assert.Equal(VoiceEngine.Program.Name, picked.Program.Name);
        Assert.Equal(VoiceEngine.Program.Sha256, picked.Program.Sha256);
        Assert.Equal(VoiceEngine.Runtime.Name, picked.Runtime!.Name);
        Assert.Equal(VoiceEngine.Program.Bytes + VoiceEngine.Runtime.Bytes, picked.TotalBytes);

        Assert.Throws<HubException>(() => VoiceEngineUpdater.Pick(Release(tag: "b12700")));
        Assert.Contains("isn’t the file DOG.ai was tried with", Assert.Throws<HubException>(() =>
            VoiceEngineUpdater.Pick(Release(change: f => f == VoiceEngine.Runtime ? (f.Bytes, new string('d', 64)) : (f.Bytes, f.Sha256)))).Message);
        Assert.Throws<HubException>(() => VoiceEngineUpdater.Pick(Release(change: f => (f.Bytes - 1, f.Sha256))));
        var missing = new EngineUpdater.ApiRelease(VoiceEngine.Tag, null, Release().Assets.Where(a => a.Name != VoiceEngine.Runtime.Name).ToList());
        Assert.Contains("no longer offers", Assert.Throws<HubException>(() => VoiceEngineUpdater.Pick(missing)).Message);
    }

    private static void Zip(string path, params string[] names)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var name in names)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open());
            w.Write(name);
        }
    }

    [Fact]
    public async Task A_chat_engine_update_carries_the_voice_engine_and_the_picture_engine_across()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        Directory.CreateDirectory(paths.VoiceEngineDirectory);
        Directory.CreateDirectory(paths.ImageEngineDirectory);
        File.WriteAllText(Path.Combine(paths.EngineDirectory, "llama-server.exe"), "old chat engine");
        File.WriteAllText(Path.Combine(paths.VoiceEngineDirectory, "llama-server.exe"), "voice engine");
        File.WriteAllText(Path.Combine(paths.ImageEngineDirectory, "sd-server.exe"), "picture engine");
        // A file already in the download folder is used as it is (an interrupted install goes on): no network here.
        Zip(Path.Combine(paths.Root, "engine-download", "llama-b99999-bin-win-cuda-13.5-x64.zip"), "llama-server.exe", "ggml.dll");
        using var http = new HttpClient();
        var release = new EngineRelease("b99999", "CUDA 13.5", new ReleaseAsset("llama-b99999-bin-win-cuda-13.5-x64.zip", "https://x", 1, null), null, null);

        await new EngineUpdater(http, paths).InstallAsync(release, _ => { });

        Assert.Equal("llama-server.exe", File.ReadAllText(Path.Combine(paths.EngineDirectory, "llama-server.exe")));
        Assert.Equal("voice engine", File.ReadAllText(Path.Combine(paths.VoiceEngineDirectory, "llama-server.exe")));
        Assert.Equal("picture engine", File.ReadAllText(Path.Combine(paths.ImageEngineDirectory, "sd-server.exe")));
        Assert.False(Directory.Exists(Path.Combine(paths.Root, "engine-old")));
    }

    [Fact]
    public async Task The_voice_engine_installs_into_its_own_folder_and_leaves_the_chat_engine_alone()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        Directory.CreateDirectory(paths.EngineDirectory);
        File.WriteAllText(Path.Combine(paths.EngineDirectory, "llama-server.exe"), "chat engine");
        Zip(Path.Combine(paths.Root, "voice-engine-download", VoiceEngine.Program.Name), "llama-server.exe", "ggml-cuda.dll");
        Zip(Path.Combine(paths.Root, "voice-engine-download", VoiceEngine.Runtime.Name), "cudart64_13.dll");
        using var http = new HttpClient();
        var updater = new VoiceEngineUpdater(http, paths);
        Assert.False(updater.IsInstalled);

        await updater.InstallAsync(VoiceEngineUpdater.Pick(Release()) with { Tag = VoiceEngine.Tag }, _ => { });

        Assert.True(updater.IsInstalled);
        Assert.True(updater.IsCurrent);
        Assert.Equal(VoiceEngine.Tag, updater.InstalledTag);
        Assert.True(File.Exists(Path.Combine(paths.VoiceEngineDirectory, "cudart64_13.dll")));
        Assert.Equal("chat engine", File.ReadAllText(Path.Combine(paths.EngineDirectory, "llama-server.exe")));
        Assert.Equal(Path.Combine(paths.VoiceEngineDirectory, "llama-server.exe"), new VoiceServerLocator(paths, readOverride: false).Find());
        // Only the pinned build is ever installed.
        var other = new EngineRelease("b1", "CUDA 13.5", new ReleaseAsset("x.zip", "https://x", 1, new string('e', 64)), null, null);
        await Assert.ThrowsAsync<HubException>(() => updater.InstallAsync(other, _ => { }));
    }

    [Fact]
    public void The_voice_engine_is_never_the_chat_engine_or_one_on_the_PC()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        Directory.CreateDirectory(paths.EngineDirectory);
        File.WriteAllText(Path.Combine(paths.EngineDirectory, "llama-server.exe"), "chat engine");
        Assert.Null(new VoiceServerLocator(paths, readOverride: false).Find());
    }

    [Fact]
    public void It_is_known_by_its_headers_and_is_never_a_chat_model()
    {
        var models = Path.Combine(_root, "models");
        var voice = Path.Combine(models, "voice");
        var dir = ChatterboxFolder(voice, model: "renamed.gguf");
        var pack = Assert.Single(VoiceLibrary.Packs(voice));
        Assert.Equal(VoiceKind.Chatterbox, pack.Kind);
        Assert.Equal(Path.Combine(dir, "renamed.gguf"), pack.ModelFile);
        Assert.Equal(Path.Combine(dir, "mmproj-chatterbox-turbo-F16.gguf"), pack.Projector);
        var option = Assert.Single(VoiceLibrary.Options(pack));
        Assert.Equal(new VoiceId(VoiceKind.Chatterbox, Chatterbox.Folder, "default"), option.Id);
        Assert.Equal("Uses the graphics card · about 2.5 GB", option.Card);

        // Its model alone, or a GGUF with another name, is no voice.
        var half = Path.Combine(voice, "half");
        VideoModelsTests.WriteGguf(Path.Combine(half, "chatterbox-turbo-Q8_0.gguf"), ("general.architecture", "gpt2"), ("general.name", "chatterbox-turbo"));
        Assert.Null(VoiceLibrary.ReadPack(half));
        var other = Path.Combine(voice, "other");
        VideoModelsTests.WriteGguf(Path.Combine(other, "a.gguf"), ("general.architecture", "gpt2"), ("general.name", "another"));
        VideoModelsTests.WriteGguf(Path.Combine(other, "mmproj-a.gguf"), ("general.architecture", "clip"), ("general.type", "mmproj"), ("clip.gen.audio.projector_type", "other"));
        Assert.Null(VoiceLibrary.ReadPack(other));

        VideoModelsTests.WriteGguf(Path.Combine(models, "chat", "writer-Q8_0.gguf"), ("general.architecture", "llama"));
        var listed = ModelLibrary.ScanAll([models]);
        Assert.Equal(["writer-Q8_0"], listed.Select(m => m.Name));
    }

    [Fact]
    public void The_speech_server_starts_with_the_trials_switches_offline_and_asks_for_one_voice_without_a_sample()
    {
        Assert.Equal(["-m", "m.gguf", "--mmproj", "p.gguf", "--host", "127.0.0.1", "--port", "5123", "-c", "8192", "--no-webui", "--offline"],
            SpeechServer.Arguments("m.gguf", "p.gguf", 5123));

        var body = JsonDocument.Parse(SpeechServer.RequestBody("Hello there.")).RootElement;
        Assert.Equal(["input", "voice", "response_format", "stream", "n_predict", "seed"], body.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Hello there.", body.GetProperty("input").GetString());
        Assert.Equal("default", body.GetProperty("voice").GetString());
        Assert.Equal("pcm16", body.GetProperty("response_format").GetString());
        Assert.True(body.GetProperty("stream").GetBoolean());
        Assert.Equal(248, body.GetProperty("n_predict").GetInt32());

        Assert.Equal(200, Chatterbox.FramesFor(""));
        Assert.Equal(4096, Chatterbox.FramesFor(new string('a', 5000)));

        // Since M30 step 4 the file also holds the cloned voices' request, on purpose: Chatterbox's body above still has
        // no sample, and the only sample anywhere is the clip in base64 in the body (ClonedVoiceTests pins it). Never a
        // path to a clip, never a transcript, never a speed.
        var source = File.ReadAllText(Path.Combine(Src(), "DogAI.Engine", "Voice", "SpeechServer.cs"));
        Assert.Equal(1, Regex.Matches(source, "speaker_ref").Count);
        Assert.Contains("[\"speaker_ref_b64\"] = Convert.ToBase64String(clip)", source);
        Assert.DoesNotContain("speaker_ref_text", source);
        Assert.DoesNotContain("\"speed\"", source);
        Assert.Contains("EngineEnvironment.Clean(start)", source);
        Assert.Contains("EngineEnvironment.StartQuietly(process)", source);
        Assert.Contains("LLAMA_API_KEY", source);
    }

    [Fact]
    public void Sound_arrives_as_16_bit_samples()
    {
        byte[] mono = [0x00, 0x40, 0x00, 0xC0, 0xFF, 0x7F];
        Assert.Equal([0.5f, -0.5f, 32767 / 32768f], SpeechServer.Pcm16(mono, 1));
        byte[] stereo = [0x00, 0x40, 0x00, 0x00, 0x01];
        Assert.Equal([0.25f], SpeechServer.Pcm16(stereo, 2));
    }

    private sealed class Meter(long free) : ICardMeter
    {
        public int Reads { get; private set; }

        public Task<CardMemory?> ReadAsync(CancellationToken ct = default)
        {
            Reads++;
            return Task.FromResult<CardMemory?>(new CardMemory(24L << 30, free));
        }
    }

    [Fact]
    public void No_page_reads_a_js_answer_into_a_nullable_value_type()
    {
        // M30 step 5: InvokeAsync<double?> threw on a null answer ("Null object cannot be converted to a value type")
        // and took the whole page down (Make a voice, when Windows' Open dialog was cancelled). Answer a number, or read
        // a reference type.
        var pattern = new System.Text.RegularExpressions.Regex(@"InvokeAsync<\s*(bool|byte|short|int|long|float|double|decimal)\s*\?\s*>");
        var ui = Path.Combine(TestPaths.Repo, "src", "DogAI.UI");
        var found = Directory.EnumerateFiles(ui, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => pattern.IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToList();
        Assert.Empty(found);
    }

    private sealed class HeldMeter(long free) : ICardMeter
    {
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Reads;

        public async Task<CardMemory?> ReadAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref Reads);
            await Release.Task.WaitAsync(ct);
            return new CardMemory(24L << 30, free);
        }
    }

    [Fact]
    public async Task Two_voice_servers_never_measure_the_card_at_the_same_moment()
    {
        // M30 step 5: read-aloud warms a story's narrator and characters together; two servers measuring at once would
        // both see the room only one has. The second measures only once the first's start is over.
        var paths = new AppPaths(Path.Combine(_root, "data"));
        var folder = ChatterboxFolder(Path.Combine(_root, "models", "voice"));
        Directory.CreateDirectory(paths.VoiceEngineDirectory);
        File.WriteAllText(Path.Combine(paths.VoiceEngineDirectory, "llama-server.exe"), "not run");
        using var http = new LoopbackHttp();
        var first = new HeldMeter(2L << 30);
        var second = new HeldMeter(2L << 30);
        using var a = new SpeechServer(http, new VoiceServerLocator(paths, readOverride: false), first, new CardDoor());
        using var b = new SpeechServer(http, new VoiceServerLocator(paths, readOverride: false), second, new CardDoor());
        var speakingA = a.SpeakAsync(folder, "Hello.");
        for (var i = 0; i < 200 && Volatile.Read(ref first.Reads) == 0; i++) await Task.Delay(10);
        Assert.Equal(1, Volatile.Read(ref first.Reads));
        var speakingB = b.SpeakAsync(folder, "Hello.");
        await Task.Delay(300);
        Assert.Equal(0, Volatile.Read(ref second.Reads));
        first.Release.SetResult();
        await Assert.ThrowsAsync<CardVoiceAwayException>(() => speakingA);
        for (var i = 0; i < 200 && Volatile.Read(ref second.Reads) == 0; i++) await Task.Delay(10);
        Assert.Equal(1, Volatile.Read(ref second.Reads));
        second.Release.SetResult();
        await Assert.ThrowsAsync<CardVoiceAwayException>(() => speakingB);
    }

    [Fact]
    public async Task The_speech_server_stays_off_a_card_with_no_room_or_while_a_video_is_made_and_says_why()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        var folder = ChatterboxFolder(Path.Combine(_root, "models", "voice"));
        using var http = new LoopbackHttp();

        using (var none = new SpeechServer(http, new VoiceServerLocator(paths, readOverride: false), new Meter(20L << 30), new CardDoor()))
            Assert.Equal(CardVoiceWords.NoEngine, (await Assert.ThrowsAsync<CardVoiceAwayException>(() => none.SpeakAsync(folder, "Hello."))).Message);

        Directory.CreateDirectory(paths.VoiceEngineDirectory);
        File.WriteAllText(Path.Combine(paths.VoiceEngineDirectory, "llama-server.exe"), "not run");
        var full = new Meter(2L << 30);
        using (var server = new SpeechServer(http, new VoiceServerLocator(paths, readOverride: false), full, new CardDoor()))
        {
            var away = await Assert.ThrowsAsync<CardVoiceAwayException>(() => server.SpeakAsync(folder, "Hello."));
            Assert.Equal("The graphics card has no room for Chatterbox now (about 2.0 GB free, and it needs about 3.0 GB).", away.Message);
            Assert.False(server.IsRunning);
            Assert.False(server.IsBusy);
        }

        // With room, a program Windows will not start (here a text file) is a failed start: away, never a raw error,
        // and the warm-up read-aloud starts returns quietly.
        using (var server = new SpeechServer(http, new VoiceServerLocator(paths, readOverride: false), new Meter(20L << 30), new CardDoor()))
        {
            var away = await Assert.ThrowsAsync<CardVoiceAwayException>(() => server.SpeakAsync(folder, "Hello."));
            Assert.StartsWith("Chatterbox couldn’t start: ", away.Message);
            await server.WarmUpAsync(folder);
            Assert.False(server.IsRunning);
            Assert.False(server.IsBusy);
        }

        var door = new CardDoor();
        door.Close();
        var meter = new Meter(20L << 30);
        using (var server = new SpeechServer(http, new VoiceServerLocator(paths, readOverride: false), meter, door))
        {
            Assert.Equal(CardVoiceWords.Video, (await Assert.ThrowsAsync<CardVoiceAwayException>(() => server.SpeakAsync(folder, "Hello."))).Message);
            Assert.Equal(0, meter.Reads);
            var guest = (ICardGuest)server;
            Assert.False(guest.HoldsMemory);
            Assert.True(await guest.LetGoAsync());
            Assert.True(await guest.StepOffAsync());
        }
    }

    private sealed class AwayCard(string why, bool onePiece = false) : ICardSpeech
    {
        public int Asked { get; private set; }

        public Task<AudioClip> SpeakAsync(string folder, string text, CancellationToken ct = default)
        {
            Asked++;
            if (onePiece) throw new VoiceUnavailableException("Chatterbox couldn’t say that text.");
            throw new CardVoiceAwayException(why);
        }

        public Task StopAsync() => Task.CompletedTask;

        public Task WarmUpAsync(string folder, CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task While_chatterbox_cannot_be_on_the_card_another_voice_reads_and_the_reason_is_given()
    {
        var models = Path.Combine(_root, "models");
        ChatterboxFolder(Path.Combine(models, "voice"));
        var settings = new VoiceFlowTests.MemorySettings(new AppSettings { ModelsDirectory = models });
        var card = new AwayCard(CardVoiceWords.Video);
        using var box = new VoiceBox(settings, card);
        var chatterbox = new VoiceId(VoiceKind.Chatterbox, Chatterbox.Folder, Chatterbox.Speaker);

        var voices = await box.VoicesAsync();
        Assert.Contains(voices, v => v.Id == chatterbox && v.Card == "Uses the graphics card · about 2.5 GB");
        // Never picked by itself: only the owner's choice puts a voice on the card.
        var automatic = await box.ResolveAsync(null);
        Assert.True(automatic is null || !CardVoices.OnCard(automatic.Kind));
        Assert.Equal(chatterbox, await box.ResolveAsync(chatterbox));

        var standIn = await box.StandInVoiceAsync();
        if (standIn is null) return; // a PC without a single Windows voice: nothing can stand in, nothing more to see
        Assert.Equal(VoiceKind.Windows, standIn.Kind);
        var clip = await box.SynthesizeAsync("Hello there.", chatterbox, 1f);
        Assert.True(clip.Samples.Length > 0);
        Assert.Equal(1, card.Asked);
        Assert.Equal($"{CardVoiceWords.Video} {standIn.Describe()} reads meanwhile.", box.StandIn);

        // A piece Chatterbox cannot say is said by the stand-in too: a reading never stops there.
        using var picky = new VoiceBox(settings, new AwayCard("", onePiece: true));
        Assert.True((await picky.SynthesizeAsync("Hello again.", chatterbox, 1f)).Samples.Length > 0);
        Assert.Equal($"{CardVoiceWords.OnePiece} {standIn.Describe()} reads meanwhile.", picky.StandIn);
    }

    private sealed class StandInVoice : ISpeechSynthesizer
    {
        public string? StandIn { get; set; }

        public Task<IReadOnlyList<VoiceOption>> VoicesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<VoiceOption>>([]);
        public Task<VoiceId?> ResolveAsync(VoiceId? wanted, CancellationToken ct = default) => Task.FromResult(wanted);
        public void Refresh() { }

        public Task<AudioClip> SynthesizeAsync(string text, VoiceId voice, float speed, CancellationToken ct = default)
        {
            StandIn = "No room. Heart reads meanwhile.";
            return Task.FromResult(new AudioClip(new float[10], 1000));
        }
    }

    [Fact]
    public async Task Read_aloud_says_who_stands_in_without_calling_it_a_problem()
    {
        var voice = new StandInVoice();
        using var reader = new ReadAloud(voice, new VoiceFlowTests.FakeSpeakers(), new VoiceFlowTests.MemorySettings());
        reader.Speak("msg:1", "One. Two.", new VoiceId(VoiceKind.Chatterbox, Chatterbox.Folder, Chatterbox.Speaker));
        await reader.IdleAsync();
        Assert.Equal("No room. Heart reads meanwhile.", reader.Notice);
        Assert.Null(reader.Problem);

        reader.Speak("msg:2", "Three.", new VoiceId(VoiceKind.Windows, "Zira"));
        await reader.IdleAsync();
        Assert.Null(reader.Notice);
    }

    [Fact]
    public void Every_switch_on_the_voice_kind_names_chatterbox()
    {
        var box = File.ReadAllText(Path.Combine(Src(), "DogAI.Engine", "Voice", "VoiceBox.cs"));
        Assert.Contains("VoiceKind.Piper => PiperConfig(pack)", box);
        Assert.Contains("VoiceKind.Piper => 0", box);
        Assert.Contains("case VoiceKind.Chatterbox or VoiceKind.Cloned:", box);
        Assert.DoesNotContain("_ => PiperConfig", box);
        // Both speech servers are guests of the card (M30 step 4).
        var app = File.ReadAllText(Path.Combine(Src(), "DogAI.App", "App.xaml.cs"));
        Assert.Contains(".Concat(sp.GetRequiredService<DogAI.Engine.Voice.SpeechServers>().All)", app);
        using var http = new LoopbackHttp();
        using var servers = new SpeechServers(
            new SpeechServer(http, new VoiceServerLocator(new AppPaths(Path.GetTempPath()), readOverride: false)),
            new SpeechServer(http, new VoiceServerLocator(new AppPaths(Path.GetTempPath()), readOverride: false), voice: CardVoiceModel.Cloned));
        Assert.Equal([VoiceKind.Chatterbox, VoiceKind.Cloned], servers.All.Select(s => s.Voice.Kind));
    }

    /// <summary>
    /// M31 step 3: before Draw, the Video page counts what the voice servers hold as coming back (they step off for a
    /// clip), as it counts the chat and picture models: on the card, and their working sets in RAM.
    /// </summary>
    [Fact]
    public void The_video_page_counts_the_voice_servers_as_memory_that_comes_back()
    {
        const long Gb = 1L << 30;
        // 13 GB free with Chatterbox (2.5) and a cloned voice (4.6) on the card, a chat model (9) and a picture model (7).
        var reading = new CardMemory(24 * Gb, 13 * Gb, PictureBytes: 7 * Gb, ChatBytes: 9 * Gb, FreeRamBytes: 10 * Gb,
            VoiceBytes: 7 * Gb, VoiceRamBytes: 3 * Gb);
        Assert.Equal((13 * Gb + 9 * Gb + 7 * Gb + 7 * Gb, 10 * Gb + 9 * Gb + 3 * Gb), reading.AfterClearing());
        // As before M31 when no voice server runs, and no RAM figure when RAM was not measured.
        Assert.Equal((20 * Gb, (long?)(12 * Gb)), new CardMemory(24 * Gb, 11 * Gb, 0, 9 * Gb, 3 * Gb).AfterClearing());
        Assert.Equal((15 * Gb, (long?)null), new CardMemory(24 * Gb, 13 * Gb, VoiceBytes: 2 * Gb, VoiceRamBytes: 2 * Gb).AfterClearing());

        // What it changes: a Quick clip that would read the model from the disk with 13 GB free reads it from the card
        // once Chatterbox's 2.5 GB is counted as coming back.
        var quick = DogAI.Core.Video.VideoRequest.For("A fox.", DogAI.Core.Video.VideoQuality.Quick, PictureShape.Wide, -1, null);
        var held = new CardMemory(24 * Gb, 12 * Gb, FreeRamBytes: 9 * Gb, VoiceBytes: 5 * Gb / 2, VoiceRamBytes: 2 * Gb);
        Assert.Equal(DogAI.Core.Video.VideoModelPlace.Disk, DogAI.Core.Video.VideoMemory.Place(held.FreeBytes, held.FreeRamBytes, quick));
        var (card, ram) = held.AfterClearing();
        Assert.NotEqual(DogAI.Core.Video.VideoModelPlace.Disk, DogAI.Core.Video.VideoMemory.Place(card, ram, quick));

        // The app check's own numbers (M31 step 3, both voice servers loaded: 4.63 + 2.28 GB on the card, 3.81 + 2.12 GB of RAM).
        // A: 9.4 GiB of the card and 5.7 of RAM free: uncounted, the RAM refusal; counted, room for the model on the card.
        var a = new CardMemory(24 * Gb, 94 * Gb / 10, FreeRamBytes: 57 * Gb / 10, VoiceBytes: 691 * Gb / 100, VoiceRamBytes: 593 * Gb / 100);
        Assert.True(DogAI.Core.Video.VideoMemory.RamShortFor(a.FreeBytes, a.FreeRamBytes, quick));
        var (aCard, aRam) = a.AfterClearing();
        Assert.False(DogAI.Core.Video.VideoMemory.RamShortFor(aCard, aRam, quick));
        // B: 6.05 GiB of the card and 5.2 of RAM free: uncounted, too little card for any line before Draw (the
        // coordinator would have refused at Draw); counted, the RAM refusal shows before Draw, with the voices' RAM in it.
        var b = new CardMemory(24 * Gb, 605 * Gb / 100, FreeRamBytes: 52 * Gb / 10, VoiceBytes: 691 * Gb / 100, VoiceRamBytes: 593 * Gb / 100);
        Assert.False(DogAI.Core.Video.VideoMemory.RoomFor(b.FreeBytes, quick));
        var (bCard, bRam) = b.AfterClearing();
        Assert.True(DogAI.Core.Video.VideoMemory.RoomFor(bCard, quick));
        Assert.True(DogAI.Core.Video.VideoMemory.RamShortFor(bCard, bRam, quick));

        // The page reads it from the record, the meter is given the voice servers, and the page reads again when one starts or stops.
        var page = File.ReadAllText(Path.Combine(Src(), "DogAI.UI", "Pages", "VideoMake.razor"));
        Assert.Contains("private (long Card, long? Ram)? AfterClearing => _reading?.AfterClearing();", page);
        Assert.Contains("Voices.Changed += OnVoicesChanged;", page);
        Assert.Contains("Voices.Changed -= OnVoicesChanged;", page);
        var app = File.ReadAllText(Path.Combine(Src(), "DogAI.App", "App.xaml.cs"));
        Assert.Contains("() => sp.GetRequiredService<DogAI.Engine.Voice.SpeechServers>().All.Select(s => s.ProcessId)", app);
    }

    [Fact]
    public void One_engine_installs_at_a_time()
    {
        var tab = File.ReadAllText(Path.Combine(Src(), "DogAI.UI", "Components", "Models", "EngineTab.razor"));
        Assert.Contains("<PictureEngineBox Blocked=\"@(_installing is not null || _voiceInstalling || _removing)\"", tab);
        Assert.Contains("<VoiceEngineBox Blocked=\"@(_installing is not null || _pictureInstalling || _removing)\"", tab);
        Assert.Contains("await Speech.StopAsync();", tab);
    }

    private static string Src()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("DogAI.sln was not found."), "src");
    }
}
