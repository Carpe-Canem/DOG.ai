using System.Text.Json;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Engine;
using Xunit.Abstractions;

namespace DogAI.Tests;

/// <summary>
/// <b>Write the lines</b> with a real model on the real engine (M34 step 2). Skipped unless DOGAI_TEST_MODEL points at a
/// chat model. M34's six cases (four to shorten, two to write new) through the Core writer, DOGAI_TEST_LETTERING_RUNS
/// times each (3 by default; the trial ran 20). Every bubble must fit its word limit (by the model, a retry or the cut)
/// and name someone in the picture; how often the first answer fitted, retries and cuts are printed
/// (--logger "console;verbosity=detailed"), and with DOGAI_TEST_LETTERING_OUT set every answer is written there as JSON
/// lines for a reading. An engine that drops the connection is loaded again by the writer's own guard.
/// </summary>
public class LetteringWriterSmokeTests(ITestOutputHelper output)
{
    [Fact]
    public async Task A_real_model_fills_the_bubbles_within_their_limits()
    {
        var model = Environment.GetEnvironmentVariable("DOGAI_TEST_MODEL");
        if (string.IsNullOrEmpty(model)) return;
        var runs = int.TryParse(Environment.GetEnvironmentVariable("DOGAI_TEST_LETTERING_RUNS"), out var n) ? n : 3;
        var outFile = Environment.GetEnvironmentVariable("DOGAI_TEST_LETTERING_OUT");

        using var http = new LoopbackHttp();
        using var engine = new EngineManager(http, new LlamaServerLocator(new AppPaths(Path.GetTempPath())));
        var options = new EngineOptions(ContextLength: 8192);
        await engine.LoadAsync(model, options);
        Assert.True(engine.IsReady, engine.Error);
        var reloads = 0;
        var writer = new LetteringWriter(engine, async ct =>
        {
            reloads++;
            await engine.UnloadAsync();
            await engine.LoadAsync(model, options);
        });
        using var results = outFile is null ? null : new StreamWriter(outFile, append: false);
        int answers = 0, retried = 0, cut = 0;
        foreach (var c in LetteringTests.Cases)
        {
            var people = LetteringTests.People(c.Cast);
            for (var run = 1; run <= runs; run++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var lines = await writer.WriteAsync(c.Passage, people, c.Bubbles, c.Limit);
                answers++;
                if (lines.Retries > 0) retried++;
                if (lines.Bubbles.Any(b => b.Cut)) cut++;
                Assert.Equal(c.Id.StartsWith('C'), lines.Shortened);
                Assert.Equal(c.Bubbles, lines.Bubbles.Count);
                foreach (var b in lines.Bubbles)
                {
                    Assert.InRange(LetteringWriter.Words(b.Words), 1, c.Limit);
                    Assert.Contains(b.Speaker, c.Cast);
                    Assert.Equal(Lettering.CleanWords(b.Words), b.Words);
                }
                var said = string.Join(" | ", lines.Bubbles.Select(b => $"{b.Speaker}: {b.Words}{(b.Cut ? " [cut]" : "")}"));
                output.WriteLine($"{c.Id} #{run} ({clock.Elapsed.TotalSeconds:0.0} s, {lines.Retries} retries): {said}");
                results?.WriteLine(JsonSerializer.Serialize(new { @case = c.Id, run, lines.Retries, bubbles = lines.Bubbles }));
            }
        }
        output.WriteLine($"{answers} answers: {retried} needed a retry, {cut} a cut; the engine was loaded again {reloads} times.");
        await engine.UnloadAsync();
    }
}
