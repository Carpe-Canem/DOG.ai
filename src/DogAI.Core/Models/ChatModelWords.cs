using DogAI.Core.Text;

namespace DogAI.Core.Models;

/// <summary>What a helper that needs the chat model (Write the lines, Write it for me, video's Write it for me) says.</summary>
public static class ChatModelWords
{
    /// <summary>
    /// The line when the chat model has failed (the engine stopped, or a load failed): the engine's own reason, then how
    /// to go on. DOG.ai never loads a failed model again by itself, so "no model is set as the default" would be the
    /// wrong reason here (found in M34 step 5). The reason may carry a place's name set apart, as the engine's errors do.
    /// </summary>
    public static string AfterFailure(string? engineError) =>
        (string.IsNullOrWhiteSpace(engineError) ? "The chat model couldn’t be loaded." : engineError.Trim())
        + " Load the chat model again in " + ScreenNames.Name(ModelsPlaces.LibraryName) + " or with the model button, then try again.";
}
