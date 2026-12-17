using System.Text.Json;
using DogAI.Core.Appearance;
using DogAI.Core.Settings;

namespace DogAI.Tests;

/// <summary>Since M42 there is one look (Workbench, dark). What is left to choose is whether speech is colored.</summary>
public class AppearanceStateTests
{
    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Value { get; set; } = new();
        public Task<AppSettings> LoadAsync(CancellationToken ct = default) => Task.FromResult(Value);
        public Task SaveAsync(AppSettings settings, CancellationToken ct = default) { Value = settings; return Task.CompletedTask; }
    }

    [Fact]
    public async Task Speech_colors_are_on_by_default_saved_and_announced()
    {
        var store = new MemoryStore { Value = new AppSettings { ModelsDirectory = @"D:\m" } };
        var state = new AppearanceState(store);
        await state.LoadAsync();
        Assert.True(state.SpeechColours);

        var changes = 0;
        state.Changed += () => changes++;
        await state.SetSpeechColoursAsync(false);
        await state.SetSpeechColoursAsync(false);

        Assert.Equal(1, changes);
        Assert.Equal(new AppSettings { ModelsDirectory = @"D:\m", SpeechColours = false }, store.Value);
    }

    [Fact]
    public void Settings_saved_with_another_look_still_load_and_the_look_is_dropped()
    {
        // A settings document written before M42 holds "Skin" and "Theme": they are ignored (the app is Workbench dark).
        var old = JsonSerializer.Deserialize<AppSettings>("""{ "ModelsDirectory": "D:\\m", "Skin": "playhouse", "Theme": "light", "SpeechColours": false }""");
        Assert.NotNull(old);
        Assert.Equal(@"D:\m", old.ModelsDirectory);
        Assert.False(old.SpeechColours);
        Assert.DoesNotContain("Skin", JsonSerializer.Serialize(old));
        Assert.DoesNotContain("Theme", JsonSerializer.Serialize(old));
    }
}
