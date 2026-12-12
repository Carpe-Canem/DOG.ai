using DogAI.Core;

namespace DogAI.Engine.Images;

/// <summary>
/// Finds the picture engine (stable-diffusion.cpp's sd-server). Only two places count: an explicit override for tests,
/// then DOG.ai's own copy in the engine folder, installed from Models › Engines. Nothing on PATH or from winget is used,
/// so the program that sees picture prompts is always one DOG.ai installed and checked.
/// </summary>
public sealed class SdServerLocator(AppPaths paths)
{
    public const string OverrideVariable = "DOGAI_SD_SERVER";
    public const string FileName = "sd-server.exe";

    public string? Find() => Candidates().FirstOrDefault(File.Exists);

    /// <summary>
    /// The build of the program at that path, as DOG.ai's install wrote it beside it ("master-1221-9e2415c"), or null
    /// when nothing says (M38 step 6: a program DOG.ai didn't install, or no version file).
    /// </summary>
    public static string? TagBeside(string exe)
    {
        try
        {
            var file = Path.Combine(Path.GetDirectoryName(exe) ?? "", "dogai-image-engine.txt");
            return File.Exists(file) ? File.ReadAllText(file).Split('|')[0].Trim() is { Length: > 0 } tag ? tag : null : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static readonly string MissingMessage = "The picture engine (stable-diffusion.cpp) isn’t installed yet. Get it in " + DogAI.Core.Text.ScreenNames.Name(DogAI.Core.Models.ModelsPlaces.EnginesName) + ".";

    private IEnumerable<string> Candidates()
    {
        if (Environment.GetEnvironmentVariable(OverrideVariable) is { Length: > 0 } explicitPath)
            yield return explicitPath;
        yield return Path.Combine(paths.ImageEngineDirectory, FileName);
    }
}
