using System.Text.RegularExpressions;
using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Video;

namespace DogAI.Tests;

/// <summary>
/// M28 step 4: help is a Hint and a warning a Warn (item D), and a help line is at most one short line, the rest behind
/// the ⓘ (item C, default 3: about 80 characters). M13's rule was applied once and did not hold; this keeps it. Step 4
/// covers Images, Video and Models; step 5 adds the rest of the app to <see cref="Converted"/>.
/// </summary>
public class HelpLinesTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string Ui(string path) => File.ReadAllText(Path.Combine(Root, "src", "DogAI.UI", path)).Replace("\r\n", "\n");

    /// <summary>The files whose help lines are Hints and whose warnings are Warns.</summary>
    public static readonly string[] Converted =
    [
        "Pages/ImagesMake.razor", "Pages/VideoMake.razor", "Pages/Models.razor",
        "Components/Images/KeptPictures.razor", "Components/Images/PromptHelperBox.razor", "Components/Images/TagCheckBox.razor",
        "Components/Images/SavedPromptsBox.razor", "Components/Images/UpscaleBox.razor", "Components/Images/PictureMaker.razor",
        "Components/Images/SeedRow.razor", "Components/Images/LoraFinderBox.razor", "Components/Images/LoraChosen.razor",
        "Components/Images/ExtraTagsBox.razor",
        "Components/Video/KeptVideos.razor", "Components/Video/VideoWriterBox.razor", "Components/Video/AnimateButton.razor",
        "Components/Video/VideoModelMissing.razor",
        "Components/Models/BesidePicturesChip.razor", "Components/Models/BrowseTab.razor", "Components/Models/CheckpointCard.razor",
        "Components/Models/ConnectionPanel.razor", "Components/Models/DefaultsBlock.razor", "Components/Models/DownloadButton.razor",
        "Components/Models/DownloadsList.razor", "Components/Models/DownloadsTray.razor", "Components/Models/EngineTab.razor",
        "Components/Models/FilterBar.razor", "Components/Models/FitBadge.razor", "Components/Models/GetVideoTab.razor",
        "Components/Models/ImagesTab.razor", "Components/Models/LibraryTab.razor", "Components/Models/PictureDownloads.razor",
        "Components/Models/PictureEngineBox.razor", "Components/Models/RecommendedTab.razor", "Components/Models/RepoView.razor",
        "Components/Models/VideoTab.razor", "Components/Models/VoiceDownloads.razor", "Components/Models/VoiceTab.razor",
    ];

    /// <summary>A loose help line: an element whose class is "small" and nothing else, with no id or role to say what it is.</summary>
    private static readonly Regex Loose = new(@"<(p|span|div) class=""small""(?![^>]*\b(id|role)=)[^>]*>", RegexOptions.CultureInvariant);

    [Fact]
    public void No_converted_file_has_a_loose_help_line()
    {
        var found = Converted.SelectMany(f => Loose.Matches(Ui(f)).Select(m => $"{f}: {m.Value}")).ToList();
        Assert.True(found.Count == 0, "Loose help lines (use Hint, or Warn for a warning):\n" + string.Join("\n", found));
    }

    [Fact]
    public void No_converted_file_puts_a_warning_in_red_help_text()
    {
        // The red help line (small bad-text) became a Warn, or, after an action, an error with role=alert.
        var red = new Regex(@"class=""small bad-text""(?![^>]*role=""alert"")", RegexOptions.CultureInvariant);
        var found = Converted.SelectMany(f => red.Matches(Ui(f)).Select(m => $"{f}: {m.Value}")).ToList();
        Assert.True(found.Count == 0, string.Join("\n", found));
    }

    /// <summary>The words of a Hint written in place (no expression, no markup inside): its one line.</summary>
    private static readonly Regex Written = new(@"<Hint(?<attrs>[^>]*)>(?<text>[^<@]+)</Hint>", RegexOptions.CultureInvariant);

    [Fact]
    public void A_hint_written_in_place_is_one_short_line()
    {
        var all = Converted.SelectMany(f => Written.Matches(Ui(f)).Select(m => (f, Text: Regex.Replace(m.Groups["text"].Value, @"\s+", " ").Trim()))).ToList();
        Assert.NotEmpty(all);
        var tooLong = all.Where(h => h.Text.Length > MaxLine).Select(h => $"{h.f}: {h.Text.Length} {h.Text}").ToList();
        Assert.True(tooLong.Count == 0, "Longer than one short line (put the rest in Tip or More):\n" + string.Join("\n", tooLong));
    }

    /// <summary>Default 3 says about 80 characters; a few words over it is still one line in every side panel.</summary>
    private const int MaxLine = 90;

    public static TheoryData<string, string> CoreLines() => new()
    {
        { nameof(ImagesPanels.KeptAbout), ImagesPanels.KeptAbout },
        { nameof(ImagesPanels.LorasAbout), ImagesPanels.LorasAbout },
        { "VideoPanels." + nameof(VideoPanels.KeptAbout), VideoPanels.KeptAbout },
        { nameof(VideoPanels.FasterAbout), VideoPanels.FasterAbout },
        { nameof(VideoPanels.AboutClips), VideoPanels.AboutClips },
        { nameof(VideoPanels.FollowsLoosely), VideoPanels.FollowsLoosely },
        { "VideoWriting." + nameof(VideoWriting.About), VideoWriting.About },
        { nameof(VideoWriting.FrameAbout), VideoWriting.FrameAbout },
        { nameof(VideoWriting.NoFrame), VideoWriting.NoFrame },
        { "FromPicture." + nameof(FromPicture.About), FromPicture.About },
        { nameof(PictureUpscale.RedrawShort), PictureUpscale.RedrawShort },
        { nameof(PictureUpscale.EnlargeShort), PictureUpscale.EnlargeShort },
        { nameof(PictureUpscale.NoUpscaler), PictureUpscale.NoUpscaler },
        { nameof(BesidePictures.Short), BesidePictures.Short },
        { nameof(TooLargeDownload.Advice), TooLargeDownload.Advice },
        { "Blurb(Small)", PictureLevels.Blurb(PictureSize.Small) },
        { "Blurb(Normal)", PictureLevels.Blurb(PictureSize.Normal) },
        { "Blurb(Draft)", PictureLevels.Blurb(PictureQuality.Draft) },
        { "Blurb(Standard)", PictureLevels.Blurb(PictureQuality.Standard) },
        { "Blurb(Fine)", PictureLevels.Blurb(PictureQuality.Fine) },
        { "MakerIntro", ChatPictures.MakerIntro("passage", withCards: true) },
    };

    [Theory]
    [MemberData(nameof(CoreLines))]
    public void A_help_line_kept_in_core_is_one_short_line(string name, string line) =>
        Assert.True(line.Length <= MaxLine + 15, $"{name} is {line.Length} characters: {line}");

    [Fact]
    public void A_warning_cannot_be_put_behind_the_info_button()
    {
        var warn = Ui("Components/Warn.razor");
        Assert.DoesNotContain("InfoButton", warn);
        Assert.DoesNotContain("Tip", Regex.Replace(warn, @"@\*.*?\*@", "", RegexOptions.Singleline));
        Assert.Contains("class=\"small warn", warn);
        // Hint keeps "small", so the layout rules written for help lines still place it; the rest goes behind the ⓘ.
        var hint = Ui("Components/Hint.razor");
        Assert.Contains("class=\"small hint", hint);
        Assert.Contains("InfoButton", hint);
    }

    [Fact]
    public void Warnings_found_in_step_4_stay_visible_as_warns()
    {
        // The standing warnings of Images, Video and Models (default 2: every warning stays visible).
        Assert.Contains("<Warn Class=\"images-lora-mark\"", Ui("Pages/ImagesMake.razor"));
        Assert.Contains("<Warn Inline Class=\"images-lora-gone\"", Ui("Pages/ImagesMake.razor"));
        Assert.Contains("<Warn id=\"kept-remove-note\"", Ui("Components/Images/KeptPictures.razor"));
        var video = Ui("Pages/VideoMake.razor");
        foreach (var id in new[] { "video-loose", "video-slow", "video-better-why", "video-small-card" })
            Assert.Matches($"<Warn[^>]*id=\"{id}\"", video);
        Assert.Contains("<Warn id=\"kept-clip-remove-note\"", Ui("Components/Video/KeptVideos.razor"));
        Assert.Contains("<Warn id=\"default-general-sees\"", Ui("Components/Models/DefaultsBlock.razor"));
        Assert.Contains("It needs an NVIDIA graphics card.", Ui("Components/Models/PictureEngineBox.razor"));
    }

    [Fact]
    public void The_faster_line_no_longer_says_make_one_like_this_makes_the_clip_again()
    {
        // Wrong since M28 step 2 (a put-back takes a new seed): Make one like this puts Faster back on.
        Assert.DoesNotContain("makes it again", VideoPanels.FasterAbout + VideoPanels.FasterMore);
        Assert.Contains("puts Faster back on", VideoPanels.FasterMore);
    }
}
