using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Search;
using DogAI.Core.Text;
using DogAI.Core.Video;
using DogAI.Engine.Video;
using DogAI.Hub;

namespace DogAI.Tests;

/// <summary>
/// M37 step 3: the second video model and the video LoRA folder in the Models section. What a set of files is
/// judged by (the text encoder both models share never makes the other set "partly here"), the download job of each
/// model, the fit lines, the LoRAs part's notes and words, and the screens' own rules read from their source.
/// </summary>
public partial class VideoKindTests
{
    private const long MiB = 1L << 20;

    private VideoLook LookAt(VideoModelKind kind, IReadOnlyList<VideoDownload>? set = null, IReadOnlyCollection<VideoFileRole>? arriving = null) =>
        set is null ? VideoLibrary.Look(Video, kind, arriving) : VideoLibrary.Look(Video, kind, set, arriving);

    // ---- A set is its own files ----

    [Fact]
    public void A_set_is_judged_by_its_own_files_so_the_shared_text_encoder_never_makes_the_other_set_partly_here()
    {
        // Only the 5B is here (every PC before M37): the 14B is "not on this PC", although the encoder it would use is.
        WriteFiveB();
        var fiveB = LookAt(VideoModelKind.Wan22Ti2v5B);
        Assert.Equal(("ready", true), (fiveB.State, fiveB.AnyThere));
        Assert.All(fiveB.Files, f => Assert.False(f.Lent));
        Assert.Empty(fiveB.Stays);
        Assert.Null(VideoKindDownloads.StaysLine(fiveB));
        var kind = LookAt(VideoModelKind.Wan22I2vA14B);
        var encoder = kind.Files.Single(f => f.Role == VideoFileRole.TextEncoder);
        Assert.Equal((VideoFileStatus.Ready, true), (encoder.Status, encoder.Lent));
        Assert.Equal(("none", false, false, 0L), (kind.State, kind.AnyThere, kind.Ready, kind.BytesThere));
        Assert.Equal([VideoFileRole.Model, VideoFileRole.HighNoiseModel, VideoFileRole.FastDecoder], kind.ToDownload);
        Assert.Equal("Download", VideoKindDownloads.DownloadLabel(kind));
        Assert.Equal("Not on this PC.", VideoKindDownloads.StateLine(kind));
        Assert.Equal("This model reads sentences with the text encoder Wan 2.2 TI2V-5B uses (5.6 GB). That file is already on this PC.", VideoKindDownloads.SharedLine(Kind, kind));

        // Both here: each set lends the encoder to the other, so deleting either keeps it, and says so.
        var set = WriteKindFiles();
        kind = LookAt(VideoModelKind.Wan22I2vA14B, set);
        fiveB = LookAt(VideoModelKind.Wan22Ti2v5B);
        Assert.True(kind.Ready && fiveB.Ready);
        Assert.Equal([VideoFileRole.TextEncoder], kind.Stays.Select(f => f.Role));
        Assert.Equal([VideoFileRole.TextEncoder], fiveB.Stays.Select(f => f.Role));
        Assert.Equal(3, kind.Own.Count);
        Assert.Equal(kind.Files.Where(f => f.Role != VideoFileRole.TextEncoder).Sum(f => f.Size), kind.BytesThere);
        Assert.Equal("The text encoder stays, because Wan 2.2 TI2V-5B uses it too.", VideoKindDownloads.StaysLine(kind));
        Assert.Equal("The text encoder stays, because Wan 2.2 I2V 14B uses it too.", VideoKindDownloads.StaysLine(fiveB));
        Assert.Equal("Wan 2.2 TI2V-5B uses this file too, so it stays when this model is deleted.", VideoKindDownloads.LentLine(kind.Files.Single(f => f.Lent)));
        Assert.Null(VideoKindDownloads.LentLine(kind.Files[0]));
        Assert.Equal("Ready: all four files are here and are the right ones.", VideoKindDownloads.StateLine(kind));
        Assert.Equal("Ready: all four files are here and are the right ones.", VideoKindDownloads.StateLine(fiveB));

        // The 5B deleted, the 14B kept: the 5B's set is "not on this PC" (not "one of four here"), and the encoder is the 14B's own now.
        Assert.Null(VideoLibrary.DeleteModel(Video));
        fiveB = LookAt(VideoModelKind.Wan22Ti2v5B);
        Assert.Equal(("none", false, 0L), (fiveB.State, fiveB.AnyThere, fiveB.BytesThere));
        Assert.Equal(3, fiveB.ToDownload.Count);
        kind = LookAt(VideoModelKind.Wan22I2vA14B, set);
        Assert.True(kind.Ready);
        Assert.Empty(kind.Stays);
        Assert.Equal(kind.Files.Sum(f => f.Size), kind.BytesThere);

        // A part of the 14B missing: the label and the state line count what is this set's.
        File.Delete(PathOf(Kind.File(VideoFileRole.FastDecoder)));
        kind = LookAt(VideoModelKind.Wan22I2vA14B, set);
        Assert.Equal("incomplete", kind.State);
        Assert.Equal("Download the missing file", VideoKindDownloads.DownloadLabel(kind));
        Assert.Equal("Not complete: the fast decoder is missing or not the right file.", VideoKindDownloads.StateLine(kind));
        // Two missing: the number comes before "missing" (the owner's wording, 2026-12-10; the picture sets' button too).
        File.Delete(PathOf(Kind.File(VideoFileRole.HighNoiseModel)));
        Assert.Equal("Download the 2 missing files", VideoKindDownloads.DownloadLabel(LookAt(VideoModelKind.Wan22I2vA14B, set)));

        // The encoder alone (neither model's own files): it is whichever set's, so either Delete takes it.
        Assert.Null(VideoLibrary.DeleteModel(Video, VideoModelKind.Wan22I2vA14B));
        VideoModelsTests.WriteUmt5(PathOf(Kind.File(VideoFileRole.TextEncoder)));
        Assert.Equal(("incomplete", true), (LookAt(VideoModelKind.Wan22Ti2v5B).State, LookAt(VideoModelKind.Wan22Ti2v5B).AnyThere));
        Assert.Equal("incomplete", LookAt(VideoModelKind.Wan22I2vA14B).State);
        Assert.Null(VideoLibrary.DeleteModel(Video));
        Assert.False(File.Exists(PathOf(Kind.File(VideoFileRole.TextEncoder))));
    }

    // ---- The download job of each model ----

    private static Dictionary<string, IReadOnlyList<RemoteFile>> ListingsOf(VideoModelKind kind, Func<VideoDownload, RemoteFile?>? change = null) =>
        VideoDownloads.FilesOf(kind).Where(d => !d.FromGitHub).GroupBy(d => d.Repo).ToDictionary(g => g.Key,
            g => (IReadOnlyList<RemoteFile>)[.. g.Select(d => change?.Invoke(d) ?? new RemoteFile(d.SourcePath, d.Bytes, d.Sha256)), new RemoteFile("README.md", 100, null)],
            StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Each_video_model_has_one_pinned_download_job_of_its_own()
    {
        const string root = @"D:\m\video";
        var all = Kind.Files.Select(f => f.Role).ToList();
        var job = VideoDownloadJobs.Build(root, VideoModelKind.Wan22I2vA14B, all, ListingsOf(VideoModelKind.Wan22I2vA14B));
        Assert.Equal(("Wan 2.2 I2V 14B (video)", VideoDownloads.UseCase, root), (job.Title, job.UseCase, job.Folder));
        // In the kind's order, the low-noise model first (the job's main file), every part with its pin.
        Assert.Equal(Kind.Files.Select(f => f.PartName), job.Parts.Select(p => p.FileName));
        Assert.Equal(Kind.Files.Select(f => f.Sha256), job.Parts.Select(p => p.Sha256));
        Assert.Equal(Kind.Files.Select(f => f.Bytes), job.Parts.Select(p => p.Size));
        Assert.All(job.Parts, p => Assert.Matches("^[0-9a-f]{64}$", p.Sha256!));
        Assert.Equal(HuggingFaceClient.ResolveUrl(VideoKinds.DistilledRepo, "low_noise_260412/" + VideoKinds.LowNoiseFile), job.Parts[0].Url);
        Assert.Equal(HuggingFaceClient.ResolveUrl(VideoKinds.DistilledRepo, "high_noise_260412/" + VideoKinds.HighNoiseFile), job.Parts[1].Url);
        Assert.Equal($"https://raw.githubusercontent.com/madebyollin/taehv/{VideoKinds.Taew21Commit}/safetensors/taew2_1.safetensors", job.Parts[3].Url);
        Assert.Equal([VideoKinds.DistilledRepo, "city96/umt5-xxl-encoder-gguf"], VideoDownloadJobs.ReposFor(VideoModelKind.Wan22I2vA14B, all));
        Assert.Equal(VideoModelKind.Wan22I2vA14B, VideoDownloadJobs.KindOf(job));

        // With the 5B here the encoder is not asked for: three files, 18 GB.
        var three = VideoDownloadJobs.Build(root, VideoModelKind.Wan22I2vA14B, [VideoFileRole.Model, VideoFileRole.HighNoiseModel, VideoFileRole.FastDecoder], ListingsOf(VideoModelKind.Wan22I2vA14B));
        Assert.Equal(Kind.Own.Select(f => f.PartName), three.Parts.Select(p => p.FileName));
        Assert.Equal(Kind.OwnBytes, three.TotalBytes);
        Assert.Equal([VideoKinds.DistilledRepo], VideoDownloadJobs.ReposFor(VideoModelKind.Wan22I2vA14B, [VideoFileRole.Model, VideoFileRole.HighNoiseModel, VideoFileRole.FastDecoder]));

        // A file that changed on Hugging Face, or is gone, is refused before anything is fetched.
        var high = Kind.File(VideoFileRole.HighNoiseModel);
        Assert.Throws<DownloadRefusedException>(() => VideoDownloadJobs.Build(root, VideoModelKind.Wan22I2vA14B, all,
            ListingsOf(VideoModelKind.Wan22I2vA14B, d => d == high ? new RemoteFile(d.SourcePath, d.Bytes, new string('0', 64)) : null)));
        Assert.Throws<DownloadRefusedException>(() => VideoDownloadJobs.Build(root, VideoModelKind.Wan22I2vA14B, all,
            ListingsOf(VideoModelKind.Wan22I2vA14B, d => d == high ? new RemoteFile("elsewhere/" + d.FileName, d.Bytes, d.Sha256) : null)));
        Assert.Throws<DownloadRefusedException>(() => VideoDownloadJobs.Build(root, VideoModelKind.Wan22I2vA14B, [], ListingsOf(VideoModelKind.Wan22I2vA14B)));

        // The 5B's job is the one it always was, under the title a job saved before M37 has.
        var fiveB = VideoDownloadJobs.Build(root, [.. VideoDownloads.Wan22.Select(d => d.Role)], ListingsOf(VideoModelKind.Wan22Ti2v5B));
        Assert.Equal((VideoDownloadJobs.JobTitle, "Wan 2.2 TI2V-5B (video)"), (fiveB.Title, VideoDownloadJobs.TitleOf(VideoModelKind.Wan22Ti2v5B)));
        Assert.Equal(VideoDownloads.Wan22.Select(d => d.PartName), fiveB.Parts.Select(p => p.FileName));
        Assert.Equal(VideoModelKind.Wan22Ti2v5B, VideoDownloadJobs.KindOf(fiveB));
    }

    [Fact]
    public void One_sets_row_never_shows_the_others_download_and_the_shared_file_is_brought_once()
    {
        var root = Video;
        var fiveB = VideoDownloadJobs.Build(root, [.. VideoDownloads.Wan22.Select(d => d.Role)], ListingsOf(VideoModelKind.Wan22Ti2v5B));
        fiveB.Status = DownloadStatus.Running;
        // A job saved before M37 (any title that is no kind's) reads as the 5B's.
        var old = new DownloadJob { Repo = "x", Title = "The video model", UseCase = VideoDownloads.UseCase, Folder = root, Parts = [.. fiveB.Parts], Status = DownloadStatus.Paused };
        Assert.Equal(VideoModelKind.Wan22Ti2v5B, VideoDownloadJobs.KindOf(old));
        Assert.Same(old, VideoDownloadJobs.Unfinished([old], root));

        Assert.Same(fiveB, VideoDownloadJobs.Unfinished([fiveB], root, VideoModelKind.Wan22Ti2v5B));
        Assert.Null(VideoDownloadJobs.Unfinished([fiveB], root, VideoModelKind.Wan22I2vA14B));
        Assert.True(VideoDownloadJobs.AnyUnfinished([fiveB], root));
        Assert.False(VideoDownloadJobs.AnyUnfinished([fiveB], Path.Combine(_root, "elsewhere")));
        Assert.False(VideoDownloadJobs.AnyUnfinished([fiveB], null));

        // The 5B's download is bringing the text encoder: it is arriving for the 14B too, so the 14B's job leaves it out.
        Assert.Equal([VideoFileRole.TextEncoder], VideoDownloadJobs.Arriving([fiveB], root, VideoModelKind.Wan22I2vA14B));
        var look = LookAt(VideoModelKind.Wan22I2vA14B, arriving: VideoDownloadJobs.Arriving([fiveB], root, VideoModelKind.Wan22I2vA14B));
        Assert.Equal([VideoFileRole.Model, VideoFileRole.HighNoiseModel, VideoFileRole.FastDecoder], look.ToDownload);
        Assert.Equal("This model reads sentences with the text encoder Wan 2.2 TI2V-5B uses (5.6 GB). That file is being downloaded.", VideoKindDownloads.SharedLine(Kind, look));
        var kind = VideoDownloadJobs.Build(root, VideoModelKind.Wan22I2vA14B, look.ToDownload, ListingsOf(VideoModelKind.Wan22I2vA14B));
        Assert.DoesNotContain(kind.Parts, p => fiveB.Parts.Any(o => string.Equals(o.FileName, p.FileName, StringComparison.OrdinalIgnoreCase)));
        kind.Status = DownloadStatus.Queued;
        Assert.Same(kind, VideoDownloadJobs.Unfinished([fiveB, kind], root, VideoModelKind.Wan22I2vA14B));
        Assert.Same(fiveB, VideoDownloadJobs.Unfinished([fiveB, kind], root));
        // The other way round: the 14B's download brings the encoder, and the 5B's look says it is arriving.
        var whole = VideoDownloadJobs.Build(root, VideoModelKind.Wan22I2vA14B, [.. Kind.Files.Select(f => f.Role)], ListingsOf(VideoModelKind.Wan22I2vA14B));
        whole.Status = DownloadStatus.Running;
        Assert.Equal([VideoFileRole.TextEncoder], VideoDownloadJobs.Arriving([whole], root));
        Assert.Equal(4, VideoDownloadJobs.Arriving([whole], root, VideoModelKind.Wan22I2vA14B).Count);

        // What a new download of a set replaces in the list is that set's own finished or failed jobs.
        fiveB.Status = DownloadStatus.Done;
        kind.Status = DownloadStatus.Failed;
        Assert.Equal([fiveB], VideoDownloadJobs.Over([fiveB, kind], root, VideoModelKind.Wan22Ti2v5B));
        Assert.Equal([kind], VideoDownloadJobs.Over([fiveB, kind], root, VideoModelKind.Wan22I2vA14B));
        Assert.True(VideoDownloadJobs.AnyUnfinished([fiveB, kind], root)); // a failed one still holds Delete back
        kind.Status = DownloadStatus.Done;
        Assert.False(VideoDownloadJobs.AnyUnfinished([fiveB, kind], root));
    }

    // ---- Fit ----

    [Fact]
    public void The_kind_is_offered_by_the_card_with_the_coordinators_own_rule_and_says_what_a_clip_needs()
    {
        Assert.True(VideoKindDownloads.Offered(Kind, 24_564 * MiB));
        Assert.False(VideoKindDownloads.Offered(Kind, 16_376 * MiB)); // a 16 GB card, as it reports itself: never 15.5 GB free (the owner, 2026-12-11)
        Assert.True(VideoKindDownloads.Offered(Kind, 17_400 * MiB));
        Assert.False(VideoKindDownloads.Offered(Kind, 12_282 * MiB));
        Assert.False(VideoKindDownloads.Offered(Kind, null));
        // One function for the page and for the refusal before anything is moved.
        Assert.True(!Kind.Memory.CardCanMake(16_376 * MiB) && Kind.Memory.CardCanMake(17_400 * MiB) && !Kind.Memory.CardCanMake(17_400 * MiB, loras: true));
        Assert.True(Kind.Memory.CardCanMake(20_470 * MiB, loras: true));
        Assert.True(Kind.Memory.CardCanMake(null));
        Assert.Contains("!memory.CardCanMake(before.TotalBytes, withLoras)", File.ReadAllText(Path.Combine(SolutionRoot(), "src", "DogAI.Core", "Images", "CardCoordinator.cs")));

        var whole = VideoKindDownloads.FitText(Kind, 24_564 * MiB);
        Assert.Equal("Fits this PC. A clip needs about 15.5 GB of graphics memory free, 17.0 GB with a LoRA, and this card has 24.0 GB. " +
                     "A clip also needs about 21.0 GB of free memory (RAM), 25.0 GB with a LoRA pair. DOG.ai sets the chat model aside while a clip is made.", whole);
        Assert.False(VideoKindDownloads.IsUntriedCard(Kind, 24_564 * MiB));
        var twenty = VideoKindDownloads.FitText(Kind, 20_470 * MiB);
        Assert.StartsWith("Fits this PC. This card has 20.0 GB, and a clip needs about 15.5 GB of it free, 17.0 GB with a LoRA.", twenty);
        Assert.EndsWith(VideoKindDownloads.Untried, twenty);
        Assert.Equal("Requires a graphics card with more than 16 GB. This one has 16.0 GB.", VideoKindDownloads.FitText(Kind, 16_376 * MiB));
        var sixteen = VideoKindDownloads.FitText(Kind, 17_400 * MiB);
        Assert.StartsWith("Fits this PC for clips without a LoRA. This card has 17.0 GB.", sixteen);
        Assert.Contains("17.0 GB with a LoRA, which this card doesn’t have", sixteen);
        Assert.Contains("21.0 GB of free memory (RAM)", sixteen);
        Assert.EndsWith(VideoKindDownloads.Untried, sixteen);
        Assert.Contains("hasn’t been tried with this model on a graphics card of this size", VideoKindDownloads.Untried);
        Assert.Equal("Requires a graphics card with more than 16 GB. This one has 12.0 GB.", VideoKindDownloads.FitText(Kind, 12_282 * MiB));
        Assert.StartsWith("Requires an NVIDIA graphics card with more than 16 GB. No graphics card was found", VideoKindDownloads.FitText(Kind, null));

        // The memory a clip needs is a fact beside the download; a PC that has less in all is warned, visibly.
        Assert.Equal("A clip needs about 21.0 GB of free memory (RAM), and this PC has 15.8 GB in all. This model can’t make a clip on this PC.",
            VideoKindDownloads.RamWarning(Kind, 16_200 * MiB));
        Assert.Null(VideoKindDownloads.RamWarning(Kind, 32_600 * MiB));
        Assert.Null(VideoKindDownloads.RamWarning(Kind, null));
    }

    [Fact]
    public void The_set_says_what_it_is_its_size_its_licences_and_whose_copy_the_model_files_are()
    {
        Assert.Equal("Wan 2.2 I2V 14B (four-step)", Kind.SetTitle);
        Assert.Equal("Wan 2.2 I2V 14B", Kind.Title); // refusals and sentences keep the plain title
        Assert.Equal(Kind.SetTitle, VideoKindDownloads.TitleOf(VideoModelKind.Wan22I2vA14B));
        Assert.Equal(VideoDownloads.Title, VideoKindDownloads.TitleOf(VideoModelKind.Wan22Ti2v5B));
        Assert.Equal("3 files · 18.0 GB · Apache 2.0 and MIT", VideoKindDownloads.SizeLine(Kind));
        Assert.Equal("Apache 2.0 and MIT", VideoKindDownloads.Licences(VideoDownloads.Wan22));
        Assert.Contains("a third party’s GGUF copy", Kind.Source);
        Assert.Contains("checksum", Kind.Source);
        Assert.Contains("Apache 2.0", Kind.Makers);
        Assert.Contains("MIT", Kind.Makers);
        Assert.EndsWith("DOG.ai downloads that file too.", VideoKindDownloads.SharedLine(Kind, null));
        Assert.Equal("Draws the clip’s first 2 steps.", VideoKindDownloads.AboutOf(VideoFileRole.HighNoiseModel, VideoModelKind.Wan22I2vA14B));
        Assert.Equal("Draws the clip’s last 2 steps.", VideoKindDownloads.AboutOf(VideoFileRole.Model, VideoModelKind.Wan22I2vA14B));
        Assert.Equal(VideoDownloads.AboutOf(VideoFileRole.Model), VideoKindDownloads.AboutOf(VideoFileRole.Model, VideoModelKind.Wan22Ti2v5B));
        Assert.Equal(["Wan 2.2 TI2V-5B"], VideoKindDownloads.AlsoUsedBy(Kind.File(VideoFileRole.TextEncoder), VideoModelKind.Wan22I2vA14B));
        Assert.Empty(VideoKindDownloads.AlsoUsedBy(Kind.File(VideoFileRole.FastDecoder), VideoModelKind.Wan22I2vA14B));
    }

    // ---- Places ----

    [Fact]
    public void On_this_pc_video_has_two_parts_with_addresses_of_their_own()
    {
        Assert.Equal([("models", "Models"), ("loras", "LoRAs")], ModelsPlaces.VideoParts);
        Assert.Equal("models/video", ModelsPlaces.Address(ModelsPlaces.Video));
        Assert.Equal("models/video", ModelsPlaces.Address(ModelsPlaces.Video, ModelsPlaces.VideoModels));
        Assert.Equal("models/video/loras", ModelsPlaces.Address(ModelsPlaces.Video, ModelsPlaces.Loras));
        Assert.Equal("models/video/loras", ModelsPlaces.Address(ModelsPlaces.Video, "LORAS"));
        Assert.Equal("models/video", ModelsPlaces.Address(ModelsPlaces.Video, ModelsPlaces.Tags)); // a pictures part means nothing here
        Assert.Equal(ModelsPlaces.VideoModels, ModelsPlaces.VideoPart(null));
        Assert.Equal(ModelsPlaces.VideoModels, ModelsPlaces.VideoPart("nonsense"));
        Assert.Equal(ModelsPlaces.Loras, ModelsPlaces.VideoPart("Loras"));
        Assert.Equal(ModelsPlaces.VideoLorasName, ModelsPlaces.Name(ModelsPlaces.Video, ModelsPlaces.Loras));
        Assert.Equal(ModelsPlaces.VideoName, ModelsPlaces.Name(ModelsPlaces.Video, ModelsPlaces.VideoModels));
        // Pictures' own parts are as they were.
        Assert.Equal("models/pictures/loras", ModelsPlaces.Address(ModelsPlaces.Pictures, ModelsPlaces.Loras));
        Assert.Equal(ModelsPlaces.LorasName, ModelsPlaces.Name(ModelsPlaces.Pictures, ModelsPlaces.Loras));
        // Ctrl+K finds the new part.
        var jump = Assert.Single(QuickJump.Screens, s => s.Route == "models/video/loras");
        Assert.Equal(ModelsPlaces.VideoLorasName, jump.Title);
    }

    // ---- The LoRAs part ----

    [Theory]
    [InlineData("Kestrel-HighNoise.safetensors", "Kestrel")]
    [InlineData("madeup/Lanternlight_high_noise.safetensors", "Lanternlight")]
    [InlineData("Lanternlight_low_noise.safetensors", "Lanternlight")]
    [InlineData("pair-high.safetensors", "pair")]
    [InlineData("wan22_high_sway_v2.safetensors", "wan22_sway_v2")]
    [InlineData("HighNoise Saltmere drift.safetensors", "Saltmere drift")]
    [InlineData("lownoise.fernwick.safetensors", "fernwick")]
    [InlineData("high.safetensors", "high")]
    [InlineData("Highland walk.safetensors", "Highland walk")]
    public void A_pair_is_called_by_the_name_its_two_files_share(string file, string name)
    {
        Assert.Equal(name, VideoLoraPairs.SharedName(file));
        // The two halves of a pair come out the same, whichever is asked.
        Assert.Equal(VideoLoraPairs.SharedName("a/Kestrel-HighNoise.safetensors"), VideoLoraPairs.SharedName("a/Kestrel-LowNoise.safetensors"));
    }

    [Fact]
    public async Task A_pairs_name_star_group_words_and_strength_are_one_and_stay_when_a_files_role_changes()
    {
        MadeUpVideoLora.Write(Path.Combine(Loras, "Kestrel-HighNoise.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Kestrel-LowNoise.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Saltmere drift.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);
        var store = new MemoryDocumentStore();
        var catalog = new VideoLoraCatalog(store);
        await catalog.LoadAsync();
        var files = VideoLoraLibrary.Look(Video);
        var pair = VideoLoraPairs.Match(files, catalog.NoteFor).Single(i => i.IsPair);
        Assert.Equal(("Kestrel-HighNoise.safetensors", "Kestrel-LowNoise.safetensors"), (pair.File.Path, pair.Low!.Path));
        Assert.Equal("Kestrel", catalog.NameOf(pair));

        await catalog.SetItemAsync(pair, " Kestrel glide ", "Motion", "kestrel glide, slow wingbeat", 0.8);
        await catalog.SetStarAsync(pair, true);
        foreach (var path in new[] { pair.File.Path, pair.Low.Path })
            Assert.Equal(("Kestrel glide", true, "Motion", "kestrel glide, slow wingbeat", 0.8), (catalog.NoteFor(path).Name, catalog.NoteFor(path).Starred, catalog.NoteFor(path).Group, catalog.NoteFor(path).Words, catalog.NoteFor(path).Strength));
        var note = catalog.NoteFor(pair);
        Assert.Equal(("Kestrel glide", true, "Motion", 0.8), (note.Name, note.Starred, note.Group, note.Strength));
        Assert.Equal("Kestrel glide", catalog.NameOf(pair));
        Assert.Equal(["Motion"], catalog.OwnGroups);
        // An existing group's spelling wins over case, and a strength of 1 is "none set".
        var single = VideoLoraPairs.Match(files, catalog.NoteFor).Single(i => !i.IsPair);
        await catalog.SetItemAsync(single, null, "motion", null, 1);
        Assert.Equal(("Motion", null), (catalog.NoteFor(single).Group, catalog.NoteFor(single).Strength));
        Assert.Equal("Saltmere drift", catalog.NameOf(single));

        // The owner says the "high" file is for the low-noise model: the pair parts, and each half still has the name.
        await catalog.SetRoleAsync(pair.File.Path, VideoLoraRole.Low);
        var parted = VideoLoraPairs.Match(files, catalog.NoteFor).Where(i => i.Path.StartsWith("Kestrel", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, parted.Count);
        Assert.All(parted, i => Assert.True(i.HalfOnly));
        Assert.All(parted, i => Assert.Equal("Kestrel glide", catalog.NameOf(i)));
        // And the other file for the high-noise model: a pair again, listed by the other file, with everything it had.
        await catalog.SetRoleAsync(pair.Low.Path, VideoLoraRole.High);
        var swapped = VideoLoraPairs.Match(files, catalog.NoteFor).Single(i => i.IsPair);
        Assert.Equal(("Kestrel-LowNoise.safetensors", "Kestrel-HighNoise.safetensors"), (swapped.File.Path, swapped.Low!.Path));
        Assert.Equal(("Kestrel glide", true, "Motion", 0.8), (catalog.NoteFor(swapped).Name, catalog.NoteFor(swapped).Starred, catalog.NoteFor(swapped).Group, catalog.NoteFor(swapped).Strength));
        // The star comes off both files.
        await catalog.SetStarAsync(swapped, false);
        Assert.False(catalog.NoteFor(swapped.File.Path).Starred || catalog.NoteFor(swapped.Low.Path).Starred);

        // What is refused, in words, before anything is written.
        Assert.NotNull(VideoLoraCatalog.ItemProblem(new string('n', LoraNotes.MaxName + 1), null, null, 1));
        Assert.NotNull(VideoLoraCatalog.ItemProblem(null, new string('g', LoraNotes.MaxGroup + 1), null, 1));
        Assert.Equal("A LoRA’s words can be at most 300 characters.", VideoLoraCatalog.ItemProblem(null, null, new string('w', 301), 1));
        Assert.Equal("A LoRA’s strength must be above 0 and at most 2.", VideoLoraCatalog.ItemProblem(null, null, null, 0));
        Assert.NotNull(VideoLoraCatalog.ItemProblem(null, null, null, 2.5));
        Assert.Null(VideoLoraCatalog.ItemProblem("Kestrel", "Motion", "a, b", 2));
        await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.SetItemAsync(swapped, null, null, null, 3));
        Assert.Equal(0.8, catalog.NoteFor(swapped).Strength);

        // Kept, and back after a restart.
        var again = new VideoLoraCatalog(store);
        await again.LoadAsync();
        Assert.Equal("Kestrel glide", again.NameOf(VideoLoraPairs.Match(files, again.NoteFor).Single(i => i.IsPair)));
    }

    [Fact]
    public void A_loras_row_says_what_it_is_for_how_its_files_are_used_and_warns_where_it_must()
    {
        MadeUpVideoLora.Write(Path.Combine(Loras, "Kestrel-HighNoise.safetensors"), MadeUpVideoLora.Shape.Wan14B, rank: 16, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Kestrel-LowNoise.safetensors"), MadeUpVideoLora.Shape.Wan14B, rank: 16, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "motion", "Saltmere drift.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Lanternlight_high_noise.safetensors"), MadeUpVideoLora.Shape.Wan14B, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Oldharbour sway.safetensors"), MadeUpVideoLora.Shape.Wan21I2v, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Fernwick five.safetensors"), MadeUpVideoLora.Shape.Wan5B, weights: false);
        MadeUpVideoLora.Write(Path.Combine(Loras, "Otherwide.safetensors"), MadeUpVideoLora.Shape.OtherWidth, weights: false);
        var files = VideoLoraLibrary.Look(Video);
        var items = VideoLoraPairs.Match(files).ToDictionary(i => i.Path);
        Assert.Equal(5, items.Count);
        Assert.Single(files, f => !f.Verdict.Usable);

        var pair = items["Kestrel-HighNoise.safetensors"];
        Assert.Equal("Two files, one for each of the two models", VideoLoraWords.UseLine(pair));
        Assert.Equal($"For Wan 2.2 I2V 14B · Two files, one for each of the two models · {Sizes.Gb(pair.File.Size + pair.Low!.Size)} · rank 16 · strength 1",
            VideoLoraWords.Meta(pair, VideoLoraNote.None, null));
        var both = items["motion/Saltmere drift.safetensors"];
        Assert.Equal("One file, used for both models", VideoLoraWords.UseLine(both));
        Assert.EndsWith(" · strength 0.8 · drift, tide", VideoLoraWords.Meta(both, new VideoLoraNote(Strength: 0.8, Words: "drift, tide"), "motion"));
        Assert.Contains(" · motion · ", VideoLoraWords.Meta(both, VideoLoraNote.None, "motion"));

        // One half of a pair with no other half: applied to that model alone, and the row says so in a warning.
        var half = items["Lanternlight_high_noise.safetensors"];
        Assert.True(half.HalfOnly);
        Assert.Equal("One file, used for the high-noise model only", VideoLoraWords.UseLine(half));
        Assert.Equal("This file is for the high-noise model only, and no other half was found for it. DOG.ai applies it to that model alone. To apply it to both, change Used for in Settings.",
            ScreenNames.Plain(VideoLoraWords.HalfOnly(half)));
        Assert.Equal(["Used for", "Settings"], ScreenNames.Names(VideoLoraWords.HalfOnly(half)));

        // Made for Wan 2.1 I2V: usable, with the owner's line always visible.
        var w21 = items["Oldharbour sway.safetensors"];
        Assert.Equal(VideoLoraKind.Wan21I2v, w21.Kind);
        Assert.StartsWith("Made for Wan 2.1 I2V 14B, used with Wan 2.2 I2V 14B", VideoLoraWords.Meta(w21, VideoLoraNote.None, null));
        Assert.Contains("applies only part of it", VideoLoraKinds.AppliedInPart);

        // The 5B has one model: no word about high and low.
        var five = items["Fernwick five.safetensors"];
        Assert.Null(VideoLoraWords.UseLine(five));
        Assert.StartsWith("For Wan 2.2 TI2V-5B · ", VideoLoraWords.Meta(five, VideoLoraNote.None, null));

        // A file's Used for list starts with what its name says.
        Assert.Equal(["By its name (the high-noise model)", "The high-noise model", "The low-noise model", "Both models"], VideoLoraWords.RoleOptions("Kestrel-HighNoise.safetensors").Select(o => o.Title));
        Assert.Equal("By its name (both models)", VideoLoraWords.RoleOptions("Saltmere drift.safetensors")[0].Title);
        Assert.Equal(["", "High", "Low", "Both"], VideoLoraWords.RoleOptions("x.safetensors").Select(o => o.Value));
    }

    // ---- The screens, read from their source ----

    private static string ModelsUi(string file) => File.ReadAllText(Path.Combine(SolutionRoot(), "src", "DogAI.UI", "Components", "Models", file));

    [Fact]
    public void Get_models_video_lists_both_sets_and_the_5bs_ids_are_the_ones_it_had()
    {
        var page = ModelsUi("GetVideoTab.razor");
        Assert.Contains("@Row(VideoModelKind.Wan22Ti2v5B)", page);
        Assert.Contains("@foreach (var k in VideoKinds.InModels)", page);
        // The 5B's ids since M20; a kind's start with its own id.
        foreach (var id in new[] { "video-set", "video-fit", "video-download", "video-installed", "video-not-offered", "video-file-list", "video-download-why", "video-download-again", "video-wrong" })
            Assert.Contains($"\"{id}\"", page);
        Assert.Contains("$\"video-kind-{k.Id}-{part}\"", page);
        // Fit, the memory warning (a Warn, never behind an ⓘ), whose copy the files are, and one job per set.
        Assert.Contains("VideoKindDownloads.FitText(k, CardBytes)", page);
        Assert.Contains("<Warn id=\"@IdOf(kind, \"ram\")\">@ram</Warn>", page);
        Assert.Contains("id=\"@IdOf(kind, \"source\")\">@(source)<span class=\"hint-tail\">", page);
        Assert.Contains("VideoDownloadJobs.Build(_root, kind, roles, listings)", page);
        Assert.Contains("VideoDownloadJobs.Over(Downloads.Jobs, _root, kind)", page);
        Assert.Contains("VideoDownloadJobs.Unfinished(Downloads.Jobs, _root, kind)", page);
        Assert.Contains("VideoKindDownloads.WrongLine(wrong)", page);
        // Only what is missing is asked for.
        Assert.Contains("var roles = look.ToDownload;", page);
    }

    [Fact]
    public void On_this_pc_video_has_both_sets_each_with_delete_and_the_loras_part()
    {
        var tab = ModelsUi("VideoTab.razor");
        Assert.Contains("Items=\"ModelsPlaces.VideoParts\"", tab);
        Assert.Contains("data-part=\"@ModelsPlaces.VideoModels\" hidden=\"@(Part != ModelsPlaces.VideoModels)\"", tab);
        Assert.Contains("data-part=\"@ModelsPlaces.Loras\" hidden=\"@(Part != ModelsPlaces.Loras)\"", tab);
        Assert.Contains("<VideoLorasPart Shown=\"@(Part == ModelsPlaces.Loras)\" />", tab);
        Assert.Contains("<VideoTab Part=\"@VideoPart\" />", File.ReadAllText(Path.Combine(SolutionRoot(), "src", "DogAI.UI", "Pages", "Models.razor")));
        // No set is deleted while any video download is in the list (one may be bringing the shared file) or a clip is made.
        Assert.Contains("Card.IsMakingVideo ? VideoKindDownloads.DeleteWhileMaking", tab);
        Assert.Contains("VideoDownloadJobs.AnyUnfinished(Downloads.Jobs, _root) ? VideoKindDownloads.DeleteWhileDownloading", tab);
        // What stays is said in the confirmation, and a wrong file can be deleted by itself.
        Assert.Contains("VideoKindDownloads.StaysLine(gone)", tab);
        Assert.Contains("data-act=\"delete-wrong\"", tab);
        Assert.Contains("VideoKindDownloads.LentLine(file)", tab);
        Assert.DoesNotContain("the four files", tab);
        foreach (var id in new[] { "video-here", "video-state", "video-files", "video-delete", "video-delete-why" }) Assert.Contains($"\"{id}\"", tab);
        Assert.Contains("$\"video-kind-here-{k.Id}-{part}\"", tab);

        var loras = ModelsUi("VideoLorasPart.razor");
        foreach (var id in new[] { "video-loras", "video-no-lora", "video-loras-find", "video-loras-sort", "video-loras-count", "video-lora-own-name", "video-lora-group", "video-lora-words",
                     "video-lora-strength", "video-lora-partner", "video-lora-save", "video-loras-unusable", "open-video-lora-folder", "video-loras-look-again", "video-lora-delete-confirm",
                     "video-lora-delete-yes", "video-lora-delete-keeps" })
            Assert.Contains($"id=\"{id}\"", loras);
        // A pair is one row with both file names.
        Assert.Contains("<li data-file=\"@item.File.Path\"><b>High-noise model</b> · @item.File.Path</li>", loras);
        Assert.Contains("<li data-file=\"@low.Path\"><b>Low-noise model</b> · @low.Path</li>", loras);
        // The Wan 2.1 line and the half-of-a-pair line are warnings on the row, never behind an ⓘ.
        Assert.Contains("<Warn data-note=\"in-part\">@VideoLoraKinds.AppliedInPart</Warn>", loras);
        Assert.Contains("<Warn data-note=\"half\"><Marked Text=\"@VideoLoraWords.HalfOnly(item)\" /></Warn>", loras);
        // The finder's own rule, and the picture LoRAs' pieces where they fit.
        Assert.Contains("LoraFinder.Shelf(", loras);
        Assert.Contains("<LoraStar ", loras);
        Assert.Contains("<LoraName ", loras);
        // Only a model with two models taking turns has a "Used for" and an other half.
        Assert.Contains("@if (TwoModels(item))", loras);
        // Deleting is refused while a clip is made, takes both files of a pair, and keeps the notes (as a picture LoRA's are kept).
        Assert.Contains("Card.IsMakingVideo ? VideoKindDownloads.DeleteWhileMaking", loras);
        Assert.Contains("FilesOf(item).ToList()", loras);
        Assert.DoesNotContain("ForgetAsync", loras);
        // Nothing here is sent anywhere or chosen for a clip.
        Assert.DoesNotContain("VideoRequest", loras);
        Assert.DoesNotContain("IVideoEngine", loras);
    }
}
