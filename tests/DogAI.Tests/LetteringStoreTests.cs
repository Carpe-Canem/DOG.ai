using System.IO.Compression;
using System.Text;
using DogAI.Core;
using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Privacy;
using DogAI.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>M34 step 2: the <c>Letterings</c> table: one row per kept picture, deleted with it, backed up, locked, wiped.</summary>
public sealed class LetteringStoreTests : IDisposable
{
    private const int Rounds = 1000;
    private const string Marker = "Quokkamander";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-lettering-" + Guid.NewGuid().ToString("N"));

    public LetteringStoreTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static Picture Sample(string ownerKind = PictureOwners.Images, long ownerId = PictureOwners.ImagesOwner, int seed = 1) => new()
    {
        OwnerKind = ownerKind,
        OwnerId = ownerId,
        Image = KeptPictureTests.Webp(960, 640, seed: seed),
        ImageWidth = 960,
        ImageHeight = 640,
        Checkpoint = "illustrious/nova.safetensors",
        Prediction = ImagePrediction.Auto,
        Prompt = "masterpiece, 1girl, forest, blank speech bubble",
        NegativePrompt = "lowres",
        Width = 960,
        Height = 640,
        Seed = 4_000_000_000 + seed,
        Steps = 28,
        Sampler = "euler",
        Guidance = 5.5,
        ClipSkip = 2,
        Loras = [],
    };

    private static Lettering Layer(string words = Marker + " says hello.", int width = 960, int height = 640) => new(width, height,
    [
        LetteringPiece.Of(LetteringKind.Speech, new LetteringBox(0.1, 0.1, 0.3, 0.2), new LetteringPoint(0.3, 0.7), words, "Mara") with { From = WordsFrom.Written },
        LetteringPiece.Of(LetteringKind.Sound, new LetteringBox(0.6, 0.6, 0.3, 0.2), null, "KRUNCH!"),
    ]);

    // ---- Opening a data folder ----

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
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }

    private static bool Holds(string path, string word)
    {
        var utf8 = Encoding.UTF8.GetBytes(word);
        var utf16 = Encoding.Unicode.GetBytes(word);
        return (Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories) : [path])
            .Select(Bytes).Any(b => b.AsSpan().IndexOf(utf8) >= 0 || b.AsSpan().IndexOf(utf16) >= 0);
    }

    // ---- The store ----

    [Fact]
    public async Task A_kept_pictures_layer_is_kept_read_replaced_and_removed()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            var pictures = s.GetRequiredService<IPictureStore>();
            var store = s.GetRequiredService<ILetteringStore>();
            var changes = new List<long>();
            store.Changed += changes.Add;
            var picture = await pictures.AddAsync(Sample());
            var other = await pictures.AddAsync(Sample(seed: 2));
            Assert.Null(await store.GetAsync(picture.Id));

            var layer = Layer();
            await store.SetAsync(picture.Id, layer);
            var back = (await store.GetAsync(picture.Id))!;
            Assert.Equal(layer.PiecesJson(), back.PiecesJson());
            Assert.Equal((960, 640), (back.Width, back.Height));
            Assert.Equal(new HashSet<long> { picture.Id }, await store.LetteredAsync([picture.Id, other.Id, 999]));
            Assert.Empty(await store.LetteredAsync([]));

            await store.SetAsync(picture.Id, Layer("Changed words."));
            Assert.Equal("Changed words.", (await store.GetAsync(picture.Id))!.Pieces[0].Words);

            // An empty layer is no layer.
            await store.SetAsync(picture.Id, Lettering.Empty(960, 640));
            Assert.Null(await store.GetAsync(picture.Id));
            await store.DeleteAsync(picture.Id); // nothing there: no change
            Assert.Equal([picture.Id, picture.Id, picture.Id], changes);
        });
    }

    [Fact]
    public async Task A_layer_is_refused_for_a_picture_that_is_gone_of_another_size_or_out_of_bounds()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            var pictures = s.GetRequiredService<IPictureStore>();
            var store = s.GetRequiredService<ILetteringStore>();
            var picture = await pictures.AddAsync(Sample());
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetAsync(picture.Id + 100, Layer()));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetAsync(picture.Id, Layer(width: 1216, height: 832)));
            var broken = Layer() with { Pieces = [LetteringPiece.Of(LetteringKind.Speech, new LetteringBox(0.9, 0.1, 0.3, 0.2))] };
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetAsync(picture.Id, broken));
            Assert.Empty(await store.LetteredAsync([picture.Id, picture.Id + 100]));
        });
    }

    [Fact]
    public async Task Lettering_goes_with_its_picture_whichever_way_the_picture_goes()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            var pictures = s.GetRequiredService<IPictureStore>();
            var store = s.GetRequiredService<ILetteringStore>();
            var chats = s.GetRequiredService<IChatStore>();
            var characters = s.GetRequiredService<DogAI.Core.Characters.ICharacterStore>();

            // DeleteAsync, DeleteForAsync.
            var one = await pictures.AddAsync(Sample(seed: 1));
            var two = await pictures.AddAsync(Sample(PictureOwners.Test, 0, seed: 2));
            await store.SetAsync(one.Id, Layer());
            await store.SetAsync(two.Id, Layer());
            await pictures.DeleteAsync(one.Id);
            await pictures.DeleteForAsync(PictureOwners.Test, 0);

            // A deleted message (by deleting its whole story): message, picture, lettering.
            var story = await chats.CreateAsync(new Conversation { Title = "Story", Mode = "story" });
            var passage = await chats.AddMessageAsync(new ChatMessage { ConversationId = story.Id, Role = ChatRole.Assistant, Content = "Once" });
            var illustration = await pictures.AddAsync(Sample(PictureOwners.Message, passage.Id, seed: 3));
            await store.SetAsync(illustration.Id, Layer());
            var kept = await chats.CreateAsync(new Conversation { Title = "Saved", Mode = "story" });
            var keptPassage = await chats.AddMessageAsync(new ChatMessage { ConversationId = kept.Id, Role = ChatRole.Assistant, Content = "Twice" });
            var keptPicture = await pictures.AddAsync(Sample(PictureOwners.Message, keptPassage.Id, seed: 4));
            await store.SetAsync(keptPicture.Id, Layer());
            await chats.DeleteAsync(story.Id);

            // A deleted character.
            var card = await characters.SaveAsync(new DogAI.Core.Characters.Character { Name = "Mara" });
            var portrait = await pictures.AddAsync(Sample(PictureOwners.Character, card.Id, seed: 5));
            await store.SetAsync(portrait.Id, Layer());
            await characters.DeleteAsync(card.Id);

            Assert.Equal(new HashSet<long> { keptPicture.Id }, await store.LetteredAsync([one.Id, two.Id, illustration.Id, keptPicture.Id, portrait.Id]));
            var factory = s.GetRequiredService<IDbContextFactory<DogDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            Assert.Equal(1, await db.Letterings.CountAsync());
        });
    }

    [Fact]
    public async Task Keeping_lettering_changes_nothing_about_the_picture()
    {
        var paths = Install("a");
        await Use(paths, null, async s =>
        {
            var pictures = s.GetRequiredService<IPictureStore>();
            var picture = await pictures.AddAsync(Sample());
            var before = (await pictures.GetAsync(picture.Id))!;
            await s.GetRequiredService<ILetteringStore>().SetAsync(picture.Id, Layer());
            var after = (await pictures.GetAsync(picture.Id))!;
            Assert.Equal(before.Image, after.Image);
            Assert.Equal(SdApiBody(before), SdApiBody(after));
        });
    }

    private static string SdApiBody(Picture picture) => DogAI.Engine.Images.SdApi.Body(picture.ToRequest(), picture.Seed).ToJsonString();

    // ---- The table ----

    [Fact]
    public async Task The_table_is_keyed_by_the_picture_and_its_trigger_is_on_pictures()
    {
        var paths = Install("a");
        await Use(paths, null, _ => Task.CompletedTask);
        using var db = new SqliteConnection(DatabaseLock.ConnectionString(paths.DatabaseFile, null));
        db.Open();
        Assert.Equal(["PictureId", "Width", "Height", "ChangedAt", "Pieces"], Strings(db, "SELECT name FROM pragma_table_info('Letterings') ORDER BY cid"));
        Assert.Equal(["PictureId"], Strings(db, "SELECT name FROM pragma_table_info('Letterings') WHERE pk = 1"));
        // A migration that rebuilds Pictures (as PicturePreviews and PictureKinds did) drops this trigger with the old
        // table, and must create it again: this test then fails until it does.
        Assert.Equal(["Letterings_picture_ad", "Pictures_character_ad", "Pictures_message_ad", "Pictures_persona_ad"],
            Strings(db, "SELECT name FROM sqlite_master WHERE type = 'trigger' AND (tbl_name = 'Pictures' OR name LIKE 'Pictures_%') ORDER BY name"));
        Assert.Equal(["Pictures"], Strings(db, "SELECT tbl_name FROM sqlite_master WHERE name = 'Letterings_picture_ad'"));
    }

    private static List<string> Strings(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        var list = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) list.Add(reader.GetString(0));
        return list;
    }

    [Fact]
    public async Task A_database_from_m33_is_upgraded_with_its_pictures_intact_and_can_go_back()
    {
        var paths = Install("a");
        long id = 0;
        await using (var services = Open(paths, null))
        {
            var factory = services.GetRequiredService<IDbContextFactory<DogDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            await db.GetService<IMigrator>().MigrateAsync("20261129225007_PictureKinds");
            id = (await services.GetRequiredService<IPictureStore>().AddAsync(Sample())).Id;
        }
        SqliteConnection.ClearAllPools();
        await Use(paths, null, async s =>
        {
            var picture = (await s.GetRequiredService<IPictureStore>().GetAsync(id))!;
            Assert.Equal(Sample().Image, picture.Image);
            await s.GetRequiredService<ILetteringStore>().SetAsync(id, Layer());
            Assert.NotNull(await s.GetRequiredService<ILetteringStore>().GetAsync(id));

            // Back to M33: the table and its trigger go, the pictures stay and can still be deleted.
            var factory = s.GetRequiredService<IDbContextFactory<DogDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            await db.GetService<IMigrator>().MigrateAsync("20261129225007_PictureKinds");
            Assert.Equal(0, await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE name IN ('Letterings', 'Letterings_picture_ad')").SingleAsync());
            await s.GetRequiredService<IPictureStore>().DeleteAsync(id);
        });
    }

    // ---- Removed data, the lock, backups ----

    [Fact]
    public async Task Changed_and_removed_lettering_leaves_the_data_folder()
    {
        var paths = Install("a");
        const string replaced = "Wombatfeather", removed = "Platypuslantern", staying = "Echidnalamp";
        await Use(paths, null, async s =>
        {
            var pictures = s.GetRequiredService<IPictureStore>();
            var store = s.GetRequiredService<ILetteringStore>();
            var one = await pictures.AddAsync(Sample(seed: 1));
            var two = await pictures.AddAsync(Sample(seed: 2));
            var three = await pictures.AddAsync(Sample(seed: 3));
            await store.SetAsync(one.Id, Layer(replaced + " is here."));
            await store.SetAsync(two.Id, Layer(removed + " is here."));
            await store.SetAsync(three.Id, Layer(staying + " is here."));
            await s.GetRequiredService<DatabaseTidy>().SettledAsync();
            Assert.True(Holds(paths.Root, replaced));

            await store.SetAsync(one.Id, Layer("Something else."));
            await pictures.DeleteAsync(two.Id); // the trigger removes its lettering
            await s.GetRequiredService<DatabaseTidy>().SettledAsync();
            Assert.False(Holds(paths.Root, replaced));
            Assert.False(Holds(paths.Root, removed));
            Assert.True(Holds(paths.Root, staying));
        });
    }

    [Fact]
    public async Task Lettering_in_a_locked_database_never_touches_the_disk_in_the_clear()
    {
        var (paths, key) = LockedInstall("a", "pw");
        long id = 0;
        await Use(paths, key, async s =>
        {
            id = (await s.GetRequiredService<IPictureStore>().AddAsync(Sample())).Id;
            await s.GetRequiredService<ILetteringStore>().SetAsync(id, Layer());
            Assert.False(Holds(paths.Root, Marker));
        });
        Assert.False(Holds(paths.Root, Marker));
        Assert.Equal(DatabaseFileKind.Encrypted, DatabaseLock.KindOf(paths.DatabaseFile));
        await Use(paths, key, async s => Assert.Contains(Marker, (await s.GetRequiredService<ILetteringStore>().GetAsync(id))!.Pieces[0].Words));

        DatabaseLock.Decrypt(paths.DatabaseFile, key);
        await Use(paths, null, async s => Assert.NotNull(await s.GetRequiredService<ILetteringStore>().GetAsync(id)));
        DatabaseLock.Encrypt(paths.DatabaseFile, key);
        Assert.False(Holds(paths.Root, Marker));
        await Use(paths, key, async s => Assert.NotNull(await s.GetRequiredService<ILetteringStore>().GetAsync(id)));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task A_backup_and_restore_bring_the_lettering_back(bool backupLocked, bool hereLocked)
    {
        var (source, sourceKey) = backupLocked ? LockedInstall("source", "backup password") : (Install("source"), null);
        long id = 0;
        var layer = Layer();
        await Use(source, sourceKey, async s =>
        {
            id = (await s.GetRequiredService<IPictureStore>().AddAsync(Sample())).Id;
            await s.GetRequiredService<ILetteringStore>().SetAsync(id, layer);
        });
        var zip = Path.Combine(_root, "backup.zip");
        await DatabaseBackup.CreateAsync(source, zip, "1.0.0", key: sourceKey);
        var unpacked = Path.Combine(_root, "unpacked");
        ZipFile.ExtractToDirectory(zip, unpacked);
        Assert.Equal(!backupLocked, Holds(unpacked, Marker));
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
        await Use(here, key, async s =>
        {
            Assert.Equal(layer.PiecesJson(), (await s.GetRequiredService<ILetteringStore>().GetAsync(id))!.PiecesJson());
            // The trigger came back with the restored database.
            await s.GetRequiredService<IPictureStore>().DeleteAsync(id);
            Assert.Null(await s.GetRequiredService<ILetteringStore>().GetAsync(id));
        });
        if (backupLocked || hereLocked) Assert.False(Holds(here.Root, Marker));
    }
}
