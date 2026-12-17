namespace DogAI.Core.Images;

/// <summary>
/// One picture drawn in the picture maker, held in memory only. Nothing of it reaches the disk unless the owner picks it
/// (<see cref="ToKeep"/> → <see cref="IPictureStore.AddAsync"/>).
/// </summary>
/// <param name="Number">Counts up from 1 in one picture maker, so the owner can tell tries apart.</param>
/// <param name="Checkpoint">The checkpoint's path inside the checkpoints folder.</param>
/// <param name="Settings">The checkpoint's card as it was when drawing (its VAE and prediction are kept with the picture).</param>
/// <param name="Base">
/// The request as <see cref="ImagePrompt.Compose"/> makes it, at the checkpoint's own step count, with the seed this
/// picture was drawn from. Quality and shape are applied to it (<see cref="Request"/>), never to an already-levelled request:
/// <see cref="PictureLevels.At"/> takes the checkpoint's own step count.
/// </param>
/// <param name="Size">The size it was first drawn at (Small or Normal).</param>
/// <param name="Scale">The hires fix's scale when <paramref name="Quality"/> is Fine: ×1.5, or ×1.25 for a Small picture made
/// larger beside a chat model where only that fitted (<see cref="PictureLevels.LargerScaleAsync"/>).</param>
/// <param name="Moment">The planned moment, for the owner to read; null for a redraw of a kept picture.</param>
/// <param name="KeptId">The <see cref="Picture"/> row this is, when it is already kept.</param>
/// <param name="Place">Where the picture is (its place and light words), kept with a story or chat picture so the next one
/// can be told; null when not known (a kept picture taken back in, a prompt changed by hand that lost them).</param>
/// <param name="Kind">The picture model kind it was drawn with (M33 step 5), or null for an SDXL checkpoint. For a kind,
/// <paramref name="Checkpoint"/> is its model file's name, <paramref name="Settings"/> is never read, and <paramref name="Base"/>
/// is the request as sent (the kind's own size for <paramref name="Shape"/>; no quality level, no hires fix).</param>
/// <param name="Anima">True when its checkpoint is an Anima one (M35), by the file's own header when it was drawn (never its
/// card's family): it is drawn with Anima's shared files and kept as an Anima row. Everything else is as for SDXL.</param>
public sealed record PictureTry(
    int Number,
    string Checkpoint,
    CheckpointSettings Settings,
    ImageRequest Base,
    PictureQuality Quality,
    PictureShape Shape,
    PictureSize Size,
    double Scale,
    byte[] Image,
    int ImageWidth,
    int ImageHeight,
    string? Moment,
    TagNotes Notes,
    long? KeptId = null,
    PicturePlace? Place = null,
    PictureKind? Kind = null,
    bool Anima = false)
{
    /// <summary>What was sent to the engine for this picture (WebP, the way kept pictures are drawn).</summary>
    public ImageRequest Request => Kind is null ? PictureTries.Levelled(Base, Quality, Shape, Size, Scale) : Base.ForKeeping();

    /// <summary>Its level in words ("Standard", "Fine", "Made larger ×1.5").</summary>
    public string LevelTitle => PictureLevels.Title(Quality, Size, Scale);

    /// <summary>What drew it, for the owner: the kind's name, or the checkpoint's file name.</summary>
    public string ModelName => Kind?.Name ?? Path.GetFileNameWithoutExtension(Checkpoint);

    /// <summary>
    /// The row to keep for <paramref name="ownerKind"/> / <paramref name="ownerId"/>. Drawing it again from the row gives
    /// the same picture.
    /// </summary>
    public Picture ToKeep(string ownerKind, long ownerId) => Kind is { } kind
        ? Picture.Of(ownerKind, ownerId, kind, kind.File(PictureFileRole.Model).FileName, kind.File(PictureFileRole.TextEncoder).FileName,
            kind.File(PictureFileRole.Vae).FileName, Request, new ImageResult([Image], ImageFormat.Webp, Base.Seed))
        : Anima
            ? Picture.OfAnima(ownerKind, ownerId, Checkpoint, Request, new ImageResult([Image], ImageFormat.Webp, Base.Seed))
            : Picture.Of(ownerKind, ownerId, Checkpoint, Settings, Request, new ImageResult([Image], ImageFormat.Webp, Base.Seed));

    // Kept beside the picture's bytes, not in the record: a record's fields count when two tries are compared.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], string> Addresses = new();

    /// <summary>
    /// The picture as a data: address for an img tag (from memory; never a file). Made once per picture: the picture
    /// maker reads it for every try on every render, several times a second while a picture is being drawn.
    /// </summary>
    public string Src => Addresses.GetValue(Image, static image => "data:image/webp;base64," + Convert.ToBase64String(image));
}

/// <summary>
/// The picture maker's tries: drawing one, trying again with a new seed, redrawing with one thing changed and the seed kept,
/// and taking a kept picture back in so it can be redrawn. Held in memory; at most <see cref="Max"/>.
/// </summary>
public sealed class PictureTries(IImageEngine engine)
{
    /// <summary>The most tries held at once. Each is 100 to 200 KB; the oldest goes first (never a kept one).</summary>
    public const int Max = 12;

    // A try arrives on a pool thread (DrawAsync goes on after the engine with ConfigureAwait(false)) while the picture maker
    // may be drawing its strip from the list: with a plain List that took DOG.ai down ("Collection was modified", M26 item 8).
    // So, as ImagesSession.Tries: every change is made under the lock and hands out a new list that never changes afterwards.
    private readonly List<PictureTry> _tries = [];
    private IReadOnlyList<PictureTry> _shown = [];
    private readonly Lock _gate = new();
    private int _number;

    /// <summary>The tries, oldest first: a list that never changes after it is handed out (a new one per change).</summary>
    public IReadOnlyList<PictureTry> All => _shown;

    /// <summary>True when the last <see cref="Add"/> had to let an old try go.</summary>
    public bool Dropped { get; private set; }

    public PictureTry Add(PictureTry next)
    {
        lock (_gate)
        {
            var dropped = false;
            _tries.Add(next);
            while (_tries.Count > Max && _tries.FindIndex(t => t.KeptId is null && !ReferenceEquals(t, next)) is var i and >= 0)
            {
                _tries.RemoveAt(i);
                dropped = true;
            }
            Dropped = dropped;
            _shown = [.. _tries];
            return next;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _tries.Clear();
            _shown = [];
        }
    }

    /// <summary>The next try's number (several pictures may arrive at once on pool threads).</summary>
    private int NextNumber() => Interlocked.Increment(ref _number);

    /// <summary>The request sent to the engine: <paramref name="base"/> at a quality, shape and size, drawn as kept pictures are.</summary>
    public static ImageRequest Levelled(ImageRequest @base, PictureQuality quality, PictureShape shape, PictureSize size, double scale = PictureLevels.FineScale) =>
        @base.At(quality, shape, size, scale).ForKeeping();

    /// <summary>
    /// Draws <paramref name="base"/> at a quality and shape with the checkpoint, through the engine (the graphics-card
    /// coordinator in the app), with previews. A seed below zero gets a new one; the try keeps the seed the engine used.
    /// Call it only after the chat model's job has ended.
    /// </summary>
    /// <param name="verdict">What the checkpoint's file is, by its header (M35): an Anima checkpoint is drawn with Anima's shared files.</param>
    public Task<PictureTry> DrawAsync(string imageRoot, string checkpoint, ImageFileVerdict verdict, CheckpointSettings settings, ImageRequest @base,
        PictureQuality quality, PictureShape shape, PictureSize size, string? moment, TagNotes notes, IProgress<ImageProgress>? progress = null,
        CancellationToken ct = default, double scale = PictureLevels.FineScale, PicturePlace? place = null) =>
        DrawAsync(imageRoot, checkpoint, LoraKinds.IsAnima(verdict), settings, @base, quality, shape, size, moment, notes, progress, ct, scale, place);

    /// <summary>
    /// The model a checkpoint's picture is drawn with: an Anima checkpoint's with Anima's shared files (the card's VAE and
    /// prediction are SDXL's and mean nothing to it), any other as its card says. <paramref name="anima"/> is the file's
    /// own header's word, as a try carries it (<see cref="PictureTry.Anima"/>).
    /// </summary>
    public static ImageModel ModelFor(string imageRoot, string checkpoint, CheckpointSettings settings, bool anima) => anima
        ? AnimaFiles.ModelFor(imageRoot, ImageModelCatalog.Normalise(checkpoint))
        : ImageFolders.ModelFor(imageRoot, ImageModelCatalog.Normalise(checkpoint), settings);

    /// <summary>The same for a checkpoint whose kind is already known (a try drawn again carries it: <see cref="PictureTry.Anima"/>).</summary>
    public async Task<PictureTry> DrawAsync(string imageRoot, string checkpoint, bool anima, CheckpointSettings settings, ImageRequest @base,
        PictureQuality quality, PictureShape shape, PictureSize size, string? moment, TagNotes notes, IProgress<ImageProgress>? progress,
        CancellationToken ct, double scale, PicturePlace? place)
    {
        if (quality != PictureQuality.Fine) scale = PictureLevels.FineScale;
        var request = Levelled(@base, quality, shape, size, scale) with { Preview = progress is not null, PreviewEvery = 4 };
        var model = ModelFor(imageRoot, checkpoint, settings, anima);
        if (engine.Model != model) await engine.LoadAsync(model, ct).ConfigureAwait(false);
        var result = await engine.DrawAsync(request, progress, ct).ConfigureAwait(false);
        var image = result.Images[0];
        var pixels = WebpInfo.Read(image);
        return Add(new PictureTry(NextNumber(), ImageModelCatalog.Normalise(checkpoint), settings, @base with { Seed = result.Seed }, quality, shape, size, scale,
            image, pixels?.Width ?? 0, pixels?.Height ?? 0, moment, notes, Place: place, Anima: anima));
    }

    /// <summary>The same plan again with a new seed, at the try's own quality, shape and size.</summary>
    public Task<PictureTry> TryAgainAsync(string imageRoot, PictureTry like, IProgress<ImageProgress>? progress = null, CancellationToken ct = default) =>
        like.Kind is { } kind
            ? DrawKindAsync(imageRoot, kind, like.Base with { Seed = -1 }, like.Shape, like.Moment, progress, ct, like.Place)
            : DrawAsync(imageRoot, like.Checkpoint, like.Anima, like.Settings, like.Base with { Seed = -1 }, like.Quality, like.Shape, like.Size, like.Moment, like.Notes,
                progress, ct, like.Scale, like.Place);

    /// <summary>
    /// Draws <paramref name="base"/> with a picture model kind (M33 step 5): at the kind's own size for
    /// <paramref name="shape"/>, as kept pictures are drawn, with previews when the kind sends them. No quality level and no
    /// hires fix: a kind takes neither. A seed below zero gets a new one; the try keeps the seed the engine used.
    /// </summary>
    public async Task<PictureTry> DrawKindAsync(string imageRoot, PictureKind kind, ImageRequest @base, PictureShape shape, string? moment,
        IProgress<ImageProgress>? progress = null, CancellationToken ct = default, PicturePlace? place = null)
    {
        var (width, height) = kind.Size(shape);
        @base = @base with { Width = width, Height = height };
        if (kind.Problems(@base) is { Count: > 0 } problems) throw new InvalidOperationException(string.Join(" ", problems));
        var request = @base.ForKeeping() with { Preview = progress is not null && kind.Previews, PreviewEvery = 4 };
        var model = PictureKinds.ModelFor(imageRoot, kind);
        if (engine.Model != model) await engine.LoadAsync(model, ct).ConfigureAwait(false);
        var result = await engine.DrawAsync(request, progress, ct).ConfigureAwait(false);
        var image = result.Images[0];
        var pixels = WebpInfo.Read(image);
        return Add(new PictureTry(NextNumber(), kind.File(PictureFileRole.Model).FileName, KindCard, @base with { Seed = result.Seed },
            PictureQuality.Standard, shape, PictureSize.Normal, PictureLevels.FineScale, image, pixels?.Width ?? 0, pixels?.Height ?? 0, moment,
            TagNotes.None, Place: place, Kind: kind));
    }

    /// <summary>The card a kind's try carries: never read (a kind's numbers are its own), there because a try has one.</summary>
    private static CheckpointSettings KindCard { get; } = CheckpointSettings.ForFamily(ImageFamily.Sdxl);

    /// <summary>
    /// Make larger: the same picture (same seed, prompt and size) redrawn with a hires fix at <paramref name="scale"/>, so
    /// the layout stays and the detail grows. The same seed at a larger size would be another picture, so it is never
    /// simply drawn larger. A new try; the one it came from is not touched.
    /// </summary>
    public Task<PictureTry> MakeLargerAsync(string imageRoot, PictureTry from, double scale, IProgress<ImageProgress>? progress = null, CancellationToken ct = default)
    {
        if (from.Kind is { } kind) throw new InvalidOperationException($"{kind.Name} doesn’t take the hires fix, so its pictures can’t be made larger.");
        if (!PictureLevels.CanMakeLarger(from.Quality)) throw new InvalidOperationException("This picture is already as large as **Larger** can make it.");
        return DrawAsync(imageRoot, from.Checkpoint, from.Anima, from.Settings, from.Base, PictureQuality.Fine, from.Shape, from.Size, from.Moment, from.Notes,
            progress, ct, scale, from.Place);
    }

    /// <summary>
    /// The same picture with things changed: the prompt, the quality, the shape, the LoRAs, and the seed as the seed row
    /// says (null here keeps it; the maker's Edit and redraw starts on New seed since M28). With the seed kept, a changed quality alone gives the same picture drawn faster or finer
    /// (with the Euler sampler); anything else changes more. It is always a new try: the one it came from is not touched.
    /// </summary>
    /// <param name="loras">The LoRAs and strengths to draw with; null keeps the try's own. A LoRA's trigger words stay in the
    /// prompt until the owner takes them out.</param>
    /// <param name="seed">The seed row's choice; null keeps the try's own seed.</param>
    public Task<PictureTry> RedrawAsync(string imageRoot, PictureTry from, string prompt, PictureQuality quality, PictureShape shape, PictureSize size,
        IReadOnlyList<LoraUse>? loras = null, SeedChoice? seed = null, IProgress<ImageProgress>? progress = null, CancellationToken ct = default)
    {
        prompt = string.Join(' ', prompt.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Trim();
        if (prompt.Length == 0) throw new InvalidOperationException("The prompt is empty.");
        // A kind's picture (M33 step 5): the prompt, the shape and the seed. It takes no quality level, size or LoRAs.
        if (from.Kind is { } kind)
            return DrawKindAsync(imageRoot, kind, from.Base with { Prompt = prompt, Seed = (seed ?? SeedChoice.Keep).For(from.Base.Seed) }, shape,
                prompt == from.Base.Prompt ? from.Moment : null, progress, ct, from.Place is { } kept && kept.StillIn(prompt) ? kept : null);
        var @base = from.Base with
        {
            Prompt = prompt,
            Loras = loras is null ? from.Base.Loras : [.. loras],
            Seed = (seed ?? SeedChoice.Keep).For(from.Base.Seed),
        };
        // A picture made larger keeps its scale while it stays at its size; any other Fine is ×1.5.
        var scale = from.Quality == PictureQuality.Fine && size == from.Size ? from.Scale : PictureLevels.FineScale;
        return DrawAsync(imageRoot, from.Checkpoint, from.Anima, from.Settings, @base, quality, shape, size,
            prompt == from.Base.Prompt ? from.Moment : null, prompt == from.Base.Prompt ? from.Notes : TagNotes.None, progress, ct, scale,
            from.Place is { } place && place.StillIn(prompt) ? place : null);
    }

    /// <summary>
    /// Takes a kept picture back in, so it can be redrawn. <paramref name="card"/> is its checkpoint's card now; only its
    /// step count is used, to tell which quality the picture was drawn at (Fine has a hires fix; Draft has fewer steps than
    /// the card). The picture's own VAE and prediction are kept.
    /// </summary>
    public PictureTry Adopt(Picture kept, CheckpointSettings card)
    {
        // A kind's kept picture (M33 step 5) comes back as its own request, its kind and its shape.
        if (PictureKinds.Of(kept.Kind) is { } kind)
            return Add(new PictureTry(NextNumber(), kept.Checkpoint, KindCard, kept.ToRequest(), PictureQuality.Standard, ShapeOf(kept.Width, kept.Height),
                PictureSize.Normal, PictureLevels.FineScale, kept.Image ?? [], kept.ImageWidth, kept.ImageHeight, null, TagNotes.None, kept.Id, Kind: kind));
        var level = BaseOf(kept, card.Steps);
        var settings = card with { Vae = kept.Vae, Prediction = kept.Prediction };
        return Add(new PictureTry(NextNumber(), kept.Checkpoint, settings, level.Base, level.Quality, level.Shape, level.Size, level.Scale,
            kept.Image ?? [], kept.ImageWidth, kept.ImageHeight, null, TagNotes.None, kept.Id, Anima: kept.Kind == PictureModelKind.Anima));
    }

    /// <summary>
    /// A kept picture's request at the checkpoint's own step count, and the level it was drawn at. The size comes first,
    /// from the row's own width and height (the first pass, never the image's): a Small picture made larger is a hires
    /// fix at 640 × 960, not Fine (a hires fix at Normal's size). <see cref="Levelled"/> of what it gives is the row's
    /// own request.
    /// </summary>
    public static KeptLevel BaseOf(Picture kept, int cardSteps)
    {
        var (shape, size) = PictureLevels.Of(kept.Width, kept.Height) ?? (ShapeOf(kept.Width, kept.Height), PictureSize.Normal);
        var request = kept.ToRequest() with { Hires = null };
        if (kept.Hires is { } hires) return new(request, PictureQuality.Fine, shape, size, hires.Scale);
        if (kept.Steps != cardSteps && kept.Steps == PictureLevels.DraftSteps(cardSteps))
            return new(request with { Steps = cardSteps }, PictureQuality.Draft, shape, size, PictureLevels.FineScale);
        // Drawn at the card's own count, or at a count the card no longer has: Standard at the picture's own count.
        return new(request, PictureQuality.Standard, shape, size, PictureLevels.FineScale);
    }

    /// <summary>The shape of a size: by its own pixels, or for a size typed by hand by which side is longer.</summary>
    public static PictureShape ShapeOf(int width, int height) =>
        PictureLevels.Of(width, height)?.Shape ?? (width > height ? PictureShape.Wide : width < height ? PictureShape.Tall : PictureShape.Square);
}

/// <summary>What <see cref="PictureTries.BaseOf"/> reads from a kept picture.</summary>
/// <param name="Scale">The hires fix's scale when <paramref name="Quality"/> is Fine.</param>
public sealed record KeptLevel(ImageRequest Base, PictureQuality Quality, PictureShape Shape, PictureSize Size, double Scale);

/// <summary>
/// The one kept picture of a character or persona: the portrait in use, which Edit and redraw starts from later. Called
/// after the owner is saved (a new one has no id before), so a cancelled edit leaves nothing.
/// </summary>
public static class Portraits
{
    /// <summary>
    /// Makes <paramref name="chosen"/> the owner's only kept picture, or keeps none when it is null (the picture was removed
    /// or came from a file). The new row is added before the old ones go, so a failure leaves the old picture kept.
    /// Returns the id of the row kept, or null.
    /// </summary>
    /// <exception cref="InvalidOperationException">The picture could not be kept (see <see cref="Picture.Problems"/>).</exception>
    public static async Task<long?> KeepAsync(IPictureStore store, string ownerKind, long ownerId, PictureTry? chosen, CancellationToken ct = default)
    {
        var existing = await store.ListAsync(ownerKind, ownerId, ct).ConfigureAwait(false);
        long? keep = chosen switch
        {
            null => null,
            // The kept picture chosen again: nothing new to write.
            { KeptId: { } same } when existing.Any(p => p.Id == same) => same,
            _ => (await store.AddAsync(chosen.ToKeep(ownerKind, ownerId), ct).ConfigureAwait(false)).Id,
        };
        foreach (var old in existing)
            if (old.Id != keep) await store.DeleteAsync(old.Id, ct).ConfigureAwait(false);
        return keep;
    }
}
