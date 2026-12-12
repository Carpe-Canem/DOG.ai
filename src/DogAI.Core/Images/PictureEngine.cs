using DogAI.Core.Voice;

namespace DogAI.Core.Images;

/// <summary>
/// The picture engine DOG.ai installs (M38 step 2, the owner's decision 4, 2026-12-11): one tried build of
/// stable-diffusion.cpp, pinned as the voice engine is since M30. Nothing newer is looked for; a newer DOG.ai brings a
/// newer pin, tried the same way (every picture and clip drawn again on it, its start lists read against its help).
/// Both files are pinned by name, size and SHA-256 (the runtime is the same file as in the build before:
/// <c>fe2036…f38d</c> on both releases, read from GitHub on 2026-12-11).
/// </summary>
public static class PictureEngine
{
    public const string Tag = "master-1221-9e2415c";

    public const string Flavor = "CUDA 12";

    /// <summary>The CUDA version the build needs from the graphics driver.</summary>
    public static readonly Version NeedsCuda = new(12, 0);

    public static PinnedFile Program { get; } = new("sd-master-9e2415c-bin-win-cuda12-x64.zip", 441_745_528,
        "d1113ee454c9f4304b27096e98c2b276bf3b3b69c7dcc504bd45512fb36e30ad");

    public static PinnedFile Runtime { get; } = new("cudart-sd-bin-win-cu12-x64.zip", 563_452_046,
        "fe20366827d357c00797eebb58244dddab7fd9a348d70090c3871004c320f38d");

    /// <summary>What to say instead of offering it when this PC cannot run it. Null when it can.</summary>
    public static string? Unsuitable(Version? driverCuda) => driverCuda switch
    {
        null => "The picture engine requires an NVIDIA graphics card, and no NVIDIA driver was found.",
        { } v when v < NeedsCuda => $"The picture engine requires a graphics driver that supports CUDA 12. This one supports CUDA {v}. Update the NVIDIA driver, then check again.",
        _ => null,
    };

    /// <summary>
    /// The line beside <b>Update</b> when DOG.ai's own copy is another build than the pin (an install from before M38
    /// step 2, which took the newest release): what is there, and why this one. Null when nothing or the pin is there.
    /// </summary>
    public static string? NotThePin(string? installedTag) =>
        installedTag is null || installedTag == Tag ? null
        : $"DOG.ai’s copy is {installedTag}. This version of DOG.ai was tried with {Tag}, so **Update** installs that one.";

    /// <summary>
    /// Why LTX-2.3 clips can't be made with the picture engine found, or null (M38 step 6, from the review): an older
    /// build (an install from before M38 step 2, until <b>Update</b> is pressed) ends at the first step on the
    /// checkpoint's fp8 weights and refuses the LoRA switch at start, so the owner would see the engine's own failure.
    /// Null when the build is the pin or not known (a program DOG.ai didn't install, which says no build).
    /// </summary>
    public static string? LtxProblem(string? engineTag) =>
        engineTag is null || engineTag == Tag ? null
        : $"LTX-2.3 requires the picture engine {Tag}. DOG.ai’s copy is {engineTag}, which can’t make its clips. Press **Update** in " + Text.ScreenNames.Name(Models.ModelsPlaces.EnginesName) + ".";
}
