using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using DogAI.Core;
using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Engine;
using DogAI.Engine.Images;
using Xunit.Abstractions;

namespace DogAI.Tests;

/// <summary>
/// Qwen-Image-2512 with the real picture engine (M33 step 2). Skipped unless DOGAI_SD_SERVER points at sd-server.exe
/// and DOGAI_TEST_QWEN_IMAGE_DIR at a folder holding the kind's three files under their table names. The second test
/// also needs DOGAI_TEST_MODEL (a chat model) and DOGAI_LLAMA_SERVER. Each takes about three minutes and the whole card:
/// run them one at a time, with nothing else on the card.
/// </summary>
public class PictureKindSmokeTests(ITestOutputHelper output)
{
    public const string FolderVariable = "DOGAI_TEST_QWEN_IMAGE_DIR";

    /// <summary>The kind to run (its id, M33 step 3: each optional kind's short run); Qwen-Image-2512 when not set.</summary>
    public const string KindVariable = "DOGAI_TEST_PICTURE_KIND";

    /// <summary>A folder the short run writes its pictures into, to be looked at; nothing is written without it.</summary>
    public const string OutVariable = "DOGAI_TEST_PICTURE_OUT";

    private const string Marker = "quokkalanternmarker";
    private static readonly PictureKind Kind = PictureKinds.ById(Environment.GetEnvironmentVariable(KindVariable)) ?? PictureKinds.QwenImage;

    private static ImageModel? ModelFrom(string? folder) => string.IsNullOrEmpty(folder) ? null : new ImageModel(
        Path.Combine(folder, Kind.File(PictureFileRole.Model).FileName),
        VaePath: Path.Combine(folder, Kind.File(PictureFileRole.Vae).FileName),
        Kind: Kind.Kind,
        TextEncoderPath: Path.Combine(folder, Kind.File(PictureFileRole.TextEncoder).FileName));

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];

    [Fact]
    public async Task Draws_webp_the_same_bytes_again_across_a_restart_and_a_plan_and_logs_no_prompt()
    {
        var exe = Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable);
        if (string.IsNullOrEmpty(exe) || ModelFrom(Environment.GetEnvironmentVariable(FolderVariable)) is not { } model) return;

        var root = Path.Combine(Path.GetTempPath(), "dogai-kindsmoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var logged = new List<string>();
        var printed = new List<string>();
        try
        {
            var paths = new AppPaths(root);
            using var http = new LoopbackHttp();
            using var server = new ImageServer(http, new SdServerLocator(paths), paths);
            server.Logged += line => { lock (logged) logged.Add(line); };
            server.Output += line => { lock (printed) printed.Add(line); };
            var clock = Stopwatch.StartNew();
            await server.LoadAsync(model);
            Assert.True(server.IsRunning, server.Error);

            var request = Kind.Request($"A travel poster of a quiet harbor at night, painted in a flat vintage style. Across the top in large letters is the title \"MOONLIT HARBOR\". A small {Marker} sign.",
                PictureShape.Tall, 1101).ForKeeping();
            var progress = new Collect<ImageProgress>();
            clock.Restart();
            var first = await server.DrawAsync(request with { Preview = true, PreviewEvery = 5 }, progress);
            output.WriteLine($"first (loading the model): {clock.Elapsed.TotalSeconds:0.0} s, {first.Images[0].Length} bytes, {Sha(first.Images[0])}; " +
                $"previews {progress.Items.Count(p => p.Preview is not null)}; stages {string.Join(",", progress.Items.Select(p => p.Stage).Distinct())}");
            Assert.Equal(1101, first.Seed);
            Assert.Equal(Kind.Size(PictureShape.Tall), WebpInfo.Read(first.Images[0]) is { } info ? (info.Width, info.Height) : (0, 0));
            Assert.False(WebpInfo.Read(first.Images[0])!.Value.HasMetadata);

            clock.Restart();
            var other = await server.DrawAsync(Kind.Request("A bakery window with a hand-painted sign that says \"FRESH BREAD\".", PictureShape.Wide, 5).ForKeeping());
            output.WriteLine($"warm, a new prompt: {clock.Elapsed.TotalSeconds:0.0} s");
            Assert.NotEqual(first.Images[0], other.Images[0]);
            clock.Restart();
            var again = await server.DrawAsync(request);
            output.WriteLine($"again, warm, the first prompt: {clock.Elapsed.TotalSeconds:0.0} s, {Sha(again.Images[0])}");
            Assert.Equal(first.Images[0], again.Images[0]);

            // A fresh program, told a plan as DOG.ai tells it beside another program: the same picture.
            await server.StopAsync();
            clock.Restart();
            var planned = await server.DrawPlannedAsync(request, 15.0);
            output.WriteLine($"fresh program, plan 15.0: {clock.Elapsed.TotalSeconds:0.0} s, {Sha(planned.Images[0])}; running plan {server.RunningPlan}");
            Assert.Equal(15.0, server.RunningPlan);
            Assert.Equal(first.Images[0], planned.Images[0]);

            // The smallest plan DOG.ai gives (M33 step 3: each optional kind drawn with it before it was offered).
            await server.StopAsync();
            clock.Restart();
            var least = await server.DrawPlannedAsync(request, 12.0);
            output.WriteLine($"fresh program, plan 12.0: {clock.Elapsed.TotalSeconds:0.0} s, same bytes: {least.Images[0].SequenceEqual(first.Images[0])}");
            Assert.Equal(first.Images[0], least.Images[0]);
            await server.StopAsync();
            await server.DrawPlannedAsync(request, 15.0);

            // A plan as large or larger keeps the program.
            clock.Restart();
            await server.DrawPlannedAsync(request with { Seed = 1102 }, null);
            output.WriteLine($"plan none after 15.0 (kept): {clock.Elapsed.TotalSeconds:0.0} s; running plan {server.RunningPlan}");
            Assert.Equal(15.0, server.RunningPlan);

            lock (logged)
            {
                Assert.DoesNotContain(logged, l => l.Contains(Marker, StringComparison.OrdinalIgnoreCase) || l.Contains("MOONLIT", StringComparison.OrdinalIgnoreCase));
                output.WriteLine($"{logged.Count} lines logged of {printed.Count} printed");
            }
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// The card and RAM lines through DOG.ai's own coordinator, as the card and the PC are when the test runs (another
    /// program holding part of the card, RAM locked away: set up by hand). DOGAI_TEST_QWEN_EXPECT says what should
    /// happen: "drawn" (two pictures) or "refused" (in words, with the engine never asked).
    /// </summary>
    [Fact]
    public async Task As_the_card_and_ram_are_now_it_draws_with_a_plan_or_is_refused_in_words()
    {
        var exe = Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable);
        var expect = Environment.GetEnvironmentVariable("DOGAI_TEST_QWEN_EXPECT");
        if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(expect) || ModelFrom(Environment.GetEnvironmentVariable(FolderVariable)) is not { } model) return;

        var root = Path.Combine(Path.GetTempPath(), "dogai-kindline-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new AppPaths(root);
            using var http = new LoopbackHttp();
            using var engine = new EngineManager(http, new LlamaServerLocator(new AppPaths(Path.GetTempPath())));
            using var server = new ImageServer(http, new SdServerLocator(paths), paths);
            var probe = new HardwareProbe();
            var meter = new CardMeter(probe, engine, server);
            var card = new CardCoordinator(server, engine, meter);
            card.Noted += note => output.WriteLine("  note: " + note);
            var now = await meter.ReadAsync();
            output.WriteLine($"before: card {(now!.FreeBytes / (double)(1L << 30)):0.00} GB free, RAM {(now.FreeRamBytes ?? 0) / (double)(1L << 30):0.00} GB free");
            await card.LoadAsync(model);
            var request = Kind.Request("A wooden sign that says \"HARBOR INN\" above a door.", PictureShape.Square, 21).ForKeeping();
            var clock = Stopwatch.StartNew();
            if (expect == "refused")
            {
                var refused = await Assert.ThrowsAsync<ImageEngineException>(() => card.DrawAsync(request));
                output.WriteLine($"refused in {clock.Elapsed.TotalSeconds:0.0} s: {refused.Message}");
                Assert.Null(server.RunningPlan);
                return;
            }
            var first = await card.DrawAsync(request);
            output.WriteLine($"first: {clock.Elapsed.TotalSeconds:0.0} s, plan {server.RunningPlan?.ToString() ?? "-3"}, {Sha(first.Images[0])}");
            // A new prompt: the text encoder reads again (the same prompt is a cache hit in the engine).
            clock.Restart();
            await card.DrawAsync(Kind.Request("A comic panel of a fox in a red scarf saying \"Mind the ice!\" in a speech bubble.", PictureShape.Tall, 22).ForKeeping());
            output.WriteLine($"second (a new prompt): {clock.Elapsed.TotalSeconds:0.0} s, plan {server.RunningPlan?.ToString() ?? "-3"}");
            clock.Restart();
            var third = await card.DrawAsync(request);
            output.WriteLine($"third (the first prompt again): {clock.Elapsed.TotalSeconds:0.0} s, same bytes as the first: {third.Images[0].SequenceEqual(first.Images[0])}");
            Assert.Equal(first.Images[0], third.Images[0]);
            await server.StopAsync();
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task A_real_chat_model_is_set_aside_for_every_picture_and_comes_back()
    {
        var chatModel = Environment.GetEnvironmentVariable("DOGAI_TEST_MODEL");
        var exe = Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable);
        if (string.IsNullOrEmpty(chatModel) || string.IsNullOrEmpty(exe) || ModelFrom(Environment.GetEnvironmentVariable(FolderVariable)) is not { } model) return;

        var root = Path.Combine(Path.GetTempPath(), "dogai-kindcard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new AppPaths(root);
            using var http = new LoopbackHttp();
            using var engine = new EngineManager(http, new LlamaServerLocator(new AppPaths(Path.GetTempPath())));
            using var server = new ImageServer(http, new SdServerLocator(paths), paths);
            var probe = new HardwareProbe();
            var meter = new CardMeter(probe, engine, server);
            var card = new CardCoordinator(server, engine, meter);
            card.Noted += note => output.WriteLine("  note: " + note);
            var launcher = new ModelLauncher(engine, probe, new CardSharingSmokeTests.NoRecords());
            var clock = Stopwatch.StartNew();

            async Task<string> AskAsync()
            {
                var reply = new StringBuilder();
                await foreach (var delta in engine.StreamChatAsync([new("user", "Reply with one short sentence about dogs.")], SamplerPresets.Get("precise") with { MaxTokens = 40, Thinking = false }))
                    reply.Append(delta.Content);
                return reply.ToString().Trim();
            }

            await launcher.LoadAsync(chatModel, 8192);
            Assert.True(engine.IsLoaded, engine.Error);
            Assert.False(string.IsNullOrWhiteSpace(await AskAsync()));
            var loaded = await meter.ReadAsync();
            output.WriteLine($"chat model loaded: {(loaded!.ChatBytes / (double)(1L << 30)):0.0} GB on the card");

            await card.LoadAsync(model);
            var request = Kind.Request("A shop sign that says \"OPEN LATE\" above a bakery door at dusk.", PictureShape.Wide, 7).ForKeeping();
            clock.Restart();
            var first = await card.DrawAsync(request);
            output.WriteLine($"first picture after the chat model was set aside: {clock.Elapsed.TotalSeconds:0.0} s ({card.LastDecision!.Choice})");
            Assert.Equal(CardChoice.SetChatAside, card.LastDecision!.Choice);
            Assert.True(engine.IsResting);
            clock.Restart();
            await card.DrawAsync(Kind.Request("A chalkboard menu that says \"SOUP OF THE DAY\" outside a cafe.", PictureShape.Tall, 8).ForKeeping());
            output.WriteLine($"second picture (a new prompt): {clock.Elapsed.TotalSeconds:0.0} s");

            clock.Restart();
            Assert.False(string.IsNullOrWhiteSpace(await AskAsync()));
            output.WriteLine($"the chat model came back and answered in {clock.Elapsed.TotalSeconds:0.0} s; picture engine running: {server.IsRunning}");
            Assert.False(server.IsRunning);

            clock.Restart();
            var third = await card.DrawAsync(request);
            output.WriteLine($"a picture again, the chat model set aside again: {clock.Elapsed.TotalSeconds:0.0} s; same bytes as the first: {third.Images[0].SequenceEqual(first.Images[0])}");
            Assert.Equal(first.Images[0], third.Images[0]);
            await server.StopAsync();
            await engine.UnloadAsync();
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// A short run of a kind (M33 step 3, before an optional kind is offered): M33's title and speech-bubble ideas, four
    /// seeds each, through DOG.ai's own coordinator with the real meter, each picture timed and written to
    /// DOGAI_TEST_PICTURE_OUT to be looked at. Not a count: the pictures are looked at, not read letter by letter.
    /// </summary>
    [Fact]
    public async Task A_short_run_draws_the_trials_title_and_bubble_ideas()
    {
        var exe = Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable);
        var outDir = Environment.GetEnvironmentVariable(OutVariable);
        if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(outDir) || ModelFrom(Environment.GetEnvironmentVariable(FolderVariable)) is not { } model) return;
        Directory.CreateDirectory(outDir);
        var root = Path.Combine(Path.GetTempPath(), "dogai-kindshort-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new AppPaths(root);
            using var http = new LoopbackHttp();
            using var engine = new EngineManager(http, new LlamaServerLocator(new AppPaths(Path.GetTempPath())));
            using var server = new ImageServer(http, new SdServerLocator(paths), paths);
            var probe = new HardwareProbe();
            var meter = new CardMeter(probe, engine, server);
            var card = new CardCoordinator(server, engine, meter);
            card.Noted += note => output.WriteLine("  note: " + note);
            await card.LoadAsync(model);
            (string Id, PictureShape Shape, string Prompt)[] ideas =
            [
                ("title", PictureShape.Tall, "A travel poster of a quiet fishing harbor at night under a full moon, small boats and lantern light on calm water, painted in a flat vintage poster style. Across the top in large bold letters is the title \"MOONLIT HARBOR\"."),
                ("bubble", PictureShape.Wide, "A colorful comic book panel of two travelers lost in a misty forest at a fork in the path, one of them pointing back with an annoyed face. A white speech bubble from the pointing traveler says \"We should have taken the left road!\"."),
            ];
            var clock = Stopwatch.StartNew();
            long peak = 0;
            foreach (var (id, shape, prompt) in ideas)
            {
                for (var seed = 1001; seed <= 1004; seed++)
                {
                    clock.Restart();
                    var result = await card.DrawAsync(Kind.Request(prompt, shape, seed).ForKeeping());
                    var reading = await meter.ReadAsync();
                    peak = Math.Max(peak, reading?.PictureBytes ?? 0);
                    output.WriteLine($"{Kind.Id} {id}-{seed}: {clock.Elapsed.TotalSeconds:0.0} s, picture engine {(reading?.PictureBytes ?? 0) / (double)(1L << 30):0.0} GB on the card, RAM free {(reading?.FreeRamBytes ?? 0) / (double)(1L << 30):0.0} GB");
                    await File.WriteAllBytesAsync(Path.Combine(outDir, $"{Kind.Id}-{id}-{seed}.webp"), result.Images[0]);
                }
            }
            output.WriteLine($"{Kind.Id}: the picture engine held at most {peak / (double)(1L << 30):0.0} GB of the card after a picture");
            await server.StopAsync();
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }
}
