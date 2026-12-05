namespace DogAI.Core.Images;

/// <summary>What a file with Anima's sign is, read from its header alone.</summary>
/// <param name="Prefix">What its tensor names start with: "net.", "model.diffusion_model." (ComfyUI's) or nothing.</param>
/// <param name="Blocks">How many transformer blocks it has: 28 is the 2B model DOG.ai draws with, 40 the larger 2.9B variant.</param>
/// <param name="Repacked">A smaller repack (INT8, FP8 and the like): extra keys, or tensors of another type than the full file's.</param>
public sealed record AnimaSign(string Prefix, int Blocks, bool Repacked);

/// <summary>
/// Anima checkpoints (M35). An Anima checkpoint is a diffusion model alone, kept in the checkpoints folder like an SDXL
/// checkpoint and told from one by its own tensors, never by its name, its metadata or its settings card. It is drawn
/// with two files every Anima checkpoint shares, the Qwen3 0.6B text encoder and the Qwen-Image VAE, kept in a folder of
/// their own (<see cref="Folder"/>). To the request it is an SDXL checkpoint (the same body, hires fix and LoRA list
/// included); what differs is how the engine is started, what files it needs, and how its memory is counted.
/// Everything here was measured in M35 step 1 (docs/PLAN.md) on the engine build master-1127.
/// </summary>
public static class AnimaFiles
{
    public const string Name = "Anima";

    /// <summary>The folder of the two shared files inside the image models folder. Not <c>vae</c>: an SDXL screen would offer the VAE there.</summary>
    public const string Folder = "anima";

    /// <summary>The use case of the shared files' download in the downloads list.</summary>
    public const string UseCase = "anima-files";

    /// <summary>
    /// False until M35 step 3: Anima checkpoints and Anima LoRAs are recognised, but no screen offers them yet (the
    /// pickers list every usable checkpoint and LoRA, and the screens that draw are wired for Anima in steps 3 and 4).
    /// Until then such a file is listed under Other files with <see cref="NotYet"/>'s words. Turning it on is not
    /// enough by itself: first every place that picks or draws must ask the file's header, or an Anima file takes an
    /// SDXL path (the engine then refuses in words, <c>ImageServer.Check</c>): each caller of
    /// <c>ImageModelCatalog.ChosenAmong(installed)</c> takes the overload that knows Anima; models are built with
    /// <c>ImageFolders.ModelFor(root, checkpoint, verdict, settings)</c> and rows with <c>Picture.Of(…, verdict, …)</c>
    /// (<c>ImagesTry.ToKeep</c>, <c>PictureTries</c>, the test picture, Upscale); LoRA lists go through
    /// <see cref="LoraKinds.Fitting{T}"/>; <c>BesidePictures</c> counts the three files.
    /// </summary>
    public static bool OnScreens => false;

    /// <summary>True for a recognised Anima checkpoint or Anima LoRA while no screen offers them (<see cref="OnScreens"/>).</summary>
    public static bool HeldBack(ImageFileVerdict verdict) =>
        !OnScreens && verdict is { Kind: ImageFileKind.Checkpoint or ImageFileKind.Lora, Family: ImageFamily.Anima };

    /// <summary>The words beside a held-back file.</summary>
    public static string NotYet(ImageFileKind kind) => kind == ImageFileKind.Lora
        ? "An Anima LoRA. DOG.ai can’t draw with Anima LoRAs yet."
        : "An Anima checkpoint. DOG.ai can’t draw with Anima checkpoints yet.";

    /// <summary>
    /// The Qwen3 0.6B Base text encoder as Anima's makers publish it (Hugging Face, circlestone-labs/Anima; its size and
    /// SHA-256 checked against the downloaded file in M35 step 1). Told by its embedding table: 151,936 tokens, 1,024 wide.
    /// </summary>
    public static PictureKindFile TextEncoder { get; } = new(PictureFileRole.TextEncoder, "qwen_3_06b_base.safetensors", 1_192_135_096,
        "cd2a512003e2f9f3cd3c32a9c3573f820bb28c940f73c57b1ddaa983d9223eba",
        "circlestone-labs/Anima", "split_files/text_encoders/qwen_3_06b_base.safetensors", "Apache 2.0",
        "--llm", [".safetensors"], new PictureFileSign(Tensor: "model.embed_tokens.weight", Shape: [151936, 1024], Prefixes: ["model"]));

    /// <summary>
    /// The Qwen-Image VAE: byte for byte the file Qwen-Image-2512 uses, so its pin is that entry's. Its header names no
    /// model, so only the pinned file counts (its SHA-256 read once per size and date).
    /// </summary>
    public static PictureKindFile Vae => PictureKinds.QwenImage.File(PictureFileRole.Vae);

    /// <summary>The two files every Anima checkpoint is drawn with, in the order the engine is given them.</summary>
    public static IReadOnlyList<PictureKindFile> Shared => [TextEncoder, Vae];

    /// <summary>What the two shared files take, for a memory count made before they are on this PC.</summary>
    public static long SharedBytes => Shared.Sum(f => f.Bytes);

    // ---- Recognition ----

    private const string SignTensor = "llm_adapter.embed.weight";
    private static readonly long[] SignShape = [32128, 1024];
    private static readonly string[] Prefixes = ["net.", "model.diffusion_model.", ""];
    private static readonly HashSet<string> FullTypes = new(StringComparer.OrdinalIgnoreCase) { "BF16", "F16", "F32" };

    /// <summary>The 2B model's block count: what M35 drew with. 40 is the 2.9B variant, never run.</summary>
    public const int Blocks = 28;
    public const int LargerBlocks = 40;

    /// <summary>
    /// Anima's sign in a header, or null. The sign is one tensor, the adapter's token table
    /// (<c>llm_adapter.embed.weight</c>, 32,128 by 1,024), under one of the three prefixes files come with. Plain
    /// Cosmos-Predict2, which Anima is built on, has no adapter at all (its <c>x_embedder</c> is the same as Anima's and
    /// tells nothing).
    /// </summary>
    public static AnimaSign? Read(SafetensorsHeader header)
    {
        foreach (var prefix in Prefixes)
        {
            if (!header.Tensors.TryGetValue(prefix + SignTensor, out var shape) || !shape.SequenceEqual(SignShape)) continue;
            var blocks = new HashSet<string>(StringComparer.Ordinal);
            var start = prefix + "blocks.";
            var repacked = header.Types is { } types && types.Any(t => !FullTypes.Contains(t));
            foreach (var key in header.Tensors.Keys)
            {
                if (key.EndsWith(".comfy_quant", StringComparison.Ordinal) || key.EndsWith(".weight_scale", StringComparison.Ordinal)) repacked = true;
                if (!key.StartsWith(start, StringComparison.Ordinal)) continue;
                var end = key.IndexOf('.', start.Length);
                if (end > start.Length) blocks.Add(key[start.Length..end]);
            }
            return new AnimaSign(prefix, blocks.Count, repacked);
        }
        return null;
    }

    /// <summary>
    /// What a file with Anima's sign is: a checkpoint DOG.ai draws with (the 2B model as its makers ship it), or a file
    /// it lists with why not (the larger variant, a repack: their headers were read in M35 step 1, neither was run).
    /// Null for a file without the sign. Metadata is never read for it.
    /// </summary>
    public static ImageFileVerdict? Checkpoint(SafetensorsHeader header, string fileName)
    {
        if (Read(header) is not { } sign) return null;
        if (sign.Repacked)
            return new ImageFileVerdict(ImageFileKind.Unusable, "A repacked Anima checkpoint (INT8, FP8 or the like). DOG.ai hasn’t drawn with this kind yet. Look for the full .safetensors version.");
        if (sign.Blocks == LargerBlocks)
            return new ImageFileVerdict(ImageFileKind.Unusable, "The larger Anima model (2.9B). DOG.ai hasn’t drawn with this kind yet.");
        if (sign.Blocks != Blocks)
            return new ImageFileVerdict(ImageFileKind.Unusable, "An Anima model of a size DOG.ai doesn’t know. DOG.ai hasn’t drawn with this kind yet.");
        var variant = VariantOf(fileName);
        var note = OnScreens
            ? "Anima checkpoint" + variant switch { AnimaVariant.Turbo => ", Turbo", AnimaVariant.Aesthetic => ", Aesthetic", _ => "" }
            : NotYet(ImageFileKind.Checkpoint);
        return new ImageFileVerdict(ImageFileKind.Checkpoint, note, ImageFamily.Anima, Anima: variant);
    }

    /// <summary>
    /// The variant a file name points to, from its whole words as SDXL families are guessed: "turbo", "aesthetic", else
    /// Base. It only picks the numbers a card starts from; the owner can change every one of them.
    /// </summary>
    public static AnimaVariant VariantOf(string fileName)
    {
        var words = ImageFileRecognizer.Words(Path.GetFileNameWithoutExtension(fileName));
        return words.Contains("turbo") ? AnimaVariant.Turbo : words.Contains("aesthetic") ? AnimaVariant.Aesthetic : AnimaVariant.Base;
    }

    /// <summary>
    /// True for a LoRA made for Anima, told by its tensors (metadata cannot be relied on: ComfyUI's form often has none).
    /// Either a pair on a block's <c>cross_attn.k_proj</c> that reads 1,024 wide and writes 2,048 wide (Anima's text width
    /// into its model width), in kohya's key form (<c>lora_unet_blocks_N_cross_attn_k_proj.lora_down/.lora_up</c>) or
    /// ComfyUI's (<c>diffusion_model.blocks.N.cross_attn.k_proj.lora_A/.lora_B</c>), or any key on the adapter
    /// (<c>llm_adapter</c>). No SDXL LoRA has such names.
    /// </summary>
    public static bool IsLora(SafetensorsHeader header)
    {
        foreach (var (key, shape) in header.Tensors)
        {
            if (key.Contains("llm_adapter", StringComparison.Ordinal)) return true;
            var (down, up) = key.EndsWith(".lora_down.weight", StringComparison.Ordinal) ? (".lora_down.weight", ".lora_up.weight")
                : key.EndsWith(".lora_A.weight", StringComparison.Ordinal) ? (".lora_A.weight", ".lora_B.weight")
                : (null, null);
            if (down is null || shape.Length < 2 || shape[1] != 1024) continue;
            var module = key[..^down.Length];
            if (!(module.EndsWith("cross_attn.k_proj", StringComparison.Ordinal) || module.EndsWith("cross_attn_k_proj", StringComparison.Ordinal))) continue;
            if (!(module.Contains("blocks.", StringComparison.Ordinal) || module.Contains("blocks_", StringComparison.Ordinal))) continue;
            if (header.Tensors.TryGetValue(module + up, out var other) && other.Length >= 1 && other[0] == 2048) return true;
        }
        return false;
    }

    /// <summary>True for Anima's text encoder by its header: Qwen3 0.6B's token table and nothing outside the model.</summary>
    public static bool IsTextEncoder(SafetensorsHeader header) => PictureKinds.SafetensorsProblem(TextEncoder, header) is null;

    // ---- The model the engine loads ----

    /// <summary>
    /// The model for an Anima checkpoint: the diffusion model from the checkpoints folder (<paramref name="checkpoint"/>
    /// is its path inside it), the two shared files from <see cref="Folder"/>, the LoRA folder and the upscalers folder
    /// as for an SDXL checkpoint. The one builder: the engine keeps a running program only for an equal model.
    /// </summary>
    public static ImageModel ModelFor(string imageRoot, string checkpoint) =>
        ModelFor(imageRoot, checkpoint, TextEncoder.FileName, Vae.FileName);

    /// <summary>The same from what a kept picture holds: its text encoder and VAE as paths inside <see cref="Folder"/>.</summary>
    public static ImageModel ModelFor(string imageRoot, string checkpoint, string textEncoder, string vae)
    {
        string Shared(string relative) => Path.Combine(imageRoot, Folder, relative.Replace('/', Path.DirectorySeparatorChar));
        return new ImageModel(
            Path.Combine(imageRoot, ImageFolders.Checkpoints, checkpoint.Replace('/', Path.DirectorySeparatorChar)),
            Path.Combine(imageRoot, ImageFolders.Loras),
            Shared(vae),
            ImagePrediction.Auto,
            Path.Combine(imageRoot, ImageFolders.Upscalers),
            PictureModelKind.Anima,
            Shared(textEncoder));
    }

    /// <summary>
    /// What a picture's memory count takes as the model's size: the three files together (5.63 GB with the pinned
    /// shared files). With SDXL's own rule (<see cref="PictureMemory.Need"/>) that is on the safe side at every size
    /// M35 measured: Small 9.5 GB counted against 7.2 to 8.2 held, Normal 11.1 against 8.3 to 9.1, Fine 16.5 against 11.9.
    /// </summary>
    public static long ModelBytes(long checkpointBytes, long textEncoderBytes, long vaeBytes) =>
        checkpointBytes <= 0 ? 0 : checkpointBytes + (textEncoderBytes > 0 ? textEncoderBytes : TextEncoder.Bytes) + (vaeBytes > 0 ? vaeBytes : Vae.Bytes);

    // ---- What is on this PC ----

    /// <summary>What a look at <see cref="Folder"/> found (the reading is <c>AnimaLibrary.Look</c> in DogAI.Engine).</summary>
    public static AnimaLook LookOf(string? root, IReadOnlyList<PictureKindFileFound> files) => new(root, files);

    /// <summary>What to tell the owner while the shared files are not all here, or null when they are.</summary>
    public static string? Missing(AnimaLook look)
    {
        if (look.Ready) return null;
        var names = look.NotReady.Select(f => f.Role == PictureFileRole.TextEncoder ? "its text encoder" : "its VAE").ToList();
        return look.State == "arriving"
            ? $"Anima’s shared files are still being downloaded ({string.Join(" and ", names)})."
            : $"Anima checkpoints need two shared files, and {(names.Count == 2 ? "neither is" : names[0] + " isn’t")} on this PC yet.";
    }
}

/// <summary>Anima's two shared files as found on this PC.</summary>
public sealed record AnimaLook(string? Root, IReadOnlyList<PictureKindFileFound> Files)
{
    /// <summary>Both there and right: Anima checkpoints can draw.</summary>
    public bool Ready => Files.Count == AnimaFiles.Shared.Count && Files.All(f => f.State == PictureKindFileState.Ready);

    public IReadOnlyList<PictureKindFileFound> NotReady => [.. Files.Where(f => f.State != PictureKindFileState.Ready)];

    /// <summary>The files there that are not the right ones: deleted first, never downloaded over.</summary>
    public IReadOnlyList<PictureKindFileFound> Wrong => [.. Files.Where(f => f.State == PictureKindFileState.Wrong)];

    /// <summary>The files a download (or, for the VAE, a copy from Qwen-Image's folder) would bring.</summary>
    public IReadOnlyList<PictureFileRole> ToGet => [.. Files.Where(f => f.State == PictureKindFileState.Missing).Select(f => f.Role)];

    /// <summary>"ready", "arriving" (a download brings a file), "incomplete" (one there, or a wrong one) or "none".</summary>
    public string State =>
        Ready ? "ready"
        : Files.Any(f => f.State == PictureKindFileState.Arriving) ? "arriving"
        : Files.Any(f => f.State is PictureKindFileState.Ready or PictureKindFileState.Wrong) ? "incomplete"
        : "none";
}

/// <summary>
/// Which LoRAs go with which checkpoints (M35). An Anima LoRA is drawn only with an Anima checkpoint, every other LoRA
/// only with an SDXL one. A hard rule, not a mark: given a LoRA of the other kind, the picture engine fails the whole
/// picture ("no matching model weights", both ways). Both sides are told from the files' own headers
/// (<see cref="ImageFileVerdict"/>), never from a settings card, which the owner can edit.
/// </summary>
public static class LoraKinds
{
    /// <summary>True for an Anima LoRA: what its tensors say (<see cref="AnimaFiles.IsLora"/>).</summary>
    public static bool IsAnima(LoraFacts? lora) => lora?.MadeFor == ImageFamily.Anima;

    /// <summary>True for an Anima checkpoint: what its tensors say.</summary>
    public static bool IsAnima(ImageFileVerdict checkpoint) => checkpoint is { Kind: ImageFileKind.Checkpoint, Family: ImageFamily.Anima };

    /// <summary>True when the LoRA may be drawn with the checkpoint.</summary>
    public static bool Fits(LoraFacts? lora, ImageFileVerdict checkpoint) => IsAnima(lora) == IsAnima(checkpoint);

    /// <summary>The same for a model about to draw, whose kind was taken from its checkpoint's header.</summary>
    public static bool Fits(LoraFacts? lora, PictureModelKind model) => IsAnima(lora) == (model == PictureModelKind.Anima);

    /// <summary>
    /// The LoRAs of a list that fit the checkpoint, in their order, and how many were left out. Every place that builds
    /// a request's LoRA list goes through this (a checkpoint's style LoRAs, a person's Looks LoRA, Images' LoRAs in use).
    /// </summary>
    /// <param name="facts">What a LoRA's file says, by the item; null for a file that is not there (it is kept: the engine's own check names it).</param>
    public static (IReadOnlyList<T> Kept, int LeftOut) Fitting<T>(IEnumerable<T> loras, Func<T, LoraFacts?> facts, ImageFileVerdict checkpoint)
    {
        var kept = new List<T>();
        var left = 0;
        foreach (var lora in loras)
        {
            if (Fits(facts(lora), checkpoint)) kept.Add(lora);
            else left++;
        }
        return (kept, left);
    }

    /// <summary>What a LoRA was made for, in the words the maker's line uses: "Anima checkpoints" or "SDXL checkpoints".</summary>
    public static string MadeForName(LoraFacts? lora) => IsAnima(lora) ? "Anima checkpoints" : "SDXL checkpoints";

    /// <summary>Why a LoRA cannot be drawn with a checkpoint of the other kind; a file that is not an Anima LoRA may be anything, so it is only said not to be one.</summary>
    public static string OtherKind(LoraFacts? lora) => IsAnima(lora) ? "was made for Anima checkpoints" : "wasn’t made for Anima checkpoints";

    /// <summary>The line for LoRAs left out of a picture because they were made for the other kind of checkpoint.</summary>
    /// <param name="name">The one LoRA's name as shown (a value from outside: fill it in through <c>ScreenNames.Value</c> where the line is marked up), or null for several.</param>
    public static string LeftOutLine(int count, string? name, LoraFacts? lora) => count switch
    {
        <= 0 => "",
        1 when name is not null => $"{name} was made for {MadeForName(lora)}, so it isn’t used with this one.",
        1 => "One LoRA was made for the other kind of checkpoint, so it isn’t used with this one.",
        _ => $"{count} LoRAs were made for the other kind of checkpoint, so they aren’t used with this one.",
    };
}
