using DogAI.Core.Text;
using System.Text;
using DogAI.Core.Images;
using DogAI.Core.Models;
using DogAI.Core.Video;
using DogAI.Engine;

namespace DogAI.Tests;

/// <summary>
/// M24 step 2, the fit badges' speed guesses: this PC's memory speed measured once and kept per PC, and the share of
/// a mixture-of-experts model's weights read from its own header. The numbers they are checked against are the M24
/// trial's (docs/PLAN.md, "M24 › Trial results", item 6).
/// </summary>
public class MemorySpeedTests
{
    private const long Gb = 1L << 30;

    private static HardwareProfile Pc(double? ramGbps) => new()
    {
        Gpus = [new GpuInfo("NVIDIA GeForce RTX 4090", 24 * Gb, 2 * Gb, 22 * Gb)],
        RamFreeBytes = 40 * Gb,
        RamGbps = ramGbps,
    };

    [Fact]
    public void The_budget_takes_the_speed_measured_on_this_pc_and_60_until_there_is_one()
    {
        Assert.Equal(60, FitBudget.RamGbps);
        Assert.Equal(60, FitBudget.From(Pc(null)).RamGBps);
        Assert.Equal(79.1, FitBudget.From(Pc(79.1)).RamGBps);
        Assert.Equal(21.5, FitBudget.From(Pc(21.5)).RamGBps);
        // A figure no PC has is not a measurement.
        foreach (var wrong in new[] { 0, -5, 1.9, 1001, double.NaN, double.PositiveInfinity })
            Assert.Equal(60, FitBudget.From(Pc(wrong)).RamGBps);
        Assert.Equal(2, RamSpeed.Usable(2));
        Assert.Equal(1000, RamSpeed.Usable(1000));
        Assert.Null(RamSpeed.Usable(null));
    }

    [Fact]
    public void A_model_partly_in_ram_is_guessed_faster_on_faster_memory_and_one_on_the_card_the_same()
    {
        // The trial's 27B (18.0 GB, 64 layers) beside a program that leaves 12 GB of the card.
        var shape = new ModelShape { WeightBytes = 18_047_253_088, Layers = 64, KvBytesPerToken = 229_376 };
        FitResult At(double ram, long card) => FitEstimator.Estimate(shape, 8192, new FitBudget(card, 40 * Gb, 1008, ram));
        var (assumed, measured) = (At(60, 12 * Gb), At(79, 12 * Gb));
        Assert.Equal(FitKind.Partial, assumed.Kind);
        Assert.Equal(assumed.GpuLayers, measured.GpuLayers);
        // Measured: 7.2 tokens a second (5.2 on the Vulkan engine). Guessed 4.2 before, between 5 and 7.2 now.
        Assert.InRange(assumed.TokensPerSecond, 3.5, 5.0);
        Assert.InRange(measured.TokensPerSecond, 5.0, 7.2);
        Assert.Equal(At(60, 23 * Gb).TokensPerSecond, At(79, 23 * Gb).TokensPerSecond);
    }

    [Fact]
    public void What_is_kept_belongs_to_one_pc()
    {
        // Windows shows a little less than is fitted (63.3 of 64 GB here); the figure only has to tell PCs apart.
        Assert.Equal("Intel(R) Core(TM) Ultra 9 285K · 63 GB", RamSpeed.PcOf(" Intel(R) Core(TM) Ultra 9 285K ", (long)(63.27 * Gb)));
        // The same PC with other memory fitted is another PC here.
        Assert.NotEqual(RamSpeed.PcOf("X", 32 * Gb), RamSpeed.PcOf("X", 64 * Gb));
        Assert.NotEqual(RamSpeed.PcOf("X", 32 * Gb), RamSpeed.PcOf("Y", 32 * Gb));
        Assert.Equal(" · 0 GB", RamSpeed.PcOf(null, 0));
    }

    [Fact]
    public async Task The_speed_is_measured_once_per_pc_and_kept()
    {
        var documents = new MemoryDocumentStore();
        var measured = 0;
        double? Measure(double value) { measured++; return value; }

        var first = new RamSpeed(documents);
        var changes = 0;
        first.Changed += () => changes++;
        Assert.Null(first.Gbps);
        await first.EnsureAsync("pc one", () => Measure(79.14));
        Assert.Equal((79.1, 1, 1), (first.Gbps, measured, changes));

        // The next start on the same PC measures nothing.
        var again = new RamSpeed(documents);
        await again.EnsureAsync("pc one", () => Measure(12));
        Assert.Equal((79.1, 1), (again.Gbps, measured));

        // The folder on another PC (carried there, or a backup restored): measured again and kept for that one.
        var moved = new RamSpeed(documents);
        await moved.EnsureAsync("pc two", () => Measure(31));
        Assert.Equal((31, 2), (moved.Gbps, measured));
        var back = new RamSpeed(documents);
        await back.EnsureAsync("pc one", () => Measure(80));
        Assert.Equal((80, 3), (back.Gbps, measured));
    }

    [Fact]
    public async Task A_measurement_that_failed_leaves_the_speed_unknown_and_keeps_nothing()
    {
        var documents = new MemoryDocumentStore();
        var speed = new RamSpeed(documents);
        var changes = 0;
        speed.Changed += () => changes++;
        await speed.EnsureAsync("pc", () => null);
        await speed.EnsureAsync("pc", () => 0.5);
        Assert.Null(speed.Gbps);
        Assert.Equal(0, changes);
        Assert.Null(await documents.LoadAsync<RamSpeed.Document>(RamSpeed.Key));

        // A kept figure no PC has is measured again.
        await documents.SaveAsync(RamSpeed.Key, new RamSpeed.Document { Gbps = 5000, Pc = "pc" });
        await speed.EnsureAsync("pc", () => 44.44);
        Assert.Equal(44.4, speed.Gbps);
        // Without a store it still measures (tests, and a store that could not be read).
        var loose = new RamSpeed();
        await loose.EnsureAsync("pc", () => 50);
        Assert.Equal(50, loose.Gbps);
    }

    [Fact]
    public async Task For_checks_a_speed_can_be_given_for_one_run_and_nothing_is_kept()
    {
        Assert.Equal("DOGAI_TEST_RAM_GBPS", HardwareProbe.TestRamVariable);
        var documents = new MemoryDocumentStore();
        var speed = new RamSpeed(documents);
        var changes = 0;
        speed.Changed += () => changes++;
        speed.Use(60);
        Assert.Equal((60, 1), (speed.Gbps, changes));
        Assert.Null(await documents.LoadAsync<RamSpeed.Document>(RamSpeed.Key));
        speed.Use(0);
        Assert.Equal(60, speed.Gbps);
        // The guide's pictures are made that way: a measured speed would move the guessed speeds from run to run.
        var shots = File.ReadAllText(Path.Combine(TestPaths.Repo, "tools", "guide-shots.ps1"));
        Assert.Contains("$env:DOGAI_TEST_RAM_GBPS = '60'", shots);
        var app = File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.App", "App.xaml.cs"));
        Assert.Contains("if (HardwareProbe.TestRamGbps() is { } pretend) ramSpeed.Use(pretend);", app);
    }

    [Fact]
    public void This_pcs_memory_can_be_measured_in_well_under_a_second()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var gbps = RamSpeedMeter.Measure();
        Assert.NotNull(RamSpeed.Usable(gbps));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"took {clock.Elapsed}");
    }

    [Fact]
    public void The_speed_is_measured_at_a_quiet_moment_not_while_the_app_starts()
    {
        // While something of DOG.ai's own is busy it waits; then the best of three.
        var asked = 0;
        var gbps = RamSpeedMeter.MeasureWhenQuiet(() => ++asked < 2, TimeSpan.Zero, TimeSpan.FromMilliseconds(10));
        Assert.NotNull(RamSpeed.Usable(gbps));
        Assert.Equal(2, asked);
        Assert.NotNull(RamSpeedMeter.MeasureWhenQuiet(null, TimeSpan.Zero, TimeSpan.Zero));
        // The app measures twenty seconds after its start, and not while a model loads or the card is busy.
        var app = File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.App", "App.xaml.cs"));
        Assert.Contains("RamSpeedMeter.MeasureWhenQuiet(() => engine.State == EngineState.Loading || card.IsBusy, TimeSpan.FromSeconds(20))", app);
    }

    [Fact]
    public void The_probe_puts_the_kept_speed_into_every_profile()
    {
        Assert.Contains(" GB", HardwareProbe.Pc());
        // Read where the profile is made, not copied when the probe was made: the speed arrives a moment after the start.
        var source = File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.Engine", "HardwareProbe.cs"));
        Assert.Contains("RamGbps = ram?.Gbps,", source);
    }
}

/// <summary>M24 step 2: a mixture-of-experts model's speed guess, from the share of expert weights in its header.</summary>
public class ExpertShareTests
{
    private const long Gb = 1L << 30;

    /// <summary>A GGUF header with a tensor list: each tensor is (name, elements, bytes).</summary>
    private static byte[] Header(bool experts, params (string Name, ulong Elements, ulong Bytes)[] tensors)
    {
        var stream = new MemoryStream();
        var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Encoding.ASCII.GetBytes("GGUF"));
        w.Write(3u);
        w.Write((ulong)tensors.Length);
        w.Write(experts ? 5UL : 3UL);
        Str(w, "general.architecture"); w.Write(8u); Str(w, "qwen3moe");
        Str(w, "qwen3moe.block_count"); w.Write(4u); w.Write(40u);
        // Stepped over on the way to the tensor list, like the vocabulary.
        Str(w, "tokenizer.ggml.tokens"); w.Write(9u); w.Write(8u); w.Write(2UL); Str(w, "a"); Str(w, "bb");
        if (experts)
        {
            Str(w, "qwen3moe.expert_count"); w.Write(4u); w.Write(256u);
            Str(w, "qwen3moe.expert_used_count"); w.Write(4u); w.Write(8u);
        }
        ulong offset = 0;
        foreach (var (name, elements, bytes) in tensors)
        {
            Str(w, name);
            w.Write(2u);
            w.Write(elements);
            w.Write(1UL);
            w.Write(12u);
            w.Write(offset);
            offset += bytes;
        }
        w.Flush();
        return stream.ToArray();
    }

    private static void Str(BinaryWriter w, string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        w.Write((ulong)bytes.Length);
        w.Write(bytes);
    }

    private static readonly (string, ulong, ulong)[] Tensors =
    [
        ("token_embd.weight", 100, 50),
        ("blk.0.attn_q.weight", 100, 50),
        ("blk.0.ffn_gate_inp.weight", 20, 10),
        ("blk.0.ffn_gate_exps.weight", 600, 300),
        ("blk.0.ffn_down_exps.weight", 600, 300),
        ("blk.0.ffn_up_exps.weight", 600, 300),
        // The last tensor has no next one to measure against: its size comes from its elements at the others' average.
        ("output_norm.weight", 20, 10),
    ];

    [Fact]
    public void The_share_of_expert_weights_is_read_from_the_tensor_list()
    {
        var info = GgufReader.Read(new MemoryStream(Header(true, Tensors)));
        Assert.Equal((256, 8), (info.ExpertCount, info.ExpertUsedCount));
        // 900 of 1,020 bytes are in the three "_exps" tensors; the router ("ffn_gate_inp") is not an expert.
        Assert.Equal(900 / 1020.0, info.ExpertShare!.Value, 6);
        Assert.Equal(info.ExpertShare, info.ToShape(20 * Gb).ExpertShare);

        // Tensors are found by their place in the file, whatever order the list has them in.
        var shuffled = Tensors.ToArray();
        (shuffled[1], shuffled[4]) = (shuffled[4], shuffled[1]);
        Assert.InRange(GgufReader.Read(new MemoryStream(Header(true, shuffled))).ExpertShare!.Value, 0.5, 0.95);
    }

    [Fact]
    public void A_dense_model_is_not_read_into_its_tensor_list_and_a_cut_list_costs_only_the_share()
    {
        Assert.Null(GgufReader.Read(new MemoryStream(Header(false, Tensors))).ExpertShare);

        // A header fetched from Hugging Face can end inside the list: everything before it still counts.
        var whole = Header(true, Tensors);
        var cut = GgufReader.Read(new MemoryStream(whole[..^30]));
        Assert.Null(cut.ExpertShare);
        Assert.Equal((256, 8, 40), (cut.ExpertCount, cut.ExpertUsedCount, cut.BlockCount));

        // No expert tensors by name, or no tensors at all: no share.
        Assert.Null(GgufReader.Read(new MemoryStream(Header(true, ("a.weight", 10, 10), ("b.weight", 10, 10)))).ExpertShare);
        Assert.Null(GgufReader.Read(new MemoryStream(Header(true))).ExpertShare);
    }

    /// <summary>The trial's Qwen3.6 35B-A3B: 19.8 GB, 40 layers, 8 of 256 experts a token, 91.66% of it experts.</summary>
    private static ModelShape Moe(double? share) => new()
    {
        WeightBytes = 19_779_278_976, Layers = 40, KvBytesPerToken = 163_840, ExpertCount = 256, ExpertsUsed = 8, ExpertShare = share,
    };

    private static double Speed(ModelShape shape, long card, double ram = 79) =>
        FitEstimator.Estimate(shape, 8192, new FitBudget(card, 40 * Gb, 1008, ram)).TokensPerSecond;

    [Fact]
    public void The_guess_for_the_measured_model_is_near_what_it_wrote_and_never_above()
    {
        Assert.Equal(0.64, ModelShape.ExpertEfficiency);
        var moe = Moe(0.9166);
        // Whole on the card: 193 tokens a second measured (177 on the Vulkan engine); 136 was guessed before M24.
        Assert.InRange(Speed(moe, 23 * Gb), 160, 176.6);
        Assert.InRange(Speed(Moe(null), 23 * Gb), 130, 140);
        // 19 of 40 layers on the card: 34.8 measured (25.3 Vulkan); 14.6 guessed before.
        var split = FitEstimator.Estimate(moe, 8192, new FitBudget((long)(10.1 * Gb), 40 * Gb, 1008, 79));
        Assert.Equal((FitKind.Partial, 19), (split.Kind, split.GpuLayers));
        Assert.InRange(split.TokensPerSecond, 22, 25.3);
        // By the header's share alone it would have promised more than the model gives.
        var alone = 0.6 * 1008e9 / (moe.WeightBytes * (1 - 0.9166 + 0.9166 * 8 / 256));
        Assert.True(alone > 193 * 1.3);
    }

    [Fact]
    public void Without_the_headers_share_the_guess_is_the_one_from_before()
    {
        // 0.2 + 0.8 × used ÷ count of the weights a token, as since M2: a file listed online whose header ends early.
        var expected = 0.6 * 1008e9 / (19_779_278_976 * (0.2 + 0.8 * 8 / 256));
        Assert.Equal(expected, Speed(Moe(null), 23 * Gb), 6);
        foreach (var wrong in new double?[] { 0, -1, 1.5, double.NaN })
            Assert.Equal(expected, Speed(Moe(wrong), 23 * Gb), 6);
        // A dense model reads all of itself, whatever a header says about experts it does not have.
        var dense = new ModelShape { WeightBytes = 19_779_278_976, Layers = 40, ExpertShare = 0.9 };
        Assert.Equal(0.6 * 1008e9 / 19_779_278_976, Speed(dense, 23 * Gb), 6);
        // A model that uses every expert is no faster than a dense one.
        Assert.True(Speed(Moe(0.9) with { ExpertsUsed = 256 }, 23 * Gb) <= Speed(dense, 23 * Gb));
    }
}

/// <summary>
/// M24 step 2, video: the plan that keeps the model on the card, the smaller plan with the model in RAM, RAM as a
/// matter of speed (and for Better of yes or no), no previews at Better's size, and an estimate that knows about RAM.
/// Every number is one the M24 trial or step 2 measured (docs/PLAN.md, "M24"); CardGuestsAndSizesTests has the same
/// rules by card size and through the coordinator.
/// </summary>
public class VideoMoreMemoryTests
{
    private const long Gb = 1L << 30;

    private static VideoRequest Clip(VideoQuality quality = VideoQuality.Quick, PictureShape shape = PictureShape.Wide, bool faster = false) =>
        VideoRequest.For("A fox runs through the snow.", quality, shape, seed: 9, faster: faster);

    private static long Free(double gb) => (long)(gb * Gb);

    [Fact]
    public void The_on_card_plan_is_12_4_and_only_for_the_clips_it_was_measured_with()
    {
        Assert.Equal(124, VideoMemory.OnCardPlanTenths);
        Assert.Equal((Free(14.5), Free(15.5)), (VideoMemory.FastOnCardFree, VideoMemory.OwnOnCardFree));
        Assert.Equal(VideoMemory.FastOnCardFree, VideoMemory.OnCardFree(VideoDecoder.Fast));
        Assert.Equal(VideoMemory.OwnOnCardFree, VideoMemory.OnCardFree(VideoDecoder.Own));

        // Quick, Wide and Tall: from 14.5 GB free, exactly 12.4 however much more is free.
        foreach (var shape in new[] { PictureShape.Wide, PictureShape.Tall })
        {
            Assert.True(VideoMemory.OnCardPlanSuits(Clip(shape: shape)));
            foreach (var free in new[] { 14.5, 15.3, 17, 21.99 })
                Assert.Equal("12.4", VideoMemory.EnginePlan(Free(free), Clip(shape: shape)));
            Assert.Equal("5.0", VideoMemory.EnginePlan(Free(14.5) - 1, Clip(shape: shape)));
            Assert.Equal("12.4", VideoMemory.EnginePlan(Free(16), Clip(shape: shape, faster: true)));
        }
        // At every length (M41): the pinned engine keeps the model (9,541 MiB) on the card with a step's working
        // memory beside it, which it printed for 49, 73, 97 and 121 frames.
        foreach (var (seconds, working) in new[] { (2, 1_286), (3, 1_876), (4, 2_290), (5, 2_838) })
        {
            var clip = VideoRequests.For(VideoModelKind.Wan22Ti2v5B, "A fox.", VideoQuality.Quick, PictureShape.Wide, seconds: seconds);
            Assert.True(VideoMemory.OnCardPlanSuits(clip));
            Assert.True(12.4 * 1024 > 9_541 + working);
            Assert.Equal("12.4", VideoMemory.EnginePlan(Free(14.5), clip));
            Assert.Equal("5.0", VideoMemory.EnginePlan(Free(14.5) - 1, clip));
            Assert.Equal(VideoModelPlace.Card, VideoMemory.Place(Free(21.8), 8 * Gb, clip));
        }

        // Square keeps the model in RAM, as before M41.
        Assert.False(VideoMemory.OnCardPlanSuits(Clip(shape: PictureShape.Square)));
        Assert.Equal("5.0", VideoMemory.EnginePlan(Free(16), Clip(shape: PictureShape.Square)));
        Assert.Equal("5.0", VideoMemory.EnginePlan(Free(21.9), Clip(shape: PictureShape.Square)));
        // Nor a clip of another size with the fast decoder, or longer than DOG.ai makes: its line was never read.
        Assert.False(VideoMemory.OnCardPlanSuits(new VideoRequest("a fox", 832, 480)));
        Assert.False(VideoMemory.OnCardPlanSuits(Clip() with { Frames = 193 }));

        // Better (the model's own decoder works in pieces at any plan): on the card from 15.5 GB free, 12.4 to 13.
        foreach (var shape in Enum.GetValues<PictureShape>())
        {
            var better = Clip(VideoQuality.Better, shape);
            Assert.True(VideoMemory.OnCardPlanSuits(better));
            Assert.Equal("12.5", VideoMemory.EnginePlan(Free(15.5), better));
            Assert.Equal("13.0", VideoMemory.EnginePlan(Free(16), better));
            Assert.Equal("13.0", VideoMemory.EnginePlan(Free(21.9), better));
            // Under that the model cannot stay: with 13.8 and 14.3 GB free the engine made nothing at 12.4.
            Assert.Equal("12.3", VideoMemory.EnginePlan(Free(15.5) - 1, better));
            Assert.Equal("12.0", VideoMemory.EnginePlan(Free(15), better));
            Assert.Equal("11.5", VideoMemory.EnginePlan(Free(14.5), better));
            Assert.Equal("11.5", VideoMemory.EnginePlan(Free(12), better));
        }
        Assert.Equal((115, 123), VideoMemory.OwnInRamPlanTenths);
        // The whole card is as ever, whatever the clip.
        foreach (var clip in new[] { Clip(), Clip(shape: PictureShape.Square), Clip(VideoQuality.Better), Clip(faster: true) })
        {
            Assert.Equal("-3", VideoMemory.EnginePlan(22 * Gb, clip));
            Assert.Equal("-3", VideoMemory.EnginePlan(null, clip));
        }
    }

    [Fact]
    public void With_the_model_in_ram_a_quick_clip_is_never_planned_over_5()
    {
        // From 5.7 up the engine also keeps the text encoder on the card, and with 3 GB of reserve the card was full
        // to the brim: a plan of 6 with 8.75 and 9.0 GB free hung in its first step. At 5 and under it never did.
        Assert.Equal(5 * Gb, VideoMemory.PlanCap);
        Assert.Equal(3 * Gb, VideoMemory.PlanReserve);
        Assert.Equal("3.8", VideoMemory.EnginePlan(Free(6.85)));
        Assert.Equal("4.0", VideoMemory.EnginePlan(Free(7)));
        Assert.Equal("4.9", VideoMemory.EnginePlan(Free(7.99)));
        foreach (var free in new[] { 8, 8.75, 9, 9.75, 10, 11, 12.8, 14.4 })
            Assert.Equal("5.0", VideoMemory.EnginePlan(Free(free)));
        // Under the text encoder's 5,757 MiB, so it cannot stay on the card whole.
        Assert.True(5.0 * 1024 < 5_757);
        Assert.Equal("1.0", VideoMemory.EnginePlan(0));
    }

    [Fact]
    public void Where_the_engine_keeps_the_model_is_worked_out_as_the_engine_does()
    {
        var (quick, square, better) = (Clip(), Clip(shape: PictureShape.Square), Clip(VideoQuality.Better));
        // The whole card, measured or not.
        Assert.Equal(VideoModelPlace.WholeCard, VideoMemory.Place(22 * Gb, 4 * Gb, quick));
        Assert.Equal(VideoModelPlace.WholeCard, VideoMemory.Place(null, null, better));
        // On a partly used card with the room: on the card, whatever the RAM (a Better clip took 444 s with 8.4 GB of RAM free, 411 with 51).
        Assert.Equal(VideoModelPlace.Card, VideoMemory.Place(Free(14.5), Gb, quick));
        Assert.Equal(VideoModelPlace.Card, VideoMemory.Place(Free(15.5), Gb, better));
        // Without the room, or Square: in RAM when the PC has about 12 GB of it free, else from the disk.
        Assert.Equal(VideoModelPlace.Ram, VideoMemory.Place(Free(14.4), 12 * Gb, quick));
        Assert.Equal(VideoModelPlace.Disk, VideoMemory.Place(Free(14.4), 12 * Gb - 1, quick));
        Assert.Equal(VideoModelPlace.Ram, VideoMemory.Place(Free(20), 30 * Gb, square));
        Assert.Equal(VideoModelPlace.Disk, VideoMemory.Place(Free(20), 8 * Gb, square));
        Assert.Equal(VideoModelPlace.Ram, VideoMemory.Place(Free(9), null, quick));
        // A Better clip is never made from the disk: in RAM, and refused when the RAM is not there.
        Assert.Equal(VideoModelPlace.Ram, VideoMemory.Place(Free(15), 2 * Gb, better));

        // From the disk the plan is 10, not 5: the card then holds the model after one reading (243 s on a PC with
        // 16 GB of RAM), where by 5 the engine read all of it again at every step (600 s).
        Assert.Equal("10.0", VideoMemory.EnginePlan(Free(13.5), quick, 8 * Gb));
        Assert.Equal("10.0", VideoMemory.EnginePlan(Free(20), square, 8 * Gb));
        Assert.Equal("5.0", VideoMemory.EnginePlan(Free(13.5), quick, 12 * Gb));
        Assert.Equal("5.0", VideoMemory.EnginePlan(Free(13.5), quick));
        // That takes 14 GB of the card free (step 4: with 13.0 to 13.3 two clips of eight stalled in the app); with
        // less the clip is refused, as before M24.
        Assert.Equal(14 * Gb, VideoMemory.FromDiskFree);
        Assert.False(VideoMemory.RamShortFor(Free(14), 6 * Gb, quick));
        Assert.True(VideoMemory.RamShortFor(Free(14) - 1, 6 * Gb, quick));
        Assert.False(VideoMemory.RamShortFor(Free(20), 6 * Gb, square));
        // Whatever the RAM under 12 GB: with 9.7 and 10.2 GB free the engine keeps the text encoder in RAM and the clip
        // took as long as with 4.6 (3 min 17 s in the app).
        Assert.False(VideoMemory.RamShortFor(Free(14), 10 * Gb, quick));
        Assert.True(VideoMemory.RamShortFor(Free(14) - 1, 10 * Gb, quick));
        Assert.True(VideoMemory.RamShortFor(Free(7), 11 * Gb, quick));
        Assert.False(VideoMemory.RamShortFor(Free(7), 12 * Gb, quick));
        Assert.False(VideoMemory.RamShortFor(Free(7), null, quick));
        // With the model on the card RAM changes nothing, plan or place.
        Assert.Equal("12.4", VideoMemory.EnginePlan(Free(15), quick, Gb));
        Assert.Equal("12.5", VideoMemory.EnginePlan(Free(15.5), better, Gb));
        Assert.Equal("-3", VideoMemory.EnginePlan(22 * Gb, quick, Gb));

        // What the video program holds of the PC's memory meanwhile, rounded up from the trial's working sets.
        Assert.Equal((3 * Gb, 10 * Gb, 19 * Gb, 7 * Gb), (VideoMemory.EngineRam(VideoModelPlace.WholeCard), VideoMemory.EngineRam(VideoModelPlace.Card),
            VideoMemory.EngineRam(VideoModelPlace.Ram), VideoMemory.EngineRam(VideoModelPlace.Disk)));
    }

    [Fact]
    public void A_better_clip_with_the_model_in_ram_needs_ram_to_spare_and_is_refused_in_words_without()
    {
        var better = Clip(VideoQuality.Better);
        Assert.Equal((Free(14.5), 27 * Gb), (VideoMemory.OwnInRamFree, VideoMemory.OwnInRamRam));
        // With Faster its decoder needs a little more of the card: with 14.3 GB free it worked in smaller pieces and
        // took three times as long, with 14.9 it was as fast as ever. So half a gigabyte more is asked for.
        var faster = Clip(VideoQuality.Better, faster: true);
        Assert.Equal((Free(14.5), Free(15)), (VideoMemory.OwnLeastFree(better), VideoMemory.OwnLeastFree(faster)));
        Assert.True(VideoMemory.RoomFor(Free(14.5), better));
        Assert.False(VideoMemory.RoomFor(Free(14.5), faster));
        Assert.True(VideoMemory.RoomFor(Free(15), faster));
        Assert.Equal(Free(15), VideoMemory.LeastNeed(faster));
        // The card's offer is the plain clip's: Faster is a choice made later.
        Assert.Equal(Free(14.5), VideoMemory.LeastNeed(VideoQuality.Better));
        // 14.5 to 15.5 GB of the card free: with 51 GB of RAM free a free card's time (424 s), with 20.6 twice that.
        // The line is 27 GB since M26 step 2 (24 before): at 25.0 and 25.7 GB free the clip was two minutes late.
        Assert.False(VideoMemory.RamShortFor(Free(15), 27 * Gb, better));
        Assert.True(VideoMemory.RamShortFor(Free(15), 27 * Gb - 1, better));
        Assert.True(VideoMemory.RamShortFor(Free(15), Free(25.7), better));
        Assert.True(VideoMemory.RamShortFor(Free(14.5), 20 * Gb, better));
        Assert.False(VideoMemory.RamShortFor(Free(15), null, better));
        // With the room for the model on the card, and on the whole card, RAM is not asked about.
        Assert.False(VideoMemory.RamShortFor(Free(15.5), Gb, better));
        Assert.False(VideoMemory.RamShortFor(22 * Gb, Gb, better));
        // Quick on the same card and PC is made, on the card.
        Assert.False(VideoMemory.RamShortFor(Free(15), Gb, Clip()));

        Assert.Equal("With 15.0 GB of graphics memory free, a Better clip keeps the video model in the PC’s own memory (RAM) while it’s made. " +
            "That takes about 27.0 GB of RAM free, and only 20.6 GB is free. With 15.5 GB of graphics memory free, it needs none of that. Quick works as things are.",
            ScreenNames.Plain(VideoMemory.TooLittleRam(better, Free(15), Free(20.6), alwaysPlanned: true)));
    }

    [Fact]
    public void No_previews_are_asked_for_at_betters_size()
    {
        // Each would be the whole clip turned into frames by the fast decoder: 21 GB at once at that size. It failed
        // every time and cost a reading of the model (85 seconds a clip on a PC with 16 GB of RAM).
        foreach (var shape in Enum.GetValues<PictureShape>())
        {
            Assert.True(VideoMemory.PreviewsFit(Clip(shape: shape)));
            Assert.False(VideoMemory.PreviewsFit(Clip(VideoQuality.Better, shape)));
        }
        Assert.True(VideoMemory.PreviewsFit(new VideoRequest("a fox", 832, 480)));
        // It is decided where every clip passes (the card coordinator), and nothing else about the request changes.
        var source = File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.Core", "Images", "CardCoordinator.cs"));
        Assert.Contains("var asked = IsVideoCrowded || !VideoMemory.PreviewsFit(request) ? request with { Preview = false } : request;", source);
        // The page already said so: at Better nothing shows until the clip is done.
        Assert.Contains("At Better nothing of it shows until it’s done", ScreenNames.Plain(VideoPanels.WhileMaking(VideoDecoder.Own)));

        // What the engine is sent for a Better clip differs from M20's in that one field and nothing else (the
        // owner's yes, 2026-11-19; the frames of a clip made each way were compared: the same). A Quick clip's body
        // is pinned whole, byte for byte, in VideoSecondRoundTests.
        var better = Clip(VideoQuality.Better);
        var (m20, now) = (DogAI.Engine.Images.SdApi.VideoBody(better with { Preview = true }, 9), DogAI.Engine.Images.SdApi.VideoBody(better with { Preview = false }, 9));
        Assert.Equal("tae", (string?)m20["preview"]);
        Assert.Equal("none", (string?)now["preview"]);
        Assert.Equal(m20.Select(p => p.Key), now.Select(p => p.Key));
        foreach (var (key, value) in m20)
            if (key != "preview") Assert.Equal(value?.ToJsonString(), now[key]?.ToJsonString());
    }

    [Fact]
    public void The_files_stay_in_windows_cache_only_while_the_pc_has_the_room()
    {
        var (quick, better) = (Clip(), Clip(VideoQuality.Better));
        // What a clip reads: the model, the text encoder and the fast decoder; with the model's own decoder that too.
        Assert.Equal(9_999_658_848 + 6_043_068_256 + 22_848_048, VideoEstimate.FilesBytes(quick));
        Assert.Equal(VideoEstimate.FilesBytes(quick) + 1_409_400_960, VideoEstimate.FilesBytes(better));

        // The trial, RAM locked to 32 GB: a clip on the whole card with 18.6 GB free left the files with Windows
        // (the next started in 8 seconds); one with the model in RAM, 20.6 GB free, did not (24 seconds).
        Assert.True(VideoMemory.FilesStay(Free(18.58), VideoModelPlace.WholeCard, quick));
        Assert.False(VideoMemory.FilesStay(Free(20.6), VideoModelPlace.Ram, quick));
        Assert.False(VideoMemory.FilesStay(Free(20.65), VideoModelPlace.Card, quick));
        // 16 GB: never. 64 GB: always.
        Assert.False(VideoMemory.FilesStay(Free(7.5), VideoModelPlace.WholeCard, quick));
        Assert.False(VideoMemory.FilesStay(Free(9.1), VideoModelPlace.Disk, quick));
        foreach (var place in Enum.GetValues<VideoModelPlace>())
        {
            Assert.True(VideoMemory.FilesStay(Free(47), place, better));
            // Not measured: not held against the next clip's estimate.
            Assert.True(VideoMemory.FilesStay(null, place, quick));
        }
    }

    [Fact]
    public void A_clip_starts_warm_only_when_the_free_ram_can_still_hold_the_files()
    {
        var now = new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc);
        var quick = Clip();
        bool Warm(double? ram, double large = 0, bool stayed = true, int minutesAgo = 3, VideoRequest? clip = null) =>
            VideoEstimate.IsWarm(now.AddMinutes(-minutesAgo), now, clip ?? quick, stayed, ram is { } r ? Free(r) : null, Free(large));

        // 64 GB: warm whatever is in memory besides (the trial: a clip's first step took 8 to 13 s after other work).
        Assert.True(Warm(48));
        Assert.True(Warm(40.7, large: 8.65));
        // 32 GB: warm right after a clip on the whole card, cold once a chat model was read in between (24 to 34 s).
        Assert.True(Warm(19));
        Assert.False(Warm(12, large: 8.65));
        Assert.False(Warm(20, large: 8.65));
        // 16 GB: never (151 s every time, where a warm clip takes 124).
        Assert.False(Warm(7.4));
        Assert.False(Warm(11));
        // Better reads its own decoder as well: 16.3 GB where Quick reads 15.
        Assert.True(Warm(15.5));
        Assert.False(Warm(15.5, clip: Clip(VideoQuality.Better)));
        // The clip before pushed the files out itself (the model in RAM on a PC without room for both).
        Assert.False(Warm(48, stayed: false));
        // As ever: only within ten minutes of a clip, and never before one.
        Assert.False(Warm(48, minutesAgo: 11));
        Assert.False(Warm(48, minutesAgo: -1));
        Assert.False(VideoEstimate.IsWarm(null, now, quick, true, Free(48), 0));
        // Without a RAM figure, the rule of M20: nothing large in memory.
        Assert.True(Warm(null));
        Assert.False(Warm(null, large: 1));

        // What it is worth: 29 seconds at the start.
        Assert.Equal(VideoEstimate.ColdStart - VideoEstimate.WarmStart, VideoEstimate.For(quick).Total - VideoEstimate.For(quick, warm: true).Total, 6);
    }

    [Fact]
    public void The_video_page_reads_the_card_and_ram_again_and_says_before_draw_when_a_clip_will_be_slow()
    {
        var page = File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.UI", "Pages", "VideoMake.razor"));
        Assert.Contains("id=\"video-slow\"", page);
        Assert.Contains("VideoMemory.FromDiskNote(ram)", page);
        Assert.Contains("VideoMemory.RamShortFor(room.Card, ram, request) ? VideoMemory.TooLittleRam(request, room.Card, ram, VideoMemory.AlwaysPlanned(CardTotal))", page);
        Assert.Contains("Coordinator.IsVideoFromDisk", page);
        Assert.Contains("Coordinator.VideoFilesStayed", page);
        // What Windows holds of the files is asked of the files (M41 step 3); when the last clip was made stands in until it is known.
        Assert.Contains("FileCache.HeldShare(FileCache.FilesOf(model))", page);
        Assert.Contains("(warmGiven ?? IsWarmFor(request)) ? 1 : HeldOf(request) ?? 0", page);
        Assert.Contains("VideoEstimate.For(request, held, PlaceBeforeDraw(request))", page);
        // A card with too little free for the clip is the card's refusal to make, not a line about RAM.
        Assert.Contains("if (!VideoMemory.RoomFor(room.Card, request)) return null;", page);
        // Never read beside a clip (it would be the clip's own memory), and not on every engine event.
        Assert.Contains("if (Session.IsMaking || Queue.IsRunning) return;", page);
        // A reading asked for while one runs is not lost: that one reads once more (M31: a voice server's start and its end come close together).
        Assert.Contains("while (Interlocked.Exchange(ref _readAgain, 0) == 1 && !Session.IsMaking && !Queue.IsRunning);", page);
        Assert.Contains("Engine.Changed += OnChatModelChanged;", page);
        Assert.Contains("Engine.Changed -= OnChatModelChanged;", page);
    }
}

/// <summary>Where the repository is, for tests that read a source file.</summary>
internal static class TestPaths
{
    public static string Repo
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
            return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
        }
    }
}
