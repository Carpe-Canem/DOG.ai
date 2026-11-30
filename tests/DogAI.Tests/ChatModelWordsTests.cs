using DogAI.Core.Models;
using DogAI.Core.Text;

namespace DogAI.Tests;

/// <summary>
/// After M34 step 5 (the owner's yes): once the chat engine had failed, Write the lines, Write it for me and video's
/// Write it for me said "No chat model is loaded, and none is set as the default", the wrong reason (a default was
/// set; DOG.ai never loads a failed model again by itself). They now say what the engine said and how to go on.
/// </summary>
public class ChatModelWordsTests
{
    [Fact]
    public void After_a_failure_the_engines_reason_comes_first_then_how_to_go_on()
    {
        var line = ChatModelWords.AfterFailure("The model engine stopped unexpectedly.");
        Assert.Equal("The model engine stopped unexpectedly. Load the chat model again in " + ScreenNames.Name(ModelsPlaces.LibraryName) + " or with the model button, then try again.", line);
        Assert.StartsWith("The chat model couldn’t be loaded. Load the chat model again", ChatModelWords.AfterFailure(null));
        Assert.StartsWith("The chat model couldn’t be loaded. ", ChatModelWords.AfterFailure("  "));
        Assert.DoesNotContain("none is set as the default", line);
    }

    [Theory]
    [InlineData("Components/Images/LetteringEditor.razor")]
    [InlineData("Components/Images/PromptHelperBox.razor")]
    [InlineData("Components/Video/VideoWriterBox.razor")]
    public void Each_helper_says_the_engines_reason_when_the_model_failed(string file)
    {
        var text = File.ReadAllText(Path.Combine(LetteringTests.Repo, "src", "DogAI.UI", file));
        var notReady = text.IndexOf("if (!ready)", StringComparison.Ordinal);
        Assert.True(notReady > 0);
        var block = text[notReady..text.IndexOf("return;", notReady, StringComparison.Ordinal)];
        Assert.Contains("Engine.State == EngineState.Failed", block);
        Assert.Contains("ChatModelWords.AfterFailure(Engine.Error)", block);
        // "Loading the chat model…" must not stay beside the error (Write it for me kept it; the editor clears it in finally).
        if (!file.Contains("Lettering")) Assert.Contains("_status = null;", block);
    }
}
