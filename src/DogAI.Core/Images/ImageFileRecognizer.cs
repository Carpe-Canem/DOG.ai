using System.Text.Json;
using System.Text.RegularExpressions;

namespace DogAI.Core.Images;

/// <summary>
/// The header of a .safetensors file: every tensor's name and shape, and the free-text metadata the maker wrote. The file
/// starts with 8 bytes giving the header's length, then the header as JSON; the weights follow and are never read here.
/// </summary>
/// <param name="Types">
/// The tensor types the header names ("F16", "BF16", "I8"…), each once (M35: a repacked Anima file is told by them). Null
/// for a header put together without them.
/// </param>
public sealed record SafetensorsHeader(IReadOnlyDictionary<string, long[]> Tensors, IReadOnlyDictionary<string, string> Metadata,
    IReadOnlySet<string>? Types = null)
{
    /// <summary>Headers above this are refused. A 6.9 GB SDXL checkpoint's header is 1.4 MB.</summary>
    public const long MaxHeaderBytes = 64L << 20;

    /// <summary>Reads the header from the start of <paramref name="stream"/>. Throws <see cref="InvalidDataException"/> when it is not one.</summary>
    public static SafetensorsHeader Read(Stream stream)
    {
        Span<byte> size = stackalloc byte[8];
        stream.ReadExactly(size);
        var length = BitConverter.ToInt64(size);
        if (length is <= 1 or > MaxHeaderBytes) throw new InvalidDataException("This isn’t a safetensors file.");
        var json = new byte[length];
        stream.ReadExactly(json);
        return Parse(json);
    }

    public static SafetensorsHeader Parse(ReadOnlySpan<byte> json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { MaxDepth = 16 }); }
        catch (JsonException) { throw new InvalidDataException("This isn’t a safetensors file."); }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("This isn’t a safetensors file.");
            var tensors = new Dictionary<string, long[]>(StringComparer.Ordinal);
            var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
            var types = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in doc.RootElement.EnumerateObject())
            {
                if (entry.Name == "__metadata__")
                {
                    if (entry.Value.ValueKind != JsonValueKind.Object) continue;
                    foreach (var m in entry.Value.EnumerateObject())
                        metadata[m.Name] = m.Value.ValueKind == JsonValueKind.String ? m.Value.GetString() ?? "" : m.Value.GetRawText();
                    continue;
                }
                var shape = entry.Value.ValueKind == JsonValueKind.Object && entry.Value.TryGetProperty("shape", out var s) && s.ValueKind == JsonValueKind.Array
                    ? s.EnumerateArray().Select(d => d.TryGetInt64(out var n) ? n : -1).ToArray()
                    : [];
                tensors[entry.Name] = shape;
                if (entry.Value.ValueKind == JsonValueKind.Object && entry.Value.TryGetProperty("dtype", out var t) && t.ValueKind == JsonValueKind.String &&
                    t.GetString() is { Length: > 0 and <= 16 } type)
                    types.Add(type);
            }
            return new SafetensorsHeader(tensors, metadata, types);
        }
    }
}

/// <summary>What an image model file is, as far as DOG.ai can use it.</summary>
public enum ImageFileKind
{
    /// <summary>A checkpoint DOG.ai can draw with: an SDXL one, or (M35) an Anima one (<see cref="ImageFamily.Anima"/>).</summary>
    Checkpoint,

    /// <summary>A LoRA: an SDXL one, or (M35) one made for Anima (<see cref="LoraFacts.MadeFor"/>).</summary>
    Lora,

    /// <summary>A separate VAE.</summary>
    Vae,

    /// <summary>A picture enlarger (ESRGAN kind), used by Upscale in the Images section.</summary>
    Upscaler,

    /// <summary>A model file DOG.ai cannot use (another family, or not recognised). Shown, never hidden.</summary>
    Unusable,

    /// <summary>An old pickle format (.ckpt, .pt, .pth, .bin) that can carry program code. Never opened.</summary>
    Refused,
}

/// <summary>What a LoRA's own metadata says about it.</summary>
/// <param name="Triggers">Words found in every one of its training pictures, so probably what calls it up.</param>
/// <param name="CommonTags">The most frequent other training tags.</param>
/// <param name="MadeFor">The family it was trained on, when its metadata or name says. <see cref="ImageFamily.Anima"/> only
/// when its tensors say so (<see cref="AnimaFiles.IsLora"/>): that one decides which checkpoints it may be drawn with (<see cref="LoraKinds"/>).</param>
/// <param name="LyCoris">A LyCORIS kind (LoHa, LoKr) rather than a plain LoRA.</param>
public sealed record LoraFacts(IReadOnlyList<string> Triggers, IReadOnlyList<string> CommonTags, ImageFamily? MadeFor, bool LyCoris);

/// <summary>What DOG.ai made of one file. <see cref="Note"/> says it in plain words.</summary>
/// <param name="Enlarges">For an upscaler: how many times larger it makes a picture, when its header says.</param>
/// <param name="Anima">For an Anima checkpoint: the variant its file name points to (its card's starting numbers).</param>
public sealed record ImageFileVerdict(ImageFileKind Kind, string Note, ImageFamily? Family = null, bool VPrediction = false, LoraFacts? Lora = null,
    int? Enlarges = null, AnimaVariant? Anima = null);

/// <summary>
/// Tells SDXL checkpoints, SDXL LoRAs, VAEs and upscalers apart by the tensor names in a file's header, and guesses the
/// checkpoint family from names (every SDXL checkpoint has the same tensors). Pure: the file reading is in DogAI.Engine.
/// Metadata is untrusted text from whoever made the file: only short, specific fields are used, never shown wholesale.
/// </summary>
public static class ImageFileRecognizer
{
    /// <summary>Old formats that are Python pickles: loading one can run code hidden in it.</summary>
    public static readonly IReadOnlySet<string> RefusedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".ckpt", ".pt", ".pth", ".bin" };

    public const string RefusedNote =
        "DOG.ai doesn’t open old .ckpt-style files, because they can carry program code that runs when the file is opened. Look for a .safetensors version of this one.";

    /// <summary>
    /// True for files the image models folder lists at all: .safetensors, the refused old formats (shown as refused),
    /// and since M35 step 3 .gguf (never drawn with from this folder: listed under Other files with why, <see cref="Gguf"/>).
    /// </summary>
    public static bool IsModelFile(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        return ext.Equals(".safetensors", StringComparison.OrdinalIgnoreCase) || IsGguf(fileName) || RefusedExtensions.Contains(ext);
    }

    public static bool IsGguf(string fileName) => Path.GetExtension(fileName).Equals(".gguf", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What a .gguf file in the image models folder is: never something DOG.ai draws with from there (the owner,
    /// 2026-12-06: safetensors only). An Anima model in that form is told by the same tensor as a safetensors one
    /// (<paramref name="tensors"/>: the file's tensor names with their shapes, in either order of sides); null when the
    /// list could not be read.
    /// </summary>
    public static ImageFileVerdict Gguf(IReadOnlyDictionary<string, long[]>? tensors) =>
        tensors is not null && AnimaFiles.HasSign(tensors)
            ? Unusable("An Anima checkpoint as a GGUF file. DOG.ai draws with Anima checkpoints as .safetensors files only. Look for the .safetensors version.")
            : Unusable("A GGUF file. DOG.ai draws with .safetensors files from this folder, so it leaves this one alone.");

    public static ImageFileVerdict Classify(SafetensorsHeader header, string fileName)
    {
        var keys = header.Tensors.Keys;
        var meta = header.Metadata;
        var names = NameSources(fileName, meta);

        // Anima (M35) first: two of its three layouts start "model.diffusion_model." like an SDXL checkpoint's tensors.
        if (AnimaFiles.Checkpoint(header, fileName) is { } anima) return anima;

        if (keys.Any(k => k.StartsWith("model.diffusion_model.", StringComparison.Ordinal)))
        {
            if (keys.Any(k => k.Contains("double_blocks", StringComparison.Ordinal))) return Unusable("A Flux checkpoint. DOG.ai draws with SDXL checkpoints only for now.");
            if (keys.Any(k => k.Contains("joint_blocks", StringComparison.Ordinal))) return Unusable("A Stable Diffusion 3 checkpoint. DOG.ai draws with SDXL checkpoints only for now.");
            if (keys.Any(k => k.StartsWith("conditioner.embedders.1.", StringComparison.Ordinal)))
            {
                if (header.Tensors.TryGetValue("model.diffusion_model.input_blocks.0.0.weight", out var first) && first.Length > 1 && first[1] != 4)
                    return Unusable("An SDXL inpainting or editing checkpoint. DOG.ai draws pictures from a prompt only for now.");
                var family = GuessFamily(names);
                var vpred = IsVPrediction(header, names);
                return new ImageFileVerdict(ImageFileKind.Checkpoint,
                    $"SDXL checkpoint{(family is { } f ? $", {FamilyNames.Title(f)}" : "")}{(vpred ? ", v-prediction" : "")}",
                    family ?? ImageFamily.Sdxl, vpred);
            }
            if (keys.Any(k => k.StartsWith("cond_stage_model.", StringComparison.Ordinal)))
                return Unusable("A Stable Diffusion 1.5 or 2 checkpoint. DOG.ai draws with SDXL checkpoints only.");
            return Unusable("DOG.ai doesn’t know this kind of checkpoint. It draws with SDXL checkpoints only.");
        }

        if (keys.Any(IsLoraKey))
        {
            if (AnimaFiles.IsLora(header))
            {
                // Told by its tensors alone. Its training tags (kohya's form) feed the chips as an SDXL LoRA's do; ComfyUI's form has none.
                if (keys.Any(k => k.Contains(".hada_", StringComparison.Ordinal) || k.Contains(".lokr_", StringComparison.Ordinal)))
                    return Unusable("An Anima LyCORIS (LoHa or LoKr). DOG.ai hasn’t drawn with this kind yet.");
                return new ImageFileVerdict(ImageFileKind.Lora, "Anima LoRA",
                    ImageFamily.Anima, Lora: new LoraFacts(Triggers(meta), CommonTags(meta), ImageFamily.Anima, false));
            }
            if (keys.Any(k => k.Contains("double_blocks", StringComparison.Ordinal) || k.Contains("single_blocks", StringComparison.Ordinal) ||
                              k.Contains("single_transformer_blocks", StringComparison.Ordinal)))
                return Unusable("A Flux LoRA. DOG.ai uses SDXL LoRAs only for now.");
            var arch = meta.GetValueOrDefault("modelspec.architecture") ?? "";
            var baseVersion = meta.GetValueOrDefault("ss_base_model_version") ?? "";
            var sdxl = keys.Any(k => k.StartsWith("lora_te2_", StringComparison.Ordinal)) ||
                       arch.Contains("stable-diffusion-xl", StringComparison.OrdinalIgnoreCase) ||
                       baseVersion.StartsWith("sdxl", StringComparison.OrdinalIgnoreCase) ||
                       keys.Any(k => k.Contains("transformer_blocks_1", StringComparison.Ordinal) || k.Contains("transformer_blocks.1.", StringComparison.Ordinal));
            if (!sdxl) return Unusable("A LoRA for Stable Diffusion 1.5 or another family. DOG.ai uses SDXL LoRAs only.");
            var lycoris = keys.Any(k => k.Contains(".hada_", StringComparison.Ordinal) || k.Contains(".lokr_", StringComparison.Ordinal));
            var madeFor = GuessFamily(names);
            var facts = new LoraFacts(Triggers(meta), CommonTags(meta), madeFor, lycoris);
            return new ImageFileVerdict(ImageFileKind.Lora,
                $"SDXL {(lycoris ? "LyCORIS" : "LoRA")}{(madeFor is { } m ? $", made for {FamilyNames.Title(m)}" : "")}",
                madeFor, Lora: facts);
        }

        var vaeKey = keys.Contains("decoder.conv_in.weight") ? "decoder.conv_in.weight"
            : keys.Contains("first_stage_model.decoder.conv_in.weight") ? "first_stage_model.decoder.conv_in.weight" : null;
        if (vaeKey is not null && keys.All(k => k.StartsWith("encoder.", StringComparison.Ordinal) || k.StartsWith("decoder.", StringComparison.Ordinal) ||
                                               k.StartsWith("quant_conv.", StringComparison.Ordinal) || k.StartsWith("post_quant_conv.", StringComparison.Ordinal) ||
                                               k.StartsWith("first_stage_model.", StringComparison.Ordinal)))
        {
            var channels = header.Tensors[vaeKey] is { Length: > 1 } shape ? shape[1] : 4;
            return channels == 4
                ? new ImageFileVerdict(ImageFileKind.Vae, "VAE (the part that turns the drawing into a picture)")
                : Unusable("A VAE for Flux or Stable Diffusion 3. DOG.ai uses SDXL VAEs only.");
        }

        if (keys.Contains("conv_first.weight") || (keys.Contains("model.0.weight") && keys.Any(k => k.StartsWith("model.1.sub.", StringComparison.Ordinal))))
        {
            var by = UpscalerScale(header);
            return new ImageFileVerdict(ImageFileKind.Upscaler,
                $"Upscaler (ESRGAN kind{(by is { } n ? $", enlarges ×{n}" : "")}). **Upscale** in **Images** uses it from the top of the upscalers folder.", Enlarges: by);
        }

        // Qwen-Image's VAE (M33) has the shape of Wan 2.1's: conv1, conv2, a 3-D decoder taking 16 channels. It is never an
        // SDXL VAE; DOG.ai uses it only as one of Qwen-Image's files, in that kind's own folder.
        if (PictureKinds.SafetensorsProblem(PictureKinds.QwenImage.File(PictureFileRole.Vae), header) is null)
            return Unusable($"A 16-channel VAE of the Qwen-Image or Wan 2.1 kind, not an SDXL one. DOG.ai uses it only as one of {PictureKinds.QwenImage.Name}’s files, or as Anima’s VAE in the anima folder.");
        if (AnimaFiles.IsTextEncoder(header))
            return Unusable("Anima’s text encoder (Qwen3 0.6B), not a checkpoint. It belongs in the anima folder of the image models folder, beside Anima’s VAE.");
        if (keys.Any(k => k.StartsWith("double_blocks.", StringComparison.Ordinal))) return Unusable("A Flux model. DOG.ai draws with SDXL checkpoints only for now.");
        if (keys.Any(k => k.StartsWith("down_blocks.", StringComparison.Ordinal) || k.StartsWith("text_model.", StringComparison.Ordinal)))
            return Unusable("This is one part of a model in the diffusers layout. DOG.ai requires single-file SDXL checkpoints.");
        return Unusable("DOG.ai can’t tell what this file is.");
    }

    private static ImageFileVerdict Unusable(string note) => new(ImageFileKind.Unusable, note);

    /// <summary>
    /// How many times an ESRGAN file enlarges, told from its first layer: the network always enlarges four times, and
    /// the ×2 and ×1 versions shrink the picture first, which shows as 12 or 48 input channels in place of 3. Null
    /// when the file does not say (the older layout); the engine's answer after enlarging is what counts.
    /// </summary>
    private static int? UpscalerScale(SafetensorsHeader header) =>
        header.Tensors.TryGetValue("conv_first.weight", out var first) && first.Length == 4
            ? first[1] switch { 3 => 4, 12 => 2, 48 => 1, _ => null }
            : null;

    private static bool IsLoraKey(string key) =>
        key.StartsWith("lora_", StringComparison.Ordinal) || key.Contains(".lora_down.", StringComparison.Ordinal) ||
        key.Contains(".lora_A.", StringComparison.Ordinal) || key.Contains(".hada_", StringComparison.Ordinal) || key.Contains(".lokr_", StringComparison.Ordinal);

    /// <summary>The file name and the few metadata fields that name the model, the base it was made from, or its architecture.</summary>
    private static List<string> NameSources(string fileName, IReadOnlyDictionary<string, string> meta)
    {
        var names = new List<string> { Path.GetFileNameWithoutExtension(fileName) };
        foreach (var key in new[] { "modelspec.title", "ss_output_name", "ss_sd_model_name" })
            if (meta.TryGetValue(key, out var value) && value.Length < 300) names.Add(value);
        if (meta.TryGetValue("unified_model_info", out var info) && info.Length < 100_000)
        {
            try
            {
                using var doc = JsonDocument.Parse(info);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("name", out var name) &&
                    name.ValueKind == JsonValueKind.String && name.GetString() is { Length: < 300 } n)
                    names.Add(n);
            }
            catch (JsonException) { }
        }
        return names;
    }

    /// <summary>
    /// Splits a name into lower-case words at separators, case changes and digit boundaries:
    /// "illustrious_novaFurryXL_ilV180A" → illustrious, nova, furry, xl, il, v, 180, a.
    /// </summary>
    public static IReadOnlyList<string> Words(string name) =>
        Regex.Matches(name, "[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+", RegexOptions.None, TimeSpan.FromSeconds(1))
            .Select(m => m.Value.ToLowerInvariant()).ToList();

    /// <summary>The family a name points to, or null. NoobAI comes first: it is built on Illustrious and its files often say both.</summary>
    public static ImageFamily? GuessFamily(IEnumerable<string> names)
    {
        var words = names.SelectMany(Words).ToHashSet();
        bool Any(params string[] options) => options.Any(words.Contains);
        if (words.Any(w => w.StartsWith("noob", StringComparison.Ordinal))) return ImageFamily.NoobAI;
        if (Any("pony", "pdxl")) return ImageFamily.Pony;
        if (Any("illustrious", "illust", "ilxl", "il")) return ImageFamily.Illustrious;
        return null;
    }

    private static bool IsVPrediction(SafetensorsHeader header, IEnumerable<string> names)
    {
        if (header.Tensors.ContainsKey("v_pred")) return true;
        var declared = header.Metadata.GetValueOrDefault("modelspec.prediction_type") ?? "";
        if (declared.Equals("v", StringComparison.OrdinalIgnoreCase) || declared.StartsWith("v_", StringComparison.OrdinalIgnoreCase) ||
            declared.StartsWith("v-", StringComparison.OrdinalIgnoreCase)) return true;
        return names.Any(n => Regex.IsMatch(n, "v[-_ ]?pred", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)));
    }

    /// <summary>Tags in nearly every training picture that say nothing about the subject (counts, plain kinds of figure).</summary>
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "1girl", "1boy", "2girls", "2boys", "3girls", "3boys", "multiple girls", "multiple boys", "solo", "solo focus",
        "furry", "furry female", "furry male", "anthro", "female", "male", "girl", "boy", "looking at viewer",
        "simple background", "white background", "highres", "absurdres", "masterpiece", "best quality", "realistic",
    };

    /// <summary>How often a tag must appear to count as a trigger: in nearly every training picture.</summary>
    private const double TriggerShare = 0.95;

    /// <summary>Training tags with how many pictures carried each, and how many pictures there were, per training folder.</summary>
    private static List<(Dictionary<string, int> Tags, int Pictures)> TagFolders(IReadOnlyDictionary<string, string> meta)
    {
        var result = new List<(Dictionary<string, int>, int)>();
        if (!meta.TryGetValue("ss_tag_frequency", out var json) || json.Length > 20_000_000) return result;
        var pictures = new Dictionary<string, int>(StringComparer.Ordinal);
        if (meta.TryGetValue("ss_dataset_dirs", out var dirs) && dirs.Length < 1_000_000)
        {
            try
            {
                using var d = JsonDocument.Parse(dirs);
                if (d.RootElement.ValueKind == JsonValueKind.Object)
                    foreach (var dir in d.RootElement.EnumerateObject())
                        if (dir.Value.ValueKind == JsonValueKind.Object && dir.Value.TryGetProperty("img_count", out var c) && c.TryGetInt32(out var n) && n > 0)
                            pictures[dir.Name] = n;
            }
            catch (JsonException) { }
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var folder in doc.RootElement.EnumerateObject())
            {
                if (folder.Value.ValueKind != JsonValueKind.Object) continue;
                var tags = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var tag in folder.Value.EnumerateObject())
                {
                    if (!tag.Value.TryGetInt32(out var count) || CleanTag(tag.Name) is not { } clean) continue;
                    tags[clean] = Math.Max(tags.GetValueOrDefault(clean), count);
                }
                if (tags.Count == 0) continue;
                var total = pictures.TryGetValue(folder.Name, out var p) ? p : tags.Values.Max();
                result.Add((tags, total));
            }
        }
        catch (JsonException) { }
        return result;
    }

    /// <summary>
    /// "(yellow highlights:1.2)" → "yellow highlights", "watercolor \(medium\)" → "watercolor (medium)". Only brackets round
    /// the whole tag are weight syntax: a tag's own "(medium)" stays whole (M26 step 3: it lost its last bracket). Null for
    /// empty or overlong tags.
    /// </summary>
    public static string? CleanTag(string raw)
    {
        var tag = Unweighted(raw.Trim().Replace(@"\(", "\u0001").Replace(@"\)", "\u0002"));
        while (tag.Length >= 2 && Closing(tag[0]) is { } close && tag[^1] == close) tag = Unweighted(tag[1..^1]);
        tag = tag.Replace('\u0001', '(').Replace('\u0002', ')').Trim();
        return tag.Length > 80 || !tag.Any(char.IsLetterOrDigit) ? null : tag;

        static char? Closing(char open) => open switch { '(' => ')', '[' => ']', '{' => '}', _ => null };
        static string Unweighted(string t)
        {
            t = t.Trim();
            var colon = t.LastIndexOf(':');
            return colon > 0 && double.TryParse(t[(colon + 1)..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)
                ? t[..colon].Trim() : t;
        }
    }

    /// <summary>The trigger words: those the maker declared, else training tags found in nearly every picture (minus counts and plain kinds of figure).</summary>
    public static IReadOnlyList<string> Triggers(IReadOnlyDictionary<string, string> meta)
    {
        var found = new List<string>();
        if (meta.TryGetValue("modelspec.trigger_phrase", out var phrase) && phrase.Length < 1000)
            found.AddRange(phrase.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        foreach (var (tags, pictures) in TagFolders(meta))
            found.AddRange(tags.Where(t => t.Value >= pictures * TriggerShare && !Generic.Contains(t.Key))
                .OrderByDescending(t => t.Value).Select(t => t.Key));
        return found.Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
    }

    /// <summary>The most frequent training tags that are not triggers, most frequent first.</summary>
    public static IReadOnlyList<string> CommonTags(IReadOnlyDictionary<string, string> meta, int count = 10)
    {
        var triggers = Triggers(meta).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return TagFolders(meta)
            .SelectMany(f => f.Tags)
            .GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Tag: g.Key, Count: g.Sum(t => t.Value)))
            .Where(t => !triggers.Contains(t.Tag))
            .OrderByDescending(t => t.Count).ThenBy(t => t.Tag, StringComparer.Ordinal)
            .Take(count).Select(t => t.Tag).ToList();
    }
}
