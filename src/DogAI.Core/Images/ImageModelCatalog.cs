using DogAI.Core.Models;

namespace DogAI.Core.Images;

/// <summary>
/// The image models folder: <c>&lt;models&gt;\image</c> with one subfolder per kind of file. The subfolders match
/// sd-server's own layout, so loading through its API stays possible later.
/// </summary>
public static class ImageFolders
{
    public const string Name = "image";
    public const string Checkpoints = "checkpoints";
    public const string Loras = "loras";
    public const string Vae = "vae";
    public const string Upscalers = "upscalers";

    public static IReadOnlyList<string> All { get; } = [Checkpoints, Loras, Vae, Upscalers];

    /// <summary>The folder a kind of file belongs in, or null when it belongs nowhere.</summary>
    public static string? For(ImageFileKind kind) => kind switch
    {
        ImageFileKind.Checkpoint => Checkpoints,
        ImageFileKind.Lora => Loras,
        ImageFileKind.Vae => Vae,
        ImageFileKind.Upscaler => Upscalers,
        _ => null,
    };

    /// <summary>
    /// The model the engine loads for a checkpoint with these settings. <paramref name="root"/> is the image models folder,
    /// <paramref name="checkpoint"/> a path relative to its checkpoints folder.
    /// </summary>
    public static ImageModel ModelFor(string root, string checkpoint, CheckpointSettings settings) =>
        ModelFor(root, checkpoint, settings.Vae, settings.Prediction);

    /// <summary>The same from the pieces a kept picture holds: its checkpoint, its separate VAE (or none) and its prediction.</summary>
    public static ImageModel ModelFor(string root, string checkpoint, string? vae, ImagePrediction prediction) => new(
        Path.Combine(root, Checkpoints, checkpoint.Replace('/', Path.DirectorySeparatorChar)),
        Path.Combine(root, Loras),
        vae is not null ? Path.Combine(root, Vae, vae.Replace('/', Path.DirectorySeparatorChar)) : null,
        prediction,
        Path.Combine(root, Upscalers));

    /// <summary>
    /// The model for a checkpoint of either kind (M35), by what its file is: an Anima checkpoint with Anima's shared
    /// files (<see cref="AnimaFiles.ModelFor(string, string)"/>; the card's VAE and prediction are SDXL's and mean nothing
    /// to it), any other as an SDXL checkpoint with its card. <paramref name="verdict"/> is the file's own header read:
    /// never decide this from the card, whose family the owner can change.
    /// </summary>
    public static ImageModel ModelFor(string root, string checkpoint, ImageFileVerdict verdict, CheckpointSettings settings) =>
        LoraKinds.IsAnima(verdict) ? AnimaFiles.ModelFor(root, checkpoint) : ModelFor(root, checkpoint, settings);
}

/// <summary>What is saved: settings the owner changed, by file, and the checkpoint chosen to draw with.</summary>
/// <remarks>
/// Files are named by their path inside their own folder ("illustrious.safetensors", "style/ink.safetensors"), never by a
/// full path, so moving the models folder or a portable install needs no rewriting.
/// </remarks>
public sealed class ImageModelDocument
{
    public Dictionary<string, CheckpointSettings> Checkpoints { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, LoraSettings> Loras { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Per checkpoint, the style LoRAs that go into every picture drawn with it. Kept apart from the checkpoint's
    /// card on purpose: choosing a style LoRA must not turn the card into "your settings" and stop it following its
    /// family's defaults.
    /// </summary>
    public Dictionary<string, List<string>> StyleLoras { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Per LoRA, what DOG.ai keeps beside its card (M25): the owner's name, a star, a group, when it was last drawn with.
    /// Kept apart from <see cref="Loras"/> for the same reason as <see cref="StyleLoras"/>. A document from before M25
    /// has none: nothing set.
    /// </summary>
    public Dictionary<string, LoraNote> LoraNotes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Chosen { get; set; }

    /// <summary>
    /// The picture model kind chosen to draw with instead of a checkpoint (M33 step 3: its <see cref="PictureKind.Id"/>), or
    /// null for an SDXL checkpoint. <see cref="Chosen"/> stays as it was, so the checkpoint is there again when the kind
    /// is not chosen, or its files are gone. A document from before has none.
    /// </summary>
    public string? ChosenKind { get; set; }

    /// <summary>Settings → Pictures, apart from the checkpoint (<see cref="Chosen"/>). Null until the owner changes one.</summary>
    public PicturePreferences? Preferences { get; set; }
}

/// <summary>
/// Settings → Pictures: the quality and size pictures start at (Small by default since M18: a document from before has
/// no size and reads as Small), whether the prompt is shown before drawing (off by default, the
/// owner's decision 2026-11-13), and the rating pictures aim for. The checkpoint is <see cref="ImageModelCatalog.Chosen"/>,
/// the same choice as the Pictures default in Models › On this PC and "Draw with" in the test picture there.
/// </summary>
public sealed record PicturePreferences(
    PictureQuality Quality = PictureQuality.Standard,
    bool ShowPromptFirst = false,
    PictureRating Rating = PictureRating.General,
    PictureSize Size = PictureSize.Small)
{
    public static PicturePreferences Default { get; } = new();
}

/// <summary>
/// Settings cards for checkpoints and LoRAs, and which checkpoint draws. Kept as one JSON document in the settings store
/// (key "image-models"), beside the assistants and prompts: it goes into backups, the lock covers it, and it needs no
/// table. A card is saved only once the owner changes it; until then it follows its family's defaults, so better defaults
/// in a later version reach every untouched checkpoint.
/// </summary>
public sealed class ImageModelCatalog(IDocumentStore? documents = null)
{
    public const string Key = "image-models";

    private ImageModelDocument _doc = new();

    public event Action? Changed;

    public string? Chosen => _doc.Chosen;

    /// <summary>Settings → Pictures.</summary>
    public PicturePreferences Preferences => _doc.Preferences ?? PicturePreferences.Default;

    public async Task SetPreferencesAsync(PicturePreferences preferences, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(preferences.Quality) || !Enum.IsDefined(preferences.Rating) || !Enum.IsDefined(preferences.Size))
            throw new InvalidOperationException("That quality, rating or size isn’t one DOG.ai knows.");
        _doc.Preferences = preferences;
        await PersistAsync(ct);
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (documents is null) return;
        var doc = await documents.LoadAsync<ImageModelDocument>(Key, ct);
        _doc = new ImageModelDocument
        {
            Checkpoints = new(doc?.Checkpoints ?? [], StringComparer.OrdinalIgnoreCase),
            Loras = new(doc?.Loras ?? [], StringComparer.OrdinalIgnoreCase),
            StyleLoras = new(doc?.StyleLoras ?? [], StringComparer.OrdinalIgnoreCase),
            LoraNotes = new((doc?.LoraNotes ?? []).Where(n => n.Value is { IsEmpty: false }), StringComparer.OrdinalIgnoreCase),
            Chosen = doc?.Chosen,
            ChosenKind = doc?.ChosenKind,
            Preferences = doc?.Preferences is { } p && !Enum.IsDefined(p.Size) ? p with { Size = PictureSize.Small } : doc?.Preferences,
        };
        Changed?.Invoke();
    }

    /// <summary>
    /// The saved card, or the family's defaults when the owner has not changed it. Whether a file is an Anima checkpoint
    /// is its header's word (M35): a card saved as the other kind (the file was replaced under the same name, or the
    /// family was changed by hand) is not used, because its words and numbers are for the other kind of model.
    /// </summary>
    public CheckpointSettings CheckpointFor(string checkpoint, ImageFileVerdict verdict)
    {
        var anima = LoraKinds.IsAnima(verdict);
        if (_doc.Checkpoints.TryGetValue(Normalise(checkpoint), out var saved) && (saved.Family == ImageFamily.Anima) == anima) return saved;
        return anima ? CheckpointSettings.ForAnima(verdict.Anima ?? AnimaVariant.Base)
            : CheckpointSettings.ForFamily(verdict.Family ?? ImageFamily.Sdxl, verdict.VPrediction);
    }

    public bool IsChanged(string checkpoint) => _doc.Checkpoints.ContainsKey(Normalise(checkpoint));

    public async Task SaveCheckpointAsync(string checkpoint, CheckpointSettings settings, CancellationToken ct = default)
    {
        if (settings.Problems() is { Count: > 0 } problems) throw new InvalidOperationException(string.Join(" ", problems));
        _doc.Checkpoints[Normalise(checkpoint)] = settings with
        {
            QualityBefore = settings.QualityBefore.Trim(),
            QualityAfter = settings.QualityAfter.Trim(),
            Negative = settings.Negative.Trim(),
            Vae = string.IsNullOrWhiteSpace(settings.Vae) ? null : settings.Vae,
            Scheduler = string.IsNullOrWhiteSpace(settings.Scheduler) ? null : settings.Scheduler,
            Ratings = settings.Ratings?.Clean(),
        };
        await PersistAsync(ct);
    }

    /// <summary>Forgets the owner's changes: the card follows its family's defaults again.</summary>
    public async Task ResetCheckpointAsync(string checkpoint, CancellationToken ct = default)
    {
        if (_doc.Checkpoints.Remove(Normalise(checkpoint))) await PersistAsync(ct);
    }

    /// <summary>The saved card, or the trigger words found in the file at strength 1.</summary>
    public LoraSettings LoraFor(string lora, LoraFacts? facts) =>
        _doc.Loras.TryGetValue(Normalise(lora), out var saved) ? saved : new LoraSettings(string.Join(", ", facts?.Triggers ?? []));

    /// <summary>
    /// The card a LoRA is drawn with (the picture maker and the test picture). A saved card as it is: its words are the
    /// owner's. For a LoRA without one, the trigger words found in the file are cleaned first, the way they are shown
    /// (<see cref="LoraChips.FromFile"/>: no paths, addresses, overlong words or left-out tags): they come from the
    /// file's maker, and nothing the owner cannot see goes into a prompt (owner's decision, 2026-11-15).
    /// </summary>
    public LoraSettings LoraToDraw(string lora, LoraFacts? facts, TagList? tags = null) =>
        _doc.Loras.TryGetValue(Normalise(lora), out var saved) ? saved
            : new LoraSettings(string.Join(", ", LoraChips.FromFile(facts?.Triggers, tags).Words.Select(TagList.Literal)));

    public bool IsLoraChanged(string lora) => _doc.Loras.ContainsKey(Normalise(lora));

    public async Task SaveLoraAsync(string lora, LoraSettings settings, CancellationToken ct = default)
    {
        if (settings.Problems() is { Count: > 0 } problems) throw new InvalidOperationException(string.Join(" ", problems));
        _doc.Loras[Normalise(lora)] = settings with { TriggerWords = settings.TriggerWords.Trim() };
        await PersistAsync(ct);
    }

    public async Task ResetLoraAsync(string lora, CancellationToken ct = default)
    {
        if (_doc.Loras.Remove(Normalise(lora))) await PersistAsync(ct);
    }

    /// <summary>The style LoRAs of a checkpoint, as paths inside the loras folder. They apply to every picture drawn with it.</summary>
    public IReadOnlyList<string> StyleLorasFor(string checkpoint) =>
        _doc.StyleLoras.TryGetValue(Normalise(checkpoint), out var loras) ? loras : [];

    /// <summary>Sets a checkpoint's style LoRAs. Paths that could leave the loras folder are refused; an empty list forgets the entry.</summary>
    public async Task SetStyleLorasAsync(string checkpoint, IEnumerable<string> loras, CancellationToken ct = default)
    {
        var list = loras.Select(Normalise).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.FirstOrDefault(l => !ImageRequest.IsSafeRelativePath(l)) is { } bad)
            throw new InvalidOperationException($"\"{bad}\" isn’t a file inside the LoRA folder.");
        if (list.Count == 0) _doc.StyleLoras.Remove(Normalise(checkpoint));
        else _doc.StyleLoras[Normalise(checkpoint)] = list;
        await PersistAsync(ct);
    }

    /// <summary>Raised when a LoRA's name, star, group or "drawn with" changes. Not <see cref="Changed"/>: nothing a card or a picture is drawn with has changed.</summary>
    public event Action? LoraNotesChanged;

    /// <summary>What is kept about a LoRA beside its card, or <see cref="LoraNote.None"/>.</summary>
    public LoraNote NoteFor(string lora) => _doc.LoraNotes.TryGetValue(Normalise(lora), out var note) ? note : LoraNote.None;

    /// <summary>The group a LoRA is in: the owner's label, else the folder it sits in, else none.</summary>
    public string? GroupOf(string lora) => NoteFor(lora).Group ?? Images.LoraNotes.FolderGroup(lora);

    /// <summary>What a LoRA is called on screen: the owner's name, else its file name.</summary>
    public string NameOf(string lora) => NoteFor(lora).Name ?? Images.LoraNotes.FileName(lora);

    /// <summary>The group labels the owner has given, each once (first spelling kept), by name.</summary>
    public IReadOnlyList<string> OwnGroups =>
        _doc.LoraNotes.Values.Select(n => n.Group).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>A LoRA as the finder lists it (<see cref="LoraFinder"/>), with its trigger words as shown.</summary>
    public LoraEntry EntryFor(string lora, IReadOnlyList<string> words)
    {
        var note = NoteFor(lora);
        return new LoraEntry(Normalise(lora), note.Name, note.Group ?? Images.LoraNotes.FolderGroup(lora), note.Starred, note.DrawnAt, words);
    }

    /// <summary>The owner's own name for a LoRA (default 6); empty goes back to the file name.</summary>
    /// <exception cref="InvalidOperationException">Longer than <see cref="Images.LoraNotes.MaxName"/>, or not a file inside the loras folder.</exception>
    public async Task SetLoraNameAsync(string lora, string? name, CancellationToken ct = default)
    {
        if (Images.LoraNotes.NameProblem(name) is { } problem) throw new InvalidOperationException(problem);
        if (Note(lora, n => n with { Name = Images.LoraNotes.Clean(name) })) await PersistNotesAsync(ct);
    }

    public async Task SetLoraStarAsync(string lora, bool starred, CancellationToken ct = default)
    {
        if (Note(lora, n => n with { Starred = starred })) await PersistNotesAsync(ct);
    }

    /// <summary>
    /// Puts LoRAs into a group, or (empty) takes them out of their label, back to their folder's group. A label that is
    /// another's but for case takes that one's spelling. Nothing is moved on disk (default 1).
    /// </summary>
    public async Task SetLoraGroupAsync(IEnumerable<string> loras, string? group, CancellationToken ct = default)
    {
        if (Images.LoraNotes.GroupProblem(group) is { } problem) throw new InvalidOperationException(problem);
        var label = Images.LoraNotes.Clean(group);
        if (label is not null) label = OwnGroups.FirstOrDefault(g => string.Equals(g, label, StringComparison.OrdinalIgnoreCase)) ?? label;
        var changed = false;
        foreach (var lora in loras.ToList()) changed |= Note(lora, n => n with { Group = label });
        if (changed) await PersistNotesAsync(ct);
    }

    /// <summary>
    /// "Used lately" (default 5): Images › Make drew with these LoRAs ticked at <paramref name="now"/>. Written once per
    /// Draw, never for the picture maker, the test picture or Upscale.
    /// </summary>
    public async Task DrewWithAsync(ImageRequest request, DateTime now, CancellationToken ct = default)
    {
        var changed = false;
        foreach (var lora in (request.Loras ?? []).Select(l => l.Path).ToList()) changed |= Note(lora, n => n with { DrawnAt = now.ToUniversalTime() });
        if (changed) await PersistNotesAsync(ct);
    }

    /// <summary>Changes one LoRA's note in memory; an empty one is forgotten. False when nothing changed.</summary>
    private bool Note(string lora, Func<LoraNote, LoraNote> change)
    {
        var key = Normalise(lora);
        if (!ImageRequest.IsSafeRelativePath(key)) throw new InvalidOperationException($"\"{lora}\" isn’t a file inside the LoRA folder.");
        var before = NoteFor(key);
        var after = change(before);
        if (after == before) return false;
        if (after.IsEmpty) _doc.LoraNotes.Remove(key);
        else _doc.LoraNotes[key] = after;
        return true;
    }

    private async Task PersistNotesAsync(CancellationToken ct)
    {
        if (documents is not null) await documents.SaveAsync(Key, _doc, ct);
        LoraNotesChanged?.Invoke();
    }

    /// <summary>Chooses a checkpoint (null: pick automatically). A picture model kind chosen before is no longer chosen.</summary>
    public async Task ChooseAsync(string? checkpoint, CancellationToken ct = default)
    {
        _doc.Chosen = checkpoint is null ? null : Normalise(checkpoint);
        _doc.ChosenKind = null;
        await PersistAsync(ct);
    }

    /// <summary>
    /// The picture model kind chosen to draw with (M33 step 3), or null. It is not a checkpoint: <see cref="Chosen"/> and
    /// <see cref="ChosenAmong"/> still give the SDXL checkpoint, which every SDXL place draws with.
    /// </summary>
    public PictureKind? ChosenKind => PictureKinds.ById(_doc.ChosenKind);

    /// <summary>The kind to draw with among those whose files are ready, or null (the SDXL checkpoint then). Never picked by itself.</summary>
    public PictureKind? ChosenKindAmong(IEnumerable<PictureModelKind> ready) =>
        ChosenKind is { } kind && ready.Contains(kind.Kind) ? kind : null;

    /// <summary>Chooses a picture model kind to draw with. The checkpoint chosen before is kept for when it is not.</summary>
    public async Task ChooseKindAsync(PictureKind kind, CancellationToken ct = default)
    {
        _doc.ChosenKind = kind.Id;
        await PersistAsync(ct);
    }

    /// <summary>The checkpoint to draw with among those installed: the chosen one, else the first.</summary>
    public string? ChosenAmong(IReadOnlyList<string> installed) =>
        installed.FirstOrDefault(c => string.Equals(Normalise(c), _doc.Chosen, StringComparison.OrdinalIgnoreCase)) ?? installed.FirstOrDefault();

    /// <summary>
    /// The checkpoint to draw with where Anima checkpoints are installed too (M35, the owner's default 6). The chosen
    /// one when it is installed (an Anima one only while Anima's shared files are here). Otherwise **Pick automatically
    /// stays on SDXL checkpoints**: the first of them, so dropping an Anima file in changes nothing until the owner picks
    /// it (a file named "anima…" would sort before "illustrious…"). Only with no SDXL checkpoint on this PC is it the
    /// first Anima checkpoint, and never while the shared files are missing.
    /// </summary>
    /// <param name="isAnima">Whether an installed checkpoint is an Anima one, by its file's header.</param>
    /// <param name="sharedReady">Whether Anima's two shared files are on this PC (<see cref="AnimaLook.Ready"/>).</param>
    public string? ChosenAmong(IReadOnlyList<string> installed, Func<string, bool> isAnima, bool sharedReady)
    {
        var usable = installed.Where(c => sharedReady || !isAnima(c)).ToList();
        return usable.FirstOrDefault(c => string.Equals(Normalise(c), _doc.Chosen, StringComparison.OrdinalIgnoreCase))
            ?? usable.FirstOrDefault(c => !isAnima(c))
            ?? usable.FirstOrDefault();
    }

    /// <summary>Paths inside a folder are kept with forward slashes, so the same file always has the same name.</summary>
    public static string Normalise(string relative) => relative.Replace('\\', '/');

    private async Task PersistAsync(CancellationToken ct)
    {
        if (documents is not null) await documents.SaveAsync(Key, _doc, ct);
        Changed?.Invoke();
    }
}

/// <summary>Puts a picture request together from a checkpoint's card, the LoRAs chosen and what to draw.</summary>
public static class ImagePrompt
{
    /// <summary>
    /// For walkthroughs only: words added to the test picture's subject in Models › On this PC › Pictures (a marker word to search the
    /// disk for). Setting it also shows Keep, the kept test pictures and Remove under the test picture.
    /// </summary>
    public const string TestWordsVariable = "DOGAI_TEST_PICTURE_WORDS";

    /// <summary>The fixed subject of the test picture in Models › On this PC › Pictures, in each prompt style.</summary>
    public static string TestSubject(PromptStyle style) => style == PromptStyle.Tags
        ? "1girl, solo, silver hair, green eyes, leather armor, green cloak, forest, dappled sunlight, upper body"
        : "A woman with silver hair and green eyes, wearing leather armor and a green cloak, standing in a forest in dappled sunlight";

    /// <summary>
    /// Quality words before, the LoRAs' trigger words, the subject, quality words after; the card's negative prompt and
    /// numbers; each LoRA at its strength. Empty pieces are left out.
    /// </summary>
    /// <param name="rating">The rating pictures aim for: its words go after the quality words, the words of every rating
    /// above it into the negative prompt (<see cref="PictureRatings.Apply"/>). Null adds neither.</param>
    public static ImageRequest Compose(CheckpointSettings settings, string subject, IReadOnlyList<(string Path, LoraSettings Settings)>? loras = null,
        int width = 832, int height = 1216, long seed = -1, PictureRating? rating = null)
    {
        loras ??= [];
        var (ratingWords, negative) = rating is { } r ? PictureRatings.Apply(settings, r) : ("", settings.Negative);
        var pieces = new[] { settings.QualityBefore, ratingWords }
            .Concat(loras.Select(l => l.Settings.TriggerWords))
            .Append(subject)
            .Append(settings.QualityAfter)
            .Select(p => p.Trim().Trim(',').Trim())
            .Where(p => p.Length > 0);
        return new ImageRequest(
            string.Join(", ", pieces),
            negative.Trim(),
            width, height, seed,
            settings.Steps, settings.Sampler, settings.Scheduler, settings.Guidance, settings.ClipSkip,
            loras.Select(l => new LoraUse(ImageModelCatalog.Normalise(l.Path), l.Settings.Strength)).ToList());
    }
}
