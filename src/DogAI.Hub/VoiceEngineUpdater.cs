using DogAI.Core;
using DogAI.Core.Voice;

namespace DogAI.Hub;

/// <summary>
/// Installs DOG.ai's copy of the voice engine (M30 step 3): llama.cpp build <see cref="VoiceEngine.Tag"/> for CUDA
/// 13.5, the build the trial spoke Chatterbox with. Nothing newer is looked for: the release is read by its tag (never
/// "latest"), and both files must be the ones pinned in <see cref="VoiceEngine"/>, by name, size and SHA-256, or nothing
/// is fetched. Unpacked to a side folder and swapped in only when complete, into
/// <see cref="AppPaths.VoiceEngineDirectory"/>, a subfolder of the chat engine's folder (both ship DLLs of the same names).
/// </summary>
public sealed class VoiceEngineUpdater(HttpClient http, AppPaths paths)
{
    private const string Api = "https://api.github.com/repos/ggml-org/llama.cpp/releases";
    private const string VersionFile = "dogai-voice-engine.txt";
    public const string ProgramName = "llama-server.exe";

    /// <summary>The build DOG.ai installed, e.g. "b12651". Null when it has not installed one.</summary>
    public string? InstalledTag
    {
        get
        {
            var file = Path.Combine(paths.VoiceEngineDirectory, VersionFile);
            try { return File.Exists(file) ? File.ReadAllText(file).Split('|')[0].Trim() : null; }
            catch (IOException) { return null; }
        }
    }

    public bool IsInstalled => File.Exists(Path.Combine(paths.VoiceEngineDirectory, ProgramName));

    /// <summary>What DOG.ai's copy takes on the disk.</summary>
    public long InstalledBytes => EngineRemoval.Bytes(paths.VoiceEngineDirectory);

    /// <summary>Deletes DOG.ai's copy of the voice engine and its saved download. Stop the speech servers first. Returns why it failed, or null.</summary>
    public string? Remove() => EngineRemoval.Remove(paths, paths.VoiceEngineDirectory, [],
        Path.Combine(paths.Root, "voice-engine-download"), Path.Combine(paths.Root, "voice-engine-new"), Path.Combine(paths.Root, "voice-engine-old"));

    /// <summary>True when what is installed is the build this DOG.ai pins (else an older pin: "Update").</summary>
    public bool IsCurrent => IsInstalled && InstalledTag == VoiceEngine.Tag;

    /// <summary>
    /// The pinned build as GitHub still publishes it. Refused, in words, when this PC cannot run it, when the release
    /// or one of its two files is gone, or when GitHub's checksum or size for a file is not the pinned one.
    /// </summary>
    public async Task<EngineRelease> CheckAsync(Version? driverCuda, CancellationToken ct = default)
    {
        if (VoiceEngine.Unsuitable(driverCuda) is { } reason) throw new HubException(reason);
        var release = await EngineUpdater.GetGitHubAsync<EngineUpdater.ApiRelease>(http, $"{Api}/tags/{VoiceEngine.Tag}", ct).ConfigureAwait(false)
                      ?? throw new HubException($"GitHub didn’t return llama.cpp build {VoiceEngine.Tag}.");
        return Pick(release) with { Tag = release.TagName, Published = release.PublishedAt };
    }

    /// <summary>The two pinned files from the release's list, each checked against its pin.</summary>
    internal static EngineRelease Pick(EngineUpdater.ApiRelease release)
    {
        if (!string.Equals(release.TagName, VoiceEngine.Tag, StringComparison.Ordinal))
            throw new HubException($"GitHub returned llama.cpp build {release.TagName} where {VoiceEngine.Tag} was asked for.");
        return new EngineRelease("", VoiceEngine.Flavor, Pinned(release, VoiceEngine.Program), Pinned(release, VoiceEngine.Runtime), null);
    }

    private static ReleaseAsset Pinned(EngineUpdater.ApiRelease release, PinnedFile pin)
    {
        var asset = release.Assets.FirstOrDefault(a => a.Name.Equals(pin.Name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new HubException($"llama.cpp build {VoiceEngine.Tag} no longer offers {pin.Name}, so the voice engine can’t be installed.");
        var published = EngineUpdater.ToAsset(asset);
        if (published.Size != pin.Bytes || published.Sha256 is not { } sha || !sha.Equals(pin.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new HubException($"{pin.Name} on GitHub isn’t the file DOG.ai was tried with, so it isn’t downloaded.");
        // The pin is what is checked, never what GitHub says now.
        return published with { Sha256 = pin.Sha256, Size = pin.Bytes };
    }

    /// <summary>
    /// Downloads, checks and unpacks the build into the voice engine's folder. Call only with the voice engine stopped:
    /// Windows keeps a running program's files locked. The chat and picture engines are not touched.
    /// </summary>
    /// <param name="progress">Bytes downloaded so far, out of <see cref="EngineRelease.TotalBytes"/>.</param>
    public async Task InstallAsync(EngineRelease release, Action<long> progress, CancellationToken ct = default)
    {
        if (release.Program.Sha256 != VoiceEngine.Program.Sha256 || release.Runtime?.Sha256 != VoiceEngine.Runtime.Sha256)
            throw new HubException("Only the pinned voice engine is installed.");
        var work = Path.Combine(paths.Root, "voice-engine-download");
        var staged = Path.Combine(paths.Root, "voice-engine-new");
        var previous = Path.Combine(paths.Root, "voice-engine-old");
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
                   ?? throw new HubException("The downloaded voice engine doesn’t contain llama-server.exe.");
        if (!string.Equals(root, staged, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var file in Directory.EnumerateFiles(staged, "*.dll", SearchOption.TopDirectoryOnly))
                File.Move(file, Path.Combine(root, Path.GetFileName(file)), overwrite: true);
        }
        await File.WriteAllTextAsync(Path.Combine(root, VersionFile), $"{release.Tag}|{release.Flavor}", ct).ConfigureAwait(false);

        EngineUpdater.DeleteFolder(previous);
        Directory.CreateDirectory(paths.EngineDirectory);
        var had = Directory.Exists(paths.VoiceEngineDirectory);
        if (had) Directory.Move(paths.VoiceEngineDirectory, previous);
        try
        {
            Directory.Move(root, paths.VoiceEngineDirectory);
        }
        catch
        {
            if (had) Directory.Move(previous, paths.VoiceEngineDirectory);
            throw;
        }
        EngineUpdater.DeleteFolder(previous);
        EngineUpdater.DeleteFolder(staged);
        EngineUpdater.DeleteFolder(work);
    }
}
