using System.Buffers.Binary;
using System.Text;
using Concentus;
using DogAI.Core.Video;

namespace DogAI.Tests;

/// <summary>Made-up sounds and sound data (M40), as long as the video engine makes them.</summary>
internal static class TestSound
{
    /// <summary>Sits in a sound, its data and the second of frames it goes on from, so a search of a folder's bytes finds any of them.</summary>
    public static readonly byte[] Marker = Encoding.ASCII.GetBytes("KEPT-SOUND-BYTES-QUOKKA!");

    /// <summary>The sound of a clip of this many frames at 24 a second; with <paramref name="leadIn"/> the second in front of it too. 121 frames are 242,400 samples, as the engine's.</summary>
    public static ClipSound Wav(int frames, int seed = 1, bool leadIn = false)
    {
        var samples = (int)Math.Ceiling((frames + (leadIn ? 24 : 0)) / 24.0 * 48_000 / 480) * 480;
        var random = new Random(seed);
        var (pitch, loud) = (180 + random.Next(300), 4000 + random.Next(4000));
        var pcm = new short[samples * 2];
        for (var i = 0; i < samples; i++)
            (pcm[i * 2], pcm[i * 2 + 1]) = ((short)(loud * Math.Sin(i * pitch * Math.PI / 24_000)), (short)(loud * Math.Sin(i * (pitch + 40) * Math.PI / 24_000)));
        var wav = ClipSound.ToWav(pcm);
        Marker.CopyTo(wav, ClipSound.HeaderBytes + (leadIn ? ClipSound.LeadSamples * 4 : 0) + 4000);
        return new ClipSound(wav, leadIn ? ClipSound.LeadSamples : 0);
    }

    /// <summary>The engine's WAV of sound data for a clip of this many frames: each number says its channel, step and band.</summary>
    public static byte[] Data(int frames)
    {
        var steps = SoundData.Steps(frames, 24);
        var wav = new byte[56 + steps * SoundData.Bands * SoundData.Channels * 4];
        Header(steps * SoundData.Bands).CopyTo(wav, 0);
        for (var band = 0; band < SoundData.Bands; band++)
            for (var step = 0; step < steps; step++)
                for (var c = 0; c < SoundData.Channels; c++)
                    BinaryPrimitives.WriteSingleLittleEndian(wav.AsSpan(56 + ((step + band * steps) * SoundData.Channels + c) * 4), Value(step, band, c));
        return wav;
    }

    public static float Value(int step, int band, int channel) => step * 1000 + band * 100 + channel;

    /// <summary>The header the real engine wrote (read from the M40 trial's files).</summary>
    private static byte[] Header(int samples)
    {
        var bytes = samples * 64;
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8); w.Write(48 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)3); w.Write((short)16); w.Write(48_000); w.Write(48_000 * 64); w.Write((short)64); w.Write((short)32);
        w.Write("fact"u8); w.Write(4); w.Write(samples); w.Write("data"u8); w.Write(bytes);
        return stream.ToArray();
    }

    /// <summary>The sound data of a clip's last second.</summary>
    public static byte[] End(int seed = 1)
    {
        var end = new byte[SoundData.LeadBytes];
        var random = new Random(seed);
        for (var i = 0; i < end.Length; i += 4) BinaryPrimitives.WriteSingleLittleEndian(end.AsSpan(i), (float)(random.NextDouble() * 4 - 2));
        Marker.CopyTo(end, 6000);
        return end;
    }

    public static VideoLead Lead(int seed = 1, int filler = 400, int width = 960, int height = 640) =>
        new(TestWebm.Make(width, height, SoundData.LeadFrames, seed, filler, marker: Marker), End(seed));
}

/// <summary>A clip's sound (M40 step 2): what it must be, how two are joined, what a later clip is given, and the file with both.</summary>
public class ClipSoundTests
{
    private static short[] Samples(byte[] wav) => System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(wav.AsSpan(ClipSound.HeaderBytes)).ToArray();

    private static byte[] With(byte[] file, Action<byte[]> change)
    {
        var copy = file.ToArray();
        change(copy);
        return copy;
    }

    // ---- The sound ----

    [Theory]
    [InlineData(49)]
    [InlineData(97)]
    [InlineData(121)]
    [InlineData(193)]
    public void A_sound_is_a_bare_wav_as_long_as_the_video_to_within_a_frame(int frames)
    {
        var sound = TestSound.Wav(frames);
        Assert.Null(sound.Problem(frames, 24));
        Assert.NotNull(sound.Problem(frames + 2, 24));
        Assert.NotNull(sound.Problem(frames - 2, 24));
        Assert.Null(ClipSound.Silence(frames, 24).Problem(frames, 24));
        Assert.All(ClipSound.Silence(frames, 24).Pcm(), s => Assert.Equal(0, s));
    }

    [Fact]
    public void Anything_else_is_refused_in_words()
    {
        var good = TestSound.Wav(121).Wav;
        Assert.Equal(242_400, new ClipSound(good).Samples);
        void Refused(byte[] wav, string why, int leadIn = 0) => Assert.Contains(why, new ClipSound(wav, leadIn).Problem(121, 24));
        Refused([], "plain WAV");
        Refused(good[..44], "plain WAV");
        Refused(good[..^1], "plain WAV");
        // Another rate, one channel, floats; a size that isn't the file's; a list of words behind the samples.
        foreach (var at in new[] { 4, 20, 22, 24, 28, 32, 34, 40 }) Refused(With(good, b => b[at] ^= 1), "plain WAV");
        Refused([.. good, .. "LIST\u0004\0\0\0abcd"u8], "plain WAV");
        Refused(ClipSound.ToWav(new short[2 * 48_000]), "isn’t as long");
        Refused(good, "doesn’t say where the video begins", leadIn: 480);
        // With a second in front, the rest is as long as the video.
        Assert.Null(TestSound.Wav(121, leadIn: true).Problem(121, 24));
        Refused(good, "isn’t as long", leadIn: ClipSound.LeadSamples);
    }

    [Fact]
    public void A_sound_that_went_on_from_another_changes_over_inside_the_second_both_have()
    {
        var first = TestSound.Wav(121, seed: 1);
        var second = TestSound.Wav(121, seed: 2, leadIn: true);
        var at = ClipSound.LastFrameAt(121, 24);
        Assert.Equal(240_000, at);

        var joined = ClipSound.Join(first, second, at);

        Assert.Null(joined.Problem(241, 24));
        var (a, b, j) = (Samples(first.Wav), Samples(second.Wav), Samples(joined.Wav));
        // Up to 0.30 s before the frame they share it is the first's sound to the sample, from 0.25 s before it the second's.
        var (from, to) = (240_000 - 14_400, 240_000 - 12_000);
        Assert.True(j.AsSpan(0, from * 2).SequenceEqual(a.AsSpan(0, from * 2)));
        Assert.True(j.AsSpan(to * 2).SequenceEqual(b.AsSpan((to - 240_000 + 48_000) * 2)));
        Assert.Equal(b.Length / 2 - 48_000 + 240_000, joined.Samples);
        // Between them a straight change: where the two are the same nothing is heard of it.
        var same = new ClipSound(ClipSound.ToWav([.. a[(192_000 * 2)..], .. new short[230_400 * 2 + 9600]]), ClipSound.LeadSamples);
        var none = ClipSound.Join(first, same, at);
        Assert.True(Samples(none.Wav).AsSpan(0, 240_000 * 2).SequenceEqual(a.AsSpan(0, 240_000 * 2)));

        // A third goes on from the two as from one.
        var three = ClipSound.Join(joined, TestSound.Wav(121, seed: 3, leadIn: true), ClipSound.LastFrameAt(241, 24));
        Assert.Null(three.Problem(361, 24));
        Assert.True(Samples(three.Wav).AsSpan(0, (480_000 - 14_400) * 2).SequenceEqual(j.AsSpan(0, (480_000 - 14_400) * 2)));

        // The second in front of the first stays in front; kept, it is left out.
        var ahead = ClipSound.Join(second, TestSound.Wav(121, seed: 4, leadIn: true), at);
        Assert.Equal(ClipSound.LeadSamples, ahead.LeadIn);
        Assert.Null(ahead.Problem(241, 24));
        var kept = ahead.FromFirstFrame();
        Assert.Equal((0, ahead.Samples - 48_000), (kept.LeadIn, kept.Samples));
        Assert.Null(kept.Problem(241, 24));
        Assert.Same(first, first.FromFirstFrame());
    }

    [Fact]
    public void A_sound_of_its_own_fades_in_at_the_frame_two_clips_share()
    {
        var (first, second) = (TestSound.Wav(121, 1), TestSound.Wav(121, 2));
        var joined = ClipSound.Join(first, second, 240_000);
        var (a, b, j) = (Samples(first.Wav), Samples(second.Wav), Samples(joined.Wav));
        Assert.Null(joined.Problem(241, 24));
        Assert.True(j.AsSpan(0, 480_000).SequenceEqual(a.AsSpan(0, 480_000)));
        Assert.True(j.AsSpan(480_000 + ClipSound.FadeLength * 2).SequenceEqual(b.AsSpan(ClipSound.FadeLength * 2)));
        // One of the two silent: silence for its part, and nothing clipped.
        var after = ClipSound.Join(first, ClipSound.Silence(121, 24), 240_000);
        Assert.All(Samples(after.Wav)[(482_000 * 1)..][1_900..], s => Assert.Equal(0, s));
        Assert.Null(after.Problem(241, 24));
        Assert.Null(ClipSound.Join(ClipSound.Silence(121, 24), second, 240_000).Problem(241, 24));
    }

    // ---- The model's sound data ----

    [Theory]
    [InlineData(49, 52, 25)]
    [InlineData(97, 102, 75)]
    [InlineData(121, 127, 100)]
    [InlineData(145, 152, 125)]
    [InlineData(193, 202, 175)]
    public void The_last_second_is_cut_at_the_step_its_first_frame_shows(int frames, int steps, int from)
    {
        Assert.Equal(steps, SoundData.Steps(frames, 24));
        Assert.Equal(from, SoundData.LeadStep(frames, 24));
        var lead = SoundData.Lead(TestSound.Data(frames), frames, 24, out var problem);
        Assert.Null(problem);
        // 25 steps of each band, band after band: eight runs, not one stretch of the file.
        Assert.Equal(12_800, lead!.Length);
        for (var band = 0; band < 8; band++)
            for (var step = 0; step < 25; step++)
                for (var c = 0; c < 16; c++)
                    Assert.Equal(TestSound.Value(from + step, band, c), BinaryPrimitives.ReadSingleLittleEndian(lead.AsSpan(((step + band * 25) * 16 + c) * 4)));
        // Given to the script as the engine writes such a file.
        var wav = SoundData.ToWav(lead);
        Assert.Equal(12_856, wav.Length);
        Assert.Equal(lead, wav[56..]);
        Assert.Equal((200, 12_800), (BitConverter.ToInt32(wav, 44), BitConverter.ToInt32(wav, 52)));
    }

    [Fact]
    public void Sound_data_that_is_not_the_clips_or_holds_no_number_is_refused()
    {
        var good = TestSound.Data(121);
        void Refused(byte[]? wav, int frames = 121)
        {
            Assert.Null(SoundData.Lead(wav, frames, 24, out var problem));
            Assert.NotNull(problem);
        }
        Refused(null);
        Refused(good[..^64]);
        Refused(good, frames: 97);
        Refused(good, frames: 24);
        Refused(With(good, b => b[22] = 2));
        // Not a number in the last second; before it nobody asks.
        Refused(With(good, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(56 + 110 * 64), float.NaN)));
        Assert.NotNull(SoundData.Lead(With(good, b => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(56 + 10 * 64), float.PositiveInfinity)), 121, 24, out _));
        Assert.NotNull(SoundData.LeadProblem(new byte[100]));
    }

    // ---- The last second, and cutting it off again ----

    [Fact]
    public void A_clip_is_cut_to_the_frames_from_one_on_byte_for_byte()
    {
        var file = TestWebm.Engine("A", frames: 145);
        var cut = WebmJoin.Cut(file, 24, out var problem);
        Assert.Null(problem);
        Assert.Null(VideoClips.Problem(cut, 960, 640, 121));
        var (was, now) = (WebmInfo.Parts(file, out _)!, WebmInfo.Parts(cut!, out _)!);
        Assert.Equal(0, now.Frames[0].Time);
        for (var i = 0; i < 121; i++)
        {
            Assert.Equal(was.Frames[24 + i].Time - was.Frames[24].Time, now.Frames[i].Time);
            Assert.True(cut.AsSpan(now.Frames[i].At, now.Frames[i].Length).SequenceEqual(file.AsSpan(was.Frames[24 + i].At, was.Frames[24 + i].Length)));
        }
        // It joins on as any clip does, and the whole is a joined clip by every rule.
        var joined = WebmJoin.Join(TestWebm.Engine("B", frames: 121), cut, out problem);
        Assert.Null(problem);
        Assert.Null(VideoClips.Problem(joined, 960, 640, 121, 2));
        // Cut from a joined file too, and nothing cut is the same frames again.
        Assert.Equal(25, WebmInfo.Read(WebmJoin.Cut(joined, 241 - 25, out _)!)!.Value.Frames);
        Assert.Null(WebmJoin.CutProblem(WebmJoin.Cut(file, 0, out _)!, file, 0));

        foreach (var from in new[] { -1, 145 }) Assert.Null(WebmJoin.Cut(file, from, out _));
        Assert.Null(WebmJoin.Cut([], 0, out problem));
        Assert.NotNull(problem);
        Assert.Null(WebmJoin.Cut(TestWebm.Make(open: true), 24, out problem));
        Assert.Contains("can’t be cut", problem);
    }

    [Fact]
    public void What_a_clip_goes_on_from_is_its_last_25_frames_and_their_sound_data()
    {
        var file = TestWebm.Engine("A", frames: 121);
        var end = TestSound.End(3);
        var lead = VideoLead.After(file, end, out var problem)!;
        Assert.Null(problem);
        Assert.Null(lead.Problem(960, 640));
        Assert.Same(end, lead.Sound);
        var last = WebmInfo.Parts(lead.Webm, out _)!;
        Assert.Equal(25, last.Frames.Count);
        Assert.Equal(TestWebm.FrameMark("A", 96), lead.Webm.AsSpan(last.Frames[0].At, 7).ToArray());
        Assert.Equal(VideoClips.FrameBytes(file, last: true), VideoClips.FrameBytes(lead.Webm, last: true));

        // A clip without sound data, one too short, one that can't be read; a second of another size.
        Assert.Null(VideoLead.After(file, null, out problem));
        Assert.NotNull(problem);
        Assert.Null(VideoLead.After(TestWebm.Engine("B", frames: 24), end, out problem));
        Assert.NotNull(problem);
        Assert.Null(VideoLead.After([1, 2], end, out problem));
        Assert.NotNull(problem);
        Assert.NotNull(lead.Problem(640, 960));
        Assert.NotNull((lead with { Sound = end[..40] }).Problem(960, 640));
    }

    // ---- The file with both ----

    [Theory]
    [InlineData(1_000_000)] // milliseconds: the engine before the one of 2026-12-11, and every clip kept from it
    [InlineData(1_000)]     // microseconds: the pinned engine
    public void A_clip_and_its_sound_become_one_webm_with_the_clips_own_frames(long unit)
    {
        var clip = unit == 1_000_000 ? TestWebm.Engine("A", frames: 49, filler: 200) : Microseconds(TestWebm.Engine("A", frames: 49, filler: 200));
        var sound = TestSound.Wav(49);
        var file = WebmSound.Write(clip, sound, out var problem);
        Assert.Null(problem);
        // DOG.ai never keeps or shows such a file as a clip: the silent one is the clip.
        Assert.NotNull(VideoClips.Problem(file));

        var pieces = WebmSound.Read(file!)!;
        var frames = pieces.Where(p => p.Track == 1).ToList();
        var packets = pieces.Where(p => p.Track == 2).ToList();
        var own = WebmInfo.Parts(clip, out _)!.Frames;
        Assert.Equal(49, frames.Count);
        for (var i = 0; i < 49; i++)
        {
            Assert.True(file.AsSpan(frames[i].At, frames[i].Length).SequenceEqual(clip.AsSpan(own[i].At, own[i].Length)));
            Assert.InRange(frames[i].Time, (long)(i * 1000 / 24.0) - 1, (long)(i * 1000 / 24.0) + 1);
        }
        // A packet every 20 ms, each in the cluster of the frame it begins under, to the end of the picture.
        Assert.Equal(Enumerable.Range(0, packets.Count).Select(i => i * 20L), packets.Select(p => p.Time));
        Assert.InRange(packets[^1].Time, 2000, 2080);
        // It says what it is: VP8 and Opus, and nothing of who made it but DOG.ai.
        var text = Encoding.Latin1.GetString(file!);
        foreach (var said in new[] { "V_VP8", "A_OPUS", "OpusHead", "DOG.ai" }) Assert.Contains(said, text);
        Assert.DoesNotContain("stable-diffusion", text);

        // Played back, it is the sound: the encoder's delay skipped, sample for sample in step and as loud.
        var head = text.IndexOf("OpusHead", StringComparison.Ordinal);
        var skip = BitConverter.ToUInt16(file!, head + 10);
        Assert.Equal((1, 2, 48_000), (file![head + 8], file[head + 9], BitConverter.ToInt32(file, head + 12)));
        var decoder = OpusCodecFactory.CreateDecoder(48_000, 2, null);
        var heard = new List<short>();
        var room = new short[5760 * 2];
        foreach (var p in packets) heard.AddRange(room[..(decoder.Decode(file.AsSpan(p.At, p.Length), room, 5760, false) * 2)]);
        var (was, now) = (sound.Pcm(), heard.Skip(skip * 2).ToArray());
        double ab = 0, aa = 0, bb = 0;
        for (var i = 9_600; i < 180_000; i++) (ab, aa, bb) = (ab + (double)was[i] * now[i], aa + (double)was[i] * was[i], bb + (double)now[i] * now[i]);
        Assert.True(ab / Math.Sqrt(aa * bb) > 0.99, $"alike only {ab / Math.Sqrt(aa * bb):0.000}");
        Assert.InRange(Math.Sqrt(bb / aa), 0.95, 1.05);
        // The same again: the same file on every run and every PC, never a native Opus library Windows happens to find.
        Assert.Equal(file, WebmSound.Write(clip, sound, out _));
        Assert.False(OpusCodecFactory.AttemptToUseNativeLibrary);
    }

    [Fact]
    public void A_joined_clip_is_written_whole_and_what_does_not_belong_together_is_refused()
    {
        var joined = WebmJoin.Join(TestWebm.Engine("A", frames: 49), TestWebm.Engine("B", frames: 49), out _)!;
        var file = WebmSound.Write(joined, ClipSound.Join(TestSound.Wav(49, 1), TestSound.Wav(49, 2, leadIn: true), ClipSound.LastFrameAt(49, 24)), out var problem);
        Assert.Null(problem);
        Assert.Equal(97, WebmSound.Read(file!)!.Count(p => p.Track == 1));

        Assert.Null(WebmSound.Write(joined, TestSound.Wav(49), out problem));
        Assert.Contains("isn’t as long", problem);
        Assert.Null(WebmSound.Write(null, TestSound.Wav(49), out problem));
        Assert.NotNull(problem);
        Assert.Null(WebmSound.Write(file, TestSound.Wav(97), out problem));
        Assert.Equal("The video isn’t a plain WebM file.", problem);
        // Read back, a file that was cut or changed is no whole one.
        Assert.Null(WebmSound.Read(file![..^1]));
        Assert.Null(WebmSound.Read([0, 1, 2]));
    }

    /// <summary>The same clip with its times in microseconds, as the pinned engine writes them.</summary>
    private static byte[] Microseconds(byte[] clip)
    {
        var parts = WebmInfo.Parts(clip, out _)!;
        var clusters = parts.Frames.SelectMany((f, i) =>
            TestWebm.El(TestWebm.Cluster, TestWebm.Num(0xE7, (long)(i * 1e6 / 24)), TestWebm.El(0xA3, [0x81, 0, 0, 0x80], clip.AsSpan(f.At, f.Length).ToArray()))).ToArray();
        return
        [
            .. TestWebm.El(TestWebm.Ebml, TestWebm.Num(0x4286, 1), TestWebm.Num(0x42F7, 1), TestWebm.Num(0x42F2, 4), TestWebm.Num(0x42F3, 8), TestWebm.Text(0x4282, "webm"), TestWebm.Num(0x4287, 4), TestWebm.Num(0x4285, 2)),
            .. TestWebm.El(TestWebm.Segment,
                TestWebm.El(TestWebm.Info, TestWebm.Num(0x2AD7B1, 1000), TestWebm.Float(0x4489, 2_041_666), TestWebm.Text(0x4D80, "stable-diffusion.cpp"), TestWebm.Text(0x5741, "stable-diffusion.cpp")),
                TestWebm.El(TestWebm.Tracks, TestWebm.El(TestWebm.TrackEntry, TestWebm.Num(0xD7, 1), TestWebm.Num(0x73C5, 1), TestWebm.Num(0x83, 1), TestWebm.Text(0x86, "V_VP8"), TestWebm.El(0xE0, TestWebm.Num(0xB0, 960), TestWebm.Num(0xBA, 640)))),
                clusters),
        ];
    }
}
