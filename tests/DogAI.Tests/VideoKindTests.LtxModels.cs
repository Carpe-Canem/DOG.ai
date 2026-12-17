using DogAI.Core.Models;
using DogAI.Core.Video;
using DogAI.Engine.Video;
using DogAI.Hub;

namespace DogAI.Tests;

/// <summary>
/// LTX-2.3 in the Models section (M38 step 4): the row in Get models › Video (only the text encoder is downloaded;
/// checkpoints are the owner's), the checkpoints in On this PC › Video with DOG.ai's copy of each, the copier that makes
/// those copies when asked, and the tidying of copies whose checkpoint is gone. Every checkpoint is made up.
/// </summary>
public partial class VideoKindTests
{
    // ---- Which kinds the screens list ----

    [Fact]
    public void The_models_section_and_the_video_page_list_ltx()
    {
        Assert.Equal([VideoKinds.I2vA14B, Ltx], VideoKinds.InModels);
        // The Video page, its missing line and the Animate… buttons go by All: LTX-2.3 joined them in step 5.
        Assert.Equal([VideoKinds.I2vA14B, Ltx], VideoKinds.All);
        Assert.Contains("VideoKinds.InModels.Select(k => k.Kind)", ModelsUi("GetVideoTab.razor"));
        Assert.Contains("VideoKinds.InModels.Select(k => k.Kind)", ModelsUi("VideoTab.razor"));
        // On this PC › Video's "requires a video model" line asks the Video page's own rule (step 5): LTX-2.3 counts only
        // with a checkpoint whose copy is made, so the two screens agree.
        Assert.Contains("private bool AnyReady => _looks.Values.Any(l => VideoReady.CanMake(l, _checkpoints));", ModelsUi("VideoTab.razor"));

        // A download of Gemma is LTX-2.3's by its title, never the 5B's (whose row would show its progress and clear it).
        var job = new DownloadJob { Repo = VideoKinds.GemmaRepo, Title = VideoDownloadJobs.TitleOf(VideoModelKind.Ltx23), UseCase = VideoDownloads.UseCase, Folder = Video,
            Parts = [new DownloadPart { Url = "x", FileName = VideoKinds.Gemma.PartName, Size = VideoKinds.Gemma.Bytes, Sha256 = VideoKinds.Gemma.Sha256 }] };
        Assert.Equal("LTX-2.3 (video)", job.Title);
        Assert.Equal(VideoModelKind.Ltx23, VideoDownloadJobs.KindOf(job));
        Assert.Same(job, VideoDownloadJobs.Unfinished([job], Video, VideoModelKind.Ltx23));
        Assert.Null(VideoDownloadJobs.Unfinished([job], Video, VideoModelKind.Wan22Ti2v5B));
        Assert.Equal([VideoFileRole.TextEncoder], VideoDownloadJobs.Arriving([job], Video, VideoModelKind.Ltx23));
        Assert.Empty(VideoDownloadJobs.Arriving([job], Video, VideoModelKind.Wan22Ti2v5B));
    }

    // ---- The words ----

    [Fact]
    public void Ltxs_fit_line_is_its_own_memory_with_a_lora_not_a_pair()
    {
        var m = Ltx.Memory;
        var whole = VideoKindDownloads.FitText(Ltx, 24_564 * MiB);
        Assert.Equal($"Fits this PC. A clip needs about {Sizes.Gb(m.LeastCardFree)} of graphics memory free, {Sizes.Gb(m.LoraLeastCardFree)} with a LoRA, and this card has 24.0 GB. " +
                     $"A clip also needs about {Sizes.Gb(m.RamNeed)} of free memory (RAM), {Sizes.Gb(m.RamNeed + m.RamFirstLora)} with a LoRA. DOG.ai sets the chat model aside while a clip is made.", whole);
        Assert.Equal("Fits this PC. A clip needs about 13.5 GB of graphics memory free, 14.5 GB with a LoRA, and this card has 24.0 GB. " +
                     "A clip also needs about 33.5 GB of free memory (RAM), 34.5 GB with a LoRA. DOG.ai sets the chat model aside while a clip is made.", whole);
        Assert.DoesNotContain("pair", whole);

        // A 16 GB card is offered LTX-2.3 (13.5 GB free at least), with its own untried line; a 12 GB card is not.
        var sixteen = VideoKindDownloads.FitText(Ltx, 16_376 * MiB);
        Assert.StartsWith("Fits this PC. This card has 16.0 GB, and a clip needs about 13.5 GB of it free, 14.5 GB with a LoRA.", sixteen);
        Assert.EndsWith(Ltx.Untried, sixteen);
        Assert.Contains("about 2½ minutes, and nearly 3 with a LoRA", Ltx.Untried);
        Assert.NotEqual(VideoKindDownloads.Untried, Ltx.Untried);
        Assert.Equal("Requires a graphics card with 16 GB or more. This one has 12.0 GB.", VideoKindDownloads.FitText(Ltx, 12_282 * MiB));
        Assert.StartsWith("Requires an NVIDIA graphics card with 16 GB or more. No graphics card was found", VideoKindDownloads.FitText(Ltx, null));
        // The 14B's line is as it was.
        Assert.Equal("Requires a graphics card with more than 16 GB. This one has 16.0 GB.", VideoKindDownloads.FitText(Kind, 16_376 * MiB));

        // What the row says it is: one file, Gemma's licence, and what goes with every checkpoint.
        Assert.Equal("LTX-2.3 checkpoints", VideoKindDownloads.TitleOf(VideoModelKind.Ltx23));
        Assert.Equal("1 file · 6.9 GB · Gemma Terms of Use", VideoKindDownloads.SizeLine(Ltx));
        Assert.Equal("3 files · 18.0 GB · Apache 2.0 and MIT", VideoKindDownloads.SizeLine(Kind));
        Assert.Contains("doesn’t download LTX-2.3 checkpoints", Ltx.Source);
        Assert.Contains("LTX-2 Community License", Ltx.Makers);
        Assert.Contains("Gemma Terms of Use", Ltx.Makers);
        Assert.Equal("Reads the sentence, for every LTX-2.3 checkpoint.", VideoKindDownloads.AboutOf(VideoFileRole.TextEncoder, VideoModelKind.Ltx23));
        var copy = ScreenNamesPlain(LtxWords.CopyLine(Ltx));
        // Since M40 step 3 the sound parts aren't left out for good: they go into a file of their own.
        Assert.Contains("The sound parts go into a file of their own beside the copy.", copy);
        Assert.DoesNotContain("without the sound parts", copy);
        Assert.Contains($"about {Sizes.Gb(Ltx.CheckpointBytes)} for a usual one", copy);
        Assert.Contains("Make the copy", copy);

        // LTX LoRAs say what they are for in the LoRA part.
        Assert.Equal("Made for LTX-2.3", VideoLoraWords.ForLine(VideoLoraKind.Ltx));
    }

    private static string ScreenNamesPlain(string text) => DogAI.Core.Text.ScreenNames.Plain(text);

    [Fact]
    public void A_checkpoints_state_count_and_disk_room_are_said_in_words()
    {
        Assert.Equal("No checkpoint is in the folder yet.", LtxWords.CountLine(0, 0, 0));
        Assert.Equal("No LTX-2.3 checkpoint is in the folder yet.", LtxWords.CountLine(0, 0, 1));
        Assert.Equal("1 checkpoint is here, with DOG.ai’s copy made.", LtxWords.CountLine(1, 1, 0));
        Assert.Equal("1 checkpoint is here. DOG.ai’s copy of it isn’t made yet.", LtxWords.CountLine(1, 0, 3));
        Assert.Equal("2 checkpoints are here, 1 of them with DOG.ai’s copy made.", LtxWords.CountLine(2, 1, 0));
        Assert.Equal("2 checkpoints are here, each with DOG.ai’s copy made.", LtxWords.CountLine(2, 2, 0));

        Assert.Equal("unusable", LtxWords.StateOf(false, LtxCopyState.Ready, true, true));
        Assert.Equal("copying", LtxWords.StateOf(true, LtxCopyState.Missing, true, false));
        Assert.Equal("checking", LtxWords.StateOf(true, LtxCopyState.Missing, true, true));
        Assert.Equal("ready", LtxWords.StateOf(true, LtxCopyState.Ready, false, false));
        Assert.Equal("stale", LtxWords.StateOf(true, LtxCopyState.Stale, false, false));
        Assert.Equal("copy", LtxWords.StateOf(true, LtxCopyState.Missing, false, false));
        Assert.Equal(["Ready", "Copy needed", "Copy needed", "Making its copy", "Making its copy", "Not usable"],
            new[] { "ready", "copy", "stale", "copying", "checking", "unusable" }.Select(LtxWords.Word));
        Assert.Equal("Making DOG.ai’s copy: 42%. You can leave this page meanwhile.", LtxWords.Line("copying", "x", 42));
        Assert.Equal("Checking DOG.ai’s copy: 7%.", LtxWords.Line("checking", "x", 7));
        Assert.Equal("Why not.", LtxWords.Line("unusable", "Why not.", 0));
        Assert.Contains("**Make the copy**", LtxWords.Line("copy", "", 0));
        Assert.Contains("**Make the copy**", LtxWords.Line("stale", "", 0));

        // The room for a copy is said before it starts; too little is a warning, with the margin.
        Assert.Equal("The copy needs about 26.8 GB on the disk, and 300 GB is free there.", LtxWords.DiskLine(28_797_039_730, 300 * Gb));
        Assert.True(LtxWords.DiskEnough(10 * Gb, 11 * Gb));
        Assert.False(LtxWords.DiskEnough(10 * Gb, 11 * Gb - 1));
        Assert.Equal("DOG.ai’s copy of this checkpoint needs about 26.8 GB on the disk, and only 20.0 GB is free there. Make room on that disk first.",
            LtxWords.DiskLine(28_797_039_730, 20 * Gb));

        // Deleting: the owner's own file, which DOG.ai can't fetch again.
        Assert.Equal("This permanently deletes the checkpoint (29.0 GB) and DOG.ai’s copy of it (26.8 GB) from the checkpoints folder. They don’t go to the Recycle Bin.",
            LtxWords.DeleteCheckpoint(29 * Gb, 28_797_039_730));
        Assert.Equal("This permanently deletes the checkpoint (2.0 GB) from the checkpoints folder. It doesn’t go to the Recycle Bin.", LtxWords.DeleteCheckpoint(2 * Gb, null));
        Assert.StartsWith("DOG.ai can’t download this checkpoint again.", LtxWords.DeleteNotBack);
        Assert.Contains("Your checkpoints and DOG.ai’s copies of them stay.", LtxWords.DeleteEncoder(VideoKinds.Gemma.Bytes));
    }

    [Fact]
    public void Ltxs_set_is_its_text_encoder_and_says_so()
    {
        var none = LookAt(VideoModelKind.Ltx23);
        Assert.Equal("none", none.State);
        Assert.StartsWith("Its text encoder, Gemma 3 12B, isn’t on this PC. Get it in **Models › Get models › Video**", VideoKindDownloads.StateLine(none));

        var gemma = Path.Combine(Video, VideoKinds.Gemma.PartName);
        Directory.CreateDirectory(Path.GetDirectoryName(gemma)!);
        File.WriteAllBytes(gemma, [1, 2, 3]);
        var wrong = LookAt(VideoModelKind.Ltx23);
        Assert.Equal("incomplete", wrong.State);
        Assert.StartsWith("Its text encoder isn’t the right file.", VideoKindDownloads.StateLine(wrong));
        Assert.Equal("Its text encoder is being downloaded. Its progress is in the downloads button above.",
            VideoKindDownloads.StateLine(LookAt(VideoModelKind.Ltx23, arriving: [VideoFileRole.TextEncoder])));
    }

    // ---- The copy's size, the disk's room, and copies whose checkpoint is gone ----

    [Fact]
    public async Task The_copys_size_is_known_from_the_header_before_it_is_made()
    {
        var path = WriteLtxCheckpoint();
        var bytes = LtxCheckpointLibrary.CopyBytes(new FileInfo(path));
        Assert.NotNull(bytes);
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        // The copy and, since M40, the sound parts in a file of their own: together every tensor once, under two headers.
        var copy = LtxCheckpoints.CopyPath(Video, Checkpoint);
        Assert.Equal(new FileInfo(copy).Length + new FileInfo(LtxCheckpoints.SoundFileOf(copy)).Length, bytes);

        // A file that is no checkpoint has no copy size.
        var junk = Path.Combine(LtxCheckpoints_, "junk.safetensors");
        File.WriteAllBytes(junk, [9, 9, 9, 9]);
        Assert.Null(LtxCheckpointLibrary.CopyBytes(new FileInfo(junk)));
        // Nor has a file deleted since the page listed it (found in the app: the page asked once more after a Delete).
        var listed = new FileInfo(junk);
        Assert.Equal(4, listed.Length);
        File.Delete(junk);
        Assert.Null(LtxCheckpointLibrary.CopyBytes(listed));

        // The disk's room counts a copy already there as coming back (it is deleted before a new one is written).
        Assert.Equal(1000 + bytes, LtxCheckpointLibrary.RoomFor(Video, Checkpoint, _ => 1000));
        Assert.Equal(1000, LtxCheckpointLibrary.RoomFor(Video, "other.safetensors", _ => 1000));
    }

    [Fact]
    public async Task A_copy_stays_while_its_checkpoint_is_there_even_when_it_cannot_be_read_and_goes_with_it()
    {
        var path = WriteLtxCheckpoint();
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        var copy = LtxCheckpoints.CopyPath(Video, Checkpoint);

        // Unreadable for a moment (another program has it open, or it is being copied in again): no copy is lost.
        File.WriteAllBytes(path, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        Assert.False(Assert.Single(LtxCheckpointLibrary.Look(Video)).Verdict.Usable);
        Assert.Equal(0, LtxCheckpointLibrary.DeleteOrphans(Video));
        Assert.True(File.Exists(copy));
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(0, LtxCheckpointLibrary.DeleteOrphans(Video));
        Assert.True(File.Exists(copy));

        // Deleted outside DOG.ai: its copy, its sound file (M40) and their stamps go.
        File.Delete(path);
        Assert.Equal(4, LtxCheckpointLibrary.DeleteOrphans(Video));
        Assert.False(File.Exists(copy));
        Assert.False(File.Exists(LtxCheckpoints.StampPath(copy)));
        Assert.Equal(0, LtxCheckpointLibrary.DeleteOrphans(Video));
    }

    // ---- The copier ----

    [Fact]
    public async Task The_copier_makes_a_copy_off_the_page_says_how_far_and_keeps_what_stopped_it()
    {
        WriteLtxCheckpoint();
        var copier = new LtxCopier();
        var changes = 0;
        string? finished = null;
        copier.Changed += () => Interlocked.Increment(ref changes);
        copier.Finished += c => finished = c;
        Assert.Null(copier.Blocked);
        Assert.Null(copier.Start(Video, Checkpoint));
        await copier.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.False(copier.IsCopying);
        Assert.Equal(Checkpoint, finished);
        Assert.True(changes >= 2);
        Assert.Null(copier.ProblemOf(Checkpoint));
        Assert.Equal(LtxCopyState.Ready, Assert.Single(LtxCheckpointLibrary.Look(Video)).Copy);

        // Too little room on the disk: nothing is written, and the words stay with the checkpoint until it is tried again.
        WriteLtxCheckpoint("second.safetensors");
        var tight = new LtxCopier(freeSpace: _ => 1000);
        Assert.Null(tight.Start(Video, "second.safetensors"));
        await tight.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.StartsWith("DOG.ai’s copy of this checkpoint needs about", tight.ProblemOf("second.safetensors"));
        Assert.False(File.Exists(LtxCheckpoints.CopyPath(Video, "second.safetensors")));
        Assert.False(File.Exists(LtxCheckpoints.CopyPath(Video, "second.safetensors") + ".part"));
        tight.Forget("second.safetensors");
        Assert.Null(tight.ProblemOf("second.safetensors"));

        // It never writes to the log: what stopped a copy can hold Windows' words, which name the checkpoint's path.
        var source = File.ReadAllText(Path.Combine(SolutionRoot(), "src", "DogAI.Engine", "Video", "LtxCopier.cs"));
        Assert.DoesNotContain("Log", source.Replace("log.", "").Replace("dialog", ""), StringComparison.Ordinal);
    }

    // ---- The screens, read from their source ----

    [Fact]
    public void The_ltx_screens_say_where_checkpoints_go_offer_the_copy_with_its_room_and_delete_both()
    {
        var get = ModelsUi("GetVideoTab.razor");
        Assert.Contains("@if (entry.FromCheckpoint)", get);
        Assert.Contains("LtxWords.CopyLine(entry)", get);
        Assert.Contains("VideoFolders.CheckpointFolder(_root)", get);
        Assert.Contains("LtxCheckpointLibrary.Look(root)", get);
        Assert.Contains("\"Download the text encoder\"", get);
        Assert.Contains("\"Text encoder installed\"", get);

        var tab = ModelsUi("VideoTab.razor");
        Assert.Contains("<LtxCheckpointsHere Root=\"@_root\" Files=\"@_checkpoints\" OnChanged=\"ScanAsync\" />", tab);
        // Copies whose checkpoint is gone go when the folder is read, never while a copy or a clip is being made.
        Assert.Contains("var tidy = root is not null && !Copier.IsCopying && !Card.IsMakingVideo;", tab);
        Assert.Contains("if (tidy) LtxCheckpointLibrary.DeleteOrphans(root!);", tab);
        Assert.Contains("Copier.Finished += OnCopied;", tab);
        Assert.Contains("LtxWords.DeleteEncoder(encoder.BytesThere)", tab);
        Assert.Contains("LtxWords.InWrongFolder", tab);

        var here = ModelsUi("LtxCheckpointsHere.razor");
        Assert.Contains("data-act=\"copy\"", here);
        Assert.Contains(">Make the copy</button>", here);
        Assert.Contains("data-act=\"cancel-copy\"", here);
        Assert.Contains("data-act=\"delete\"", here);
        Assert.Contains("LtxWords.DiskLine(copy, room)", here);
        Assert.Contains("<Warn data-note=\"disk\">", here);
        Assert.Contains("LtxCheckpointLibrary.Delete(root, doomed.Path)", here);
        Assert.Contains("LtxWords.DeleteNotBack", here);
        Assert.Contains("Copier.IsCopyingOf(Root, file.Path) ? LtxWords.DeleteWhileCopying", here);
        Assert.Contains("Card.IsMakingVideo ? VideoKindDownloads.DeleteWhileMaking", here);

        // The copier is one for the app (a copy goes on when the page is left), and copies of gone checkpoints go at the start.
        var app = File.ReadAllText(Path.Combine(SolutionRoot(), "src", "DogAI.App", "App.xaml.cs"));
        Assert.Contains("services.AddSingleton(sp => new DogAI.Engine.Video.LtxCopier(sp.GetRequiredService<DogAI.Core.Images.CardCoordinator>()));", app);
        Assert.Contains("DogAI.Engine.Video.LtxCheckpointLibrary.DeleteOrphans(videoRoot)", app);
    }
}
