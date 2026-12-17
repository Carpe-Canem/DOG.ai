using DogAI.Core.Settings;

namespace DogAI.Tests;

/// <summary>M43 step 3: Settings › Windows › Interface size, its keys and Ctrl+scroll.</summary>
public class InterfaceSizeTests
{
    private static string Src(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DogAI.sln"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", relative));
    }

    [Fact]
    public void The_sizes_are_the_browser_controls_own_zoom_steps_from_90_to_150()
    {
        Assert.Equal([90, 100, 110, 125, 150], InterfaceSize.Steps);
        Assert.Contains(InterfaceSize.Default, InterfaceSize.Steps);
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(0, 100)]
    [InlineData(-5, 100)]
    [InlineData(20, 90)]
    [InlineData(104, 100)]
    [InlineData(106, 110)]
    [InlineData(118, 125)]
    [InlineData(175, 150)]
    [InlineData(500, 150)]
    public void A_saved_value_reads_as_the_nearest_size(int saved, int held) => Assert.Equal(held, InterfaceSize.Held(saved));

    [Theory]
    [InlineData(1.0, 100)]
    [InlineData(1.1, 110)]
    [InlineData(1.25, 125)]
    [InlineData(1.75, 150)]
    [InlineData(2.0, 150)]
    [InlineData(0.8, 90)]
    [InlineData(0.25, 90)]
    public void Ctrl_scroll_past_either_end_stays_at_the_end(double factor, int percent) =>
        Assert.Equal(percent, InterfaceSize.OfFactor(factor));

    [Theory]
    [InlineData(100, SizeKey.Larger, 110)]
    [InlineData(125, SizeKey.Larger, 150)]
    [InlineData(150, SizeKey.Larger, 150)]
    [InlineData(100, SizeKey.Smaller, 90)]
    [InlineData(90, SizeKey.Smaller, 90)]
    [InlineData(150, SizeKey.Reset, 100)]
    [InlineData(90, SizeKey.Reset, 100)]
    public void The_keys_step_through_the_sizes(int from, SizeKey key, int to) => Assert.Equal(to, InterfaceSize.After(from, key));

    [Fact]
    public async Task A_size_is_saved_and_read_back_and_another_setting_is_never_undone()
    {
        var store = new VoiceFlowTests.MemorySettings();
        var size = new InterfaceSize(store);
        await size.LoadAsync();
        Assert.Equal(100, size.Percent);

        var changed = 0;
        size.Changed += () => changed++;
        // Another part of Settings saves after this object read the settings: its change must stay.
        store.Current = store.Current with { TrayIcon = true };
        await size.SetAsync(125);
        Assert.Equal(125, store.Current.InterfaceSize);
        Assert.True(store.Current.TrayIcon);
        Assert.Equal(1, changed);

        await size.SetAsync(125);
        Assert.Equal(1, changed);

        var again = new InterfaceSize(store);
        await again.LoadAsync();
        Assert.Equal(125, again.Percent);
        Assert.Equal(1.25, again.Factor);

        store.Current = store.Current with { InterfaceSize = 137 };
        await again.LoadAsync();
        Assert.Equal(125, again.Percent);
    }

    private sealed class SlowStore : ISettingsStore
    {
        public AppSettings Current { get; private set; } = new();
        private int _calls;
        public async Task<AppSettings> LoadAsync(CancellationToken ct = default)
        {
            // The first load takes longest, so an unordered save of the first size would finish last.
            await Task.Delay(Interlocked.Increment(ref _calls) == 1 ? 120 : 5, ct);
            return Current;
        }
        public Task SaveAsync(AppSettings settings, CancellationToken ct = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_quick_turn_of_the_wheel_leaves_the_last_size_saved()
    {
        var store = new SlowStore();
        var size = new InterfaceSize(store);
        await Task.WhenAll(size.SetAsync(110), size.SetAsync(125), size.SetAsync(150));
        Assert.Equal(150, size.Percent);
        Assert.Equal(150, store.Current.InterfaceSize);
    }

    [Fact]
    public async Task One_press_reported_by_the_window_and_the_page_steps_once()
    {
        var size = new InterfaceSize();
        var t = DateTimeOffset.Parse("2026-12-17T10:00:00Z");
        Assert.True(await size.PressAsync(SizeKey.Larger, "window", t));
        Assert.False(await size.PressAsync(SizeKey.Larger, "page", t.AddMilliseconds(40)));
        Assert.Equal(110, size.Percent);

        // Two presses from the same side, however quick, are two presses.
        Assert.True(await size.PressAsync(SizeKey.Larger, "window", t.AddMilliseconds(100)));
        Assert.True(await size.PressAsync(SizeKey.Larger, "window", t.AddMilliseconds(150)));
        Assert.Equal(150, size.Percent);

        // Another key from the other side is another press; so is the same key once the moment has passed.
        Assert.True(await size.PressAsync(SizeKey.Reset, "page", t.AddMilliseconds(160)));
        Assert.Equal(100, size.Percent);
        Assert.True(await size.PressAsync(SizeKey.Smaller, "page", t.AddMilliseconds(400)));
        Assert.True(await size.PressAsync(SizeKey.Smaller, "window", t.AddMilliseconds(700)));
        Assert.Equal(90, size.Percent);
    }

    [Fact]
    public void A_restore_keeps_this_PCs_size() =>
        Assert.Contains("\"InterfaceSize\"", Src(Path.Combine("DogAI.Data", "DatabaseBackup.cs")));

    [Fact]
    public void Both_the_window_and_the_page_listen_for_the_keys_and_the_window_follows_ctrl_scroll()
    {
        var window = Src(Path.Combine("DogAI.App", "MainWindow.xaml.cs"));
        Assert.Contains("ZoomFactorChanged", window);
        Assert.Contains("PressAsync(key.Value, \"window\"", window);
        Assert.Contains("e.Handled = true", window);
        Assert.Contains("<SizeKeys />", Src(Path.Combine("DogAI.UI", "Layout", "MainLayout.razor")));
        Assert.Contains("\"page\"", Src(Path.Combine("DogAI.UI", "Components", "SizeKeys.razor")));
        Assert.Contains("watchSizeKeys", Src(Path.Combine("DogAI.UI", "wwwroot", "js", "chat.js")));
    }

    [Fact]
    public void Settings_finds_it_and_its_list_has_every_size()
    {
        Assert.Contains(SettingsCatalog.Search("zoom"), e => e.Anchor == "set-interface-size");
        Assert.Contains(SettingsCatalog.Search("interface size"), e => e.Anchor == "set-interface-size");
        var page = Src(Path.Combine("DogAI.UI", "Pages", "Settings.razor"));
        Assert.Contains("id=\"set-interface-size\"", page);
        Assert.Contains("InterfaceSize.Steps", page);
        Assert.Equal("100 % (default)", InterfaceSize.Title(100));
        Assert.Equal("125 %", InterfaceSize.Title(125));
    }
}
