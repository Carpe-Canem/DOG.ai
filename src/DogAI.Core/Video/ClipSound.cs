using System.Buffers.Binary;

namespace DogAI.Core.Video;

/// <summary>A piece of a video DOG.ai makes in pieces (M41): which one, from 1, of how many.</summary>
public readonly record struct VideoPiece(int Number, int Of);

/// <summary>
/// The last second of a clip with sound (M40): its last <see cref="SoundData.LeadFrames"/> frames as a silent WebM and
/// the model's own sound data for them. A clip that is given one starts with that very second, picture and sound both
/// kept as they are, and goes on from there, so no join is heard. Memory only until the clip is kept.
/// </summary>
/// <param name="Webm">The frames, the clip's own coded bytes (<c>WebmJoin.Cut</c>).</param>
/// <param name="Sound">The sound data as <see cref="SoundData"/> holds it (<see cref="SoundData.LeadBytes"/>).</param>
/// <param name="PartFrames">
/// How many frames one part of the clip before has (M40 step 4, the owner's choice): a clip that goes on from it and
/// is held to a length it can take is held to that one when it can, so the two can still be joined. Never sent.
/// </param>
public sealed record VideoLead(byte[] Webm, byte[] Sound, int? PartFrames = null)
{
    /// <summary>The last second of a clip, cut out of its file; null with the reason in words when it can't be.</summary>
    /// <param name="webm">The clip's silent WebM: as made, joined, or in pieces.</param>
    /// <param name="soundEnd">Its sound data's last second (<see cref="VideoResult.SoundEnd"/>); null for a clip without sound.</param>
    public static VideoLead? After(byte[]? webm, byte[]? soundEnd, out string? problem)
    {
        if ((problem = SoundData.LeadProblem(soundEnd)) is not null) return null;
        if (webm is null || WebmInfo.Read(webm) is not { } info || info.Frames < SoundData.LeadFrames)
        {
            problem = "The last second of the clip before can’t be read.";
            return null;
        }
        return WebmJoin.Cut(webm, info.Frames - SoundData.LeadFrames, out problem) is { } end ? new VideoLead(end, soundEnd!) : null;
    }

    /// <summary>What stops this from being the second a clip of this size goes on from, in words, or null.</summary>
    public string? Problem(int width, int height) =>
        VideoClips.Problem(Webm, width, height, SoundData.LeadFrames) is { } wrong ? "The last second of the clip before can’t be read. " + wrong
        : SoundData.LeadProblem(Sound);
}

/// <summary>
/// LTX-2.3's own sound data (M40): what the model draws the sound as, before its audio decoder makes it heard. The
/// engine can't make it from a sound, so a clip that goes on from another needs it from the run that made that one.
/// 25 steps a second, each 8 bands of 16 numbers. It comes out of the script as a WAV of 16 channels of floats, where
/// the sample for a step of a band is the step plus the band times the number of steps.
/// </summary>
public static class SoundData
{
    public const int Channels = 16, Bands = 8, StepsASecond = 25;

    /// <summary>What a clip goes on from: one second and the frame at its end, so 25 frames at 24 a second.</summary>
    public const int LeadFrames = 25;

    public const int LeadSteps = 25;

    /// <summary>The bytes of the sound data a clip goes on from: 25 steps.</summary>
    public const int LeadBytes = LeadSteps * Bands * Channels * sizeof(float);

    private const int HeaderBytes = 56;

    /// <summary>How many steps a clip of this many frames has, worked out as the engine does (in single precision).</summary>
    public static int Steps(int frames, int fps) => (int)MathF.Ceiling(frames / (float)fps * StepsASecond);

    /// <summary>The step the last second begins at: 100 after five seconds, 75 after four, 125 after a clip of six.</summary>
    /// <param name="frames">The frames the engine drew, the ones a later piece began with counted.</param>
    public static int LeadStep(int frames, int fps) => (frames - LeadFrames) * StepsASecond / fps;

    /// <summary>
    /// The last second of the sound data in the engine's WAV, as a later clip is given it; or null with the reason in
    /// words: another format, another number of steps than the frames have, or a number that is none.
    /// </summary>
    public static byte[]? Lead(byte[]? wav, int frames, int fps, out string? problem)
    {
        var steps = Steps(frames, fps);
        problem = "The video engine’s sound data isn’t what DOG.ai expects.";
        if (wav is null || frames < LeadFrames || wav.Length != HeaderBytes + steps * Bands * Channels * sizeof(float)) return null;
        if (!wav.AsSpan(0, HeaderBytes).SequenceEqual(Header(steps * Bands))) return null;
        var from = LeadStep(frames, fps);
        if (from < 0 || from + LeadSteps > steps) return null;
        var data = wav.AsSpan(HeaderBytes);
        var lead = new byte[LeadBytes];
        const int step = Channels * sizeof(float);
        for (var band = 0; band < Bands; band++)
            data.Slice((from + band * steps) * step, LeadSteps * step).CopyTo(lead.AsSpan(band * LeadSteps * step));
        problem = LeadProblem(lead);
        return problem is null ? lead : null;
    }

    /// <summary>What stops these bytes from being the sound data a clip goes on from, in words, or null.</summary>
    public static string? LeadProblem(byte[]? lead)
    {
        if (lead is not { Length: LeadBytes }) return "The sound data this clip goes on from can’t be read.";
        for (var i = 0; i < lead.Length; i += sizeof(float))
            if (!float.IsFinite(BinaryPrimitives.ReadSingleLittleEndian(lead.AsSpan(i)))) return "The sound data this clip goes on from can’t be read.";
        return null;
    }

    /// <summary>The data a clip goes on from as the WAV the script reads.</summary>
    public static byte[] ToWav(byte[] lead)
    {
        var wav = new byte[HeaderBytes + lead.Length];
        Header(LeadSteps * Bands).CopyTo(wav, 0);
        lead.CopyTo(wav, HeaderBytes);
        return wav;
    }

    /// <summary>The engine's own WAV header for floats of 16 channels.</summary>
    private static byte[] Header(int samples)
    {
        var bytes = samples * Channels * sizeof(float);
        var h = new byte[HeaderBytes];
        void U32(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(at), value);
        void U16(int at, short value) => BinaryPrimitives.WriteInt16LittleEndian(h.AsSpan(at), value);
        "RIFF"u8.CopyTo(h);
        U32(4, bytes + 48);
        "WAVEfmt "u8.CopyTo(h.AsSpan(8));
        U32(16, 16);
        U16(20, 3);
        U16(22, Channels);
        U32(24, ClipSound.Rate);
        U32(28, ClipSound.Rate * Channels * sizeof(float));
        U16(32, Channels * sizeof(float));
        U16(34, 32);
        "fact"u8.CopyTo(h.AsSpan(36));
        U32(40, 4);
        U32(44, samples);
        "data"u8.CopyTo(h.AsSpan(48));
        U32(52, bytes);
        return h;
    }
}

/// <summary>
/// The sound of a clip (M40): the WAV the video engine gave, 48,000 samples a second, two channels, 16 bits, kept
/// beside the silent WebM and never inside it. A clip that went on from another's last second
/// (<see cref="VideoLead"/>) has that second's sound in front of its own: it is never heard with the clip by itself,
/// and it is what a join changes over in.
/// </summary>
/// <param name="Wav">The whole WAV.</param>
/// <param name="LeadIn">How many samples (a channel) come before the clip's first frame: 0, or one second's.</param>
public sealed record ClipSound(byte[] Wav, int LeadIn = 0)
{
    public const int Rate = 48_000, Channels = 2;

    /// <summary>A bare WAV header.</summary>
    public const int HeaderBytes = 44;

    /// <summary>The sound in front of a clip that went on from another: its first 24 frames', exactly one second.</summary>
    public const int LeadSamples = Rate;

    /// <summary>
    /// Where a join changes from one sound to the next, in samples before the frame the two clips share, and how long
    /// that takes. Both clips have the second before that frame, made from the same sound data, but their decoders had
    /// different sound round it: the two are alike (0.93 to 0.999 in the trial's two joins) only from about 0.55 to
    /// 0.10 s before the frame, and unlike at both ends of the second (0.04 to 0.25 in its last 50 ms and after it).
    /// </summary>
    public const int ChangeBefore = Rate * 30 / 100, ChangeLength = Rate * 5 / 100;

    /// <summary>The fade where a clip with a sound of its own is joined: nothing of the two is alike there.</summary>
    public const int FadeLength = Rate * 4 / 100;

    private const int SampleBytes = Channels * sizeof(short);

    /// <summary>How many samples (a channel) there are, the ones in front counted.</summary>
    public int Samples => (Wav.Length - HeaderBytes) / SampleBytes;

    /// <summary>How long the sound plays from the clip's first frame on, in seconds.</summary>
    public double Seconds => (Samples - LeadIn) / (double)Rate;

    /// <summary>
    /// What stops this from being the sound of a clip of this many frames, in plain words, or null: a WAV as the engine
    /// writes it with nothing else in it, and as long as the picture, to within a frame.
    /// </summary>
    public string? Problem(int frames, int fps)
    {
        if (Wav is null || Wav.Length <= HeaderBytes || (Wav.Length - HeaderBytes) % SampleBytes != 0 || !Wav.AsSpan(0, HeaderBytes).SequenceEqual(Header(Wav.Length - HeaderBytes)))
            return "The video’s sound isn’t the plain WAV DOG.ai expects.";
        if (LeadIn is not (0 or LeadSamples) || LeadIn >= Samples) return "The video’s sound doesn’t say where the video begins.";
        return fps <= 0 || Math.Abs(Seconds - frames / (double)fps) > 1.0 / fps ? "The video’s sound isn’t as long as the video." : null;
    }

    /// <summary>No sound, as long as a clip of this many frames: the part of a joined video that has none.</summary>
    public static ClipSound Silence(int frames, int fps) => new(ToWav(new short[(int)Math.Round(frames / (double)fps * Rate) * Channels]));

    /// <summary>The same sound without the second in front, as it is kept: that second is only there for a join.</summary>
    public ClipSound FromFirstFrame() => LeadIn == 0 ? this : new(ToWav(Pcm()));

    /// <summary>The samples from the clip's first frame on, the two channels one after the other.</summary>
    public short[] Pcm() => All()[(LeadIn * Channels)..];

    private short[] All()
    {
        var all = new short[Samples * Channels];
        for (var i = 0; i < all.Length; i++) all[i] = BinaryPrimitives.ReadInt16LittleEndian(Wav.AsSpan(HeaderBytes + i * sizeof(short)));
        return all;
    }

    /// <summary>
    /// Two clips' sounds as the joined video's (<see cref="WebmJoin.Join"/>): the second clip's first frame is the first
    /// one's last, <paramref name="at"/> samples in. A second sound that brought the second before along changes over
    /// inside it, where the two are alike; one with a sound of its own fades in over what the first still has.
    /// </summary>
    /// <param name="at">When the first clip's last frame shows, in samples from its first frame.</param>
    public static ClipSound Join(ClipSound first, ClipSound second, int at)
    {
        var (a, b) = (first.All(), second.All());
        var shared = first.LeadIn + at;
        var (from, length) = second.LeadIn >= ChangeBefore ? (shared - ChangeBefore, ChangeLength) : (shared, FadeLength);
        var alike = second.LeadIn >= ChangeBefore;
        // Sample i of the joined sound is sample i - shift of the second.
        var shift = shared - second.LeadIn;
        var joined = new short[(shift + second.Samples) * Channels];
        Array.Copy(a, joined, Math.Min(from * Channels, Math.Min(a.Length, joined.Length)));
        for (var i = from; i < joined.Length / Channels; i++)
        {
            var t = Math.Min(1, (i - from + 0.5) / length);
            // Alike: a straight change keeps the level. Not alike: the squares add up to one.
            var (down, up) = t >= 1 ? (0, 1) : alike ? (1 - t, t) : (Math.Cos(t * Math.PI / 2), Math.Sin(t * Math.PI / 2));
            for (var c = 0; c < Channels; c++)
            {
                var old = t < 1 && i * Channels + c < a.Length ? a[i * Channels + c] * down : 0;
                joined[i * Channels + c] = (short)Math.Clamp(Math.Round(old + b[(i - shift) * Channels + c] * up), short.MinValue, short.MaxValue);
            }
        }
        return new ClipSound(ToWav(joined), first.LeadIn);
    }

    /// <summary>When a video's last frame shows, in samples: where the next clip's sound begins.</summary>
    public static int LastFrameAt(int frames, int fps) => (int)Math.Round((frames - 1) / (double)fps * Rate);

    public static byte[] ToWav(short[] pcm)
    {
        var wav = new byte[HeaderBytes + pcm.Length * sizeof(short)];
        Header(pcm.Length * sizeof(short)).CopyTo(wav, 0);
        for (var i = 0; i < pcm.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(HeaderBytes + i * sizeof(short)), pcm[i]);
        return wav;
    }

    private static byte[] Header(int bytes)
    {
        var h = new byte[HeaderBytes];
        void U32(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(at), value);
        void U16(int at, short value) => BinaryPrimitives.WriteInt16LittleEndian(h.AsSpan(at), value);
        "RIFF"u8.CopyTo(h);
        U32(4, bytes + 36);
        "WAVEfmt "u8.CopyTo(h.AsSpan(8));
        U32(16, 16);
        U16(20, 1);
        U16(22, Channels);
        U32(24, Rate);
        U32(28, Rate * SampleBytes);
        U16(32, SampleBytes);
        U16(34, 16);
        "data"u8.CopyTo(h.AsSpan(36));
        U32(40, bytes);
        return h;
    }
}
