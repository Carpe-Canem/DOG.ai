using System.Collections.Immutable;
using DogAI.Core.Models;

namespace DogAI.Core.Voice;

/// <summary>
/// Every voice's own speed (M36): the settings document <c>voice-speeds</c>, a voice's <see cref="VoiceId"/> text to
/// its speed. A voice with no entry speaks at Settings › Voice's <b>Speed</b> (the general speed). The one class
/// everything asks; a change is saved at once (the plan's default 7), never with a page's Save.
/// <para>
/// The speed is the voice's: two characters with the same voice share it, and it is used wherever that voice speaks.
/// It is worked out for the voice that actually says a piece (<c>VoiceBox</c>), so a stand-in speaks at its own.
/// A cloned voice's entry goes when the voice is deleted (the store's delete calls <see cref="RemoveAsync"/>).
/// </para>
/// </summary>
public sealed class VoiceSpeeds(IDocumentStore? documents = null)
{
    public const string Key = "voice-speeds";

    /// <summary>The range of a voice that takes a speed itself, and of the general speed.</summary>
    public const double Min = 0.5, Max = 2;

    /// <summary>Speeds are kept in steps of this.</summary>
    public const double Step = 0.05;

    /// <summary>How many voices may have a speed of their own (a damaged document must not grow without end).</summary>
    public const int MaxEntries = 1000;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile ImmutableDictionary<string, double> _speeds = ImmutableDictionary<string, double>.Empty.WithComparers(StringComparer.Ordinal);
    private volatile bool _loaded;

    /// <summary>Raised after a speed is set, put back or removed, and after loading. May come from a background thread.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised when Settings › Voice's <b>Speed</b> was just saved, with its new value (M36 step 3), so a row that follows
    /// the general speed on the same page shows the new value. The settings store raises nothing itself.
    /// </summary>
    public event Action<double>? GeneralChanged;

    /// <summary>Says that the general speed is now <paramref name="speed"/> (called after it is saved).</summary>
    public void TellGeneral(double speed) => GeneralChanged?.Invoke(speed);

    /// <summary>Reads the document (a missing one is no entries). Called at start; any change loads first by itself.</summary>
    public async Task LoadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await LoadLockedAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke();
    }

    private async Task LoadLockedAsync(CancellationToken ct)
    {
        // Read with each speed as a JSON value (M36 step 4, after the review): read as numbers, one value of another kind
        // made the whole document unreadable, and the next change then wrote over every other voice's speed.
        var doc = documents is null ? null : await documents.LoadAsync<VoiceSpeedsRead>(Key, ct).ConfigureAwait(false);
        _speeds = Clean(doc?.Speeds);
        _loaded = true;
    }

    /// <summary>The range a voice of this kind can be given: 0.9 to 1.25 for Chatterbox and cloned voices, else 0.5 to 2.</summary>
    public static (double Min, double Max) RangeOf(VoiceKind kind) => CardVoices.OnCard(kind) ? CardVoices.PaceRange : (Min, Max);

    /// <summary>A speed as it is kept for this kind of voice: on the 0.05 grid, inside <see cref="RangeOf"/>; null if not a number.</summary>
    public static double? Held(VoiceKind kind, double speed)
    {
        if (!double.IsFinite(speed)) return null;
        var (min, max) = RangeOf(kind);
        return Math.Round(Math.Clamp(Math.Round(speed / Step, MidpointRounding.AwayFromZero) * Step, min, max), 2);
    }

    /// <summary>The voice's own speed, or null when it speaks at the general speed.</summary>
    public double? Own(VoiceId voice) => _speeds.TryGetValue(voice.ToString(), out var s) ? s : null;

    /// <summary>
    /// The speed this voice speaks at: its own, else <paramref name="general"/> (held to 0.5 to 2, as before M36). A card
    /// voice's pace is then held to its range by <see cref="CardVoices.PaceFor"/> where the piece is changed.
    /// </summary>
    public float For(VoiceId voice, float general) =>
        Own(voice) is { } own ? (float)own : Math.Clamp(float.IsFinite(general) ? general : 1f, (float)Min, (float)Max);

    /// <summary>Every voice with a speed of its own, by its id text.</summary>
    public IReadOnlyDictionary<string, double> All => _speeds;

    /// <summary>
    /// Gives a voice a speed of its own (held to its kind's range and the 0.05 grid; 1.0 is a speed like any other), or
    /// with null puts it back to the general speed. Saved at once.
    /// </summary>
    public async Task SetAsync(VoiceId voice, double? speed, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(voice);
        var held = speed is { } s ? Held(voice.Kind, s) ?? throw new ArgumentOutOfRangeException(nameof(speed), speed, "A speed is a number.") : (double?)null;
        await ChangeAsync(map =>
        {
            var key = voice.ToString();
            if (held is not { } h) return map.Remove(key);
            if (!map.ContainsKey(key) && map.Count >= MaxEntries) return map;
            return map.SetItem(key, h);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Forgets a voice's speed (a cloned voice deleted). Nothing is written when it had none.</summary>
    public Task RemoveAsync(VoiceId voice, CancellationToken ct = default) => SetAsync(voice, null, ct);

    private async Task ChangeAsync(Func<ImmutableDictionary<string, double>, ImmutableDictionary<string, double>> change, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Never write an empty map over a document that was not read yet.
            if (!_loaded) await LoadLockedAsync(ct).ConfigureAwait(false);
            var next = change(_speeds);
            if (next == _speeds) return;
            if (documents is not null)
                await documents.SaveAsync(Key, new VoiceSpeedsDocument { Speeds = next.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal) }, ct).ConfigureAwait(false);
            _speeds = next;
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke();
    }

    /// <summary>Keeps only entries whose key is a voice id (written the way DOG.ai writes it) and whose speed is a number, held to its kind's range.</summary>
    private static ImmutableDictionary<string, double> Clean(Dictionary<string, System.Text.Json.JsonElement>? speeds)
    {
        var map = ImmutableDictionary.CreateBuilder<string, double>(StringComparer.Ordinal);
        foreach (var (key, element) in speeds ?? [])
        {
            if (map.Count >= MaxEntries) break;
            if (element.ValueKind != System.Text.Json.JsonValueKind.Number || !element.TryGetDouble(out var value)) continue;
            if (VoiceId.Parse(key) is not { } voice || Held(voice.Kind, value) is not { } held) continue;
            map[voice.ToString()] = held;
        }
        return map.ToImmutable();
    }
}

/// <summary>The stored form read back, each speed as it was written (a value that is no number is left out by itself).</summary>
public sealed class VoiceSpeedsRead
{
    public Dictionary<string, System.Text.Json.JsonElement>? Speeds { get; set; }
}

/// <summary>The stored form of <see cref="VoiceSpeeds"/>.</summary>
public sealed class VoiceSpeedsDocument
{
    public Dictionary<string, double> Speeds { get; set; } = [];
}
