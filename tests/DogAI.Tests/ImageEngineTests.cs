using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using DogAI.Core;
using DogAI.Core.Images;
using DogAI.Core.Net;
using DogAI.Engine;
using DogAI.Engine.Images;
using DogAI.Hub;

namespace DogAI.Tests;

/// <summary>
/// A pretend sd-server answering the "/sdcpp/v1" API from memory: a job moves through the states the real one reports
/// (queued, conditioning, sampling steps with previews, decoding, completed), one state per poll.
/// </summary>
internal sealed class FakeSdServer : HttpMessageHandler
{
    public static readonly byte[] Picture = [0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3];
    public static readonly byte[] Second = [0x89, (byte)'P', (byte)'N', (byte)'G', 4, 5, 6];
    public static readonly byte[] PreviewBytes = [0x89, (byte)'P', (byte)'N', (byte)'G', 9];

    public List<JsonObject> Started { get; } = [];

    /// <summary>The bodies sent to the upscale route, and what it answers.</summary>
    public List<JsonObject> Enlarged { get; } = [];
    public (HttpStatusCode Status, string Body)? EnlargeAnswer { get; set; }
    public List<string> Requests { get; } = [];
    public int Steps { get; set; } = 3;

    /// <summary>Finish with "failed" and this message instead of pictures.</summary>
    public string? FailWith { get; set; }

    /// <summary>Answer img_gen with this status and body instead of starting a job.</summary>
    public (HttpStatusCode Status, string Body)? Refuse { get; set; }

    /// <summary>Keep sampling until cancelled (for cancel tests).</summary>
    public bool Endless { get; set; }

    /// <summary>Polls a job stays "generating" after a cancel request before it reports "cancelled".</summary>
    public int CancelLag { get; set; } = 2;

    public bool CancelRequested { get; private set; }
    private int _poll;
    private int _sinceCancel;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath;
        Requests.Add(request.Method + " " + path);
        if (request.Method == HttpMethod.Post && path == "/sdcpp/v1/img_gen")
        {
            Started.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!.AsObject());
            if (Refuse is { } refuse) return Json(refuse.Status, refuse.Body);
            return Json(HttpStatusCode.Accepted, """{"id":"job-1","kind":"img_gen","status":"queued","created":1,"poll_url":"/sdcpp/v1/jobs/job-1"}""");
        }
        if (request.Method == HttpMethod.Post && path == "/sdcpp/v1/jobs/job-1/cancel")
        {
            CancelRequested = true;
            return Json(HttpStatusCode.OK, """{"id":"job-1","status":"generating","cancel_requested":true}""");
        }
        if (request.Method == HttpMethod.Get && path == "/sdcpp/v1/jobs/job-1")
            return Json(HttpStatusCode.OK, NextState());
        if (request.Method == HttpMethod.Get && path == "/sdcpp/v1/models/status")
            return Json(HttpStatusCode.OK, """{"error":null,"models":{},"recipe":null,"state":"ready"}""");
        if (request.Method == HttpMethod.Get && path == "/sdcpp/v1/capabilities")
            return Json(HttpStatusCode.OK, """
                {"samplers":["euler","euler_a"],"schedulers":[{"name":"karras"}],
                 "loras":[{"name":"Maid","path":"Maid_marian.safetensors","display_path":"Maid_marian.safetensors"}],
                 "upscalers":[{"name":"Lanczos","model":false,"image_upscale":false},{"name":"Latent","model":false,"image_upscale":false},
                              {"name":"RealESRGAN_x4plus","model":true,"image_upscale":true},{"name":"junk","model":true,"image_upscale":false}]}
                """);
        if (request.Method == HttpMethod.Post && path == "/sdcpp/v1/upscale")
        {
            Enlarged.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!.AsObject());
            return EnlargeAnswer is { } answer ? Json(answer.Status, answer.Body) : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private string NextState()
    {
        var n = _poll++;
        if (CancelRequested && ++_sinceCancel > CancelLag)
            return """{"id":"job-1","status":"cancelled","progress":null,"preview":null,"result":null,"error":null}""";
        if (n == 0) return """{"id":"job-1","status":"queued","queue_position":0,"progress":null,"preview":null,"result":null,"error":null}""";
        if (n == 1)
            return """{"id":"job-1","status":"generating","progress":{"stage":"conditioning","detail":"positive_prompt","pass":1,"completed":null,"total":null,"unit":null},"preview":null}""";
        var step = n - 1;
        if (Endless || step <= Steps)
        {
            var shown = Endless ? Math.Min(step, 60) : step;
            // A preview every second step; the same preview is repeated on the polls between.
            var previewStep = shown - shown % 2;
            var preview = previewStep == 0 ? "null"
                : $$"""{"pass":1,"step":{{previewStep}},"total_steps":{{Steps}},"b64_json":"{{Convert.ToBase64String(PreviewBytes)}}"}""";
            return $$"""{"id":"job-1","status":"generating","progress":{"stage":"sampling","pass":1,"completed":{{shown}},"total":{{(Endless ? 60 : Steps)}},"unit":"steps"},"preview":{{preview}} }""";
        }
        if (step == Steps + 1)
            return """{"id":"job-1","status":"generating","progress":{"stage":"decoding","pass":1,"completed":null,"total":null,"unit":null},"preview":null}""";
        if (FailWith is { } message)
            return $$"""{"id":"job-1","status":"failed","error":{"code":"generation_failed","message":"{{message}}"} }""";
        return $$"""
            {"id":"job-1","status":"completed","progress":{"stage":"done","pass":1,"completed":null,"total":null,"unit":null},
             "result":{"output_format":"png","images":[
               {"index":1,"b64_json":"{{Convert.ToBase64String(Second)}}"},
               {"index":0,"b64_json":"{{Convert.ToBase64String(Picture)}}"}]},"error":null}
            """;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

/// <summary>A stand-in for the picture engine, for later steps' tests of code that asks for pictures.</summary>
internal sealed class FakeImageEngine : IImageEngine
{
    public ImageModel? Model { get; private set; }
    public bool IsBusy { get; private set; }

    /// <summary>Like the real engine: it holds its model in graphics memory from the first picture until it is let go.</summary>
    public bool IsRunning { get; private set; }
    public string? Error => null;
    public event Action? Changed;
    public List<ImageRequest> Requests { get; } = [];

    /// <summary>What happened, in order ("draw", "drawn", "release", "unload"); tests share one list with other fakes.</summary>
    public List<string> Events { get; init; } = [];

    /// <summary>When set, every picture stops after its first step until this completes (to do things mid-picture).</summary>
    public TaskCompletionSource? Hold { get; set; }

    /// <summary>Completes when a picture has reached <see cref="Hold"/>.</summary>
    public TaskCompletionSource Held { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task LoadAsync(ImageModel model, CancellationToken ct = default)
    {
        if (Model != model) IsRunning = false;
        Model = model;
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public Task UnloadAsync(CancellationToken ct = default)
    {
        lock (Events) Events.Add("unload");
        Model = null;
        IsRunning = false;
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public Task ReleaseAsync(CancellationToken ct = default)
    {
        lock (Events) Events.Add("release");
        IsRunning = false;
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>Like the real engine: enlarging needs the program running, not the checkpoint in graphics memory.</summary>
    public Task<ImageEnlarged> EnlargeAsync(ImageEnlarge request, IProgress<ImageProgress>? progress = null, CancellationToken ct = default)
    {
        if (Model is null) throw new ImageEngineException("No picture model is loaded.");
        lock (Events) Events.Add("enlarge");
        progress?.Report(new ImageProgress(CardCoordinator.Enlarging, null, null));
        var size = WebpInfo.Read(request.Image)!.Value;
        return Task.FromResult(new ImageEnlarged(KeptPictureTests.Webp(size.Width * 4, size.Height * 4, 200), size.Width * 4, size.Height * 4, 4));
    }

    /// <summary>The card plans pictures were drawn with through <see cref="DrawPlannedAsync"/> (M33), in order.</summary>
    public List<double?> Plans { get; } = [];

    public Task<ImageResult> DrawPlannedAsync(ImageRequest request, double? cardPlanGiB, IProgress<ImageProgress>? progress = null, CancellationToken ct = default)
    {
        Plans.Add(cardPlanGiB);
        return DrawAsync(request, progress, ct);
    }

    public async Task<ImageResult> DrawAsync(ImageRequest request, IProgress<ImageProgress>? progress = null, CancellationToken ct = default)
    {
        if (Model is null) throw new ImageEngineException("No picture model is loaded.");
        if (request.Problems() is { Count: > 0 } problems) throw new ImageEngineException(string.Join(" ", problems));
        Requests.Add(request);
        lock (Events) Events.Add("draw");
        IsBusy = true;
        IsRunning = true;
        try
        {
            for (var step = 1; step <= request.Steps; step++)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(new ImageProgress("sampling", step, request.Steps));
                if (step == 1 && Hold is { } hold)
                {
                    Held.TrySetResult();
                    await hold.Task.WaitAsync(ct);
                    Held = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                await Task.Yield();
            }
            lock (Events) Events.Add("drawn");
            var seed = request.Seed >= 0 ? request.Seed : 1234;
            return new ImageResult(Enumerable.Range(0, request.Count).Select(i => new[] { (byte)(seed + i) }).ToList(), request.Format, seed);
        }
        finally
        {
            IsBusy = false;
        }
    }
}

internal sealed class Collect<T> : IProgress<T>
{
    public List<T> Items { get; } = [];
    public Action<T>? Then { get; set; }

    public void Report(T value)
    {
        lock (Items) Items.Add(value);
        Then?.Invoke(value);
    }
}

public class ImageRequestTests
{
    [Fact]
    public void A_plain_request_has_no_problems()
    {
        var request = new ImageRequest("1girl, silver hair", Width: 832, Height: 1216, Steps: 28, ClipSkip: 2,
            Loras: [new LoraUse("style/ink.safetensors", 0.8)], Hires: new HiresFix(1.5, 14, 0.5), Format: ImageFormat.Webp, Quality: 90);
        Assert.Empty(request.Problems());
    }

    [Theory]
    [InlineData("", 1024, 1024, 20, "prompt is empty")]
    [InlineData("x", 1004, 1024, 20, "multiple of 8")]
    [InlineData("x", 128, 1024, 20, "between 256 and 4096")]
    [InlineData("x", 1024, 1024, 0, "Steps must be")]
    [InlineData("x", 1024, 1024, 151, "Steps must be")]
    public void Bad_requests_are_explained(string prompt, int width, int height, int steps, string expected)
    {
        var problems = new ImageRequest(prompt, Width: width, Height: height, Steps: steps).Problems();
        Assert.Contains(problems, p => p.Contains(expected, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("a.safetensors", true)]
    [InlineData("chars/maid.safetensors", true)]
    [InlineData("chars\\maid.safetensors", true)]
    [InlineData("../outside.safetensors", false)]
    [InlineData("chars/../../x.safetensors", false)]
    [InlineData("C:\\loras\\a.safetensors", false)]
    [InlineData("/etc/a.safetensors", false)]
    [InlineData("\\\\server\\share\\a.safetensors", false)]
    [InlineData("", false)]
    [InlineData("a//b.safetensors", false)]
    public void LoRA_paths_must_stay_inside_their_folder(string path, bool ok)
    {
        Assert.Equal(ok, ImageRequest.IsSafeRelativePath(path));
        Assert.Equal(ok, new ImageRequest("x", Loras: [new LoraUse(path)]).Problems().Count == 0);
    }

    [Fact]
    public void Hires_fix_cannot_make_a_giant_picture()
    {
        var problems = new ImageRequest("x", Width: 2048, Height: 2048, Hires: new HiresFix(2.5, 10, 0.5)).Problems();
        Assert.Contains(problems, p => p.Contains("larger than", StringComparison.Ordinal));
    }
}

public class SdApiTests
{
    private static SdApi Api(FakeSdServer server) => new(new HttpClient(server), 5555) { PollInterval = TimeSpan.Zero };

    [Fact]
    public void The_request_body_has_every_setting_and_keeps_the_prompt_out_of_the_picture()
    {
        var request = new ImageRequest("1girl, forest", "lowres", 832, 1216, Seed: 7, Steps: 28, Sampler: "euler_a", Scheduler: "karras",
            Guidance: 5.5, ClipSkip: 2, Loras: [new LoraUse("chars\\maid.safetensors", 0.7)], Hires: new HiresFix(1.5, 14, 0.45),
            Format: ImageFormat.Webp, Quality: 90, Count: 2, Preview: true, PreviewEvery: 4);
        var body = SdApi.Body(request, 7);

        Assert.Equal("1girl, forest", (string?)body["prompt"]);
        Assert.Equal("lowres", (string?)body["negative_prompt"]);
        Assert.Equal(832, (int?)body["width"]);
        Assert.Equal(1216, (int?)body["height"]);
        Assert.Equal(7, (long?)body["seed"]);
        Assert.Equal(2, (int?)body["batch_count"]);
        Assert.Equal(2, (int?)body["clip_skip"]);
        Assert.Equal("webp", (string?)body["output_format"]);
        Assert.Equal(90, (int?)body["output_compression"]);
        Assert.False((bool?)body["embed_image_metadata"]);
        Assert.Equal("euler_a", (string?)body["sample_params"]!["sample_method"]);
        Assert.Equal(28, (int?)body["sample_params"]!["sample_steps"]);
        Assert.Equal("karras", (string?)body["sample_params"]!["scheduler"]);
        Assert.Equal(5.5, (double?)body["sample_params"]!["guidance"]!["txt_cfg"]);
        var lora = Assert.Single(body["lora"]!.AsArray())!;
        Assert.Equal("chars/maid.safetensors", (string?)lora["path"]);
        Assert.Equal(0.7, (double?)lora["multiplier"]);
        Assert.True((bool?)body["hires"]!["enabled"]);
        Assert.Equal(1.5, (double?)body["hires"]!["scale"]);
        Assert.Equal(14, (int?)body["hires"]!["steps"]);
        Assert.Equal(0.45, (double?)body["hires"]!["denoising_strength"]);
        Assert.Equal("Latent", (string?)body["hires"]!["upscaler"]);
        Assert.Equal("proj", (string?)body["preview"]);
        Assert.Equal(4, (int?)body["preview_interval"]);
    }

    [Fact]
    public void Optional_settings_are_left_to_the_engine()
    {
        var body = SdApi.Body(new ImageRequest("x"), 1);
        Assert.False(body.ContainsKey("clip_skip"));
        Assert.False(body.ContainsKey("hires"));
        Assert.False(body.ContainsKey("output_compression"));
        Assert.False(body["sample_params"]!.AsObject().ContainsKey("scheduler"));
        Assert.Equal("none", (string?)body["preview"]);
        Assert.Empty(body["lora"]!.AsArray());
        Assert.Equal("png", (string?)body["output_format"]);
    }

    [Fact]
    public void A_hires_fix_never_says_finishing_between_its_two_drawings()
    {
        static ImageProgress At(string stage, int pass = 1) => new(stage, null, null, pass);
        string[] Said(bool hires, params ImageProgress[] told)
        {
            var passes = new SdApi.HiresPasses(hires);
            return [.. told.Select(t => passes.Told(t).Stage)];
        }

        // The engine decodes the first drawing before it enlarges it: that is on the way to the enlarged picture.
        Assert.Equal(["conditioning", "sampling", "upscaling", "upscaling", "vae_encode", "sampling", "decoding", "done"],
            Said(true, At("conditioning"), At("sampling"), At("decoding"), At("upscaling"), At("vae_encode"), At("sampling", 2), At("decoding", 2), At("done", 2)));
        // The same whatever pass number the engine gives the last decoding.
        Assert.Equal(["sampling", "upscaling", "sampling", "decoding"], Said(true, At("sampling"), At("decoding"), At("sampling", 2), At("decoding")));
        // A picture without a hires fix is told as the engine tells it.
        Assert.Equal(["conditioning", "sampling", "decoding", "done"], Said(false, At("conditioning"), At("sampling"), At("decoding"), At("done")));
    }

    [Fact]
    public async Task Draws_reports_each_step_once_and_returns_the_pictures_in_order()
    {
        var server = new FakeSdServer { Steps = 4 };
        var progress = new Collect<ImageProgress>();
        var result = await Api(server).DrawAsync(new ImageRequest("x", Count: 2, Preview: true), 99, progress, CancellationToken.None);

        Assert.Equal([FakeSdServer.Picture, FakeSdServer.Second], result.Images);
        Assert.Equal(99, result.Seed);
        Assert.Equal(ImageFormat.Png, result.Format);
        Assert.Equal(99, (long?)server.Started.Single()["seed"]);

        var stages = progress.Items.Select(p => p.Stage).Distinct().ToList();
        Assert.Equal(["conditioning", "sampling", "decoding", "done"], stages);
        var sampling = progress.Items.Where(p => p.Stage == "sampling").ToList();
        Assert.Equal([1, 2, 3, 4], sampling.Select(p => p.Step));
        Assert.All(sampling, p => Assert.Equal(4, p.TotalSteps));
        Assert.Null(progress.Items.First(p => p.Stage == "conditioning").Step);
        // Previews at steps 2 and 4, each passed on once although the engine repeats them.
        Assert.Equal(2, progress.Items.Count(p => p.Preview is not null));
        Assert.Equal(FakeSdServer.PreviewBytes, progress.Items.First(p => p.Preview is not null).Preview);
    }

    [Fact]
    public async Task A_failed_picture_says_what_the_engine_said()
    {
        var server = new FakeSdServer { FailWith = "out of memory" };
        var e = await Assert.ThrowsAsync<ImageEngineException>(() => Api(server).DrawAsync(new ImageRequest("x"), 1, null, CancellationToken.None));
        Assert.Contains("out of memory", e.Message);
    }

    [Fact]
    public async Task A_refused_request_is_said_plainly()
    {
        var server = new FakeSdServer { Refuse = (HttpStatusCode.ServiceUnavailable, """{"code":"model_not_loaded","error":"No model is loaded"}""") };
        var e = await Assert.ThrowsAsync<ImageEngineException>(() => Api(server).DrawAsync(new ImageRequest("x"), 1, null, CancellationToken.None));
        Assert.Equal("The picture engine has no model loaded.", e.Message);

        server.Refuse = (HttpStatusCode.BadRequest, """{"error":{"code":"invalid_argument","message":"unknown sampler"}}""");
        e = await Assert.ThrowsAsync<ImageEngineException>(() => Api(server).DrawAsync(new ImageRequest("x"), 1, null, CancellationToken.None));
        Assert.Contains("unknown sampler", e.Message);
        Assert.Contains("400", e.Message);
    }

    [Fact]
    public async Task Cancelling_stops_the_job_in_the_engine_and_waits_for_it()
    {
        var server = new FakeSdServer { Endless = true, CancelLag = 3 };
        using var cts = new CancellationTokenSource();
        var progress = new Collect<ImageProgress> { Then = p => { if (p.Step >= 5) cts.Cancel(); } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Api(server).DrawAsync(new ImageRequest("x"), 1, progress, cts.Token));

        Assert.True(server.CancelRequested);
        // It kept asking until the engine said the job was cancelled, so the next picture does not queue behind it.
        var afterCancel = server.Requests.SkipWhile(r => !r.EndsWith("/cancel", StringComparison.Ordinal)).Skip(1).ToList();
        Assert.True(afterCancel.Count >= 3, string.Join(", ", afterCancel));
    }

    [Fact]
    public async Task Reads_samplers_schedulers_and_loras()
    {
        var caps = await Api(new FakeSdServer()).CapabilitiesAsync();
        Assert.Equal(["euler", "euler_a"], caps.Samplers);
        Assert.Equal(["karras"], caps.Schedulers);
        Assert.Equal(("Maid", "Maid_marian.safetensors"), Assert.Single(caps.Loras));
    }

    [Fact]
    public void A_job_with_a_data_uri_and_an_old_style_error_still_reads()
    {
        var job = SdApi.ParseJob(JsonNode.Parse($$"""
            {"status":"failed","error":"boom","result":{"images":[{"index":0,"b64_json":"data:image/png;base64,{{Convert.ToBase64String([1, 2])}}"}]} }
            """)!.AsObject());
        Assert.Equal("boom", job.Error);
        Assert.Equal([1, 2], Assert.Single(job.Images));
        Assert.True(job.IsFinished);
    }
}

public class FakeImageEngineTests
{
    [Fact]
    public async Task The_fake_keeps_the_engine_rules()
    {
        IImageEngine engine = new FakeImageEngine();
        await Assert.ThrowsAsync<ImageEngineException>(() => engine.DrawAsync(new ImageRequest("x")));
        await engine.LoadAsync(new ImageModel("c.safetensors"));
        await Assert.ThrowsAsync<ImageEngineException>(() => engine.DrawAsync(new ImageRequest("")));
        var result = await engine.DrawAsync(new ImageRequest("x", Seed: 5, Count: 2, Steps: 3));
        Assert.Equal(5, result.Seed);
        Assert.Equal(2, result.Images.Count);
        await engine.UnloadAsync();
        Assert.Null(engine.Model);
    }
}

public class ImageServerTests
{
    [Fact]
    public void Starts_on_loopback_with_no_verbose_logging_and_a_blank_page()
    {
        var args = ImageServer.Arguments(new ImageModel(@"D:\m\c.safetensors", @"D:\m\loras", @"D:\m\vae.safetensors", ImagePrediction.V), 41234, @"D:\e\blank.html");
        string Value(string option) => args[args.ToList().IndexOf(option) + 1];

        Assert.Equal("127.0.0.1", Value("--listen-ip"));
        Assert.Equal("41234", Value("--listen-port"));
        Assert.Equal(@"D:\m\c.safetensors", Value("-m"));
        Assert.Equal(@"D:\m\loras", Value("--lora-model-dir"));
        Assert.Equal(@"D:\m\vae.safetensors", Value("--vae"));
        Assert.Equal("v", Value("--prediction"));
        Assert.Equal(@"D:\e\blank.html", Value("--serve-html-path"));
        Assert.Contains("--disable-image-metadata", args);
        Assert.DoesNotContain(args, a => a is "-v" or "--verbose" or "--log-level" or "--color");
        Assert.DoesNotContain(args, a => a.Contains("output", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_normal_checkpoint_gets_no_prediction_vae_or_lora_options()
    {
        var args = ImageServer.Arguments(new ImageModel(@"D:\m\c.safetensors"), 1, "b.html");
        Assert.DoesNotContain("--prediction", args);
        Assert.DoesNotContain("--vae", args);
        Assert.DoesNotContain("--lora-model-dir", args);
    }

    [Fact]
    public async Task Refuses_ckpt_files_and_drawing_without_a_model()
    {
        var root = Path.Combine(Path.GetTempPath(), "dogai-img-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new AppPaths(root);
            using var http = new LoopbackHttp();
            using var server = new ImageServer(http, new SdServerLocator(paths), paths);

            var ckpt = Path.Combine(root, "old.ckpt");
            await File.WriteAllTextAsync(ckpt, "x");
            var e = await Assert.ThrowsAsync<ImageEngineException>(() => server.LoadAsync(new ImageModel(ckpt)));
            Assert.Contains(".safetensors", e.Message);
            await Assert.ThrowsAsync<ImageEngineException>(() => server.LoadAsync(new ImageModel(Path.Combine(root, "missing.safetensors"))));

            e = await Assert.ThrowsAsync<ImageEngineException>(() => server.DrawAsync(new ImageRequest("x")));
            Assert.Contains("No picture model", e.Message);
            e = await Assert.ThrowsAsync<ImageEngineException>(() => server.DrawAsync(new ImageRequest("")));
            Assert.Contains("prompt is empty", e.Message);
            Assert.False(server.IsBusy);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Without_the_engine_installed_it_says_where_to_get_it()
    {
        if (Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable) is { Length: > 0 }) return;
        var root = Path.Combine(Path.GetTempPath(), "dogai-img-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new AppPaths(root);
            var checkpoint = Path.Combine(root, "c.safetensors");
            await File.WriteAllTextAsync(checkpoint, "x");
            using var http = new LoopbackHttp();
            using var server = new ImageServer(http, new SdServerLocator(paths), paths);
            var changes = 0;
            server.Changed += () => changes++;

            var e = await Assert.ThrowsAsync<ImageEngineException>(() => server.LoadAsync(new ImageModel(checkpoint)));
            Assert.Equal(SdServerLocator.MissingMessage, e.Message);
            Assert.Equal(SdServerLocator.MissingMessage, server.Error);
            Assert.False(server.IsRunning);
            Assert.True(changes > 0);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void The_locator_looks_only_in_the_engine_folder_and_the_override()
    {
        if (Environment.GetEnvironmentVariable(SdServerLocator.OverrideVariable) is { Length: > 0 }) return;
        var root = Path.Combine(Path.GetTempPath(), "dogai-img-" + Guid.NewGuid().ToString("N"));
        var onPath = Path.Combine(root, "onpath");
        Directory.CreateDirectory(onPath);
        var oldPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            File.WriteAllText(Path.Combine(onPath, SdServerLocator.FileName), "x");
            Environment.SetEnvironmentVariable("PATH", onPath + Path.PathSeparator + oldPath);
            var paths = new AppPaths(root);
            var locator = new SdServerLocator(paths);
            Assert.Null(locator.Find());

            Directory.CreateDirectory(paths.ImageEngineDirectory);
            var own = Path.Combine(paths.ImageEngineDirectory, SdServerLocator.FileName);
            File.WriteAllText(own, "x");
            Assert.Equal(own, locator.Find());
            Assert.StartsWith(paths.EngineDirectory, own, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", oldPath);
            Directory.Delete(root, true);
        }
    }
}

public class ImageEngineUpdaterTests
{
    private const string Listing = "https://api.github.com/repos/leejet/stable-diffusion.cpp/releases/tags/" + PictureEngine.Tag;
    private const string Url = "https://github.com/leejet/stable-diffusion.cpp/releases/download/" + PictureEngine.Tag + "/";

    /// <summary>The release as GitHub lists it, with the pinned files (or changed ones) among the others.</summary>
    private static EngineUpdater.ApiRelease Release(string tag = PictureEngine.Tag, Func<DogAI.Core.Voice.PinnedFile, (long Size, string Sha)>? change = null)
    {
        EngineUpdater.ApiAsset Asset(DogAI.Core.Voice.PinnedFile f)
        {
            var (size, sha) = change?.Invoke(f) ?? (f.Bytes, f.Sha256);
            return new EngineUpdater.ApiAsset(f.Name, size, "sha256:" + sha, Url + f.Name);
        }
        return new EngineUpdater.ApiRelease(tag, new DateTime(2026, 12, 10), [
            new EngineUpdater.ApiAsset("sd-master-9e2415c-bin-win-vulkan-x64.zip", 1, "sha256:" + new string('c', 64), Url + "v.zip"),
            Asset(PictureEngine.Program), Asset(PictureEngine.Runtime),
            new EngineUpdater.ApiAsset("sd-master-9e2415c-bin-win-cpu-x64.zip", 1, "sha256:" + new string('c', 64), Url + "c.zip")]);
    }

    [Fact]
    public void The_pin_is_the_build_the_owner_chose_on_2026_12_11()
    {
        Assert.Equal("master-1221-9e2415c", PictureEngine.Tag);
        Assert.Equal(("sd-master-9e2415c-bin-win-cuda12-x64.zip", 441_745_528L, "d1113ee454c9f4304b27096e98c2b276bf3b3b69c7dcc504bd45512fb36e30ad"),
            (PictureEngine.Program.Name, PictureEngine.Program.Bytes, PictureEngine.Program.Sha256));
        // The runtime is the same file in the build before (read from GitHub, 2026-12-11).
        Assert.Equal(("cudart-sd-bin-win-cu12-x64.zip", 563_452_046L, "fe20366827d357c00797eebb58244dddab7fd9a348d70090c3871004c320f38d"),
            (PictureEngine.Runtime.Name, PictureEngine.Runtime.Bytes, PictureEngine.Runtime.Sha256));
    }

    [Fact]
    public void The_picture_engine_is_the_pinned_build_or_nothing()
    {
        var picked = ImageEngineUpdater.Pick(Release());
        Assert.Equal(PictureEngine.Program.Name, picked.Program.Name);
        Assert.Equal(PictureEngine.Program.Sha256, picked.Program.Sha256);
        Assert.Equal(PictureEngine.Runtime.Name, picked.Runtime!.Name);
        Assert.Equal(PictureEngine.Program.Bytes + PictureEngine.Runtime.Bytes, picked.TotalBytes);

        Assert.Throws<HubException>(() => ImageEngineUpdater.Pick(Release(tag: "master-1300-0000000")));
        Assert.Contains("isn’t the file DOG.ai was tried with", Assert.Throws<HubException>(() =>
            ImageEngineUpdater.Pick(Release(change: f => f == PictureEngine.Program ? (f.Bytes, new string('d', 64)) : (f.Bytes, f.Sha256)))).Message);
        Assert.Throws<HubException>(() => ImageEngineUpdater.Pick(Release(change: f => (f.Bytes - 1, f.Sha256))));
        var missing = new EngineUpdater.ApiRelease(PictureEngine.Tag, null, Release().Assets.Where(a => a.Name != PictureEngine.Runtime.Name).ToList());
        Assert.Contains("no longer offers", Assert.Throws<HubException>(() => ImageEngineUpdater.Pick(missing)).Message);
    }

    [Fact]
    public async Task The_release_is_read_by_its_tag_never_the_newest()
    {
        var server = new FileServer();
        var release = Release();
        server.Files[Listing] = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
        {
            tag_name = release.TagName,
            published_at = "2026-12-10T19:54:29Z",
            assets = release.Assets.Select(a => new { name = a.Name, size = a.Size, digest = a.Digest, browser_download_url = a.BrowserDownloadUrl }),
        }));
        var updater = new ImageEngineUpdater(new HttpClient(server), new AppPaths(Path.GetTempPath()));
        var checkedRelease = await updater.CheckAsync(new Version(12, 4));
        Assert.Equal(PictureEngine.Tag, checkedRelease.Tag);
        Assert.Equal(PictureEngine.Program.Sha256, checkedRelease.Program.Sha256);
        Assert.Equal([Listing], server.Requests.Select(r => r.RequestUri!.ToString()));
        Assert.DoesNotContain("/latest", File.ReadAllText(Path.Combine(RepoRoot(), "src", "DogAI.Hub", "ImageEngineUpdater.cs")));
    }

    [Fact]
    public async Task Needs_an_nvidia_driver_with_cuda_12()
    {
        Assert.NotNull(ImageEngineUpdater.Unsuitable(null));
        Assert.Contains("CUDA 11.8", ImageEngineUpdater.Unsuitable(new Version(11, 8)));
        Assert.Null(ImageEngineUpdater.Unsuitable(new Version(12, 4)));
        Assert.Null(ImageEngineUpdater.Unsuitable(new Version(13, 1)));

        var server = new FileServer();
        var updater = new ImageEngineUpdater(new HttpClient(server), new AppPaths(Path.GetTempPath()));
        await Assert.ThrowsAsync<HubException>(() => updater.CheckAsync(null));
        Assert.Empty(server.Requests);
    }

    [Fact]
    public void The_release_addresses_are_on_the_allow_list_already()
    {
        foreach (var url in new[]
        {
            Listing,
            Url + PictureEngine.Program.Name,
            // Where GitHub redirects release downloads.
            "https://release-assets.githubusercontent.com/github-production-release-asset/1/abc",
            "https://objects.githubusercontent.com/github-production-release-asset-2e65be/1/abc",
        })
            Assert.True(OriginPolicy.IsAllowedHubUri(new Uri(url)), url);
    }

    [Fact]
    public void An_installed_build_that_is_not_the_pin_is_offered_update_with_why()
    {
        Assert.Null(PictureEngine.NotThePin(null));
        Assert.Null(PictureEngine.NotThePin(PictureEngine.Tag));
        Assert.Equal("DOG.ai’s copy is master-1127-79dc7ca. This version of DOG.ai was tried with master-1221-9e2415c, so Update installs that one.",
            DogAI.Core.Text.ScreenNames.Plain(PictureEngine.NotThePin("master-1127-79dc7ca")!));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DogAI.sln was not found above the test folder.");
    }

    private static void Zip(string path, params (string Name, string Text)[] entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open());
            w.Write(text);
        }
    }

    /// <summary>A data folder whose download folder already holds both pinned zips (an interrupted install goes on): no network.</summary>
    private static AppPaths Prepared()
    {
        var paths = new AppPaths(Path.Combine(Path.GetTempPath(), "dogai-sd-" + Guid.NewGuid().ToString("N")));
        paths.EnsureCreated();
        // As in the real archives: the program and its DLLs in the CUDA zip, NVIDIA's DLLs in the runtime zip.
        Zip(Path.Combine(paths.Root, "image-engine-download", PictureEngine.Program.Name), ("sd-server.exe", "pretend server"), ("ggml.dll", "sd ggml"), ("stable-diffusion.dll", "sd"));
        Zip(Path.Combine(paths.Root, "image-engine-download", PictureEngine.Runtime.Name), ("cudart64_12.dll", "runtime"), ("cublas64_12.dll", "blas"));
        return paths;
    }

    [Fact]
    public async Task Installs_both_files_into_its_own_folder_beside_llama_cpp()
    {
        var paths = Prepared();
        try
        {
            // llama.cpp is already installed; its files must not be touched or mixed with the picture engine's.
            Directory.CreateDirectory(paths.EngineDirectory);
            await File.WriteAllTextAsync(Path.Combine(paths.EngineDirectory, "llama-server.exe"), "llama");
            await File.WriteAllTextAsync(Path.Combine(paths.EngineDirectory, "ggml.dll"), "llama ggml");

            var updater = new ImageEngineUpdater(new HttpClient(new FileServer()), paths);
            Assert.False(updater.IsInstalled);
            Assert.False(updater.IsCurrent);
            var release = ImageEngineUpdater.Pick(Release()) with { Tag = PictureEngine.Tag };
            long last = 0;
            await updater.InstallAsync(release, n => last = n);

            Assert.True(updater.IsInstalled);
            Assert.True(updater.IsCurrent);
            Assert.Equal(PictureEngine.Tag, updater.InstalledTag);
            Assert.Equal(release.TotalBytes, last);
            var dir = paths.ImageEngineDirectory;
            Assert.Equal("sd ggml", await File.ReadAllTextAsync(Path.Combine(dir, "ggml.dll")));
            Assert.True(File.Exists(Path.Combine(dir, "cudart64_12.dll")));
            Assert.Equal("llama ggml", await File.ReadAllTextAsync(Path.Combine(paths.EngineDirectory, "ggml.dll")));
            Assert.True(File.Exists(Path.Combine(paths.EngineDirectory, "llama-server.exe")));
            // Nothing left over from the download.
            Assert.False(Directory.Exists(Path.Combine(paths.Root, "image-engine-download")));
            Assert.False(Directory.Exists(Path.Combine(paths.Root, "image-engine-new")));
            Assert.False(Directory.Exists(Path.Combine(paths.Root, "image-engine-old")));
        }
        finally
        {
            Directory.Delete(paths.Root, true);
        }
    }

    [Fact]
    public async Task An_older_install_is_not_current_and_only_the_pin_is_installed()
    {
        var paths = Prepared();
        try
        {
            Directory.CreateDirectory(paths.ImageEngineDirectory);
            await File.WriteAllTextAsync(Path.Combine(paths.ImageEngineDirectory, "sd-server.exe"), "old");
            await File.WriteAllTextAsync(Path.Combine(paths.ImageEngineDirectory, "dogai-image-engine.txt"), "master-1127-79dc7ca|CUDA 12");
            var updater = new ImageEngineUpdater(new HttpClient(new FileServer()), paths);
            Assert.True(updater.IsInstalled);
            Assert.False(updater.IsCurrent);

            var other = new EngineRelease("master-1300-0000000", "CUDA 12", new ReleaseAsset("x.zip", "https://x", 1, new string('e', 64)),
                new ReleaseAsset(PictureEngine.Runtime.Name, "https://x", PictureEngine.Runtime.Bytes, PictureEngine.Runtime.Sha256), null);
            await Assert.ThrowsAsync<HubException>(() => updater.InstallAsync(other, _ => { }));
            Assert.Equal("old", await File.ReadAllTextAsync(Path.Combine(paths.ImageEngineDirectory, "sd-server.exe")));

            await updater.InstallAsync(ImageEngineUpdater.Pick(Release()) with { Tag = PictureEngine.Tag }, _ => { });
            Assert.True(updater.IsCurrent);
            Assert.Equal("pretend server", await File.ReadAllTextAsync(Path.Combine(paths.ImageEngineDirectory, "sd-server.exe")));
        }
        finally
        {
            Directory.Delete(paths.Root, true);
        }
    }

    [Fact]
    public async Task Updating_llama_cpp_keeps_the_picture_engine()
    {
        var paths = Prepared();
        try
        {
            var server = new FileServer();
            var pictures = new ImageEngineUpdater(new HttpClient(server), paths);
            await pictures.InstallAsync(ImageEngineUpdater.Pick(Release()) with { Tag = PictureEngine.Tag }, _ => { });

            var llamaZip = ZipBytes(("llama-server.exe", "new llama"));
            server.Files["https://api.github.com/repos/ggml-org/llama.cpp/releases/latest"] = Encoding.UTF8.GetBytes($$"""
                {"tag_name":"b12110","published_at":"2026-11-01T00:00:00Z","assets":[
                 {"name":"llama-b12110-bin-win-vulkan-x64.zip","size":{{llamaZip.Length}},"digest":"sha256:{{Convert.ToHexStringLower(SHA256.HashData(llamaZip))}}","browser_download_url":"https://github.com/r/v.zip"}]}
                """);
            server.Files["https://github.com/r/v.zip"] = llamaZip;
            var llama = new EngineUpdater(new HttpClient(server), paths);
            await File.WriteAllTextAsync(Path.Combine(paths.EngineDirectory, "old.txt"), "old llama file");
            await llama.InstallAsync((await llama.LatestAsync(null))!, _ => { });

            Assert.Equal("b12110", llama.InstalledTag);
            Assert.False(File.Exists(Path.Combine(paths.EngineDirectory, "old.txt")));
            Assert.True(pictures.IsInstalled);
            Assert.Equal(PictureEngine.Tag, pictures.InstalledTag);
            Assert.Equal("sd ggml", await File.ReadAllTextAsync(Path.Combine(paths.ImageEngineDirectory, "ggml.dll")));

            // And the other way round: installing the picture engine again leaves llama.cpp alone.
            Zip(Path.Combine(paths.Root, "image-engine-download", PictureEngine.Program.Name), ("sd-server.exe", "pretend server"), ("ggml.dll", "sd ggml"));
            Zip(Path.Combine(paths.Root, "image-engine-download", PictureEngine.Runtime.Name), ("cudart64_12.dll", "runtime"));
            await pictures.InstallAsync(ImageEngineUpdater.Pick(Release()) with { Tag = PictureEngine.Tag }, _ => { });
            Assert.Equal("new llama", await File.ReadAllTextAsync(Path.Combine(paths.EngineDirectory, "llama-server.exe")));
            Assert.Equal("b12110", llama.InstalledTag);
            Assert.True(pictures.IsInstalled);
        }
        finally
        {
            Directory.Delete(paths.Root, true);
        }
    }

    private static byte[] ZipBytes(params (string Name, string Text)[] entries)
    {
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                using var w = new StreamWriter(archive.CreateEntry(name).Open());
                w.Write(text);
            }
        }
        return bytes.ToArray();
    }
}

public class LoraProblemTests
{
    [Fact]
    public void A_LoRA_the_engine_would_refuse_is_named_before_anything_is_sent()
    {
        var folder = Directory.CreateTempSubdirectory("dogai-loras-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "MixedCase.safetensors"), [1]);
            Directory.CreateDirectory(Path.Combine(folder, "styles"));
            File.WriteAllBytes(Path.Combine(folder, "styles", "Ink.safetensors"), [1]);

            Assert.Null(ImageServer.LoraProblem(folder, null));
            Assert.Null(ImageServer.LoraProblem(folder, [new LoraUse("MixedCase.safetensors"), new LoraUse("styles/Ink.safetensors")]));

            // Remembered under an old folder (a link inside the folder replaced by the folder itself).
            var gone = ImageServer.LoraProblem(folder, [new LoraUse("shared/MixedCase.safetensors")]);
            Assert.NotNull(gone);
            Assert.Contains("\"MixedCase\"", gone);
            Assert.Contains("shared/MixedCase.safetensors", gone);

            // Windows would find it; the engine matches the name exactly.
            Assert.NotNull(ImageServer.LoraProblem(folder, [new LoraUse("mixedcase.safetensors")]));
            Assert.NotNull(ImageServer.LoraProblem(null, [new LoraUse("MixedCase.safetensors")]));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_Images_line_names_the_ticked_LoRAs_that_are_gone()
    {
        Assert.Equal("The LoRA \"Ink\" is in use but wasn’t found in the LoRA folder. Stop using it to draw.", ImagesPanels.LorasGone(["Ink"]));
        Assert.StartsWith("2 LoRAs in use weren’t found in the LoRA folder (Ink, Pen).", ImagesPanels.LorasGone(["Ink", "Pen"]));
    }
}
