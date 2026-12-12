using DogAI.Core.Text;
using System.Text.RegularExpressions;
using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Video;

namespace DogAI.Tests;

/// <summary>
/// M28 step 4: help is a Hint and a warning a Warn (item D), and a help line is at most one short line, the rest behind
/// the ⓘ (item C, default 3: about 80 characters). M13's rule was applied once and did not hold; this keeps it. Step 4
/// covered Images, Video and Models; step 5 the rest of the app, so every file with a help line is in <see cref="Converted"/>.
/// </summary>
public class HelpLinesTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string Ui(string path) => File.ReadAllText(Path.Combine(Root, "src", "DogAI.UI", path)).Replace("\r\n", "\n");

    /// <summary>The files whose help lines are Hints and whose warnings are Warns.</summary>
    public static readonly string[] Converted =
    [
        "Pages/ImagesMake.razor", "Pages/VideoMake.razor", "Pages/Models.razor",
        "Components/Images/KeptPictures.razor", "Components/Images/LetteringEditor.razor", "Components/Images/PromptHelperBox.razor", "Components/Images/TagCheckBox.razor",
        "Components/Images/SavedPromptsBox.razor", "Components/Images/UpscaleBox.razor", "Components/Images/PictureMaker.razor",
        "Components/Images/SeedRow.razor", "Components/Images/LoraFinderBox.razor", "Components/Images/LoraChosen.razor",
        "Components/Images/ExtraTagsBox.razor",
        "Components/Video/KeptVideos.razor", "Components/Video/VideoWriterBox.razor", "Components/Video/AnimateButton.razor",
        "Components/Video/VideoModelMissing.razor", "Components/Video/VideoQueuePanel.razor", "Components/Video/VideoLoraFinderBox.razor",
        "Components/Models/BesidePicturesChip.razor", "Components/Models/BrowseTab.razor", "Components/Models/CheckpointCard.razor",
        "Components/Models/ConnectionPanel.razor", "Components/Models/DefaultsBlock.razor", "Components/Models/DownloadButton.razor",
        "Components/Models/DownloadsList.razor", "Components/Models/DownloadsTray.razor", "Components/Models/EngineRemove.razor", "Components/Models/EngineTab.razor",
        "Components/Models/FilterBar.razor", "Components/Models/FitBadge.razor", "Components/Models/GetVideoTab.razor",
        "Components/Models/KindDownloads.razor", "Components/Models/KindsOnPc.razor", "Components/Models/AnimaShared.razor",
        "Components/Models/ImagesTab.razor", "Components/Models/LibraryTab.razor", "Components/Models/PictureDownloads.razor",
        "Components/Models/PictureEngineBox.razor", "Components/Models/VoiceEngineBox.razor", "Components/Models/RecommendedTab.razor", "Components/Models/RepoView.razor",
        "Components/Models/VideoTab.razor", "Components/Models/VideoLorasPart.razor", "Components/Models/LtxCheckpointsHere.razor", "Components/Models/VoiceDownloads.razor", "Components/Models/VoiceTab.razor",
        // Step 5: chats, characters, stories, the editors, Personas, Assistants and prompts, Documents, Search, Settings.
        "Pages/General.razor", "Pages/Characters.razor", "Pages/GroupChat.razor", "Pages/CharacterEditor.razor",
        "Pages/LoreEditor.razor", "Pages/Personas.razor", "Pages/Library.razor", "Pages/Documents.razor", "Pages/Search.razor",
        "Pages/Settings.razor", "Pages/Story.razor", "Pages/StoryEditor.razor",
        "Components/Chat/AttachedPictureView.razor", "Components/Chat/ChatThread.razor", "Components/Chat/MemoryPanel.razor",
        "Components/Chat/NoAnswerNote.razor", "Components/Chat/RoleplayPanels.razor", "Components/Chat/StyleEditor.razor",
        "Components/Chat/StylePanel.razor", "Components/VoicePicker.razor",
        "Components/Characters/AvatarCropper.razor", "Components/Characters/CharacterList.razor",
        "Components/Documents/DocumentsPanel.razor", "Components/Documents/PassageViewer.razor", "Components/Documents/SearchModelPanel.razor",
        "Components/Images/LooksBox.razor", "Components/Images/MessagePictures.razor", "Components/Images/PictureSettings.razor",
        "Components/Library/AssistantPanel.razor", "Components/Library/BackupSettings.razor", "Components/Library/PrivacySettings.razor",
        "Components/Library/PromptPicker.razor", "Components/Library/WindowsSettings.razor",
        "Components/Stories/BranchMapView.razor", "Components/Stories/StoryStatePanel.razor", "Components/Stories/StoryThread.razor",
        "Components/Voice/VoiceSettings.razor", "Components/Voice/ClonedVoicesBox.razor", "Components/Voice/MakeVoiceBox.razor", "Components/Voice/VoiceSpeedRow.razor",
        "Components/JumpBox.razor", "Components/LinkGuard.razor", "Components/ModelPicker.razor",
    ];

    [Fact]
    public void Every_file_with_a_help_line_is_held_to_the_rule()
    {
        // Step 5 finished the app: a new file with a small line, a Hint, a Warn or an ⓘ joins Converted.
        var ui = Path.Combine(Root, "src", "DogAI.UI");
        var own = new[] { "Components/Hint.razor", "Components/Warn.razor", "Components/InfoButton.razor" };
        var missing = Directory.GetFiles(ui, "*.razor", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(ui, f).Replace('\\', '/'))
            .Where(f => !f.StartsWith("bin/") && !f.StartsWith("obj/") && !own.Contains(f) && !Converted.Contains(f))
            .Where(f => Regex.IsMatch(Ui(f), @"class=""small|<Hint|<Warn|<InfoButton"))
            .ToList();
        Assert.True(missing.Count == 0, "Add to Converted:\n" + string.Join("\n", missing));
    }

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
    // A name set apart inside it (<UiName>, M32 step 2) counts as its words.
    private static readonly Regex Written = new(@"<Hint(?<attrs>[^>]*)>(?<text>(?:[^<@]|</?UiName>)+)</Hint>", RegexOptions.CultureInvariant);

    [Fact]
    public void A_hint_written_in_place_is_one_short_line()
    {
        var all = Converted.SelectMany(f => Written.Matches(Ui(f)).Select(m => (f, Text: Regex.Replace(Regex.Replace(m.Groups["text"].Value, "</?UiName>", ""), @"\s+", " ").Trim()))).ToList();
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
        { "Thinking Off", ThinkingLevels.Blurb(ThinkingLevel.Off) },
        { "Thinking Short", ThinkingLevels.Blurb(ThinkingLevel.Short) },
        { "Thinking Normal", ThinkingLevels.Blurb(ThinkingLevel.Normal) },
        { "Thinking Long", ThinkingLevels.Blurb(ThinkingLevel.Long) },
        { "Thinking NoLimit", ThinkingLevels.Blurb(ThinkingLevel.NoLimit) },
        { "NeitherYet", PortraitLooks.NeitherYet(persona: true) },
        { "NoPortrait", PortraitLooks.NoPortrait(persona: true) },
    };

    [Theory]
    [MemberData(nameof(CoreLines))]
    public void A_help_line_kept_in_core_is_one_short_line(string name, string line) =>
        // Counted as shown: a name's marks (M32 step 2) are not characters on screen.
        Assert.True(ScreenNames.Plain(line).Length <= MaxLine + 15, $"{name} is {ScreenNames.Plain(line).Length} characters: {line}");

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
        Assert.Contains("Requires an NVIDIA graphics card.", Ui("Components/Models/PictureEngineBox.razor"));
    }

    [Fact]
    public void Warnings_found_in_step_5_stay_visible_as_warns()
    {
        // The standing warnings of the rest of the app (default 2: every warning stays visible).
        var privacy = Ui("Components/Library/PrivacySettings.razor");
        // Since M32 step 2 the line goes through Marked (names set apart).
        Assert.Equal(4, Regex.Matches(privacy, @"<Warn>(@LostSentence|<Marked Text=""@\(LostSentence\)"" />)").Count);
        Assert.Contains("<Warn>Your data will be stored as plain files again", privacy);
        Assert.Contains("<Warn>A new recovery key replaces the old one", privacy);
        Assert.Contains("<Warn>Links written by a model or found in a model card can point anywhere.</Warn>", Ui("Components/LinkGuard.razor"));
        Assert.Contains("<Warn>No model files in", Ui("Components/ModelPicker.razor"));
        Assert.Contains("<Warn Inline>That file isn’t on this PC anymore.</Warn>", Ui("Components/Library/AssistantPanel.razor"));
        Assert.Contains("<Warn Inline>The original file has moved or been deleted", Ui("Components/Documents/PassageViewer.razor"));
        Assert.Contains("<Warn>None yet. Documents can’t be searched until there is one.</Warn>", Ui("Components/Documents/SearchModelPanel.razor"));
        Assert.Contains("<Warn Inline>No model yet, so the microphone can’t be used.", Ui("Components/Voice/VoiceSettings.razor"));
        Assert.Contains("<Warn Inline>Load a model first", Ui("Pages/CharacterEditor.razor"));
        Assert.Contains("<Warn Inline>Load a model first", Ui("Pages/StoryEditor.razor"));
        // A chat whose documents cannot be searched says so in its panel, open or closed.
        Assert.Contains("Documents can’t be searched until there’s a document search model.", Ui("Components/Documents/DocumentsPanel.razor"));
    }

    [Fact]
    public void Step_5s_page_subtitles_are_gone()
    {
        // Item G: a subtitle that said what the page is for went; a fact (a chat's name, a story's kind) stays.
        foreach (var (file, words) in new[]
        {
            ("Pages/General.razor", "Questions, code and writing"), ("Pages/Characters.razor", "Personality chat driven"),
            ("Pages/GroupChat.razor", "Several characters in one scene"), ("Pages/CharacterEditor.razor", "Everything here is sent"),
            ("Pages/LoreEditor.razor", "Facts that are added"), ("Pages/Personas.razor", "Who you are in character chats"),
            ("Pages/Library.razor", "Ways to start a chat"), ("Pages/Documents.razor", "Collections of files that"),
            ("Pages/Search.razor", "Every chat, character chat and story on this PC"), ("Pages/Settings.razor", "changes apply immediately"),
            ("Pages/Story.razor", "Authored stories and interactive adventures"), ("Pages/StoryEditor.razor", "Choose the kind of story"),
        })
            Assert.DoesNotContain(words, Ui(file));
    }

    [Fact]
    public void The_faster_line_no_longer_says_make_one_like_this_makes_the_clip_again()
    {
        // Wrong since M28 step 2 (a put-back takes a new seed): Make one like this puts Faster back on.
        Assert.DoesNotContain("makes it again", VideoPanels.FasterAbout + ScreenNames.Plain(VideoPanels.FasterMore));
        Assert.Contains("puts Faster back on", ScreenNames.Plain(VideoPanels.FasterMore));
    }

    /// <summary>An ⓘ written right after a line's text, not inside the span that keeps it on the line's last word.</summary>
    private static readonly Regex LooseInfo = new(@"(?<!hint-tail""> )(?<=[^\s>""]\s?)<InfoButton", RegexOptions.CultureInvariant);

    [Fact]
    public void An_info_button_after_text_stays_on_the_last_word()
    {
        // M28 step 6: in Fireside the empty Video › Make page's ⓘ fell onto a line of its own. Written after text, an
        // InfoButton goes in <span class="hint-tail"> <InfoButton…/></span> (white-space: nowrap), as Hint does it.
        var loose = Directory.GetFiles(Path.Combine(Root, "src", "DogAI.UI"), "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("Hint.razor", StringComparison.Ordinal) && !f.EndsWith("InfoButton.razor", StringComparison.Ordinal))
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (f, i, line)))
            .Where(x => LooseInfo.IsMatch(x.line))
            .Select(x => $"{Path.GetFileName(x.f)}:{x.i + 1}")
            .ToList();
        Assert.Empty(loose);
    }

    [Fact]
    public void A_closed_panels_pill_leads_with_the_warning_inside_it()
    {
        // M28 step 6: the Assistant panel starts closed, so its warning (the model file is not on this PC) went unseen; a
        // warning in a closed panel shows in its summary too (M12). It goes first: Fireside's and Playhouse's narrow side
        // panels cut the pill at its end, and "1 collection · cannot search" lost its warning there.
        Assert.Equal("Model gone · Coder", ChatPanels.Warned("Coder", ChatPanels.ModelGone));
        Assert.Equal("Cannot search · 1 collection", ChatPanels.Warned(ChatPanels.DocumentsSummary(0, 1), ChatPanels.CannotSearch));
        Assert.Equal("Coder", ChatPanels.Warned("Coder", null));
        Assert.True(ChatPanels.ModelGone.Length <= 13 && ChatPanels.CannotSearch.Length <= 13, "a warning must fit Fireside's narrowest pill");

        var assistant = Ui("Components/Library/AssistantPanel.razor");
        Assert.Contains("Summary=\"@Summary\"", assistant);
        Assert.Contains("ChatPanels.Warned(a.Name, MissingModel(a) ? ChatPanels.ModelGone : null)", assistant);
        Assert.Contains("<Warn Inline>That file isn’t on this PC anymore.</Warn>", assistant);
        var documents = Ui("Components/Documents/DocumentsPanel.razor");
        Assert.Contains("ChatPanels.Warned(ChatPanels.DocumentsSummary(", documents);
        Assert.DoesNotContain("\" · cannot search\"", documents);
    }
}
