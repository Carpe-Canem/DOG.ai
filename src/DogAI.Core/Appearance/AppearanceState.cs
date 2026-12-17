using DogAI.Core.Settings;

namespace DogAI.Core.Appearance;

/// <summary>
/// What the owner can change about how things look. Since M42 there is one look (Workbench, dark), so only whether
/// spoken lines and actions are colored is left. UI subscribes to <see cref="Changed"/> and re-renders.
/// </summary>
public sealed class AppearanceState
{
    private readonly ISettingsStore _store;

    public AppearanceState(ISettingsStore store) => _store = store;

    /// <summary>Whether spoken lines and actions are coloured in character chats, group chats and stories.</summary>
    public bool SpeechColours { get; private set; } = true;

    public event Action? Changed;

    public async Task SetSpeechColoursAsync(bool on, CancellationToken ct = default)
    {
        if (on == SpeechColours) return;
        SpeechColours = on;
        Changed?.Invoke();
        await _store.SaveAsync(await _store.LoadAsync(ct) with { SpeechColours = on }, ct);
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var settings = await _store.LoadAsync(ct);
        SpeechColours = settings.SpeechColours;
        Changed?.Invoke();
    }
}
