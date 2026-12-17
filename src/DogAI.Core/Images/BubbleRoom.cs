namespace DogAI.Core.Images;

/// <summary>What a new picture is asked to leave for bubbles (M34 step 4). Saved by name nowhere; memory only.</summary>
public enum BubbleChoice
{
    Off,
    Speech,
    Thought,
}

/// <summary>
/// <b>Leave room for bubbles</b> (M34 step 4): one bubble tag at the end of a tag checkpoint's prompt, so the picture
/// draws empty bubbles that <b>Find bubbles</b> can fill. The trial (M34 step 1, bar a) drew it there, after the scene,
/// and 14 of the 15 checkpoints tried reached at least 12 pictures in 20 with a usable bubble; eight did better with
/// <c>blank speech bubble</c>, seven with <c>thought bubble</c>, so the owner picks at each draw (2026-11-30), for every
/// tag checkpoint. Sentence checkpoints and picture model kinds were never tried, so it is not offered for them.
/// With the choice off, nothing is added: every request is byte for byte as before. The negative words are not touched
/// ("text" in them made almost no difference in the trial).
/// </summary>
public static class BubbleRoom
{
    public const string SpeechTag = "blank speech bubble";
    public const string ThoughtTag = "thought bubble";

    public const string Label = "Bubbles";

    public const string About = "**Speech** and **Thought** put a bubble tag at the end of the prompt, so the picture comes with empty bubbles to fill with **Add text…**. Some checkpoints draw speech bubbles better. Others draw thought bubbles better.";

    public static string? Tag(BubbleChoice choice) => choice switch
    {
        BubbleChoice.Speech => SpeechTag,
        BubbleChoice.Thought => ThoughtTag,
        _ => null,
    };

    public static string Name(BubbleChoice choice) => choice switch
    {
        BubbleChoice.Speech => "Speech",
        BubbleChoice.Thought => "Thought",
        _ => "None",
    };

    /// <summary>Offered only for a checkpoint trained on tags (never a sentence checkpoint or a picture model kind).</summary>
    public static bool Offered(CheckpointSettings? card, PictureKind? kind) => kind is null && card is { Style: PromptStyle.Tags };

    /// <summary>The choice a prompt box holds: a bubble tag as one of its pieces (the speech tag first).</summary>
    public static BubbleChoice Of(string? prompt) =>
        PromptPieces.Has(prompt, SpeechTag) ? BubbleChoice.Speech
        : PromptPieces.Has(prompt, ThoughtTag) ? BubbleChoice.Thought
        : BubbleChoice.Off;

    /// <summary>
    /// The prompt with the choice in it: the other bubble tag taken out (only where it is a piece of its own), the chosen
    /// one put at the end (never twice). Off takes both out. Everything else stays as typed, so Off after Speech gives
    /// the box back.
    /// </summary>
    public static string Set(string? prompt, BubbleChoice choice)
    {
        var text = prompt ?? "";
        if (choice != BubbleChoice.Speech) text = PromptPieces.Remove(text, SpeechTag);
        if (choice != BubbleChoice.Thought) text = PromptPieces.Remove(text, ThoughtTag);
        return Tag(choice) is { } tag ? PromptPieces.Insert(text, tag) : text;
    }
}
