namespace DogAI.Core.Models;

/// <summary>
/// What the fit estimate needs to know about a model. Every field except the size is optional;
/// missing facts are filled with rough guesses so a file listed online still gets a badge.
/// </summary>
public sealed record ModelShape
{
    /// <summary>Size of the weights on disk (all parts of a split model together).</summary>
    public required long WeightBytes { get; init; }

    public int? Layers { get; init; }

    /// <summary>Memory the context cache needs per token of context, from the model header.</summary>
    public long? KvBytesPerToken { get; init; }

    public int? TrainedContext { get; init; }

    /// <summary>
    /// Size of the projector file loaded beside the model so it can see pictures (M17), or 0. It sits on the graphics
    /// card whole (<see cref="Projectors.Need"/>).
    /// </summary>
    public long ProjectorBytes { get; init; }

    /// <summary>Mixture-of-experts models only read part of their weights for each token.</summary>
    public int? ExpertCount { get; init; }
    public int? ExpertsUsed { get; init; }

    /// <summary>
    /// Context cache per token for a standard transformer: keys and values (2) for every layer,
    /// for each key/value head, at 16-bit (2 bytes) precision.
    /// </summary>
    public static long? KvPerToken(int? layers, int? kvHeads, int? keyLength, int? valueLength)
    {
        if (layers is not > 0 || kvHeads is not > 0 || keyLength is not > 0) return null;
        var value = valueLength is > 0 ? valueLength.Value : keyLength.Value;
        return (long)layers.Value * kvHeads.Value * (keyLength.Value + value) * 2;
    }

    /// <summary>A guess for files whose header has not been read: about 128 KB per token for an 8B model, growing slowly with size.</summary>
    internal long KvPerTokenOrGuess() =>
        KvBytesPerToken is > 0 ? KvBytesPerToken.Value
            : (long)(128 * 1024 * Math.Sqrt(Math.Max(0.1, WeightBytes / (4.5 * Sizes.GiB))));

    /// <summary>
    /// The share of the weights that are expert weights, from the model's own header (the sizes of its expert
    /// tensors against all of them; M24), or null when the header was not read that far. Qwen3.6 35B-A3B: 0.9.
    /// </summary>
    public double? ExpertShare { get; init; }

    /// <summary>
    /// One layer's expert weights as a share of all the weights, when every layer holds the same amount of them (from
    /// the header's tensor list; M24 step 3. Qwen3.6 35B-A3B: 0.0229, 432 MiB a layer). With it a model that does not
    /// fit the card whole can keep every layer there and only some layers' experts in system memory
    /// (<see cref="FitResult.ExpertLayersInRam"/>). Null when the header does not say: such a model is split by layers.
    /// </summary>
    public double? ExpertLayerShare { get; init; }

    /// <summary>
    /// A mixture-of-experts model gets less speed out of each byte it reads than a dense one (it picks its experts
    /// anew in every layer for every token). Measured on the one such model on this PC (M24: Qwen3.6 35B-A3B, both
    /// engines, whole on the card and split four ways): by the header's share alone every guess came out 9 to 54%
    /// too high; with this none is above what was measured (1 to 30% under, as the guesses for dense models are).
    /// </summary>
    public const double ExpertEfficiency = 0.64;

    /// <summary>
    /// What the speed guess takes as the share of the weights read for each generated token. A mixture-of-experts
    /// model reads everything that is not an expert, and of the experts only those it uses: counted from the
    /// header's own share (<see cref="ExpertShare"/>: 11% for the 35B-A3B) and <see cref="ExpertEfficiency"/>.
    /// Without the header's share it is the guess from before M24 (the experts taken for four fifths of the model),
    /// which came out 30 to 58% too slow for that model.
    /// </summary>
    internal double ActiveShare
    {
        get
        {
            if (ExpertCount is not > 1 || ExpertsUsed is not > 0) return 1;
            var used = Math.Min(1.0, ExpertsUsed.Value / (double)ExpertCount.Value);
            return ExpertShare is > 0 and <= 1 and var experts
                ? Math.Min(1, (1 - experts + experts * used) / ExpertEfficiency)
                : Math.Min(1, 0.2 + 0.8 * used);
        }
    }
}

/// <summary>How much memory DOG.ai may plan to use, and how fast it is.</summary>
/// <param name="VramBytes">Graphics memory available to a model, after other programs.</param>
/// <param name="RamBytes">System memory available for the part of a model that does not fit on the card.</param>
public sealed record FitBudget(long VramBytes, long RamBytes, double GpuGBps, double RamGBps)
{
    /// <summary>Kept free on the card for Windows and other programs.</summary>
    public const long VramMargin = 512L * 1024 * 1024;

    /// <summary>Kept free in system memory so Windows and the app itself stay responsive.</summary>
    public const long RamMargin = 4 * Sizes.GiB;

    /// <param name="engineVramBytes">Graphics memory DOG.ai's own engine holds now; it is given back when another model loads.</param>
    /// <param name="engineRamBytes">
    /// System memory the chat engine holds now (its working set), given back the same way. Without it a model loaded
    /// partly in system memory read "Too large for this PC" on its own row while it was loaded, and so did every model
    /// that would take its place (M24 step 3, seen with 32 and 16 GB of RAM).
    /// </param>
    public static FitBudget From(HardwareProfile hw, long engineVramBytes = 0, long engineRamBytes = 0)
    {
        var gpu = hw.MainGpu;
        var vram = gpu is null ? 0 : Math.Max(0, gpu.FreeBytes + engineVramBytes - VramMargin);
        // Never more than the PC has: a working set can count pages Windows already counts as free.
        var free = hw.RamFreeBytes + Math.Max(0, engineRamBytes);
        if (hw.RamTotalBytes > 0) free = Math.Min(free, hw.RamTotalBytes);
        var ram = Math.Max(0, free - RamMargin);
        return new FitBudget(vram, ram, GpuBandwidth.For(gpu?.Name), RamSpeed.Usable(hw.RamGbps) ?? RamGbps);
    }

    /// <summary>
    /// The speed taken for a PC whose memory was not measured (<see cref="HardwareProfile.RamGbps"/> is null): typical
    /// dual-channel DDR5. Since M24 DOG.ai measures it once per PC (<see cref="RamSpeed"/>); this PC reads 78 to 82.
    /// </summary>
    public const double RamGbps = 60;
}

public enum FitKind
{
    /// <summary>Everything is on the graphics card: fast.</summary>
    Full,
    /// <summary>Part of the model runs from system memory: works, but slower.</summary>
    Partial,
    /// <summary>Does not fit even with system memory helping.</summary>
    TooLarge,
}

/// <param name="GpuLayers">Layers to put on the graphics card. Equal to the layer count for a full fit.</param>
/// <param name="NeededBytes">Total memory the model needs at this context size.</param>
/// <param name="TokensPerSecond">A rough speed estimate; replaced by a measured value after a benchmark.</param>
public sealed record FitResult(FitKind Kind, int GpuLayers, int Layers, long NeededBytes, double TokensPerSecond)
{
    /// <summary>
    /// For a mixture-of-experts model that does not fit the card whole (M24 step 3): every layer goes on the graphics
    /// card, and the expert weights of this many layers stay in system memory (the engine's <c>--n-cpu-moe</c>). The
    /// model reads only a few of its experts for each token, so this writes 1.5 to 3 times as fast as sending whole
    /// layers to system memory. 0 for every other plan; <see cref="GpuLayers"/> is then what decides.
    /// </summary>
    public int ExpertLayersInRam { get; init; }

    /// <summary>
    /// With <see cref="ExpertLayersInRam"/>: the layers the plain split would put on the card instead, for an engine
    /// that stops when given the expert switch (one too old for it). Null when that split would not fit this PC.
    /// </summary>
    public int? SplitGpuLayers { get; init; }

    public string Label => Kind switch
    {
        FitKind.Full => "Fits on GPU",
        FitKind.Partial => "Partly on GPU",
        _ => "Too large for this PC",
    };

    /// <summary>
    /// The fit badge's explanation for a model that is too large. It must hold in both cases of
    /// <see cref="LoadDecision"/>'s refusal: less memory in all than the model needs, and enough in all that cannot
    /// be shared out layer by layer. It used to say "more than the graphics card and system memory have free", which
    /// was untrue in the second case (seen in M26 step 2 beside the refusal "About 11.0 GB of graphics memory and
    /// 9.4 GB of system memory can be used", for a model that needs 20.4 GB).
    /// </summary>
    public string TooLargeDetail =>
        $"Needs about {Sizes.Gb(NeededBytes)}, which the graphics card and system memory cannot hold between them as things are.";

    public string SpeedText => Kind == FitKind.TooLarge || TokensPerSecond <= 0 ? "" : $"~{Math.Max(1, Math.Round(TokensPerSecond)):0} tok/s";
}

/// <summary>
/// Judges whether a model fits: its weights, plus the context cache for the chosen context length,
/// plus working memory, compared with free graphics memory. Speed comes from how many bytes each
/// generated token has to read and how fast the card (and system memory) can read them.
/// </summary>
public static class FitEstimator
{
    /// <summary>Working memory the engine needs on the card besides weights and cache.</summary>
    public static long Overhead(int context) => 640L * 1024 * 1024 + 8L * 1024 * context;

    /// <summary>Real decoding reaches about this share of the memory's rated speed.</summary>
    private const double Efficiency = 0.6;

    private const int AssumedLayers = 32;

    public static FitResult Estimate(ModelShape model, int context, FitBudget budget)
    {
        if (model.TrainedContext is > 0 and var trained) context = Math.Min(context, trained);
        context = Math.Max(512, context);

        var layers = model.Layers is > 0 ? model.Layers.Value : AssumedLayers;
        var weights = Math.Max(1, model.WeightBytes);
        var kv = model.KvPerTokenOrGuess() * context;
        // A projector is not spread over layers: it counts with the working memory, on the card either way.
        var overhead = Overhead(context) + Projectors.Need(model.ProjectorBytes);
        var needed = weights + kv + overhead;
        var perToken = weights * model.ActiveShare;

        if (needed <= budget.VramBytes)
            return new FitResult(FitKind.Full, layers, layers, needed, Efficiency * budget.GpuGBps * 1e9 / perToken);

        var split = Split(layers, weights, kv, overhead, needed, perToken, budget);
        // A mixture-of-experts model: its experts in system memory, where that is faster than the split (M24 step 3).
        if (model.Layers is > 0 && ExpertsInRam(model, layers, weights, kv, overhead, needed, perToken, budget) is { } experts
            && (split.Kind == FitKind.TooLarge || experts.TokensPerSecond >= split.TokensPerSecond))
            return experts with { SplitGpuLayers = split.Kind == FitKind.Partial ? split.GpuLayers : null };
        return split;
    }

    /// <summary>Partial offload: each layer brings its share of weights and cache onto the card; the other layers run from system memory.</summary>
    private static FitResult Split(int layers, long weights, long kv, long overhead, long needed, double perToken, FitBudget budget)
    {
        var perLayer = (weights + kv) / (double)layers;
        var onGpu = budget.VramBytes <= overhead ? 0 : (int)Math.Clamp(Math.Floor((budget.VramBytes - overhead) / perLayer), 0, layers - 1);
        var gpuShare = onGpu / (double)layers;
        var inRam = (long)((weights + kv) * (1 - gpuShare));
        if (inRam > budget.RamBytes)
            return new FitResult(FitKind.TooLarge, 0, layers, needed, 0);

        var seconds = (gpuShare > 0 ? perToken * gpuShare / (Efficiency * budget.GpuGBps * 1e9) : 0) +
                      perToken * (1 - gpuShare) / (Efficiency * budget.RamGBps * 1e9);
        return new FitResult(FitKind.Partial, onGpu, layers, needed, 1 / seconds);
    }

    /// <summary>
    /// Kept free on the card, beyond <see cref="FitBudget.VramMargin"/>, when a model's experts are placed to fill it:
    /// a card that overflows by a fifth of a gigabyte writes under one token a second (M24: 0.8 where 80 were due), and
    /// the layers' experts come in pieces of nearly half a gigabyte.
    /// </summary>
    public const long ExpertReserve = 512L * 1024 * 1024;

    /// <summary>
    /// The plan that keeps every layer of a mixture-of-experts model on the card and the expert weights of as few
    /// layers as possible in system memory. Null when the model is not one, its header does not say how much of each
    /// layer is experts, even the rest of it does not fit the card, or system memory cannot hold the experts.
    /// </summary>
    /// <remarks>
    /// What the card holds: everything that is not an expert, the cache and the working memory, and the experts of the
    /// layers that stay. Measured on Qwen3.6 35B-A3B with both engines (M24 step 3): the engine held 0.2 to 0.35 GB
    /// less than this counts, at every number of layers and context size tried. The speed is the split's own guess with
    /// the bytes shared out the same way: what a token reads on the card at the card's speed, what it reads of the
    /// experts in system memory at that memory's speed.
    /// </remarks>
    private static FitResult? ExpertsInRam(ModelShape model, int layers, long weights, long kv, long overhead, long needed, double perToken, FitBudget budget)
    {
        if (model.ExpertCount is not > 1 || model.ExpertsUsed is not > 0 || model.ExpertLayerShare is not { } share || share is not (> 0 and <= 1)) return null;
        var perLayer = weights * share;
        var experts = perLayer * layers;
        if (experts >= weights || budget.GpuGBps <= 0 || budget.RamGBps <= 0) return null;

        // Everything but the experts must fit as any whole model must; the reserve only limits the experts added to it.
        var room = budget.VramBytes - (weights - experts + kv + overhead);
        if (room < 0) return null;
        var onCard = (int)Math.Clamp(Math.Floor((room - ExpertReserve) / perLayer), 0, layers - 1);
        var inRam = layers - onCard;
        if (perLayer * inRam > budget.RamBytes) return null;

        var used = Math.Min(1.0, model.ExpertsUsed.Value / (double)model.ExpertCount.Value);
        var read = weights - experts + experts * used;
        var fromRam = perToken * (perLayer * inRam * used / read);
        var seconds = (perToken - fromRam) / (Efficiency * budget.GpuGBps * 1e9) + fromRam / (Efficiency * budget.RamGBps * 1e9);
        return new FitResult(FitKind.Partial, layers, layers, needed, 1 / seconds) { ExpertLayersInRam = inRam };
    }
}

/// <summary>What to do when asked to load a model: how many layers to put on the card, or why not to load it.</summary>
/// <param name="GpuLayers">-1 means every layer.</param>
/// <param name="Refusal">Set when the model should not be loaded; says why in plain words.</param>
/// <param name="Fit">How the model was judged against the memory free now; null when its header could not be read.</param>
public sealed record LoadDecision(int GpuLayers, string? Refusal, FitKind? Fit = null)
{
    /// <summary>The projector file to load beside the model so it can see pictures, when it has one (M17). It was counted in the fit.</summary>
    public string? Projector { get; init; }

    /// <summary>
    /// For a mixture-of-experts model that does not fit the card whole: the number of layers whose expert weights stay
    /// in system memory, with every layer on the card (<see cref="FitResult.ExpertLayersInRam"/>; M24 step 3). 0 loads
    /// the model exactly as before.
    /// </summary>
    public int ExpertLayersInRam { get; init; }

    /// <summary>With <see cref="ExpertLayersInRam"/>: the layer split to load with instead, should the engine not know the switch.</summary>
    public int? SplitGpuLayers { get; init; }

    /// <summary>
    /// True when the model does not fit on the graphics card as things are: worth letting go what else sits there
    /// unused (the document search model, a speech model) and judging again, before layers are sent to system memory.
    /// </summary>
    public bool WantsRoom => Fit is FitKind.Partial or FitKind.TooLarge;

    /// <summary>
    /// Uses settings a benchmark proved for this context size, with the projector loaded or not as now; otherwise follows the fit estimate.
    /// A model that does not fit even with system memory is refused, because trying only ends in an
    /// out-of-memory failure. With no estimate (header unreadable) it is loaded and left to the engine.
    /// </summary>
    /// <param name="withProjector">The model is loaded with its projector (picture input).</param>
    public static LoadDecision Decide(string name, int context, FitResult? plan, FitBudget? budget, ModelRecord? record, bool withProjector = false)
    {
        if (record is { TunedGpuLayers: { } tuned, TunedContext: { } tunedContext } && tunedContext == context && record.TunedWithProjector == withProjector
            && !TunedBeforeExperts(record, plan))
            return new LoadDecision(tuned, null, plan?.Kind)
            {
                // Never fewer layers' experts off the card than the card has room for now: the benchmark may have had
                // more of it free, and a card that overflows writes under a token a second.
                ExpertLayersInRam = record.TunedExpertLayers is > 0 and var layers ? Math.Max(layers, plan?.ExpertLayersInRam ?? 0) : 0,
                SplitGpuLayers = record.TunedExpertLayers is > 0 ? plan?.SplitGpuLayers : null,
            };
        return plan?.Kind switch
        {
            FitKind.Partial when plan.ExpertLayersInRam > 0 =>
                new LoadDecision(-1, null, FitKind.Partial) { ExpertLayersInRam = plan.ExpertLayersInRam, SplitGpuLayers = plan.SplitGpuLayers },
            FitKind.Partial => new LoadDecision(plan.GpuLayers, null, FitKind.Partial),
            FitKind.TooLarge => new LoadDecision(0, TooLargeText(name, context, plan, budget), FitKind.TooLarge),
            _ => new LoadDecision(-1, null, plan?.Kind),
        };
    }

    /// <summary>
    /// True for a benchmark's layer split of a model that is now loaded with its experts in system memory instead: a
    /// split found before DOG.ai knew that way (M24 step 3) is slower than what the plan gives, so it is not used, and
    /// the model's row says so until the benchmark is run again.
    /// </summary>
    public static bool TunedBeforeExperts(ModelRecord? record, FitResult? plan) =>
        record is { TunedGpuLayers: >= 0, TunedExpertLayers: null } && plan is { Kind: FitKind.Partial, ExpertLayersInRam: > 0 };

    private static string TooLargeText(string name, int context, FitResult plan, FitBudget? budget)
    {
        // The two memories together would hold it, but not as a model can be shared out: its working memory and whole
        // layers (or whole layers' experts) go on the card, and what is left over is more than system memory has.
        // Without this the sentence below said "needs about 20.4 GB, but only about 20.5 GB … is free" (M24 step 4,
        // seen with RAM locked to leave 16 GB).
        if (budget is not null && budget.VramBytes + budget.RamBytes >= plan.NeededBytes)
            return $"{name} is too large for this PC as things are. With a context of {context:N0} tokens it needs about {Sizes.Gb(plan.NeededBytes)}. " +
                   $"About {Sizes.Gb(budget.VramBytes)} of graphics memory and {Sizes.Gb(budget.RamBytes)} of system memory can be used, " +
                   "but a model is shared out between the two layer by layer, and the part left for system memory does not fit there. " +
                   "Try a smaller context size, a smaller version of the model, or closing other programs.";
        var free = budget is null ? "" : $", but only about {Sizes.Gb(budget.VramBytes + budget.RamBytes)} of graphics and system memory is free";
        return $"{name} is too large for this PC. With a context of {context:N0} tokens it needs about {Sizes.Gb(plan.NeededBytes)}{free}. " +
               "Try a smaller context size, a smaller version of the model, or closing other programs.";
    }
}

/// <summary>Rated memory speed of common graphics cards, used for speed estimates before a benchmark.</summary>
public static class GpuBandwidth
{
    private static readonly (string Name, double GBps)[] Known =
    [
        ("5090", 1792), ("4090", 1008), ("3090 Ti", 1008), ("3090", 936), ("5080", 960), ("4080", 717),
        ("5070 Ti", 896), ("4070 Ti SUPER", 672), ("4070 Ti", 504), ("5070", 672), ("4070", 504), ("3080 Ti", 912),
        ("3080", 760), ("4060 Ti", 288), ("3070", 448), ("5060", 448), ("4060", 272), ("3060", 360),
        ("7900 XTX", 960), ("7900 XT", 800), ("A6000", 768),
    ];

    /// <summary>Falls back to a modest mid-range figure for cards not on the list.</summary>
    public static double For(string? gpuName)
    {
        if (string.IsNullOrWhiteSpace(gpuName)) return 0;
        foreach (var (name, gbps) in Known)
            if (gpuName.Contains(name, StringComparison.OrdinalIgnoreCase)) return gbps;
        return 400;
    }
}
