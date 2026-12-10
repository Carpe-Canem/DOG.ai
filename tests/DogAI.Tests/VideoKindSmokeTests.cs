using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Video;
using DogAI.Engine;
using DogAI.Engine.Images;
using DogAI.Engine.Video;
using Xunit.Abstractions;

namespace DogAI.Tests;

/// <summary>
/// Real clips with the second video model, Wan 2.2 I2V 14B (M37). Skipped unless DOGAI_SD_SERVER points at
/// sd-server.exe and DOGAI_TEST_VIDEO_DIR at a video models folder that holds the model's four files (the two
/// experts and the text encoder as DOG.ai names them, and taew2_1). Each clip takes about a minute and a half and
/// the whole card; run the class alone. Its LoRAs are made up, with weights of zero, written into a folder of the
/// test's own inside <c>loras</c> and removed again.
/// </summary>
public class VideoKindSmokeTests(ITestOutputHelper output)
{
    private static (string Exe, string Root)? Setup(VideoModelKind kind)
    {
        var exe = Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable);
        var folder = Environment.GetEnvironmentVariable(VideoSmokeTests.FolderVariable);
        if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(folder)) return null;
        return VideoFolders.ModelFor(folder, kind).Problem() is null ? (exe, folder) : null;
    }

    [Fact]
    public async Task The_kinds_clip_is_made_and_a_zero_weight_lora_pair_is_applied_changes_nothing_and_leaves_no_path_in_the_log()
    {
        if (Setup(VideoModelKind.Wan22I2vA14B) is not { } setup) return;
        var kind = VideoKinds.I2vA14B;
        var model = VideoFolders.ModelFor(setup.Root, kind.Kind);
        var mine = "dogai-smoke-" + Guid.NewGuid().ToString("N")[..8];
        var folder = Path.Combine(VideoFolders.LoraFolder(setup.Root), mine);
        var data = Path.Combine(Path.GetTempPath(), "dogai-kindsmoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        var (lines, logged) = (new List<string>(), new List<string>());
        try
        {
            MadeUpVideoLora.Write(Path.Combine(folder, "Zqxlantern_high_noise.safetensors"), MadeUpVideoLora.Shape.Wan14B);
            MadeUpVideoLora.Write(Path.Combine(folder, "Zqxlantern_low_noise.safetensors"), MadeUpVideoLora.Shape.Wan14B);
            var files = VideoLoraLibrary.Look(setup.Root).Where(f => f.Path.StartsWith(mine + "/")).ToList();
            var pair = Assert.Single(VideoLoraPairs.Match(files));
            Assert.True(pair.IsPair);

            var paths = new AppPaths(data);
            using var http = new LoopbackHttp();
            using var server = new VideoServer(http, new SdServerLocator(paths), paths);
            server.Output += line => { lock (lines) lines.Add(line); };
            server.Logged += line => { lock (logged) logged.Add(line); };

            // The smallest of the kind's sizes, from a real picture.
            var plain = kind.Request("The yellow shape drifts slowly to the right.", PictureShape.Square, 4321, TestJpegs.Real(TestJpegs.Yellow));
            Assert.Empty(plain.Problems());
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var first = await server.MakeAsync(model, plain);
            output.WriteLine($"no LoRA: {clock.Elapsed.TotalSeconds:0.0} s, {first.Webm.Length:N0} bytes");
            Assert.Equal((768, 768, 81, 16), (first.Width, first.Height, first.Frames, first.Fps));
            Assert.Null(VideoClips.Problem(first.Webm, 768, 768, 81));

            clock.Restart();
            var withPair = await server.MakeAsync(model, plain with { Loras = pair.ToRequest(1, kind.Kind) });
            output.WriteLine($"zero-weight pair: {clock.Elapsed.TotalSeconds:0.0} s");
            // A LoRA of zeros changes no frame: what DOG.ai sends for a LoRA adds nothing else to the clip.
            Assert.Equal(0, VideoSmokeTests.Differing(first.Webm, withPair.Webm));

            // The engine applied both files whole, one to each expert, and says so with their full paths…
            string[] said;
            lock (lines) said = [.. lines.Where(l => l.Contains(PictureLogFilter.LoraPathMark))];
            Assert.Equal(2, said.Length);
            Assert.All(said, l => Assert.Contains("(800 / 800) LoRA tensors have been applied", l));
            Assert.Contains(said, l => l.Contains("Zqxlantern_high_noise"));
            Assert.Contains(said, l => l.Contains("Zqxlantern_low_noise"));
            // …and none of that reaches the log: only the counts do.
            string[] kept;
            lock (logged) kept = [.. logged];
            Assert.Equal(2, kept.Count(l => l == "a LoRA was applied (800 of 800 tensors)"));
            Assert.DoesNotContain(kept, l => l.Contains("Zqxlantern", StringComparison.OrdinalIgnoreCase) || l.Contains(mine, StringComparison.OrdinalIgnoreCase)
                || l.Contains(PictureLogFilter.LoraPathMark, StringComparison.OrdinalIgnoreCase));
            foreach (var line in kept.Where(l => l.Contains("lora", StringComparison.OrdinalIgnoreCase)).Distinct()) output.WriteLine("logged: " + line);
            Assert.False(server.IsRunning);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
            try { Directory.Delete(data, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task The_5B_takes_a_lora_of_its_own_shape()
    {
        if (Setup(VideoModelKind.Wan22Ti2v5B) is not { } setup) return;
        var model = VideoFolders.ModelFor(setup.Root, VideoFiles.Wan22);
        var mine = "dogai-smoke-" + Guid.NewGuid().ToString("N")[..8];
        var folder = Path.Combine(VideoFolders.LoraFolder(setup.Root), mine);
        var data = Path.Combine(Path.GetTempPath(), "dogai-kindsmoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        var lines = new List<string>();
        try
        {
            MadeUpVideoLora.Write(Path.Combine(folder, "Zqxfern.safetensors"), MadeUpVideoLora.Shape.Wan5B);
            var paths = new AppPaths(data);
            using var http = new LoopbackHttp();
            using var server = new VideoServer(http, new SdServerLocator(paths), paths);
            server.Output += line => { lock (lines) lines.Add(line); };
            // A short clip: a quarter of the length and under half the steps of a real one.
            var plain = new VideoRequest("A fox walks through the snow.", 832, 480, Seed: 4321, Frames: 33, Steps: 8);
            var first = await server.MakeAsync(model, plain);
            var with = await server.MakeAsync(model, plain with { Loras = [new VideoLora(mine + "/Zqxfern.safetensors")] });
            string[] said;
            lock (lines) said = [.. lines.Where(l => l.Contains(PictureLogFilter.LoraPathMark))];
            foreach (var line in said) output.WriteLine(VideoServer.AppliedLoras(line));
            Assert.NotEmpty(said);
            Assert.Equal(0, VideoSmokeTests.Differing(first.Webm, with.Webm));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
            try { Directory.Delete(data, recursive: true); } catch (IOException) { }
        }
    }
}
