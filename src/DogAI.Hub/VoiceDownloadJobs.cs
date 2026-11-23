using DogAI.Core.Models;
using DogAI.Core.Voice;

namespace DogAI.Hub;

/// <summary>
/// The download of a voice whose files are pinned (M30 step 3, Chatterbox Turbo): exactly those files of its Hugging
/// Face repository, compared first with what the repository publishes, so a file that changed there is refused before
/// anything is fetched, and each checked again against its pinned SHA-256 before it is moved into place.
/// </summary>
public static class VoiceDownloadJobs
{
    /// <param name="voiceFolder">The voice folder; the files go into its subfolder named <see cref="VoiceDownload.Target"/>.</param>
    /// <param name="listing">The repository's file list (<see cref="HuggingFaceClient.FilesAsync"/>).</param>
    /// <exception cref="DownloadRefusedException">A file is not there in the form pinned, in words for the owner.</exception>
    public static DownloadJob Pinned(VoiceDownload d, string voiceFolder, IReadOnlyList<RemoteFile> listing, string useCase)
    {
        if (d.Pinned is not { Count: > 0 } pins) throw new ArgumentException("Not a voice with pinned files.", nameof(d));
        var parts = new List<DownloadPart>();
        foreach (var pin in pins)
        {
            var listed = listing.FirstOrDefault(f => f.Path.Equals(pin.Name, StringComparison.Ordinal))
                         ?? throw new DownloadRefusedException($"{pin.Name} is no longer on Hugging Face ({d.Repo}), so {d.Title} cannot be downloaded.");
            if (listed.Size != pin.Bytes || listed.Sha256 is null ||
                !string.Equals(listed.Sha256.Replace("sha256:", "", StringComparison.OrdinalIgnoreCase), pin.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new DownloadRefusedException($"{pin.Name} has changed on Hugging Face since DOG.ai was made ({d.Repo}), so it is not downloaded: DOG.ai downloads only the file it was tried with.");
            parts.Add(new DownloadPart
            {
                Url = HuggingFaceClient.ResolveUrl(d.Repo, pin.Name),
                FileName = pin.Name,
                Size = pin.Bytes,
                Sha256 = pin.Sha256,
            });
        }
        return new DownloadJob
        {
            Repo = d.Repo,
            Title = d.Title,
            UseCase = useCase,
            Folder = Path.Combine(voiceFolder, d.Target),
            Parts = parts,
        };
    }
}
