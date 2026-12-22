namespace DogAI.Core.Privacy;

/// <summary>
/// The owner's limit on wrong passwords and recovery keys in a row at the lock screen (Settings › Privacy). At the limit
/// DOG.ai erases its data. Off by default. It lives in <c>lock.json</c>, because it is read before the database can be.
/// </summary>
public static class AttemptLimit
{
    /// <summary>0 is off.</summary>
    public static readonly int[] Offered = [0, 5, 10, 15];

    /// <summary>The lock screen warns when this many tries or fewer are left.</summary>
    public const int WarnAt = 3;

    /// <summary>A saved value that is not one offered counts as off.</summary>
    public static int Clean(int value) => Array.IndexOf(Offered, value) >= 0 ? value : 0;

    public static string Label(int limit) => limit == 0 ? "Off" : limit.ToString();

    public static string TriesLeft(int left) =>
        left == 1 ? "1 try left before DOG.ai erases its data." : $"{left} tries left before DOG.ai erases its data.";

    public const string Erased = "Too many wrong tries. DOG.ai erased its data.";

    /// <summary>When another program holds one of the files.</summary>
    public const string NotFinished =
        "Too many wrong tries. DOG.ai is erasing its data, but another program is using one of its files. Close that program, then start DOG.ai again.";

    public const string About =
        "After this many wrong passwords or recovery keys in a row, DOG.ai erases its data for good: chats, characters, stories, documents and settings. Models and the backup files you saved are kept. A right password starts the count again.";
}

/// <summary>
/// Erases DOG.ai's data when the limit is reached: the database, every copy DOG.ai itself keeps of it, and the lock file.
/// Models, engines and the backup files the owner saved are not touched.
/// </summary>
public static class DataWipe
{
    /// <summary>
    /// Starts with a note that an erase is under way, so one that is cut short (power loss, a file another program holds) is
    /// finished at the next start (<see cref="Resume"/>). Then the lock file goes, since without it nothing encrypted can be
    /// opened, then the rest: overwritten with zeros and deleted. True when nothing is left.
    /// </summary>
    public static bool Erase(AppPaths paths)
    {
        try { File.WriteAllText(paths.ErasingFile, "DOG.ai is erasing its data and finishes at its next start."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        var clean = Shred(paths.LockFile) & Shred(paths.LockFile + ".new") & Shred(paths.UnlockTriesFile);
        clean &= ShredFolder(paths.BeforeRestoreDirectory) & ShredFolder(paths.RestoreDirectory) & ShredFolder(paths.RestoreIncomingDirectory);
        foreach (var name in new[] { AppPaths.DatabaseName, AppPaths.LegacyDatabaseName })
            foreach (var copy in new[] { "", ".old", ".converting" }) // the last two: a lock turned on or off that was cut short
                foreach (var side in new[] { "", "-wal", "-shm", "-journal" })
                    clean &= Shred(Path.Combine(paths.Root, name + copy + side));

        if (clean) clean = Delete(paths.ErasingFile);
        return clean;
    }

    /// <summary>
    /// Finishes an erase that was cut short. Call at start, before anything looks at the data. Null when there was none, else
    /// whether everything is gone now.
    /// </summary>
    public static bool? Resume(AppPaths paths) => File.Exists(paths.ErasingFile) ? Erase(paths) : null;

    private static bool ShredFolder(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return true;
            // The lock file that opens a copy goes first here too.
            var clean = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .OrderBy(f => Path.GetFileName(f) == LockFile.FileName ? 0 : 1).Aggregate(true, (all, file) => Shred(file) & all);
            if (clean) Directory.Delete(folder, recursive: true);
            return clean;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Overwrites a file with zeros and deletes it. True when it is gone.</summary>
    private static bool Shred(string file)
    {
        try
        {
            if (!File.Exists(file)) return true;
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            var zeros = new byte[64 * 1024];
            for (var left = stream.Length; left > 0; left -= zeros.Length)
                stream.Write(zeros, 0, (int)Math.Min(zeros.Length, left));
            stream.Flush(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Deleting may still work, and what matters is that it is gone.
        }
        return Delete(file);
    }

    /// <summary>A virus scanner or a backup program lets go of a file within a moment, so this tries for two seconds.</summary>
    private static bool Delete(string file)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Delete(file);
                if (!File.Exists(file)) return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
            if (attempt == 8) return false;
            Thread.Sleep(250);
        }
    }
}
