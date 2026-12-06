namespace DogAI.Core.Voice;

/// <summary>
/// DOG.ai's own change of pace for a finished piece of speech (M36), for the voices whose engine refuses a speed
/// (Chatterbox and cloned voices). The pitch stays: the voice's period is found where it is, then to speed up two
/// periods are blended into one, to slow down a blended period is added, and the rest is copied (Sonic's idea,
/// written here; no library). Under 5 ms a piece.
/// <para>
/// <see cref="PitchSync"/> and <see cref="Period"/> are the trial's <c>Stretch.PitchSync</c> as the owner heard it
/// (M36 step 1, <c>D:\dogai-b-data\m36\tools\SpeedTrial\Stretch.cs</c>), copied verbatim. <b>Changed only with a new
/// listening round.</b> Two guards stand in front of it: at exactly 1 the piece is the same array, and a piece too
/// short for the period search is passed on untouched (new in step 2, not heard: the trial's code padded it with
/// silence and changed it anyway).
/// </para>
/// </summary>
public static class VoicePace
{
    /// <summary>The longest period searched for (65 Hz), in samples, at a rate.</summary>
    public static int LongestPeriod(int rate) => rate / 65;

    /// <summary>A piece shorter than this is passed on untouched: the search looks two longest periods ahead, twice.</summary>
    public static int ShortestChanged(int rate) => 4 * LongestPeriod(rate);

    /// <summary>
    /// The piece at <paramref name="speed"/> times its pace, its pitch kept: round(n / speed) samples. At exactly 1, or
    /// for a piece too short to search (<see cref="ShortestChanged"/>), the same array is returned.
    /// </summary>
    public static float[] Change(float[] samples, int rate, double speed)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (speed == 1 || samples.Length < ShortestChanged(rate)) return samples;
        if (!double.IsFinite(speed) || speed <= 0) throw new ArgumentOutOfRangeException(nameof(speed), speed, "A speed is a number above 0.");
        if (rate < 4000) throw new ArgumentOutOfRangeException(nameof(rate), rate, "A sample rate of at least 4,000 a second.");
        return PitchSync(samples, speed, rate);
    }

    /// <summary>A clip at <paramref name="speed"/> times its pace; the same clip at 1 or when too short.</summary>
    public static AudioClip Change(AudioClip clip, double speed)
    {
        var changed = Change(clip.Samples, clip.SampleRate, speed);
        return ReferenceEquals(changed, clip.Samples) ? clip : new AudioClip(changed, clip.SampleRate);
    }

    // ---- The trial's code, verbatim (M36 step 1, as heard). ----

    // Pitch-synchronous overlap-add, Sonic's idea written here: find the voice's period where we are, then to
    // speed up blend two periods into one (and copy what the ratio leaves), to slow down add a blended period.
    private static float[] PitchSync(float[] x, double speed, int rate)
    {
        var minP = rate / 400; var maxP = rate / 65;
        var pad = new float[x.Length + 4 * maxP];
        Array.Copy(x, pad, x.Length);
        var outLen = (int)Math.Round(x.Length / speed);
        var y = new List<float>(outLen + 4 * maxP);
        var pos = 0;
        double copyLeft = 0;
        var prevPeriod = 0;
        while (y.Count < outLen && pos + 2 * maxP < pad.Length)
        {
            if (copyLeft >= 1)
            {
                var c = (int)Math.Min(copyLeft, pad.Length - pos);
                for (var i = 0; i < c; i++) y.Add(pad[pos + i]);
                pos += c; copyLeft -= c;
                continue;
            }
            var t = Period(pad, pos, minP, maxP, rate, ref prevPeriod);
            if (speed > 1)
            {
                var nw = speed >= 2 ? (int)Math.Round(t / (speed - 1)) : t;
                nw = Math.Max(1, nw);
                for (var j = 0; j < nw; j++) { var f = (float)j / nw; y.Add(pad[pos + j] * (1 - f) + pad[pos + t + j] * f); }
                pos += t + nw;
                copyLeft += speed < 2 ? t * (2 - speed) / (speed - 1) : 0;
            }
            else
            {
                var nw = speed < 0.5 ? (int)Math.Round(t * speed / (1 - speed)) : t;
                nw = Math.Max(1, nw);
                for (var j = 0; j < t; j++) y.Add(pad[pos + j]);
                for (var j = 0; j < nw; j++) { var f = (float)j / nw; y.Add(pad[pos + t + j] * (1 - f) + pad[pos + j] * f); }
                pos += nw;
                copyLeft += speed >= 0.5 ? t * (2 * speed - 1) / (1 - speed) : 0;
            }
        }
        var r = new float[outLen];
        for (var i = 0; i < outLen && i < y.Count; i++) r[i] = y[i];
        return r;
    }

    // The period by the average magnitude difference, on a copy brought down to about 4 kHz, then refined.
    private static int Period(float[] x, int pos, int minP, int maxP, int rate, ref int prev)
    {
        var skip = Math.Max(1, rate / 4000);
        int Coarse()
        {
            var best = minP; var bestD = double.MaxValue;
            for (var p = minP / skip; p <= maxP / skip; p++)
            {
                double d = 0;
                for (var i = 0; i < p; i++) d += Math.Abs(x[pos + i * skip] - x[pos + (i + p) * skip]);
                d /= p; // as Sonic: the mean difference over one period
                if (d < bestD) { bestD = d; best = p * skip; }
            }
            return best;
        }
        var guess = Coarse();
        var b = guess; var bd = double.MaxValue;
        for (var p = Math.Max(minP, guess - skip); p <= Math.Min(maxP, guess + skip); p++)
        {
            double d = 0;
            for (var i = 0; i < p; i++) d += Math.Abs(x[pos + i] - x[pos + i + p]);
            d /= p;
            if (d < bd) { bd = d; b = p; }
        }
        prev = b;
        return b;
    }
}
