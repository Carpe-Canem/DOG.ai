using DogAI.Core.Models;
using DogAI.Core.Video;

namespace DogAI.Hub;

/// <summary>
/// The download of the video model (M20 step 3): one job holding the files of the recommended set that are not on this
/// PC yet, each into its own folder under <c>&lt;models&gt;\video</c> and each checked against its pinned SHA-256 before it
/// is moved into place. The three Hugging Face files are compared with what their repositories publish first, so a file
/// that changed there is refused before anything is fetched. The fast decoder comes from GitHub at a pinned commit, and
/// <see cref="FileTransfer"/> never sends the Hugging Face token to any host but Hugging Face.
/// </summary>
public static class VideoDownloadJobs
{
    public const string JobTitle = VideoDownloads.Title + " (video)";

    /// <summary>
    /// The job for <paramref name="roles"/>, in the set's own order (the model first, when it is wanted).
    /// <paramref name="listings"/> is each Hugging Face repository's file list (<see cref="HuggingFaceClient.FilesAsync"/>).
    /// Throws <see cref="DownloadRefusedException"/>, in words for the owner, when a file is not there in the form pinned.
    /// </summary>
    public static DownloadJob Build(string root, IReadOnlyCollection<VideoFileRole> roles, IReadOnlyDictionary<string, IReadOnlyList<RemoteFile>> listings) =>
        Build(root, VideoModelKind.Wan22Ti2v5B, roles, listings);

    /// <summary>
    /// The same for any video model kind (M37 step 3): one job of the kind's files in <paramref name="roles"/>, in the
    /// kind's own order, each with its pin. The job is known as the kind's by its title (<see cref="TitleOf"/>); its
    /// use case and folder are every video download's. A file another kind's job already brings (the text encoder)
    /// is left out by the caller: it asks for the files that are missing, and one being downloaded is not.
    /// </summary>
    public static DownloadJob Build(string root, VideoModelKind kind, IReadOnlyCollection<VideoFileRole> roles, IReadOnlyDictionary<string, IReadOnlyList<RemoteFile>> listings)
    {
        var wanted = VideoDownloads.FilesOf(kind).Where(d => roles.Contains(d.Role)).ToList();
        if (wanted.Count == 0) throw new DownloadRefusedException($"{VideoKinds.TitleOf(kind)} is already on this PC.");
        var parts = new List<DownloadPart>();
        foreach (var d in wanted)
        {
            if (!d.FromGitHub)
            {
                var listed = listings.TryGetValue(d.Repo, out var files) ? files.FirstOrDefault(f => f.Path.Equals(d.SourcePath, StringComparison.Ordinal)) : null;
                if (listed is null)
                    throw new DownloadRefusedException($"{d.FileName} is no longer on Hugging Face ({d.Repo}), so {VideoKinds.TitleOf(kind)} can’t be downloaded.");
                if (listed.Size != d.Bytes || listed.Sha256 is null ||
                    !string.Equals(listed.Sha256.Replace("sha256:", "", StringComparison.OrdinalIgnoreCase), d.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new DownloadRefusedException($"{d.FileName} has changed on Hugging Face since DOG.ai was made ({d.Repo}), so it isn’t downloaded. DOG.ai downloads only the file it was tried with.");
            }
            parts.Add(new DownloadPart
            {
                Url = d.Url ?? HuggingFaceClient.ResolveUrl(d.Repo, d.SourcePath),
                FileName = d.PartName,
                Size = d.Bytes,
                Sha256 = d.Sha256,
            });
        }
        return new DownloadJob
        {
            Repo = wanted[0].Repo,
            Title = TitleOf(kind),
            UseCase = VideoDownloads.UseCase,
            Folder = root,
            Parts = parts,
        };
    }

    /// <summary>The Hugging Face repositories whose file lists <see cref="Build"/> needs for these files.</summary>
    public static IReadOnlyList<string> ReposFor(IEnumerable<VideoFileRole> roles) => ReposFor(VideoModelKind.Wan22Ti2v5B, roles);

    public static IReadOnlyList<string> ReposFor(VideoModelKind kind, IEnumerable<VideoFileRole> roles) =>
        [.. VideoDownloads.FilesOf(kind).Where(d => roles.Contains(d.Role) && !d.FromGitHub).Select(d => d.Repo).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The download list's title of a kind's job. The 5B's is <see cref="JobTitle"/>, as it was before there were kinds.</summary>
    public static string TitleOf(VideoModelKind kind) => VideoKindDownloads.JobTitleOf(kind);

    /// <summary>
    /// Which kind a video job in the list is for, by its title. A job with any other title (one saved before M37) is
    /// the 5B's: it was the only video model then.
    /// </summary>
    public static VideoModelKind KindOf(DownloadJob job) =>
        VideoKinds.Known.FirstOrDefault(k => string.Equals(job.Title, TitleOf(k.Kind), StringComparison.Ordinal))?.Kind ?? VideoModelKind.Wan22Ti2v5B;

    /// <summary>The 5B's download in the list that has not finished (queued, running, paused or failed), or null.</summary>
    public static DownloadJob? Unfinished(IEnumerable<DownloadJob> jobs, string? root) => Unfinished(jobs, root, VideoModelKind.Wan22Ti2v5B);

    /// <summary>The kind's own download in the list that has not finished, or null: one set's row never shows the other's progress.</summary>
    public static DownloadJob? Unfinished(IEnumerable<DownloadJob> jobs, string? root, VideoModelKind kind) =>
        root is null ? null : jobs.LastOrDefault(j => IsVideo(j, root) && j.Status != DownloadStatus.Done && KindOf(j) == kind);

    /// <summary>
    /// True while any video model's download is in the list and not finished. No set is deleted meanwhile: one set's
    /// download may be bringing the file both share, which is not on disk under its own name yet.
    /// </summary>
    public static bool AnyUnfinished(IEnumerable<DownloadJob> jobs, string? root) =>
        root is not null && jobs.Any(j => IsVideo(j, root) && j.Status != DownloadStatus.Done);

    /// <summary>The kind's finished or failed downloads in the list, which a new download of the set replaces.</summary>
    public static IReadOnlyList<DownloadJob> Over(IEnumerable<DownloadJob> jobs, string? root, VideoModelKind kind) =>
        root is null ? [] : [.. jobs.Where(j => IsVideo(j, root) && j.Status is DownloadStatus.Done or DownloadStatus.Failed && KindOf(j) == kind)];

    private static bool IsVideo(DownloadJob job, string root) => job.UseCase == VideoDownloads.UseCase && SameFolder(job.Folder, root);

    /// <summary>
    /// The files a video download in the list is still bringing into <paramref name="root"/> (queued, running, paused or
    /// being checked). A failed one brings nothing until it is tried again: its files count as missing.
    /// </summary>
    public static IReadOnlyList<VideoFileRole> Arriving(IEnumerable<DownloadJob> jobs, string? root) => Arriving(jobs, root, VideoModelKind.Wan22Ti2v5B);

    /// <summary>
    /// The same for any kind, by the files' names across every video download in the list: a file two sets share
    /// (the text encoder) is arriving for both, whichever set's download brings it, so the other's leaves it out.
    /// </summary>
    public static IReadOnlyList<VideoFileRole> Arriving(IEnumerable<DownloadJob> jobs, string? root, VideoModelKind kind)
    {
        if (root is null) return [];
        var names = jobs.Where(j => j.UseCase == VideoDownloads.UseCase && j.Status is not (DownloadStatus.Done or DownloadStatus.Failed) && SameFolder(j.Folder, root))
            .SelectMany(j => j.Parts.Where(p => !p.Done).Select(p => p.FileName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. VideoDownloads.FilesOf(kind).Where(d => names.Contains(d.PartName)).Select(d => d.Role)];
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
