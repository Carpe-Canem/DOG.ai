namespace DogAI.Core.Settings;

/// <summary>The three keys that change the interface size: Ctrl+= (larger), Ctrl+− (smaller) and Ctrl+0 (back to 100 %).</summary>
public enum SizeKey { Larger, Smaller, Reset }

/// <summary>
/// Settings › Windows › <b>Interface size</b>: how large DOG.ai draws everything, as the browser control's own page zoom
/// (so text, icons and canvases are drawn at the larger size, never stretched). Kept as <see cref="AppSettings.InterfaceSize"/>,
/// one of this PC's own settings (a restore keeps it, since another PC's screen may want another size). The window applies
/// it and follows Ctrl+scroll, Ctrl+= / Ctrl+− / Ctrl+0 and the Settings list through this one object.
/// </summary>
public sealed class InterfaceSize(ISettingsStore? store = null)
{
    /// <summary>The sizes offered, in percent. They are the browser control's own zoom steps, so Ctrl+scroll lands on them too.</summary>
    public static IReadOnlyList<int> Steps { get; } = [90, 100, 110, 125, 150];

    public const int Default = 100;

    /// <summary>Two reports of one key press (the window's and the page's) closer than this are one press.</summary>
    public static readonly TimeSpan SamePress = TimeSpan.FromMilliseconds(200);

    private SizeKey? _lastKey;
    private string? _lastFrom;
    private DateTimeOffset _lastAt;

    /// <summary>The size in percent, always one of <see cref="Steps"/>.</summary>
    public int Percent { get; private set; } = Default;

    /// <summary>What the browser control's zoom factor should be.</summary>
    public double Factor => Percent / 100.0;

    public event Action? Changed;

    /// <summary>The nearest size offered: a saved value that is no step (a damaged or hand-edited document) reads as the nearest, nothing as 100 %.</summary>
    public static int Held(double percent) =>
        double.IsFinite(percent) && percent > 0 ? Steps.MinBy(s => Math.Abs(s - percent)) : Default;

    /// <summary>The size a zoom factor (1.25) stands for: the nearest step, so Ctrl+scroll past either end stays at the end.</summary>
    public static int OfFactor(double factor) => Held(factor * 100);

    /// <summary>The size after a key: one step up or down (staying at the ends), or 100 %.</summary>
    public static int After(int percent, SizeKey key)
    {
        var i = IndexOf(Held(percent));
        return key switch
        {
            SizeKey.Larger => Steps[Math.Min(i + 1, Steps.Count - 1)],
            SizeKey.Smaller => Steps[Math.Max(i - 1, 0)],
            _ => Default,
        };
    }

    /// <summary>"125 %", with "(default)" after 100.</summary>
    public static string Title(int percent) => percent == Default ? $"{percent} % (default)" : $"{percent} %";

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (store is null) return;
        var saved = (await store.LoadAsync(ct)).InterfaceSize;
        Percent = Held(saved);
        Changed?.Invoke();
    }

    /// <summary>Sets and saves a size (held to the nearest step). Nothing happens when it is the size already.</summary>
    public async Task SetAsync(int percent, CancellationToken ct = default)
    {
        var next = Held(percent);
        if (next == Percent) return;
        Percent = next;
        Changed?.Invoke();
        if (store is null) return;
        // One save at a time, each writing the size as it is then: a quick turn of the wheel sends many changes, and
        // saves finishing out of order must not leave an older size saved. Load again first and change only this
        // setting, so a copy read earlier never undoes another one.
        await _saving.WaitAsync(ct);
        try { await store.SaveAsync(await store.LoadAsync(ct) with { InterfaceSize = Percent }, ct); }
        finally { _saving.Release(); }
    }

    private readonly SemaphoreSlim _saving = new(1, 1);

    /// <summary>
    /// A size key, reported by the window (<paramref name="from"/> "window") or the page ("page"). The browser control
    /// reports Ctrl keys to the window first, and the page may see the same press too: a report of the same key from the
    /// other side within <see cref="SamePress"/> is that press again and does nothing. Answers whether it was acted on.
    /// </summary>
    public async Task<bool> PressAsync(SizeKey key, string from, DateTimeOffset now, CancellationToken ct = default)
    {
        if (_lastKey == key && _lastFrom != from && now - _lastAt < SamePress)
        {
            // The other side's report of that press: used up, so the next report is a press of its own.
            _lastKey = null;
            return false;
        }
        _lastKey = key;
        _lastFrom = from;
        _lastAt = now;
        await SetAsync(After(Percent, key), ct);
        return true;
    }

    private static int IndexOf(int step)
    {
        for (var i = 0; i < Steps.Count; i++) if (Steps[i] == step) return i;
        return IndexOf(Default);
    }
}
