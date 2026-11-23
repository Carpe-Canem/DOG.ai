using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using DogAI.Core.Net;
using DogAI.Core.Voice;
using DogAI.Engine.Voice;
using DogAI.Hub;
using ICSharpCode.SharpZipLib.BZip2;

namespace DogAI.Tests;

/// <summary>Supertonic 3 on the processor (M30 step 2): its voices, its package, the archive it comes in.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class SupertonicTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-supertonic-" + Guid.NewGuid().ToString("N"));

    public SupertonicTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public void The_ten_voices_keep_sherpas_order_and_the_paces_the_owner_heard()
    {
        Assert.Equal(["F1", "F2", "F3", "F4", "F5", "M1", "M2", "M3", "M4", "M5"], SupertonicVoices.Names);
        Assert.Equal(0, SupertonicVoices.Sid("F1"));
        Assert.Equal(9, SupertonicVoices.Sid("M5"));
        Assert.Equal(9, SupertonicVoices.Sid("m5"));
        Assert.Equal(-1, SupertonicVoices.Sid("M6"));
        Assert.Equal(8, SupertonicVoices.Steps);
        Assert.Equal("en", SupertonicVoices.Language);

        // M30 step 1: the speed each voice was heard at, to speak at Kokoro's pace.
        var paces = new Dictionary<string, float>
        {
            ["F1"] = 1.315f, ["F2"] = 1.239f, ["F3"] = 1.353f, ["F4"] = 1.142f, ["F5"] = 1.274f,
            ["M1"] = 1.178f, ["M2"] = 1.153f, ["M3"] = 0.986f, ["M4"] = 1.106f, ["M5"] = 1.175f,
        };
        foreach (var (name, pace) in paces)
        {
            Assert.Equal(pace, SupertonicVoices.Speed(name, 1f), 3);
            Assert.Equal(pace * 0.5f, SupertonicVoices.Speed(name, 0.5f), 3);
            Assert.Equal(Math.Min(pace * 1.1f, 1.4f), SupertonicVoices.Speed(name, 1.1f), 3);
            Assert.Equal(1.4f, SupertonicVoices.Speed(name, 2f), 3);
        }
        // Faster than 1.4 Supertonic runs its words together (heard back by Whisper in M30 step 2).
        Assert.Equal(1.4f, SupertonicVoices.MaxSpeed);
        Assert.Equal(1.175f * 0.5f, SupertonicVoices.Speed("M5", 0.1f), 3);
    }

    [Fact]
    public void A_supertonic_voice_is_saved_and_read_back_by_its_folder_and_name()
    {
        var id = new VoiceId(VoiceKind.Supertonic, SupertonicVoices.Package, "M5");
        Assert.Equal("supertonic:sherpa-onnx-supertonic-3-tts-int8-2026-05-11/M5", id.ToString());
        Assert.Equal(id, VoiceId.Parse(id.ToString()));
        Assert.Null(VoiceId.Parse("supertonic:M5"));
        Assert.Null(VoiceId.Parse("supertonic:a\\b/M5"));
        Assert.Equal("M5 (English, male)", id.Describe());
        Assert.Equal("F2 (English, female)", SupertonicVoices.Describe("F2"));

        // The kinds there were before are written as before.
        Assert.Equal("kokoro:k/af_heart", new VoiceId(VoiceKind.Kokoro, "k", "af_heart").ToString());
        Assert.Equal("piper:p", new VoiceId(VoiceKind.Piper, "p").ToString());
        Assert.Equal("windows:Microsoft Zira Desktop", new VoiceId(VoiceKind.Windows, "Microsoft Zira Desktop").ToString());
    }

    [Fact]
    public void The_download_is_the_pinned_archive_from_sherpa_onnxs_release_on_github()
    {
        var d = Assert.Single(VoiceCatalog.All, d => d.Archive is not null);
        Assert.Equal("Supertonic 3", d.Title);
        Assert.Equal(VoiceModelUse.Speaking, d.Use);
        Assert.Equal(SupertonicVoices.Package, d.Target);
        var a = d.Archive!;
        Assert.Equal("https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2", a.Url);
        Assert.Equal(128_774_318, a.Bytes);
        Assert.Equal("82fa96f91c4ef8abaae3a14a3f4153facf88bed821d1f7331cec2700f432c427", a.Sha256);
        Assert.True(OriginPolicy.IsAllowedHubUri(new Uri(a.Url)));
        Assert.Equal(SupertonicVoices.Files, a.Required);
        Assert.Contains("LICENSE", a.Files);
        Assert.Equal("Supertonic 3", VoiceCatalog.Title(SupertonicVoices.Package));
    }

    [Fact]
    public void Its_folder_is_recognised_by_its_files_and_offers_ten_english_voices()
    {
        var voice = Path.Combine(_root, "voice");
        var pack = Package(Path.Combine(voice, SupertonicVoices.Package));
        Package(Path.Combine(voice, ArchiveUnpacker.Staging, SupertonicVoices.Package)); // a half-unpacked one is never a voice
        var incomplete = Package(Path.Combine(voice, "supertonic-copy"));
        File.Delete(Path.Combine(incomplete, "voice.bin"));

        var found = Assert.Single(VoiceLibrary.Packs(voice));
        Assert.Equal(VoiceKind.Supertonic, found.Kind);
        Assert.Equal(pack, found.Folder);
        var options = VoiceLibrary.Options(found).ToList();
        Assert.Equal(10, options.Count);
        Assert.Equal(SupertonicVoices.Names, options.Select(o => o.Id.Speaker));
        Assert.All(options, o => Assert.Equal("Supertonic 3", o.Group));
        Assert.Contains(options, o => o.Id == new VoiceId(VoiceKind.Supertonic, SupertonicVoices.Package, "M5") && o.Label == "M5 (English, male)");
        Assert.DoesNotContain(options, o => o.Label.Contains("favorite", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Unpacking_takes_only_the_named_files_from_the_top_folder_and_deletes_the_archive()
    {
        var archive = Path.Combine(_root, "s.tar.bz2");
        File.WriteAllBytes(archive, Archive(w =>
        {
            Add(w, "pkg/", null);
            foreach (var f in SupertonicVoices.Unpacked) Add(w, "pkg/" + f, f);
            Add(w, "pkg/extra.onnx", "not wanted");
            Add(w, "pkg/deeper/LICENSE", "not the package's licence");
            Add(w, "../voice.bin", "outside");
            w.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, "pkg/tts.json") { LinkName = "C:/Windows/win.ini" });
        }));

        ArchiveUnpacker.Install(archive, _root, Unpack());

        var target = Path.Combine(_root, "pkg-in");
        Assert.Equal(SupertonicVoices.Unpacked.Order(), Directory.GetFiles(target).Select(Path.GetFileName).Order()!);
        Assert.Equal("LICENSE", File.ReadAllText(Path.Combine(target, "LICENSE")));
        Assert.Equal("tts.json", File.ReadAllText(Path.Combine(target, "tts.json")));
        Assert.False(File.Exists(archive));
        Assert.False(Directory.Exists(Path.Combine(_root, ArchiveUnpacker.Staging)));
        Assert.False(File.Exists(Path.Combine(_root, "voice.bin")));
    }

    [Fact]
    public void An_archive_without_the_model_installs_nothing_and_says_so()
    {
        var archive = Path.Combine(_root, "s.tar.bz2");
        File.WriteAllBytes(archive, Archive(w => Add(w, "pkg/tts.json", "{}")));
        var target = Path.Combine(_root, "pkg-in");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "keep.txt"), "an earlier install");

        var e = Assert.Throws<HubException>(() => ArchiveUnpacker.Install(archive, _root, Unpack()));
        Assert.Contains("voice.bin", e.Message);
        Assert.True(File.Exists(Path.Combine(target, "keep.txt")));
        Assert.False(Directory.Exists(Path.Combine(_root, ArchiveUnpacker.Staging)));

        File.WriteAllBytes(archive, Encoding.ASCII.GetBytes("not a bzip2 file at all"));
        Assert.Contains("could not be unpacked", Assert.Throws<HubException>(() => ArchiveUnpacker.Install(archive, _root, Unpack())).Message);
    }

    [Fact]
    public void A_folder_already_unpacked_counts_when_the_archive_is_gone()
    {
        Package(Path.Combine(_root, "pkg-in"));
        ArchiveUnpacker.Install(Path.Combine(_root, "gone.tar.bz2"), _root, Unpack());
        Assert.Throws<HubException>(() => ArchiveUnpacker.Install(Path.Combine(_root, "gone.tar.bz2"), _root, Unpack("other")));
    }

    [Fact]
    public async Task The_download_is_checked_unpacked_and_only_then_done()
    {
        var bytes = Archive(w =>
        {
            foreach (var f in SupertonicVoices.Unpacked) Add(w, SupertonicVoices.Package + "/" + f, f);
        });
        var server = new FileServer();
        var url = VoiceCatalog.SupertonicArchive.Url;
        server.Files[url] = bytes;
        var gate = new OnlineGate();
        var session = new OnlineSession(gate);
        session.EnterModels();
        session.SetWanted(true);
        var store = new MemoryDocumentStore();
        var manager = new DownloadManager(new HttpClient(new GatedHttpHandler(gate, new NetworkAudit(), server)), store, session, new HfToken(), _ => null);
        var folder = Path.Combine(_root, "voice");
        DownloadJob? completed = null;
        var packsAtCompletion = -1;
        manager.Completed += j =>
        {
            completed = j;
            packsAtCompletion = VoiceLibrary.Packs(folder).Count;
        };

        var job = await manager.EnqueueAsync(new DownloadJob
        {
            Repo = VoiceCatalog.SupertonicRepo,
            Title = "Supertonic 3",
            UseCase = "voice",
            Folder = folder,
            Parts = [new DownloadPart { Url = url, FileName = SupertonicVoices.Package + ".tar.bz2", Size = bytes.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) }],
            Unpack = new ArchiveUnpack { Into = SupertonicVoices.Package, Files = SupertonicVoices.Unpacked, Required = SupertonicVoices.Files },
        });
        await manager.IdleAsync();

        Assert.Equal(DownloadStatus.Done, job.Status);
        Assert.Same(job, completed);
        Assert.Equal(1, packsAtCompletion);
        Assert.False(job.Unpacking);
        Assert.False(File.Exists(Path.Combine(folder, SupertonicVoices.Package + ".tar.bz2")));
        Assert.Equal(VoiceKind.Supertonic, Assert.Single(VoiceLibrary.Packs(folder)).Kind);

        // The unpack instruction survives a restart (the queue is saved).
        var again = new DownloadManager(new HttpClient(server), store, session, new HfToken(), _ => null);
        await again.LoadAsync();
        Assert.Equal(SupertonicVoices.Package, Assert.Single(again.Jobs).Unpack?.Into);
    }

    [Fact]
    public async Task A_damaged_archive_is_never_unpacked()
    {
        var bytes = Archive(w => { foreach (var f in SupertonicVoices.Unpacked) Add(w, "p/" + f, f); });
        var server = new FileServer();
        server.Files[VoiceCatalog.SupertonicArchive.Url] = bytes;
        var session = new OnlineSession(new OnlineGate());
        session.EnterModels();
        session.SetWanted(true);
        var manager = new DownloadManager(new HttpClient(server), new MemoryDocumentStore(), session, new HfToken(), _ => null);
        var folder = Path.Combine(_root, "voice");

        var job = await manager.EnqueueAsync(new DownloadJob
        {
            Repo = VoiceCatalog.SupertonicRepo,
            Title = "Supertonic 3",
            Folder = folder,
            Parts = [new DownloadPart { Url = VoiceCatalog.SupertonicArchive.Url, FileName = "s.tar.bz2", Size = bytes.Length, Sha256 = VoiceCatalog.SupertonicArchive.Sha256 }],
            Unpack = new ArchiveUnpack { Into = "s", Files = SupertonicVoices.Unpacked, Required = SupertonicVoices.Files },
        });
        await manager.IdleAsync();

        Assert.Equal(DownloadStatus.Failed, job.Status);
        Assert.Contains("checksum", job.Message);
        Assert.False(Directory.Exists(Path.Combine(folder, "s")));
    }

    [Fact]
    public void Only_supertonic_goes_through_the_request_with_a_config()
    {
        // Kokoro and Piper keep the plain call they had (speed and speaker); Supertonic's request is its own.
        var source = File.ReadAllText(Path.Combine(Src(), "DogAI.Engine", "Voice", "VoiceBox.cs"));
        Assert.Contains(": tts.Generate(text, speed, speaker);", source);
        Assert.Contains("pack.Kind == VoiceKind.Supertonic", source);
        var request = VoiceBox.SupertonicRequest("M5", 9, 1f);
        Assert.Equal(9, request.Sid);
        Assert.Equal(8, request.NumSteps);
        Assert.Equal(1.175f, request.Speed, 3);
        Assert.Equal("en", request.Extra["lang"]);
    }

    private static string Src()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("DogAI.sln was not found."), "src");
    }

    private static ArchiveUnpack Unpack(string into = "pkg-in") =>
        new() { Into = into, Files = SupertonicVoices.Unpacked, Required = SupertonicVoices.Files };

    /// <summary>A folder holding Supertonic's seven files (tiny made-up ones).</summary>
    internal static string Package(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in SupertonicVoices.Files) File.WriteAllText(Path.Combine(dir, f), f);
        return dir;
    }

    private static byte[] Archive(Action<TarWriter> fill)
    {
        using var output = new MemoryStream();
        using (var bz = new BZip2OutputStream(output) { IsStreamOwner = false })
        using (var tar = new TarWriter(bz, TarEntryFormat.Pax, leaveOpen: true))
            fill(tar);
        return output.ToArray();
    }

    private static void Add(TarWriter w, string name, string? text)
    {
        if (text is null)
        {
            w.WriteEntry(new PaxTarEntry(TarEntryType.Directory, name));
            return;
        }
        w.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)) });
    }
}
