using System.Diagnostics;
using System.Security.Cryptography;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Engine;
using DogAI.Engine.Images;
using Xunit.Abstractions;

namespace DogAI.Tests;

/// <summary>
/// An Anima checkpoint with the real picture engine (M35 step 2). Skipped unless DOGAI_SD_SERVER points at sd-server.exe
/// and DOGAI_TEST_ANIMA_DIR at an image models folder laid out as DOG.ai lays it out: an Anima checkpoint in
/// <c>checkpoints</c> (the first one found is used) and the two shared files in <c>anima</c>. DOGAI_TEST_ANIMA_LORA
/// (optional) is an Anima LoRA and DOGAI_TEST_ANIMA_OTHER_LORA (optional) an SDXL one, each by its path inside
/// <c>loras</c>. About a minute; run it alone, with nothing else drawing.
/// </summary>
public class AnimaSmokeTests(ITestOutputHelper output)
{
    public const string FolderVariable = "DOGAI_TEST_ANIMA_DIR";
    public const string LoraVariable = "DOGAI_TEST_ANIMA_LORA";
    public const string OtherLoraVariable = "DOGAI_TEST_ANIMA_OTHER_LORA";
    private const string Marker = "quokkalanternmarker";

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];

    [Fact]
    public async Task Draws_the_same_bytes_again_with_a_lora_a_hires_fix_and_a_cancel_and_logs_no_prompt()
    {
        var exe = Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable);
        var image = Environment.GetEnvironmentVariable(FolderVariable);
        if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(image)) return;
        var checkpoints = Path.Combine(image, ImageFolders.Checkpoints);
        var checkpoint = Directory.EnumerateFiles(checkpoints, "*.safetensors", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(f => LoraKinds.IsAnima(ImageLibrary.Recognise(new FileInfo(f))));
        Assert.True(checkpoint is not null, "No Anima checkpoint in the folder's checkpoints.");
        var verdict = ImageLibrary.Recognise(new FileInfo(checkpoint!));
        var card = CheckpointSettings.ForAnima(verdict.Anima ?? AnimaVariant.Base);
        var look = AnimaLibrary.Look(image);
        Assert.True(look.Ready, AnimaFiles.Missing(look));
        var model = ImageFolders.ModelFor(image, Path.GetRelativePath(checkpoints, checkpoint!), verdict, card);
        Assert.Equal(PictureModelKind.Anima, model.Kind);

        var root = Path.Combine(Path.GetTempPath(), "dogai-animasmoke-" + Guid.NewGuid().ToString("N"));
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
            await server.LoadAsync(model);
            Assert.True(server.IsRunning, server.Error);

            ImageRequest Request(IReadOnlyList<(string, LoraSettings)>? loras = null, long seed = 3101) =>
                ImagePrompt.Compose(card, $"1girl, solo, elf, pointy ears, long hair, silver hair, green eyes, cloak, forest, {Marker}", loras, seed: seed, rating: PictureRating.General)
                    .At(PictureQuality.Standard, PictureShape.Tall, PictureSize.Small).ForKeeping();
            var request = Request();
            output.WriteLine($"variant {verdict.Anima}, {request.Steps} steps, guidance {request.Guidance}, {request.Width} × {request.Height}");

            var clock = Stopwatch.StartNew();
            var progress = new Collect<ImageProgress>();
            var first = await server.DrawAsync(request with { Preview = true, PreviewEvery = 3 }, progress);
            output.WriteLine($"first (loading the three files): {clock.Elapsed.TotalSeconds:0.0} s, {first.Images[0].Length} bytes, {Sha(first.Images[0])}; " +
                $"previews {progress.Items.Count(p => p.Preview is not null)}; stages {string.Join(",", progress.Items.Select(p => p.Stage).Distinct())}");
            Assert.Equal(3101, first.Seed);
            var info = WebpInfo.Read(first.Images[0])!.Value;
            Assert.Equal((640, 960), (info.Width, info.Height));
            Assert.False(info.HasMetadata);

            clock.Restart();
            var again = await server.DrawAsync(request);
            output.WriteLine($"again, warm: {clock.Elapsed.TotalSeconds:0.0} s, {Sha(again.Images[0])}");
            Assert.Equal(first.Images[0], again.Images[0]);
            Assert.NotEqual(first.Images[0], (await server.DrawAsync(Request(seed: 3102))).Images[0]);

            // A LoRA of its own kind: at strength 0 the picture without it, at 0.8 another picture, and afterwards the first again.
            if (Environment.GetEnvironmentVariable(LoraVariable) is { Length: > 0 } lora)
            {
                var off = await server.DrawAsync(Request([(lora, new LoraSettings("", 0))]));
                Assert.Equal(first.Images[0], off.Images[0]);
                var on = await server.DrawAsync(Request([(lora, new LoraSettings("", 0.8))]));
                Assert.NotEqual(first.Images[0], on.Images[0]);
                Assert.Equal(on.Images[0], (await server.DrawAsync(Request([(lora, new LoraSettings("", 0.8))]))).Images[0]);
                Assert.Equal(first.Images[0], (await server.DrawAsync(request)).Images[0]);
                output.WriteLine($"an Anima LoRA: strength 0 the same bytes, 0.8 {Sha(on.Images[0])}, then the first again");
            }

            // A LoRA of the other kind is refused in words before the engine is asked, without its path.
            if (Environment.GetEnvironmentVariable(OtherLoraVariable) is { Length: > 0 } other)
            {
                int before;
                lock (printed) before = printed.Count;
                var refused = await Assert.ThrowsAsync<ImageEngineException>(() => server.DrawAsync(Request([(other, new LoraSettings("", 0.8))])));
                output.WriteLine("an SDXL LoRA: " + refused.Message);
                Assert.Contains("wasn’t made for Anima checkpoints", refused.Message);
                Assert.DoesNotContain(image, refused.Message);
                lock (printed) Assert.Equal(before, printed.Count);
                Assert.True(server.IsRunning);
            }

            // Fine: SDXL's hires fix, on the same seed.
            clock.Restart();
            var fine = await server.DrawAsync(Request().At(PictureQuality.Fine, PictureShape.Tall, PictureSize.Small).ForKeeping());
            var fineInfo = WebpInfo.Read(fine.Images[0])!.Value;
            output.WriteLine($"made larger ×1.5: {clock.Elapsed.TotalSeconds:0.0} s, {fineInfo.Width} × {fineInfo.Height}");
            Assert.Equal((960, 1440), (fineInfo.Width, fineInfo.Height));

            // A cancel part way ends the picture, and the next one is drawn as if nothing had been.
            using (var stop = new CancellationTokenSource())
            {
                var cancelled = new Collect<ImageProgress>();
                var drawing = server.DrawAsync(Request(seed: 3103) with { Steps = 60 }, cancelled, stop.Token);
                var waited = Stopwatch.StartNew();
                while (!drawing.IsCompleted && waited.Elapsed < TimeSpan.FromSeconds(30) && !cancelled.Items.Any(p => p.Step >= 2)) await Task.Delay(100);
                clock.Restart();
                stop.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => drawing);
                output.WriteLine($"cancel: {clock.Elapsed.TotalSeconds:0.0} s");
            }
            Assert.Equal(first.Images[0], (await server.DrawAsync(request)).Images[0]);

            // A fresh program: the same picture.
            await server.StopAsync();
            Assert.Equal(first.Images[0], (await server.DrawAsync(request)).Images[0]);

            lock (logged)
            {
                Assert.DoesNotContain(logged, l => l.Contains(Marker, StringComparison.OrdinalIgnoreCase) || l.Contains("silver hair", StringComparison.OrdinalIgnoreCase));
                Assert.DoesNotContain(logged, l => l.Contains("no matching model weights", StringComparison.OrdinalIgnoreCase));
                output.WriteLine($"{logged.Count} lines logged of {printed.Count} printed");
            }
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }
}
