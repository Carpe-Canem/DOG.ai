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

    public const string About =
        "After this many wrong passwords or recovery keys in a row, DOG.ai erases its data for good: chats, characters, stories, documents and settings. Models and backups are kept. A right password starts the count again.";
}

/// <summary>Erases DOG.ai's data when the limit is reached. Models, engines and backups are not touched.</summary>
public static class DataWipe
{
    /// <summary>
    /// Overwrites the database and its side files with zeros, deletes them, then deletes the tries file and last the lock
    /// file, so a cut-short erase never leaves an encrypted database without the file that says it is encrypted.
    /// </summary>
    public static void Erase(AppPaths paths)
    {
        var database = new[]
        {
            Path.Combine(paths.Root, AppPaths.DatabaseName), Path.Combine(paths.Root, AppPaths.LegacyDatabaseName),
        };
        foreach (var file in database)
            foreach (var suffix in new[] { "", "-wal", "-shm" })
                Shred(file + suffix);
        Shred(paths.UnlockTriesFile);
        Shred(paths.LockFile);
    }

    private static void Shred(string file)
    {
        try
        {
            if (!File.Exists(file)) return;
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    var zeros = new byte[64 * 1024];
                    for (long left = stream.Length; left > 0; left -= zeros.Length)
                        stream.Write(zeros, 0, (int)Math.Min(zeros.Length, left));
                    stream.Flush(true);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Still deleted below: an encrypted file without its lock file cannot be read.
            }
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
