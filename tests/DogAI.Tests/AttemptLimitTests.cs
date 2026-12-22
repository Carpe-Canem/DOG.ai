using DogAI.Core;
using DogAI.Core.Privacy;

namespace DogAI.Tests;

/// <summary>The owner's limit on wrong tries at the lock screen: off by default, 5, 10 or 15, erases the data at the limit.</summary>
public sealed class AttemptLimitTests : IDisposable
{
    private const int Rounds = 1000;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-limit-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;

    public AttemptLimitTests()
    {
        Directory.CreateDirectory(_root);
        _paths = new AppPaths(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private async Task<(PrivacyLock Lock, NewLock Made)> LockedAsync()
    {
        var off = new PrivacyLock(_paths, DatabaseKey.None, null, Rounds);
        var made = await off.PrepareAsync("correct horse");
        off.TurnOn(made, new LockLook(false));
        return (new PrivacyLock(_paths, new DatabaseKey(made.DatabaseKey), null, Rounds), made);
    }

    private Unlocker UnlockerWith(Action erase, Func<DateTime>? now = null) =>
        new(LockFile.Read(_paths.LockFile)!, _paths.LockFile, _paths.UnlockTriesFile, null, now, () => { erase(); return true; });

    [Fact]
    public void The_choices_are_off_5_10_and_15_and_anything_else_counts_as_off()
    {
        Assert.Equal([0, 5, 10, 15], AttemptLimit.Offered);
        Assert.Equal(10, AttemptLimit.Clean(10));
        Assert.Equal(0, AttemptLimit.Clean(7));
        Assert.Equal(0, AttemptLimit.Clean(-1));
    }

    [Fact]
    public async Task It_is_off_by_default_and_nothing_is_ever_erased()
    {
        await LockedAsync();
        var erased = 0;
        var unlocker = UnlockerWith(() => erased++);
        Assert.Null(unlocker.TriesLeft);
        for (var i = 0; i < 40; i++)
            unlocker.TryPassword("wrong"); // waits are skipped by a clock far in the future below
        Assert.Equal(0, erased);
        Assert.False(unlocker.Erased);
    }

    [Fact]
    public async Task The_limit_is_saved_in_the_lock_file_and_only_a_listed_one_is_kept()
    {
        var (on, _) = await LockedAsync();
        Assert.Equal(0, on.WipeAfter);
        Assert.True(on.SetWipeAfter(10));
        Assert.Equal(10, LockFile.Read(_paths.LockFile)!.WipeAfter);
        Assert.True(on.SetWipeAfter(7));
        Assert.Equal(0, LockFile.Read(_paths.LockFile)!.WipeAfter);
        Assert.False(new PrivacyLock(_paths, DatabaseKey.None, null, Rounds).SetWipeAfter(5) && !File.Exists(_paths.LockFile));
    }

    [Fact]
    public async Task Data_is_erased_on_the_try_that_reaches_the_limit_and_not_before()
    {
        var (on, _) = await LockedAsync();
        on.SetWipeAfter(5);
        var erased = 0;
        var clock = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var unlocker = UnlockerWith(() => erased++, () => clock);
        Assert.Equal(5, unlocker.TriesLeft);
        for (var i = 1; i <= 4; i++)
        {
            Assert.Null(unlocker.TryPassword("wrong"));
            Assert.Equal(5 - i, unlocker.TriesLeft);
            Assert.Equal(0, erased);
        }
        Assert.Null(unlocker.TryPassword("wrong"));
        Assert.Equal(1, erased);
        Assert.True(unlocker.Erased);
    }

    [Fact]
    public async Task A_right_password_starts_the_count_again()
    {
        var (on, made) = await LockedAsync();
        on.SetWipeAfter(5);
        var erased = 0;
        var unlocker = UnlockerWith(() => erased++);
        for (var i = 0; i < 4; i++) unlocker.TryPassword("wrong");
        Assert.Equal(made.DatabaseKey, unlocker.TryPassword("correct horse"));
        Assert.Equal(5, unlocker.TriesLeft);
        for (var i = 0; i < 4; i++) unlocker.TryPassword("wrong");
        Assert.Equal(0, erased);
    }

    [Fact]
    public async Task The_count_survives_a_restart_and_counts_wrong_recovery_keys_too()
    {
        var (on, made) = await LockedAsync();
        on.SetWipeAfter(5);
        var erased = 0;
        var first = UnlockerWith(() => erased++);
        first.TryPassword("wrong");
        first.TryPassword("wrong");
        var wrongKey = RecoveryKey.New();
        Assert.NotEqual(made.RecoveryKey, wrongKey);
        first.TryRecoveryKey(wrongKey);

        var second = UnlockerWith(() => erased++);
        Assert.Equal(2, second.TriesLeft);
        second.TryRecoveryKey(wrongKey);
        Assert.Equal(1, second.TriesLeft);
        second.TryPassword("wrong");
        Assert.Equal(1, erased);
    }

    [Fact]
    public async Task A_recovery_key_typed_in_the_wrong_shape_is_not_counted()
    {
        var (on, _) = await LockedAsync();
        on.SetWipeAfter(5);
        var unlocker = UnlockerWith(() => { });
        unlocker.TryRecoveryKey("nonsense");
        Assert.Equal(5, unlocker.TriesLeft);
    }

    [Fact]
    public async Task Erasing_removes_the_database_its_side_files_the_tries_and_last_the_lock_file_and_leaves_models_alone()
    {
        await LockedAsync();
        var database = Path.Combine(_root, AppPaths.DatabaseName);
        File.WriteAllText(database, "secret chats");
        File.WriteAllText(database + "-wal", "more secrets");
        File.WriteAllText(database + "-shm", "x");
        File.WriteAllText(_paths.UnlockTriesFile, "{}");
        var models = Path.Combine(_root, "models");
        Directory.CreateDirectory(models);
        File.WriteAllText(Path.Combine(models, "m.gguf"), "model");

        DataWipe.Erase(_paths);

        Assert.False(File.Exists(database));
        Assert.False(File.Exists(database + "-wal"));
        Assert.False(File.Exists(database + "-shm"));
        Assert.False(File.Exists(_paths.UnlockTriesFile));
        Assert.False(File.Exists(_paths.LockFile));
        Assert.True(File.Exists(Path.Combine(models, "m.gguf")));
    }

    [Fact]
    public async Task Erasing_takes_the_copies_dogai_keeps_of_the_database_with_it()
    {
        await LockedAsync();
        // What a restore leaves: the old database and the lock file that opens it. And one waiting, one being checked, and a
        // lock turned on or off that was cut short.
        string[] copies =
        [
            Path.Combine("before-restore", "dogai.db"), Path.Combine("before-restore", "dogai.db-wal"), Path.Combine("before-restore", "lock.json"),
            Path.Combine("restore", "dogai.db"), Path.Combine("restore-incoming", "dogai.db"),
            AppPaths.DatabaseName + ".old", AppPaths.DatabaseName + ".converting", AppPaths.DatabaseName + "-journal", "lock.json.new",
        ];
        foreach (var copy in copies)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_root, copy))!);
            File.WriteAllText(Path.Combine(_root, copy), "secret chats");
        }
        File.WriteAllText(Path.Combine(_root, "home.txt"), "kept");

        Assert.True(DataWipe.Erase(_paths));

        Assert.Equal(["home.txt"], Directory.GetFileSystemEntries(_root).Select(Path.GetFileName));
    }

    [Fact]
    public async Task An_erase_that_another_program_holds_up_says_so_and_is_finished_at_the_next_start()
    {
        await LockedAsync();
        var database = Path.Combine(_root, AppPaths.DatabaseName);
        File.WriteAllText(database, "secret chats");
        Assert.Null(DataWipe.Resume(_paths)); // nothing was started

        using (new FileStream(database, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(DataWipe.Erase(_paths));
            Assert.True(File.Exists(database));
            Assert.False(File.Exists(_paths.LockFile)); // what opens it is gone at once
            Assert.False(DataWipe.Resume(_paths));
        }

        Assert.True(DataWipe.Resume(_paths));
        Assert.Empty(Directory.GetFileSystemEntries(_root));
        Assert.Null(DataWipe.Resume(_paths));
    }

    [Fact]
    public async Task The_lock_screen_knows_when_the_erase_is_not_finished()
    {
        var (on, _) = await LockedAsync();
        on.SetWipeAfter(5);
        var unlocker = new Unlocker(LockFile.Read(_paths.LockFile)!, _paths.LockFile, _paths.UnlockTriesFile, null, null, () => false);
        for (var i = 0; i < 5; i++) unlocker.TryPassword("wrong");
        Assert.True(unlocker.Erased);
        Assert.False(unlocker.ErasedAll);
    }

    [Fact]
    public void The_lock_screen_names_the_tries_left_only_near_the_limit()
    {
        Assert.Equal("1 try left before DOG.ai erases its data.", AttemptLimit.TriesLeft(1));
        Assert.Equal("3 tries left before DOG.ai erases its data.", AttemptLimit.TriesLeft(3));
        Assert.Equal(3, AttemptLimit.WarnAt);
    }
}
