using DogAI.Core.Images;
using DogAI.Core.Text;
using DogAI.Core.Video;
using DogAI.Engine.Video;

namespace DogAI.Tests;

/// <summary>
/// The Video page with two models and video LoRAs (M37 step 4): what is remembered, the LoRAs in use, the finder's
/// list, a clip's facts, and how Make one like this, Continue the clip and the queue carry the model and the LoRAs.
/// Every LoRA name here is made up.
/// </summary>
public class VideoPageTests : IDisposable
{
    private const long Gb = 1L << 30;
    private static readonly VideoKind Kind = VideoKinds.I2vA14B;
    internal const VideoModelKind FiveB = VideoModelKind.Wan22Ti2v5B;
    internal const VideoModelKind A14B = VideoModelKind.Wan22I2vA14B;
    private const string Sentence = "A fox runs through the snow.";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-videopage-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static byte[] Frame(int seed = 1) => KeptPictureTests.Webp(960, 640, seed: seed);

    internal static VideoLoraFile File_(string path, VideoLoraKind kind = VideoLoraKind.Wan14B) =>
        new(path, @"D:\m\video\loras\" + path.Replace('/', '\\'), 1000, new DateTime(2026, 12, 10), new VideoLoraVerdict(kind, "", 32, 800));

    /// <summary>A pair for the 14B, a single file for it, a Wan 2.1 I2V one, one half alone, and a LoRA for the 5B.</summary>
    internal static IReadOnlyList<VideoLoraItem> Items(Func<string, VideoLoraNote>? notes = null) => VideoLoraPairs.Match(
    [
        File_("sub/Kestrel_high.safetensors"), File_("sub/Kestrel_low.safetensors"),
        File_("Saltmere drift.safetensors"),
        File_("Oldharbour.safetensors", VideoLoraKind.Wan21I2v),
        File_("Lantern_low.safetensors"),
        File_("Thistle.safetensors", VideoLoraKind.Wan5B),
    ], notes);

    // ── What is remembered ──

    [Fact]
    public void The_document_holds_the_model_and_the_loras_in_use_and_still_no_sentence()
    {
        Assert.Equal(["Checkpoint", "Faster", "Lengths", "Loras", "Model", "Quality", "Shape", "Sound"], typeof(VideoChoices.VideoDocument).GetProperties().Select(p => p.Name).Order());
        Assert.Equal(["Path", "Strength"], typeof(VideoChoices.VideoLoraChoice).GetProperties().Select(p => p.Name).Order());
        Assert.Equal(["Checkpoint", "Faster", "Model", "Quality", "Seconds", "Seed", "Shape", "Sound"], typeof(VideoControls).GetProperties().Select(p => p.Name).Order());
        // A document from before M37 reads as the 5B.
        Assert.Equal(FiveB, new VideoControls().Model);
    }

    [Fact]
    public async Task The_model_and_each_models_loras_are_remembered_and_one_save_never_drops_the_other()
    {
        var docs = new MemoryDocumentStore();
        var choices = new VideoChoices(docs);
        await choices.LoadAsync();
        Assert.Empty(choices.LorasFor(A14B));

        await choices.SaveAsync(new VideoControls(VideoQuality.Quick, PictureShape.Wide, null, false, A14B));
        await choices.SetLorasAsync(A14B, [new(@"sub\Kestrel_high.safetensors", 0.8), new("Saltmere drift.safetensors")]);
        await choices.SetLorasAsync(FiveB, [new("Thistle.safetensors", 1.2)]);
        // A change of shape writes the document again: the LoRAs must still be in it.
        await choices.SaveAsync(choices.Controls with { Shape = PictureShape.Tall });
        // And a change of LoRAs must keep the controls.
        await choices.SetLorasAsync(FiveB, [new("Thistle.safetensors", 1.5)]);

        var again = new VideoChoices(docs);
        await again.LoadAsync();
        Assert.Equal(new VideoControls(VideoQuality.Quick, PictureShape.Tall, null, false, A14B), again.Controls);
        Assert.Equal([new VideoLoraUse("sub/Kestrel_high.safetensors", 0.8), new VideoLoraUse("Saltmere drift.safetensors")], again.LorasFor(A14B));
        Assert.Equal([new VideoLoraUse("Thistle.safetensors", 1.5)], again.LorasFor(FiveB));

        // Taking the last one out forgets the model's list.
        await again.SetLorasAsync(FiveB, []);
        var third = new VideoChoices(docs);
        await third.LoadAsync();
        Assert.Empty(third.LorasFor(FiveB));
        Assert.Equal(2, third.LorasFor(A14B).Count);
    }

    [Fact]
    public async Task What_could_not_have_been_saved_is_left_out_of_the_loras()
    {
        var docs = new MemoryDocumentStore();
        var choices = new VideoChoices(docs);
        await choices.SetLorasAsync(A14B,
        [
            new(@"C:\elsewhere\a.safetensors"), new("../up.safetensors"), new("notes.txt"), new("fine.safetensors", 0), new("fine.safetensors", 2.5),
            new("fine.safetensors", double.NaN), new("Fine.safetensors", 0.6), new("fine.safetensors", 0.9),
        ]);
        Assert.Equal([new VideoLoraUse("Fine.safetensors", 0.6)], choices.LorasFor(A14B));

        // A damaged document: a model that does not exist, a list with nothing usable in it.
        await docs.SaveAsync(VideoChoices.Key, new
        {
            Quality = 0, Shape = 2, Model = "Wan99",
            Loras = new Dictionary<string, object[]>
            {
                ["Wan99"] = [new { Path = "a.safetensors", Strength = 1.0 }],
                ["Wan22I2vA14B"] = [new { Path = "/rooted.safetensors", Strength = 1.0 }, new { Path = "b.safetensors", Strength = 0.7 }],
                ["Wan22Ti2v5B"] = [new { Path = "c.txt", Strength = 1.0 }],
            },
        });
        await choices.LoadAsync();
        Assert.Equal(FiveB, choices.Controls.Model);
        Assert.Equal([new VideoLoraUse("b.safetensors", 0.7)], choices.LorasFor(A14B));
        Assert.Empty(choices.LorasFor(FiveB));

        // A document from before M37 has neither.
        await docs.SaveAsync(VideoChoices.Key, new { Quality = 1, Shape = 1, Faster = true });
        await choices.LoadAsync();
        Assert.Equal(new VideoControls(VideoQuality.Better, PictureShape.Square, null, true), choices.Controls);
        Assert.Empty(choices.LorasFor(A14B));
    }

    // ── The LoRAs in use ──

    [Fact]
    public void A_lora_in_use_is_sent_as_its_files_are_matched_now_and_never_when_gone_or_for_the_other_model()
    {
        var items = Items();
        IReadOnlyList<VideoLoraUse> uses = [];
        var pair = VideoLoraUses.ItemOf(items, "sub/Kestrel_low.safetensors")!;
        Assert.True(pair.IsPair);
        uses = VideoLoraUses.Add(uses, pair, 0.8);
        uses = VideoLoraUses.Add(uses, VideoLoraUses.ItemOf(items, "Saltmere drift.safetensors")!, 1);
        uses = VideoLoraUses.Add(uses, pair, 1.5);   // already in use: stays where and as it is
        Assert.Equal([new VideoLoraUse("sub/Kestrel_high.safetensors", 0.8), new VideoLoraUse("Saltmere drift.safetensors")], uses);

        var rows = VideoLoraUses.Rows(uses, items, A14B);
        Assert.All(rows, r => Assert.True(r.Sent));
        var sent = VideoLoraUses.Request(rows, A14B)!;
        // A pair is its two files, one for each expert; a file with neither word goes to both.
        Assert.Equal(
            [("sub/Kestrel_high.safetensors", 0.8, VideoLoraRole.High), ("sub/Kestrel_low.safetensors", 0.8, VideoLoraRole.Low), ("Saltmere drift.safetensors", 1.0, VideoLoraRole.Both)],
            sent.Select(l => (l.Path, l.Strength, l.Role)));
        Assert.Equal(3, VideoLoraUses.Files(rows, A14B));
        Assert.Empty(Kind.Request(Sentence, PictureShape.Wide, 5, Frame(), sent).Problems());

        // A fourth file fits; a pair on top of three files does not.
        Assert.Null(VideoLoraUses.AddProblem(rows, VideoLoraUses.ItemOf(items, "Lantern_low.safetensors")!, A14B));
        var three = VideoLoraUses.Rows([.. uses, new("Lantern_low.safetensors")], items, A14B);
        Assert.Equal(4, VideoLoraUses.Files(three, A14B));
        Assert.Equal(VideoLoraUses.Full, VideoLoraUses.AddProblem(three, VideoLoraUses.ItemOf(items, "Oldharbour.safetensors")!, A14B));
        Assert.Equal("A clip takes at most 4 LoRA files, and a pair is two. Take one out to use another.", VideoLoraUses.Full);
        Assert.Empty(ScreenNames.Names(VideoLoraUses.Full));

        // Gone from the folder, or made for the other model: shown, never sent.
        var mixed = VideoLoraUses.Rows([new("Gone.safetensors"), new("Thistle.safetensors"), new("Saltmere drift.safetensors", 0.5)], items, A14B);
        Assert.Equal([(true, false, false), (false, true, false), (false, false, true)], mixed.Select(r => (r.Missing, r.OtherModel, r.Sent)));
        Assert.Equal([("Saltmere drift.safetensors", 0.5)], VideoLoraUses.Request(mixed, A14B)!.Select(l => (l.Path, l.Strength)));
        Assert.Null(VideoLoraUses.Request(VideoLoraUses.Rows([new("Gone.safetensors")], items, A14B), A14B));
        // The same list on the 5B sends only the 5B's LoRA, for its one stage.
        var onFiveB = VideoLoraUses.Request(VideoLoraUses.Rows([new("Thistle.safetensors"), new("Saltmere drift.safetensors")], items, FiveB), FiveB)!;
        Assert.Equal([("Thistle.safetensors", VideoLoraRole.Both)], onFiveB.Select(l => (l.Path, l.Role)));

        // Strength and removal go by the LoRA's path, any case and either slash.
        uses = VideoLoraUses.WithStrength(uses, @"SUB\kestrel_high.safetensors", 3);
        Assert.Equal(VideoLoras.MaxStrength, uses[0].Strength);
        Assert.Equal(VideoLoraUses.LeastStrength, VideoLoraUses.Held(-1));
        Assert.Equal(1, VideoLoraUses.Held(double.NaN));
        Assert.Equal(0.35, VideoLoraUses.Held(0.349));
        Assert.Equal([new VideoLoraUse("Saltmere drift.safetensors")], VideoLoraUses.Remove(uses, "sub/Kestrel_high.safetensors"));
    }

    [Fact]
    public void A_use_follows_its_file_when_the_owner_changes_the_match()
    {
        // The pair was taken; then the owner says the low file is by itself. The use is the high file's, alone now.
        IReadOnlyList<VideoLoraUse> uses = [new("sub/Kestrel_high.safetensors", 0.8)];
        var apart = Items(p => p.EndsWith("Kestrel_low.safetensors", StringComparison.Ordinal) ? new VideoLoraNote(Partner: VideoLoraNote.NoPartner) : VideoLoraNote.None);
        var row = Assert.Single(VideoLoraUses.Rows(uses, apart, A14B));
        Assert.False(row.Item!.IsPair);
        Assert.Equal([("sub/Kestrel_high.safetensors", VideoLoraRole.High)], VideoLoraUses.Request([row], A14B)!.Select(l => (l.Path, l.Role)));

        // Two uses that have become one LoRA (two halves the owner matched since) are one row, the first.
        var joined = VideoLoraUses.Rows([new("sub/Kestrel_low.safetensors", 0.6), new("sub/Kestrel_high.safetensors", 0.9)], Items(), A14B);
        Assert.Equal(0.6, Assert.Single(joined).Use.Strength);
    }

    [Fact]
    public void A_clips_own_lora_list_comes_back_as_uses_that_send_the_same_list()
    {
        var items = Items();
        var uses = new List<VideoLoraUse> { new("sub/Kestrel_high.safetensors", 0.8), new("Oldharbour.safetensors", 1.2), new("Lantern_low.safetensors") };
        var sent = VideoLoraUses.Request(VideoLoraUses.Rows(uses, items, A14B), A14B)!;
        var request = Kind.Request(Sentence, PictureShape.Wide, 77, Frame(), sent);
        var clip = Clip.Of(ClipOwners.Video, ClipOwners.VideoOwner, VideoFiles.For(A14B), request, new VideoResult(TestWebm.Make(960, 640, 81, 3), 960, 640, 81, 16, 77));

        // Make one like this, then Keep under Seed: the clip's own request.
        var (like, problem) = VideoLike.Of(clip);
        Assert.Null(problem);
        Assert.Equal((A14B, PictureShape.Wide, (long?)null, 77L), (like!.Controls.Model, like.Controls.Shape, like.Controls.Seed, like.Seed));
        var back = VideoLoraUses.FromRequest(like.Loras, items);
        Assert.Equal(uses, back);
        var again = VideoLoraUses.Request(VideoLoraUses.Rows(back, items, A14B), A14B);
        Assert.True(VideoLoraUses.Same(again, clip.ToRequest().Loras, A14B));
        var rebuilt = VideoRequests.For(like.Kept.Model, like.Sentence, like.Kept.Quality, like.Kept.Shape, like.Kept.Seed ?? -1, like.Frame?.Bytes, like.Kept.Faster, again);
        Assert.Equal(DogAI.Engine.Images.SdApi.VideoBody(clip.ToRequest(), 77).ToJsonString(), DogAI.Engine.Images.SdApi.VideoBody(rebuilt, 77).ToJsonString());

        // A file that is gone since stays as a use of its own (its row says "not found"), and the list is not the same anymore.
        var fewer = Items().Where(i => !i.Path.StartsWith("Oldharbour", StringComparison.Ordinal)).ToList();
        var partly = VideoLoraUses.FromRequest(like.Loras, fewer);
        Assert.Equal(["sub/Kestrel_high.safetensors", "Oldharbour.safetensors", "Lantern_low.safetensors"], partly.Select(u => u.Path));
        var rows = VideoLoraUses.Rows(partly, fewer, A14B);
        Assert.True(rows[1].Missing);
        Assert.False(VideoLoraUses.Same(VideoLoraUses.Request(rows, A14B), clip.ToRequest().Loras, A14B));
        // A pair taken apart since still sends its two files, each for its own expert: the same clip.
        var apart = Items(p => p.EndsWith("Kestrel_low.safetensors", StringComparison.Ordinal) ? new VideoLoraNote(Partner: VideoLoraNote.NoPartner) : VideoLoraNote.None);
        Assert.True(VideoLoraUses.Same(VideoLoraUses.Request(VideoLoraUses.Rows(VideoLoraUses.FromRequest(like.Loras, apart), apart, A14B), A14B), clip.ToRequest().Loras, A14B));
        // A file the owner has since said is for both experts sends another list.
        var both = Items(p => p.StartsWith("Lantern", StringComparison.Ordinal) ? new VideoLoraNote(Role: VideoLoraRole.Both) : VideoLoraNote.None);
        Assert.False(VideoLoraUses.Same(VideoLoraUses.Request(VideoLoraUses.Rows(VideoLoraUses.FromRequest(like.Loras, both), both, A14B), A14B), clip.ToRequest().Loras, A14B));
        Assert.True(VideoLoraUses.Same(null, [], A14B));
    }

    // ── The finder's list, and names ──

    [Fact]
    public async Task The_finder_lists_only_what_fits_the_model_by_the_one_finder_rule()
    {
        var catalog = new VideoLoraCatalog(new MemoryDocumentStore());
        await catalog.LoadAsync();
        var items = Items();
        var pair = VideoLoraUses.ItemOf(items, "sub/Kestrel_high.safetensors")!;
        await catalog.SetItemAsync(pair, "Hovering", "Birds", "kestrel hover, wings spread", 0.8);
        await catalog.SetStarAsync(VideoLoraUses.ItemOf(items, "Saltmere drift.safetensors")!, true);

        var fitting = VideoLoraFinder.Fitting(items, A14B);
        Assert.Equal(["sub/Kestrel_high.safetensors", "Saltmere drift.safetensors", "Oldharbour.safetensors", "Lantern_low.safetensors"], fitting.Select(i => i.Path));
        Assert.Equal(["Thistle.safetensors"], VideoLoraFinder.Fitting(items, FiveB).Select(i => i.Path));

        // Found by the owner's name, the group, a trigger word and the file's name; a pair without a name by what its files share.
        string[] Found(string typed, params string[] inUse) =>
            [.. VideoLoraFinder.Offered(fitting, catalog, inUse, typed).Listing.Sections.SelectMany(s => s.Items).Select(l => l.Path).Distinct()];
        Assert.Equal(["sub/Kestrel_high.safetensors"], Found("hover"));
        Assert.Equal(["sub/Kestrel_high.safetensors"], Found("birds"));
        Assert.Equal(["sub/Kestrel_high.safetensors"], Found("wings"));
        Assert.Equal(["sub/Kestrel_high.safetensors"], Found("kestrel"));
        Assert.Equal(["Saltmere drift.safetensors"], Found("drift"));
        Assert.Empty(Found("thistle"));
        // One in use is not offered again, and the line says the words found it.
        var offer = VideoLoraFinder.Offered(fitting, catalog, ["sub/Kestrel_high.safetensors"], "kestrel");
        Assert.Empty(offer.Listing.Sections.SelectMany(s => s.Items));
        Assert.Equal(1, offer.InUseFound);
        // Nothing typed: the starred one first.
        Assert.Equal("Saltmere drift.safetensors", VideoLoraFinder.Offered(fitting, catalog, [], "").Listing.Sections[0].Items[0].Path);
        Assert.Equal("Lantern", VideoLoraFinder.Entry(VideoLoraUses.ItemOf(items, "Lantern_low.safetensors")!, catalog).OwnName ?? "Lantern");
        Assert.Equal("Kestrel", VideoLoraFinder.Entry(pair, new VideoLoraCatalog()).OwnName);
    }

    [Fact]
    public async Task A_clips_loras_are_named_once_each_a_pair_as_one_by_the_owners_names()
    {
        VideoLora[] loras =
        [
            new("sub/Kestrel_high.safetensors", 0.8, VideoLoraRole.High), new("sub/Kestrel_low.safetensors", 0.8, VideoLoraRole.Low),
            new("Saltmere drift.safetensors"), new("Lantern_low.safetensors", 1, VideoLoraRole.Low),
        ];
        Assert.Equal([("Kestrel", 0.8), ("Saltmere drift", 1.0), ("Lantern_low", 1.0)], VideoLoraNames.Of(loras, null));
        Assert.Equal("LoRAs Kestrel at 0.8, Saltmere drift and Lantern_low", VideoLoraNames.Facts(loras, null));
        Assert.Equal("3 LoRAs", VideoLoraNames.Count(loras));
        Assert.Equal("LoRA Saltmere drift", VideoLoraNames.Facts([loras[2]], null));
        Assert.Equal("1 LoRA", VideoLoraNames.Count([loras[0], loras[1]]));
        Assert.Null(VideoLoraNames.Facts(null, null));
        Assert.Null(VideoLoraNames.Count([]));

        // The owner's name wins, also for a file that is gone; two halves at different strengths are two LoRAs.
        var catalog = new VideoLoraCatalog(new MemoryDocumentStore());
        await catalog.LoadAsync();
        await catalog.SetNameAsync("sub/Kestrel_low.safetensors", "Hovering");
        await catalog.SetNameAsync("Saltmere drift.safetensors", "Salt");
        Assert.Equal("LoRAs Hovering at 0.8, Salt and Lantern_low", VideoLoraNames.Facts(loras, catalog));
        VideoLora[] uneven = [new("A_high.safetensors", 1, VideoLoraRole.High), new("A_low.safetensors", 0.5, VideoLoraRole.Low)];
        Assert.Equal(2, VideoLoraNames.Of(uneven, null).Count);
        // Halves the owner matched by hand, whose names share nothing.
        await catalog.SetPartnerAsync("Oak_high.safetensors", "Elm_low.safetensors");
        VideoLora[] chosen = [new("Oak_high.safetensors", 1, VideoLoraRole.High), new("Elm_low.safetensors", 1, VideoLoraRole.Low)];
        Assert.Single(VideoLoraNames.Of(chosen, catalog));
    }

    // ── The request, one place ──

    [Fact]
    public void Draw_add_to_queue_and_the_queue_build_one_request_and_the_5Bs_is_as_ever()
    {
        foreach (var quality in Enum.GetValues<VideoQuality>())
        foreach (var shape in Enum.GetValues<PictureShape>())
        foreach (var faster in new[] { false, true })
        {
            // Without a LoRA the 5B's request is the very record of before the step, so its body is too.
            Assert.Equal(VideoRequest.For(Sentence, quality, shape, 9, null, faster), VideoRequests.For(FiveB, Sentence, quality, shape, 9, null, faster));
            Assert.Equal(VideoRequest.For(Sentence, quality, shape, 9, null, faster), VideoRequests.For(FiveB, Sentence, quality, shape, 9, null, faster, []));
            Assert.Equal(VideoRequest.SizeOf(quality, shape), VideoRequests.SizeOf(FiveB, quality, shape));
            // A kind has one level: neither the quality nor Faster reaches it.
            var kind = VideoRequests.For(A14B, Sentence, quality, shape, 9, Frame(), faster);
            Assert.Equal(Kind.Request(Sentence, shape, 9, kind.StartFrame), kind);
            Assert.False(kind.Faster);
            Assert.Equal(VideoKind.SizeOf(shape), VideoRequests.SizeOf(A14B, quality, shape));
        }
        VideoLora[] one = [new("Thistle.safetensors", 0.7)];
        var with = VideoRequests.For(FiveB, Sentence, VideoQuality.Quick, PictureShape.Wide, 9, null, false, one);
        Assert.Equal(one, with.Loras);
        Assert.Equal(VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide, 9), with with { Loras = null });
        // The 14B without a first frame says what to press, with the button's name set apart.
        var noFrame = VideoRequests.For(A14B, Sentence, VideoQuality.Quick, PictureShape.Wide);
        Assert.Equal([VideoKindWords.NeedsFrame(Kind)], noFrame.Problems());
        Assert.Equal(["Add a first frame…"], ScreenNames.Names(VideoKindWords.NeedsFrame(Kind)));
    }

    // ── Make one like this, Continue the clip ──

    [Fact]
    public void A_kept_clip_and_a_continued_one_carry_their_model_and_loras()
    {
        VideoLora[] loras = [new("Saltmere drift.safetensors", 0.6)];
        var request = Kind.Request(Sentence, PictureShape.Tall, 31, KeptPictureTests.Webp(640, 960), loras);
        var made = new VideoTry(1, request, new VideoResult(TestWebm.Make(640, 960, 81, 3), 640, 960, 81, 16, 31), TimeSpan.FromSeconds(93), 95);
        var (next, problem) = VideoContinue.Of(made, TestJpegs.Make(640, 960));
        Assert.Null(problem);
        Assert.Equal((A14B, PictureShape.Tall, (long?)null), (next!.Controls.Model, next.Controls.Shape, next.Controls.Seed));
        Assert.Equal(loras, next.Loras);

        // A 5B clip stays the 5B's, with its quality and Faster, and its LoRA.
        var plain = VideoRequests.For(FiveB, Sentence, VideoQuality.Better, PictureShape.Wide, 5, null, true, [new("Thistle.safetensors")]);
        var kept = Clip.Of(ClipOwners.Video, 0, VideoFiles.Wan22, plain, new VideoResult(TestWebm.Make(1216, 832, 121, 3), 1216, 832, 121, 24, 5));
        var (like, _) = VideoLike.Of(kept);
        Assert.Equal(new VideoControls(VideoQuality.Better, PictureShape.Wide, null, true, FiveB), like!.Controls);
        Assert.Equal(["Thistle.safetensors"], like.Loras!.Select(l => l.Path));

        // The notes.
        var kindLike = VideoLike.Of(made.ToKeep()).Like!;
        Assert.Equal("The saved video’s sentence, first frame, model, shape, length and LoRAs are back, with a new seed. **Generate** makes another clip like it. Press **Same seed** under **Seed** for the same clip (seed 31).",
            VideoPanels.PutBack(kindLike, betterOffered: true));
        // A LoRA matched another way since: Keep gives the seed, and nothing promises the same clip.
        Assert.Equal("The saved video’s sentence, first frame, model, shape, length and LoRAs are back, with a new seed. **Generate** makes another clip like it. Press **Same seed** under **Seed** for its own seed (31).",
            VideoPanels.PutBack(kindLike, true, sameLoras: false));
        var left = VideoPanels.PutBack(kindLike, true, sameLoras: false, [("Salt*", true), ("Thistle", false), ("Oak", false)]);
        Assert.EndsWith(" The LoRA Salt\\* isn’t in the video LoRA folder anymore, so DOG.ai leaves it out. The LoRAs Thistle and Oak were made for another video model, so DOG.ai leaves them out.", left);
        Assert.DoesNotContain("the same clip", left);
        Assert.Equal(["Generate", "Same seed", "Seed"], ScreenNames.Names(left));
        // The 5B's note is the one it had.
        Assert.Equal("The saved video’s sentence, quality, shape and length are back, with **Faster** and a new seed. **Generate** makes another clip like it. Press **Same seed** under **Seed** for the same clip (seed 5).",
            VideoPanels.PutBack(like with { Loras = null }, true));
        Assert.Contains("sentence, quality, shape, length and LoRAs are back", VideoPanels.PutBack(like, true));

        Assert.Equal("This video was made with Wan 2.2 I2V 14B, which isn’t on this PC. Get it in **Models › Get models › Video**.", VideoPanels.ModelNotHere(A14B));
        Assert.Contains("sentence, first frame, model, shape and LoRAs go to the Create tab", VideoPanels.LikeTitle(1, A14B));
        Assert.Contains("sentence, first frame, quality, shape and Faster go to the Create tab", VideoPanels.LikeTitle(1));
        Assert.DoesNotContain("**", VideoPanels.LikeTitle(2, A14B));

        // Continued across models: said only when the next clip is made with another model.
        Assert.DoesNotContain("isn’t on this PC", VideoPanels.Continued(next, true));
        Assert.DoesNotContain("isn’t on this PC", VideoPanels.Continued(next, true, A14B));
        Assert.Contains(" It was made with Wan 2.2 I2V 14B, which isn’t on this PC, so the next clip is made with Wan 2.2 TI2V-5B.", VideoPanels.Continued(next, true, FiveB));
    }

    // ── A clip's facts, the status line ──

    [Fact]
    public void A_clips_facts_name_the_model_with_one_level_and_its_loras()
    {
        VideoLora[] loras = [new("sub/Kestrel_high.safetensors", 0.8, VideoLoraRole.High), new("sub/Kestrel_low.safetensors", 0.8, VideoLoraRole.Low)];
        var request = Kind.Request(Sentence, PictureShape.Wide, 31, Frame(), loras);
        var made = new VideoTry(2, request, new VideoResult(TestWebm.Make(960, 640, 81, 3), 960, 640, 81, 16, 31), TimeSpan.FromSeconds(93), 95);
        Assert.Equal("Try 2 · 960 × 640 · 5 s · Wan 2.2 I2V 14B · LoRA Kestrel at 0.8 · seed 31 · from a picture · made in 1 min 33 s", VideoPanels.Meta(made));
        var kept = VideoPanels.KeptMeta(made.ToKeep(), new DateTime(2026, 12, 11, 14, 3, 0));
        Assert.StartsWith("960 × 640 · 5 s · Wan 2.2 I2V 14B · LoRA Kestrel at 0.8 · seed 31 · from a picture · ", kept);
        Assert.EndsWith(" · saved 11 Dec 2026, 14:03", kept);

        // The 5B's facts are as they were, with a LoRA when it has one.
        var plain = VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide, 123, null, true);
        var five = new VideoTry(1, plain, new VideoResult(TestWebm.Make(960, 640, 121, 3), 960, 640, 121, 24, 123), TimeSpan.FromSeconds(149), 146);
        Assert.Equal("Try 1 · 960 × 640 · 5 s · Quick · Faster · seed 123 · made in 2 min 29 s", VideoPanels.Meta(five));
        Assert.Equal("Try 1 · 960 × 640 · 5 s · Quick · Faster · LoRA Thistle · seed 123 · made in 2 min 29 s",
            VideoPanels.Meta(five with { Request = plain with { Loras = [new("Thistle.safetensors")] } }));

        // The status line beside Draw.
        var estimate = VideoEstimate.For(request);
        Assert.Equal($"{VideoPanels.EstimateLine(estimate)} · Wan 2.2 I2V 14B · 960 × 640 · 1 LoRA", VideoPanels.Ready(estimate, Kind, PictureShape.Wide, VideoLoraNames.Count(loras)));
        Assert.Equal($"{VideoPanels.EstimateLine(estimate)} · Wan 2.2 I2V 14B · 640 × 960", VideoPanels.Ready(estimate, Kind, PictureShape.Tall));
        var quick = VideoEstimate.For(plain);
        Assert.Equal(VideoPanels.Ready(quick, VideoQuality.Quick, PictureShape.Wide, true) + " · 2 LoRAs", VideoPanels.Ready(quick, VideoQuality.Quick, PictureShape.Wide, true, "2 LoRAs"));
        Assert.Equal("960 × 640", VideoPanels.SizeWords(A14B, VideoQuality.Better, PictureShape.Wide));
        Assert.Equal("1216 × 832", VideoPanels.SizeWords(FiveB, VideoQuality.Better, PictureShape.Wide));
        Assert.Equal("Clips are 2 to 15 seconds long, at 16 frames a second, without sound.", VideoPanels.AboutClipsOf(A14B));
        Assert.Equal(VideoPanels.AboutClips, VideoPanels.AboutClipsOf(FiveB));
    }

    [Fact]
    public void The_side_panel_has_a_model_group_and_a_loras_group_and_their_words_name_real_labels()
    {
        Assert.Equal(["video-model", "video-length", "video-sound", "video-uses", "video-quality", "video-shape", "video-faster", "video-seed"], VideoPanels.Folds.Select(f => f.Id));
        Assert.Equal(["Model", "Length", "Sound", "LoRAs", "Quality", "Shape", "Faster", "Seed"], VideoPanels.Folds.Select(f => f.Title));
        Assert.Equal(["Quality", "Faster"], ScreenNames.Names(VideoPanels.ModelMore(A14B)));
        Assert.Equal(["Quick", "Better"], ScreenNames.Names(VideoPanels.ModelMore(FiveB)));
        Assert.Equal(["Models › Installed › Video › LoRAs"], ScreenNames.Names(VideoPanels.LorasMore));
        var half = VideoLoraUses.ItemOf(Items(), "Lantern_low.safetensors")!;
        Assert.Equal(["Settings", "Models › Installed › Video › LoRAs"], ScreenNames.Names(VideoPanels.HalfOnly(half)));
        Assert.StartsWith("This file is for the low-noise model only, and no other half was found for it.", VideoPanels.HalfOnly(half));
        Assert.EndsWith(", so DOG.ai leaves it out.", VideoPanels.OtherModel(VideoLoraKind.Wan5B, A14B));
        foreach (var line in new[] { VideoPanels.ModelAbout(A14B), VideoPanels.ModelAbout(FiveB), VideoPanels.LorasAbout })
            Assert.InRange(line.Length, 10, 90);
        Assert.Equal("Wan 2.2 I2V 14B isn’t on this PC. Get it in", VideoPanels.ModelElsewhere(A14B));
    }

    // ── The lines before Draw ──

    [Fact]
    public void The_line_before_draw_is_the_coordinators_own_check_in_its_own_words()
    {
        var plain = Kind.Request(Sentence, PictureShape.Wide, 1, Frame());
        var with = Kind.Request(Sentence, PictureShape.Wide, 1, Frame(), [new("A_high.safetensors", 1, VideoLoraRole.High), new("A_low.safetensors", 1, VideoLoraRole.Low)]);
        static CardMemory Card(double free, double ram, double total = 24, double chat = 0, double? commit = null) =>
            new((long)(total * Gb), (long)(free * Gb), 0, (long)(chat * Gb), (long)(ram * Gb), FreeCommitBytes: commit is { } c ? (long)(c * Gb) : null);

        // Nothing measured, or enough of everything: no line.
        Assert.Null(VideoKindWords.BeforeDraw(Kind, plain, null));
        Assert.Null(VideoKindWords.BeforeDraw(Kind, plain, Card(22, 40)));
        Assert.Null(VideoKindWords.BeforeDraw(Kind, with, Card(22, 40)));
        // What DOG.ai's own chat model holds comes back, on the card and in memory.
        Assert.Null(VideoKindWords.BeforeDraw(Kind, plain, Card(6, 14, chat: 10)));

        // Too little of the card, a LoRA asking more.
        Assert.Equal(VideoKindWords.TooLittleCard(Kind, plain, 12 * Gb, 40 * Gb, VideoKindWords.OtherProgram, after: false),
            VideoKindWords.BeforeDraw(Kind, plain, Card(12, 40)));
        Assert.Null(VideoKindWords.BeforeDraw(Kind, plain, Card(16, 40)));
        var lora = VideoKindWords.BeforeDraw(Kind, with, Card(15, 40))!;
        Assert.Contains("needs about 17.0 GB of graphics memory with a LoRA, and only about 15.0 GB would be free after DOG.ai made room.", lora);
        Assert.EndsWith(" Another program is using the graphics card. Close it, then try again.", lora);

        // Too little memory: the smaller of free RAM and what Windows can still commit.
        Assert.Equal(VideoKindWords.TooLittleRam(Kind, plain, null, 18 * Gb), VideoKindWords.BeforeDraw(Kind, plain, Card(22, 18)));
        Assert.Equal(VideoKindWords.TooLittleRam(Kind, plain, null, 16 * Gb), VideoKindWords.BeforeDraw(Kind, plain, Card(22, 40, commit: 16)));
        Assert.Contains("needs about 25.0 GB of free memory (RAM) with a LoRA, and only 23.0 GB is free.", VideoKindWords.BeforeDraw(Kind, with, Card(22, 23))!);
        Assert.Null(VideoKindWords.BeforeDraw(Kind, plain, Card(22, 23)));

        // A card that can never hold it says so whatever is on it; a guest's memory is not in the sums, so nothing else is said then.
        Assert.Equal(VideoKindWords.CardTooSmall(Kind, plain, 12 * Gb), VideoKindWords.BeforeDraw(Kind, plain, Card(11, 40, total: 12), guestsHoldMemory: true));
        Assert.Null(VideoKindWords.BeforeDraw(Kind, plain, Card(12, 18), guestsHoldMemory: true));
    }

    [Fact]
    public void A_crowded_card_is_said_before_draw_and_a_refusal_comes_first()
    {
        static CardMemory Card(double free, double ram = 40, double chat = 0) => new(24 * Gb, (long)(free * Gb), 0, (long)(chat * Gb), (long)(ram * Gb));
        Assert.Null(VideoKindWords.SlowBefore(Kind, null));
        Assert.Null(VideoKindWords.SlowBefore(Kind, Card(22.5)));
        // DOG.ai's own chat model leaves the card for a clip: it does not crowd it.
        Assert.Null(VideoKindWords.SlowBefore(Kind, Card(14, chat: 8.5)));
        // This PC's idle card (21.5 GB free) is told a plan and takes no longer (M41 step 3): nothing is said there.
        Assert.Null(VideoKindWords.SlowBefore(Kind, Card(21.5)));
        Assert.Equal("Part of the graphics card is in use, so a clip may take a little longer than DOG.ai says.", VideoKindWords.SlowBefore(Kind, Card(19.9)));
        Assert.Null(VideoKindWords.SlowBefore(Kind, Card(19.9), guestsHoldMemory: true));
        Assert.InRange(VideoKindWords.CrowdedBefore.Length, 20, 100);
    }

    [Fact]
    public void Two_experts_steps_are_counted_as_one_and_the_bar_never_stands_still_between_them()
    {
        // What the engine reported in the app for one clip, in order (each expert by itself, "preparing" before each).
        var request = Kind.Request(Sentence, PictureShape.Wide, 1, Frame());
        var steps = VideoExpertSteps.For(request)!;
        string Said(string stage, int? step = null, int? total = null)
        {
            var p = steps.Of(new VideoProgress(stage, step, total));
            return VideoPanels.Doing(p);
        }
        Assert.Equal("Getting ready…", Said(VideoStages.Preparing));
        Assert.Equal("Reading the first frame…", Said(VideoStages.ReadingFrame));
        // The first expert is brought in and draws its first step: until that is reported, the model is being read.
        Assert.Equal("Reading the model and the sentence…", Said(VideoStages.Preparing));
        Assert.Equal("Drawing, step 1 of 4", Said(VideoStages.Drawing, 1, 2));
        Assert.Equal("Drawing, step 2 of 4", Said(VideoStages.Drawing, 2, 2));
        // The second expert comes in: still drawing, and the count does not go back.
        Assert.Equal("Drawing, step 2 of 4", Said(VideoStages.Preparing));
        Assert.Equal("Drawing, step 3 of 4", Said(VideoStages.Drawing, 1, 2));
        Assert.Equal("Drawing, step 4 of 4", Said(VideoStages.Drawing, 2, 2));
        Assert.Equal("Turning it into frames…", Said(VideoStages.Decoding));

        // A count that starts again with no word in between is the second expert's too, and a step 0 is no step drawn.
        var again = VideoExpertSteps.For(request)!;
        Assert.Equal((VideoStages.Drawing, 0, 4), Of(again.Of(new(VideoStages.Drawing, 0, 2))));
        Assert.Equal((VideoStages.Preparing, null, null), Of(again.Of(new(VideoStages.Preparing))));
        Assert.Equal(1, again.Of(new(VideoStages.Drawing, 1, 2)).Step);
        Assert.Equal(2, again.Of(new(VideoStages.Drawing, 2, 2)).Step);
        Assert.Equal(2, again.Of(new(VideoStages.Drawing, 0, 2)).Step);
        Assert.Equal(3, again.Of(new(VideoStages.Drawing, 1, 2)).Step);
        static (string, int?, int?) Of(VideoProgress p) => (p.Stage, p.Step, p.TotalSteps);

        // The 5B has one stage: its reports are passed on as they are.
        Assert.Null(VideoExpertSteps.For(VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide)));

        // The bar moves with every step of the four.
        var estimate = VideoEstimate.For(request);
        double Bar(int step) => VideoBar.Share(estimate, VideoPart.Drawing, step, 4, 0);
        Assert.True(Bar(1) < Bar(2) && Bar(2) < Bar(3) && Bar(3) < Bar(4));

        // With four steps a step takes a quarter of a minute or more: the bar moves on the clock inside it too, and
        // never reaches the next step's share before that step is reported. A model with twenty steps counts whole steps.
        double Inside(int step, double seconds) => VideoBar.Share(estimate, VideoPart.Drawing, step, 4, 0, seconds);
        Assert.Equal(Bar(1), Inside(1, 0), 6);
        Assert.True(Inside(1, 5) > Bar(1) && Inside(1, 5) < Inside(1, 10));
        Assert.True(Inside(1, 100000) < Bar(2));
        Assert.Equal(Bar(4), Inside(4, 100000), 6);
        var five = VideoEstimate.For(VideoRequest.For(Sentence, VideoQuality.Quick, PictureShape.Wide));
        Assert.Equal(VideoBar.Share(five, VideoPart.Drawing, 3, 20, 50), VideoBar.Share(five, VideoPart.Drawing, 3, 20, 50, null), 9);
    }

    [Fact]
    public void The_missing_line_knows_both_models()
    {
        var video = Path.Combine(_root, "models", VideoFolders.Name);
        VideoLook[] none = [VideoLibrary.Look(video), VideoLibrary.Look(video, A14B)];
        var line = VideoKindDownloads.Missing(none);
        Assert.Equal(("Making clips requires a video model. Get one in", "Models › Get models › Video", "models/get-video"), (line.Text, line.PlaceName, line.Address));

        // One set being downloaded is said first.
        var arriving = VideoLibrary.Look(video, A14B, [VideoFileRole.Model, VideoFileRole.HighNoiseModel, VideoFileRole.TextEncoder, VideoFileRole.FastDecoder]);
        Assert.Equal("Wan 2.2 I2V 14B is being downloaded. Its progress is in", VideoKindDownloads.Missing([none[0], arriving]).Text);

        // A set here in part says what it lacks.
        VideoModelsTests.WriteUmt5(Path.Combine(video, VideoDownloads.For(VideoFileRole.TextEncoder).PartName));
        VideoModelsTests.WriteSafetensors(Path.Combine(video, VideoDownloads.For(VideoFileRole.Vae).PartName), VideoModelsTests.Wan22VaeTensors());
        VideoModelsTests.WriteSafetensors(Path.Combine(video, VideoDownloads.For(VideoFileRole.FastDecoder).PartName), VideoModelsTests.FastDecoderTensors());
        VideoLook[] partly = [VideoLibrary.Look(video), VideoLibrary.Look(video, A14B)];
        Assert.Equal("incomplete", partly[0].State);
        // The 14B has only the text encoder the 5B lent it: nothing of its own, so it is not called incomplete.
        Assert.Equal("none", partly[1].State);
        Assert.Equal("Wan 2.2 TI2V-5B is missing the model. Get it in", VideoKindDownloads.Missing(partly).Text);
    }

    // ── The queue ──

    [Fact]
    public async Task The_queue_carries_the_model_and_the_loras_and_makes_each_clip_with_its_own_models_files()
    {
        var queue = new VideoQueue();
        var session = new VideoSession();
        var engine = new FakeVideoEngine();
        var frame = VideoFrame.Of(Frame(), VideoPanels.FromFile).Frame!;
        VideoLora[] loras = [new("sub/Kestrel_high.safetensors", 0.8, VideoLoraRole.High), new("sub/Kestrel_low.safetensors", 0.8, VideoLoraRole.Low)];

        // The 14B without a first frame is refused with the request's own words.
        Assert.Equal(VideoKindWords.NeedsFrame(Kind), queue.Add("A.", null, VideoQuality.Quick, PictureShape.Wide, false, 1, A14B).Problem);
        var (kind, _) = queue.Add("A.", frame, VideoQuality.Better, PictureShape.Tall, true, 2, A14B, loras);
        var (plain, _) = queue.Add("B.", null, VideoQuality.Quick, PictureShape.Square, true);
        Assert.Equal((A14B, PictureShape.Wide), (kind!.Model, kind.Shape));
        Assert.Equal(Kind.Request("A.", PictureShape.Wide, -1, frame.Bytes), kind.Request() with { Loras = null });
        Assert.Equal(loras, kind.Request().Loras);
        Assert.Equal(VideoRequest.For("B.", VideoQuality.Quick, PictureShape.Square, -1, null, true), plain!.Request());
        Assert.Equal("Wan 2.2 I2V 14B · Wide · 5 s · 1 LoRA", QueueWords.Settings(kind));
        Assert.Equal("Quick · Square · Faster · 5 s", QueueWords.Settings(plain));
        Assert.Equal("Better · Wide · 5 s · 1 LoRA", QueueWords.Settings(plain with { Quality = VideoQuality.Better, Shape = PictureShape.Wide, Faster = false, Loras = [new("Thistle.safetensors")] }));

        // The estimate: a clip of another model than the one before starts cold again.
        var a = kind.Request();
        var b = plain.Request();
        var expected = VideoEstimate.For(a).Total + VideoEstimate.For(a, warm: true).Total + VideoEstimate.For(b).Total;
        Assert.Equal(expected, queue.EstimateLeft().Total, 6);
        Assert.Equal(expected - VideoEstimate.For(a).Total + VideoEstimate.For(a, warm: true).Total, queue.EstimateLeft(firstWarm: true).Total, 6);

        // Each clip is made with the files of its own model.
        var fiveB = VideoFolders.ModelFor(_root, VideoFiles.Wan22);
        var a14B = VideoFolders.ModelFor(_root, VideoFiles.For(A14B));
        foreach (var (path, _) in fiveB.Files.Concat(a14B.Files))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }
        var state = await queue.RunAsync(session, engine, r => r.Kind == A14B ? a14B : fiveB, r => VideoEstimate.For(r), null);
        Assert.Equal(QueueState.Idle, state);
        Assert.Equal([A14B, A14B, FiveB], engine.Made.Select(m => m.Request.Kind));
        Assert.Equal([a14B, a14B, fiveB], engine.Made.Select(m => m.Model));
        Assert.All(engine.Made.Take(2), m => Assert.Equal(loras, m.Request.Loras));
        Assert.Null(engine.Made[2].Request.Loras);
    }

    // ── Trigger words in the sentence ──

    [Theory]
    [InlineData("", "kestrel hover", "kestrel hover")]
    [InlineData("A bird over a field.", "kestrel hover", "A bird over a field. kestrel hover")]
    [InlineData("A bird over a field.  ", "kestrel hover", "A bird over a field. kestrel hover")]
    [InlineData("A Kestrel Hover in the wind", "kestrel hover", "A Kestrel Hover in the wind")]
    public void A_trigger_word_goes_to_the_end_of_the_sentence_once(string sentence, string word, string expected)
    {
        Assert.Equal(expected, VideoSentence.Add(sentence, word));
        Assert.True(VideoSentence.Has(expected, word));
    }

    [Theory]
    [InlineData("A bird over a field. kestrel hover", "kestrel hover", "A bird over a field.")]
    [InlineData("kestrel hover", "kestrel hover", "")]
    [InlineData("kestrel hover, a bird over a field", "kestrel hover", "a bird over a field")]
    [InlineData("A bird, kestrel hover, over a field", "kestrel hover", "A bird, over a field")]
    [InlineData("The hovering bird", "hover", "The hovering bird")]
    public void Pressed_again_the_word_goes_and_a_word_inside_another_stays(string sentence, string word, string expected)
    {
        Assert.Equal(expected, VideoSentence.Remove(sentence, word));
    }

    [Fact]
    public void A_chip_is_a_switch_that_gives_the_sentence_back()
    {
        const string typed = "A bird over a field.";
        Assert.False(VideoSentence.Has(typed, "hover"));
        var with = VideoSentence.Toggle(typed, "kestrel hover");
        Assert.Equal(typed, VideoSentence.Toggle(with, "kestrel hover"));
        Assert.Equal("Put “wings” at the end of the sentence", VideoSentence.ChipTitle("wings", false));
        Assert.Equal("“wings” is in the sentence. Press to take it out.", VideoSentence.ChipTitle("wings", true));
    }
}

/// <summary>The Video page's own source (M37 step 4): the Model group, the LoRAs group and what stays visible.</summary>
public class VideoPageScreenTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
        return dir!.FullName;
    }

    private static string Ui(params string[] parts) => File.ReadAllText(Path.Combine([Root(), "src", "DogAI.UI", .. parts])).Replace("\r\n", "\n");

    [Fact]
    public void The_side_panel_has_the_model_and_the_loras_of_the_model_chosen()
    {
        var page = Ui("Pages", "VideoMake.razor");
        foreach (var id in new[]
        {
            "video-model-pick", "video-model-about", "video-kind-untried", "video-uses-list", "video-uses-count", "video-uses-clear", "video-uses-full",
            "video-uses-none-fit", "video-uses-about", "video-needs-frame",
        })
            Assert.Contains($"id=\"{id}\"", page);
        Assert.Contains("<Fold Id=\"@VideoPanels.Model\"", page);
        Assert.Contains("<Fold Id=\"@VideoPanels.Loras\"", page);
        // Only the sets that are on this PC are listed (with LTX-2.3 each checkpoint by itself, M38 step 5), and the
        // model cannot change under a clip being made.
        Assert.Contains("@foreach (var m in _choosable)", page);
        Assert.Contains("@foreach (var c in _listed)", page);
        Assert.Contains("id=\"video-model-pick\" title=\"The video model DOG.ai makes clips with here\" disabled=\"@Busy\"", page);
        // The finder is handed only the LoRAs that fit the model, and the ones in use.
        Assert.Contains("<VideoLoraFinderBox Id=\"video-finder\" Items=\"@_fitting\" InUse=\"@_inUse\" OnPick=\"UseLoraAsync\" />", page);
        Assert.Contains("_fitting = VideoLoraFinder.Fitting(_loraItems, model);", page);
        // Quality and Faster are the 5B's own: a model with one level shows neither.
        var quality = page.IndexOf("<Fold Id=\"@VideoPanels.Quality\"", StringComparison.Ordinal);
        var faster = page.IndexOf("<Fold Id=\"@VideoPanels.Faster\"", StringComparison.Ordinal);
        Assert.Contains("@if (Kind is null)", page[(quality - 160)..quality]);
        Assert.Contains("@if (Kind is null)", page[(faster - 260)..faster]);
        // The LoRAs are worked out once per change, never in the request's getter or per render.
        var build = page[page.IndexOf("private VideoRequest Build()", StringComparison.Ordinal)..];
        build = build[..build.IndexOf("private VideoEstimate Estimate()", StringComparison.Ordinal)];
        Assert.Contains("if (_resolvedFor != Model) Resolve();", build);
        Assert.DoesNotContain("VideoLoraUses.Rows(", build);
        Assert.Contains("VideoRequests.For(Model, Session.Sentence, Quality, Shape, _controls.Seed ?? -1, Session.Frame?.Bytes, _controls.Faster, _loras, Checkpoint, Seconds, SoundOn, Lead)", build);
    }

    [Fact]
    public void What_a_clip_would_lose_is_always_visible_and_never_behind_an_info_button()
    {
        var page = Ui("Pages", "VideoMake.razor");
        // A Wan 2.1 I2V LoRA applied in part, one half alone, a LoRA of the other model, a LoRA that is gone, too many files.
        Assert.Contains("<Warn data-note=\"in-part\">@VideoLoraKinds.AppliedInPart</Warn>", page);
        Assert.Contains("<Warn data-note=\"half\"><Marked Text=\"@VideoPanels.HalfOnly(row.Item)\" /></Warn>", page);
        Assert.Contains("<Warn Class=\"images-lora-other\" data-note=\"other-model\">@VideoPanels.OtherModel(row.Item!.Kind, Model)</Warn>", page);
        Assert.Contains("<Warn Inline Class=\"images-lora-gone\">(not found)</Warn>", page);
        Assert.Contains("<Warn id=\"video-uses-full\" role=\"status\">@_loraNote</Warn>", page);
        // The first frame a model requires, the card DOG.ai was not tried on, and the model's own memory lines before Draw.
        Assert.Contains("<Warn Class=\"video-loose\" id=\"video-needs-frame\"><Marked Text=\"@(NeedsFrame)\" /></Warn>", page);
        Assert.Contains("<Warn id=\"video-kind-untried\">@Kind.Untried</Warn>", page);
        Assert.Contains("return VideoKindWords.BeforeDraw(kind, request, _reading, Coordinator.GuestsHoldMemory) ?? VideoKindWords.SlowBefore(kind, _reading, Coordinator.GuestsHoldMemory);", page);
        // A clip's LoRAs are matched to the files as they are at that moment: the folder is read again before a
        // put-back, or a LoRA deleted since the page opened would be called "back" in the note (seen in the app).
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(page, @"await ScanLorasAsync\(\);\s+await SetUsesAsync\(VideoLoraUses\.FromRequest\(").Count);
        Assert.Contains("<Warn id=\"video-slow\" role=\"status\"><Marked Text=\"@(SlowLine)\" /></Warn>", page);
        // The required frame is said once, beside the frame, not again in red under the box; so is a checkpoint's copy
        // (M38 step 5) and an engine too old for LTX-2.3 (M38 step 6).
        Assert.Contains("&& p != NeedsFrame && p != CopyWhy && p != EngineWhy)", page);
    }

    [Fact]
    public void The_video_finder_is_the_picture_finders_twin_and_asks_core_for_its_list()
    {
        var box = Ui("Components", "Video", "VideoLoraFinderBox.razor");
        Assert.Contains("VideoLoraFinder.Offered(Items, Catalog, InUse, _typed)", box);
        Assert.Contains("data-escape=\"empties\"", box);
        Assert.Contains("placeholder=\"@LoraFinder.Placeholder\"", box);
        Assert.Contains("<VideoLoraName Item=\"@item\" Own=\"@own\" />", box);
        Assert.Contains("OnToggle=\"on => StarAsync(item, on)\"", box);
        // The picture finder's own ids and classes, so one stylesheet and one walkthrough helper serve both.
        foreach (var piece in new[] { "class=\"lora-finder\"", "{Id}-input", "{Id}-found", "{Id}-list", "{Id}-all", "{Id}-fewer", "class=\"lora-row", "class=\"lora-pick\"" })
            Assert.Contains(piece, box);
        // Its ids never meet the Models section's (step 3: video-loras…, video-lora-…).
        var models = Ui("Components", "Models", "VideoLorasPart.razor");
        Assert.DoesNotContain("video-uses", models);
        Assert.DoesNotContain("video-finder", models);
        Assert.DoesNotContain("id=\"video-loras", Ui("Pages", "VideoMake.razor"));
    }

    [Fact]
    public void Every_place_that_asks_whether_clips_can_be_made_knows_both_models()
    {
        var page = Ui("Pages", "VideoMake.razor");
        // Since M38 step 5 they read the checkpoints folder too (VideoSets.Read), and LTX-2.3 counts only with a
        // checkpoint whose copy is made (VideoReady.CanMake, through VideoSets.Ready and VideoSets.Any).
        Assert.Contains("VideoSets.Read(root, jobs)", page);
        Assert.Contains("<VideoModelMissing Looks=\"_looks\" />", page);
        Assert.Contains("private bool CanMake => _readyModels.Count > 0 && _engine is not null && _root is not null;", page);
        Assert.Contains("_readyModels = VideoSets.Ready(now);", page);
        var missing = Ui("Components", "Video", "VideoModelMissing.razor");
        Assert.Contains("VideoKindDownloads.Missing(_now.Looks, VideoReady.Listed(_now.Checkpoints).Count)", missing);
        Assert.Contains("!VideoSets.Any(_now)", missing);
        Assert.DoesNotContain("VideoDownloads.Missing(", missing);
        Assert.Contains("VideoSets.Any(await Task.Run(() => VideoSets.Read(root, jobs)))", Ui("Components", "Video", "AnimateButton.razor"));
        Assert.Contains("now.Looks.Where(l => VideoReady.CanMake(l, now.Checkpoints))", Ui("Components", "Video", "VideoSets.cs"));
        // Make one like this refuses a clip of a model that is not here, and a checkpoint's clip whose checkpoint is
        // gone; Continue the clip goes on with the one that is.
        Assert.Contains("if (!_choosable.Contains(like.Controls.Model)) return VideoPanels.ModelNotHere(like.Controls.Model);", page);
        Assert.Contains("return VideoPanels.CheckpointNotHere(Names.NameOf(wanted));", page);
        Assert.Contains("VideoPanels.Continued(next, VideoMemory.CardCanMake(CardTotal, VideoQuality.Better), here ? null : Model,", page);
        // Kept videos and the queue name a clip's model, checkpoint and LoRAs by the owner's names.
        Assert.Contains("VideoPanels.KeptMeta(viewed, Local(viewed.CreatedAt), LoraCatalog, CheckpointNames)", Ui("Components", "Video", "KeptVideos.razor"));
        Assert.Contains("QueueWords.Settings(entry, LoraCatalog, CheckpointNames)", Ui("Components", "Video", "VideoQueuePanel.razor"));
        Assert.Contains("[VideoModelKind.Wan22Ti2v5B, .. VideoKinds.All.Select(k => k.Kind)]", Ui("Components", "Video", "VideoSets.cs"));
    }

    // ── Found by step 5's review ──

    [Fact]
    public void Loras_of_the_five_b_never_pair_whatever_their_names_say()
    {
        // The 5B has one stage: two of its LoRAs named "…high" and "…low" are two LoRAs, each sent whole, and neither
        // is "one half alone". Before step 5 they became one pair and only the high file was ever sent.
        var items = VideoLoraPairs.Match([VideoPageTests.File_("Detail_high.safetensors", VideoLoraKind.Wan5B), VideoPageTests.File_("Detail_low.safetensors", VideoLoraKind.Wan5B)],
            _ => new VideoLoraNote(Role: VideoLoraRole.High));
        Assert.Equal(2, items.Count);
        Assert.All(items, i => { Assert.False(i.IsPair); Assert.False(i.HalfOnly); Assert.Equal(VideoLoraRole.Both, i.Role); });
        Assert.Equal(["Detail_high.safetensors", "Detail_low.safetensors"], items.SelectMany(i => i.ToRequest(1, VideoPageTests.FiveB)).Select(l => l.Path));
        // The 14B's pairs are as before.
        Assert.True(VideoPageTests.Items().Single(i => i.Path == "sub/Kestrel_high.safetensors").IsPair);
        Assert.True(VideoLoraPairs.TwoExperts(VideoLoraKind.Wan14B));
        Assert.True(VideoLoraPairs.TwoExperts(VideoLoraKind.Wan21I2v));
        Assert.False(VideoLoraPairs.TwoExperts(VideoLoraKind.Wan5B));
    }

    [Fact]
    public void One_press_of_a_rows_x_takes_out_every_use_of_its_lora()
    {
        // Two files taken one by one that have since become a pair are one row; its × takes both uses out.
        var items = VideoPageTests.Items();
        IReadOnlyList<VideoLoraUse> uses = [new("sub/Kestrel_high.safetensors", 0.8), new("sub/Kestrel_low.safetensors", 0.5), new("Saltmere drift.safetensors")];
        var rows = VideoLoraUses.Rows(uses, items, VideoPageTests.A14B);
        Assert.Equal(2, rows.Count);
        var left = VideoLoraUses.Remove(uses, rows[0], items);
        Assert.Equal(["Saltmere drift.safetensors"], left.Select(u => u.Path));
        // A LoRA whose file is gone goes by its own path.
        var gone = VideoLoraUses.Rows([new VideoLoraUse("gone.safetensors"), new VideoLoraUse("Saltmere drift.safetensors")], items, VideoPageTests.A14B);
        Assert.Equal(["Saltmere drift.safetensors"], VideoLoraUses.Remove([new VideoLoraUse("gone.safetensors"), new VideoLoraUse("Saltmere drift.safetensors")], gone[0], items).Select(u => u.Path));
    }

    [Fact]
    public void A_pair_whose_two_files_are_gone_comes_back_as_one_lora_not_found()
    {
        // Seen in step 5: Make one like this on a clip whose pair was removed said "The LoRAs Kestrel and Kestrel
        // aren't in the video LoRA folder anymore": the high and the low file came back as two uses.
        IReadOnlyList<VideoLora> sent = [new("gone/Wren_high.safetensors", 0.8, VideoLoraRole.High), new("gone/Wren_low.safetensors", 0.8, VideoLoraRole.Low),
            new("Saltmere drift.safetensors", 1, VideoLoraRole.High), new("Saltmere drift.safetensors", 1, VideoLoraRole.Low)];
        var uses = VideoLoraUses.FromRequest(sent, VideoPageTests.Items());
        Assert.Equal(["gone/Wren_high.safetensors", "Saltmere drift.safetensors"], uses.Select(u => u.Path));
        Assert.Equal(0.8, uses[0].Strength);
        var rows = VideoLoraUses.Rows(uses, VideoPageTests.Items(), VideoPageTests.A14B);
        Assert.True(rows[0].Missing);
        Assert.True(rows[1].Sent);
        // Two files alone that happen to be high then low at other strengths stay two.
        Assert.Equal(2, VideoLoraUses.FromRequest([new("a_high.safetensors", 0.8, VideoLoraRole.High), new("b_low.safetensors", 0.5, VideoLoraRole.Low)], []).Count);
    }

    [Fact]
    public void The_page_sends_nothing_while_a_clip_is_put_back_and_shows_the_strength_sent()
    {
        var page = Ui("Pages", "VideoMake.razor");
        // Continue the clip and Make one like this set the model before its LoRAs: Draw and Add to queue wait for both.
        Assert.Contains("disabled=\"@(Problems.Count > 0 || Queue.IsRunning || _puttingOn)\"", page);
        Assert.Contains("if (_root is null || Problems.Count > 0 || _starting || Busy || _puttingOn) return;", page);
        Assert.Contains("if (_puttingOn) return;", page);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(page, @"_puttingOn = true;").Count);
        // A strength held to what a clip takes shows as held, not as typed.
        Assert.Contains("<input @key=\"_strengthBump\" class=\"field\" type=\"number\"", page);
        Assert.Contains("VideoLoraUses.Remove(Uses, row, _loraItems)", page);
        // "Recently used" is stamped only for queue entries that made a clip in this run.
        Assert.Contains("e.Done.Count(d => d.End != QueueClipEnd.Skipped) > madeBefore.GetValueOrDefault(e.Id)", page);
        // A pair formed while a LoRA's settings are open fills the untouched fields from the pair, not one file's.
        Assert.Contains("if (d.Name == from.Name) d.Name = fresh.Name;", Ui("Components", "Models", "VideoLorasPart.razor"));
    }
}
