using System.Text.Json.Nodes;
using DogAI.Core.Images;
using DogAI.Core.Text;
using DogAI.Core.Video;
using DogAI.Engine.Images;
using DogAI.Engine.Video;

namespace DogAI.Tests;

/// <summary>
/// M38 step 6, from the review: LTX-2.3 refused in words on a picture engine that isn't the pinned build, copies of
/// checkpoints kept when a checkpoint is hidden, the copier's words for a header it can't read, and the Video page's
/// copy check while a clip is made or a queue runs. Every name here is made up.
/// </summary>
public partial class VideoKindTests
{
    [Fact]
    public void Ltx_is_refused_in_words_on_a_picture_engine_that_isnt_the_pinned_build()
    {
        Assert.Null(PictureEngine.LtxProblem(null));
        Assert.Null(PictureEngine.LtxProblem(PictureEngine.Tag));
        var old = PictureEngine.LtxProblem("master-1127-79dc7ca");
        Assert.NotNull(old);
        Assert.Contains(PictureEngine.Tag, old);
        Assert.Contains("master-1127-79dc7ca", old);
        Assert.Equal(["Update", Core.Models.ModelsPlaces.EnginesName], ScreenNames.Names(old!));

        // The build is read from what DOG.ai's install wrote beside the program; nothing says for any other program.
        var engine = Path.Combine(Video, "engine-x");
        Directory.CreateDirectory(engine);
        var exe = Path.Combine(engine, "sd-server.exe");
        Assert.Null(SdServerLocator.TagBeside(exe));
        File.WriteAllText(Path.Combine(engine, "dogai-image-engine.txt"), "master-1127-79dc7ca|CUDA 12");
        Assert.Equal("master-1127-79dc7ca", SdServerLocator.TagBeside(exe));

        // The video engine refuses before it starts anything; the page says it before Draw and Add to queue.
        var server = File.ReadAllText(Path.Combine(SolutionRoot(), "src", "DogAI.Engine", "Video", "VideoServer.cs"));
        Assert.Contains("PictureEngine.LtxProblem(SdServerLocator.TagBeside(engine))", server);
        var page = PageUi("Pages", "VideoMake.razor");
        Assert.Contains("id=\"video-ltx-engine\"", page);
        Assert.Contains(".Concat(EngineWhy is { } old ? [old] : [])", page);
        Assert.Contains(": EngineWhy is { } old ? old", page);
    }

    [Fact]
    public async Task A_hidden_checkpoint_keeps_its_copy_when_copies_are_tidied()
    {
        var path = WriteLtxCheckpoint();
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        var copy = LtxCheckpoints.CopyPath(Video, Checkpoint);
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
        try
        {
            Assert.Equal(0, LtxCheckpointLibrary.DeleteOrphans(Video));
            Assert.True(File.Exists(copy));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
        File.Delete(path);
        Assert.Equal(4, LtxCheckpointLibrary.DeleteOrphans(Video));
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public async Task The_copier_answers_in_words_for_a_header_it_cant_read_and_never_copies_a_copy()
    {
        // A type that is a number, not a word: the JSON reader throws its own exception, which used to escape.
        WriteLtxCheckpoint("number.safetensors", change: h => h["vae.decoder.conv_in.conv.weight"]!["dtype"] = 7);
        Assert.StartsWith("The checkpoint can’t be copied: ", await LtxCheckpointLibrary.MakeCopyAsync(Video, "number.safetensors"));
        Assert.Empty(Directory.Exists(Path.Combine(LtxCheckpoints_, LtxCheckpoints.RunningFolder))
            ? Directory.GetFiles(Path.Combine(LtxCheckpoints_, LtxCheckpoints.RunningFolder)) : []);

        // DOG.ai's own copies are never copied again, as they are never deleted by name.
        WriteLtxCheckpoint();
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(Video, Checkpoint));
        Assert.Equal("That file isn’t in the video checkpoints folder.",
            await LtxCheckpointLibrary.MakeCopyAsync(Video, LtxCheckpoints.RunningFolder + "/" + LtxCheckpoints.CopyName(Checkpoint)));
    }

    [Fact]
    public void The_copy_check_holds_while_a_clip_is_made_and_an_own_name_never_looks_like_a_control()
    {
        var page = PageUi("Pages", "VideoMake.razor");
        // The line hides while busy; what stops Draw and Add to queue does not.
        Assert.Contains("private string? CopyLine => Busy ? null : CopyBlock;", page);
        Assert.Contains("private string? CopyWhy => CopyBlock is not { } line", page);
        Assert.Contains("if ((CopyWhy ?? EngineWhy) is { } blocked) { _queueNote = blocked; return; }", page);
        // The status line goes through Marked: the owner's checkpoint name is filled in as a value.
        Assert.Contains("ScreenNames.Value(ModelTitle)", page);
        Assert.Equal("Night \\*\\*lake\\*\\*", ScreenNames.Value("Night **lake**"));
    }
}
