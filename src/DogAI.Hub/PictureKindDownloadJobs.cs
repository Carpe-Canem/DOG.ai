using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Hub;

/// <summary>
/// The download of a picture model kind (M33 step 3): one job holding the files of its set that are not on this PC yet,
/// into the kind's own folder inside the image models folder, each checked against its pinned SHA-256 before it is moved
/// into place (<see cref="FileTransfer"/> checks nothing for a part without one, so every part carries its pin). Each
/// file is compared with what its repository publishes first, so a file that changed there is refused before anything is
/// fetched. A gated repository hides its checksums in the listing: there only the size is compared beforehand.
/// </summary>
public static class PictureKindDownloadJobs
{
    /// <summary>The job's title in the downloads list.</summary>
    public static string TitleOf(PictureKind kind) => kind.Name + " (pictures)";

    /// <summary>
    /// The job for <paramref name="roles"/> of <paramref name="kind"/>, in the table's order. <paramref name="listings"/>
    /// is each repository's file list (<see cref="HuggingFaceClient.FilesAsync"/>). Throws
    /// <see cref="DownloadRefusedException"/>, in words for the owner, when a file is not there in the form pinned.
    /// </summary>
    public static DownloadJob Build(string imageRoot, PictureKind kind, IReadOnlyCollection<PictureFileRole> roles, IReadOnlyDictionary<string, IReadOnlyList<RemoteFile>> listings)
    {
        var wanted = kind.Files.Where(f => roles.Contains(f.Role)).ToList();
        if (wanted.Count == 0) throw new DownloadRefusedException($"{kind.Name} is already on this PC.");
        return new DownloadJob
        {
            Repo = wanted[0].Repo,
            Title = TitleOf(kind),
            UseCase = PictureKindDownloads.UseCase,
            Folder = Path.Combine(imageRoot, kind.Folder),
            Parts = PartsFor(wanted, kind.Name, listings),
        };
    }

    /// <summary>
    /// The parts for pinned files, each compared with its repository's listing first (M35: Anima's shared files are
    /// pinned and fetched the same way). <paramref name="name"/> is what the refusal calls the download.
    /// </summary>
    public static List<DownloadPart> PartsFor(IReadOnlyList<PictureKindFile> wanted, string name, IReadOnlyDictionary<string, IReadOnlyList<RemoteFile>> listings)
    {
        var parts = new List<DownloadPart>();
        foreach (var file in wanted)
        {
            var listed = listings.TryGetValue(file.Repo, out var files) ? files.FirstOrDefault(f => f.Path.Equals(file.RepoPath, StringComparison.Ordinal)) : null;
            if (listed is null)
                throw new DownloadRefusedException($"{file.FileName} is no longer on Hugging Face ({file.Repo}), so {name} can’t be downloaded.");
            var sha = listed.Sha256?.Replace("sha256:", "", StringComparison.OrdinalIgnoreCase);
            var hidden = file.Gated && (sha is null || sha.Trim('*').Length == 0);
            if (listed.Size != file.Bytes || !hidden && !string.Equals(sha, file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new DownloadRefusedException($"{file.FileName} has changed on Hugging Face since DOG.ai was made ({file.Repo}), so it isn’t downloaded. DOG.ai downloads only the file it was tried with.");
            parts.Add(new DownloadPart
            {
                Url = HuggingFaceClient.ResolveUrl(file.Repo, file.RepoPath),
                FileName = file.FileName,
                Size = file.Bytes,
                Sha256 = file.Sha256,
            });
        }
        return parts;
    }

    /// <summary>The repositories whose file lists <see cref="Build"/> needs for these files.</summary>
    public static IReadOnlyList<string> ReposFor(PictureKind kind, IEnumerable<PictureFileRole> roles)
    {
        var wanted = roles.ToHashSet();
        return [.. kind.Files.Where(f => wanted.Contains(f.Role)).Select(f => f.Repo).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The kind's download in the list that has not finished (queued, running, paused or failed), or null.</summary>
    public static DownloadJob? Unfinished(IEnumerable<DownloadJob> jobs, string? imageRoot, PictureKind kind) =>
        imageRoot is null ? null : jobs.LastOrDefault(j => j.UseCase == PictureKindDownloads.UseCase && j.Status != DownloadStatus.Done && SameFolder(j.Folder, Path.Combine(imageRoot, kind.Folder)));

    /// <summary>
    /// The files a download of the kind is still bringing (queued, running, paused or being checked). A failed one
    /// brings nothing until it is tried again: its files count as missing.
    /// </summary>
    public static IReadOnlyList<PictureFileRole> Arriving(IEnumerable<DownloadJob> jobs, string? imageRoot, PictureKind kind)
    {
        if (imageRoot is null) return [];
        var folder = Path.Combine(imageRoot, kind.Folder);
        var names = jobs.Where(j => j.UseCase == PictureKindDownloads.UseCase && j.Status is not (DownloadStatus.Done or DownloadStatus.Failed) && SameFolder(j.Folder, folder))
            .SelectMany(j => j.Parts.Where(p => !p.Done).Select(p => p.FileName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. kind.Files.Where(f => names.Contains(f.FileName)).Select(f => f.Role)];
    }

    private static bool SameFolder(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
