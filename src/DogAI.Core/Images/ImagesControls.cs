using DogAI.Core.Models;

namespace DogAI.Core.Images;

/// <summary>
/// The Images section's Sampling fold and VAE: the numbers a checkpoint is drawn with there. They start as the
/// checkpoint's own settings card says and are remembered per checkpoint once the owner changes one.
/// </summary>
/// <param name="Vae">A file in the vae folder, by its path inside it; null for the VAE inside the checkpoint.</param>
public sealed record ImagesSampling(string Sampler, string? Scheduler, int Steps, double Guidance, int? ClipSkip, string? Vae = null)
{
    /// <summary>What the checkpoint's settings card says.</summary>
    public static ImagesSampling Of(CheckpointSettings card) => new(card.Sampler,
        string.IsNullOrWhiteSpace(card.Scheduler) ? null : card.Scheduler, card.Steps, card.Guidance, card.ClipSkip,
        string.IsNullOrWhiteSpace(card.Vae) ? null : ImageModelCatalog.Normalise(card.Vae));

    /// <summary>A picture model kind's own numbers (M33 step 4): its page's sampling, no clip skip, no separate VAE.</summary>
    public static ImagesSampling Of(PictureKind kind) => new(kind.Sampling.Sampler, kind.Sampling.Scheduler, kind.Sampling.Steps, kind.Sampling.Guidance, null);

    /// <summary>What is wrong with these numbers in plain words, or nothing.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(Sampler)) problems.Add("Choose a sampler.");
        else if (Sampler.Length > ImagesControls.MaxNameLength) problems.Add("That sampler's name is too long.");
        if (Scheduler is { Length: > ImagesControls.MaxNameLength }) problems.Add("That scheduler's name is too long.");
        if (Steps is < 1 or > ImageRequest.MaxSteps) problems.Add($"Steps must be between 1 and {ImageRequest.MaxSteps}.");
        if (Guidance is < 0 or > 30 || double.IsNaN(Guidance)) problems.Add("Guidance must be between 0 and 30.");
        if (ClipSkip is < 1 or > 12) problems.Add("Clip skip must be between 1 and 12.");
        if (Vae is not null && !ImageRequest.IsSafeRelativePath(Vae)) problems.Add("The VAE must be a file in the vae folder.");
        return problems;
    }
}

/// <summary>
/// Every control of the Images section except the two prompt boxes and the checkpoint: what the side panel's folds
/// hold. This is what <see cref="ImagesMemory"/> remembers. The prompts are not part of it on purpose: a prompt
/// reaches the disk only inside a kept picture's row, or as a saved prompt the owner chose to save.
/// </summary>
/// <param name="Loras">The ticked LoRAs, each as its path inside the loras folder, with its strength.</param>
/// <param name="Seed">The seed to draw with; null for a new one at every Draw.</param>
/// <param name="HiresOn">Whether the hires fix is used. <paramref name="Hires"/> keeps its numbers while it is off.</param>
/// <param name="Count">Pictures per Draw, 1 to <see cref="ImageRequest.MaxCount"/>.</param>
public sealed record ImagesControls(
    ImagesSampling Sampling,
    int Width,
    int Height,
    IReadOnlyList<LoraUse> Loras,
    long? Seed,
    bool HiresOn,
    HiresFix Hires,
    int Count)
{
    public const int MaxLoras = 20, MaxNameLength = 40;

    /// <summary>The shape a new Images section starts with: Tall, the one people are drawn in.</summary>
    public const PictureShape StartShape = PictureShape.Tall;

    /// <summary>
    /// The controls before the owner has changed anything: the checkpoint's own card, the starting shape at
    /// <paramref name="size"/> (Settings › Pictures, "Start pictures at"), no LoRAs, a new seed each time, hires fix off
    /// (with the numbers Fine uses, ready for when it is switched on), one picture.
    /// </summary>
    public static ImagesControls StartFor(CheckpointSettings card, PictureSize size)
    {
        var (width, height) = PictureLevels.Size(StartShape, size);
        return new(ImagesSampling.Of(card), width, height, [], null, false, PictureLevels.FineHires(card.Steps), 1);
    }

    /// <summary>
    /// The controls of a picture model kind before the owner has changed anything (M33 step 4): its own sampling, its
    /// own size for the starting shape (today's Normal sizes: it takes no Small), no LoRAs, no hires fix, one picture.
    /// </summary>
    public static ImagesControls StartFor(PictureKind kind)
    {
        var (width, height) = kind.Size(StartShape);
        var sampling = ImagesSampling.Of(kind);
        return new(sampling, width, height, [], null, false, PictureLevels.FineHires(sampling.Steps), 1);
    }

    /// <summary>
    /// The same controls at one of the three shapes (the Tall / Square / Wide shortcuts), at the size shown now (Small
    /// or Normal; Small for a size typed by hand that is neither).
    /// </summary>
    public ImagesControls At(PictureShape shape) => At(shape, Size ?? PictureSize.Small);

    /// <summary>The same controls at one of the two sizes (the Small / Normal shortcuts), in the shape shown now.</summary>
    public ImagesControls At(PictureSize size) => At(Shape ?? PictureTries.ShapeOf(Width, Height), size);

    public ImagesControls At(PictureShape shape, PictureSize size)
    {
        var (width, height) = PictureLevels.Size(shape, size);
        return this with { Width = width, Height = height };
    }

    /// <summary>The shape shortcut the size matches, or null for a size typed by hand.</summary>
    public PictureShape? Shape => PictureLevels.Of(Width, Height)?.Shape;

    /// <summary>The size shortcut the size matches, or null for a size typed by hand.</summary>
    public PictureSize? Size => PictureLevels.Of(Width, Height)?.Size;

    /// <summary>What is wrong with the controls in plain words, or nothing. An empty prompt is not looked at here.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>(Sampling.Problems());
        if (Seed is < 0 or > SeedChoice.Highest) problems.Add(SeedChoice.ProblemText);
        if (Loras.Count > MaxLoras) problems.Add($"At most {MaxLoras} LoRAs can be used in one picture.");
        if (Loras.Select(l => ImageModelCatalog.Normalise(l.Path)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Loras.Count)
            problems.Add("A LoRA is ticked twice.");
        // Everything else is the request's own rules (sizes, strengths, the hires fix, how many pictures).
        problems.AddRange(ImagesDraw.Request("x", "", this with { Sampling = ImagesSampling.Of(Valid), Seed = null }).Problems());
        return [.. problems.Distinct()];
    }

    /// <summary>Numbers nothing is wrong with, so the request's rules can be asked about the rest alone.</summary>
    private static readonly CheckpointSettings Valid = CheckpointSettings.ForFamily(ImageFamily.Sdxl);
}

/// <summary>
/// The raw request of the Images section: what is typed and set, turned into what the engine is sent, with nothing
/// added. No quality words, no rating words, no LoRA trigger words, no tag check: the prompt boxes go out exactly as
/// typed (the owner's decision, 2026-11-15). Everything still draws through <see cref="IImageEngine"/> (the card
/// coordinator), which tells the log filter about the prompt before it is sent.
/// </summary>
public static class ImagesDraw
{
    /// <summary>
    /// One request for everything a Draw asks for: <see cref="ImagesControls.Count"/> pictures, kept the way kept
    /// pictures are (so any of them can be kept as it is). Check <see cref="ImageRequest.Problems"/> before drawing.
    /// </summary>
    public static ImageRequest Request(string prompt, string negativePrompt, ImagesControls controls) => new ImageRequest(
        prompt ?? "",
        negativePrompt ?? "",
        controls.Width, controls.Height,
        controls.Seed ?? -1,
        controls.Sampling.Steps, controls.Sampling.Sampler, controls.Sampling.Scheduler, controls.Sampling.Guidance, controls.Sampling.ClipSkip,
        [.. controls.Loras.Select(l => l with { Path = ImageModelCatalog.Normalise(l.Path) })],
        controls.HiresOn ? controls.Hires : null,
        Count: controls.Count).ForKeeping();

    /// <summary>
    /// The same Draw as one request per picture, to draw one after another so that each shows as soon as it is done and
    /// Cancel keeps the finished ones. With a seed set, the pictures take it, then the next number and so on (the
    /// engine's own rule for several pictures); with a new seed each picture gets its own.
    /// </summary>
    public static IReadOnlyList<ImageRequest> Singles(ImageRequest request) =>
        [.. Enumerable.Range(0, Math.Max(1, request.Count)).Select(i => request with
        {
            Count = 1,
            Seed = request.Seed < 0 ? -1 : (request.Seed + i) % (SeedChoice.Highest + 1),
        })];

    /// <summary>What stops a Draw, in plain words, or nothing: the controls' problems and the request's (an empty prompt).</summary>
    public static IReadOnlyList<string> Problems(string prompt, string negativePrompt, ImagesControls controls) =>
        [.. controls.Problems().Concat(Request(prompt, negativePrompt, controls).Problems()).Distinct()];

    /// <summary>
    /// The raw request for a picture model kind (M33 step 4): what is typed, exactly as typed, with the controls a kind
    /// takes and its own flow shift (Qwen-Image's 3; none for a kind that takes none). No LoRAs, no hires fix and no clip
    /// skip go out, whatever the shared controls hold for the SDXL checkpoints. The same fields as
    /// <see cref="PictureKind.Request"/>, so a kind's picture from Images is drawn as the M33 trial drew it.
    /// </summary>
    public static ImageRequest Request(string prompt, string negativePrompt, ImagesControls controls, PictureKind kind) =>
        Request(prompt, negativePrompt, ForKind(controls)) with { FlowShift = kind.Sampling.FlowShift };

    /// <summary>What stops a Draw with a kind: the controls' and the request's problems, and what the kind does not take.</summary>
    public static IReadOnlyList<string> Problems(string prompt, string negativePrompt, ImagesControls controls, PictureKind kind)
    {
        var request = Request(prompt, negativePrompt, controls, kind);
        return [.. ForKind(controls).Problems().Concat(request.Problems()).Concat(kind.Problems(request)).Distinct()];
    }

    /// <summary>The controls with what no kind takes left out: LoRAs, the hires fix, clip skip and a separate VAE.</summary>
    private static ImagesControls ForKind(ImagesControls controls) =>
        controls with { Loras = [], HiresOn = false, Sampling = controls.Sampling with { ClipSkip = null, Vae = null } };

    /// <summary>A kind's model, every file as its table names it (<see cref="PictureKinds.ModelFor(string, PictureKind)"/>).</summary>
    public static ImageModel Model(string imageRoot, PictureKind kind) => PictureKinds.ModelFor(imageRoot, kind);

    /// <summary>A kind's picture as a row to keep in the Images section: its three files, by their names in the kind's folder.</summary>
    public static Picture KeepAs(PictureKind kind, ImageRequest request, ImageResult result, int index = 0) =>
        Picture.Of(PictureOwners.Images, PictureOwners.ImagesOwner, kind, kind.File(PictureFileRole.Model).FileName,
            kind.File(PictureFileRole.TextEncoder).FileName, kind.File(PictureFileRole.Vae).FileName, request, result, index);

    /// <summary>
    /// The model to load, by what the checkpoint's file is (<paramref name="verdict"/>: its header read, never its card):
    /// an SDXL checkpoint with the VAE chosen in the controls and the prediction its card says; an Anima checkpoint (M35)
    /// with Anima's two shared files, whatever the controls' VAE says (it is an SDXL VAE and means nothing to it).
    /// </summary>
    public static ImageModel Model(string imageRoot, string checkpoint, ImageFileVerdict verdict, CheckpointSettings card, ImagesControls controls) =>
        LoraKinds.IsAnima(verdict)
            ? AnimaFiles.ModelFor(imageRoot, ImageModelCatalog.Normalise(checkpoint))
            : ImageFolders.ModelFor(imageRoot, ImageModelCatalog.Normalise(checkpoint), controls.Sampling.Vae, card.Prediction);

    /// <summary>
    /// The controls as a checkpoint of this kind draws them (M35): the LoRAs made for the other kind of checkpoint are
    /// left out (the engine fails the whole picture for one), and how many were. <paramref name="facts"/> gives what a
    /// LoRA's file says, by its path inside the loras folder; null for a file that is not there.
    /// </summary>
    public static (ImagesControls Controls, IReadOnlyList<LoraUse> LeftOut) Fitting(ImagesControls controls, ImageFileVerdict verdict, Func<string, LoraFacts?> facts)
    {
        var left = controls.Loras.Where(l => facts(l.Path) is { } known && !LoraKinds.Fits(known, verdict)).ToList();
        return left.Count == 0 ? (controls, []) : (controls with { Loras = [.. controls.Loras.Except(left)] }, left);
    }

    /// <summary>
    /// A drawn picture as a row to keep in the Images section. <paramref name="request"/> is the request that drew
    /// <paramref name="result"/>; <paramref name="index"/> is the picture's place in it. A preview can be added before
    /// or after keeping (<see cref="Picture.Preview"/>, <see cref="IPictureStore.SetPreviewAsync"/>).
    /// </summary>
    public static Picture Keep(string checkpoint, CheckpointSettings card, ImagesControls controls, ImageRequest request, ImageResult result, int index = 0) =>
        KeepAs(checkpoint, controls.Sampling.Vae, card.Prediction, request, result, index);

    /// <summary>The same from what a try recorded when it was drawn (the Make tab keeps from that, never from the controls now).</summary>
    public static Picture KeepAs(string checkpoint, string? vae, ImagePrediction prediction, ImageRequest request, ImageResult result, int index = 0) =>
        Picture.Of(PictureOwners.Images, PictureOwners.ImagesOwner, checkpoint, vae, prediction, request, result, index);

    /// <summary>
    /// "Use these settings" and "Make one like this": a kept picture (or a try made into one) as the checkpoint, the two
    /// prompt boxes and the controls that draw it again, all but the seed: seeds start new everywhere (M28, the owner's
    /// decision 2026-11-21), so Draw gives another picture like it. The picture's own seed comes back beside the controls
    /// (<see cref="ImagesLike.Seed"/>), one press on Keep away; <see cref="ImagesLike.Kept"/> is the controls after that
    /// press, which draw the same picture. <paramref name="now"/> gives what a picture does not record (the hires numbers
    /// while it is off, how many pictures per Draw).
    /// </summary>
    public static ImagesLike Like(Picture picture, ImagesControls now) => new(
        picture.Checkpoint,
        picture.Prompt,
        picture.NegativePrompt,
        now with
        {
            // A kind's VAE is one of its own files (M33), never a VAE chosen in the vae folder.
            Sampling = new(picture.Sampler, picture.Scheduler, picture.Steps, picture.Guidance, picture.ClipSkip, picture.Kind == PictureModelKind.Sdxl ? picture.Vae : null),
            Width = picture.Width,
            Height = picture.Height,
            Loras = [.. picture.Loras],
            Seed = null,
            HiresOn = picture.Hires is not null,
            Hires = picture.Hires ?? now.Hires,
        },
        picture.Seed is >= 0 and <= SeedChoice.Highest ? picture.Seed : -1);
}

/// <summary>What "Use these settings" and "Make one like this" put on the Make tab.</summary>
/// <param name="Controls">Every control as the picture was drawn, with a new seed (<see cref="ImagesControls.Seed"/> null).</param>
/// <param name="Seed">The picture's own seed, what Keep in the seed row takes; below zero when it is not known.</param>
public sealed record ImagesLike(string Checkpoint, string Prompt, string NegativePrompt, ImagesControls Controls, long Seed = -1)
{
    /// <summary>The controls after pressing Keep: the picture's own seed, so Draw gives the same picture.</summary>
    public ImagesControls Kept => Seed >= 0 ? Controls with { Seed = Seed } : Controls;
}

/// <summary>
/// What the Images section remembers between runs: its checkpoint and its controls. One JSON document of its own in
/// the settings store (key "images"), in <c>InterfaceMemory</c>'s way and apart from <c>AppSettings</c>, so saving it never races a
/// screen that saves settings from an older copy. It goes into backups and the lock covers it.
/// <para>
/// The prompt boxes are never in it. A prompt reaches the disk only inside a kept picture's row, or as a saved prompt
/// (<see cref="SavedPicturePrompts"/>); after a restart the boxes start from <see cref="SavedPicturePrompts.StartingBoxes"/>.
/// </para>
/// Call <see cref="LoadAsync"/> once at startup; after that every lookup is synchronous.
/// </summary>
public sealed class ImagesMemory(IDocumentStore? documents = null)
{
    public const string Key = "images";

    /// <summary>How many checkpoints' sampling numbers are kept at most (a damaged document must not grow without end).</summary>
    public const int MaxCheckpoints = 200;

    private ImagesDocument _doc = new();

    /// <summary>The seed the owner kept or typed in this run; null for a new one at every Draw. Never written anywhere.</summary>
    private long? _seed;

    public event Action? Changed;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (documents is null) return;
        _doc = Clean(await documents.LoadAsync<ImagesDocument>(Key, ct));
        Changed?.Invoke();
    }

    /// <summary>
    /// The checkpoint the Images section draws with, as its path inside the checkpoints folder; null until the owner
    /// picks one there, and then it follows the Pictures default (<see cref="ImageModelCatalog.Chosen"/>). Picking one
    /// here does not change that default: portraits and story pictures keep theirs.
    /// </summary>
    public string? Checkpoint => _doc.Checkpoint;

    /// <summary>The checkpoint to draw with among those installed: the one picked here, else the Pictures default, else the first.</summary>
    /// <param name="installed">The checkpoints Images offers (<c>CheckpointChoices.Paths</c>: an Anima one only while Anima's shared files are here).</param>
    /// <param name="isAnima">Which of them are Anima checkpoints, by their files' headers (M35); null when none is.</param>
    public string? CheckpointAmong(IReadOnlyList<string> installed, ImageModelCatalog catalog, Func<string, bool>? isAnima = null) =>
        installed.FirstOrDefault(c => string.Equals(ImageModelCatalog.Normalise(c), _doc.Checkpoint, StringComparison.OrdinalIgnoreCase))
        ?? catalog.ChosenAmong(installed, isAnima ?? (_ => false), sharedReady: true);

    /// <summary>Picks the Images section's checkpoint; null follows the Pictures default again. Ends a kind picked here (M33 step 4).</summary>
    public async Task ChooseAsync(string? checkpoint, CancellationToken ct = default)
    {
        if (checkpoint is not null && !ImageRequest.IsSafeRelativePath(checkpoint))
            throw new InvalidOperationException("The checkpoint must be named by its path inside the checkpoints folder.");
        var chosen = checkpoint is null ? null : ImageModelCatalog.Normalise(checkpoint);
        if (chosen == _doc.Checkpoint && _doc.Kind is null) return;
        _doc.Checkpoint = chosen;
        _doc.Kind = null;
        await PersistAsync(ct);
    }

    /// <summary>
    /// The picture model kind picked in the Images section (M33 step 4), by its id; null while a checkpoint is picked
    /// here or nothing is. Picking one keeps the checkpoint picked here, for when the kind's files are gone.
    /// </summary>
    public string? Kind => _doc.Kind;

    /// <summary>Picks a picture model kind for the Images section. Settings › Pictures is not changed.</summary>
    public async Task ChooseKindAsync(PictureKind kind, CancellationToken ct = default)
    {
        if (_doc.Kind == kind.Id) return;
        _doc.Kind = kind.Id;
        await PersistAsync(ct);
    }

    /// <summary>
    /// What the Images section draws with (M33 step 4): the kind picked here while its files are ready; else the
    /// checkpoint picked here while it is installed; else what Settings › Pictures chose (its kind while ready, else its
    /// checkpoint, else the first). Exactly one of the two is given, or neither when nothing can draw.
    /// </summary>
    /// <param name="installed">The usable checkpoints, by their paths inside the checkpoints folder.</param>
    /// <param name="ready">The kinds whose files are all ready (<c>PictureKindLibrary.Ready</c>).</param>
    public (PictureKind? Kind, string? Checkpoint) Pick(IReadOnlyList<string> installed, IReadOnlyCollection<PictureModelKind> ready, ImageModelCatalog catalog,
        Func<string, bool>? isAnima = null)
    {
        if (PictureKinds.ById(_doc.Kind) is { } own && ready.Contains(own.Kind)) return (own, null);
        if (installed.FirstOrDefault(c => string.Equals(ImageModelCatalog.Normalise(c), _doc.Checkpoint, StringComparison.OrdinalIgnoreCase)) is { } mine)
            return (null, mine);
        if (catalog.ChosenKindAmong(ready) is { } settings) return (settings, null);
        return catalog.ChosenAmong(installed, isAnima ?? (_ => false), sharedReady: true) is { } checkpoint ? (null, checkpoint) : (null, null);
    }

    /// <summary>True when the Images section draws with <paramref name="kind"/> now (<see cref="Pick"/>): what Settings' line says.</summary>
    public bool Follows(PictureKind kind, IReadOnlyList<string> installed, IReadOnlyCollection<PictureModelKind> ready, ImageModelCatalog catalog,
        Func<string, bool>? isAnima = null) =>
        Pick(installed, ready, catalog, isAnima).Kind == kind;

    /// <summary>
    /// Forgets the kind picked here when its set is deleted (M33 step 4, as Settings does since step 3): getting it again
    /// later does not make Images draw with it by itself.
    /// </summary>
    public async Task ForgetKindAsync(PictureKind kind, CancellationToken ct = default)
    {
        if (_doc.Kind != kind.Id) return;
        _doc.Kind = null;
        await PersistAsync(ct);
    }

    /// <summary>
    /// A kind's controls (M33 step 4): its sampling as the owner left it here, else its own; its size for the shape last
    /// picked for a kind (its own sizes only); the seed and the count shared with the checkpoints. LoRAs and the hires fix
    /// stay the checkpoints' own: a kind takes neither, and nothing about them is read or changed for it.
    /// </summary>
    public ImagesControls ForKind(PictureKind kind)
    {
        var start = ImagesControls.StartFor(kind);
        var sampling = _doc.KindSampling.TryGetValue(kind.Id, out var saved) ? saved : start.Sampling;
        var (width, height) = kind.Size(_doc.KindShape ?? ImagesControls.StartShape);
        return start with { Sampling = sampling, Width = width, Height = height, Seed = _seed, Hires = PictureLevels.FineHires(sampling.Steps), Count = _doc.Count ?? start.Count };
    }

    /// <summary>True when a kind's sampling numbers here are the owner's, not the kind's own.</summary>
    public bool KindSamplingChanged(PictureKind kind) => _doc.KindSampling.ContainsKey(kind.Id);

    /// <summary>
    /// Remembers a kind's controls: its sampling (forgotten when equal to its own), the shape, the seed and the count.
    /// The checkpoints' LoRAs, hires fix and size are left as they are. Throws <see cref="InvalidOperationException"/>
    /// with what is wrong.
    /// </summary>
    public async Task SaveKindAsync(PictureKind kind, ImagesControls controls, CancellationToken ct = default)
    {
        if (ImagesDraw.Problems("x", "", controls, kind) is { Count: > 0 } problems) throw new InvalidOperationException(string.Join(" ", problems));
        var sampling = controls.Sampling with
        {
            Scheduler = string.IsNullOrWhiteSpace(controls.Sampling.Scheduler) ? null : controls.Sampling.Scheduler,
            ClipSkip = null,
            Vae = null,
        };
        if (sampling == ImagesSampling.Of(kind)) _doc.KindSampling.Remove(kind.Id);
        else _doc.KindSampling[kind.Id] = sampling;
        var shape = controls.Shape ?? PictureTries.ShapeOf(controls.Width, controls.Height);
        _doc.KindShape = shape == ImagesControls.StartShape ? null : shape;
        _seed = controls.Seed;
        _doc.Count = controls.Count;
        await PersistAsync(ct);
    }

    /// <summary>Forgets the owner's sampling numbers for a kind: it follows its own again.</summary>
    public async Task ResetKindSamplingAsync(PictureKind kind, CancellationToken ct = default)
    {
        if (_doc.KindSampling.Remove(kind.Id)) await PersistAsync(ct);
    }

    /// <summary>
    /// The controls for a checkpoint: each one as the owner left it, else as <see cref="ImagesControls.StartFor"/>
    /// gives it from the checkpoint's card. The sampling numbers and the VAE are remembered per checkpoint (a card
    /// differs from checkpoint to checkpoint); the LoRAs in use per kind of checkpoint (M35 step 4: SDXL's and Anima's);
    /// size, seed, hires fix and the count are shared. The seed is held
    /// only while DOG.ai runs (M28): at every start it is new.
    /// </summary>
    /// <param name="start">Settings › Pictures, "Start pictures at": the size until the owner picks another one here.</param>
    /// <param name="anima">
    /// True for an Anima checkpoint, by its file's header (M35 step 4): the LoRAs in use are kept per kind of checkpoint,
    /// since a LoRA is drawn only with its own kind. Picking a checkpoint of the other kind never undoes this one's list.
    /// </param>
    public ImagesControls For(string checkpoint, CheckpointSettings card, PictureSize startSize, bool anima = false)
    {
        var start = ImagesControls.StartFor(card, startSize);
        var sampling = _doc.Sampling.TryGetValue(ImageModelCatalog.Normalise(checkpoint), out var saved) ? saved : start.Sampling;
        return new ImagesControls(
            sampling,
            _doc.Width ?? start.Width,
            _doc.Height ?? start.Height,
            [.. (anima ? _doc.AnimaLoras : _doc.Loras) ?? []],
            _seed,
            _doc.HiresOn,
            _doc.Hires ?? PictureLevels.FineHires(sampling.Steps),
            _doc.Count ?? start.Count);
    }

    /// <summary>True when the checkpoint's sampling numbers here are the owner's, not its card's.</summary>
    public bool SamplingChanged(string checkpoint) => _doc.Sampling.ContainsKey(ImageModelCatalog.Normalise(checkpoint));

    /// <summary>
    /// Remembers the controls as they are now. Sampling numbers equal to the card's are forgotten rather than kept, so
    /// a checkpoint whose numbers the owner never changed goes on following its card (and a changed card reaches it).
    /// Throws <see cref="InvalidOperationException"/> with <see cref="ImagesControls.Problems"/> when something is wrong.
    /// </summary>
    /// <param name="startSize">As for <see cref="For"/>. A size equal to where the section starts is not remembered, so
    /// saving another control never fixes the size: it goes on following Settings until the owner picks another.</param>
    /// <param name="anima">As for <see cref="For"/>: which kind of checkpoint's LoRAs in use these are. The other kind's list is left as it is.</param>
    public async Task SaveAsync(string checkpoint, CheckpointSettings card, ImagesControls controls, PictureSize startSize, CancellationToken ct = default, bool anima = false)
    {
        if (!ImageRequest.IsSafeRelativePath(checkpoint))
            throw new InvalidOperationException("The checkpoint must be named by its path inside the checkpoints folder.");
        if (controls.Problems() is { Count: > 0 } problems) throw new InvalidOperationException(string.Join(" ", problems));

        var name = ImageModelCatalog.Normalise(checkpoint);
        // Hires numbers nobody set go on following the step count, also when this very save changes the steps.
        var following = _doc.Hires is null && controls.Hires == For(checkpoint, card, startSize, anima).Hires;
        var sampling = controls.Sampling with
        {
            Scheduler = string.IsNullOrWhiteSpace(controls.Sampling.Scheduler) ? null : controls.Sampling.Scheduler,
            Vae = string.IsNullOrWhiteSpace(controls.Sampling.Vae) ? null : ImageModelCatalog.Normalise(controls.Sampling.Vae),
        };
        if (sampling == ImagesSampling.Of(card)) _doc.Sampling.Remove(name);
        else if (_doc.Sampling.ContainsKey(name) || _doc.Sampling.Count < MaxCheckpoints) _doc.Sampling[name] = sampling;

        var start = ImagesControls.StartFor(card, startSize);
        var chosen = (controls.Width, controls.Height) != (start.Width, start.Height);
        _doc.Width = chosen ? controls.Width : null;
        _doc.Height = chosen ? controls.Height : null;
        _doc.SizeChosen = true;
        List<LoraUse>? loras = controls.Loras.Count == 0 ? null : [.. controls.Loras.Select(l => l with { Path = ImageModelCatalog.Normalise(l.Path) })];
        if (anima) _doc.AnimaLoras = loras;
        else _doc.Loras = loras;
        _seed = controls.Seed;
        _doc.HiresOn = controls.HiresOn;
        _doc.Hires = following || controls.Hires == PictureLevels.FineHires(sampling.Steps) ? null : controls.Hires;
        _doc.Count = controls.Count;
        await PersistAsync(ct);
    }

    /// <summary>Forgets the owner's sampling numbers for a checkpoint: it follows its settings card again.</summary>
    public async Task ResetSamplingAsync(string checkpoint, CancellationToken ct = default)
    {
        if (_doc.Sampling.Remove(ImageModelCatalog.Normalise(checkpoint))) await PersistAsync(ct);
    }

    /// <summary>A document read from the store with everything that could not have been saved by this class left out.</summary>
    private static ImagesDocument Clean(ImagesDocument? doc)
    {
        var clean = new ImagesDocument();
        if (doc is null) return clean;
        clean.Checkpoint = ImageRequest.IsSafeRelativePath(doc.Checkpoint) ? ImageModelCatalog.Normalise(doc.Checkpoint!) : null;
        clean.Kind = PictureKinds.ById(doc.Kind)?.Id;
        foreach (var (id, sampling) in doc.KindSampling ?? [])
        {
            if (PictureKinds.ById(id) is { } kind && sampling is { Sampler: not null, ClipSkip: null, Vae: null } && sampling.Problems().Count == 0)
                clean.KindSampling[kind.Id] = sampling;
        }
        clean.KindShape = doc.KindShape is { } kindShape && Enum.IsDefined(kindShape) ? kindShape : null;
        foreach (var (name, sampling) in doc.Sampling ?? [])
        {
            if (clean.Sampling.Count >= MaxCheckpoints) break;
            if (ImageRequest.IsSafeRelativePath(name) && sampling is not null && sampling.Sampler is not null && sampling.Problems().Count == 0)
                clean.Sampling[ImageModelCatalog.Normalise(name)] = sampling;
        }
        bool Side(int? side) => side is >= ImageRequest.MinSide and <= ImageRequest.MaxSide && side % 8 == 0;
        // Before M18 every save wrote the size, chosen or not, so a size from then is forgotten once (the owner's
        // decision, 2026-11-15): the section starts at Settings' size until a size is picked here.
        if (doc.SizeChosen && Side(doc.Width) && Side(doc.Height)) (clean.Width, clean.Height) = (doc.Width, doc.Height);
        clean.SizeChosen = doc.SizeChosen;
        static List<LoraUse>? Uses(List<LoraUse>? saved)
        {
            var loras = (saved ?? [])
                .Where(l => l is not null && ImageRequest.IsSafeRelativePath(l.Path) && l.Strength is >= -5 and <= 5)
                .Select(l => l with { Path = ImageModelCatalog.Normalise(l.Path) })
                .DistinctBy(l => l.Path, StringComparer.OrdinalIgnoreCase)
                .Take(ImagesControls.MaxLoras).ToList();
            return loras.Count == 0 ? null : loras;
        }
        clean.Loras = Uses(doc.Loras);
        // M35 step 4: an Anima checkpoint's own list, by the same rule. What a LoRA's file is cannot be read here, so a
        // list from before the step may hold a LoRA of the other kind: the page shows it as left out and never sends it.
        clean.AnimaLoras = Uses(doc.AnimaLoras);
        // A seed written before M28 is not read: every start begins on New seed (the owner's decision, 2026-11-21).
        clean.Count = doc.Count is >= 1 and <= ImageRequest.MaxCount ? doc.Count : null;
        // A hires fix the request would refuse at the remembered size is dropped, and with it the switch.
        if (doc.Hires is { } hires && hires.Upscaler is not null &&
            new ImageRequest("x", Width: clean.Width ?? ImageRequest.MinSide, Height: clean.Height ?? ImageRequest.MinSide, Hires: hires).Problems().Count == 0)
            clean.Hires = hires;
        clean.HiresOn = doc.HiresOn && (doc.Hires is null || clean.Hires is not null);
        return clean;
    }

    private async Task PersistAsync(CancellationToken ct)
    {
        if (documents is not null) await documents.SaveAsync(Key, _doc, ct);
        Changed?.Invoke();
    }

    /// <summary>What is saved. No prompt, and no full path: files are named by their path inside their own folder.</summary>
    public sealed class ImagesDocument
    {
        public string? Checkpoint { get; set; }

        /// <summary>The picture model kind picked here, by its id (M33 step 4); null while a checkpoint is.</summary>
        public string? Kind { get; set; }

        /// <summary>A kind's sampling numbers the owner changed here, by the kind's id (never in <see cref="Sampling"/>, whose keys are paths).</summary>
        public Dictionary<string, ImagesSampling> KindSampling { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The shape last picked for a kind (it draws at its own sizes); null for the starting shape.</summary>
        public PictureShape? KindShape { get; set; }
        public Dictionary<string, ImagesSampling> Sampling { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public int? Width { get; set; }
        public int? Height { get; set; }

        /// <summary>
        /// Written since M18, where a size is saved only when the owner picked one. False in a document from before,
        /// whose size is then not used.
        /// </summary>
        public bool SizeChosen { get; set; }

        /// <summary>The LoRAs in use with SDXL checkpoints (every checkpoint's, before M35).</summary>
        public List<LoraUse>? Loras { get; set; }

        /// <summary>
        /// The LoRAs in use with Anima checkpoints (M35 step 4): a list of their own, because a LoRA is drawn only with
        /// its own kind of checkpoint, so picking an Anima checkpoint never undoes an SDXL setup. Absent in a document
        /// from before, which reads as none.
        /// </summary>
        public List<LoraUse>? AnimaLoras { get; set; }

        // No seed since M28: a seed is held only while DOG.ai runs (ImagesMemory._seed). One in a document from
        // before is an unknown field now, left out when it is read and gone at the next save.
        public bool HiresOn { get; set; }
        public HiresFix? Hires { get; set; }
        public int? Count { get; set; }
    }
}
