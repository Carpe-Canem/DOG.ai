using System.Text;
using DogAI.Core;
using DogAI.Core.Models;
using DogAI.Data;
using DogAI.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace DogAI.Tests;

/// <summary>
/// M24 step 3: a mixture-of-experts model that does not fit the card whole keeps every layer there and the expert
/// weights of some layers in system memory (llama.cpp's <c>--n-cpu-moe</c>). The numbers the rule is checked against
/// were measured on Qwen3.6 35B-A3B with both engines (docs/PLAN.md, "M24 › Step 3").
/// </summary>
public class ExpertsInRamTests : IDisposable
{
    private const long Gb = 1L << 30, Mb = 1L << 20;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dogai-experts-" + Guid.NewGuid().ToString("N"));

    public ExpertsInRamTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ---- The model measured ----

    private const long Weights = 19_779_278_976;
    private const long ProjectorFile = 899_283_072;

    /// <summary>The trial's Qwen3.6 35B-A3B: 40 layers of 432 MiB of experts each, 8 of 256 read a token, a cache in 10 layers.</summary>
    private static ModelShape Moe(bool layout = true, long projector = ProjectorFile) => new()
    {
        WeightBytes = Weights, Layers = 40, KvBytesPerToken = 20_480, TrainedContext = 262_144, ProjectorBytes = projector,
        ExpertCount = 256, ExpertsUsed = 8, ExpertShare = 432.0 * Mb * 40 / Weights, ExpertLayerShare = layout ? 432.0 * Mb / Weights : null,
    };

    /// <summary>A budget as the app makes it: what the card has free less its margin, this PC's RAM speed.</summary>
    private static FitBudget Free(double cardGiB, double ramGiB = 46) =>
        new((long)(cardGiB * Gb) - FitBudget.VramMargin, (long)(ramGiB * Gb), 1008, 79);

    /// <summary>What the CUDA engine held with the experts of <paramref name="inRam"/> layers off the card (8,192 tokens, with the projector).</summary>
    private static double Held(int inRam) => 3.14 + (40 - inRam) * 432.0 / 1024;

    // ---- The rule ----

    /// <summary>
    /// Card free (GiB), the layers whose experts the rule keeps in system memory, what the model wrote that way, and
    /// what DOG.ai's layer split wrote with the same card (0 = not measured), in tokens a second.
    /// </summary>
    public static TheoryData<double, int, double, double> Measured => new()
    {
        { 4.01, 40, 58.3, 19.7 },
        { 6.02, 37, 63.2, 0 },
        { 8.01, 32, 71.8, 28.0 },
        { 10.02, 27, 81.5, 0 },
        { 11.79, 23, 90.8, 34.8 },
        { 13.80, 18, 102.6, 0 },
        { 15.82, 14, 111.2, 59.9 },
        { 17.83, 9, 138.8, 0 },
        { 19.84, 4, 169.5, 120.7 },
    };

    [Theory, MemberData(nameof(Measured))]
    public void With_part_of_the_card_free_every_layer_goes_on_it_and_some_layers_experts_stay_in_system_memory(double free, int inRam, double wrote, double splitWrote)
    {
        var fit = FitEstimator.Estimate(Moe(), 8192, Free(free));
        Assert.Equal((FitKind.Partial, 40, 40, inRam), (fit.Kind, fit.GpuLayers, fit.Layers, fit.ExpertLayersInRam));
        Assert.Equal("Partly on GPU", fit.Label);

        // What the engine really held leaves the card a gigabyte or more, never the fifth of one that made it crawl.
        Assert.InRange(free - Held(inRam), 0.85, 1.75);
        // The guess is under what was measured, by no more than three tenths.
        Assert.InRange(fit.TokensPerSecond, wrote * 0.7, wrote);

        // The split it replaces, kept for an engine that does not know the switch: slower by guess and by measurement.
        var split = FitEstimator.Estimate(Moe(layout: false), 8192, Free(free));
        Assert.Equal((FitKind.Partial, 0), (split.Kind, split.ExpertLayersInRam));
        Assert.Equal(split.GpuLayers, fit.SplitGpuLayers);
        Assert.True(fit.TokensPerSecond > split.TokensPerSecond * 1.3);
        if (splitWrote > 0) Assert.True(wrote > splitWrote * 1.3);
    }

    [Fact]
    public void One_layer_fewer_in_system_memory_would_pass_the_reserve()
    {
        Assert.Equal(512 * Mb, FitEstimator.ExpertReserve);
        var model = Moe();
        var overhead = FitEstimator.Overhead(8192) + Projectors.Need(ProjectorFile);
        double Counted(int inRam) => Weights - 432.0 * Mb * inRam + 20_480L * 8192 + overhead;
        foreach (var free in new[] { 5.0, 6.02, 7.3, 9.9, 11.79, 14.2, 16.0, 18.4, 20.5 })
        {
            var budget = Free(free);
            var fit = FitEstimator.Estimate(model, 8192, budget);
            Assert.True(fit.ExpertLayersInRam is > 0 and < 40, free.ToString());
            Assert.True(Counted(fit.ExpertLayersInRam) <= budget.VramBytes - FitEstimator.ExpertReserve);
            Assert.True(Counted(fit.ExpertLayersInRam - 1) > budget.VramBytes - FitEstimator.ExpertReserve);
        }
        // More card, fewer layers' experts off it; never more.
        var last = 41;
        for (var free = 4.0; free <= 20.75; free += 0.25)
        {
            var now = FitEstimator.Estimate(model, 8192, Free(free)).ExpertLayersInRam;
            Assert.True(now <= last && now > 0, free.ToString());
            last = now;
        }
    }

    [Fact]
    public void Everything_but_the_experts_must_fit_the_card_and_the_experts_must_fit_system_memory()
    {
        // 3.9 GB free: the rest of the model, its cache and working memory do not fit. Split by layers, as before.
        var small = FitEstimator.Estimate(Moe(), 8192, Free(3.9));
        Assert.Equal((FitKind.Partial, 0, null), (small.Kind, small.ExpertLayersInRam, small.SplitGpuLayers));
        Assert.InRange(small.GpuLayers, 1, 5);
        Assert.Equal(small, FitEstimator.Estimate(Moe(layout: false), 8192, Free(3.9)));

        // 23 layers' experts are 9.7 GB: system memory must hold them. Just under that the split still fits (it puts
        // half the model on the card, experts and all), and it is used as before; under that the model is too large.
        Assert.Equal(23, FitEstimator.Estimate(Moe(), 8192, Free(11.79, ramGiB: 9.8)).ExpertLayersInRam);
        var split = FitEstimator.Estimate(Moe(), 8192, Free(11.79, ramGiB: 9.6));
        Assert.Equal((FitKind.Partial, 0), (split.Kind, split.ExpertLayersInRam));
        Assert.Equal(split, FitEstimator.Estimate(Moe(layout: false), 8192, Free(11.79, ramGiB: 9.6)));
        var little = FitEstimator.Estimate(Moe(), 8192, Free(11.79, ramGiB: 5));
        Assert.Equal((FitKind.TooLarge, 0), (little.Kind, little.ExpertLayersInRam));

        // No graphics card: nothing to put every layer on.
        var none = FitEstimator.Estimate(Moe(), 8192, new FitBudget(0, 40 * Gb, 0, 79));
        Assert.Equal((FitKind.Partial, 0, 0), (none.Kind, none.GpuLayers, none.ExpertLayersInRam));
    }

    [Fact]
    public void A_model_whose_header_does_not_say_is_split_by_layers_as_before()
    {
        // The share alone (a split model with a part missing, a header from Hugging Face cut short) is not a layout.
        var fit = FitEstimator.Estimate(Moe(layout: false), 8192, Free(11.79));
        Assert.Equal((FitKind.Partial, 0, null), (fit.Kind, fit.ExpertLayersInRam, fit.SplitGpuLayers));
        Assert.InRange(fit.GpuLayers, 18, 24);
        foreach (var wrong in new double?[] { 0, -0.1, 1.5, double.NaN, 0.5 }) // 0.5 a layer of 40 is more than the model
            Assert.Equal(0, FitEstimator.Estimate(Moe() with { ExpertLayerShare = wrong }, 8192, Free(11.79)).ExpertLayersInRam);
        // A dense model has no experts to move, whatever a header says.
        var dense = Moe() with { ExpertCount = null, ExpertsUsed = null };
        Assert.Equal(0, FitEstimator.Estimate(dense, 8192, Free(11.79)).ExpertLayersInRam);
        // Unknown layer count: the 32 assumed are not this model's layers.
        Assert.Equal(0, FitEstimator.Estimate(Moe() with { Layers = null }, 8192, Free(11.79)).ExpertLayersInRam);
    }

    [Fact]
    public void A_model_that_fits_whole_is_loaded_whole()
    {
        var whole = FitEstimator.Estimate(Moe(), 8192, Free(23.3));
        Assert.Equal((FitKind.Full, 40, 0), (whole.Kind, whole.GpuLayers, whole.ExpertLayersInRam));
        // 65,536 tokens of context on a free card: the engine held 21.0 GiB and wrote 204 tokens a second. Before the
        // cache was counted for the layers that keep one, DOG.ai sent five layers to system memory (90 tokens a second).
        var longer = FitEstimator.Estimate(Moe(), 65_536, Free(23.3));
        Assert.Equal(FitKind.Full, longer.Kind);
        Assert.InRange(longer.NeededBytes / (double)Gb, 20.96, 22.8);
        Assert.Equal(FitKind.Partial, FitEstimator.Estimate(Moe() with { KvBytesPerToken = 81_920 }, 65_536, Free(23.3)).Kind);
    }

    // ---- From the plan to the engine ----

    [Fact]
    public void The_load_decision_carries_the_layers_and_the_split_to_fall_back_on()
    {
        var plan = FitEstimator.Estimate(Moe(), 8192, Free(11.79));
        var decision = LoadDecision.Decide("m", 8192, plan, Free(11.79), null, withProjector: true);
        Assert.Equal((-1, 23, plan.SplitGpuLayers, FitKind.Partial), (decision.GpuLayers, decision.ExpertLayersInRam, decision.SplitGpuLayers, decision.Fit));
        Assert.Null(decision.Refusal);
        Assert.True(decision.WantsRoom); // what sits unused on the card makes way first, as for any model that does not fit whole

        // Every other plan loads exactly as before.
        Assert.Equal(new LoadDecision(37, null, FitKind.Partial), LoadDecision.Decide("m", 8192, new FitResult(FitKind.Partial, 37, 80, 1, 1), Free(12), null));
        Assert.Equal(new LoadDecision(-1, null, FitKind.Full), LoadDecision.Decide("m", 8192, new FitResult(FitKind.Full, 40, 40, 1, 1), Free(12), null));
    }

    [Fact]
    public void A_benchmarks_setting_is_used_with_its_experts_and_a_split_from_before_is_not()
    {
        var plan = FitEstimator.Estimate(Moe(), 8192, Free(11.79));
        // Measured since M24 step 3: every layer on the card, 25 layers' experts off it.
        var tuned = new ModelRecord { Path = "m.gguf", TunedGpuLayers = -1, TunedExpertLayers = 25, TunedContext = 8192 };
        var decision = LoadDecision.Decide("m", 8192, plan, Free(11.79), tuned);
        Assert.Equal((-1, 25, plan.SplitGpuLayers), (decision.GpuLayers, decision.ExpertLayersInRam, decision.SplitGpuLayers));
        Assert.False(LoadDecision.TunedBeforeExperts(tuned, plan));
        // With less of the card free than the benchmark had, more layers' experts leave it; with more free, the measured setting stays.
        var less = FitEstimator.Estimate(Moe(), 8192, Free(8.01));
        Assert.Equal(32, LoadDecision.Decide("m", 8192, less, Free(8.01), tuned).ExpertLayersInRam);
        Assert.Equal(25, LoadDecision.Decide("m", 8192, FitEstimator.Estimate(Moe(), 8192, Free(15.82)), Free(15.82), tuned).ExpertLayersInRam);

        // A split a benchmark found before DOG.ai knew this way is slower than the plan: not used, and the row says so.
        var before = new ModelRecord { Path = "m.gguf", TunedGpuLayers = 19, TunedContext = 8192 };
        Assert.True(LoadDecision.TunedBeforeExperts(before, plan));
        Assert.Equal((-1, 23), (LoadDecision.Decide("m", 8192, plan, Free(11.79), before).GpuLayers, LoadDecision.Decide("m", 8192, plan, Free(11.79), before).ExpertLayersInRam));
        Assert.Contains("Run the benchmark again", ExpertPlacement.BenchmarkStale);
        // The same split measured since (an engine too old for the switch loaded it that way) is used.
        var since = new ModelRecord { Path = "m.gguf", TunedGpuLayers = 19, TunedExpertLayers = 0, TunedContext = 8192 };
        Assert.False(LoadDecision.TunedBeforeExperts(since, plan));
        Assert.Equal(new LoadDecision(19, null, FitKind.Partial), LoadDecision.Decide("m", 8192, plan, Free(11.79), since));
        // Whole on the card by a benchmark from before, and every plan without experts: as ever.
        var whole = new ModelRecord { Path = "m.gguf", TunedGpuLayers = -1, TunedContext = 8192 };
        Assert.False(LoadDecision.TunedBeforeExperts(whole, plan));
        Assert.False(LoadDecision.TunedBeforeExperts(before, FitEstimator.Estimate(Moe(layout: false), 8192, Free(11.79))));
        Assert.False(LoadDecision.TunedBeforeExperts(before, FitEstimator.Estimate(Moe(), 8192, Free(23.3))));
        Assert.False(LoadDecision.TunedBeforeExperts(null, plan));
        Assert.Equal(new LoadDecision(19, null, FitKind.Full), LoadDecision.Decide("m", 8192, FitEstimator.Estimate(Moe(), 8192, Free(23.3)), Free(23.3), before));
    }

    [Fact]
    public void The_engine_gets_one_more_switch_only_for_such_a_load()
    {
        string[] before =
        [
            "--model", @"D:\m\model.gguf", "--host", "127.0.0.1", "--port", "5123", "--ctx-size", "8192", "--gpu-layers", "999",
            "--parallel", "1", "--no-webui", "--jinja",
        ];
        string[] projector = ["--mmproj", @"D:\m\mmproj-F16.gguf", "--image-max-tokens", "1024"];

        // Without experts in system memory: the lists of before M24 step 3, whole.
        Assert.Equal(before, EngineManager.Arguments(@"D:\m\model.gguf", 5123, 8192, -1, null));
        Assert.Equal(before, EngineManager.Arguments(@"D:\m\model.gguf", 5123, 8192, -1, null, 0));
        Assert.Equal([.. before, .. projector], EngineManager.Arguments(@"D:\m\model.gguf", 5123, 8192, -1, @"D:\m\mmproj-F16.gguf", 0));
        Assert.Equal("28", EngineManager.Arguments("m.gguf", 1, 4096, 28, null, 0)[9]);

        // With them: the switch and its number, last.
        Assert.Equal([.. before, "--n-cpu-moe", "23"], EngineManager.Arguments(@"D:\m\model.gguf", 5123, 8192, -1, null, 23));
        var both = EngineManager.Arguments(@"D:\m\model.gguf", 5123, 8192, -1, @"D:\m\mmproj-F16.gguf", 40);
        Assert.Equal([.. before, .. projector, "--n-cpu-moe", "40"], both);
        Assert.Equal("--n-cpu-moe", EngineManager.ExpertSwitch);
        Assert.DoesNotContain(both, a => a is "--cpu-moe" or "-cmoe" or "--moe-cache-mib" or "--n-cpu-ffn" or "--override-tensor" or "-ot" or "--fit" or "--mlock" or "--load-mode");

        // What an engine from before the switch is answered with names the model and where to update, nothing else.
        var words = EngineManager.ExpertsStopped("Qwen3.6 35B-A3B");
        Assert.StartsWith("Qwen3.6 35B-A3B was loaded with whole layers in system memory", words);
        Assert.Contains(ModelsPlaces.EnginesName, words);
        Assert.Equal(new EngineOptions(8192, -1, null), new EngineOptions(8192, -1, null, 0, null));
    }

    [Fact]
    public void The_words_say_where_the_experts_are()
    {
        var fit = FitEstimator.Estimate(Moe(), 8192, Free(11.79));
        var detail = ExpertPlacement.FitDetail(fit);
        Assert.Contains("Every layer goes on the graphics card, and the experts of 23 of its 40 layers stay in system memory.", detail);
        Assert.StartsWith("Needs about ", detail);
        Assert.Contains("all 40 layers", ExpertPlacement.FitDetail(FitEstimator.Estimate(Moe(), 8192, Free(4.01))));
        Assert.Equal(", the experts of 23 layers in system memory", ExpertPlacement.Measured(23));
        Assert.Equal(", the experts of 1 layer in system memory", ExpertPlacement.Measured(1));
        Assert.Equal("", ExpertPlacement.Measured(0));
        Assert.Equal("", ExpertPlacement.Measured(null));
        Assert.Equal(", with the experts of 23 layers in system memory.", ExpertPlacement.Benchmarked(23));
        Assert.Equal("Retrying with the experts of 29 layers in system memory…", ExpertPlacement.Retrying(29));
    }

    [Fact]
    public void The_screens_use_the_words_and_the_engine_tells_a_load_with_experts_from_one_whole_on_the_card()
    {
        var ui = Path.Combine(TestPaths.Repo, "src", "DogAI.UI", "Components", "Models");
        Assert.Contains("ExpertPlacement.FitDetail(Fit)", File.ReadAllText(Path.Combine(ui, "FitBadge.razor")));
        var library = File.ReadAllText(Path.Combine(ui, "LibraryTab.razor"));
        Assert.Contains("ExpertPlacement.Measured(record.TunedExpertLayers)", library);
        Assert.Contains("LoadDecision.TunedBeforeExperts(record, m.Fit)", library);
        Assert.Contains("ExpertPlacement.Benchmarked(result.ExpertLayersInRam)", library);
        Assert.Contains("id=\"experts-problem\"", library);

        // Every layer is on the card in such a load, but not all of the model: its memory is never kept as "whole on the card".
        var engine = Path.Combine(TestPaths.Repo, "src", "DogAI.Engine");
        Assert.Contains("decision.GpuLayers < 0 && decision.ExpertLayersInRam == 0 && engine.State == EngineState.Ready", File.ReadAllText(Path.Combine(engine, "ModelLauncher.cs")));
        var benchmark = File.ReadAllText(Path.Combine(engine, "ModelBenchmark.cs"));
        Assert.Contains("layers < 0 && experts == 0 && probe is not null", benchmark);
        Assert.Contains("record.TunedExpertLayers = experts;", benchmark);
    }

    [Fact]
    public void What_the_loaded_model_holds_in_system_memory_counts_as_coming_back()
    {
        // 32 GB, 5 free: the loaded model's working set holds 18 (its file, mapped). Loading another model frees that.
        var hw = new HardwareProfile { Gpus = [new GpuInfo("NVIDIA GeForce RTX 4090", 24 * Gb, 22 * Gb, 2 * Gb)], RamTotalBytes = 32 * Gb, RamFreeBytes = 5 * Gb };
        Assert.Equal(1 * Gb, FitBudget.From(hw).RamBytes);
        Assert.Equal(19 * Gb, FitBudget.From(hw, 0, 18 * Gb).RamBytes);
        Assert.Equal(28 * Gb, FitBudget.From(hw, 0, 40 * Gb).RamBytes); // never more than the PC has
        Assert.Equal(1 * Gb, FitBudget.From(hw, 0, -5 * Gb).RamBytes);
        Assert.Equal(19 * Gb, FitBudget.From(hw with { RamTotalBytes = 0 }, 0, 18 * Gb).RamBytes);

        // So the model does not read "Too large for this PC" on its own row while it is loaded (seen at 32 and 16 GB).
        var loaded = FitBudget.From(hw, 10 * Gb, 18 * Gb);
        Assert.Equal(FitKind.Partial, FitEstimator.Estimate(Moe(), 8192, loaded).Kind);
        Assert.Equal(FitKind.TooLarge, FitEstimator.Estimate(Moe(), 8192, FitBudget.From(hw, 10 * Gb)).Kind);

        Assert.True(HardwareProbe.RamOfProcess(Environment.ProcessId) > 0);
        Assert.Equal(0, HardwareProbe.RamOfProcess(-1));
        Assert.Contains("HardwareProbe.RamOfProcess(running)", File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.Engine", "ModelLauncher.cs")));
        Assert.Contains("HardwareProbe.RamOfProcess(running)", File.ReadAllText(Path.Combine(TestPaths.Repo, "src", "DogAI.UI", "ModelsContext.cs")));
    }

    // ---- Reading the header ----

    private sealed record Tensor(string Name, ulong Bytes);

    /// <summary>The tensors of some layers: 40 bytes of attention and three expert tensors each, as llama.cpp names them.</summary>
    private static List<Tensor> Blocks(int from, int to, Func<int, ulong> experts)
    {
        var list = new List<Tensor>();
        for (var block = from; block < to; block++)
        {
            list.Add(new($"blk.{block}.attn_q.weight", 40));
            list.Add(new($"blk.{block}.ffn_gate_inp.weight", 8)); // the router is not an expert
            var third = experts(block) / 3;
            if (third == 0) continue;
            list.Add(new($"blk.{block}.ffn_gate_exps.weight", third));
            list.Add(new($"blk.{block}.ffn_down_exps.weight", third));
            list.Add(new($"blk.{block}.ffn_up_exps.weight", third));
        }
        return list;
    }

    /// <summary>A GGUF file: the values, the tensor list, padding to the alignment, then as many bytes as the tensors take.</summary>
    private static byte[] Gguf(IReadOnlyList<Tensor> tensors, int blocks = 4, int? interval = null, int? parts = null, bool experts = true, bool data = true)
    {
        var stream = new MemoryStream();
        var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        void Str(string s) { var bytes = Encoding.UTF8.GetBytes(s); w.Write((ulong)bytes.Length); w.Write(bytes); }
        void Number(string key, uint value) { Str(key); w.Write(4u); w.Write(value); }
        var pairs = new List<Action> { () => { Str("general.architecture"); w.Write(8u); Str("qwen35moe"); }, () => Number("qwen35moe.block_count", (uint)blocks) };
        pairs.Add(() => Number("qwen35moe.attention.head_count", 16));
        pairs.Add(() => Number("qwen35moe.attention.head_count_kv", 2));
        pairs.Add(() => Number("qwen35moe.attention.key_length", 256));
        pairs.Add(() => Number("qwen35moe.attention.value_length", 256));
        if (experts)
        {
            pairs.Add(() => Number("qwen35moe.expert_count", 256));
            pairs.Add(() => Number("qwen35moe.expert_used_count", 8));
        }
        if (interval is { } every) pairs.Add(() => Number("qwen35moe.full_attention_interval", (uint)every));
        if (parts is { } count) pairs.Add(() => { Str("split.count"); w.Write(2u); w.Write((ushort)count); });

        w.Write(Encoding.ASCII.GetBytes("GGUF"));
        w.Write(3u);
        w.Write((ulong)tensors.Count);
        w.Write((ulong)pairs.Count);
        foreach (var pair in pairs) pair();
        ulong offset = 0;
        foreach (var tensor in tensors)
        {
            Str(tensor.Name);
            w.Write(1u);
            w.Write(tensor.Bytes); // as many elements as bytes, so a size guessed from the elements is the size
            w.Write(12u);
            w.Write(offset);
            offset += tensor.Bytes;
        }
        w.Flush();
        if (data)
        {
            while (stream.Length % 32 != 0) stream.WriteByte(0);
            stream.Write(new byte[offset]);
        }
        return stream.ToArray();
    }

    private string Save(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static List<Tensor> Whole(Func<int, ulong> experts, int blocks = 4) =>
        [new("token_embd.weight", 100), .. Blocks(0, blocks, experts), new("output.weight", 60)];

    [Fact]
    public void The_tensor_list_says_how_much_of_each_layer_is_experts()
    {
        // Four layers of 300 bytes of experts, 48 of other things, and 160 outside the layers: 1,552 bytes of tensors.
        var tensors = Whole(_ => 300);
        var file = GgufReader.TryRead(Save("moe.gguf", Gguf(tensors)))!;
        Assert.Equal(300 / 1552.0, file.ExpertLayerShare!.Value, 9);
        Assert.Equal(1200 / 1552.0, file.ExpertShare!.Value, 9);
        Assert.Equal(file.ExpertLayerShare, file.ToShape(20 * Gb).ExpertLayerShare);

        // The last tensor in the file ends the file; a stream whose length is not known takes it from its elements.
        var lastIsExpert = new List<Tensor>(tensors);
        (lastIsExpert[^1], lastIsExpert[5]) = (lastIsExpert[5], lastIsExpert[^1]);
        Assert.Equal(300 / 1552.0, GgufReader.TryRead(Save("last.gguf", Gguf(lastIsExpert)))!.ExpertLayerShare!.Value, 9);
        Assert.Equal(300 / 1552.0, GgufReader.Read(new MemoryStream(Gguf(tensors, data: false))).ExpertLayerShare!.Value, 9);

        // The real file: 432 MiB a layer of 18.4 GiB.
        Assert.Equal(0.0229, Moe().ExpertLayerShare!.Value, 4);
    }

    [Fact]
    public void Layers_that_differ_or_have_no_experts_give_no_layout_and_keep_the_share()
    {
        // One layer with twice the experts, one with a hundredth more than the others (inside what counts as the same).
        var uneven = GgufReader.TryRead(Save("uneven.gguf", Gguf(Whole(block => block == 2 ? 600UL : 300UL))))!;
        Assert.Null(uneven.ExpertLayerShare);
        Assert.NotNull(uneven.ExpertShare);
        var nearly = GgufReader.TryRead(Save("nearly.gguf", Gguf(Whole(block => block == 2 ? 30_300UL : 30_000UL))))!;
        Assert.NotNull(nearly.ExpertLayerShare);
        // The smallest layer is what counts as leaving the card: counting more would overfill it.
        Assert.Equal(30_000 / (double)(100 + 60 + 4 * 48 + 3 * 30_000 + 30_300), nearly.ExpertLayerShare!.Value, 9);

        // A layer without experts, fewer layers than the header says, an expert tensor outside the layers.
        Assert.Null(GgufReader.TryRead(Save("gap.gguf", Gguf(Whole(block => block == 1 ? 0UL : 300UL))))!.ExpertLayerShare);
        Assert.Null(GgufReader.TryRead(Save("short.gguf", Gguf(Whole(_ => 300), blocks: 5)))!.ExpertLayerShare);
        List<Tensor> stray = [.. Whole(_ => 300), new("shared_exps.weight", 90)];
        var outside = GgufReader.TryRead(Save("stray.gguf", Gguf(stray)))!;
        Assert.Null(outside.ExpertLayerShare);
        Assert.NotNull(outside.ExpertShare);

        // A dense model is not read into its list; a list cut short costs the layout and the share, nothing else.
        var dense = GgufReader.TryRead(Save("dense.gguf", Gguf(Whole(_ => 300), experts: false)))!;
        Assert.Null(dense.ExpertLayerShare);
        Assert.Null(dense.ExpertShare);
        var cut = GgufReader.Read(new MemoryStream(Gguf(Whole(_ => 300), data: false)[..^30]));
        Assert.Null(cut.ExpertLayerShare);
        Assert.Null(cut.ExpertShare);
        Assert.Equal((256, 4), (cut.ExpertCount, cut.BlockCount));
    }

    [Fact]
    public void A_split_models_parts_are_counted_together()
    {
        // Two files: the first holds the values and layers 0 and 1, the second layers 2 and 3. Each lists only its own tensors.
        List<Tensor> first = [new("token_embd.weight", 100), .. Blocks(0, 2, _ => 300)];
        List<Tensor> second = [.. Blocks(2, 4, _ => 300), new("output.weight", 60)];
        var one = Save("big-00001-of-00002.gguf", Gguf(first, parts: 2));
        var two = Save("big-00002-of-00002.gguf", Gguf(second, parts: 2));
        var info = GgufReader.TryRead(one)!;
        Assert.Equal(300 / 1552.0, info.ExpertLayerShare!.Value, 9);
        Assert.Equal(1200 / 1552.0, info.ExpertShare!.Value, 9);

        // A stream of the first part alone, or the second part by itself: the share of what was read, no layout.
        var alone = GgufReader.Read(new MemoryStream(Gguf(first, parts: 2)));
        Assert.Null(alone.ExpertLayerShare);
        Assert.NotNull(alone.ExpertShare);
        Assert.Null(GgufReader.TryRead(two)!.ExpertLayerShare);

        // A part that is not there, or is not a model file.
        File.Delete(two);
        Assert.Null(GgufReader.TryRead(one)!.ExpertLayerShare);
        Assert.NotNull(GgufReader.TryRead(one)!.ExpertShare);
        File.WriteAllText(two, "not a model");
        Assert.Null(GgufReader.TryRead(one)!.ExpertLayerShare);
    }

    [Fact]
    public void A_model_that_keeps_a_cache_in_one_layer_of_four_is_counted_so()
    {
        // Qwen3.6 35B-A3B: 40 layers, 2 heads of 256 + 256 at two bytes. All layers: 81,920 bytes a token; measured: 21,500.
        var every = GgufReader.Read(new MemoryStream(Gguf(Whole(_ => 300, 40), blocks: 40, data: false)));
        Assert.Equal((null, 40, 81_920L), (every.FullAttentionInterval, every.CachedLayers, every.KvBytesPerToken));
        var fourth = GgufReader.Read(new MemoryStream(Gguf(Whole(_ => 300, 40), blocks: 40, interval: 4, data: false)));
        Assert.Equal((4, 10, 20_480L), (fourth.FullAttentionInterval, fourth.CachedLayers, fourth.KvBytesPerToken));
        Assert.Equal(20_480, fourth.ToShape(20 * Gb).KvBytesPerToken);
        // Rounded up when the layers do not divide; an interval of one, or none, is every layer.
        Assert.Equal(11, GgufReader.Read(new MemoryStream(Gguf(Whole(_ => 300, 42), blocks: 42, interval: 4, data: false))).CachedLayers);
        Assert.Equal(40, GgufReader.Read(new MemoryStream(Gguf(Whole(_ => 300, 40), blocks: 40, interval: 1, data: false))).CachedLayers);
        Assert.Equal(40, GgufReader.Read(new MemoryStream(Gguf(Whole(_ => 300, 40), blocks: 40, interval: 0, data: false))).CachedLayers);
    }

    // ---- Kept with the model ----

    [Fact]
    public async Task The_benchmarks_expert_layers_are_kept_in_the_models_record_and_a_row_from_before_has_none()
    {
        var paths = new AppPaths(Path.Combine(_root, "data"));
        paths.EnsureCreated();
        var services = new ServiceCollection().AddSingleton(paths).AddDogData().BuildServiceProvider();
        try
        {
            // The schema of the build before, with a benchmark's row in it.
            await using (var db = await services.GetRequiredService<IDbContextFactory<DogDbContext>>().CreateDbContextAsync())
            {
                await db.GetService<IMigrator>().MigrateAsync("20261118092443_ClipsParts");
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO ModelRecords (Path, AddedAt, TunedGpuLayers, TunedContext, TunedWithProjector, MeasuredVramProjector) VALUES ('z:\\models\\old.gguf', '2026-11-18', 19, 8192, 0, 0)");
            }
            await services.MigrateDogDatabaseAsync();
            var store = services.GetRequiredService<IModelRecordStore>();
            var old = (await store.FindAsync(@"Z:\models\old.gguf"))!;
            Assert.Equal((19, null), (old.TunedGpuLayers, old.TunedExpertLayers));

            old.TunedGpuLayers = -1;
            old.TunedExpertLayers = 23;
            await store.SaveAsync(old);
            Assert.Equal((-1, 23), ((await store.FindAsync(@"Z:\models\old.gguf"))!.TunedGpuLayers, (await store.FindAsync(@"Z:\models\old.gguf"))!.TunedExpertLayers));
            await store.SaveAsync(new ModelRecord { Path = @"Z:\models\new.gguf", TunedGpuLayers = -1, TunedExpertLayers = 0, TunedContext = 8192 });
            Assert.Equal(0, (await store.FindAsync(@"Z:\models\new.gguf"))!.TunedExpertLayers);
        }
        finally
        {
            await services.DisposeAsync();
        }
    }
}

/// <summary>
/// The real engine with a real mixture-of-experts model. Runs only when DOGAI_TEST_MOE_MODEL points at one (a GGUF
/// whose header says how much of each layer is experts); DOGAI_LLAMA_SERVER picks the engine. Run it alone.
/// </summary>
public class ExpertsInRamSmokeTests
{
    [Fact]
    public async Task The_real_engine_keeps_the_experts_in_system_memory_and_answers()
    {
        var model = Environment.GetEnvironmentVariable("DOGAI_TEST_MOE_MODEL");
        if (string.IsNullOrEmpty(model)) return;
        var info = GgufReader.TryRead(model)!;
        Assert.True(info.ExpertLayerShare is > 0, "the header gives no layout of experts");
        var layers = info.BlockCount!.Value;

        using var http = new LoopbackHttp();
        using var engine = new EngineManager(http, new LlamaServerLocator(new AppPaths(Path.GetTempPath())));
        var said = new List<string>();
        engine.Output += line => { lock (said) said.Add(line); };

        // Every layer's experts off the card: what is left there is a small part of the file.
        await engine.LoadAsync(model, new EngineOptions(4096, -1, null, layers, 0));
        Assert.True(engine.IsLoaded, engine.Error);
        Assert.Equal((-1, layers, null), (engine.GpuLayers, engine.ExpertLayersInRam, engine.ExpertsProblem));
        var timings = await engine.BenchmarkAsync(48);
        Assert.True(timings.GenerateTokensPerSecond > 1, timings.GenerateTokensPerSecond.ToString());
        Console.WriteLine($"experts of all {layers} layers in system memory: {timings.GenerateTokensPerSecond:0.0} tokens a second");

        // Set aside for a picture, it comes back the same way.
        Assert.True(await engine.RestAsync());
        Assert.Equal(layers, engine.ExpertLayersInRam);
        Assert.InRange(await engine.CountTokensAsync("Hello there, how are you?"), 3, 12);
        Assert.Equal((true, layers), (engine.IsLoaded, engine.ExpertLayersInRam));
        await engine.UnloadAsync();
    }

    /// <summary>
    /// An engine from before the switch stops at once and names it. Stood in for by a small batch file that answers so
    /// when it is given the switch, and otherwise starts the real engine.
    /// </summary>
    [Fact]
    public async Task An_engine_that_does_not_know_the_switch_loads_the_model_split_by_layers_and_says_so()
    {
        var model = Environment.GetEnvironmentVariable("DOGAI_TEST_MOE_MODEL");
        if (string.IsNullOrEmpty(model)) return;
        var locator = new LlamaServerLocator(new AppPaths(Path.GetTempPath()));
        var real = locator.Find();
        Assert.NotNull(real);

        var folder = Path.Combine(Path.GetTempPath(), "dogai-old-engine-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var old = Path.Combine(folder, "llama-server.cmd");
        await File.WriteAllLinesAsync(old,
        [
            "@echo off",
            "echo %* | findstr /C:\"--n-cpu-moe\" >nul && (echo error: invalid argument: --n-cpu-moe 1>&2 & exit /b 1)",
            $"\"{real}\" %*",
        ]);
        var before = Environment.GetEnvironmentVariable(LlamaServerLocator.OverrideVariable);
        Environment.SetEnvironmentVariable(LlamaServerLocator.OverrideVariable, old);
        try
        {
            using var http = new LoopbackHttp();
            using var engine = new EngineManager(http, locator);
            // Without a split to fall back on, the load fails and says what the engine said.
            await engine.LoadAsync(model, new EngineOptions(4096, -1, null, 5, null));
            Assert.Equal(EngineState.Failed, engine.State);
            Assert.Contains("--n-cpu-moe", engine.Error);
            Assert.Null(engine.ExpertsProblem);

            await engine.LoadAsync(model, new EngineOptions(4096, -1, null, 5, 0));
            Assert.True(engine.IsLoaded, engine.Error);
            Assert.Equal((0, 0), (engine.GpuLayers, engine.ExpertLayersInRam));
            Assert.Contains("too old to keep only the model's experts", engine.ExpertsProblem);
            // Set aside and back: as it was loaded, without asking the old engine for the switch again.
            Assert.True(await engine.RestAsync());
            Assert.InRange(await engine.CountTokensAsync("Hello there, how are you?"), 3, 12);
            Assert.Equal((true, 0, 0), (engine.IsLoaded, engine.GpuLayers, engine.ExpertLayersInRam));
            await engine.UnloadAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable(LlamaServerLocator.OverrideVariable, before);
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }
}
