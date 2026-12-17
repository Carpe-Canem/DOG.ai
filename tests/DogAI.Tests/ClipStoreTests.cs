using DogAI.Core.Text;
using System.IO.Compression;
using System.Text;
using DogAI.Core;
using DogAI.Core.Characters;
using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Privacy;
using DogAI.Core.Video;
using DogAI.Data;
using DogAI.Engine.Images;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>
/// Kept clips (M20 step 2): what may be kept (a plain WebM, a small still, a checked first frame, file names without
/// folders), the table and its store, and that the lock, backups, restore, a moved portable folder and "removed is
/// gone" cover them with nothing made specially. Every test works in its own throwaway folder.
/// </summary>
public sealed class ClipStoreTests : IDisposable
{
    private const int Rounds = 1000;
    private const string Word = "zqxclipword";
    private static readonly byte[] StillMarker = Encoding.ASCII.GetBytes("\u0001CLIP-STILL-BYTES-NUMBAT\u0002");
    private static readonly byte[] FrameMarker = Encoding.ASCII.GetBytes("\u0001CLIP-FIRST-FRAME-BYTES-DUNNART\u0002");
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-clips-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ---- Helpers ----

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

    private static async Task Use(AppPaths paths, byte[]? key, Func<IServiceProvider, Task> work)
    {
        await using (var services = Open(paths, key))
        {
            await services.MigrateDogDatabaseAsync();
            await work(services);
            await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        }
        SqliteConnection.ClearAllPools();
    }

    private static IClipStore Store(IServiceProvider services) => services.GetRequiredService<IClipStore>();

    /// <summary>
    /// A clip as the Video section keeps it: made from a sentence and a first frame, with a still. Each of its three
    /// large values holds a marker of its own, so a search of a data folder's bytes can tell them apart.
    /// </summary>
    private static Clip Sample(int seed = 1, bool withFrame = true, int filler = 400, byte[]? marker = null, string kind = ClipOwners.Video, long owner = ClipOwners.VideoOwner, bool faster = false)
    {
        var frame = withFrame ? KeptPictureTests.Webp(960, 640, seed: seed, marker: FrameMarker) : null;
        var request = VideoRequest.For($"A fox runs through the snow, {Word}", VideoQuality.Quick, PictureShape.Wide, startFrame: frame, faster: faster);
        var result = new VideoResult(TestWebm.Make(960, 640, 121, seed, filler, marker), 960, 640, 121, 24, 4_000_000_000 + seed);
        return Clip.Of(kind, owner, VideoFiles.Wan22, request, result, KeptPictureTests.Webp(384, 256, 2000, seed, StillMarker));
    }

    private static readonly byte[] JoinedFirst = TestWebm.FrameMark("JOINED-FIRST-PART-WOMBAT", 7), JoinedSecond = TestWebm.FrameMark("JOINED-SECOND-PART-BILBY", 99);

    /// <summary>
    /// A joined clip as the Video section keeps one: two or three clips in one video (each frame of each part begins
    /// with a mark of its own), with its last part's sentence and first frame.
    /// </summary>
    private static Clip Joined(int seed = 1, int parts = 2, int filler = 400)
    {
        var frame = KeptPictureTests.Webp(960, 640, seed: seed, marker: FrameMarker);
        var request = VideoRequest.For($"The fox walks on, {Word}", VideoQuality.Quick, PictureShape.Wide, startFrame: frame);
        var video = TestWebm.Make(960, 640, 121, seed, filler, mark: "JOINED-FIRST-PART-WOMBAT");
        for (var part = 1; part < parts; part++)
        {
            video = WebmJoin.Join(video, TestWebm.Make(960, 640, 121, seed + part, filler, mark: part == 1 ? "JOINED-SECOND-PART-BILBY" : "JOINED-THIRD-PART-QUENDA"), out var problem);
            Assert.True(video is not null, problem);
        }
        var result = new VideoResult(video!, 960, 640, VideoClips.FramesOf(121, parts), 24, 4_000_000_000 + seed);
        return Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.Wan22, request, result, KeptPictureTests.Webp(384, 256, 2000, seed, StillMarker), parts);
    }

    /// <summary>True when the folder holds a frame of a joined sample's first part and (unless told otherwise) one of its second.</summary>
    private static bool HoldsJoined(string path, bool second = true) => Holds(path, JoinedFirst) || (second && Holds(path, JoinedSecond));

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
            return []; // SQLite removes its log files when the last connection closes
        }
    }

    /// <summary>True when a file, or any file under a folder, holds these bytes.</summary>
    private static bool Holds(string path, byte[] bytes) =>
        (Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories) : [path]).Any(f => Bytes(f).AsSpan().IndexOf(bytes) >= 0);

    /// <summary>True when the folder holds any piece of a sample clip: its video, its still, its first frame or its sentence.</summary>
    private static bool HoldsClip(string path) =>
        Holds(path, TestWebm.Marker) || Holds(path, StillMarker) || Holds(path, FrameMarker) || Holds(path, Encoding.UTF8.GetBytes(Word));

    private static List<string> Columns(AppPaths paths, string where = "") => Columns(paths, null, where);

    private static List<string> Columns(AppPaths paths, byte[]? key, string where = "")
    {
        using var db = new SqliteConnection(DatabaseLock.ConnectionString(paths.DatabaseFile, key));
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = $"SELECT name FROM pragma_table_info('Clips') {where} ORDER BY cid";
        var columns = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) columns.Add(reader.GetString(0));
        return columns;
    }

    // ---- The store ----

    [Fact]
    public async Task A_kept_clip_comes_back_byte_for_byte_with_what_made_it()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            var sample = Sample();
            var (video, still, frame) = (sample.Video!, sample.Still!, sample.StartFrame!);

            var kept = await Store(s).AddAsync(sample);

            Assert.True(kept.Id > 0);
            Assert.True(kept.CreatedAt > DateTime.UtcNow.AddMinutes(-1));
            var read = (await Store(s).GetAsync(kept.Id))!;
            Assert.Equal(video, read.Video);
            Assert.Equal(still, read.Still);
            Assert.Equal(frame, read.StartFrame);
            Assert.Equal((video.Length, frame.Length, true), (read.VideoBytes, read.StartFrameBytes, read.HasStartFrame));
            Assert.Equal((ClipOwners.Video, 0L), (read.OwnerKind, read.OwnerId));
            Assert.Equal(VideoFiles.Wan22, read.Files);
            Assert.Equal(4_000_000_001, read.Seed);

            // The request that makes it again is the one that made it, with the seed that was used.
            var again = read.ToRequest();
            Assert.Empty(again.Problems());
            Assert.Equal(($"A fox runs through the snow, {Word}", 960, 640, 4_000_000_001L, VideoDecoder.Fast, VideoRequest.FixedNegative),
                (again.Prompt, again.Width, again.Height, again.Seed, again.Decoder, again.NegativePrompt));
            Assert.Equal((121, 24, 20, "euler", 5.0, 5.0, 70), (again.Frames, again.Fps, again.Steps, again.Sampler, again.Guidance, again.FlowShift, again.Compression));
            Assert.Equal(frame, again.StartFrame);
            Assert.Equal(@"D:\m\video\diffusion_models\wan2.2_ti2v_5B_fp16.safetensors", read.ModelIn(@"D:\m\video").DiffusionPath);

            Assert.Equal(video, await Store(s).VideoAsync(kept.Id));
            Assert.Equal(frame, await Store(s).StartFrameAsync(kept.Id));
            Assert.Null(await Store(s).GetAsync(kept.Id + 1));
            Assert.Null(await Store(s).VideoAsync(kept.Id + 1));

            // A clip from the sentence alone, at Better's size with the model's own decoder.
            var better = VideoRequest.For("A lake at dawn.", VideoQuality.Better, PictureShape.Tall);
            var second = await Store(s).AddAsync(Clip.Of(ClipOwners.Video, 0, VideoFiles.Wan22, better,
                new VideoResult(TestWebm.Make(832, 1216, 121, 5), 832, 1216, 121, 24, 55)));
            var plain = (await Store(s).GetAsync(second.Id))!;
            Assert.Null(plain.StartFrame);
            Assert.Null(plain.Still);
            Assert.Equal((0, false, VideoDecoder.Own), (plain.StartFrameBytes, plain.HasStartFrame, plain.Decoder));
            Assert.Null(await Store(s).StartFrameAsync(second.Id));

            // The choice "Faster" (M21) is kept with the clip: it changes the frames, so the request that makes the
            // clip again must have it. Neither clip above was made with it.
            Assert.False(read.Faster || again.Faster || plain.Faster);
            var third = await Store(s).AddAsync(Sample(3, faster: true));
            var faster = (await Store(s).GetAsync(third.Id))!;
            Assert.True(faster.Faster);
            Assert.True(faster.ToRequest().Faster);
            Assert.Empty(faster.ToRequest().Problems());
            Assert.Equal(again with { StartFrame = null, Seed = 0 }, faster.ToRequest() with { StartFrame = null, Seed = 0, Faster = false });
            // Lists carry it too (a kept clip's facts say "Faster").
            Assert.True((await Store(s).FactsAsync(third.Id))!.Faster);
            Assert.Equal([true, false, false], (await Store(s).PageAsync(ClipOwners.Video, 0)).Clips.Select(c => c.Faster));
        });
    }

    [Fact]
    public async Task Lists_come_with_the_still_and_without_the_video_or_the_first_frame()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            for (var i = 1; i <= 5; i++) await Store(s).AddAsync(Sample(i));
            await Store(s).AddAsync(Sample(9, kind: ClipOwners.Message, owner: 77));

            var page = await Store(s).PageAsync(ClipOwners.Video, ClipOwners.VideoOwner, 0, 2);

            Assert.Equal((5, 0, true, 2), (page.Total, page.Skip, page.HasMore, page.Next));
            Assert.Equal([5L, 4L], page.Clips.Select(c => c.Id));
            Assert.All(page.Clips, c =>
            {
                Assert.Null(c.Video);
                Assert.Null(c.StartFrame);
                Assert.NotNull(c.Still);
                Assert.True(c.VideoBytes > 0 && c.HasStartFrame);
                Assert.Contains(Word, c.Prompt);
            });
            var rest = await Store(s).PageAsync(ClipOwners.Video, ClipOwners.VideoOwner, page.Next, 10);
            Assert.Equal([3L, 2L, 1L], rest.Clips.Select(c => c.Id));
            Assert.False(rest.HasMore);
            Assert.Empty((await Store(s).PageAsync(ClipOwners.Video, ClipOwners.VideoOwner, 5)).Clips);
            Assert.Equal(6L, Assert.Single((await Store(s).PageAsync(ClipOwners.Message, 77)).Clips).Id);

            var facts = (await Store(s).FactsAsync(3))!;
            Assert.Null(facts.Video);
            Assert.Null(facts.StartFrame);
            Assert.Equal(KeptPictureTests.Webp(384, 256, 2000, 3, StillMarker), facts.Still);
            Assert.Null(await Store(s).FactsAsync(99));
        });
    }

    [Fact]
    public async Task Only_a_plain_webm_with_checked_pictures_and_file_names_is_kept()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            async Task<string> Refused(Action<Clip> change)
            {
                var clip = Sample();
                change(clip);
                return (await Assert.ThrowsAsync<InvalidOperationException>(() => Store(s).AddAsync(clip))).Message;
            }

            // The video: a WebM by its structure, of the clip's own size and length, with nothing written into it.
            Assert.Contains("The video isn’t a plain WebM file: it carries tags", await Refused(c => c.Video = TestWebm.Make(960, 640, 121, inSegment: TestWebm.TagsWith("a fox"))));
            Assert.Contains("it carries an attached file", await Refused(c => c.Video = TestWebm.Make(960, 640, 121, inSegment: TestWebm.El(TestWebm.Attachments))));
            Assert.Contains("isn’t a plain WebM file", await Refused(c => c.Video = KeptPictureTests.Webp(960, 640)));
            Assert.Contains("The video is empty.", await Refused(c => c.Video = null));
            Assert.Contains("640 × 960, not the 960 × 640", await Refused(c => c.Video = TestWebm.Make(640, 960)));
            Assert.Contains("117 frames, not the 121", await Refused(c => c.Video = TestWebm.Make(960, 640, 117)));
            // The still: a small WebP of the clip's shape and nothing else.
            const string Still = "The still isn’t a small WebP of the video’s first frame.";
            Assert.Contains(Still, await Refused(c => c.Still = KeptPictureTests.Webp(960, 640)));
            Assert.Contains(Still, await Refused(c => c.Still = KeptPictureTests.Webp(256, 384)));
            Assert.Contains(Still, await Refused(c => c.Still = TestJpegs.Make(384, 256)));
            // The first frame: as it was checked for the request.
            Assert.Contains("isn’t the shape of the video", await Refused(c => c.StartFrame = KeptPictureTests.Webp(640, 960)));
            Assert.Contains("extra information besides the picture", await Refused(c => c.StartFrame = TestJpegs.Make(960, 640, extra: TestJpegs.Exif())));
            // File names: a path inside the file's own folder, never a full path, and only the two formats.
            Assert.Contains("named by its path inside its own folder", await Refused(c => c.Model = @"D:\DOG.ai\Models\video\diffusion_models\wan.safetensors"));
            Assert.Contains("named by its path inside its own folder", await Refused(c => c.TextEncoder = @"..\umt5.gguf"));
            Assert.Contains("named by its path inside its own folder", await Refused(c => c.FastDecoder = ""));
            Assert.Contains(".safetensors or .gguf", await Refused(c => c.Vae = "wan.ckpt"));
            // And the rest.
            Assert.Contains("doesn’t say what it belongs to", await Refused(c => c.OwnerKind = ""));
            Assert.Contains("seed isn’t known", await Refused(c => c.Seed = -1));
            Assert.Contains("Say in a sentence", await Refused(c => c.Prompt = ""));
            Assert.Contains("multiple of four", await Refused(c => c.Frames = 120));

            Assert.Equal(0, (await Store(s).PageAsync(ClipOwners.Video, 0)).Total);
            Assert.False(HoldsClip(paths.Root));
            // One spelling per file.
            var kept = await Store(s).AddAsync(Sample().Also(c => c.Model = @"wan\wan2.2.safetensors"));
            Assert.Equal("wan/wan2.2.safetensors", (await Store(s).FactsAsync(kept.Id))!.Model);
        });
    }

    [Fact]
    public async Task A_clip_kept_without_a_still_can_be_given_one_and_a_replaced_still_leaves_the_disk()
    {
        var paths = Install("a");
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        var sample = Sample();
        sample.Still = null;
        var kept = await Store(services).AddAsync(sample);
        Assert.False(Holds(paths.Root, StillMarker));

        Assert.True(await Store(services).SetStillAsync(kept.Id, KeptPictureTests.Webp(384, 256, 2000, 1, StillMarker)));
        Assert.True(Holds(paths.Root, StillMarker));
        Assert.False(await Store(services).SetStillAsync(kept.Id + 1, KeptPictureTests.Webp(384, 256)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store(services).SetStillAsync(kept.Id, KeptPictureTests.Webp(960, 640)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store(services).SetStillAsync(kept.Id, KeptPictureTests.Webp(256, 384)));

        var other = Encoding.ASCII.GetBytes("\u0001SECOND-STILL-BYTES-POTOROO\u0002");
        Assert.True(await Store(services).SetStillAsync(kept.Id, KeptPictureTests.Webp(384, 256, 2000, 2, other)));
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();

        Assert.True(Holds(paths.Root, other));
        Assert.False(Holds(paths.Root, StillMarker));
        // The video was not rewritten for it.
        Assert.Equal(sample.Video, await Store(services).VideoAsync(kept.Id));
    }

    // ---- The table ----

    [Fact]
    public async Task The_large_values_are_the_last_columns_the_still_first_among_them_and_the_video_the_last_of_all()
    {
        var paths = Install("a");
        await Use(paths, null, _ => Task.CompletedTask);

        var columns = Columns(paths);

        // SQLite walks a large value's pages to reach any column behind it: nothing may come after the video, and
        // nothing a list reads may come after the still.
        Assert.Equal(LargeColumns, columns[^7..]);
        Assert.Equal(
        [
            "Id", "OwnerKind", "OwnerId", "Prompt", "NegativePrompt", "Width", "Height", "Frames", "Fps", "Seed", "Steps", "Sampler", "Guidance",
            "FlowShift", "Decoder", "Compression", "Faster", "Parts", "InPieces", "Kind", "HighNoise", "HighNoiseSteps", "Loras", "WithSound",
            "Model", "Vae", "TextEncoder", "FastDecoder", "VideoBytes", "StartFrameBytes", "SoundBytes", "LeadBytes", "CreatedAt",
            "Still", "SoundEnd", "LeadSound", "LeadClip", "StartFrame", "Sound", "Video",
        ], columns);
    }

    // ---- From M20's table to M21's (the ClipsFaster migration rebuilds it) ----

    private const string M20 = "20261117000042_Clips";

    /// <summary>The table as M20's build made it.</summary>
    private static readonly string[] M20Columns =
    [
        "Id", "OwnerKind", "OwnerId", "Prompt", "NegativePrompt", "Width", "Height", "Frames", "Fps", "Seed", "Steps", "Sampler", "Guidance",
        "FlowShift", "Decoder", "Compression", "Model", "Vae", "TextEncoder", "FastDecoder", "VideoBytes", "StartFrameBytes", "CreatedAt",
        "Still", "StartFrame", "Video",
    ];

    /// <summary>Brings a folder's database to the schema M20's build left it with.</summary>
    private static Task ToM20(AppPaths paths, byte[]? key) => To(paths, key, M20);

    /// <summary>Brings a folder's database to the schema an older build left it with, by that build's last migration.</summary>
    private static async Task To(AppPaths paths, byte[]? key, string migration)
    {
        await using (var services = Open(paths, key))
        {
            var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            await db.GetService<IMigrator>().MigrateAsync(migration);
        }
        SqliteConnection.ClearAllPools();
    }

    private static object? Run(AppPaths paths, byte[]? key, string sql, params (string Name, object? Value)[] values)
    {
        using var db = new SqliteConnection(DatabaseLock.ConnectionString(paths.DatabaseFile, key));
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command.ExecuteScalar();
    }

    /// <summary>Writes a clip the way M20's build did: its 25 columns, and nothing about Faster.</summary>
    private static long InsertM20(AppPaths paths, byte[]? key, Clip c) => (long)Run(paths, key,
        "INSERT INTO Clips (OwnerKind, OwnerId, Prompt, NegativePrompt, Width, Height, Frames, Fps, Seed, Steps, Sampler, Guidance, FlowShift, Decoder, " +
        "Compression, Model, Vae, TextEncoder, FastDecoder, VideoBytes, StartFrameBytes, CreatedAt, Still, StartFrame, Video) VALUES " +
        "($kind, $owner, $prompt, $negative, $width, $height, $frames, $fps, $seed, $steps, $sampler, $guidance, $shift, $decoder, " +
        "$compression, $model, $vae, $text, $fast, $videoBytes, $frameBytes, '2026-11-17 13:03:00', $still, $frame, $video); SELECT last_insert_rowid();",
        ("$kind", c.OwnerKind), ("$owner", c.OwnerId), ("$prompt", c.Prompt), ("$negative", c.NegativePrompt), ("$width", c.Width), ("$height", c.Height),
        ("$frames", c.Frames), ("$fps", c.Fps), ("$seed", c.Seed), ("$steps", c.Steps), ("$sampler", c.Sampler), ("$guidance", c.Guidance),
        ("$shift", c.FlowShift), ("$decoder", (int)c.Decoder), ("$compression", c.Compression), ("$model", c.Model), ("$vae", c.Vae),
        ("$text", c.TextEncoder), ("$fast", c.FastDecoder), ("$videoBytes", c.Video!.Length), ("$frameBytes", c.StartFrame?.Length ?? 0),
        ("$still", c.Still), ("$frame", c.StartFrame), ("$video", c.Video))!;

    /// <summary>How many times a file, or the files under a folder, hold these bytes.</summary>
    private static int Count(string path, byte[] bytes)
    {
        var count = 0;
        foreach (var file in Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories) : [path])
        {
            var data = Bytes(file).AsSpan();
            for (var at = data.IndexOf(bytes); at >= 0;)
            {
                count++;
                var next = data[(at + bytes.Length)..].IndexOf(bytes);
                at = next < 0 ? -1 : at + bytes.Length + next;
            }
        }
        return count;
    }

    [Fact]
    public async Task Clips_kept_in_m20s_build_come_through_the_rebuild_intact_and_read_not_faster()
    {
        var paths = Install("a");
        await ToM20(paths, null);
        Run(paths, null,
            "INSERT INTO Conversations (Mode, Title, SystemPrompt, PresetId, AuthorsNote, AuthorsNoteDepth, Summary, MemoryEnabled, RecallEnabled, TurnOrder, Pinned, CreatedAt, UpdatedAt) " +
            "VALUES ('general', 'Old chat', '', 'balanced', '', 4, '', 1, 1, 0, 0, '2026-11-17 10:00:00', '2026-11-17 10:00:00')");
        Run(paths, null, "INSERT INTO Messages (ConversationId, Role, Content, CreatedAt) VALUES (1, 1, 'An old reply', '2026-11-17 10:00:00')");
        // A clip kept in the Video section from a first frame (megabytes, so its pages are spread through the file),
        // one from a sentence at Better, one that belongs to a message, and one kept and removed again.
        var first = Sample(1, filler: 20_000);
        var better = VideoRequest.For("A lake at dawn.", VideoQuality.Better, PictureShape.Tall);
        var second = Clip.Of(ClipOwners.Video, 0, VideoFiles.Wan22, better, new VideoResult(TestWebm.Make(832, 1216, 121, 5), 832, 1216, 121, 24, 55));
        var third = Sample(3, kind: ClipOwners.Message, owner: 1);
        Assert.Equal([1L, 2L, 3L, 4L], new[] { first, second, third, Sample(4) }.Select(c => InsertM20(paths, null, c)));
        Run(paths, null, "DELETE FROM Clips WHERE Id = 4");
        Assert.Equal(M20Columns, Columns(paths));
        // What M20's build asked the engine for, for each: the request as that build made it from the row.
        var asked = new[] { first, second }.Select(c => SdApi.VideoBody(
            new VideoRequest(c.Prompt, c.Width, c.Height, c.Seed, c.Decoder, c.StartFrame, c.NegativePrompt, c.Frames, c.Fps, c.Steps, c.Sampler, c.Guidance, c.FlowShift, c.Compression),
            c.Seed).ToJsonString()).ToList();

        await Use(paths, null, async s =>
        {
            // The table was rebuilt (twice: for Faster, then for Parts): the new columns sit before the large
            // values, which are still last.
            var columns = Columns(paths);
            Assert.Equal(NowColumns, columns);
            Assert.Equal(LargeColumns, columns[^7..]);

            var page = await Store(s).PageAsync(ClipOwners.Video, 0);
            Assert.Equal([2L, 1L], page.Clips.Select(c => c.Id));
            var one = (await Store(s).GetAsync(1))!;
            Assert.Equal(first.Video, one.Video);
            Assert.Equal(first.Still, one.Still);
            Assert.Equal(first.StartFrame, one.StartFrame);
            Assert.Equal((first.Prompt, first.Seed, first.Video!.Length, first.StartFrame!.Length, new DateTime(2026, 11, 17, 13, 3, 0)),
                (one.Prompt, one.Seed, one.VideoBytes, one.StartFrameBytes, one.CreatedAt));
            var two = (await Store(s).GetAsync(2))!;
            Assert.Equal(second.Video, two.Video);
            Assert.Equal((VideoDecoder.Own, 832, 1216, 55L), (two.Decoder, two.Width, two.Height, two.Seed));
            Assert.Null(two.Still);
            Assert.Null(two.StartFrame);

            // Not faster, one clip each, and the request each gives is the one M20's build gave: the body sent is the same text.
            Assert.False(one.Faster || two.Faster || one.ToRequest().Faster || two.ToRequest().Faster);
            Assert.Equal((1, 1), (one.Parts, two.Parts));
            Assert.Equal(asked[0], SdApi.VideoBody(one.ToRequest(), one.Seed).ToJsonString());
            Assert.Equal(asked[1], SdApi.VideoBody(two.ToRequest(), two.Seed).ToJsonString());
            Assert.DoesNotContain("cache_", asked[0] + asked[1]);
            Assert.Empty(one.Problems());
            // Make one like this puts back what makes that request.
            var like = VideoLike.Of(one).Like!;
            var again = VideoRequest.For(like.Sentence, like.Kept.Quality, like.Kept.Shape, like.Kept.Seed!.Value, like.Frame?.Bytes, like.Kept.Faster); // Keep pressed (M28)
            Assert.Equal(asked[0], SdApi.VideoBody(again, one.Seed).ToJsonString());

            // The ids go on where the old table stopped: the removed clip's id is not given out again.
            var kept = await Store(s).AddAsync(Sample(9, faster: true));
            Assert.Equal(5, kept.Id);
            Assert.True((await Store(s).FactsAsync(5))!.Faster);

            // Index and triggers are back: a deleted message still takes its clip along.
            Assert.Equal(4L, Run(paths, null,
                "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));
            Assert.Equal(0L, Run(paths, null, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE '%Clips_new%'"));
            Assert.NotNull(await Store(s).FactsAsync(3));
            await s.GetRequiredService<IChatStore>().DeleteAsync(1);
            Assert.Null(await Store(s).FactsAsync(3));
        });
    }

    [Fact]
    public async Task The_rebuild_leaves_one_copy_of_a_clip_and_a_clip_removed_afterwards_is_gone()
    {
        var paths = Install("a");
        await ToM20(paths, null);
        // About 3 MB, as a real clip is.
        var id = InsertM20(paths, null, Sample(1, filler: 25_000));
        Assert.Equal(1, Count(paths.Root, TestWebm.Marker));

        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();

        // The old table's pages were given back wiped: the video, the still, the first frame and the sentence are
        // each in the folder once, in the new table.
        Assert.Equal(1, Count(paths.Root, TestWebm.Marker));
        Assert.Equal(1, Count(paths.Root, StillMarker));
        Assert.Equal(1, Count(paths.Root, FrameMarker));
        Assert.Equal(1, Count(paths.Root, Encoding.UTF8.GetBytes(Word)));

        await Store(services).DeleteAsync(id);
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        Assert.False(HoldsClip(paths.Root));
    }

    [Fact]
    public async Task Going_back_to_m20s_build_leaves_its_table_with_every_clip_and_working_triggers()
    {
        var paths = Install("a");
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        var chats = services.GetRequiredService<IChatStore>();
        var chat = await chats.CreateAsync(new Conversation { Title = "A chat" });
        var message = await chats.AddMessageAsync(new ChatMessage { ConversationId = chat.Id, Role = ChatRole.Assistant, Content = "A reply" });
        var plain = Sample(1, filler: 8000);
        var video = plain.Video!;
        await Store(services).AddAsync(plain);
        var faster = await Store(services).AddAsync(Sample(2, faster: true));
        await Store(services).AddAsync(Sample(3, kind: ClipOwners.Message, owner: message.Id));
        var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();

        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync(M20);

        // M20's own table, column for column, with every clip in it.
        Assert.Equal(M20Columns, Columns(paths));
        Assert.Equal(3L, Run(paths, null, "SELECT COUNT(*) FROM Clips"));
        Assert.Equal(video, (byte[])Run(paths, null, "SELECT Video FROM Clips WHERE Id = 1")!);
        Assert.Equal(4L, Run(paths, null,
            "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));
        // Its triggers work: a deleted chat takes its message's clip along.
        await chats.DeleteAsync(chat.Id);
        Assert.Equal(2L, Run(paths, null, "SELECT COUNT(*) FROM Clips"));

        // And forward again. A clip that was Faster reads as plain after the round trip: M20's table has no place for it.
        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync();
        Assert.Equal(video, await Store(services).VideoAsync(1));
        Assert.False((await Store(services).FactsAsync(faster.Id))!.Faster);
        Assert.Equal(4, (await Store(services).AddAsync(Sample(4))).Id);
    }

    [Fact]
    public async Task A_locked_database_from_m20_is_rebuilt_without_a_clip_touching_the_disk_in_the_clear()
    {
        var (paths, key) = LockedInstall("a", "pw");
        await ToM20(paths, key);
        var sample = Sample(1, filler: 8000);
        var (video, still, frame) = (sample.Video!, sample.Still!, sample.StartFrame!);
        var id = InsertM20(paths, key, sample);
        Assert.False(HoldsClip(paths.Root));

        await Use(paths, key, async s =>
        {
            Assert.False(HoldsClip(paths.Root));
            var read = (await Store(s).GetAsync(id))!;
            Assert.Equal(video, read.Video);
            Assert.Equal(still, read.Still);
            Assert.Equal(frame, read.StartFrame);
            Assert.False(read.Faster);
            await Store(s).AddAsync(Sample(2, faster: true));
        });

        Assert.False(HoldsClip(paths.Root));
        Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
        // Turning the lock off compares every table's rows, the rebuilt one among them.
        DatabaseLock.Decrypt(paths.DatabaseFile, key);
        await Use(paths, null, async s =>
        {
            Assert.Equal(video, await Store(s).VideoAsync(id));
            Assert.Equal([true, false], (await Store(s).PageAsync(ClipOwners.Video, 0)).Clips.Select(c => c.Faster));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_backup_made_by_m20s_build_is_restored_and_its_clips_come_back(bool locked)
    {
        var (source, sourceKey) = locked ? LockedInstall("source", "backup password") : (Install("source"), null);
        await ToM20(source, sourceKey);
        var sample = Sample(1, filler: 6000);
        var (video, frame) = (sample.Video!, sample.StartFrame!);
        InsertM20(source, sourceKey, sample);
        var zip = Path.Combine(_root, "m20-backup.zip");
        await DatabaseBackup.CreateAsync(source, zip, "1.0.0", key: sourceKey);

        // Restored into today's DOG.ai, which has a faster clip of its own; the restore replaces it.
        var here = Install("here");
        await Use(here, null, async s => await Store(s).AddAsync(Sample(7, withFrame: false, faster: true).Also(c => c.Prompt = "Mine")));
        await DatabaseBackup.StageAsync(here, zip, backupPassword: locked ? "backup password" : null);
        Assert.NotNull(DatabaseBackup.ApplyPending(here));
        byte[]? key = null;
        if (locked)
        {
            Assert.Equal(DataLockState.Locked, DataLock.Look(here, out var file));
            key = file!.OpenWithPassword("backup password")!;
            DataLock.Settle(here, file, key);
        }
        DatabaseBackup.FinishRestore(here, key);
        // As the backup left it: M20's table, until DOG.ai starts and brings it up to date.
        Assert.Equal(locked, DatabaseLock.KindOf(here.DatabaseFile) == DatabaseFileKind.Encrypted);

        await Use(here, key, async s =>
        {
            var clip = Assert.Single((await Store(s).PageAsync(ClipOwners.Video, 0)).Clips);
            Assert.Equal((1L, false), (clip.Id, clip.Faster));
            Assert.Contains(Word, clip.Prompt);
            Assert.Equal(video, await Store(s).VideoAsync(1));
            Assert.Equal(frame, await Store(s).StartFrameAsync(1));
            Assert.True((await Store(s).AddAsync(Sample(2, faster: true))).Id == 2);
        });
        if (locked)
        {
            Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(here.DatabaseFile));
            Assert.False(HoldsClip(here.DatabaseFile));
        }
    }


    // ---- From M21's table to M22's (the ClipsParts migration rebuilds it again) ----

    private const string M21 = "20261117183135_ClipsFaster";

    /// <summary>The table as M21's build made it.</summary>
    private static readonly string[] M21Columns = [.. M20Columns[..16], "Faster", .. M20Columns[16..]];

    /// <summary>The table as M22's build made it, and as it stayed until M36.</summary>
    private static readonly string[] M22Columns = [.. M20Columns[..16], "Faster", "Parts", .. M20Columns[16..]];

    /// <summary>The table as it is now (M37: the model kind, a two-expert kind's high-noise file and steps, the LoRAs).</summary>
    private static readonly string[] NowColumns = [.. M20Columns[..16], "Faster", "Parts", "InPieces", "Kind", "HighNoise", "HighNoiseSteps", "Loras", "WithSound", .. M20Columns[16..22],
        "SoundBytes", "LeadBytes", "CreatedAt", .. LargeColumns];

    /// <summary>Last, in this order: lists read the still and nothing behind it.</summary>
    private static string[] LargeColumns => ["Still", "SoundEnd", "LeadSound", "LeadClip", "StartFrame", "Sound", "Video"];

    /// <summary>Writes a clip the way M21's build did: its 26 columns, and nothing about parts.</summary>
    private static long InsertM21(AppPaths paths, byte[]? key, Clip c) => (long)Run(paths, key,
        "INSERT INTO Clips (OwnerKind, OwnerId, Prompt, NegativePrompt, Width, Height, Frames, Fps, Seed, Steps, Sampler, Guidance, FlowShift, Decoder, " +
        "Compression, Faster, Model, Vae, TextEncoder, FastDecoder, VideoBytes, StartFrameBytes, CreatedAt, Still, StartFrame, Video) VALUES " +
        "($kind, $owner, $prompt, $negative, $width, $height, $frames, $fps, $seed, $steps, $sampler, $guidance, $shift, $decoder, " +
        "$compression, $faster, $model, $vae, $text, $fast, $videoBytes, $frameBytes, '2026-11-18 09:30:00', $still, $frame, $video); SELECT last_insert_rowid();",
        ("$kind", c.OwnerKind), ("$owner", c.OwnerId), ("$prompt", c.Prompt), ("$negative", c.NegativePrompt), ("$width", c.Width), ("$height", c.Height),
        ("$frames", c.Frames), ("$fps", c.Fps), ("$seed", c.Seed), ("$steps", c.Steps), ("$sampler", c.Sampler), ("$guidance", c.Guidance),
        ("$shift", c.FlowShift), ("$decoder", (int)c.Decoder), ("$compression", c.Compression), ("$faster", c.Faster ? 1 : 0), ("$model", c.Model), ("$vae", c.Vae),
        ("$text", c.TextEncoder), ("$fast", c.FastDecoder), ("$videoBytes", c.Video!.Length), ("$frameBytes", c.StartFrame?.Length ?? 0),
        ("$still", c.Still), ("$frame", c.StartFrame), ("$video", c.Video))!;

    [Fact]
    public async Task Clips_kept_in_m21s_build_come_through_the_rebuild_intact_and_hold_one_clip_each()
    {
        var paths = Install("a");
        await To(paths, null, M21);
        Run(paths, null,
            "INSERT INTO Conversations (Mode, Title, SystemPrompt, PresetId, AuthorsNote, AuthorsNoteDepth, Summary, MemoryEnabled, RecallEnabled, TurnOrder, Pinned, CreatedAt, UpdatedAt) " +
            "VALUES ('general', 'Old chat', '', 'balanced', '', 4, '', 1, 1, 0, 0, '2026-11-18 09:00:00', '2026-11-18 09:00:00')");
        Run(paths, null, "INSERT INTO Messages (ConversationId, Role, Content, CreatedAt) VALUES (1, 1, 'An old reply', '2026-11-18 09:00:00')");
        // A clip from a first frame (megabytes, so its pages are spread through the file), one made with Faster at
        // Better from a sentence, one that belongs to a message, and one kept and removed again.
        var first = Sample(1, filler: 20_000);
        var better = VideoRequest.For("A lake at dawn.", VideoQuality.Better, PictureShape.Tall, faster: true);
        var second = Clip.Of(ClipOwners.Video, 0, VideoFiles.Wan22, better, new VideoResult(TestWebm.Make(832, 1216, 121, 5), 832, 1216, 121, 24, 55));
        var third = Sample(3, kind: ClipOwners.Message, owner: 1, faster: true);
        Assert.Equal([1L, 2L, 3L, 4L], new[] { first, second, third, Sample(4) }.Select(c => InsertM21(paths, null, c)));
        Run(paths, null, "DELETE FROM Clips WHERE Id = 4");
        Assert.Equal(M21Columns, Columns(paths));
        // What M21's build asked the engine for, for each: the request as that build made it from the row.
        var asked = new[] { first, second }.Select(c => SdApi.VideoBody(
            new VideoRequest(c.Prompt, c.Width, c.Height, c.Seed, c.Decoder, c.StartFrame, c.NegativePrompt, c.Frames, c.Fps, c.Steps, c.Sampler, c.Guidance, c.FlowShift, c.Compression) { Faster = c.Faster },
            c.Seed).ToJsonString()).ToList();

        await Use(paths, null, async s =>
        {
            // The table was rebuilt: the new column sits after Faster, before the large values, which are still last.
            var columns = Columns(paths);
            Assert.Equal(NowColumns, columns);
            Assert.Equal(["Faster", "Parts"], columns[16..18]);
            Assert.Equal(LargeColumns, columns[^7..]);

            var page = await Store(s).PageAsync(ClipOwners.Video, 0);
            Assert.Equal([2L, 1L], page.Clips.Select(c => c.Id));
            // Every clip there was holds one clip, and says five seconds.
            Assert.All(page.Clips, c => Assert.Equal((1, false, 121), (c.Parts, c.Joined, c.TotalFrames)));
            Assert.Equal(1L, Run(paths, null, "SELECT COUNT(DISTINCT Parts) FROM Clips"));
            var one = (await Store(s).GetAsync(1))!;
            Assert.Equal(first.Video, one.Video);
            Assert.Equal(first.Still, one.Still);
            Assert.Equal(first.StartFrame, one.StartFrame);
            Assert.Equal((first.Prompt, first.Seed, first.Video!.Length, first.StartFrame!.Length, new DateTime(2026, 11, 18, 9, 30, 0), false, 1),
                (one.Prompt, one.Seed, one.VideoBytes, one.StartFrameBytes, one.CreatedAt, one.Faster, one.Parts));
            var two = (await Store(s).GetAsync(2))!;
            Assert.Equal(second.Video, two.Video);
            Assert.Equal((VideoDecoder.Own, 832, 1216, 55L, true, 1), (two.Decoder, two.Width, two.Height, two.Seed, two.Faster, two.Parts));
            Assert.True((await Store(s).FactsAsync(3))!.Faster);
            Assert.StartsWith("960 × 640 · 5 s · Quick · seed ", VideoPanels.KeptMeta(one, DateTime.Now));

            // The request each gives is the one M21's build gave: the body sent is the same text, Faster and all.
            Assert.Equal(asked[0], SdApi.VideoBody(one.ToRequest(), one.Seed).ToJsonString());
            Assert.Equal(asked[1], SdApi.VideoBody(two.ToRequest(), two.Seed).ToJsonString());
            Assert.Contains("cache_mode", asked[1]);
            Assert.DoesNotContain("cache_", asked[0]);
            Assert.Empty(one.Problems());
            Assert.Empty(two.Problems());
            // Make one like this puts back what makes that request, and says nothing about joined clips.
            var like = VideoLike.Of(one).Like!;
            var again = VideoRequest.For(like.Sentence, like.Kept.Quality, like.Kept.Shape, like.Kept.Seed!.Value, like.Frame?.Bytes, like.Kept.Faster); // Keep pressed (M28)
            Assert.Equal(asked[0], SdApi.VideoBody(again, one.Seed).ToJsonString());
            Assert.Equal(1, like.Parts);
            Assert.Contains("Generate makes another clip like it", ScreenNames.Plain(VideoPanels.PutBack(like, true)));

            // The ids go on where the old table stopped: the removed clip's id is not given out again. A joined
            // clip is kept beside the old ones.
            var kept = await Store(s).AddAsync(Joined(9));
            Assert.Equal(5, kept.Id);
            Assert.Equal((2, 241), ((await Store(s).FactsAsync(5))!.Parts, (await Store(s).FactsAsync(5))!.TotalFrames));
            Assert.Equal([2, 1, 1], (await Store(s).PageAsync(ClipOwners.Video, 0)).Clips.Select(c => c.Parts));

            // Index and triggers are back: a deleted message still takes its clip along.
            Assert.Equal(4L, Run(paths, null,
                "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));
            Assert.Equal(0L, Run(paths, null, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE '%Clips_new%'"));
            Assert.NotNull(await Store(s).FactsAsync(3));
            await s.GetRequiredService<IChatStore>().DeleteAsync(1);
            Assert.Null(await Store(s).FactsAsync(3));
        });
    }

    [Fact]
    public async Task The_rebuild_from_m21_leaves_one_copy_of_a_clip_and_a_clip_removed_afterwards_is_gone()
    {
        var paths = Install("a");
        await To(paths, null, M21);
        // About 3 MB, as a real clip is.
        var id = InsertM21(paths, null, Sample(1, filler: 25_000, faster: true));
        Assert.Equal(1, Count(paths.Root, TestWebm.Marker));

        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();

        // The old table's pages were given back wiped: the video, the still, the first frame and the sentence are
        // each in the folder once, in the new table.
        Assert.Equal(NowColumns, Columns(paths));
        Assert.Equal(1, Count(paths.Root, TestWebm.Marker));
        Assert.Equal(1, Count(paths.Root, StillMarker));
        Assert.Equal(1, Count(paths.Root, FrameMarker));
        Assert.Equal(1, Count(paths.Root, Encoding.UTF8.GetBytes(Word)));

        await Store(services).DeleteAsync(id);
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        Assert.False(HoldsClip(paths.Root));
    }

    [Fact]
    public async Task Going_back_to_m21s_build_leaves_its_table_with_every_clip_and_working_triggers()
    {
        var paths = Install("a");
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        var chats = services.GetRequiredService<IChatStore>();
        var chat = await chats.CreateAsync(new Conversation { Title = "A chat" });
        var message = await chats.AddMessageAsync(new ChatMessage { ConversationId = chat.Id, Role = ChatRole.Assistant, Content = "A reply" });
        var plain = Sample(1, filler: 8000, faster: true);
        var video = plain.Video!;
        await Store(services).AddAsync(plain);
        var sample = Joined(2);
        var joinedVideo = sample.Video!;
        var joined = await Store(services).AddAsync(sample);
        await Store(services).AddAsync(Sample(3, kind: ClipOwners.Message, owner: message.Id));
        var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();

        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync(M21);

        // M21's own table, column for column, with every clip in it, Faster still said, the joined one's video whole.
        Assert.Equal(M21Columns, Columns(paths));
        Assert.Equal(3L, Run(paths, null, "SELECT COUNT(*) FROM Clips"));
        Assert.Equal(video, (byte[])Run(paths, null, "SELECT Video FROM Clips WHERE Id = 1")!);
        Assert.Equal(1L, Run(paths, null, "SELECT Faster FROM Clips WHERE Id = 1"));
        Assert.Equal(joinedVideo, (byte[])Run(paths, null, "SELECT Video FROM Clips WHERE Id = 2")!);
        Assert.Equal(4L, Run(paths, null,
            "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));
        // Its triggers work: a deleted chat takes its message's clip along.
        await chats.DeleteAsync(chat.Id);
        Assert.Equal(2L, Run(paths, null, "SELECT COUNT(*) FROM Clips"));

        // And forward again. A joined clip reads as one clip after the round trip (M21's table has no place for the
        // number), with its whole video; nothing else changed.
        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync();
        Assert.Equal(NowColumns, Columns(paths));
        Assert.Equal(video, await Store(services).VideoAsync(1));
        Assert.True((await Store(services).FactsAsync(1))!.Faster);
        Assert.Equal(1, (await Store(services).FactsAsync(joined.Id))!.Parts);
        Assert.Equal(joinedVideo, await Store(services).VideoAsync(joined.Id));
        Assert.Equal(4, (await Store(services).AddAsync(Joined(4, parts: 3))).Id);
    }

    [Fact]
    public async Task A_locked_database_from_m21_is_rebuilt_without_a_clip_touching_the_disk_in_the_clear()
    {
        var (paths, key) = LockedInstall("a", "pw");
        await To(paths, key, M21);
        var sample = Sample(1, filler: 8000, faster: true);
        var (video, still, frame) = (sample.Video!, sample.Still!, sample.StartFrame!);
        var id = InsertM21(paths, key, sample);
        Assert.False(HoldsClip(paths.Root));

        await Use(paths, key, async s =>
        {
            Assert.False(HoldsClip(paths.Root));
            var read = (await Store(s).GetAsync(id))!;
            Assert.Equal(video, read.Video);
            Assert.Equal(still, read.Still);
            Assert.Equal(frame, read.StartFrame);
            Assert.Equal((true, 1), (read.Faster, read.Parts));
            await Store(s).AddAsync(Joined(2));
            Assert.False(HoldsJoined(paths.Root));
        });

        Assert.False(HoldsClip(paths.Root));
        Assert.False(HoldsJoined(paths.Root));
        Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
        // Turning the lock off compares every table's rows, the rebuilt one among them.
        DatabaseLock.Decrypt(paths.DatabaseFile, key);
        await Use(paths, null, async s =>
        {
            Assert.Equal(video, await Store(s).VideoAsync(id));
            Assert.Equal([2, 1], (await Store(s).PageAsync(ClipOwners.Video, 0)).Clips.Select(c => c.Parts));
        });
        Assert.True(HoldsJoined(paths.Root));
    }

    // ---- From M36's table to M37's (the ClipsModelKind migration rebuilds it a third time) ----

    /// <summary>The last migration of the build before M37.</summary>
    private const string M36 = "20261130191545_Letterings";

    /// <summary>Writes a clip the way the builds from M22 to M36 did: their 27 columns, and nothing about a model kind or LoRAs.</summary>
    private static long InsertM22(AppPaths paths, byte[]? key, Clip c) => InsertM22On(paths, key, c, "", "");

    /// <summary>The same with more columns after Parts (a later build's), each with its value.</summary>
    private static long InsertM22On(AppPaths paths, byte[]? key, Clip c, string more, string values, params (string, object?)[] extra) => (long)Run(paths, key,
        "INSERT INTO Clips (OwnerKind, OwnerId, Prompt, NegativePrompt, Width, Height, Frames, Fps, Seed, Steps, Sampler, Guidance, FlowShift, Decoder, " +
        "Compression, Faster, Parts, " + more + "Model, Vae, TextEncoder, FastDecoder, VideoBytes, StartFrameBytes, CreatedAt, Still, StartFrame, Video) VALUES " +
        "($kind, $owner, $prompt, $negative, $width, $height, $frames, $fps, $seed, $steps, $sampler, $guidance, $shift, $decoder, " +
        "$compression, $faster, $parts, " + values + "$model, $vae, $text, $fast, $videoBytes, $frameBytes, '2026-12-01 09:30:00', $still, $frame, $video); SELECT last_insert_rowid();",
        [("$kind", c.OwnerKind), ("$owner", c.OwnerId), ("$prompt", c.Prompt), ("$negative", c.NegativePrompt), ("$width", c.Width), ("$height", c.Height),
        ("$frames", c.Frames), ("$fps", c.Fps), ("$seed", c.Seed), ("$steps", c.Steps), ("$sampler", c.Sampler), ("$guidance", c.Guidance),
        ("$shift", c.FlowShift), ("$decoder", (int)c.Decoder), ("$compression", c.Compression), ("$faster", c.Faster ? 1 : 0), ("$parts", c.Parts), ("$model", c.Model), ("$vae", c.Vae),
        ("$text", c.TextEncoder), ("$fast", c.FastDecoder), ("$videoBytes", c.Video!.Length), ("$frameBytes", c.StartFrame?.Length ?? 0),
        ("$still", c.Still), ("$frame", c.StartFrame), ("$video", c.Video), .. extra])!;

    /// <summary>A clip of the second video model (M37): from a first frame, with a LoRA pair and a file for both experts.</summary>
    private static Clip KindSample(int seed = 1, int filler = 400)
    {
        var kind = VideoKinds.I2vA14B;
        VideoLora[] loras = [new(@"motion\Kestrel_high_noise.safetensors", 0.8, VideoLoraRole.High), new("motion/Kestrel_low_noise.safetensors", 0.8, VideoLoraRole.Low), new("Saltmere drift.safetensors")];
        var request = kind.Request($"The fox looks up, {Word}", PictureShape.Wide, startFrame: KeptPictureTests.Webp(960, 640, seed: seed, marker: FrameMarker), loras: loras);
        var result = new VideoResult(TestWebm.Make(960, 640, 81, seed, filler), 960, 640, 81, 16, 4_000_000_000 + seed);
        return Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.For(kind.Kind), request, result, KeptPictureTests.Webp(384, 256, 2000, seed, StillMarker));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Clips_kept_before_m37_come_through_the_rebuild_as_5B_clips_and_the_new_models_clips_are_kept_beside_them(bool locked)
    {
        var (paths, key) = locked ? LockedInstall("a", "pw") : (Install("a"), (byte[]?)null);
        await To(paths, key, M36);
        Run(paths, key,
            "INSERT INTO Conversations (Mode, Title, SystemPrompt, PresetId, AuthorsNote, AuthorsNoteDepth, Summary, MemoryEnabled, RecallEnabled, TurnOrder, Pinned, CreatedAt, UpdatedAt) " +
            "VALUES ('general', 'Old chat', '', 'balanced', '', 4, '', 1, 1, 0, 0, '2026-12-01 09:00:00', '2026-12-01 09:00:00')");
        Run(paths, key, "INSERT INTO Messages (ConversationId, Role, Content, CreatedAt) VALUES (1, 1, 'An old reply', '2026-12-01 09:00:00')");
        // A Faster clip from a first frame (megabytes), a joined clip, one that belongs to a message, and one kept and removed.
        var first = Sample(1, filler: 20_000, faster: true);
        var joined = Joined(2);
        var third = Sample(3, kind: ClipOwners.Message, owner: 1);
        Assert.Equal([1L, 2L, 3L, 4L], new[] { first, joined, third, Sample(4) }.Select(c => InsertM22(paths, key, c)));
        Run(paths, key, "DELETE FROM Clips WHERE Id = 4");
        Assert.Equal(M22Columns, Columns(paths, key));
        // What the build before asked the engine for: the request as that build made it from the row.
        var asked = SdApi.VideoBody(
            new VideoRequest(first.Prompt, first.Width, first.Height, first.Seed, first.Decoder, first.StartFrame, first.NegativePrompt, first.Frames, first.Fps, first.Steps,
                first.Sampler, first.Guidance, first.FlowShift, first.Compression) { Faster = first.Faster }, first.Seed).ToJsonString();
        if (locked) Assert.False(HoldsClip(paths.Root));

        await Use(paths, key, async s =>
        {
            // The table was rebuilt: the four new columns sit after Parts, before the large values, which are still last.
            var columns = Columns(paths, key);
            Assert.Equal(NowColumns, columns);
            Assert.Equal(["Faster", "Parts", "InPieces", "Kind", "HighNoise", "HighNoiseSteps", "Loras"], columns[16..23]);
            Assert.Equal(LargeColumns, columns[^7..]);

            // Every clip there was is a 5B clip with nothing of the new model's, and is byte for byte what it was.
            Assert.Equal("Wan22Ti2v5B", Run(paths, key, "SELECT GROUP_CONCAT(DISTINCT Kind) FROM Clips"));
            Assert.Equal(3L, Run(paths, key, "SELECT COUNT(*) FROM Clips WHERE HighNoise IS NULL AND Loras IS NULL AND HighNoiseSteps = 0"));
            var page = await Store(s).PageAsync(ClipOwners.Video, 0);
            Assert.Equal([2L, 1L], page.Clips.Select(c => c.Id));
            Assert.All(page.Clips, c => Assert.Equal((VideoModelKind.Wan22Ti2v5B, (string?)null, 0, (string?)null), (c.Kind, c.HighNoise, c.HighNoiseSteps, c.Loras)));
            var one = (await Store(s).GetAsync(1))!;
            Assert.Equal(first.Video, one.Video);
            Assert.Equal(first.Still, one.Still);
            Assert.Equal(first.StartFrame, one.StartFrame);
            Assert.Equal((first.Prompt, first.Seed, new DateTime(2026, 12, 1, 9, 30, 0), true, 1, VideoModelKind.Wan22Ti2v5B), (one.Prompt, one.Seed, one.CreatedAt, one.Faster, one.Parts, one.Kind));
            Assert.Empty(one.Problems());
            Assert.Equal(VideoFiles.Wan22, one.Files);
            var two = (await Store(s).GetAsync(2))!;
            Assert.Equal(joined.Video, two.Video);
            Assert.Equal((2, 241), (two.Parts, two.TotalFrames));
            Assert.Empty(two.Problems());
            // The request each gives is the one the build before gave: the body sent is the same text.
            Assert.Equal(asked, SdApi.VideoBody(one.ToRequest(), one.Seed).ToJsonString());
            Assert.DoesNotContain("lora", asked);

            // The ids go on where the old table stopped, and a clip of the new model is kept beside the old ones.
            var sample = KindSample(9);
            var body = SdApi.VideoBody(sample.ToRequest(), sample.Seed).ToJsonString();
            var kept = await Store(s).AddAsync(sample);
            Assert.Equal(5, kept.Id);
            var read = (await Store(s).GetAsync(5))!;
            Assert.Equal((VideoModelKind.Wan22I2vA14B, VideoKinds.HighNoiseFile, 2, VideoKinds.LowNoiseFile, "", 81, 16),
                (read.Kind, read.HighNoise, read.HighNoiseSteps, read.Model, read.Vae, read.Frames, read.Fps));
            Assert.Equal("[{\"path\":\"motion/Kestrel_high_noise.safetensors\",\"strength\":0.8,\"role\":\"High\"},{\"path\":\"motion/Kestrel_low_noise.safetensors\",\"strength\":0.8,\"role\":\"Low\"},{\"path\":\"Saltmere drift.safetensors\",\"strength\":1,\"role\":\"Both\"}]", read.Loras);
            Assert.Equal(sample.Video, read.Video);
            Assert.Empty(read.Problems());
            // Make one like this: the same request again, LoRAs and all.
            Assert.Equal(body, SdApi.VideoBody(read.ToRequest(), read.Seed).ToJsonString());
            Assert.Contains("\"is_high_noise\":true", body);
            // A list knows the model and the LoRAs without reading the video.
            var listed = (await Store(s).PageAsync(ClipOwners.Video, 0)).Clips[0];
            Assert.Equal((5L, VideoModelKind.Wan22I2vA14B, VideoKinds.HighNoiseFile, 2, read.Loras), (listed.Id, listed.Kind, listed.HighNoise, listed.HighNoiseSteps, listed.Loras));
            Assert.Null(listed.Video);
            var facts = (await Store(s).FactsAsync(5))!;
            Assert.Equal((VideoModelKind.Wan22I2vA14B, 3), (facts.Kind, facts.LoraList!.Count));
            // Saved by name, as a kept picture's kind is.
            Assert.Equal("Wan22I2vA14B", Run(paths, key, "SELECT Kind FROM Clips WHERE Id = 5"));

            // A LoRA named by a full path never reaches the table.
            var bad = KindSample(10);
            bad.Loras = "[{\"path\":\"C:\\\\Users\\\\zqxowner\\\\x.safetensors\",\"strength\":1,\"role\":\"Both\"}]";
            await Assert.ThrowsAnyAsync<Exception>(() => Store(s).AddAsync(bad));
            Assert.Equal(4L, Run(paths, key, "SELECT COUNT(*) FROM Clips"));

            // Index and triggers are back: a deleted message still takes its clip along.
            Assert.Equal(4L, Run(paths, key,
                "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));
            Assert.Equal(0L, Run(paths, key, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE '%Clips_new%'"));
            Assert.NotNull(await Store(s).FactsAsync(3));
            await s.GetRequiredService<IChatStore>().DeleteAsync(1);
            Assert.Null(await Store(s).FactsAsync(3));
            if (locked) Assert.False(HoldsClip(paths.Root));
        });
        if (locked)
        {
            Assert.False(HoldsClip(paths.Root));
            Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
        }
    }

    [Fact]
    public async Task The_rebuild_from_m36_leaves_one_copy_of_a_clip_and_going_back_and_forward_keeps_every_clip()
    {
        var paths = Install("a");
        await To(paths, null, M36);
        // About 3 MB, as a real clip is.
        var old = Sample(1, filler: 25_000, faster: true);
        var video = old.Video!;
        InsertM22(paths, null, old);
        Assert.Equal(1, Count(paths.Root, TestWebm.Marker));

        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        // The old table's pages were given back wiped: the video, the still, the first frame and the sentence are
        // each in the folder once, in the new table.
        Assert.Equal(NowColumns, Columns(paths));
        Assert.Equal(1, Count(paths.Root, TestWebm.Marker));
        Assert.Equal(1, Count(paths.Root, StillMarker));
        Assert.Equal(1, Count(paths.Root, FrameMarker));

        var kind = await Store(services).AddAsync(KindSample(2));
        var kindVideo = (await Store(services).VideoAsync(kind.Id))!;
        var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync(M36);
        // The build before's own table, column for column, with both rows and their videos whole.
        Assert.Equal(M22Columns, Columns(paths));
        Assert.Equal(2L, Run(paths, null, "SELECT COUNT(*) FROM Clips"));
        Assert.Equal(video, (byte[])Run(paths, null, "SELECT Video FROM Clips WHERE Id = 1")!);
        Assert.Equal(kindVideo, (byte[])Run(paths, null, "SELECT Video FROM Clips WHERE Id = 2")!);
        Assert.Equal(4L, Run(paths, null,
            "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));

        // And forward again: the old clip is what it was, and ids go on.
        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync();
        Assert.Equal(NowColumns, Columns(paths));
        Assert.Equal(video, await Store(services).VideoAsync(1));
        var back = (await Store(services).FactsAsync(1))!;
        Assert.Equal((true, 1, VideoModelKind.Wan22Ti2v5B), (back.Faster, back.Parts, back.Kind));
        Assert.Equal(3, (await Store(services).AddAsync(KindSample(3))).Id);
    }

    // ---- From M38's table to M41's (the ClipsInPieces migration rebuilds it a fourth time) ----

    /// <summary>The last migration of the build before M41 (M37's; M38 had none).</summary>
    private const string M38 = "20261210180328_ClipsModelKind";

    private static readonly string[] M38Columns = [.. M20Columns[..16], "Faster", "Parts", "Kind", "HighNoise", "HighNoiseSteps", "Loras", .. M20Columns[16..]];

    /// <summary>Writes a clip the way the builds of M37 and M38 did: their 31 columns, and nothing about pieces.</summary>
    private static long InsertM38(AppPaths paths, byte[]? key, Clip c)
    {
        var id = InsertM22On(paths, key, c, "Kind, HighNoise, HighNoiseSteps, Loras, ", "$model_kind, $high, $highSteps, $loras, ",
            ("$model_kind", c.Kind.ToString()), ("$high", c.HighNoise), ("$highSteps", c.HighNoiseSteps), ("$loras", c.Loras));
        return id;
    }

    /// <summary>A video the 14B made in pieces: the row its try would be kept as.</summary>
    private static Clip PiecesSample(int seed = 1, int parts = 2, int filler = 400)
    {
        var kind = VideoKinds.I2vA14B;
        var request = kind.Request($"The fox looks up, {Word}", PictureShape.Wide, startFrame: KeptPictureTests.Webp(960, 640, seed: seed, marker: FrameMarker)) with { Frames = 49 };
        var file = TestWebm.Make(960, 640, 49, seed, filler);
        for (var part = 1; part < parts; part++)
        {
            file = WebmJoin.Join(file, TestWebm.Make(960, 640, 49, seed + part, filler), out var problem);
            Assert.True(file is not null, problem);
        }
        return Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.For(kind.Kind), request,
            new VideoResult(file!, 960, 640, VideoClips.FramesOf(49, parts), 16, 3_000_000_000 + seed), KeptPictureTests.Webp(384, 256, 2000, seed, StillMarker), parts, inPieces: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Clips_kept_before_m41_come_through_the_rebuild_as_they_were_and_a_video_in_pieces_is_kept_beside_them(bool locked)
    {
        var (paths, key) = locked ? LockedInstall("a", "pw") : (Install("a"), (byte[]?)null);
        await To(paths, key, M38);
        Run(paths, key,
            "INSERT INTO Conversations (Mode, Title, SystemPrompt, PresetId, AuthorsNote, AuthorsNoteDepth, Summary, MemoryEnabled, RecallEnabled, TurnOrder, Pinned, CreatedAt, UpdatedAt) " +
            "VALUES ('general', 'Old chat', '', 'balanced', '', 4, '', 1, 1, 0, 0, '2026-12-12 09:00:00', '2026-12-12 09:00:00')");
        Run(paths, key, "INSERT INTO Messages (ConversationId, Role, Content, CreatedAt) VALUES (1, 1, 'An old reply', '2026-12-12 09:00:00')");
        // A Faster clip (megabytes), one joined by hand, a 14B clip with LoRAs, one of a message's, one kept and removed.
        var (first, joined, kind) = (Sample(1, filler: 20_000, faster: true), Joined(2), KindSample(3));
        Clip[] old = [first, joined, kind, Sample(4, kind: ClipOwners.Message, owner: 1), Sample(5)];
        Assert.Equal([1L, 2L, 3L, 4L, 5L], old.Select(c => InsertM38(paths, key, c)));
        Run(paths, key, "DELETE FROM Clips WHERE Id = 5");
        Assert.Equal(M38Columns, Columns(paths, key));
        if (locked) Assert.False(HoldsClip(paths.Root));

        await Use(paths, key, async s =>
        {
            Assert.Equal(NowColumns, Columns(paths, key));
            Assert.Equal(LargeColumns, Columns(paths, key)[^7..]);
            // No clip there was is one made in pieces; each is byte for byte what it was and asks for the same again.
            Assert.Equal(0L, Run(paths, key, "SELECT COUNT(*) FROM Clips WHERE InPieces <> 0"));
            foreach (var (was, id) in new[] { (first, 1L), (joined, 2L), (kind, 3L) })
            {
                var now = (await Store(s).GetAsync(id))!;
                Assert.Equal(was.Video, now.Video);
                Assert.Equal(was.Still, now.Still);
                Assert.Equal(was.StartFrame, now.StartFrame);
                Assert.Equal((was.Prompt, was.Seed, was.Frames, was.Parts, was.Faster, was.Kind, was.HighNoise, was.Loras, false),
                    (now.Prompt, now.Seed, now.Frames, now.Parts, now.Faster, now.Kind, now.HighNoise, now.Loras, now.InPieces));
                Assert.Empty(now.Problems());
                Assert.Equal(SdApi.VideoBody(was.ToRequest(), was.Seed).ToJsonString(), SdApi.VideoBody(now.ToRequest(), now.Seed).ToJsonString());
            }
            Assert.True((await Store(s).FactsAsync(2))!.Joined);

            // The ids go on, and a video made in pieces is kept as one, its first piece's seed and first frame in its row.
            var sample = PiecesSample(9);
            var kept = await Store(s).AddAsync(sample);
            Assert.Equal(6, kept.Id);
            var read = (await Store(s).GetAsync(6))!;
            Assert.Equal((true, 2, 49, 97, 3_000_000_009L, false), (read.InPieces, read.Parts, read.Frames, read.TotalFrames, read.Seed, read.Joined));
            Assert.Equal(sample.Video, read.Video);
            Assert.Equal(sample.StartFrame, read.StartFrame);
            Assert.Empty(read.Problems());
            // A list knows it without the video: it is read column by column, so a new one is easily forgotten there.
            Assert.True((await Store(s).PageAsync(ClipOwners.Video, 0)).Clips[0].InPieces);
            Assert.True((await Store(s).FactsAsync(6))!.InPieces);
            // One part is not "in pieces".
            var wrong = Sample(11);
            wrong.InPieces = true;
            Assert.Contains("at least two", (await Assert.ThrowsAsync<InvalidOperationException>(() => Store(s).AddAsync(wrong))).Message);

            Assert.Equal(4L, Run(paths, key,
                "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));
            Assert.Equal(0L, Run(paths, key, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE '%Clips_new%'"));
            await s.GetRequiredService<IChatStore>().DeleteAsync(1);
            Assert.Null(await Store(s).FactsAsync(4));
            if (locked) Assert.False(HoldsClip(paths.Root));
        });
        if (!locked) return;
        Assert.False(HoldsClip(paths.Root));
        Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
    }

    [Fact]
    public async Task The_rebuild_from_m38_leaves_one_copy_of_a_clip_and_going_back_and_forward_keeps_every_clip()
    {
        var paths = Install("a");
        await To(paths, null, M38);
        var old = Sample(1, filler: 25_000, faster: true);
        InsertM38(paths, null, old);

        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        Assert.Equal(1, Count(paths.Root, TestWebm.Marker));
        Assert.Equal(1, Count(paths.Root, StillMarker));
        Assert.Equal(1, Count(paths.Root, FrameMarker));

        var made = await Store(services).AddAsync(PiecesSample(2));
        var video = (await Store(services).VideoAsync(made.Id))!;
        var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync(M38);
        // The build before's own table, column for column, with both rows and their videos whole.
        Assert.Equal(M38Columns, Columns(paths));
        Assert.Equal(old.Video, (byte[])Run(paths, null, "SELECT Video FROM Clips WHERE Id = 1")!);
        Assert.Equal(video, (byte[])Run(paths, null, "SELECT Video FROM Clips WHERE Id = 2")!);
        Assert.Equal(4L, Run(paths, null,
            "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));

        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync();
        Assert.Equal(NowColumns, Columns(paths));
        Assert.Equal(old.Video, await Store(services).VideoAsync(1));
        // M38's table has no place for it: the video plays, and reads as one joined by hand.
        Assert.Equal((2, false), ((await Store(services).FactsAsync(2))!.Parts, (await Store(services).FactsAsync(2))!.InPieces));
        Assert.Equal(3, (await Store(services).AddAsync(PiecesSample(3, parts: 3))).Id);
    }

    // ---- From M41's table to M40's (the ClipsSound migration rebuilds it a fifth time; M40 came after M41) ----

    /// <summary>The last migration of the build before M40 step 2.</summary>
    private const string M41 = "20261212163611_ClipsInPieces";

    private static readonly string[] M41Columns =
        [.. M20Columns[..16], "Faster", "Parts", "InPieces", "Kind", "HighNoise", "HighNoiseSteps", "Loras", .. M20Columns[16..]];

    /// <summary>Writes a clip the way the builds of M41 and M39 did: their 33 columns, and nothing about sound.</summary>
    private static long InsertM41(AppPaths paths, byte[]? key, Clip c) =>
        InsertM22On(paths, key, c, "InPieces, Kind, HighNoise, HighNoiseSteps, Loras, ", "$in_pieces, $model_kind, $high, $highSteps, $loras, ",
            ("$in_pieces", c.InPieces ? 1 : 0), ("$model_kind", c.Kind.ToString()), ("$high", c.HighNoise), ("$highSteps", c.HighNoiseSteps), ("$loras", c.Loras));

    /// <summary>A kept LTX-2.3 clip with sound that went on from another's last second: every new column has something in it.</summary>
    private static Clip SoundSample(int seed = 1, int filler = 400)
    {
        var request = VideoKinds.Ltx23.Request($"The lake is still, {Word}", PictureShape.Wide, checkpoint: "Example lake.safetensors") with
        {
            Sound = true, Lead = TestSound.Lead(seed + 50, filler),
        };
        var result = new VideoResult(TestWebm.Make(960, 640, 121, seed, filler), 960, 640, 121, 24, 4_000_000_000 + seed, TestSound.Wav(121, seed, leadIn: true), TestSound.End(seed));
        return Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.For(request), request, result, KeptPictureTests.Webp(384, 256, 2000, seed, StillMarker));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Clips_kept_before_sound_come_through_the_rebuild_silent_and_a_clip_with_sound_is_kept_beside_them(bool locked)
    {
        var (paths, key) = locked ? LockedInstall("a", "pw") : (Install("a"), (byte[]?)null);
        await To(paths, key, M41);
        Run(paths, key,
            "INSERT INTO Conversations (Mode, Title, SystemPrompt, PresetId, AuthorsNote, AuthorsNoteDepth, Summary, MemoryEnabled, RecallEnabled, TurnOrder, Pinned, CreatedAt, UpdatedAt) " +
            "VALUES ('general', 'Old chat', '', 'balanced', '', 4, '', 1, 1, 0, 0, '2026-12-16 09:00:00', '2026-12-16 09:00:00')");
        Run(paths, key, "INSERT INTO Messages (ConversationId, Role, Content, CreatedAt) VALUES (1, 1, 'An old reply', '2026-12-16 09:00:00')");
        Clip[] old = [Sample(1, filler: 20_000, faster: true), Joined(2), PiecesSample(3), KindSample(4), Sample(5, kind: ClipOwners.Message, owner: 1), Sample(6)];
        Assert.Equal([1L, 2L, 3L, 4L, 5L, 6L], old.Select(c => InsertM41(paths, key, c)));
        Run(paths, key, "DELETE FROM Clips WHERE Id = 6");
        Assert.Equal(M41Columns, Columns(paths, key));

        await Use(paths, key, async s =>
        {
            Assert.Equal(NowColumns, Columns(paths, key));
            // Every clip there was is silent, byte for byte what it was, and asks for the same again.
            Assert.Equal(5L, Run(paths, key, "SELECT COUNT(*) FROM Clips WHERE WithSound = 0 AND SoundBytes = 0 AND LeadBytes = 0 AND Sound IS NULL AND SoundEnd IS NULL AND LeadSound IS NULL AND LeadClip IS NULL"));
            for (var i = 0; i < 4; i++)
            {
                var (was, now) = (old[i], (await Store(s).GetAsync(i + 1))!);
                Assert.Equal(was.Video, now.Video);
                Assert.Equal(was.Still, now.Still);
                Assert.Equal(was.StartFrame, now.StartFrame);
                Assert.Equal((was.Prompt, was.Seed, was.Frames, was.Parts, was.InPieces, was.Faster, was.Kind, was.HighNoise, was.Loras),
                    (now.Prompt, now.Seed, now.Frames, now.Parts, now.InPieces, now.Faster, now.Kind, now.HighNoise, now.Loras));
                Assert.False(now.HasSound || now.HasLead || now.WithSound || now.ToRequest().Sound);
                Assert.Empty(now.Problems());
                Assert.Equal(SdApi.VideoBody(was.ToRequest(), was.Seed).ToJsonString(), SdApi.VideoBody(now.ToRequest(), now.Seed).ToJsonString());
            }

            // The ids go on, and a clip with sound is kept with everything that makes it again and goes on from it.
            var sample = SoundSample(9);
            var (sound, end, lead) = (sample.Sound!, sample.SoundEnd!, new VideoLead(sample.LeadClip!, sample.LeadSound!));
            Assert.Equal(7, (await Store(s).AddAsync(sample)).Id);
            var read = (await Store(s).GetAsync(7))!;
            Assert.Equal(sound, read.Sound);
            Assert.Equal(end, read.SoundEnd);
            Assert.Equal(lead.Webm, read.LeadClip);
            Assert.Equal(lead.Sound, read.LeadSound);
            Assert.Equal((true, true, true, sound.Length, lead.Webm.Length), (read.WithSound, read.HasSound, read.HasLead, read.SoundBytes, read.LeadBytes));
            Assert.Empty(read.Problems());
            var again = read.ToRequest();
            Assert.True(again.Sound);
            Assert.Equal(lead.Webm, again.Lead!.Webm);
            Assert.Equal(lead.Sound, again.Lead.Sound);
            // The second in front is not kept: the sound is the clip's, from its first frame.
            Assert.Null(new ClipSound(read.Sound!).Problem(121, 24));
            // A list knows it has sound and reads none of it.
            foreach (var listed in new[] { (await Store(s).PageAsync(ClipOwners.Video, 0)).Clips[0], (await Store(s).FactsAsync(7))! })
            {
                Assert.Equal((7L, true, true, true, sound.Length, lead.Webm.Length), (listed.Id, listed.WithSound, listed.HasSound, listed.HasLead, listed.SoundBytes, listed.LeadBytes));
                Assert.True(listed is { Sound: null, SoundEnd: null, LeadSound: null, LeadClip: null, StartFrame: null, Video: null });
                Assert.NotNull(listed.Still);
            }

            Assert.Equal(4L, Run(paths, key,
                "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('IX_Clips_OwnerKind_OwnerId', 'Clips_message_ad', 'Clips_character_ad', 'Clips_persona_ad')"));
            Assert.Equal(0L, Run(paths, key, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE '%Clips_new%'"));
            await s.GetRequiredService<IChatStore>().DeleteAsync(1);
            Assert.Null(await Store(s).FactsAsync(5));
        });
        if (!locked) return;
        Assert.False(HoldsClip(paths.Root));
        Assert.Equal(0, Count(paths.Root, TestSound.Marker));
        Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
    }

    [Fact]
    public async Task A_removed_clips_sound_is_gone_and_going_back_to_m41s_table_keeps_every_clip()
    {
        var paths = Install("a");
        await To(paths, null, M41);
        var old = Sample(1, filler: 25_000);
        InsertM41(paths, null, old);
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        Assert.Equal(1, Count(paths.Root, TestWebm.Marker));

        // Kept, then removed: nothing of its sound, its sound data or the second it went on from stays in the folder.
        var kept = await Store(services).AddAsync(SoundSample(2));
        Assert.True(Count(paths.Root, TestSound.Marker) >= 3);
        await Store(services).DeleteAsync(kept.Id);
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        Assert.Equal(0, Count(paths.Root, TestSound.Marker));

        var made = await Store(services).AddAsync(SoundSample(3));
        var video = (await Store(services).VideoAsync(made.Id))!;
        var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync(M41);
        Assert.Equal(M41Columns, Columns(paths));
        Assert.Equal(old.Video, (byte[])Run(paths, null, "SELECT Video FROM Clips WHERE Id = 1")!);
        Assert.Equal(video, (byte[])Run(paths, null, $"SELECT Video FROM Clips WHERE Id = {made.Id}")!);

        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync();
        Assert.Equal(NowColumns, Columns(paths));
        // M41's table has no place for the sound: the clip plays silently, and asks for a silent one.
        var back = (await Store(services).GetAsync(made.Id))!;
        Assert.Equal((false, false, false), (back.HasSound, back.HasLead, back.ToRequest().Sound));
        Assert.Empty(back.Problems());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_clip_with_sound_comes_back_from_a_backup(bool locked)
    {
        var (source, sourceKey) = locked ? LockedInstall("source", "backup password") : (Install("source"), null);
        var sample = SoundSample(4);
        var (sound, end, lead) = (sample.Sound!, sample.SoundEnd!, sample.LeadClip!);
        var zip = Path.Combine(_root, "sound-backup.zip");
        await Use(source, sourceKey, async s => await Store(s).AddAsync(sample));
        await DatabaseBackup.CreateAsync(source, zip, "1.0.0", key: sourceKey);
        if (locked) Assert.Equal(0, Count(source.Root, TestSound.Marker));

        var here = Install("here");
        await Use(here, null, _ => Task.CompletedTask);
        await DatabaseBackup.StageAsync(here, zip, backupPassword: locked ? "backup password" : null);
        Assert.NotNull(DatabaseBackup.ApplyPending(here));
        byte[]? key = null;
        if (locked)
        {
            Assert.Equal(DataLockState.Locked, DataLock.Look(here, out var file));
            key = file!.OpenWithPassword("backup password")!;
            DataLock.Settle(here, file, key);
        }
        DatabaseBackup.FinishRestore(here, key);
        await Use(here, key, async s =>
        {
            var read = (await Store(s).GetAsync(1))!;
            Assert.Equal(sound, read.Sound);
            Assert.Equal(end, read.SoundEnd);
            Assert.Equal(lead, read.LeadClip);
            Assert.Empty(read.Problems());
        });
    }

    [Fact]
    public async Task A_clip_whose_sound_is_not_its_own_is_not_kept()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            async Task Refused(Action<Clip> change, string why)
            {
                var clip = SoundSample(5);
                change(clip);
                Assert.Contains(why, (await Assert.ThrowsAsync<InvalidOperationException>(() => Store(s).AddAsync(clip))).Message);
            }
            await Refused(c => c.Sound = null, "sound is missing");
            await Refused(c => c.Sound = TestSound.Wav(97, 5).Wav, "isn’t as long");
            await Refused(c => c.Sound![20] = 3, "isn’t the plain WAV");
            await Refused(c => c.Sound = [.. c.Sound!, .. "LIST"u8], "isn’t the plain WAV");
            await Refused(c => c.SoundEnd = c.SoundEnd![..^4], "can’t be read");
            await Refused(c => c.LeadSound = null, "can’t be read");
            await Refused(c => c.Kind = VideoModelKind.Wan22Ti2v5B, "without sound");
            Assert.Equal(0, (await Store(s).PageAsync(ClipOwners.Video, 0)).Total);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_backup_made_by_m21s_build_is_restored_and_its_clips_come_back(bool locked)
    {
        var (source, sourceKey) = locked ? LockedInstall("source", "backup password") : (Install("source"), null);
        await To(source, sourceKey, M21);
        var sample = Sample(1, filler: 6000, faster: true);
        var (video, frame) = (sample.Video!, sample.StartFrame!);
        InsertM21(source, sourceKey, sample);
        var zip = Path.Combine(_root, "m21-backup.zip");
        await DatabaseBackup.CreateAsync(source, zip, "1.0.0", key: sourceKey);

        // Restored into today's DOG.ai, which has a joined clip of its own; the restore replaces it.
        var here = Install("here");
        await Use(here, null, async s => await Store(s).AddAsync(Joined(7).Also(c => c.Prompt = "Mine")));
        await DatabaseBackup.StageAsync(here, zip, backupPassword: locked ? "backup password" : null);
        Assert.NotNull(DatabaseBackup.ApplyPending(here));
        byte[]? key = null;
        if (locked)
        {
            Assert.Equal(DataLockState.Locked, DataLock.Look(here, out var file));
            key = file!.OpenWithPassword("backup password")!;
            DataLock.Settle(here, file, key);
        }
        DatabaseBackup.FinishRestore(here, key);
        // As the backup left it: M21's table, until DOG.ai starts and brings it up to date.
        Assert.Equal(locked, DatabaseLock.KindOf(here.DatabaseFile) == DatabaseFileKind.Encrypted);

        await Use(here, key, async s =>
        {
            var clip = Assert.Single((await Store(s).PageAsync(ClipOwners.Video, 0)).Clips);
            Assert.Equal((1L, true, 1), (clip.Id, clip.Faster, clip.Parts));
            Assert.Contains(Word, clip.Prompt);
            Assert.Equal(video, await Store(s).VideoAsync(1));
            Assert.Equal(frame, await Store(s).StartFrameAsync(1));
            Assert.Equal((2L, 3), ((await Store(s).AddAsync(Joined(2, parts: 3))).Id, (await Store(s).FactsAsync(2))!.Parts));
        });
        if (locked)
        {
            Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(here.DatabaseFile));
            Assert.False(HoldsClip(here.DatabaseFile));
            Assert.False(HoldsJoined(here.DatabaseFile));
        }
    }

    // ---- Joined clips in the store (M22) ----

    [Fact]
    public async Task A_joined_clip_is_kept_with_how_many_clips_it_holds_and_comes_back_byte_for_byte()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            var sample = Joined(1);
            var (video, frame) = (sample.Video!, sample.StartFrame!);
            Assert.Equal(241, WebmInfo.Read(video)!.Value.Frames);

            var kept = await Store(s).AddAsync(sample);
            var single = await Store(s).AddAsync(Sample(2));
            var three = await Store(s).AddAsync(Joined(3, parts: 3));

            var read = (await Store(s).GetAsync(kept.Id))!;
            Assert.Equal(video, read.Video);
            Assert.Equal(frame, read.StartFrame);
            Assert.Equal((2, true, 121, 241, video.Length), (read.Parts, read.Joined, read.Frames, read.TotalFrames, read.VideoBytes));
            Assert.Empty(read.Problems());
            // What makes it again is its last part: a request of 121 frames with that part's first frame.
            Assert.Equal(121, read.ToRequest().Frames);
            Assert.Equal(frame, read.ToRequest().StartFrame);
            Assert.Empty(read.ToRequest().Problems());
            // Lists and facts say it without reading any video.
            var page = await Store(s).PageAsync(ClipOwners.Video, 0);
            Assert.Equal([3, 1, 2], page.Clips.Select(c => c.Parts));
            Assert.Equal(["15 s", "5 s", "10 s"], page.Clips.Select(c => VideoPanels.Length(c.Seconds)));
            Assert.All(page.Clips, c => Assert.Null(c.Video));
            Assert.Equal((3, 361), ((await Store(s).FactsAsync(three.Id))!.Parts, (await Store(s).FactsAsync(three.Id))!.TotalFrames));
            Assert.Equal(1, (await Store(s).FactsAsync(single.Id))!.Parts);

            // The number of parts must be the video's: nothing else is kept.
            async Task<string> Refused(Clip clip) => (await Assert.ThrowsAsync<InvalidOperationException>(() => Store(s).AddAsync(clip))).Message;
            Assert.Contains("241 frames, not the 121 asked for", await Refused(Joined(5).Also(c => c.Parts = 1)));
            Assert.Contains("241 frames, not the 361 that 3 joined clips", await Refused(Joined(5).Also(c => c.Parts = 3)));
            Assert.Contains("121 frames, not the 241 that 2 joined clips", await Refused(Sample(5).Also(c => c.Parts = 2)));
            Assert.Contains("A video holds between 1 and 3 clips.", await Refused(Joined(5).Also(c => c.Parts = 4)));
            Assert.Contains("A video holds between 1 and 3 clips.", await Refused(Sample(5).Also(c => c.Parts = 0)));
            // A joined video whose cue list was changed is not one DOG.ai wrote.
            Assert.Contains("isn’t written as DOG.ai writes one", await Refused(Joined(5).Also(c => c.Video![^1]++)));
            Assert.Equal(3, (await Store(s).PageAsync(ClipOwners.Video, 0)).Total);
        });
    }

    [Fact]
    public async Task A_removed_joined_clip_is_gone_from_the_data_folder_every_part_of_it()
    {
        var paths = Install("a");
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        // About 6 MB: two clips' frames.
        var removed = await Store(services).AddAsync(Joined(1, filler: 25_000));
        var staying = await Store(services).AddAsync(Sample(2, withFrame: false).Also(c => c.Still = null).Also(c => c.Prompt = "A lake at dawn."));
        Assert.True(HoldsJoined(paths.Root));
        Assert.True(Holds(paths.Root, JoinedFirst) && Holds(paths.Root, JoinedSecond));

        await Store(services).DeleteAsync(removed.Id);
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();

        Assert.False(Holds(paths.Root, JoinedFirst) || Holds(paths.Root, JoinedSecond));
        Assert.False(Holds(paths.Root, FrameMarker) || Holds(paths.Root, StillMarker) || Holds(paths.Root, Encoding.UTF8.GetBytes(Word)));
        Assert.NotNull(await Store(services).VideoAsync(staying.Id));
    }

    [Fact]
    public async Task A_moved_portable_folder_needs_nothing_done_for_clips()
    {
        var paths = Install("a");
        var sample = Sample(faster: true);
        var video = sample.Video!;
        var joined = Joined(2);
        var joinedVideo = joined.Video!;
        long id = 0;
        await Use(paths, null, async s =>
        {
            id = (await Store(s).AddAsync(sample)).Id;
            await Store(s).AddAsync(joined);
            await s.GetRequiredService<DogAI.Core.Settings.ISettingsStore>().SaveAsync(new DogAI.Core.Settings.AppSettings { ModelsDirectory = @"E:\old place\models" });
        });

        // Only the settings row is rewritten: a clip names its model's files without any folder.
        Assert.Equal(1, PortableMove.Rebase(paths.DatabaseFile, @"E:\old place", @"F:\new place"));

        await Use(paths, null, async s =>
        {
            var read = (await Store(s).GetAsync(id))!;
            Assert.Equal(video, read.Video);
            Assert.Equal(VideoFiles.Wan22, read.Files);
            Assert.True(read.Faster);
            // A joined clip too: its number of clips and its video, as they were.
            var two = (await Store(s).GetAsync(id + 1))!;
            Assert.Equal((2, VideoFiles.Wan22), (two.Parts, two.Files));
            Assert.Equal(joinedVideo, two.Video);
            Assert.Equal(@"F:\new place\models\video", (await s.GetRequiredService<DogAI.Core.Settings.ISettingsStore>().LoadAsync()).VideoFolder());
        });
        // The text columns: the owner's kind, the two prompts, the sampler, the model's kind, its file names, the
        // LoRAs (paths inside the LoRA folder) and the date. The store refuses a file name that is a full path, so
        // there is nowhere a path could be.
        Assert.Equal(["OwnerKind", "Prompt", "NegativePrompt", "Sampler", "Kind", "HighNoise", "Loras", "Model", "Vae", "TextEncoder", "FastDecoder", "CreatedAt"], Columns(paths, "WHERE type = 'TEXT'"));
    }

    [Fact]
    public async Task A_database_from_before_m20_is_upgraded_with_everything_intact_and_can_keep_clips()
    {
        var paths = Install("a");
        await using (var services = Open(paths, null))
        {
            var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            await db.GetService<IMigrator>().MigrateAsync("20261116103646_TunedWithProjector");
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO Conversations (Mode, Title, SystemPrompt, PresetId, AuthorsNote, AuthorsNoteDepth, Summary, MemoryEnabled, RecallEnabled, TurnOrder, Pinned, CreatedAt, UpdatedAt) " +
                "VALUES ('general', 'Old chat', '', 'balanced', '', 4, '', 1, 1, 0, 0, '2026-11-16 10:00:00', '2026-11-16 10:00:00')");
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO Messages (ConversationId, Role, Content, CreatedAt) VALUES (1, 0, 'An old question', '2026-11-16 10:00:00')");
        }
        SqliteConnection.ClearAllPools();
        // The build before M20 kept pictures; one is in the old database.
        var old = KeptPictureTests.Webp(832, 1216);
        long picture = 0;
        // As that build wrote it (the Pictures table as it was from M16 to M32; M33 rebuilt it).
        picture = (long)Run(paths, null,
            "INSERT INTO Pictures (OwnerKind, OwnerId, ImageWidth, ImageHeight, ImageBytes, Checkpoint, Vae, Prediction, Prompt, NegativePrompt, " +
            "Width, Height, Seed, Steps, Sampler, Scheduler, Guidance, ClipSkip, Loras, Hires, CreatedAt, Preview, Image) VALUES " +
            "('images', 0, 832, 1216, $bytes, 'nova.safetensors', NULL, 0, '1girl', '', 832, 1216, 5, 28, 'euler', NULL, 5.5, NULL, '[]', NULL, " +
            "'2026-11-16 10:00:00', NULL, $image); SELECT last_insert_rowid();", ("$bytes", old.Length), ("$image", old))!;
        SqliteConnection.ClearAllPools();

        await Use(paths, null, async s =>
        {
            var chats = s.GetRequiredService<IChatStore>();
            var chat = Assert.Single(await chats.ListAsync("general"));
            Assert.Equal("An old question", Assert.Single(await chats.GetMessagesAsync(chat.Id)).Content);
            Assert.Equal(old, await s.GetRequiredService<IPictureStore>().ImageAsync(picture));
            Assert.Equal(0, (await Store(s).PageAsync(ClipOwners.Video, 0)).Total);

            var kept = await Store(s).AddAsync(Sample());
            Assert.Equal(1, (await Store(s).PageAsync(ClipOwners.Video, 0)).Total);
            Assert.NotNull(await Store(s).VideoAsync(kept.Id));
        });
    }

    [Fact]
    public async Task Going_back_a_version_takes_the_table_and_its_triggers_away_cleanly()
    {
        var paths = Install("a");
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        var chats = services.GetRequiredService<IChatStore>();
        var chat = await chats.CreateAsync(new Conversation { Title = "A chat" });
        await chats.AddMessageAsync(new ChatMessage { ConversationId = chat.Id, Role = ChatRole.User, Content = "Hello" });
        await Store(services).AddAsync(Sample());
        var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();

        await using (var db = await factory.CreateDbContextAsync())
            await db.GetService<IMigrator>().MigrateAsync("20261116103646_TunedWithProjector");

        // A trigger left behind would name a table that is gone, and every delete of a message would fail.
        await chats.DeleteAsync(chat.Id);
        Assert.Null(await chats.GetAsync(chat.Id));
        await using (var db = await factory.CreateDbContextAsync())
        {
            await db.GetService<IMigrator>().MigrateAsync();
            Assert.Equal(0, await db.Clips.CountAsync());
        }
        await Store(services).AddAsync(Sample());
    }

    // ---- Removed is gone ----

    [Fact]
    public async Task A_removed_clip_is_gone_from_the_data_folder_and_no_other()
    {
        var paths = Install("a");
        var staying = Encoding.ASCII.GetBytes("\u0001STAYING-CLIP-BYTES-BETTONG\u0002");
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        // A clip the size of a real one (about 3 MB), so its pages are spread through the file.
        var removed = await Store(services).AddAsync(Sample(1, filler: 25_000));
        var kept = await Store(services).AddAsync(Sample(2, withFrame: false, marker: staying).Also(c => c.Still = null).Also(c => c.Prompt = "A lake at dawn."));
        // The search itself works: while the clip exists every piece of it can be found in the folder.
        Assert.True(Holds(paths.Root, TestWebm.Marker));
        Assert.True(Holds(paths.Root, StillMarker));
        Assert.True(Holds(paths.Root, FrameMarker));
        Assert.True(Holds(paths.Root, Encoding.UTF8.GetBytes(Word)));

        await Store(services).DeleteAsync(removed.Id);
        await Store(services).DeleteAsync(removed.Id);
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();

        Assert.False(HoldsClip(paths.Root));
        Assert.Null(await Store(services).GetAsync(removed.Id));
        Assert.True(Holds(paths.Root, staying));
        Assert.Equal(TestWebm.Make(960, 640, 121, 2, 400, staying), await Store(services).VideoAsync(kept.Id));

        // All of an owner's clips at once.
        await Store(services).AddAsync(Sample(3));
        await Store(services).AddAsync(Sample(4));
        Assert.Equal(3, await Store(services).DeleteForAsync(ClipOwners.Video, ClipOwners.VideoOwner));
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        Assert.False(HoldsClip(paths.Root));
        Assert.False(Holds(paths.Root, staying));
    }

    [Fact]
    public async Task A_clip_goes_with_the_message_character_or_persona_it_belongs_to_whichever_code_deleted_it()
    {
        var paths = Install("a");
        await using var services = Open(paths, null);
        await services.MigrateDogDatabaseAsync();
        var chats = services.GetRequiredService<IChatStore>();
        var characters = services.GetRequiredService<ICharacterStore>();
        var chat = await chats.CreateAsync(new Conversation { Title = "A chat" });
        var message = await chats.AddMessageAsync(new ChatMessage { ConversationId = chat.Id, Role = ChatRole.Assistant, Content = "A reply" });
        var other = await chats.AddMessageAsync(new ChatMessage { ConversationId = chat.Id, Role = ChatRole.Assistant, Content = "Another" });
        var character = await characters.SaveAsync(new Character { Name = "Garm" });
        var persona = await characters.SavePersonaAsync(new Persona { Name = "Tomas" });
        var ofMessage = await Store(services).AddAsync(Sample(1, kind: ClipOwners.Message, owner: message.Id));
        var ofOther = await Store(services).AddAsync(Sample(2, kind: ClipOwners.Message, owner: other.Id));
        var ofCharacter = await Store(services).AddAsync(Sample(3, kind: ClipOwners.Character, owner: character.Id));
        var ofPersona = await Store(services).AddAsync(Sample(4, kind: ClipOwners.Persona, owner: persona.Id));
        // A clip kept in the Video section belongs to nothing that can be deleted, whatever ids those things have.
        var section = await Store(services).AddAsync(Sample(5).Also(c => c.OwnerId = message.Id));

        // Not through the clip store: the database itself removes the clip with its message.
        var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
            await db.Messages.Where(m => m.Id == message.Id).ExecuteDeleteAsync();
        Assert.Null(await Store(services).FactsAsync(ofMessage.Id));
        Assert.NotNull(await Store(services).FactsAsync(ofOther.Id));

        await characters.DeleteAsync(character.Id);
        await characters.DeletePersonaAsync(persona.Id);
        Assert.Null(await Store(services).FactsAsync(ofCharacter.Id));
        Assert.Null(await Store(services).FactsAsync(ofPersona.Id));

        // A whole chat deleted takes its messages' clips.
        await chats.DeleteAsync(chat.Id);
        Assert.Null(await Store(services).FactsAsync(ofOther.Id));
        Assert.NotNull(await Store(services).FactsAsync(section.Id));
        await services.GetRequiredService<DatabaseTidy>().SettledAsync();
        Assert.Equal(1, (await Store(services).PageAsync(ClipOwners.Video, message.Id)).Total);
    }

    // ---- The lock ----

    [Fact]
    public async Task Clips_in_a_locked_database_never_touch_the_disk_in_the_clear()
    {
        var (paths, key) = LockedInstall("a", "pw");
        var sample = Sample(filler: 8000);
        var video = sample.Video!;
        long id = 0;
        await Use(paths, key, async s =>
        {
            id = (await Store(s).AddAsync(sample)).Id;
            Assert.False(HoldsClip(paths.Root));
            await Store(s).SetStillAsync(id, KeptPictureTests.Webp(384, 256, 2000, 7, StillMarker));
            Assert.False(HoldsClip(paths.Root));
        });
        Assert.False(HoldsClip(paths.Root));
        Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
        await Use(paths, key, async s => Assert.Equal(video, await Store(s).VideoAsync(id)));
        // Without the key there is no reading them.
        await Assert.ThrowsAsync<SqliteException>(() => Use(paths, null, s => Store(s).GetAsync(id)));
    }

    [Fact]
    public async Task Turning_the_lock_on_and_off_keeps_the_clips_byte_for_byte()
    {
        var paths = Install("a");
        var sample = Sample(filler: 8000);
        var (video, still, frame) = (sample.Video!, sample.Still!, sample.StartFrame!);
        long id = 0;
        await Use(paths, null, async s => id = (await Store(s).AddAsync(sample)).Id);
        Assert.True(HoldsClip(paths.DatabaseFile));
        var key = LockFile.Create("pw", Rounds).DatabaseKey;

        // The conversion compares every table's rows, the new one among them.
        DatabaseLock.Encrypt(paths.DatabaseFile, key);

        Assert.False(HoldsClip(paths.Root));
        await Use(paths, key, async s =>
        {
            var read = (await Store(s).GetAsync(id))!;
            Assert.Equal(video, read.Video);
            Assert.Equal(still, read.Still);
            Assert.Equal(frame, read.StartFrame);
        });
        DatabaseLock.Decrypt(paths.DatabaseFile, key);
        await Use(paths, null, async s =>
        {
            var read = (await Store(s).GetAsync(id))!;
            Assert.Equal(video, read.Video);
            Assert.Equal(still, read.Still);
            Assert.Equal(frame, read.StartFrame);
        });
    }

    // ---- Backup and restore: all four cases ----

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_backup_and_restore_bring_the_kept_clips_back(bool backupLocked, bool hereLocked)
    {
        var (source, sourceKey) = backupLocked ? LockedInstall("source", "backup password") : (Install("source"), null);
        var samples = new[] { Sample(1, filler: 6000, faster: true), Sample(2, withFrame: false), Joined(3) };
        var videos = samples.Select(c => c.Video!).ToList();
        var frame = samples[0].StartFrame!;
        await Use(source, sourceKey, async s =>
        {
            foreach (var sample in samples) await Store(s).AddAsync(sample);
        });
        var zip = Path.Combine(_root, "backup.zip");

        await DatabaseBackup.CreateAsync(source, zip, "1.0.0", key: sourceKey);

        var unpacked = Path.Combine(_root, "unpacked");
        ZipFile.ExtractToDirectory(zip, unpacked);
        Assert.Equal(!backupLocked, HoldsClip(unpacked));
        if (backupLocked) Assert.False(HoldsClip(zip));
        Directory.Delete(unpacked, true);

        // The DOG.ai it is restored into has a clip of its own, which the restore replaces.
        var hereBefore = Encoding.ASCII.GetBytes("\u0001HERE-BEFORE-CLIP-BYTES-QUOLL\u0002");
        var (here, hereKey) = hereLocked ? LockedInstall("here", "my password") : (Install("here"), null);
        await Use(here, hereKey, async s =>
        {
            for (var i = 0; i < 3; i++) await Store(s).AddAsync(Sample(10 + i, withFrame: false, marker: hereBefore).Also(c => c.Still = null).Also(c => c.Prompt = "Mine"));
        });

        await DatabaseBackup.StageAsync(here, zip, key: hereKey, backupPassword: backupLocked ? "backup password" : null);

        if (backupLocked || hereLocked) Assert.False(HoldsClip(Path.Combine(here.Root, "restore")));
        Assert.NotNull(DatabaseBackup.ApplyPending(here));
        byte[]? key = null;
        if (backupLocked || hereLocked)
        {
            Assert.Equal(DataLockState.Locked, DataLock.Look(here, out var file));
            key = file!.OpenWithPassword(hereLocked ? "my password" : "backup password")!;
            Assert.NotNull(key);
            DataLock.Settle(here, file, key);
        }
        DatabaseBackup.FinishRestore(here, key);

        await Use(here, key, async s =>
        {
            var page = await Store(s).PageAsync(ClipOwners.Video, ClipOwners.VideoOwner);
            Assert.Equal([3L, 2L, 1L], page.Clips.Select(c => c.Id));
            // How each was made comes back with it (the first was made with Faster; the third is two clips joined).
            Assert.Equal([false, false, true], page.Clips.Select(c => c.Faster));
            Assert.Equal([2, 1, 1], page.Clips.Select(c => c.Parts));
            Assert.Equal(videos[0], await Store(s).VideoAsync(1));
            Assert.Equal(videos[1], await Store(s).VideoAsync(2));
            Assert.Equal(videos[2], await Store(s).VideoAsync(3));
            Assert.Equal(241, WebmInfo.Read(videos[2])!.Value.Frames);
            Assert.Equal(frame, await Store(s).StartFrameAsync(1));
            Assert.Equal(KeptPictureTests.Webp(384, 256, 2000, 1, StillMarker), page.Clips[2].Still);
            Assert.Contains(Word, page.Clips[1].Prompt);
        });
        if (hereLocked)
        {
            Assert.False(HoldsJoined(here.Root));
            Assert.False(HoldsClip(here.Root));
            Assert.False(Holds(here.Root, hereBefore));
        }
        else if (backupLocked)
        {
            Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(here.DatabaseFile));
            Assert.False(HoldsClip(here.DatabaseFile));
        }
    }
}

internal static class ClipTestExtensions
{
    public static Clip Also(this Clip clip, Action<Clip> change)
    {
        change(clip);
        return clip;
    }
}
