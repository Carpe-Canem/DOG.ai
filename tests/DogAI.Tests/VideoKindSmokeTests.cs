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

    /// <summary>A video models folder with an LTX-2.3 checkpoint in <c>checkpoints</c> (by any name) and Gemma 3 12B in <c>text_encoders</c>.</summary>
    public const string LtxFolderVariable = "DOGAI_TEST_LTX_DIR";

    /// <summary>Optional: an LTX LoRA's path inside that folder's <c>loras</c>. The test writes a copy of it with weights of zero.</summary>
    public const string LtxLoraVariable = "DOGAI_TEST_LTX_LORA";

    /// <summary>
    /// A clip with its sound from the real engine (M40), by DOG.ai's own script: the same picture as without, another
    /// clip that goes on from its last second, the two joined and written as one file with sound. With
    /// <see cref="LtxLoraVariable"/> set, also through a LoRA whose name has letters of other alphabets (its path is in
    /// the script's text). About five minutes; needs a checkpoint with its sound parts.
    /// </summary>
    [Fact]
    public async Task Ltx_makes_a_clip_with_its_sound_and_another_goes_on_from_its_last_second()
    {
        var exe = Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable);
        var root = Environment.GetEnvironmentVariable(LtxFolderVariable);
        if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(root)) return;
        var checkpoint = LtxCheckpointLibrary.Look(root).First(f => f.Verdict is { Usable: true, HasSound: true });
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(root, checkpoint.Path));
        var model = VideoFolders.ModelFor(root, VideoModelKind.Ltx23, checkpoint.Path);
        Assert.Null(model.Problem());
        var mine = "dogai-smoke-" + Guid.NewGuid().ToString("N")[..8];
        var folder = Path.Combine(VideoFolders.LoraFolder(root), mine);
        var data = Path.Combine(Path.GetTempPath(), "dogai-ltxsound-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        var logged = new List<string>();
        try
        {
            var paths = new AppPaths(data);
            using var http = new LoopbackHttp();
            using var server = new VideoServer(http, new SdServerLocator(paths), paths);
            server.Logged += line => { lock (logged) logged.Add(line); };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await ((IVideoEngine)server).PrepareAsync(model, Asked(), null, default);
            output.WriteLine($"the sound file: {clock.Elapsed.TotalSeconds:0.0} s");
            Assert.Null(LtxCheckpoints.SoundProblem(model));

            // Quotation marks and braces in the sentence: an input of the script, never part of it.
            VideoRequest Asked() => VideoKinds.Ltx23.Request("Waves roll onto a beach and hiss over the \"zqxpebbles\" {1}.", PictureShape.Square, 4321, null) with { Frames = 49, Sound = true };
            async Task<VideoResult> Make(string what, VideoRequest request)
            {
                clock.Restart();
                var made = await server.MakeAsync(model, request);
                output.WriteLine($"{what}: {clock.Elapsed.TotalSeconds:0.0} s, {made.Webm.Length:N0} bytes of picture, {made.Sound?.Wav.Length ?? 0:N0} of sound");
                return made;
            }
            var silent = await Make("without sound", Asked() with { Sound = false });
            var first = await Make("with sound", Asked());
            Assert.Equal(0, VideoSmokeTests.Differing(silent.Webm, first.Webm));
            Assert.Null(silent.Sound);
            Assert.Null(first.Sound!.Problem(49, 24));
            Assert.Contains(first.Sound.Pcm(), s => Math.Abs((int)s) > 300);

            var lead = VideoLead.After(first.Webm, first.SoundEnd, out var problem);
            Assert.Null(problem);
            var second = await Make("going on", Asked() with { Seed = 4322, Lead = lead });
            Assert.Equal((49, ClipSound.LeadSamples), (second.Frames, second.Sound!.LeadIn));
            var joined = WebmJoin.Join(first.Webm, second.Webm, out problem);
            Assert.Null(problem);
            Assert.Null(VideoClips.Problem(joined, 768, 768, 49, 2));
            var sound = ClipSound.Join(first.Sound, second.Sound, ClipSound.LastFrameAt(49, 24));
            Assert.Null(sound.Problem(97, 24));
            var file = WebmSound.Write(joined, sound, out problem);
            Assert.Null(problem);
            output.WriteLine($"joined, with its sound: {file!.Length:N0} bytes");

            if (Environment.GetEnvironmentVariable(LtxLoraVariable) is { Length: > 0 } real)
            {
                Directory.CreateDirectory(folder);
                var quiet = Path.Combine(folder, "Zqxquiet Ünï 日本 🦊 ${1} #2 'a' %20 {{x}}.safetensors");
                WriteZeroWeights(Path.Combine(VideoFolders.LoraFolder(root), real), quiet);
                var with = await Make("through a zero-weight LoRA", Asked() with { Loras = [new VideoLora(mine + "/" + Path.GetFileName(quiet), 0.8)] });
                Assert.Equal(0, VideoSmokeTests.Differing(first.Webm, with.Webm));
                Assert.Equal(first.Sound.Wav, with.Sound!.Wav);
            }

            string[] kept;
            lock (logged) kept = [.. logged];
            // (The engine says which of DOG.ai's own files it loads, with the models folder's path, with sound and without.)
            foreach (var word in new[] { "zqxpebbles", "Zqxquiet", Path.GetFileNameWithoutExtension(checkpoint.Path) })
                Assert.DoesNotContain(kept, l => l.Contains(word, StringComparison.OrdinalIgnoreCase));
            Assert.False(server.IsRunning);
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); } catch (IOException) { }
            try { Directory.Delete(data, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>The trial's control: a real LoRA's header with every weight zero.</summary>
    private static void WriteZeroWeights(string source, string target)
    {
        using var input = File.OpenRead(source);
        using var file = File.Create(target);
        var head = new byte[8];
        input.ReadExactly(head);
        var header = new byte[BitConverter.ToInt64(head)];
        input.ReadExactly(header);
        file.Write(head);
        file.Write(header);
        file.SetLength(input.Length);
    }

    [Fact]
    public async Task Ltxs_clip_is_made_from_dogais_copy_and_a_zero_weight_lora_changes_nothing_and_no_file_name_reaches_the_log()
    {
        var exe = Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable);
        var root = Environment.GetEnvironmentVariable(LtxFolderVariable);
        if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(root)) return;
        var checkpoint = LtxCheckpointLibrary.Look(root).First(f => f.Verdict.Usable);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(await LtxCheckpointLibrary.MakeCopyAsync(root, checkpoint.Path));
        output.WriteLine($"DOG.ai's copy: {clock.Elapsed.TotalSeconds:0.0} s ({checkpoint.Copy} before)");
        var model = VideoFolders.ModelFor(root, VideoModelKind.Ltx23, checkpoint.Path);
        Assert.Null(model.Problem());

        var kind = VideoKinds.Ltx23;
        var mine = "dogai-smoke-" + Guid.NewGuid().ToString("N")[..8];
        var folder = Path.Combine(VideoFolders.LoraFolder(root), mine);
        var data = Path.Combine(Path.GetTempPath(), "dogai-ltxsmoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        var (lines, logged) = (new List<string>(), new List<string>());
        try
        {
            var paths = new AppPaths(data);
            using var http = new LoopbackHttp();
            using var server = new VideoServer(http, new SdServerLocator(paths), paths);
            server.Output += line => { lock (lines) lines.Add(line); };
            server.Logged += line => { lock (logged) logged.Add(line); };

            var plain = kind.Request("The yellow shape drifts slowly to the right.", PictureShape.Square, 4321, null);
            Assert.Empty(plain.Problems());
            clock.Restart();
            var first = await server.MakeAsync(model, plain);
            output.WriteLine($"from words: {clock.Elapsed.TotalSeconds:0.0} s, {first.Webm.Length:N0} bytes");
            Assert.Equal((768, 768, 121, 24), (first.Width, first.Height, first.Frames, first.Fps));
            Assert.Null(VideoClips.Problem(first.Webm, 768, 768, 121));

            if (Environment.GetEnvironmentVariable(LtxLoraVariable) is { Length: > 0 } real)
            {
                Directory.CreateDirectory(folder);
                WriteZeroWeights(Path.Combine(VideoFolders.LoraFolder(root), real), Path.Combine(folder, "Zqxquiet.safetensors"));
                var lora = Assert.Single(VideoLoraLibrary.Look(root), f => f.Path.StartsWith(mine + "/"));
                Assert.Equal(VideoLoraKind.Ltx, lora.Verdict.Kind);
                clock.Restart();
                var with = await server.MakeAsync(model, plain with { Loras = [new VideoLora(lora.Path)] });
                output.WriteLine($"zero-weight LoRA: {clock.Elapsed.TotalSeconds:0.0} s");
                Assert.Equal(0, VideoSmokeTests.Differing(first.Webm, with.Webm));
                string[] said;
                lock (lines) said = [.. lines.Where(l => l.Contains(PictureLogFilter.LoraPathMark))];
                Assert.Single(said);
                Assert.Contains("Zqxquiet", said[0]);
                output.WriteLine(VideoServer.AppliedLoras(said[0]));
            }

            // The engine reads DOG.ai's copy, named by a number: neither the checkpoint's name nor a LoRA's reaches the log.
            var stem = Path.GetFileNameWithoutExtension(checkpoint.Path);
            string[] kept;
            lock (logged) kept = [.. logged];
            Assert.DoesNotContain(kept, l => l.Contains(stem, StringComparison.OrdinalIgnoreCase) || l.Contains("Zqxquiet", StringComparison.OrdinalIgnoreCase)
                || l.Contains(PictureLogFilter.LoraPathMark, StringComparison.OrdinalIgnoreCase));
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
