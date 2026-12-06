using DogAI.Core.Images;
using DogAI.Core.Models;

namespace DogAI.Tests;

/// <summary>M27 step 2: the checkpoint picked in the picture maker, held in memory for the rest of the run.</summary>
public sealed class MakerCheckpointTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    private static string Maker => File.ReadAllText(Path.Combine(Root, "src", "DogAI.UI", "Components", "Images", "PictureMaker.razor"));

    private static readonly IReadOnlyList<string> Installed = ["a.safetensors", "sub/b.safetensors", "c.safetensors"];

    /// <summary>Counts every save: holding a checkpoint must write nothing.</summary>
    private sealed class CountingStore : IDocumentStore
    {
        public int Saves;
        private readonly MemoryDocumentStore _inner = new();
        public Task<T?> LoadAsync<T>(string key, CancellationToken ct = default) where T : class => _inner.LoadAsync<T>(key, ct);
        public Task SaveAsync<T>(string key, T value, CancellationToken ct = default) where T : class
        {
            Interlocked.Increment(ref Saves);
            return _inner.SaveAsync(key, value, ct);
        }
    }

    [Fact]
    public void It_holds_nothing_that_could_be_saved()
    {
        // Memory only: no store is given to it, and no constructor takes one.
        Assert.All(typeof(MakerCheckpoint).GetConstructors(), c => Assert.Empty(c.GetParameters()));
        Assert.DoesNotContain(typeof(MakerCheckpoint).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
            f => typeof(IDocumentStore).IsAssignableFrom(f.FieldType));
    }

    [Fact]
    public async Task Nothing_held_gives_the_Settings_checkpoint()
    {
        var catalog = new ImageModelCatalog(new MemoryDocumentStore());
        var held = new MakerCheckpoint();
        Assert.Equal("a.safetensors", held.Among(Installed, catalog)); // Pick automatically: the first
        await catalog.ChooseAsync("c.safetensors");
        Assert.Equal("c.safetensors", held.Among(Installed, catalog));
        Assert.Null(held.Among([], catalog));
    }

    [Fact]
    public async Task A_held_checkpoint_wins_while_its_file_is_there_and_falls_back_while_it_is_not()
    {
        var catalog = new ImageModelCatalog(new MemoryDocumentStore());
        await catalog.ChooseAsync("c.safetensors");
        var held = new MakerCheckpoint();
        held.Hold("sub\\b.safetensors", Installed, catalog);
        Assert.Equal("sub/b.safetensors", held.Held);
        Assert.Equal("sub/b.safetensors", held.Among(Installed, catalog));
        // Found whatever the case; the installed spelling is handed back (the maker matches its own list by it).
        Assert.Equal("SUB/B.safetensors", held.Among(["a.safetensors", "SUB/B.safetensors", "c.safetensors"], catalog));

        // Its file gone: the Settings one, and the hold stays for when the file comes back.
        Assert.Equal("c.safetensors", held.Among(["a.safetensors", "c.safetensors"], catalog));
        Assert.Equal("sub/b.safetensors", held.Held);
        Assert.Equal("sub/b.safetensors", held.Among(Installed, catalog));
    }

    [Fact]
    public async Task Picking_the_Settings_checkpoint_again_follows_Settings_again()
    {
        var catalog = new ImageModelCatalog(new MemoryDocumentStore());
        await catalog.ChooseAsync("c.safetensors");
        var held = new MakerCheckpoint();
        held.Hold("a.safetensors", Installed, catalog);
        held.Hold("c.safetensors", Installed, catalog);
        Assert.Null(held.Held);
        await catalog.ChooseAsync("sub/b.safetensors");
        Assert.Equal("sub/b.safetensors", held.Among(Installed, catalog));

        // With Pick automatically, the first checkpoint is Settings' own.
        var auto = new ImageModelCatalog(new MemoryDocumentStore());
        held.Hold("a.safetensors", Installed, auto);
        Assert.Null(held.Held);
        Assert.False(MakerCheckpoint.DiffersFromSettings("a.safetensors", Installed, auto));
        Assert.True(MakerCheckpoint.DiffersFromSettings("c.safetensors", Installed, auto));
    }

    [Fact]
    public async Task Holding_never_changes_Settings_the_Pictures_default_or_the_Images_section_and_writes_nothing()
    {
        var store = new CountingStore();
        var catalog = new ImageModelCatalog(store);
        await catalog.ChooseAsync("a.safetensors");
        var images = new ImagesMemory(store);
        var saves = store.Saves;

        var held = new MakerCheckpoint();
        held.Hold("c.safetensors", Installed, catalog);
        _ = held.Among(Installed, catalog);

        Assert.Equal("a.safetensors", catalog.Chosen);
        Assert.Equal("a.safetensors", catalog.ChosenAmong(Installed));
        Assert.Null(images.Checkpoint);
        Assert.Equal(saves, store.Saves);
    }

    [Fact]
    public void The_maker_lists_checkpoints_by_name_and_never_chooses_one_for_Settings()
    {
        var maker = Maker;
        Assert.Contains("id=\"maker-checkpoint\"", maker);
        // Since M33 step 5 the maker asks Pick (a kind in story and chat makers, else the checkpoint, as Among gives it).
        Assert.Contains("MakerChoice.Pick(", maker);
        Assert.Contains("MakerChoice.Hold(", maker);
        Assert.Contains("MakerChoice.HoldKind(", maker);
        Assert.DoesNotContain("ChooseKindAsync", maker);
        Assert.DoesNotContain("ChooseAsync", maker);
        Assert.DoesNotContain("SetPreferencesAsync", maker);
        Assert.DoesNotContain("ImagesMemory", maker);
        // Off while a picture is planned or drawn, and while a plan built from the other card waits in the review.
        Assert.Contains("disabled=\"@(Busy || _review is not null)\"", maker);
        // Try again, Make larger and Edit and redraw keep each try's own checkpoint.
        // (and, since M35 step 3, its own kind: an Anima try is drawn again as Anima).
        Assert.Contains("_tries.DrawAsync(_root!, like.Checkpoint, like.Anima, like.Settings", maker);
    }

    [Fact]
    public void The_app_registers_it_once_as_a_singleton()
    {
        var app = File.ReadAllText(Path.Combine(Root, "src", "DogAI.App", "App.xaml.cs"));
        Assert.Contains("services.AddSingleton<DogAI.Core.Images.MakerCheckpoint>();", app);
    }
}
