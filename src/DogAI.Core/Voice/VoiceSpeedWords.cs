using System.Globalization;

namespace DogAI.Core.Voice;

/// <summary>
/// The words of a voice's own speed on screen (M36 step 3): the row under a voice list and on each of <b>Your voices</b>,
/// the mark in the lists, Settings › Voice's list of voices with a speed of their own. The rule itself is
/// <see cref="VoiceSpeeds"/>.
/// </summary>
public static class VoiceSpeedWords
{
    /// <summary>A speed as the screen writes it: "1.0×", "1.2×", "1.25×".</summary>
    public static string Times(double speed) => speed.ToString("0.0#", CultureInfo.InvariantCulture) + "×";

    /// <summary>The label of the row under a voice list.</summary>
    public const string RowLabel = "Speed of this voice";

    /// <summary>The button that takes a voice's own speed away.</summary>
    public const string BackLabel = "Use the general speed";

    /// <summary>The row's value while the voice follows Settings › Voice's <b>Speed</b>.</summary>
    public static string Following(double shown) => $"{Times(shown)} (the general speed)";

    /// <summary>The line under the row in an editor and in Settings: the speed is the voice's, not the character's.</summary>
    public const string Everywhere = "This voice speaks at this speed everywhere, not only here.";

    /// <summary>The line under Settings › Voice's <b>Speed</b>.</summary>
    public const string GeneralLine = "This is the general speed. Every voice without a speed of its own uses it.";

    /// <summary>The heading of Settings › Voice's list.</summary>
    public const string ListTitle = "Voices with their own speed";

    /// <summary>That list while it is empty.</summary>
    public const string ListNone = "None yet. Pick a voice in any voice list to give it a speed of its own.";

    /// <summary>A voice's line in a voice list: "Heart (American English, female) · 1.2×" when it has a speed of its own.</summary>
    public static string Option(VoiceOption voice, double? own) =>
        voice.Label + (own is { } s ? " · " + Times(s) : "") + (voice.Card is { } card ? " · " + card : "");

    /// <summary>One voice in Settings › Voice's list.</summary>
    public sealed record Listed(VoiceId Id, string Name, double Speed, bool Here);

    /// <summary>
    /// Settings › Voice's list: every voice with a speed of its own, named as the voice lists name it, by name. A voice
    /// that is not on this PC is listed too (its pack deleted, Qwen3-TTS gone), so its speed can still be taken away.
    /// </summary>
    public static IReadOnlyList<Listed> List(IReadOnlyDictionary<string, double> speeds, IReadOnlyList<VoiceOption> voices, IReadOnlyDictionary<long, string> cloned)
    {
        var here = voices.GroupBy(v => v.Id.ToString(), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var list = new List<Listed>();
        foreach (var (key, speed) in speeds)
        {
            if (VoiceId.Parse(key) is not { } id) continue;
            if (here.TryGetValue(key, out var option)) list.Add(new Listed(id, option.Label, speed, true));
            else list.Add(new Listed(id, Absent(id, cloned), speed, false));
        }
        return list.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Id.ToString(), StringComparer.Ordinal).ToList();
    }

    private static string Absent(VoiceId id, IReadOnlyDictionary<long, string> cloned) => id.ClonedId switch
    {
        { } c when cloned.TryGetValue(c, out var name) => $"{name} ({QwenTts.ShortName} isn’t on this PC)",
        not null => "A deleted cloned voice",
        _ => $"{id.Describe()} (not on this PC)",
    };
}
