using System.Text;
using System.Text.Json;

namespace DogAI.Tests;

/// <summary>
/// Writes made-up video LoRA files (M37): a header shaped like the real ones (read from real files' headers, never
/// their names: 800 BF16 tensors of rank 32 for a Wan 14B LoRA, 960 with the image attention Wan 2.1 I2V alone has)
/// and weights of zero. The file is only extended, so writing 300 MB takes no time and the engine applies a LoRA
/// that changes nothing. Nothing here is the owner's: names, ranks and shapes are all there is.
/// </summary>
public static class MadeUpVideoLora
{
    public enum Shape
    {
        /// <summary>For a Wan 14B model: 5,120 wide, 40 blocks, ComfyUI's key spelling.</summary>
        Wan14B,

        /// <summary>The same with <c>cross_attn.k_img</c> and <c>v_img</c>: made for Wan 2.1 I2V 14B.</summary>
        Wan21I2v,

        /// <summary>For Wan 2.2 TI2V-5B: 3,072 wide, 30 blocks.</summary>
        Wan5B,

        /// <summary>A Wan 14B LoRA in kohya's spelling (<c>lora_unet_blocks_0_self_attn_q.lora_down.weight</c>, with an alpha each).</summary>
        Wan14BKohya,

        /// <summary>A LoRA for some other model: the right kind of names, a width no Wan model has.</summary>
        OtherWidth,

        /// <summary>A file with tensors none of which is a LoRA's.</summary>
        NotALora,
    }

    /// <summary>The tensors of a LoRA of this shape: name and dimensions, in the order they are written.</summary>
    public static List<(string Name, long[] Dims)> Tensors(Shape shape, int rank = 32)
    {
        var (width, ffn, blocks) = shape switch
        {
            Shape.Wan5B => (3072L, 14336L, 30),
            Shape.OtherWidth => (1536L, 8960L, 30),
            _ => (5120L, 13824L, 40),
        };
        var list = new List<(string, long[])>();
        if (shape == Shape.NotALora)
        {
            list.Add(("patch_embedding.weight", [width, 36, 1, 2, 2]));
            list.Add(("blocks.0.self_attn.q.weight", [width, width]));
            return list;
        }
        var kohya = shape == Shape.Wan14BKohya;
        void Pair(int block, string module, long input, long output)
        {
            if (kohya)
            {
                var name = $"lora_unet_blocks_{block}_{module.Replace('.', '_')}";
                list.Add((name + ".alpha", []));
                list.Add((name + ".lora_down.weight", [rank, input]));
                list.Add((name + ".lora_up.weight", [output, rank]));
            }
            else
            {
                var name = $"diffusion_model.blocks.{block}.{module}";
                list.Add((name + ".lora_A.weight", [rank, input]));
                list.Add((name + ".lora_B.weight", [output, rank]));
            }
        }
        for (var b = 0; b < blocks; b++)
        {
            foreach (var attention in new[] { "self_attn", "cross_attn" })
            {
                foreach (var part in new[] { "q", "k", "v", "o" }) Pair(b, $"{attention}.{part}", width, width);
                if (attention == "cross_attn" && shape == Shape.Wan21I2v)
                {
                    Pair(b, "cross_attn.k_img", width, width);
                    Pair(b, "cross_attn.v_img", width, width);
                }
            }
            Pair(b, "ffn.0", width, ffn);
            Pair(b, "ffn.2", ffn, width);
        }
        return list;
    }

    /// <summary>
    /// Writes the file: a safetensors header with every tensor's place, then zeros. With <paramref name="weights"/>
    /// false only the header is written (enough for everything that reads headers; the file is a few hundred KB).
    /// </summary>
    public static void Write(string path, Shape shape, int rank = 32, bool weights = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var header = new Dictionary<string, object> { ["__metadata__"] = new Dictionary<string, string> { ["format"] = "pt" } };
        long at = 0;
        foreach (var (name, dims) in Tensors(shape, rank))
        {
            var bytes = dims.Aggregate(2L, (a, d) => a * d);
            header[name] = new { dtype = "BF16", shape = dims, data_offsets = new[] { at, at + bytes } };
            at += bytes;
        }
        var json = JsonSerializer.SerializeToUtf8Bytes(header);
        // Padded with spaces to a multiple of eight, as the format asks.
        var padded = new byte[(json.Length + 7) / 8 * 8];
        Array.Fill(padded, (byte)' ');
        json.CopyTo(padded, 0);
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        file.Write(BitConverter.GetBytes((long)padded.Length));
        file.Write(padded);
        if (weights) file.SetLength(8 + padded.Length + at);
        else file.Write(Encoding.ASCII.GetBytes("\0\0\0\0\0\0\0\0"));
    }
}
