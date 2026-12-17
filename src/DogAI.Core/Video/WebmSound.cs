using System.Buffers.Binary;
using System.Text;
using Concentus;
using Concentus.Enums;

namespace DogAI.Core.Video;

/// <summary>
/// A clip and its sound as one WebM (M40), for the player and for a saved file. The kept video stays the silent file
/// the video engine wrote (<see cref="Clip.Video"/>) with its sound beside it, so this is written anew whenever it is
/// needed and never kept. The frames are the silent file's own bytes: nothing of the picture is decoded or encoded. The
/// sound becomes Opus, the sound a WebM has, with Concentus: no FFmpeg (the owner's decision, 2026-12-16).
/// <para>
/// Written as the trial wrote it, which Edge and Windows' own player play: one cluster a frame with the 20 ms packets
/// that begin while it shows, times in milliseconds, the encoder's own delay said twice (the codec delay, and the
/// pre-skip of its header) and 80 ms for a player to run in after a seek. What was written is read back and compared
/// with the frames and the packets before anybody gets it.
/// </para>
/// </summary>
public static class WebmSound
{
    /// <summary>Two channels at 128 kbit a second, the encoder's own choice of where to spend them.</summary>
    public const int BitsASecond = 128_000;

    /// <summary>One packet is 20 ms.</summary>
    public const int Packet = ClipSound.Rate / 50;

    private const int PacketMilliseconds = 20;

    private const long SeekPreRoll = 80_000_000;

    private const uint Header = 0x1A45DFA3, Duration = 0x4489, Block = 0xA3;

    /// <summary>
    /// The clip with its sound, or null with why in words: a file <see cref="WebmInfo"/> refuses, or a sound that isn't as
    /// long as the video (<see cref="ClipSound.Problem"/>). Takes half a second for eight seconds of sound.
    /// </summary>
    public static byte[]? Write(byte[]? webm, ClipSound sound, out string? problem)
    {
        if (webm is null || WebmInfo.Parts(webm, out var why) is not { Frames.Count: > 1 } file)
        {
            problem = "The video isn’t a plain WebM file.";
            return null;
        }
        var times = file.Frames.Select(f => f.Time * (file.TimeUnit / 1e6)).ToArray();
        var each = times[^1] / (times.Length - 1);
        if ((problem = sound.Problem(times.Length, (int)Math.Round(1000 / each))) is not null) return null;

        // The sound ends with the picture: the model makes a little more of it.
        var length = times[^1] + each;
        var pcm = sound.Pcm();
        var samples = Math.Min(pcm.Length / ClipSound.Channels, (int)Math.Round(length * ClipSound.Rate / 1000));
        var (packets, delay) = Encode(pcm.AsSpan(0, samples * ClipSound.Channels));

        var info = Element(WebmInfo.Info, Number(0x2AD7B1, 1_000_000), Real(Duration, length), Text(0x4D80, "DOG.ai"), Text(0x5741, "DOG.ai"));
        var tracks = Element(WebmInfo.Tracks,
            Element(0xAE, Number(0xD7, 1), Number(0x73C5, 1), Number(0x83, 1), Number(0x9C, 0), Text(0x86, "V_VP8"),
                Element(0xE0, Number(0xB0, file.Info.Width), Number(0xBA, file.Info.Height))),
            Element(0xAE, Number(0xD7, 2), Number(0x73C5, 2), Number(0x83, 2), Number(0x9C, 0), Text(0x86, "A_OPUS"),
                Number(0x56AA, delay * 1_000_000_000L / ClipSound.Rate), Number(0x56BB, SeekPreRoll), Element(0x63A2, OpusHead(delay)),
                Element(0xE1, Real(0xB5, ClipSound.Rate), Number(0x9F, ClipSound.Channels))));
        var clusters = new List<byte[]>(times.Length);
        var cues = new List<byte[]>(times.Length);
        long position = info.Length + tracks.Length;
        var next = 0;
        for (var i = 0; i < times.Length; i++)
        {
            var time = (long)Math.Floor(times[i]);
            var until = i + 1 < times.Length ? (long)Math.Floor(times[i + 1]) : long.MaxValue;
            var parts = new List<byte[]> { Number(WebmInfo.ClusterTime, time), SimpleBlock(1, 0, webm.AsSpan(file.Frames[i].At, file.Frames[i].Length)) };
            for (; next < packets.Count && next * PacketMilliseconds < until; next++)
                parts.Add(SimpleBlock(2, (short)(next * PacketMilliseconds - time), packets[next]));
            var cluster = Element(WebmInfo.Cluster, [.. parts]);
            cues.Add(Element(WebmInfo.CuePoint, Number(WebmInfo.CueTime, time),
                Element(WebmInfo.CueTrackPositions, Number(WebmInfo.CueTrack, 1), Number(WebmInfo.CueClusterPosition, position))));
            position += cluster.Length;
            clusters.Add(cluster);
        }
        var header = Element(Header, Number(0x4286, 1), Number(0x42F7, 1), Number(0x42F2, 4), Number(0x42F3, 8), Text(0x4282, "webm"), Number(0x4287, 4), Number(0x4285, 2));
        var written = Together([header, Element(WebmInfo.Segment, [info, tracks, .. clusters, Element(WebmInfo.Cues, [.. cues])])]);
        if (Problem(written, webm, file, times, packets) is { } wrong)
        {
            problem = "The video with its sound didn’t come out right (" + wrong + "), so it wasn’t made.";
            return null;
        }
        return written;
    }

    /// <summary>The sound as Opus packets, and how many samples the encoder is behind (they are skipped when it is played).</summary>
    private static (List<byte[]> Packets, int Delay) Encode(ReadOnlySpan<short> pcm)
    {
        // Left to itself Concentus looks for a native Opus library anywhere Windows finds one: never, so the same sound
        // gives the same file on every PC and no program file from outside is loaded.
        OpusCodecFactory.AttemptToUseNativeLibrary = false;
        var encoder = OpusCodecFactory.CreateEncoder(ClipSound.Rate, ClipSound.Channels, OpusApplication.OPUS_APPLICATION_AUDIO, null);
        encoder.Bitrate = BitsASecond;
        encoder.UseVBR = true;
        encoder.Complexity = 10;
        var delay = encoder.Lookahead;
        var packets = new List<byte[]>();
        var room = new byte[4000];
        var frame = new short[Packet * ClipSound.Channels];
        var total = pcm.Length / ClipSound.Channels;
        // Far enough past the end for the last sample to come out of the encoder.
        for (var at = 0; at < total + delay; at += Packet)
        {
            Array.Clear(frame);
            var have = Math.Clamp(total - at, 0, Packet) * ClipSound.Channels;
            if (have > 0) pcm.Slice(at * ClipSound.Channels, have).CopyTo(frame);
            var count = encoder.Encode(frame, Packet, room, room.Length);
            packets.Add(room[..count]);
        }
        return (packets, delay);
    }

    private static byte[] OpusHead(int delay)
    {
        var head = new byte[19];
        "OpusHead"u8.CopyTo(head);
        head[8] = 1;
        head[9] = ClipSound.Channels;
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(10), (ushort)delay);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(12), ClipSound.Rate);
        return head;
    }

    // ---- Reading back ----

    /// <summary>One frame or packet of a file with sound, as it was read back.</summary>
    /// <param name="Track">1 the picture, 2 the sound.</param>
    /// <param name="Time">In milliseconds.</param>
    public readonly record struct Piece(int Track, long Time, int At, int Length);

    /// <summary>
    /// Every frame and packet of a file this class wrote, in its order, or null when it isn't one whole such file: every
    /// part must say its size and end where the one round it does. Not a reader for anybody else's files.
    /// </summary>
    public static IReadOnlyList<Piece>? Read(byte[] file)
    {
        var pieces = new List<Piece>();
        long time = -1;
        return Walk(0, file.Length, 0) ? pieces : null;

        bool Walk(int at, int end, int depth)
        {
            while (at < end)
            {
                if (Part(file, at, end) is not { } part) return false;
                var inside = part.Id is WebmInfo.Segment or WebmInfo.Cluster;
                if (inside && (depth > 1 || !Walk(part.Body, part.End, depth + 1))) return false;
                if (part.Id == WebmInfo.ClusterTime && depth == 2)
                {
                    time = 0;
                    for (var i = part.Body; i < part.End; i++) time = time << 8 | file[i];
                }
                if (part.Id == Block && depth == 2)
                {
                    if (time < 0 || part.End - part.Body < 5) return false;
                    pieces.Add(new Piece(file[part.Body] & 0x7F, time + BinaryPrimitives.ReadInt16BigEndian(file.AsSpan(part.Body + 1)), part.Body + 4, part.End - part.Body - 4));
                }
                at = part.End;
            }
            return at == end;
        }
    }

    private static (uint Id, int Body, int End)? Part(byte[] file, int at, int end)
    {
        if (file[at] == 0) return null;
        var idLength = System.Numerics.BitOperations.LeadingZeroCount((uint)file[at]) - 24 + 1;
        if (idLength > 4 || at + idLength >= end) return null;
        uint id = 0;
        for (var i = 0; i < idLength; i++) id = id << 8 | file[at + i];
        at += idLength;
        if (file[at] == 0) return null;
        var width = System.Numerics.BitOperations.LeadingZeroCount((uint)file[at]) - 24 + 1;
        if (at + width > end) return null;
        long size = file[at] & (0xFF >> width);
        for (var i = 1; i < width; i++) size = size << 8 | file[at + i];
        at += width;
        return size > end - at ? null : (id, at, at + (int)size);
    }

    /// <summary>What stops the file from holding exactly the clip's frames and these packets, each at its time, in a few words, or null.</summary>
    private static string? Problem(byte[] written, byte[] webm, WebmParts file, double[] times, List<byte[]> packets)
    {
        if (Read(written) is not { } pieces) return "it can’t be read back";
        var frames = pieces.Where(p => p.Track == 1).ToList();
        var sounds = pieces.Where(p => p.Track == 2).ToList();
        if (frames.Count != file.Frames.Count || sounds.Count != packets.Count || pieces.Count != frames.Count + sounds.Count) return "it doesn’t have every frame and sound";
        for (var i = 0; i < frames.Count; i++)
        {
            if (frames[i].Time != (long)Math.Floor(times[i])) return "a frame isn’t at its time";
            if (!written.AsSpan(frames[i].At, frames[i].Length).SequenceEqual(webm.AsSpan(file.Frames[i].At, file.Frames[i].Length))) return "a frame isn’t the clip’s frame";
        }
        for (var i = 0; i < sounds.Count; i++)
        {
            if (sounds[i].Time != i * PacketMilliseconds) return "a sound isn’t at its time";
            if (!written.AsSpan(sounds[i].At, sounds[i].Length).SequenceEqual(packets[i])) return "a sound isn’t the clip’s sound";
        }
        return null;
    }

    // ---- Writing ----

    private static byte[] SimpleBlock(byte track, short after, ReadOnlySpan<byte> data)
    {
        var body = new byte[4 + data.Length];
        body[0] = (byte)(0x80 | track);
        BinaryPrimitives.WriteInt16BigEndian(body.AsSpan(1), after);
        // Every frame stands by itself, as the engine writes them, and every packet does.
        body[3] = 0x80;
        data.CopyTo(body.AsSpan(4));
        return Element(Block, body);
    }

    private static byte[] Element(uint id, params byte[][] content)
    {
        long size = 0;
        foreach (var part in content) size += part.Length;
        return Together([WebmJoin.Id(id), WebmJoin.Size(size, 8), .. content]);
    }

    private static byte[] Number(uint id, long value) => Element(id, WebmJoin.Number(value));

    private static byte[] Real(uint id, double value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
        return Element(id, bytes);
    }

    private static byte[] Text(uint id, string value) => Element(id, Encoding.ASCII.GetBytes(value));

    private static byte[] Together(byte[][] parts)
    {
        var all = new byte[parts.Sum(p => p.Length)];
        var at = 0;
        foreach (var part in parts)
        {
            part.CopyTo(all, at);
            at += part.Length;
        }
        return all;
    }
}
