using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Hub;

/// <summary>
/// The download of one recommended image model (Get models › Pictures) into its folder inside the image models folder.
/// A download with a pin (M35 step 3: the Anima checkpoints) is refused unless its repository still lists the very file
/// DOG.ai was tried with (size and SHA-256), and what arrives is checked against the pin; one without takes the checksum
/// the repository publishes at the time, as before M35.
/// </summary>
public static class ImageDownloadJobs
{
    /// <summary>The job for <paramref name="download"/>, from its repository's file list. Throws <see cref="DownloadRefusedException"/> in words for the owner.</summary>
    public static DownloadJob Build(string imageRoot, ImageDownload download, IReadOnlyList<RemoteFile> files)
    {
        if (files.FirstOrDefault(f => f.Path.Equals(download.File, StringComparison.Ordinal)) is not { } listed)
            throw new DownloadRefusedException($"{download.Title} is no longer on Hugging Face in the expected form.");
        if (download.Sha256 is { } pin)
        {
            var sha = listed.Sha256?.Replace("sha256:", "", StringComparison.OrdinalIgnoreCase);
            if (listed.Size != download.Bytes || !string.Equals(sha, pin, StringComparison.OrdinalIgnoreCase))
                throw new DownloadRefusedException($"{download.Title} has changed on Hugging Face since DOG.ai was made ({download.Repo}), so it isn’t downloaded. DOG.ai downloads only the file it was tried with.");
        }
        return new DownloadJob
        {
            Repo = download.Repo,
            Title = download.Title,
            UseCase = ImageDownloads.UseCase,
            Folder = Path.Combine(imageRoot, download.Folder),
            Parts =
            [
                new DownloadPart
                {
                    Url = HuggingFaceClient.ResolveUrl(download.Repo, listed.Path),
                    FileName = download.SaveAs,
                    Size = download.Sha256 is null ? listed.Size : download.Bytes,
                    Sha256 = download.Sha256 ?? listed.Sha256,
                },
            ],
        };
    }
}
