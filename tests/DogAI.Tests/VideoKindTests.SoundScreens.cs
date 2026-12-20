using DogAI.Core.Images;
using DogAI.Core.Video;
using DogAI.Engine.Video;

namespace DogAI.Tests;

/// <summary>
/// Sound on the screens (M40 step 3): the switch, remembered; one builder for every request, the last second a clip goes
/// on from included; what Continue the clip, Make one like this, Join and the queue carry; the words; and the page's own
/// lines that put a clip and its sound together only for the player and a saved file.
/// </summary>
public partial class VideoKindTests
{
    private static string PageSource(params string[] parts) =>
        File.ReadAllText(Path.Combine([TestPaths.Repo, "src", "DogAI.UI", .. parts])).Replace("\r\n", "\n");

    // ---- The switch ----

    [Fact]
    public async Task The_sound_switch_is_on_by_default_remembered_and_an_older_document_reads_on()
    {
        Assert.True(new VideoControls().Sound);
        var documents = new MemoryDocumentStore();
        // A document from before M40 step 3 has no Sound: on.
        await documents.SaveAsync(VideoChoices.Key, new VideoChoices.VideoDocument { Model = "Ltx23" });
        var choices = new VideoChoices(documents);
        await choices.LoadAsync();
        Assert.True(choices.Controls.Sound);
        // On is written as nothing; off is written, and read back off.
        await choices.SaveAsync(choices.Controls with { Faster = true });
        Assert.Null((await documents.LoadAsync<VideoChoices.VideoDocument>(VideoChoices.Key))!.Sound);
        await choices.SaveAsync(choices.Controls with { Sound = false });
        Assert.False((await documents.LoadAsync<VideoChoices.VideoDocument>(VideoChoices.Key))!.Sound);
        var again = new VideoChoices(documents);
        await again.LoadAsync();
        Assert.False(again.Controls.Sound);
        // Another save of something else keeps it.
        await again.SetSecondsAsync(VideoModelKind.Ltx23, 8);
        Assert.False((await documents.LoadAsync<VideoChoices.VideoDocument>(VideoChoices.Key))!.Sound);
    }

    [Fact]
    public void A_clip_has_sound_only_with_the_switch_a_model_that_makes_it_and_a_checkpoint_with_sound_parts()
    {
        Assert.True(VideoSound.On(true, VideoModelKind.Ltx23, true));
        Assert.False(VideoSound.On(false, VideoModelKind.Ltx23, true));
        Assert.False(VideoSound.On(true, VideoModelKind.Ltx23, false));
        Assert.False(VideoSound.On(true, VideoModelKind.Ltx23, null));
        Assert.False(VideoSound.On(true, VideoModelKind.Wan22Ti2v5B, true));
        Assert.False(VideoSound.On(true, VideoModelKind.Wan22I2vA14B, true));
        Assert.True(VideoSound.Shown(VideoModelKind.Ltx23));
        Assert.False(VideoSound.Shown(VideoModelKind.Wan22Ti2v5B) || VideoSound.Shown(VideoModelKind.Wan22I2vA14B));
    }

    // ---- One builder ----

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(10)]
    public void With_sound_off_a_lead_is_dropped_and_the_request_is_the_silent_one(int seconds)
    {
        var frame = TestJpegs.Make(960, 640);
        var silent = VideoRequests.For(VideoModelKind.Ltx23, Typed, VideoQuality.Quick, PictureShape.Wide, 7, frame, checkpoint: Checkpoint, seconds: seconds);
        Assert.Equal(silent, VideoRequests.For(VideoModelKind.Ltx23, Typed, VideoQuality.Quick, PictureShape.Wide, 7, frame, checkpoint: Checkpoint, seconds: seconds, sound: false, lead: TestSound.Lead()));
        Assert.False(silent.Sound);
        // The 5B and the 14B never get sound, or the second.
        foreach (var model in new[] { VideoModelKind.Wan22Ti2v5B, VideoModelKind.Wan22I2vA14B })
            Assert.Equal(VideoRequests.For(model, Typed, VideoQuality.Quick, PictureShape.Wide, 7, frame, seconds: 5),
                VideoRequests.For(model, Typed, VideoQuality.Quick, PictureShape.Wide, 7, frame, seconds: 5, sound: true, lead: TestSound.Lead()));
    }

    [Theory]
    [InlineData(5, 121)]
    [InlineData(7, 169)]
    [InlineData(8, 169)]
    [InlineData(10, 169)]
    [InlineData(15, 169)]
    public void A_clip_that_goes_on_from_a_second_is_made_in_one_go_of_at_most_seven_seconds(int seconds, int frames)
    {
        var lead = TestSound.Lead();
        var frame = TestJpegs.Make(960, 640);
        var asked = VideoRequests.For(VideoModelKind.Ltx23, Typed, VideoQuality.Quick, PictureShape.Wide, 7, frame, checkpoint: Checkpoint, seconds: seconds, sound: true, lead: lead);
        Assert.Equal((true, frames, (VideoPiece?)null), (asked.Sound, asked.Frames, asked.Piece));
        Assert.Same(lead, asked.Lead);
        // The frame stays: it is shown and kept (and it is what Join finds the clip before by); the engine isn't sent it.
        Assert.Same(frame, asked.StartFrame);
        Assert.Empty(asked.Problems());
        Assert.Equal(7, VideoLengths.MostWithLead(VideoModelKind.Ltx23));
        Assert.Equal([2, 3, 4, 5, 6, 7], VideoLengths.For(VideoModelKind.Ltx23).Where(l => VideoLengths.TakesLead(VideoModelKind.Ltx23, l)).Select(l => l.Seconds));
    }

    /// <summary>
    /// M40 step 4 (the review, the owner's choice): a clip going on from a longer one is held to one part of it when it
    /// can be, so the two can still be joined; after an 8-second clip it can't, and the line under the frame says so.
    /// </summary>
    [Fact]
    public void A_clip_going_on_from_a_longer_one_is_held_to_one_part_of_it_so_the_two_can_be_joined()
    {
        const VideoModelKind ltx = VideoModelKind.Ltx23;
        // A video of 10 or 15 seconds in five-second pieces: five seconds; the owner's own shorter length is kept.
        Assert.Equal(5, VideoLengths.OfWithLead(ltx, 10, partFrames: 121).Seconds);
        Assert.Equal(5, VideoLengths.OfWithLead(ltx, 15, partFrames: 121).Seconds);
        Assert.Equal(3, VideoLengths.OfWithLead(ltx, 3, partFrames: 121).Seconds);
        Assert.Equal(7, VideoLengths.OfWithLead(ltx, 7, partFrames: 121).Seconds);
        // After an 8-second clip no length can be joined to it: seven seconds, as before.
        Assert.Equal(7, VideoLengths.OfWithLead(ltx, 8, partFrames: 193).Seconds);
        Assert.Equal(7, VideoLengths.OfWithLead(ltx, 10).Seconds);
        Assert.False(VideoLengths.JoinsAfterLead(ltx, 193));
        Assert.True(VideoLengths.JoinsAfterLead(ltx, 121));
        var lead = TestSound.Lead() with { PartFrames = 121 };
        var asked = VideoRequests.For(ltx, Typed, VideoQuality.Quick, PictureShape.Wide, 7, TestJpegs.Make(960, 640), checkpoint: Checkpoint, seconds: 10, sound: true, lead: lead);
        Assert.Equal((121, (VideoPiece?)null), (asked.Frames, asked.Piece));
        // The part's frames are never sent: the script is the same as for a lead without them.
        Assert.Equal(SoundScript.Body(SoundModel, asked, 7).ToJsonString(), SoundScript.Body(SoundModel, asked with { Lead = lead with { PartFrames = null } }, 7).ToJsonString());
        var (frame, _) = VideoFrame.Of(TestJpegs.Make(960, 640), "the end of the clip before", continues: true, new VideoBefore(Try: 1), TestSound.Lead() with { PartFrames = 193 }, Checkpoint);
        Assert.Equal("The sound carries on from the clip before. This clip can be at most 7 seconds long, so it can’t be joined to that one.", VideoSound.FrameLine(frame, true, carried: true));
        Assert.Equal(" The next clip goes on from its last second, so the sound carries on. It’s held to 5 seconds, as long as one part of the clip before, so the two can be joined.", VideoSound.Continued(true, 5));
    }

    [Fact]
    public void A_frame_carries_its_second_only_to_a_clip_of_the_same_checkpoint()
    {
        var (frame, problem) = VideoFrame.Of(TestJpegs.Make(960, 640), "the end of the clip before", continues: true, new VideoBefore(Try: 1), TestSound.Lead(), Checkpoint);
        Assert.Null(problem);
        Assert.NotNull(frame!.LeadFor(VideoModelKind.Ltx23, Checkpoint));
        Assert.NotNull(frame.LeadFor(VideoModelKind.Ltx23, Checkpoint.Replace('/', '\\').ToUpperInvariant()));
        Assert.Null(frame.LeadFor(VideoModelKind.Ltx23, "another.safetensors"));
        Assert.Null(frame.LeadFor(VideoModelKind.Ltx23, null));
        Assert.Null(frame.LeadFor(VideoModelKind.Wan22Ti2v5B, Checkpoint));
        // A lead without its checkpoint is not held at all.
        Assert.Null(VideoFrame.Of(TestJpegs.Make(960, 640), "x", lead: TestSound.Lead()).Frame!.Lead);
    }

    // ---- Continue the clip, Make one like this ----

    [Fact]
    public async Task Continue_the_clip_carries_the_sound_on_from_a_clip_with_sound_and_starts_anew_without()
    {
        var (session, engine) = (new VideoSession(), Marked());
        var heard = await session.MakeAsync(engine, SoundModel, SoundAsked() with { Frames = 193 }, VideoEstimate.For(SoundAsked()));
        var (next, problem) = VideoContinue.Of(heard, TestJpegs.Make(960, 640, seed: 3));
        Assert.Null(problem);
        Assert.True(next!.Carries);
        // The clip's own length is remembered; the page holds it to seven seconds while the sound carries on.
        Assert.Equal((true, 8), (next.Sound, next.Controls.Seconds));
        Assert.Equal(next.Frame.Lead!.Sound, heard.Result.SoundEnd);
        // Continue the clip leaves the switch alone: what is said of sound is the page's, by what it will make.
        Assert.DoesNotContain("sound", VideoPanels.Continued(next, true));
        Assert.Equal(" The next clip goes on from its last second, so the sound carries on. A clip that does that is at most 7 seconds long.", VideoSound.Continued(true, 7));
        Assert.Equal(" It has no sound to go on from, so the next clip’s sound starts anew.", VideoSound.Continued(false, null));
        // Step 4 (from the review): a clip with sound made with another checkpoint than the one chosen says so.
        Assert.Equal(" It was made with another checkpoint, so the next clip’s sound starts anew.", VideoSound.Continued(false, null, otherCheckpoint: true));
        var page = PageSource("Pages", "VideoMake.razor");
        Assert.Contains("await SetAsync(here ? next.Controls with { Sound = _controls.Sound }", page);
        Assert.Contains("+ (SoundOn ? VideoSound.Continued(Lead is not null,", page);
        // The request the page builds from it goes on from that second, and the clip made from it still continues the first (Join finds it).
        session.Hold(next.Frame);
        var asked = VideoRequests.For(VideoModelKind.Ltx23, next.Sentence, VideoQuality.Quick, next.Frame.Shape, -1, next.Frame.Bytes, checkpoint: Checkpoint,
            seconds: next.Controls.Seconds, sound: true, lead: next.Frame.LeadFor(VideoModelKind.Ltx23, Checkpoint));
        Assert.Equal(169, asked.Frames);
        var second = await session.MakeAsync(engine, SoundModel, asked, VideoEstimate.For(asked));
        Assert.Equal(heard.Number, second.Continues!.Try);
        Assert.Null(session.JoinSoundLine(second));
        // Step 4 (from the review): another checkpoint chosen, the frame's sound isn't carried on, and the line says why.
        Assert.Null(next.Frame.LeadFor(VideoModelKind.Ltx23, "other.safetensors"));
        Assert.Equal(VideoSound.OtherCheckpoint, VideoSound.FrameLine(next.Frame, true, carried: false));

        // A clip of the same model made without sound: nothing to go on from.
        var quiet = await session.MakeAsync(engine, SoundModel, LtxAsked() with { Checkpoint = Checkpoint }, VideoEstimate.For(LtxAsked()));
        var (anew, _) = VideoContinue.Of(quiet, TestJpegs.Make(960, 640, seed: 4));
        Assert.Equal((false, false), (anew!.Carries, anew.Sound));
        // A clip with sound but no sound data (kept before its end was kept): the sound starts anew.
        var bare = heard with { Result = heard.Result with { SoundEnd = null } };
        var (fresh, _) = VideoContinue.Of(bare, TestJpegs.Make(960, 640, seed: 5));
        Assert.Equal((false, true), (fresh!.Carries, fresh.Sound));
        Assert.Equal("The clip before has no sound to go on from, so this clip’s sound starts anew.", VideoSound.FrameLine(fresh.Frame, true, carried: false));
        Assert.Null(VideoSound.FrameLine(fresh.Frame, soundOn: false, carried: false));
        // The 5B's clips say nothing of sound, and leave the switch alone.
        var fiveB = await session.MakeAsync(engine, VideoFolders.ModelFor(@"D:\m\video", VideoFiles.Wan22), VideoRequest.For("A fox.", VideoQuality.Quick, PictureShape.Wide, 9), VideoEstimate.For(VideoRequest.For("A fox.", VideoQuality.Quick, PictureShape.Wide, 9)));
        var (wan, _) = VideoContinue.Of(fiveB, TestJpegs.Make(960, 640, seed: 6));
        Assert.Null(wan!.Sound);
    }

    [Fact]
    public async Task Make_one_like_this_brings_the_switch_back_and_a_clip_that_went_on_from_a_second_comes_back_with_it()
    {
        var (session, engine) = (new VideoSession(), Marked());
        var first = await session.MakeAsync(engine, SoundModel, SoundAsked(), VideoEstimate.For(SoundAsked()));
        var (next, _) = VideoContinue.Of(first, TestJpegs.Make(960, 640, seed: 3));
        session.Hold(next!.Frame);
        var asked = VideoRequests.For(VideoModelKind.Ltx23, Typed, VideoQuality.Quick, PictureShape.Wide, -1, next.Frame.Bytes, checkpoint: Checkpoint, sound: true,
            lead: next.Frame.LeadFor(VideoModelKind.Ltx23, Checkpoint));
        var second = await session.MakeAsync(engine, SoundModel, asked, VideoEstimate.For(asked));
        var clip = second.ToKeep();
        clip.Id = 4;
        Assert.True(clip.HasLead);

        var (like, problem) = VideoLike.Of(clip);
        Assert.Null(problem);
        Assert.Equal((true, true), (like!.Sound, like.Controls.Sound));
        Assert.NotNull(like.Frame!.Lead);
        // With Keep under Seed the page builds the clip's own request again: the same script body.
        var again = VideoRequests.For(VideoModelKind.Ltx23, like.Sentence, VideoQuality.Quick, like.Frame.Shape, like.Kept.Seed!.Value, like.Frame.Bytes,
            checkpoint: like.Controls.Checkpoint, seconds: like.Controls.Seconds, sound: like.Controls.Sound, lead: like.Frame.LeadFor(VideoModelKind.Ltx23, like.Controls.Checkpoint));
        Assert.Equal(SoundScript.Body(SoundModel, clip.ToRequest(), clip.Seed).ToJsonString(), SoundScript.Body(SoundModel, again, clip.Seed).ToJsonString());

        // A clip kept silent comes back silent, and the note says how to make it again with its sound.
        var quiet = (await session.MakeAsync(engine, SoundModel, LtxAsked() with { Checkpoint = Checkpoint }, VideoEstimate.For(LtxAsked()))).ToKeep();
        var (silent, _) = VideoLike.Of(quiet);
        Assert.Equal((false, false), (silent!.Sound, silent.Controls.Sound));
        Assert.Contains("With **Enable sound** on and **Same seed** under **Seed**, **Generate** makes the same picture with its sound.", VideoPanels.PutBack(silent, true));
        Assert.DoesNotContain("Enable sound", VideoPanels.PutBack(like, true));
        // Step 4 (from the review): its checkpoint without sound parts can't make it with sound, so nothing is promised.
        Assert.DoesNotContain("Enable sound", VideoPanels.PutBack(silent, true, soundPossible: false));
        // With sound on and Keep, the picture's request is the silent one's with sound: the same frames, its sound added.
        var withSound = VideoRequests.For(VideoModelKind.Ltx23, silent.Sentence, VideoQuality.Quick, PictureShape.Wide, silent.Kept.Seed!.Value, checkpoint: Checkpoint, sound: true);
        Assert.Equal(quiet.ToRequest() with { Sound = true }, withSound);

        // The 5B's clips leave the switch as it is.
        var wan = (await session.MakeAsync(engine, VideoFolders.ModelFor(@"D:\m\video", VideoFiles.Wan22), VideoRequest.For("A fox.", VideoQuality.Quick, PictureShape.Wide, 9),
            VideoEstimate.For(VideoRequest.For("A fox.", VideoQuality.Quick, PictureShape.Wide, 9)))).ToKeep();
        Assert.Null(VideoLike.Of(wan).Like!.Sound);
    }

    // ---- Join, the queue ----

    [Fact]
    public async Task Join_says_beforehand_that_the_part_without_sound_is_silent()
    {
        var (session, engine) = (new VideoSession(), Marked());
        var heard = await session.MakeAsync(engine, SoundModel, SoundAsked(), VideoEstimate.For(SoundAsked()));
        var (next, _) = VideoContinue.Of(heard, TestJpegs.Make(960, 640, seed: 3));
        session.Hold(next!.Frame);
        var quiet = LtxAsked(next.Frame.Bytes) with { Checkpoint = Checkpoint };
        var second = await session.MakeAsync(engine, SoundModel, quiet, VideoEstimate.For(quiet));
        Assert.Equal("This clip has no sound, so its part of the joined video is silent.", session.JoinSoundLine(second));
        // A kept clip before is told by its facts.
        var kept = heard.ToKeep();
        kept.Id = 8;
        Assert.Equal("The clip before has no sound, so its part of the joined video is silent.", VideoSound.JoinLine(false, true));
        Assert.Null(VideoSound.JoinLine(true, true));
        Assert.Null(VideoSound.JoinLine(false, false));
        Assert.True(kept.HasSound);
    }

    [Fact]
    public void The_queue_keeps_the_switch_per_entry_and_an_entry_that_goes_on_from_a_second()
    {
        var queue = new VideoQueue();
        var (frame, _) = VideoFrame.Of(TestJpegs.Make(960, 640), "the end of the clip before", continues: true, new VideoBefore(Try: 1), TestSound.Lead(), Checkpoint);
        var (heard, problem) = queue.Add(Typed, frame, VideoQuality.Quick, PictureShape.Wide, false, 1, VideoModelKind.Ltx23, null, Checkpoint, 10, sound: true);
        Assert.Null(problem);
        Assert.Equal((true, 7, 1), (heard!.Sound, heard.Seconds, heard.Pieces));
        Assert.NotNull(heard.Request().Lead);
        Assert.Contains("with sound", QueueWords.Settings(heard));
        var (quiet, _) = queue.Add(Typed, frame, VideoQuality.Quick, PictureShape.Wide, false, 1, VideoModelKind.Ltx23, null, Checkpoint, 10, sound: false);
        Assert.Equal((false, 10, 2), (quiet!.Sound, quiet.Seconds, quiet.Pieces));
        Assert.Null(quiet.Request().Lead);
        Assert.False(quiet.Request().Sound);
        Assert.DoesNotContain("with sound", QueueWords.Settings(quiet));
        // The 5B never gets it.
        Assert.False(queue.Add("A fox.", null, VideoQuality.Quick, PictureShape.Wide, false, sound: true).Entry!.Sound);
    }

    // ---- What is said, and the page ----

    [Fact]
    public void The_sound_group_sits_after_length_with_the_owners_words_and_no_info_button()
    {
        var ids = VideoPanels.Folds.Select(f => f.Id).ToList();
        Assert.Equal(ids.IndexOf(VideoPanels.LengthGroup) + 1, ids.IndexOf(VideoSound.Group));
        Assert.Equal("Sound", VideoPanels.Title(VideoSound.Group));
        Assert.Equal("Enable sound", VideoSound.Switch);
        Assert.Equal("The clip gets sound to match: actions, speech and music. Describing the sound in your sentence helps.", VideoSound.About);
        Assert.Equal("This checkpoint has no sound parts, so its clips are silent.", VideoSound.NoParts);

        var page = PageSource("Pages", "VideoMake.razor");
        var group = page[page.IndexOf("@if (VideoSound.Shown(Model))", StringComparison.Ordinal)..];
        group = group[..group.IndexOf("</Fold>", StringComparison.Ordinal)];
        Assert.Contains("IconName=\"speaker\"", group);
        Assert.Contains("> Enable sound</label>", group);
        Assert.Contains("<Warn id=\"video-sound-none\">@VideoSound.NoParts</Warn>", group);
        Assert.Contains("<Hint id=\"video-sound-about\">@VideoSound.About</Hint>", group);
        Assert.DoesNotContain("InfoButton", group);
        Assert.DoesNotContain("Tip=", group);
        // Right after the Length group.
        Assert.True(page.IndexOf("Id=\"@VideoPanels.LengthGroup\"", StringComparison.Ordinal) < page.IndexOf("Id=\"@VideoSound.Group\"", StringComparison.Ordinal));
        Assert.True(page.IndexOf("Id=\"@VideoSound.Group\"", StringComparison.Ordinal) < page.IndexOf("Id=\"@VideoPanels.Loras\"", StringComparison.Ordinal));
        // Every clip's sound is a fact, said in the strip and in Kept videos.
        Assert.EndsWith("with or without sound.", VideoPanels.AboutClipsOf(VideoModelKind.Ltx23));
        Assert.EndsWith("without sound.", VideoPanels.AboutClipsOf(VideoModelKind.Wan22Ti2v5B));
    }

    [Fact]
    public void The_players_and_save_as_a_file_put_the_clip_and_its_sound_together_and_nothing_keeps_it()
    {
        var page = PageSource("Pages", "VideoMake.razor");
        var kept = PageSource("Components", "Video", "KeptVideos.razor");
        Assert.Contains("VideoSound.ForPlayer(result.Webm, result.Sound)", page);
        Assert.Contains("VideoSound.ForFile(shown.Result.Webm, shown.Result.Sound, out var why)", page);
        Assert.Contains("VideoSound.ForPlayer(webm, sound)", kept);
        Assert.Contains("VideoSound.ForFile(webm, sound, out var why)", kept);
        // Never written anywhere: neither file names a field that keeps the bytes with sound.
        Assert.DoesNotContain("_playable", page + kept);
        // The player: muted until the owner's own press turns the sound on, then remembered until DOG.ai closes;
        // muted again if the browser refuses to start one with its sound.
        var js = PageSource("wwwroot", "js", "video.js");
        Assert.Contains("export function play(el, bytes, withSound, picked)", js);
        Assert.Contains("setMuted(el, !(withSound && picked && heard));", js);
        // A clip that has just been made starts by itself, so always muted; only one the owner opened has its sound.
        Assert.Contains("!ReferenceEquals(playable, result.Webm), _picked == shown.Number);", page);
        Assert.Contains("@onclick=\"() => Pick(item)\"", page);
        Assert.Contains("!ReferenceEquals(playable, webm), true);", kept);
        Assert.Contains("if (el.muted === setTo.get(el)) return;", js);
        Assert.Contains("if (sounding.has(el)) heard = !el.muted;", js);
        Assert.Contains("setMuted(el, true);", js);
        // Only a refusal mutes: a start cut short by a pause or another clip leaves the owner's choice alone (the review).
        Assert.Contains("if (e?.name !== 'NotAllowedError' || addresses.get(el) !== url || el.muted) return;", js);
        // A clip whose sound was being written when a Draw started, the tab changed or the page went is not played.
        page = PageSource("Pages", "VideoMake.razor");
        Assert.Contains("if (_left.IsCancellationRequested || _kept || Busy || !ReferenceEquals(Session.Shown?.Result, result))", page);
        Assert.Contains("if (_playing != viewed.Id || _changing || _disposed) return;", PageSource("Components", "Video", "KeptVideos.razor"));
    }

    [Fact]
    public void A_clip_and_its_sound_are_one_file_for_the_player_and_a_saved_file_and_a_silent_one_is_as_it_is()
    {
        var webm = TestWebm.Engine("A", 960, 640, 121, 1);
        Assert.Same(webm, VideoSound.ForPlayer(webm, (ClipSound?)null));
        Assert.Same(webm, VideoSound.ForFile(webm, null, out var none));
        Assert.Null(none);
        var sound = TestSound.Wav(121);
        var both = VideoSound.ForFile(webm, sound, out var problem);
        Assert.Null(problem);
        Assert.NotNull(both);
        Assert.Equal(both, VideoSound.ForPlayer(webm, sound.Wav));
        // A sound that isn't the video's length: the player shows the picture alone, and nothing is saved.
        var wrong = TestSound.Wav(49);
        Assert.Same(webm, VideoSound.ForPlayer(webm, wrong));
        Assert.Null(VideoSound.ForFile(webm, wrong, out var why));
        Assert.StartsWith("The video and its sound couldn’t be put into one file.", why);
    }

    [Fact]
    public void Models_says_the_sound_file_is_made_with_the_copy_and_never_that_sound_is_left_out_for_good()
    {
        Assert.Equal($"Its sound file ({DogAI.Core.Models.Sizes.Gb(348_000_000)}) is made too, so its clips can have sound.", LtxWords.SoundLine(true, 348_000_000));
        Assert.Equal("Its sound file isn’t made yet. DOG.ai makes it the first time a clip with sound is made, in a few seconds.", LtxWords.SoundLine(true, null));
        Assert.Equal(LtxCheckpoints.NoSound, LtxWords.SoundLine(false, null));
        Assert.Contains($"DOG.ai’s copy of it with its sound file ({DogAI.Core.Models.Sizes.Gb(29_000_000_000)})", LtxWords.DeleteCheckpoint(29_100_000_000, 29_000_000_000, withSound: true));
        foreach (var state in new[] { "ready", "copy", "stale", "copying", "checking" })
            Assert.DoesNotContain("without", LtxWords.Line(state, "x", 3));
        var here = PageSource("Components", "Models", "LtxCheckpointsHere.razor");
        Assert.Contains("data-note=\"sound\"", here);
    }
}
