using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Hub;

/// <summary>
/// The download of Anima's two shared files (M35): one job holding those not on this PC yet, into their own folder inside
/// the image models folder, each with its pinned SHA-256 and compared with what its repository publishes before anything
/// is fetched (as a picture model kind's files are: <see cref="PictureKindDownloadJobs.PartsFor"/>). The VAE is left out
/// by the caller when it was copied from Qwen-Image-2512's folder instead.
/// </summary>
public static class AnimaDownloadJobs
{
    /// <summary>The job's title in the downloads list.</summary>
    public const string Title = "Anima: shared files";

    /// <summary>The job for <paramref name="roles"/>, text encoder first. Throws <see cref="DownloadRefusedException"/> in words for the owner.</summary>
    public static DownloadJob Build(string imageRoot, IReadOnlyCollection<PictureFileRole> roles, IReadOnlyDictionary<string, IReadOnlyList<RemoteFile>> listings)
    {
        var wanted = AnimaFiles.Shared.Where(f => roles.Contains(f.Role)).ToList();
        if (wanted.Count == 0) throw new DownloadRefusedException("Anima’s shared files are already on this PC.");
        return new DownloadJob
        {
            Repo = wanted[0].Repo,
            Title = Title,
            UseCase = AnimaFiles.UseCase,
            Folder = Path.Combine(imageRoot, AnimaFiles.Folder),
            Parts = PictureKindDownloadJobs.PartsFor(wanted, "Anima’s shared files", listings),
        };
    }

    /// <summary>The repositories whose file lists <see cref="Build"/> needs for these files.</summary>
    public static IReadOnlyList<string> ReposFor(IEnumerable<PictureFileRole> roles)
    {
        var wanted = roles.ToHashSet();
        return [.. AnimaFiles.Shared.Where(f => wanted.Contains(f.Role)).Select(f => f.Repo).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The shared files' download in the list that has not finished (queued, running, paused or failed), or null.</summary>
    public static DownloadJob? Unfinished(IEnumerable<DownloadJob> jobs) =>
        jobs.LastOrDefault(j => j.UseCase == AnimaFiles.UseCase && j.Status != DownloadStatus.Done);

    /// <summary>The files a download is still bringing. A failed one brings nothing until it is tried again.</summary>
    public static IReadOnlyList<PictureFileRole> Arriving(IEnumerable<DownloadJob> jobs)
    {
        var names = jobs.Where(j => j.UseCase == AnimaFiles.UseCase && j.Status is not (DownloadStatus.Done or DownloadStatus.Failed))
            .SelectMany(j => j.Parts.Where(p => !p.Done).Select(p => p.FileName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. AnimaFiles.Shared.Where(f => names.Contains(f.FileName)).Select(f => f.Role)];
    }
}
