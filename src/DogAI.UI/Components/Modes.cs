namespace DogAI.UI.Components;

public sealed record ModeInfo(string Id, string Label);

/// <summary>The six top-level areas of the app. The Id is also the route and the icon name.</summary>
public static class Modes
{
    public static IReadOnlyList<ModeInfo> All { get; } =
    [
        new("general", "General"),
        new("characters", "Characters"),
        new("story", "Story"),
        new("images", "Images"),
        new("video", "Video"),
        new("models", "Models"),
    ];
}
