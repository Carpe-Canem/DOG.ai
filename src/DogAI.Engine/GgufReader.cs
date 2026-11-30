using System.Text;
using DogAI.Core.Models;

namespace DogAI.Engine;

/// <summary>The facts DOG.ai reads from a model file's header.</summary>
public sealed record GgufInfo
{
    public string? Name { get; init; }

    /// <summary>The model's base name (<c>general.basename</c>), e.g. "umt5".</summary>
    public string? BaseName { get; init; }
    public string? Architecture { get; init; }

    /// <summary>The context window the model was trained for, in tokens.</summary>
    public int? ContextLength { get; init; }
    public int? BlockCount { get; init; }

    /// <summary>Parameter count as the author labelled it, e.g. "12B".</summary>
    public string? SizeLabel { get; init; }
    public bool HasChatTemplate { get; init; }

    public int? EmbeddingLength { get; init; }
    public int? HeadCount { get; init; }
    public int? HeadCountKv { get; init; }
    public int? KeyLength { get; init; }
    public int? ValueLength { get; init; }
    public int? ExpertCount { get; init; }
    public int? ExpertUsedCount { get; init; }

    /// <summary>
    /// For a mixture-of-experts model: the share of the weights that sits in its expert tensors, from the sizes in
    /// the header's tensor list (M24). Null for any other model, and when the list was not there to read (a header
    /// fetched from Hugging Face that was cut off inside it).
    /// </summary>
    public double? ExpertShare { get; init; }

    /// <summary>
    /// For a mixture-of-experts model whose every layer holds the same amount of expert weights: one layer's experts
    /// as a share of all the weights (M24 step 3; Qwen3.6 35B-A3B: 432 MiB of 18.4 GiB, 0.0229). It says how much
    /// leaves the graphics card for each layer whose experts are kept in system memory. Null when the layers differ,
    /// a layer has none, or the tensor list was not all there to read (a part of a split model missing, a header from
    /// Hugging Face cut off inside it): such a model is split by layers as before.
    /// </summary>
    public double? ExpertLayerShare { get; init; }

    /// <summary>
    /// Qwen3.5-family models keep a context cache in only one layer of this many (<c>full_attention_interval</c>: 4);
    /// the layers between are of a kind that needs none. Null for every other model.
    /// </summary>
    public int? FullAttentionInterval { get; init; }

    /// <summary>How the model pools token vectors into one; set only by embedding models.</summary>
    public int? PoolingType { get; init; }

    /// <summary>What kind of file the header says it is; "mmproj" for a projector (the file that lets a chat model see pictures).</summary>
    public string? Type { get; init; }

    /// <summary>A projector's output width. It belongs to a chat model whose <see cref="EmbeddingLength"/> is the same.</summary>
    public int? ProjectionDim { get; init; }

    /// <summary>True for a projector that reads pictures (others read sound).</summary>
    public bool HasVisionEncoder { get; init; }

    /// <summary>
    /// A projector's part that turns a voice model's tokens into sound (<c>clip.gen.audio.projector_type</c>,
    /// "chatterbox" for Chatterbox Turbo; M30 step 3). Null for anything else.
    /// </summary>
    public string? GenAudioProjectorType { get; init; }

    /// <summary>
    /// A projector's part that hears sound (<c>clip.audio.projector_type</c>): "qwen3tts_spkenc", Qwen3-TTS's speaker
    /// encoder, which a cloned voice needs (M30 step 4). Null for anything else.
    /// </summary>
    public string? AudioProjectorType { get; init; }

    /// <summary>A projector for pictures, by its header.</summary>
    public bool IsVisionProjector => string.Equals(Type, "mmproj", StringComparison.OrdinalIgnoreCase) && HasVisionEncoder && ProjectionDim is > 0;

    /// <summary>
    /// A document search (embedding) model rather than one that writes: it says how it pools, or its name or architecture
    /// says so (BERT-family models only make embeddings).
    /// </summary>
    public bool IsEmbedding(string path) =>
        PoolingType is > 0
        || Architecture is { } a && (a.Contains("bert", StringComparison.OrdinalIgnoreCase) || a.Equals("t5encoder", StringComparison.OrdinalIgnoreCase))
        || DisplayName(path).Contains("embed", StringComparison.OrdinalIgnoreCase)
        || System.IO.Path.GetFileName(path).Contains("embed", StringComparison.OrdinalIgnoreCase);

    /// <summary>The model's own name, or the file name when the header has none or only punctuation.</summary>
    public string DisplayName(string path) =>
        Name is { } n && n.Any(char.IsLetterOrDigit) ? n.Trim() : System.IO.Path.GetFileNameWithoutExtension(path);

    /// <summary>
    /// The layers that keep a context cache: all of them, except in a model that says only one in so many does
    /// (<see cref="FullAttentionInterval"/>; rounded up). Measured in M24 step 3 on the four such models on this PC:
    /// each token of context cost a quarter of what all layers would (20 KB for the 35B-A3B, where 82 KB was counted).
    /// </summary>
    public int? CachedLayers =>
        BlockCount is > 0 and var blocks && FullAttentionInterval is > 1 and var every ? (blocks + every - 1) / every : BlockCount;

    /// <summary>Context cache per token of context, or null when the header lacks the numbers.</summary>
    public long? KvBytesPerToken
    {
        get
        {
            var key = KeyLength ?? (EmbeddingLength is > 0 && HeadCount is > 0 ? EmbeddingLength / HeadCount : null);
            return ModelShape.KvPerToken(CachedLayers, HeadCountKv ?? HeadCount, key, ValueLength ?? key);
        }
    }

    /// <summary>The facts the fit estimate needs, for a model whose weights take <paramref name="weightBytes"/>.</summary>
    /// <param name="projectorBytes">Size of the projector loaded beside it (<see cref="ModelProjector.Find"/>), or 0.</param>
    public ModelShape ToShape(long weightBytes, long projectorBytes = 0) => new()
    {
        WeightBytes = weightBytes,
        ProjectorBytes = projectorBytes,
        Layers = BlockCount,
        KvBytesPerToken = KvBytesPerToken,
        TrainedContext = ContextLength,
        ExpertCount = ExpertCount,
        ExpertsUsed = ExpertUsedCount,
        ExpertShare = ExpertShare,
        ExpertLayerShare = ExpertLayerShare,
    };
}

/// <summary>Reads the metadata at the start of a GGUF model file without loading the model.</summary>
public static partial class GgufReader
{
    private const uint Magic = 0x46554747; // "GGUF"
    private const int MaxStringBytes = 64 * 1024 * 1024;

    /// <summary>Returns null when the file is missing, unreadable or not a GGUF file.</summary>
    public static GgufInfo? TryRead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            return Read(stream, OtherParts(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    /// <param name="otherParts">
    /// The other files of a split model, in order, for a mixture-of-experts model's expert weights (each part lists only
    /// its own tensors). Null or empty for a model in one file, and for a stream that is not a file on this PC.
    /// </param>
    public static GgufInfo Read(Stream stream, IReadOnlyList<string>? otherParts = null)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        try
        {
            var (tensors, values) = ReadValues(reader);
            var arch = values.GetValueOrDefault("general.architecture") as string;
            var experts = ToInt(values.GetValueOrDefault($"{arch}.expert_count"));
            var blocks = ToInt(values.GetValueOrDefault($"{arch}.block_count"));
            // Only a mixture-of-experts model is read on into its tensor list.
            var tally = experts is > 1 ? Experts(reader, tensors, values, stream, otherParts) : null;
            return new GgufInfo
            {
                ExpertShare = tally?.Share,
                ExpertLayerShare = tally?.LayerShare(blocks),
                FullAttentionInterval = ToInt(values.GetValueOrDefault($"{arch}.full_attention_interval")),
                Name = values.GetValueOrDefault("general.name") as string,
                BaseName = values.GetValueOrDefault("general.basename") as string,
                Architecture = arch,
                SizeLabel = values.GetValueOrDefault("general.size_label") as string,
                ContextLength = ToInt(values.GetValueOrDefault($"{arch}.context_length")),
                BlockCount = blocks,
                HasChatTemplate = values.ContainsKey("tokenizer.chat_template"),
                EmbeddingLength = ToInt(values.GetValueOrDefault($"{arch}.embedding_length")),
                HeadCount = ToInt(values.GetValueOrDefault($"{arch}.attention.head_count")),
                HeadCountKv = ToInt(values.GetValueOrDefault($"{arch}.attention.head_count_kv")),
                KeyLength = ToInt(values.GetValueOrDefault($"{arch}.attention.key_length")),
                ValueLength = ToInt(values.GetValueOrDefault($"{arch}.attention.value_length")),
                ExpertCount = experts,
                ExpertUsedCount = ToInt(values.GetValueOrDefault($"{arch}.expert_used_count")),
                PoolingType = ToInt(values.GetValueOrDefault($"{arch}.pooling_type")),
                Type = values.GetValueOrDefault("general.type") as string,
                ProjectionDim = ToInt(values.GetValueOrDefault("clip.vision.projection_dim")),
                HasVisionEncoder = values.GetValueOrDefault("clip.has_vision_encoder") is true,
                GenAudioProjectorType = values.GetValueOrDefault("clip.gen.audio.projector_type") as string,
                AudioProjectorType = values.GetValueOrDefault("clip.audio.projector_type") as string,
            };
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("The GGUF header is cut short.");
        }
    }

    /// <summary>
    /// A GGUF file's tensors by name, with their dimensions as the file lists them (M33 step 3: picture model files that
    /// name no architecture are told by one tensor's shape). Reads only the header.
    /// </summary>
    public static IReadOnlyDictionary<string, long[]> TensorShapes(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        try
        {
            var (tensors, _) = ReadValues(reader);
            if (tensors > MaxTensors) throw new InvalidDataException("The GGUF header lists more tensors than any model has.");
            var shapes = new Dictionary<string, long[]>(StringComparer.Ordinal);
            for (ulong i = 0; i < tensors; i++)
            {
                var name = ReadString(reader);
                var dims = reader.ReadUInt32();
                if (dims > 8) throw new InvalidDataException("A GGUF tensor has more dimensions than any has.");
                var shape = new long[dims];
                for (var d = 0; d < dims; d++) shape[d] = (long)reader.ReadUInt64();
                reader.ReadUInt32(); // type
                reader.ReadUInt64(); // offset
                shapes[name] = shape;
            }
            return shapes;
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("The GGUF header is cut short.");
        }
    }

    /// <summary>The start of a GGUF file: how many tensors it lists, and the values DOG.ai wants. Leaves the reader at the tensor list.</summary>
    private static (ulong Tensors, Dictionary<string, object> Values) ReadValues(BinaryReader reader)
    {
        if (reader.ReadUInt32() != Magic) throw new InvalidDataException("Not a GGUF file.");
        var version = reader.ReadUInt32();
        if (version is < 2 or > 3) throw new InvalidDataException($"Unsupported GGUF version {version}.");
        var tensors = reader.ReadUInt64();
        var pairs = reader.ReadUInt64();

        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        for (ulong i = 0; i < pairs; i++)
        {
            var key = ReadString(reader);
            var value = ReadValue(reader, reader.ReadUInt32(), keep: IsWanted(key));
            if (value is not null) values[key] = value;
        }
        return (tensors, values);
    }

    /// <summary>The other files of a split model whose first part is <paramref name="path"/>; empty for any other file.</summary>
    private static IReadOnlyList<string> OtherParts(string path)
    {
        var parts = ModelLibrary.Describe(path)?.Parts;
        return parts is { Count: > 1 } && string.Equals(parts[0], path, StringComparison.OrdinalIgnoreCase) ? parts.Skip(1).ToList() : [];
    }

    /// <summary>More tensors than any model has: a header that says so is not read on.</summary>
    private const ulong MaxTensors = 100_000;

    /// <summary>
    /// A mixture-of-experts model's weights, counted from its tensor list: how much is in expert tensors (llama.cpp
    /// names them "…_exps…": blk.N.ffn_gate_exps.weight and its up and down siblings), in which layer, and how much
    /// there is in all.
    /// </summary>
    private sealed class ExpertTally
    {
        public double Expert, All;
        public readonly Dictionary<int, double> ByLayer = [];

        /// <summary>False once a list could not be read to its end, or a part of a split model was not there: the share still counts, the layers do not.</summary>
        public bool Whole = true;

        public double? Share => All > 0 && Expert > 0 ? Math.Min(1, Expert / All) : null;

        /// <summary>
        /// One layer's experts as a share of everything, when every one of the model's layers has experts and all hold
        /// the same amount (within a hundredth): what <c>--n-cpu-moe</c> moves off the card for each layer it is given.
        /// </summary>
        public double? LayerShare(int? blocks)
        {
            if (!Whole || All <= 0 || blocks is not > 0 || ByLayer.Count != blocks.Value) return null;
            double least = double.MaxValue, most = 0;
            for (var layer = 0; layer < blocks.Value; layer++)
            {
                if (!ByLayer.TryGetValue(layer, out var bytes) || bytes <= 0) return null;
                least = Math.Min(least, bytes);
                most = Math.Max(most, bytes);
            }
            // The smallest is taken: a little too much counted as leaving the card would overfill it.
            return most - least <= most * 0.01 ? least / All : null;
        }
    }

    /// <summary>
    /// Counts the expert weights of a model from the tensor list the reader stands at, and from the lists of its other
    /// parts when it is split. Null when this file's list has no expert tensor or ends early (a header fetched from
    /// Hugging Face can be cut off inside it): everything read before it still counts.
    /// </summary>
    private static ExpertTally? Experts(BinaryReader reader, ulong tensors, Dictionary<string, object> values, Stream stream, IReadOnlyList<string>? otherParts)
    {
        var tally = new ExpertTally();
        if (!Count(reader, tensors, values, stream, tally)) return null;
        var parts = ToInt(values.GetValueOrDefault("split.count")) ?? 0;
        if (parts > 1 && (otherParts is null || otherParts.Count != parts - 1)) tally.Whole = false;
        else if (parts > 1)
        {
            foreach (var path in otherParts!)
            {
                try
                {
                    using var part = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
                    using var partReader = new BinaryReader(part, Encoding.UTF8, leaveOpen: true);
                    var (count, partValues) = ReadValues(partReader);
                    if (!Count(partReader, count, partValues, part, tally)) tally.Whole = false;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
                {
                    tally.Whole = false;
                }
            }
        }
        return tally.Expert > 0 ? tally : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^blk\.(\d{1,4})\.")]
    private static partial System.Text.RegularExpressions.Regex Block();

    /// <summary>
    /// Adds one file's tensors to the tally. A tensor's size is the distance to the next one's place in the file; the
    /// last one's is what is left of the file, or, for a stream whose length is not known (a header fetched from
    /// Hugging Face), the size of another tensor of the same kind and element count, or else its element count at
    /// the others' average. False when the list ends early or is not a list.
    /// </summary>
    private static bool Count(BinaryReader reader, ulong tensors, Dictionary<string, object> values, Stream stream, ExpertTally tally)
    {
        if (tensors is 0 or > MaxTensors) return false;
        try
        {
            var list = new List<(string Name, ulong Offset, double Elements, uint Type)>((int)tensors);
            for (ulong i = 0; i < tensors; i++)
            {
                var name = ReadString(reader);
                var dims = reader.ReadUInt32();
                if (dims > 8) return false;
                var elements = 1.0;
                for (var d = 0; d < dims; d++) elements *= reader.ReadUInt64();
                var type = reader.ReadUInt32();
                list.Add((name, reader.ReadUInt64(), elements, type));
            }
            list.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            var sizes = new double[list.Count];
            double all = 0, counted = 0;
            for (var i = 0; i < list.Count - 1; i++)
            {
                sizes[i] = list[i + 1].Offset - list[i].Offset;
                all += sizes[i];
                counted += list[i].Elements;
            }
            // The tensors start at the next multiple of the file's alignment after the list; the last one ends the file.
            double? left = null;
            if (stream is FileStream)
            {
                var alignment = Math.Max(1, ToInt(values.GetValueOrDefault("general.alignment")) ?? 32);
                var start = (stream.Position + alignment - 1) / alignment * alignment;
                left = stream.Length - start - (double)list[^1].Offset;
            }
            var twin = list.FindIndex(0, list.Count - 1, t => t.Type == list[^1].Type && t.Elements == list[^1].Elements);
            if (left is > 0) sizes[^1] = left.Value;
            else if (twin >= 0) sizes[^1] = sizes[twin];
            else if (all > 0 && counted > 0) sizes[^1] = list[^1].Elements * (all / counted);
            else return false;

            for (var i = 0; i < list.Count; i++)
            {
                tally.All += sizes[i];
                if (!list[i].Name.Contains("_exps", StringComparison.Ordinal)) continue;
                tally.Expert += sizes[i];
                if (Block().Match(list[i].Name) is { Success: true } block)
                {
                    var layer = int.Parse(block.Groups[1].Value);
                    tally.ByLayer[layer] = tally.ByLayer.GetValueOrDefault(layer) + sizes[i];
                }
                else tally.Whole = false; // an expert tensor outside the layers: not a layout this knows
            }
            return true;
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException or IOException)
        {
            return false;
        }
    }

    private static bool IsWanted(string key) =>
        key.StartsWith("general.", StringComparison.Ordinal) ||
        key == "clip.gen.audio.projector_type" ||
        key == "clip.audio.projector_type" ||
        key == "tokenizer.chat_template" ||
        key.EndsWith(".context_length", StringComparison.Ordinal) ||
        key.EndsWith(".block_count", StringComparison.Ordinal) ||
        key.EndsWith(".embedding_length", StringComparison.Ordinal) ||
        key.EndsWith(".attention.head_count", StringComparison.Ordinal) ||
        key.EndsWith(".attention.head_count_kv", StringComparison.Ordinal) ||
        key.EndsWith(".attention.key_length", StringComparison.Ordinal) ||
        key.EndsWith(".attention.value_length", StringComparison.Ordinal) ||
        key.EndsWith(".expert_count", StringComparison.Ordinal) ||
        key.EndsWith(".expert_used_count", StringComparison.Ordinal) ||
        key.EndsWith(".pooling_type", StringComparison.Ordinal) ||
        key.EndsWith(".full_attention_interval", StringComparison.Ordinal) ||
        key is "split.count" ||
        key is "clip.vision.projection_dim" or "clip.has_vision_encoder";

    private static int? ToInt(object? value) => value switch
    {
        null or string or bool => null,
        IConvertible number => (int)Math.Clamp(number.ToDouble(null), 0, int.MaxValue),
        _ => null,
    };

    private static string ReadString(BinaryReader reader)
    {
        var length = reader.ReadUInt64();
        if (length > MaxStringBytes) throw new InvalidDataException("Implausible string length in GGUF header.");
        var bytes = reader.ReadBytes((int)length);
        if (bytes.Length != (int)length) throw new EndOfStreamException();
        return Encoding.UTF8.GetString(bytes);
    }

    private static object? ReadValue(BinaryReader reader, uint type, bool keep)
    {
        switch (type)
        {
            case 0: return reader.ReadByte();
            case 1: return reader.ReadSByte();
            case 2: return reader.ReadUInt16();
            case 3: return reader.ReadInt16();
            case 4: return reader.ReadUInt32();
            case 5: return reader.ReadInt32();
            case 6: return reader.ReadSingle();
            case 7: return reader.ReadByte() != 0;
            case 8:
                if (keep) return ReadString(reader);
                Skip(reader, reader.ReadUInt64());
                return null;
            case 9:
                // Arrays (the vocabulary, mostly) are never needed here, only stepped over.
                var elementType = reader.ReadUInt32();
                var count = reader.ReadUInt64();
                var size = FixedSize(elementType);
                if (size > 0) Skip(reader, count * (ulong)size);
                else for (ulong i = 0; i < count; i++) ReadValue(reader, elementType, keep: false);
                return null;
            case 10: return reader.ReadUInt64();
            case 11: return reader.ReadInt64();
            case 12: return reader.ReadDouble();
            default: throw new InvalidDataException($"Unknown GGUF value type {type}.");
        }
    }

    private static int FixedSize(uint type) => type switch
    {
        0 or 1 or 7 => 1,
        2 or 3 => 2,
        4 or 5 or 6 => 4,
        10 or 11 or 12 => 8,
        _ => 0,
    };

    private static void Skip(BinaryReader reader, ulong bytes)
    {
        var stream = reader.BaseStream;
        if (stream.CanSeek)
        {
            if (bytes > (ulong)(stream.Length - stream.Position)) throw new EndOfStreamException();
            stream.Seek((long)bytes, SeekOrigin.Current);
            return;
        }
        Span<byte> scratch = stackalloc byte[4096];
        while (bytes > 0)
        {
            var read = stream.Read(scratch[..(int)Math.Min(bytes, (ulong)scratch.Length)]);
            if (read == 0) throw new EndOfStreamException();
            bytes -= (ulong)read;
        }
    }
}
