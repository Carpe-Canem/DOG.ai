namespace DogAI.Core.Models;

/// <summary>
/// Wording for a chat model's picture input in Models › On this PC › Chat models (M17 step 3): Get picture input, Remove
/// picture input, what Delete does with a projector, and the lines on a model's row. The rules are elsewhere:
/// <see cref="Projectors"/> (Core) and the engine's <c>ModelProjector</c>.
/// </summary>
public static class PictureInput
{
    /// <summary>The download list's title for a projector fetched on its own.</summary>
    public static string JobTitle(string model) => $"Picture input for {model}";

    /// <summary>Get picture input while DOG.ai is offline.</summary>
    public static string GoOnline(string repo) =>
        $"DOG.ai looks for the file in {repo}, where this model came from. That requires DOG.ai to go online (to Hugging Face only) while you’re in **Models**.";

    /// <summary>Get picture input's offer, with everything the owner is agreeing to.</summary>
    public static string Offer(string file, long bytes, string repo, string folder, string model) =>
        $"{file} ({Sizes.Gb(bytes)}) from {repo}. DOG.ai puts it into {folder}, beside the model, and {model} can then see pictures you put in a chat.";

    public static string OfferMore(long bytes) =>
        $"It loads with the model whenever it’s there and takes about {Sizes.Gb(Projectors.Need(bytes))} more graphics memory. **Remove picture input** takes it away again.";

    public static string NoneIn(string repo) => $"{repo} has no picture input file for this model, so it can’t see pictures.";

    public static string NameTaken(string file, string folder) =>
        $"A file named {file} is already in {folder}, and it isn’t this model’s picture input. Move it elsewhere first, then try again.";

    public static string NotThisModel(string file, string model) =>
        $"{file} in that repository is made for another model, so {model} couldn’t use it. Nothing was downloaded.";

    public static string Started(string file, string model) => $"Downloading {file} for {model}. It can see pictures once the download is done.";

    /// <param name="inMemory">The model is in memory (or set aside) now, started without the file: it sees only from its next load.</param>
    public static string Arrived(string model, bool inMemory = false) => inMemory
        ? $"{model} has its picture input now. It’s loaded without it, so it can see pictures from its next load (after **Unload everything**, or when another model has been loaded)."
        : $"{model} can see pictures now. It loads with its picture input from now on.";

    /// <summary>The row's line while its projector downloads.</summary>
    public static string Getting(string status) => $"Getting picture input: {status}";

    /// <summary>Remove picture input's question: which files go, from where, and that it is for good.</summary>
    public static string RemoveText(string model, IReadOnlyList<(string Name, long Bytes)> files, string folder) =>
        $"This permanently deletes {List(files)} from {folder}. It does not go to the Recycle Bin. " +
        $"{model} then loads without picture input and can’t see pictures.";

    public static string RemoveMore(long bytes) =>
        $"This frees about {Sizes.Gb(Projectors.Need(bytes))} of graphics memory while the model is loaded. **Get picture input** downloads the file again.";

    /// <summary>Said when the projectors removed were also another model's in the same folder.</summary>
    public static string AlsoLoses(IReadOnlyList<string> models) =>
        $"{Join(models)} in the same folder {(models.Count == 1 ? "uses" : "use")} the same file and can’t see pictures afterwards either.";

    public static string Removed(string model, IReadOnlyList<string> alsoLost) =>
        $"Removed the picture input of {model}" + (alsoLost.Count > 0 ? $" (and of {Join(alsoLost)})." : ".");

    /// <summary>Delete's line when the projector goes with the model.</summary>
    public static string DeletedWith(IReadOnlyList<(string Name, long Bytes)> files) =>
        $"Its picture input, {List(files)}, is deleted with it, because no other model in the folder uses it.";

    /// <summary>Delete's line when another model in the folder still uses the projector.</summary>
    public static string KeptOnDelete(IReadOnlyList<string> files, IReadOnlyList<string> users) =>
        $"Its picture input ({Join(files)}) stays, because {Join(users)} in the same folder {(users.Count == 1 ? "uses" : "use")} it too.";

    /// <summary>
    /// Whether to say that a benchmark's layer setting is not used now (<see cref="LoadDecision.Decide"/> uses it only
    /// for a load with the projector as it was measured). Not said when the benchmark put every layer on the card and the
    /// projector has only gone since: the model then has more room than it had, and loads whole as before.
    /// </summary>
    public static bool BenchmarkUnused(ModelRecord? record, bool seesNow) =>
        record is { TunedGpuLayers: { } layers } && record.TunedWithProjector != seesNow && (layers >= 0 || seesNow);

    /// <summary>Under a benchmark's figures whose layer setting was found with the projector loaded differently from now.</summary>
    public static string BenchmarkStale(bool seesNow) => seesNow
        ? "DOG.ai isn’t using this model’s layer setting, because it was found without picture input. Run the benchmark again to find one with it."
        : "DOG.ai isn’t using this model’s layer setting, because it was found with picture input. Run the benchmark again to find one without it.";

    /// <summary>The defaults block's note when the General default has no projector.</summary>
    public static string GeneralCannotSee(string model) =>
        $"{model}, the default for **General**, can’t see pictures. Models marked “{Projectors.Label}” can. For one downloaded in DOG.ai, " +
        "⋯ › **Get picture input** looks for its file.";

    private static string List(IReadOnlyList<(string Name, long Bytes)> files) =>
        Join(files.Select(f => $"{f.Name} ({Sizes.Gb(f.Bytes)})").ToList());

    private static string Join(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1],
    };
}
