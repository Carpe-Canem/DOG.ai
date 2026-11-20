using DogAI.Core.Models;

namespace DogAI.Engine;

/// <param name="ExpertLayersInRam">For a mixture-of-experts model measured with every layer on the card: the layers whose experts were in system memory (M24 step 3); else 0.</param>
public sealed record BenchmarkResult(double TokensPerSecond, double ReadPerSecond, int GpuLayers, int Context, int Attempts, int ExpertLayersInRam = 0);

/// <summary>
/// Measures a model on this PC and remembers settings that work. It loads the model with the number of
/// graphics-card layers the fit estimate suggests; if loading fails (usually out of graphics memory) it
/// retries with fewer layers. The speed and the layer count that worked are saved for later loads. A mixture-of-experts
/// model that is loaded with its experts in system memory (M24 step 3) is measured that way, and a failed load is tried
/// again with the experts of more layers there.
/// </summary>
public sealed class ModelBenchmark(EngineManager engine, ModelLauncher launcher, IModelRecordStore records, HardwareProbe? probe = null)
{
    private const int MaxAttempts = 4;

    public bool IsRunning { get; private set; }

    /// <param name="status">Plain-words progress for the screen.</param>
    public async Task<BenchmarkResult> RunAsync(ModelFile file, int context, Action<string> status, CancellationToken ct = default)
    {
        if (IsRunning) throw new EngineException("A benchmark is already running.");
        IsRunning = true;
        try
        {
            // The whole measurement has the graphics card to itself: no picture starts, and the idle picture model is let go.
            using var turn = await engine.TakeCardTurnAsync(waking: false, ct).ConfigureAwait(false);
            // The document search model and a speech model too, when idle: what they hold would count against the model.
            await launcher.MakeWayAsync("a chat model is being measured").ConfigureAwait(false);
            status("Working out how much fits on the graphics card…");
            var plan = await launcher.PlanAsync(file, context, ct).ConfigureAwait(false);
            if (plan is { Kind: FitKind.TooLarge })
                throw new ModelRefusedException(LoadDecision.Decide(file.Name, context, plan, await launcher.BudgetAsync(ct).ConfigureAwait(false), null).Refusal!);
            var projector = await ModelLauncher.ProjectorAsync(file.Path, null, ct).ConfigureAwait(false);
            var layerCount = plan?.Layers ?? 0;
            var experts = plan is { Kind: FitKind.Partial } ? plan.ExpertLayersInRam : 0;
            var layers = plan is { Kind: FitKind.Partial } && experts == 0 ? plan.GpuLayers : -1;

            for (var attempt = 1; ; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                status(attempt == 1 ? "Loading the model…" : experts > 0 ? ExpertPlacement.Retrying(experts) : $"Retrying with {layers} layers on the graphics card…");
                // With its projector when it has one, as it is loaded for use: the plan above counted it.
                await engine.LoadAsync(file.Path, new EngineOptions(context, layers, projector?.Path, experts, experts > 0 ? plan?.SplitGpuLayers : null)).ConfigureAwait(false);
                if (engine.IsReady) break;
                // Stopped, not failed: the owner cancelled the load (the model button on a chat page) while the benchmark
                // waited for it. Nothing is wrong with the layer count, so it is not tried again with fewer layers
                // (that loaded the model once more after an unload, and saved a slower setting; found in M17 step 6).
                if (engine.State != EngineState.Failed)
                    throw new EngineException("The model's load was stopped before it finished, so nothing was measured.");
                if (attempt >= MaxAttempts || layerCount <= 0 || (experts > 0 ? experts >= layerCount : layers == 0))
                    throw new EngineException(engine.Error ?? "The model could not be loaded.");
                // Step down by about a sixth of the model each time: more layers' experts off the card, or fewer layers on it.
                if (experts > 0)
                {
                    experts = Math.Min(layerCount, experts + Math.Max(1, layerCount / 6));
                    continue;
                }
                var from = layers < 0 ? layerCount : layers;
                layers = Math.Max(0, from - Math.Max(1, layerCount / 6));
            }
            // What was really loaded: an engine too old for the expert switch loaded the model split by layers instead.
            layers = engine.GpuLayers;
            experts = engine.ExpertLayersInRam;

            status("Measuring speed…");
            // A short warm-up first, so one-off start-up costs do not count against the model.
            await engine.BenchmarkAsync(16, ct).ConfigureAwait(false);
            var timings = await engine.BenchmarkAsync(160, ct).ConfigureAwait(false);

            var record = await records.FindAsync(file.Path, ct).ConfigureAwait(false) ?? new ModelRecord { Path = file.Path, Quant = file.Quant };
            record.BenchTokensPerSecond = timings.GenerateTokensPerSecond;
            record.BenchReadPerSecond = timings.ReadTokensPerSecond;
            record.TunedGpuLayers = layers;
            record.TunedExpertLayers = experts;
            record.TunedContext = engine.ContextLength > 0 ? context : null;
            // What was really loaded: an engine that stopped with the projector loaded the model without it.
            record.TunedWithProjector = engine.Projector is not null;
            record.BenchAt = DateTime.UtcNow;
            // Whole on the card: what it really holds there is remembered too (the "Fits beside pictures" mark).
            if (layers < 0 && experts == 0 && probe is not null && engine.ProcessId is int pid && await probe.VramOfProcessAsync(pid, ct).ConfigureAwait(false) is > 0 and var held)
            {
                record.MeasuredVramBytes = held;
                record.MeasuredVramContext = context;
                record.MeasuredVramProjector = engine.Projector is not null;
            }
            await records.SaveAsync(record, ct).ConfigureAwait(false);

            return new BenchmarkResult(timings.GenerateTokensPerSecond, timings.ReadTokensPerSecond, layers, engine.ContextLength, 0, experts);
        }
        finally
        {
            IsRunning = false;
        }
    }
}
