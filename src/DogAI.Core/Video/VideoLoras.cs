using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Core.Video;

/// <summary>
/// The rules for the LoRA list of a clip's request (M37), and how a kept clip writes it down. A LoRA is known by its
/// path inside the video LoRA folder, never a full path; nothing here opens a file.
/// </summary>
public static class VideoLoras
{
    public const string Extension = ".safetensors";

    /// <summary>The most LoRA files one clip is made with. The M37 trial applied three at once (a pair and a third on both experts).</summary>
    public const int MaxFiles = 4;

    /// <summary>The trial tried 0.6 to 1.0. More is the owner's to try; twice is where any LoRA stops making sense.</summary>
    public const double MaxStrength = 2;

    /// <summary>What is wrong with a request's LoRA list for this model, in plain words, or nothing.</summary>
    public static IReadOnlyList<string> Problems(IReadOnlyList<VideoLora>? loras, VideoModelKind kind)
    {
        if (loras is null || loras.Count == 0) return [];
        var problems = new List<string>();
        if (loras.Count > MaxFiles) problems.Add($"A video takes at most {MaxFiles} LoRA files.");
        var twoExperts = VideoKinds.TwoExperts(kind);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var lora in loras)
        {
            if (!ImageRequest.IsSafeRelativePath(lora.Path) || !lora.Path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            {
                // Never the path as given: one that is refused here may be a full path.
                problems.Add("A LoRA must be a .safetensors file named by its path inside the video LoRA folder.");
                continue;
            }
            if (double.IsNaN(lora.Strength) || lora.Strength <= 0 || lora.Strength > MaxStrength)
                problems.Add($"A LoRA’s strength must be above 0 and at most {MaxStrength:0}.");
            if (!Enum.IsDefined(lora.Role) || (!twoExperts && lora.Role != VideoLoraRole.Both))
                problems.Add("Only a video model with two experts takes a LoRA for one of them.");
            if (!seen.Add(ImageModelCatalog.Normalise(lora.Path))) problems.Add("A LoRA file is in the list twice.");
        }
        return problems;
    }

    /// <summary>
    /// The request's own list, entry by entry: a file for both experts is sent twice, the high-noise expert first.
    /// A one-model kind's entries all say the low-noise stage, the only one it has.
    /// </summary>
    public static IEnumerable<(string Path, double Multiplier, bool HighNoise)> Entries(IReadOnlyList<VideoLora>? loras, VideoModelKind kind)
    {
        var twoExperts = VideoKinds.TwoExperts(kind);
        foreach (var lora in loras ?? [])
        {
            var path = ImageModelCatalog.Normalise(lora.Path);
            if (twoExperts && lora.Role is VideoLoraRole.Both or VideoLoraRole.High) yield return (path, lora.Strength, true);
            if (!twoExperts || lora.Role is VideoLoraRole.Both or VideoLoraRole.Low) yield return (path, lora.Strength, false);
        }
    }

    private sealed record Kept(string? Path, double Strength, string? Role);

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>How a kept clip writes its LoRAs down (paths inside the folder, strength, role by name); null for none.</summary>
    public static string? ToJson(IReadOnlyList<VideoLora>? loras) => loras is not { Count: > 0 }
        ? null
        : JsonSerializer.Serialize(loras.Select(l => new Kept(ImageModelCatalog.Normalise(l.Path), l.Strength, l.Role.ToString())), Json);

    /// <summary>
    /// A kept clip's LoRAs read back. Never throws: text that is not such a list gives null, and <paramref name="damaged"/>
    /// says so (the clip then cannot be made again as it was, which <see cref="Clip.Problems"/> says).
    /// </summary>
    public static IReadOnlyList<VideoLora>? Read(string? json, out bool damaged)
    {
        damaged = false;
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var kept = JsonSerializer.Deserialize<List<Kept>>(json, Json);
            if (kept is null || kept.Count == 0) return null;
            var list = new List<VideoLora>();
            foreach (var k in kept)
            {
                if (k?.Path is null || !Enum.TryParse<VideoLoraRole>(k.Role ?? nameof(VideoLoraRole.Both), out var role) || !Enum.IsDefined(role))
                {
                    damaged = true;
                    return null;
                }
                list.Add(new VideoLora(k.Path, k.Strength, role));
            }
            return list;
        }
        catch (JsonException)
        {
            damaged = true;
            return null;
        }
    }

    public static IReadOnlyList<VideoLora>? Read(string? json) => Read(json, out _);
}

/// <summary>What a file in the video LoRA folder is for, by its header (M37).</summary>
public enum VideoLoraKind
{
    /// <summary>Not a LoRA DOG.ai's video models take; the note says why.</summary>
    Unusable,

    /// <summary>
    /// For a Wan 14B model: 5,120 wide, 40 blocks. A Wan 2.2 A14B LoRA and a Wan 2.1 14B text-to-video LoRA have the
    /// same shapes; no header tells them apart, and nothing says which expert it was made for.
    /// </summary>
    Wan14B,

    /// <summary>Made for Wan 2.1 I2V 14B: the same, with the image attention only that model has. Wan 2.2 applies it in part.</summary>
    Wan21I2v,

    /// <summary>For Wan 2.2 TI2V-5B: 3,072 wide, 30 blocks.</summary>
    Wan5B,

    /// <summary>
    /// For LTX-2 and LTX-2.3 (M38; added last): 48 transformer blocks 4,096 wide, with or without the 2,048-wide sound
    /// branches. Applied whole by LTX-2.3 either way (the trial: 2,688 of 2,688 tensors and 960 of 960).
    /// </summary>
    Ltx,
}

/// <summary>What a video LoRA file is and a line about it for the owner.</summary>
/// <param name="Rank">Its rank (the small side of its matrices), or 0.</param>
/// <param name="Tensors">How many tensors it holds.</param>
public sealed record VideoLoraVerdict(VideoLoraKind Kind, string Note, int Rank = 0, int Tensors = 0)
{
    public bool Usable => Kind != VideoLoraKind.Unusable;
}

/// <summary>Which model a video LoRA goes with, and the words for it.</summary>
public static class VideoLoraKinds
{
    /// <summary>True when the LoRA may be applied to the model. A LoRA of the other model's shapes fails the whole clip in the engine, so it is never sent.</summary>
    public static bool Fits(VideoLoraKind lora, VideoModelKind model) => model switch
    {
        VideoModelKind.Wan22I2vA14B => lora is VideoLoraKind.Wan14B or VideoLoraKind.Wan21I2v,
        VideoModelKind.Wan22Ti2v5B => lora == VideoLoraKind.Wan5B,
        VideoModelKind.Ltx23 => lora == VideoLoraKind.Ltx,
        _ => false,
    };

    /// <summary>The model a LoRA of this kind is used with, or null for one that is not usable.</summary>
    public static VideoModelKind? ModelOf(VideoLoraKind lora) => lora switch
    {
        VideoLoraKind.Wan14B or VideoLoraKind.Wan21I2v => VideoModelKind.Wan22I2vA14B,
        VideoLoraKind.Wan5B => VideoModelKind.Wan22Ti2v5B,
        VideoLoraKind.Ltx => VideoModelKind.Ltx23,
        _ => null,
    };

    /// <summary>The line that is always visible beside a LoRA made for Wan 2.1 I2V (the owner's decision, 2026-12-10): a warning, never behind an ⓘ.</summary>
    public const string AppliedInPart = "This LoRA was made for Wan 2.1 I2V 14B. Wan 2.2 applies only part of it, so it may do less than it was made to.";

    /// <summary>Why a LoRA is left out of a clip made with another model.</summary>
    public static string OtherModel(VideoLoraKind lora, VideoModelKind model) => lora == VideoLoraKind.Unusable
        ? "isn’t a LoRA a video model can use"
        : $"was made for {lora switch { VideoLoraKind.Wan5B => VideoDownloads.Title, VideoLoraKind.Ltx => "LTX-2", _ => "a Wan 14B model" }}, not for {VideoKinds.TitleOf(model)}";
}

/// <summary>
/// Tells what a file in the video LoRA folder is for from its tensors' names and shapes alone (M37): these files
/// carry no metadata that says. Both spellings are read: <c>diffusion_model.blocks.N.self_attn.q.lora_A.weight</c>
/// (ComfyUI) and <c>lora_unet_blocks_N_self_attn_q.lora_down.weight</c> (kohya). Pure: the Engine opens the file.
/// </summary>
public static partial class VideoLoraRecognizer
{
    public static VideoLoraVerdict Classify(SafetensorsHeader header)
    {
        var tensors = header.Tensors;
        if (tensors.Count == 0) return new(VideoLoraKind.Unusable, "This file holds no weights.");
        if (tensors.Keys.Any(k => k.Contains("lokr_", StringComparison.Ordinal) || k.Contains("hada_", StringComparison.Ordinal)))
            return new(VideoLoraKind.Unusable, "A LoKr or LoHa file. DOG.ai hasn’t tried that kind with a video model.", 0, tensors.Count);

        // LTX first (M38): its keys hold "transformer_blocks.N.", which the Wan pattern below would also take.
        if (Ltx(tensors) is { } ltx) return ltx;

        long width = 0;
        var rank = 0;
        var blocks = -1;
        var imageAttention = false;
        var pieces = 0;
        foreach (var (name, shape) in tensors)
        {
            var m = BlockKey().Match(name);
            if (!m.Success)
            {
                // Wan 2.1's image-to-video model alone has an image embedding.
                if (name.Contains("img_emb", StringComparison.Ordinal) && name.Contains("lora", StringComparison.OrdinalIgnoreCase)) imageAttention = true;
                continue;
            }
            pieces++;
            blocks = Math.Max(blocks, int.Parse(m.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture));
            var module = m.Groups[2].Value.Replace('_', '.');
            if (module.Contains("k.img", StringComparison.Ordinal) || module.Contains("v.img", StringComparison.Ordinal)) imageAttention = true;
            // The matrix that reads the model's own width: the "down" (A) side of self-attention's query.
            if (module is "self.attn.q" && m.Groups[3].Value is "lora_A" or "lora_down" && shape.Length == 2)
            {
                rank = (int)Math.Min(shape[0], int.MaxValue);
                width = shape[1];
            }
        }
        if (pieces == 0) return new(VideoLoraKind.Unusable, "Not a LoRA for a Wan video model.", 0, tensors.Count);
        if (width == 0) return new(VideoLoraKind.Unusable, "A LoRA whose size DOG.ai can’t read (it has nothing for the model’s self-attention).", 0, tensors.Count);
        var count = blocks + 1;
        if (width == VideoFileRecognizer.Wan14BWidth && count <= VideoFileRecognizer.Wan14BBlocks)
        {
            return imageAttention
                ? new(VideoLoraKind.Wan21I2v, "Made for Wan 2.1 I2V 14B. Wan 2.2 I2V 14B applies it in part.", rank, tensors.Count)
                : new(VideoLoraKind.Wan14B, "For a Wan 14B model. Used with Wan 2.2 I2V 14B.", rank, tensors.Count);
        }
        if (width == VideoFileRecognizer.Wan5BWidth && count <= Wan5BBlocks)
            return new(VideoLoraKind.Wan5B, "For Wan 2.2 TI2V-5B.", rank, tensors.Count);
        return new(VideoLoraKind.Unusable, $"A LoRA for a model {width:N0} wide with {count} blocks. DOG.ai’s video models are 5,120 wide with 40 blocks and 3,072 wide with 30.", rank, tensors.Count);
    }

    /// <summary>The 5B model's blocks.</summary>
    public const int Wan5BBlocks = 30;

    /// <summary>
    /// An LTX LoRA (M38), or null for a file that is not one: every block key is "transformer_blocks.N." (ComfyUI's
    /// <c>diffusion_model.transformer_blocks.N.attn1.to_q.lora_A.weight</c>, or kohya's
    /// <c>lora_unet_transformer_blocks_N_attn1_to_q.lora_down.weight</c>), and its first self-attention reads 4,096
    /// wide. More than 48 blocks or another width is another model's LoRA, said so.
    /// </summary>
    private static VideoLoraVerdict? Ltx(IReadOnlyDictionary<string, long[]> tensors)
    {
        long width = 0;
        var rank = 0;
        var blocks = -1;
        var pieces = 0;
        foreach (var (name, shape) in tensors)
        {
            var m = LtxBlockKey().Match(name);
            if (!m.Success) continue;
            pieces++;
            blocks = Math.Max(blocks, int.Parse(m.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture));
            var module = m.Groups[2].Value.Replace('_', '.');
            if (module is "attn1.to.q" && m.Groups[3].Value is "lora_A" or "lora_down" && shape.Length == 2)
            {
                rank = (int)Math.Min(shape[0], int.MaxValue);
                width = shape[1];
            }
        }
        // Only a file whose every LoRA key is an LTX block key is taken for one (a Wan file has none).
        if (pieces == 0 || tensors.Keys.Any(k => k.Contains(".lora", StringComparison.Ordinal) && !LtxBlockKey().IsMatch(k))) return null;
        var count = blocks + 1;
        if (width == LtxCheckpoints.Width && count <= LtxCheckpoints.Blocks)
            return new(VideoLoraKind.Ltx, "For LTX-2.3 (made for LTX-2).", rank, tensors.Count);
        return new(VideoLoraKind.Unusable, $"A LoRA for a model {width:N0} wide with {count} blocks. LTX-2.3 is {LtxCheckpoints.Width:N0} wide with {LtxCheckpoints.Blocks} blocks.", rank, tensors.Count);
    }

    [GeneratedRegex(@"(?:^|[._])blocks[._](\d{1,3})[._](.+?)\.(lora_A|lora_B|lora_down|lora_up)\.weight$", RegexOptions.CultureInvariant)]
    private static partial Regex BlockKey();

    [GeneratedRegex(@"^(?:diffusion_model\.|lora_unet_)?transformer_blocks[._](\d{1,3})[._](.+?)\.(lora_A|lora_B|lora_down|lora_up)\.weight$", RegexOptions.CultureInvariant)]
    private static partial Regex LtxBlockKey();
}

/// <summary>
/// High and low by the file's name (M37; the owner's decision, 2026-12-10): nothing in a Wan 2.2 LoRA's header says
/// which expert it was made for, and a swapped pair is applied without a word and gives another clip. So the whole
/// words "high" and "low" in the name decide (also "highnoise", "high_noise", "lownoise", "low_noise"), two files
/// whose names differ only by them are one LoRA with one strength, and a file with neither word goes to both experts.
/// The owner can change each (<see cref="VideoLoraNote"/>).
/// </summary>
public static partial class VideoLoraPairs
{
    /// <summary>Which expert the file's name says: High or Low for a name with one of the words, Both for neither (or for both, which says nothing).</summary>
    public static VideoLoraRole RoleOf(string path)
    {
        var (role, _) = Parse(path);
        return role;
    }

    /// <summary>
    /// What two files of a pair share: the name with its high or low word taken out, with its folder, in small
    /// letters. Null for a name that says neither.
    /// </summary>
    public static string? Key(string path)
    {
        var (role, key) = Parse(path);
        return role == VideoLoraRole.Both ? null : key;
    }

    /// <summary>
    /// What a pair is called when the owner gave it no name (M37 step 3): the high-noise file's name as written,
    /// without its folder, its ending and its high or low word ("Kestrel-HighNoise.safetensors" is "Kestrel"). A
    /// name that is nothing but that word stays as it is.
    /// </summary>
    public static string SharedName(string path)
    {
        var name = LoraNotes.FileName(path);
        if (name.EndsWith(VideoLoras.Extension, StringComparison.OrdinalIgnoreCase)) name = name[..^VideoLoras.Extension.Length];
        var words = Word().Matches(name);
        var kept = new System.Text.StringBuilder();
        var at = 0;
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i].Value.ToLowerInvariant();
            if (w is not ("high" or "highnoise" or "low" or "lownoise")) continue;
            var start = words[i].Index;
            // "high_noise", "HighNoise": the word after belongs to it.
            if (w.Length <= 4 && i + 1 < words.Count && words[i + 1].Value.Equals("noise", StringComparison.OrdinalIgnoreCase)) i++;
            kept.Append(name, at, start - at);
            at = words[i].Index + words[i].Length;
            // One separator goes with the word when it stood between two.
            if (kept.Length > 0 && IsSeparator(kept[^1]) && at < name.Length && IsSeparator(name[at])) at++;
        }
        kept.Append(name, at, name.Length - at);
        var shared = kept.ToString().Trim(' ', '_', '-', '.');
        return shared.Length == 0 ? name : shared;
    }

    private static bool IsSeparator(char c) => c is ' ' or '_' or '-' or '.';

    private static (VideoLoraRole Role, string Key) Parse(string path)
    {
        var normal = ImageModelCatalog.Normalise(path);
        var cut = normal.LastIndexOf('/');
        var folder = cut < 0 ? "" : normal[..(cut + 1)].ToLowerInvariant();
        var name = normal[(cut + 1)..];
        if (name.EndsWith(VideoLoras.Extension, StringComparison.OrdinalIgnoreCase)) name = name[..^VideoLoras.Extension.Length];
        var words = Word().Matches(name).Select(m => m.Value.ToLowerInvariant()).ToList();
        bool high = false, low = false;
        var rest = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i];
            var isHigh = w is "high" or "highnoise";
            var isLow = w is "low" or "lownoise";
            if (!isHigh && !isLow)
            {
                rest.Add(w);
                continue;
            }
            high |= isHigh;
            low |= isLow;
            // "high_noise", "HighNoise": the word after belongs to it.
            if (w.Length <= 4 && i + 1 < words.Count && words[i + 1] == "noise") i++;
        }
        var role = high == low ? VideoLoraRole.Both : high ? VideoLoraRole.High : VideoLoraRole.Low;
        return (role, folder + string.Join('_', rest));
    }

    /// <summary>
    /// The files as the owner sees them: each pair as one item, every other file by itself. A file's role is the
    /// owner's when set, else its name's; its partner the owner's when set, else the one file in the same folder
    /// whose name differs only by the role word. Files of different kinds never pair. In the files' order.
    /// </summary>
    public static IReadOnlyList<VideoLoraItem> Match(IReadOnlyList<VideoLoraFile> files, Func<string, VideoLoraNote>? notes = null)
    {
        notes ??= _ => VideoLoraNote.None;
        var usable = files.Where(f => f.Verdict.Usable).ToList();
        var byPath = usable.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        // A model with one stage (the 5B) has no experts: its LoRAs are never halves of a pair, whatever their names
        // say (two 5B files named "…high" and "…low" are two LoRAs, each sent whole).
        VideoLoraRole RoleFor(VideoLoraFile f) => !TwoExperts(f.Verdict.Kind) ? VideoLoraRole.Both : notes(f.Path).Role ?? RoleOf(f.Path);

        // By name: a key that exactly one high file and one low file of one kind share.
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in usable.Where(f => RoleFor(f) != VideoLoraRole.Both && Key(f.Path) is not null).GroupBy(f => (Key(f.Path)!, f.Verdict.Kind)))
        {
            var highs = group.Where(f => RoleFor(f) == VideoLoraRole.High).ToList();
            var lows = group.Where(f => RoleFor(f) == VideoLoraRole.Low).ToList();
            if (highs.Count != 1 || lows.Count != 1) continue;
            named[highs[0].Path] = lows[0].Path;
            named[lows[0].Path] = highs[0].Path;
        }

        VideoLoraFile? PartnerOf(VideoLoraFile f)
        {
            var note = notes(f.Path);
            if (note.Partner == VideoLoraNote.NoPartner || RoleFor(f) == VideoLoraRole.Both) return null;
            var path = note.Partner is { } chosen ? ImageModelCatalog.Normalise(chosen) : named.GetValueOrDefault(f.Path);
            if (path is null || !byPath.TryGetValue(path, out var other) || other == f) return null;
            // A pair is one for each expert, of one kind.
            return other.Verdict.Kind == f.Verdict.Kind && RoleFor(other) != VideoLoraRole.Both && RoleFor(other) != RoleFor(f) ? other : null;
        }

        var items = new List<VideoLoraItem>();
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in usable)
        {
            if (!done.Add(file.Path)) continue;
            // Both must agree: a partner the owner gave to another file is not taken from it.
            if (PartnerOf(file) is { } partner && !done.Contains(partner.Path) && PartnerOf(partner) == file)
            {
                done.Add(partner.Path);
                var (high, low) = RoleFor(file) == VideoLoraRole.High ? (file, partner) : (partner, file);
                items.Add(new VideoLoraItem(high, low, VideoLoraRole.Both));
            }
            else
            {
                items.Add(new VideoLoraItem(file, null, RoleFor(file)));
            }
        }
        return items;
    }

    /// <summary>True for a LoRA of a model with two experts (high and low noise), the only kind that comes in pairs.</summary>
    public static bool TwoExperts(VideoLoraKind kind) => VideoLoraKinds.ModelOf(kind) is { } model && VideoKinds.TwoExperts(model);

    // Runs of letters or of digits, a capital starting a new word ("HighNoise" is two).
    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Word();
}

/// <summary>A file in the video LoRA folder as found (the Engine's <c>VideoLoraLibrary</c>).</summary>
/// <param name="Path">Its path inside the LoRA folder, with forward slashes.</param>
public sealed record VideoLoraFile(string Path, string FullPath, long Size, DateTime Written, VideoLoraVerdict Verdict);

/// <summary>
/// One LoRA as the owner sees and chooses it (M37): a pair of files (one for each expert) or one file.
/// </summary>
/// <param name="File">The file; for a pair, the high-noise one.</param>
/// <param name="Low">A pair's low-noise file; null for a file by itself.</param>
/// <param name="Role">For a file by itself, which expert it goes to. A pair covers both.</param>
public sealed record VideoLoraItem(VideoLoraFile File, VideoLoraFile? Low, VideoLoraRole Role)
{
    public bool IsPair => Low is not null;

    /// <summary>What the item is known by: its (high-noise) file's path.</summary>
    public string Path => File.Path;

    public VideoLoraKind Kind => File.Verdict.Kind;

    /// <summary>
    /// True for one file of a pair whose other half is not there: a file for the high-noise expert alone (or the
    /// low-noise one alone). It is applied to that expert only, and the screen says the other half is missing.
    /// </summary>
    public bool HalfOnly => !IsPair && Role != VideoLoraRole.Both;

    /// <summary>The request's entries for this LoRA at one strength: a pair's two files, each to its expert.</summary>
    public IReadOnlyList<VideoLora> ToRequest(double strength, VideoModelKind model)
    {
        var twoExperts = VideoKinds.TwoExperts(model);
        if (Low is not null && twoExperts) return [new(File.Path, strength, VideoLoraRole.High), new(Low.Path, strength, VideoLoraRole.Low)];
        return [new(File.Path, strength, twoExperts ? Role : VideoLoraRole.Both)];
    }
}

/// <summary>
/// What is kept about a video LoRA file beside the file (M37), by its path inside the folder: never in a request, a
/// prompt or the log. As picture LoRAs' notes (M25), with what a video LoRA needs more.
/// </summary>
/// <param name="Name">The owner's own name, or null for the file name.</param>
/// <param name="Group">The owner's group label, or null for the folder's.</param>
/// <param name="Role">Which expert the owner says the file is for; null follows its name (<see cref="VideoLoraPairs.RoleOf"/>).</param>
/// <param name="Partner">The other file of its pair as the owner chose it (a path inside the folder), <see cref="NoPartner"/> for "by itself", or null to follow the names.</param>
/// <param name="Words">Trigger words the owner typed (these files carry none), one line.</param>
/// <param name="Strength">The strength it starts at when taken; null is 1.</param>
public sealed record VideoLoraNote(string? Name = null, bool Starred = false, string? Group = null, VideoLoraRole? Role = null,
    string? Partner = null, string? Words = null, double? Strength = null, DateTime? UsedAt = null)
{
    public static VideoLoraNote None { get; } = new();

    /// <summary>The partner that says "this file is by itself", whatever its name.</summary>
    public const string NoPartner = "-";

    [JsonIgnore]
    public bool IsEmpty => this == None;
}

/// <summary>The settings document video LoRA notes are kept in.</summary>
public sealed class VideoLoraDocument
{
    public Dictionary<string, VideoLoraNote> Notes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The owner's notes on video LoRAs (M37): one settings document, <c>video-loras</c>, keyed by each file's path inside
/// the LoRA folder (so a moved models folder needs nothing rewritten). Loaded at start. Nothing here is ever sent to
/// an engine or written to the log.
/// </summary>
public sealed class VideoLoraCatalog(IDocumentStore? documents = null)
{
    public const string Key = "video-loras";

    public const int MaxWords = 300;

    private VideoLoraDocument _doc = new();

    /// <summary>Raised when any note changes.</summary>
    public event Action? Changed;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (documents is null) return;
        var read = await documents.LoadAsync<VideoLoraDocument>(Key, ct);
        var clean = new VideoLoraDocument();
        // Read defensively: only paths that cannot leave the folder, each value as this class would have written it.
        foreach (var (path, note) in read?.Notes ?? [])
        {
            var key = ImageModelCatalog.Normalise(path);
            if (note is null || !ImageRequest.IsSafeRelativePath(key)) continue;
            var kept = Clean(note);
            if (!kept.IsEmpty) clean.Notes[key] = kept;
        }
        _doc = clean;
        Changed?.Invoke();
    }

    private static VideoLoraNote Clean(VideoLoraNote note) => new(
        LoraNotes.Clean(note.Name) is { Length: <= LoraNotes.MaxName } name ? name : null,
        note.Starred,
        LoraNotes.Clean(note.Group) is { Length: <= LoraNotes.MaxGroup } group ? group : null,
        note.Role is { } role && Enum.IsDefined(role) ? role : null,
        note.Partner == VideoLoraNote.NoPartner ? VideoLoraNote.NoPartner
            : note.Partner is { } partner && ImageRequest.IsSafeRelativePath(ImageModelCatalog.Normalise(partner)) ? ImageModelCatalog.Normalise(partner) : null,
        LoraNotes.Clean(note.Words) is { Length: <= MaxWords } words ? words : null,
        note.Strength is { } s && !double.IsNaN(s) && s > 0 && s <= VideoLoras.MaxStrength ? s : null,
        note.UsedAt);

    public VideoLoraNote NoteFor(string lora) => _doc.Notes.TryGetValue(ImageModelCatalog.Normalise(lora), out var note) ? note : VideoLoraNote.None;

    /// <summary>What a LoRA is called on screen: the owner's name, else its file name.</summary>
    public string NameOf(string lora) => NoteFor(lora).Name ?? LoraNotes.FileName(lora);

    public string? GroupOf(string lora) => NoteFor(lora).Group ?? LoraNotes.FolderGroup(lora);

    /// <summary>The strength a LoRA starts at when it is taken.</summary>
    public double StrengthOf(string lora) => NoteFor(lora).Strength ?? 1;

    /// <summary>The group labels the owner has given, each once (first spelling kept), by name.</summary>
    public IReadOnlyList<string> OwnGroups =>
        _doc.Notes.Values.Select(n => n.Group).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// A LoRA's note as the owner sees it (M37 step 3). A pair is one LoRA: its name, star, group, words and strength
    /// are written on both files (<see cref="SetItemAsync"/>), so they stay with it when a file's role is changed and
    /// the pair is listed by its other file. Read back, whichever file has a value gives it, the high-noise file first.
    /// Role and partner are each file's own and are not in this note.
    /// </summary>
    public VideoLoraNote NoteFor(VideoLoraItem item)
    {
        var a = NoteFor(item.File.Path);
        if (item.Low is null) return a with { Role = null, Partner = null };
        var b = NoteFor(item.Low.Path);
        return new VideoLoraNote(a.Name ?? b.Name, a.Starred || b.Starred, a.Group ?? b.Group, null, null, a.Words ?? b.Words, a.Strength ?? b.Strength,
            a.UsedAt is { } x && b.UsedAt is { } y ? (x > y ? x : y) : a.UsedAt ?? b.UsedAt);
    }

    /// <summary>What a LoRA (a pair or one file) is called on screen: the owner's name, else its (high-noise) file's name.</summary>
    public string NameOf(VideoLoraItem item) => NoteFor(item).Name ?? FileNameOf(item);

    /// <summary>What a LoRA is called without a name of the owner's: its file's name, and for a pair the name its two files share.</summary>
    public static string FileNameOf(VideoLoraItem item) => item.IsPair ? VideoLoraPairs.SharedName(item.Path) : LoraNotes.FileName(item.Path);

    public string? GroupOf(VideoLoraItem item) => NoteFor(item).Group ?? LoraNotes.FolderGroup(item.Path);

    /// <summary>What is wrong with what the owner typed for a LoRA, in words, or null. Asked before <see cref="SetItemAsync"/>.</summary>
    public static string? ItemProblem(string? name, string? group, string? words, double? strength) =>
        LoraNotes.NameProblem(name) ?? LoraNotes.GroupProblem(group)
        ?? (LoraNotes.Clean(words) is { Length: > MaxWords } ? $"A LoRA’s words can be at most {MaxWords} characters." : null)
        ?? (strength is { } s && (double.IsNaN(s) || s <= 0 || s > VideoLoras.MaxStrength) ? $"A LoRA’s strength must be above 0 and at most {VideoLoras.MaxStrength:0}." : null);

    /// <summary>
    /// The owner's own name, group, words and strength for a LoRA, written on each of its files in one save. An
    /// existing group label's spelling wins over case, as for picture LoRAs.
    /// </summary>
    /// <exception cref="InvalidOperationException"><see cref="ItemProblem"/>'s words, or a file outside the LoRA folder.</exception>
    public async Task SetItemAsync(VideoLoraItem item, string? name, string? group, string? words, double? strength, CancellationToken ct = default)
    {
        if (ItemProblem(name, group, words, strength) is { } problem) throw new InvalidOperationException(problem);
        var label = LoraNotes.Clean(group);
        if (label is not null) label = OwnGroups.FirstOrDefault(g => string.Equals(g, label, StringComparison.OrdinalIgnoreCase)) ?? label;
        var changed = false;
        foreach (var path in PathsOf(item))
            changed |= Note(Safe(path), n => n with { Name = LoraNotes.Clean(name), Group = label, Words = LoraNotes.Clean(words), Strength = strength == 1 ? null : strength });
        if (changed) await PersistAsync(ct);
    }

    /// <summary>The star of a LoRA, on each of its files.</summary>
    public async Task SetStarAsync(VideoLoraItem item, bool starred, CancellationToken ct = default)
    {
        var changed = false;
        foreach (var path in PathsOf(item)) changed |= Note(Safe(path), n => n with { Starred = starred });
        if (changed) await PersistAsync(ct);
    }

    private static IEnumerable<string> PathsOf(VideoLoraItem item) => item.Low is null ? [item.File.Path] : [item.File.Path, item.Low.Path];

    /// <summary>The owner's words for a LoRA, as pieces (split at commas), for chips; none when nothing was typed.</summary>
    public IReadOnlyList<string> WordsOf(string lora) =>
        (NoteFor(lora).Words ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <exception cref="InvalidOperationException">Longer than a LoRA's name may be, or not a file inside the LoRA folder.</exception>
    public Task SetNameAsync(string lora, string? name, CancellationToken ct = default) =>
        LoraNotes.NameProblem(name) is { } problem ? throw new InvalidOperationException(problem) : ChangeAsync(lora, n => n with { Name = LoraNotes.Clean(name) }, ct);

    public Task SetStarAsync(string lora, bool starred, CancellationToken ct = default) => ChangeAsync(lora, n => n with { Starred = starred }, ct);

    public Task SetGroupAsync(string lora, string? group, CancellationToken ct = default) =>
        LoraNotes.GroupProblem(group) is { } problem ? throw new InvalidOperationException(problem) : ChangeAsync(lora, n => n with { Group = LoraNotes.Clean(group) }, ct);

    /// <summary>Which expert the file is for; null goes back to what its name says.</summary>
    public Task SetRoleAsync(string lora, VideoLoraRole? role, CancellationToken ct = default) => ChangeAsync(lora, n => n with { Role = role }, ct);

    /// <summary>
    /// The other file of its pair: a path inside the folder, <see cref="VideoLoraNote.NoPartner"/> for "by itself",
    /// null to follow the names again. Written on both files, so the two always agree.
    /// </summary>
    public async Task SetPartnerAsync(string lora, string? partner, CancellationToken ct = default)
    {
        var key = Safe(lora);
        var other = partner is null or VideoLoraNote.NoPartner ? partner : Safe(partner);
        if (other is not null && string.Equals(other, key, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("A LoRA file can’t be its own other half.");
        var changed = Note(key, n => n with { Partner = other });
        // The file it was paired with before, by the owner's word, is by itself again; the new one points back.
        foreach (var (path, note) in _doc.Notes.ToList())
            if (!string.Equals(path, other, StringComparison.OrdinalIgnoreCase) && string.Equals(note.Partner, key, StringComparison.OrdinalIgnoreCase))
                changed |= Note(path, n => n with { Partner = null });
        if (other is not null && other != VideoLoraNote.NoPartner) changed |= Note(other, n => n with { Partner = key });
        if (changed) await PersistAsync(ct);
    }

    /// <exception cref="InvalidOperationException">Longer than <see cref="MaxWords"/>.</exception>
    public Task SetWordsAsync(string lora, string? words, CancellationToken ct = default) =>
        LoraNotes.Clean(words) is { Length: > MaxWords } ? throw new InvalidOperationException($"A LoRA’s words can be at most {MaxWords} characters.") : ChangeAsync(lora, n => n with { Words = LoraNotes.Clean(words) }, ct);

    /// <exception cref="InvalidOperationException">Not above 0 and at most <see cref="VideoLoras.MaxStrength"/>.</exception>
    public Task SetStrengthAsync(string lora, double? strength, CancellationToken ct = default) =>
        strength is { } s && (double.IsNaN(s) || s <= 0 || s > VideoLoras.MaxStrength)
            ? throw new InvalidOperationException($"A LoRA’s strength must be above 0 and at most {VideoLoras.MaxStrength:0}.")
            : ChangeAsync(lora, n => n with { Strength = strength == 1 ? null : strength }, ct);

    /// <summary>A clip was made with these LoRAs (for "Recently used").</summary>
    public async Task UsedAsync(IEnumerable<VideoLora>? loras, DateTime now, CancellationToken ct = default)
    {
        var changed = false;
        foreach (var lora in (loras ?? []).ToList()) changed |= Note(Safe(lora.Path), n => n with { UsedAt = now.ToUniversalTime() });
        if (changed) await PersistAsync(ct);
    }

    /// <summary>The file was deleted: its note goes, and a file that named it as its other half follows the names again.</summary>
    public async Task ForgetAsync(string lora, CancellationToken ct = default)
    {
        var key = Safe(lora);
        var changed = _doc.Notes.Remove(key);
        foreach (var (path, note) in _doc.Notes.ToList())
            if (string.Equals(note.Partner, key, StringComparison.OrdinalIgnoreCase)) changed |= Note(path, n => n with { Partner = null });
        if (changed) await PersistAsync(ct);
    }

    private async Task ChangeAsync(string lora, Func<VideoLoraNote, VideoLoraNote> change, CancellationToken ct)
    {
        if (Note(Safe(lora), change)) await PersistAsync(ct);
    }

    private static string Safe(string lora)
    {
        var key = ImageModelCatalog.Normalise(lora);
        // Never the path as given: one refused here may be a full path.
        return ImageRequest.IsSafeRelativePath(key) ? key : throw new InvalidOperationException("That isn’t a file inside the video LoRA folder.");
    }

    private bool Note(string key, Func<VideoLoraNote, VideoLoraNote> change)
    {
        var before = _doc.Notes.GetValueOrDefault(key) ?? VideoLoraNote.None;
        var after = change(before);
        if (after == before) return false;
        if (after.IsEmpty) _doc.Notes.Remove(key);
        else _doc.Notes[key] = after;
        return true;
    }

    private async Task PersistAsync(CancellationToken ct)
    {
        if (documents is not null) await documents.SaveAsync(Key, _doc, ct);
        Changed?.Invoke();
    }
}
