using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Voice;

namespace DogAI.Hub;

/// <summary>
/// Installs and updates DOG.ai's copy of the picture engine, stable-diffusion.cpp, from its GitHub releases. Since M38
/// step 2 it is pinned (<see cref="PictureEngine"/>): the release is read by its tag (never "latest"), and its two files
/// (the CUDA 12 build and NVIDIA's runtime for it) must be the pinned ones by name, size and SHA-256, or nothing is
/// fetched. Unpacked to a side folder and swapped in only when complete, so a failed
/// update leaves the old engine. It goes in <see cref="AppPaths.ImageEngineDirectory"/>, a subfolder of the chat engine's
/// folder; the two never share a folder because both ship DLLs with the same names.
/// </summary>
public sealed class ImageEngineUpdater(HttpClient http, AppPaths paths)
{
    private const string Api = "https://api.github.com/repos/leejet/stable-diffusion.cpp/releases";
    private const string VersionFile = "dogai-image-engine.txt";
    private const string ProgramName = "sd-server.exe";

        /// <summary>The release DOG.ai installed, e.g. "master-1094-3bad892". Null when it has not installed one.</summary>
    public string? InstalledTag
    {
        get
        {
            var file = Path.Combine(paths.ImageEngineDirectory, VersionFile);
            try { return File.Exists(file) ? File.ReadAllText(file).Split('|')[0].Trim() : null; }
            catch (IOException) { return null; }
        }
    }

    public bool IsInstalled => File.Exists(Path.Combine(paths.ImageEngineDirectory, ProgramName));

    /// <summary>What DOG.ai's copy takes on the disk.</summary>
    public long InstalledBytes => EngineRemoval.Bytes(paths.ImageEngineDirectory);

    /// <summary>Deletes DOG.ai's copy of the picture engine and its saved download. Stop the engine first. Returns why it failed, or null.</summary>
    public string? Remove() => EngineRemoval.Remove(paths, paths.ImageEngineDirectory, [],
        Path.Combine(paths.Root, "image-engine-download"), Path.Combine(paths.Root, "image-engine-new"), Path.Combine(paths.Root, "image-engine-old"));

    /// <summary>True when what is installed is the build this DOG.ai pins (else another build: "Update").</summary>
    public bool IsCurrent => IsInstalled && InstalledTag == PictureEngine.Tag;

    /// <summary>What to say instead of offering a download when this PC cannot run the CUDA build. Null when it can.</summary>
    public static string? Unsuitable(Version? driverCuda) => PictureEngine.Unsuitable(driverCuda);

    /// <summary>
    /// The pinned build as GitHub still publishes it (M38 step 2). Refused, in words, when this PC cannot run it, when
    /// the release or one of its two files is gone, or when GitHub's checksum or size for a file is not the pinned one.
    /// </summary>
    public async Task<EngineRelease> CheckAsync(Version? driverCuda, CancellationToken ct = default)
    {
        if (Unsuitable(driverCuda) is { } reason) throw new HubException(reason);
        var release = await EngineUpdater.GetGitHubAsync<EngineUpdater.ApiRelease>(http, $"{Api}/tags/{PictureEngine.Tag}", ct).ConfigureAwait(false)
                      ?? throw new HubException($"GitHub didn’t return stable-diffusion.cpp {PictureEngine.Tag}.");
        return Pick(release) with { Tag = release.TagName, Published = release.PublishedAt };
    }

    /// <summary>The two pinned files from the release's list, each checked against its pin.</summary>
    internal static EngineRelease Pick(EngineUpdater.ApiRelease release)
    {
        if (!string.Equals(release.TagName, PictureEngine.Tag, StringComparison.Ordinal))
            throw new HubException($"GitHub returned stable-diffusion.cpp {release.TagName} where {PictureEngine.Tag} was asked for.");
        return new EngineRelease("", PictureEngine.Flavor, Pinned(release, PictureEngine.Program), Pinned(release, PictureEngine.Runtime), null);
    }

    private static ReleaseAsset Pinned(EngineUpdater.ApiRelease release, PinnedFile pin)
    {
        var asset = release.Assets.FirstOrDefault(a => a.Name.Equals(pin.Name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new HubException($"stable-diffusion.cpp {PictureEngine.Tag} no longer offers {pin.Name}, so the picture engine can’t be installed.");
        var published = EngineUpdater.ToAsset(asset);
        if (published.Size != pin.Bytes || published.Sha256 is not { } sha || !sha.Equals(pin.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new HubException($"{pin.Name} on GitHub isn’t the file DOG.ai was tried with, so it isn’t downloaded.");
        // The pin is what is checked, never what GitHub says now.
        return published with { Sha256 = pin.Sha256, Size = pin.Bytes };
    }

    /// <summary>
    /// Downloads, checks and unpacks a release into the picture engine's folder. Call only with the picture engine
    /// stopped: Windows keeps a running program's files locked. The chat engine is not touched.
    /// </summary>
    /// <param name="progress">Bytes downloaded so far, out of <see cref="EngineRelease.TotalBytes"/>.</param>
    public async Task InstallAsync(EngineRelease release, Action<long> progress, CancellationToken ct = default)
    {
        if (release.Program.Sha256 != PictureEngine.Program.Sha256 || release.Runtime?.Sha256 != PictureEngine.Runtime.Sha256)
            throw new HubException("Only the pinned picture engine is installed.");
        var work = Path.Combine(paths.Root, "image-engine-download");
        var staged = Path.Combine(paths.Root, "image-engine-new");
        var previous = Path.Combine(paths.Root, "image-engine-old");
        Directory.CreateDirectory(work);
        EngineUpdater.DeleteFolder(staged);

        var zips = await EngineUpdater.DownloadCheckedAsync(http, [release.Program, release.Runtime], work, progress, ct, requireChecksum: true)
            .ConfigureAwait(false);

        Directory.CreateDirectory(staged);
        foreach (var zip in zips)
            EngineUpdater.Extract(zip, staged);
        var root = Directory.EnumerateFiles(staged, ProgramName, SearchOption.AllDirectories)
                       .OrderBy(p => p.Length)
                       .Select(Path.GetDirectoryName)
                       .FirstOrDefault()
                   ?? throw new HubException("The downloaded picture engine doesn’t contain sd-server.exe.");
        if (!string.Equals(root, staged, StringComparison.OrdinalIgnoreCase))
        {
            // The program sits in a subfolder of the archive; the runtime DLLs must sit next to it.
            foreach (var file in Directory.EnumerateFiles(staged, "*.dll", SearchOption.TopDirectoryOnly))
                File.Move(file, Path.Combine(root, Path.GetFileName(file)), overwrite: true);
        }
        await File.WriteAllTextAsync(Path.Combine(root, VersionFile), $"{release.Tag}|{release.Flavor}", ct).ConfigureAwait(false);

        // Swap: current → old, new → current, then drop old. If the second move fails, put the old one back.
        EngineUpdater.DeleteFolder(previous);
        Directory.CreateDirectory(paths.EngineDirectory);
        var hadEngine = Directory.Exists(paths.ImageEngineDirectory);
        if (hadEngine) Directory.Move(paths.ImageEngineDirectory, previous);
        try
        {
            Directory.Move(root, paths.ImageEngineDirectory);
        }
        catch
        {
            if (hadEngine) Directory.Move(previous, paths.ImageEngineDirectory);
            throw;
        }
        EngineUpdater.DeleteFolder(previous);
        EngineUpdater.DeleteFolder(staged);
        EngineUpdater.DeleteFolder(work);
    }
}
