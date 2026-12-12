using System.Text.RegularExpressions;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Video;
using DogAI.Engine.Images;

namespace DogAI.Tests;

/// <summary>
/// M28 step 2: seeds start new everywhere (the owner's decision, 2026-11-21). Every seed row starts on New seed; Use these
/// settings and Make one like this put back everything but the seed and offer the picture's or clip's own for Keep;
/// nothing writes a seed to a settings document. Make larger, Upscale's Redraw larger and the test picture's Draw again
/// and compare keep theirs on purpose (default 9), and are not touched.
/// </summary>
public class SeedsStartNewTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string Ui(params string[] parts) => File.ReadAllText(Path.Combine([Root, "src", "DogAI.UI", .. parts]));

    private static readonly CheckpointSettings Card = CheckpointSettings.ForFamily(ImageFamily.Illustrious);

    [Fact]
    public void Every_seed_row_starts_on_new_seed()
    {
        Assert.Contains("public SeedChoice Value { get; set; } = SeedChoice.New;", Ui("Components", "Images", "SeedRow.razor"));

        // The picture maker's Edit and redraw: New when the box opens, never Keep by itself.
        var maker = Ui("Components", "Images", "PictureMaker.razor");
        Assert.Contains("private SeedChoice _editSeed = SeedChoice.New;", maker);
        Assert.DoesNotContain("_editSeed = SeedChoice.Keep", maker);
        Assert.Matches(new Regex(@"_editLoras = .*\r?\n(\s*//.*\r?\n)?\s*_editSeed = SeedChoice\.New;"), maker);

        // Images and Video start on New and put back with New: Keep is set only from the controls (a seed the owner kept
        // or typed in this run), and from Video's Use this seed.
        foreach (var page in new[] { Ui("Pages", "ImagesMake.razor"), Ui("Pages", "VideoMake.razor") })
        {
            Assert.Contains("private SeedChoice _seed = SeedChoice.New;", page);
            Assert.DoesNotContain("like.Controls.Seed is null ? SeedChoice.New : SeedChoice.Keep", page);
            Assert.Contains("_offer = like.Seed >= 0 ? (like.Seed, Session.Selected?.Number) : null;", page);
            Assert.Contains("SeedOriginal => _controls", page);
            Assert.Contains("?? Offered ??", page);
        }
        // Continue the clip takes a new seed, as before.
        Assert.Contains("await SetAsync(here ? next.Controls : next.Controls with { Model = Model, Checkpoint = Checkpoint, Seconds = VideoLengths.Held(Model, next.Controls.Seconds) });\n            _seed = SeedChoice.New;", Ui("Pages", "VideoMake.razor").Replace("\r\n", "\n"));
    }

    [Fact]
    public void Make_larger_redraw_larger_and_draw_again_and_compare_keep_their_seed()
    {
        // Default 9: the same picture drawn larger, and the check that the same settings give the same bytes.
        var maker = Ui("Components", "Images", "PictureMaker.razor");
        Assert.Contains("_tries.MakeLargerAsync(", maker);
        var request = new ImageRequest("a fox", Seed: 1234, Width: 832, Height: 1216, Steps: 28);
        Assert.Equal(1234, PictureUpscale.Redraw(request, 2).Seed);
    }

    [Fact]
    public void A_seed_kept_in_images_is_held_for_the_run_and_never_written()
    {
        var documents = new MemoryDocumentStore();
        var memory = new ImagesMemory(documents);
        var start = memory.For("a.safetensors", Card, PictureSize.Small);
        Assert.Null(start.Seed);

        memory.SaveAsync("a.safetensors", Card, start with { Seed = 31337 }, PictureSize.Small).GetAwaiter().GetResult();
        Assert.Equal(31337, memory.For("a.safetensors", Card, PictureSize.Small).Seed);
        Assert.DoesNotContain(typeof(ImagesMemory.ImagesDocument).GetProperties(), p => p.Name.Contains("Seed", StringComparison.Ordinal));
        Assert.DoesNotContain(typeof(VideoChoices.VideoDocument).GetProperties(), p => p.Name.Contains("Seed", StringComparison.Ordinal));
    }

    [Fact]
    public void Put_back_from_a_picture_or_a_clip_carries_its_seed_beside_controls_with_a_new_one()
    {
        var controls = ImagesControls.StartFor(Card, PictureSize.Small) with { Seed = 77 };
        var request = ImagesDraw.Request("a fox", "", controls);
        var picture = ImagesDraw.Keep("a.safetensors", Card, controls, request,
            new ImageResult([KeptPictureTests.Webp(640, 960)], ImageFormat.Webp, 77));
        var like = ImagesDraw.Like(picture, ImagesControls.StartFor(Card, PictureSize.Small) with { Seed = 5 });
        // Even a seed kept on the Make tab before: put back means New.
        Assert.Null(like.Controls.Seed);
        Assert.Equal(77, like.Seed);
        Assert.Equal(77, like.Kept.Seed);
        // Drawn now, the request asks for a new seed; with Keep, for the picture's own.
        Assert.Equal(-1, ImagesDraw.Request(like.Prompt, like.NegativePrompt, like.Controls).Seed);
        Assert.Equal(SdApi.Body(picture.ToRequest(), 77).ToJsonString(),
            SdApi.Body(ImagesDraw.Singles(ImagesDraw.Request(like.Prompt, like.NegativePrompt, like.Kept))[0], 77).ToJsonString());

        // A picture whose seed is not known: nothing offered, Keep gives the controls as they are.
        picture.Seed = -1;
        var unknown = ImagesDraw.Like(picture, controls);
        Assert.Equal((-1L, (long?)null), (unknown.Seed, unknown.Kept.Seed));

        var clipRequest = VideoRequest.For("A fox runs.", VideoQuality.Quick, PictureShape.Wide, 99);
        var clip = Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.Wan22, clipRequest,
            new VideoResult(TestWebm.Make(clipRequest.Width, clipRequest.Height, clipRequest.Frames), clipRequest.Width, clipRequest.Height, clipRequest.Frames, clipRequest.Fps, 99));
        var back = VideoLike.Of(clip).Like!;
        Assert.Equal(((long?)null, 99L, 99L), (back.Controls.Seed, back.Seed, back.Kept.Seed));
    }
}
