using DogAI.Core.Images;

namespace DogAI.Tests;

/// <summary>
/// M26 item 8: the picture maker took DOG.ai down ("Collection was modified … PictureMaker.&lt;Strip&gt;") when a try arrived
/// on a pool thread while the page drew the strip from the same list. <see cref="PictureTries.All"/> is now a list that never
/// changes after it is handed out, as <see cref="ImagesSession.Tries"/> is.
/// </summary>
public sealed class PictureTriesThreadTests
{
    private static readonly CheckpointSettings Illustrious = CheckpointSettings.ForFamily(ImageFamily.Illustrious);
    private const string Root = @"C:\models\image";
    private static ImageRequest Base() => ImagePrompt.Compose(Illustrious, "1girl, silver hair", seed: -1, rating: PictureRating.General);

    private static PictureTry Made(int number, long? kept = null) =>
        new(number, "il.safetensors", Illustrious, Base() with { Seed = number }, PictureQuality.Draft, PictureShape.Tall, PictureSize.Small,
            PictureLevels.FineScale, KeptPictureTests.Webp(64, 96, 100, number), 64, 96, null, TagNotes.None, kept);

    [Fact]
    public async Task Tries_added_from_other_threads_never_break_a_reader_and_keep_their_rules()
    {
        var tries = new PictureTries(new PortraitTests.WebpEngine());
        var kept = tries.Add(Made(-1, kept: 7)); // a kept try is never let go
        using var stop = new CancellationTokenSource();
        var reads = 0L;
        Exception? failure = null;

        // The page: draws the strip again and again from whatever the list is now.
        var reader = new Thread(() =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var all = tries.All;
                    var count = 0;
                    foreach (var t in all)
                    {
                        _ = t.Number;
                        count++;
                    }
                    Assert.Equal(all.Count, count); // the list read is the list counted: it never changed underneath
                    _ = tries.All.LastOrDefault();
                    Interlocked.Increment(ref reads);
                }
            }
            catch (Exception e)
            {
                failure = e;
            }
        }) { IsBackground = true }; // a failed test must never keep the test run alive
        reader.Start();

        // Pictures arriving on pool threads, as DrawAsync's Add does after the engine answers. (Whether the newest stays is
        // checked once they are done: meanwhile another thread's Add may rightly let it go.)
        const int perThread = 400;
        try
        {
            var writers = Enumerable.Range(0, 4).Select(w => Task.Run(() =>
            {
                for (var i = 0; i < perThread; i++) tries.Add(Made(w * 10_000 + i));
            })).ToArray();
            await Task.WhenAll(writers);
        }
        finally
        {
            stop.Cancel();
            reader.Join(TimeSpan.FromSeconds(10));
        }

        Assert.Null(failure);
        Assert.True(Interlocked.Read(ref reads) > 0);
        var newest = tries.Add(Made(99_999));
        Assert.Contains(newest, tries.All); // the newest is never the one let go
        Assert.Equal(PictureTries.Max, tries.All.Count); // the kept one and the newest eleven
        Assert.Contains(kept, tries.All);
        Assert.True(tries.Dropped);
    }

    [Fact]
    public async Task Pictures_drawn_at_once_get_numbers_of_their_own()
    {
        var tries = new PictureTries(new PortraitTests.WebpEngine());
        await tries.DrawAsync(Root, "il.safetensors", Illustrious, Base(), PictureQuality.Draft, PictureShape.Tall, PictureSize.Small, null, TagNotes.None);
        var numbers = new System.Collections.Concurrent.ConcurrentBag<int>();
        // The numbers are given where the tries are added; many at once must still count up without a repeat.
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 50; i++) numbers.Add(tries.Adopt(KeptRow(i), Illustrious).Number);
        })));
        Assert.Equal(400, numbers.Distinct().Count());
        Assert.DoesNotContain(1, numbers); // the first drawn try kept its number
    }

    [Fact]
    public void Clear_hands_out_a_new_empty_list_and_leaves_the_old_one_whole()
    {
        var tries = new PictureTries(new PortraitTests.WebpEngine());
        tries.Add(Made(1));
        tries.Add(Made(2));
        var before = tries.All;
        tries.Clear();
        Assert.Empty(tries.All);
        Assert.Equal(2, before.Count);
        tries.Add(Made(3));
        Assert.Equal(2, before.Count);
        Assert.Single(tries.All);
    }

    private static Picture KeptRow(int seed)
    {
        var row = Made(seed + 1).ToKeep(PictureOwners.Character, 1);
        row.Id = 1000 + seed;
        return row;
    }
}
