namespace DogAI.Core.Models;

/// <summary>
/// Wording for a mixture-of-experts model that is loaded with every layer on the graphics card and the expert weights
/// of some layers in system memory (M24 step 3; <see cref="FitResult.ExpertLayersInRam"/>). Such a model reads only a
/// few of its experts for each token, so it writes far faster this way than with whole layers in system memory.
/// </summary>
public static class ExpertPlacement
{
    /// <summary>The fit badge's explanation for such a plan (the badge itself still says "Partly on GPU").</summary>
    public static string FitDetail(FitResult fit) =>
        $"Needs about {Sizes.Gb(fit.NeededBytes)}. Every layer goes on the graphics card, and the experts of {Of(fit.ExpertLayersInRam, fit.Layers)} stay in system memory. " +
        "The model reads only a few of its experts for each word, so this is slower than whole on the card and much faster than a model split by layers.";

    private static string Of(int inRam, int layers) => inRam >= layers ? $"all {layers} layers" : $"{inRam} of its {layers} layers";

    private static string Layers(int count) => count == 1 ? "1 layer" : $"{count} layers";

    /// <summary>Goes after "Measured N tok/s writing, M tok/s reading" on a model's row; empty for any other benchmark.</summary>
    public static string Measured(int? experts) => experts is > 0 and var count ? $", the experts of {Layers(count)} in system memory" : "";

    /// <summary>The end of the benchmark's result line.</summary>
    public static string Benchmarked(int experts) => $", with the experts of {Layers(experts)} in system memory.";

    /// <summary>The benchmark's status when a load failed and it tries again with more experts off the card.</summary>
    public static string Retrying(int experts) => $"Retrying with the experts of {Layers(experts)} in system memory…";

    /// <summary>
    /// Under the figures of a benchmark that split the model by layers before DOG.ai knew this way
    /// (<see cref="LoadDecision.TunedBeforeExperts"/>).
    /// </summary>
    public const string BenchmarkStale =
        "DOG.ai isn’t using this model’s layer setting, because it’s from before DOG.ai kept only a model’s experts in system memory, which is faster. Run the benchmark again to measure it this way.";
}
