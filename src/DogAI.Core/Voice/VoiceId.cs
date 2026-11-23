namespace DogAI.Core.Voice;

/// <summary>The kinds of voice DOG.ai can speak with.</summary>
public enum VoiceKind
{
    /// <summary>A voice that comes with Windows. Always there, no download.</summary>
    Windows,

    /// <summary>A speaker inside a downloaded Kokoro voice pack (one model, many voices).</summary>
    Kokoro,

    /// <summary>A downloaded Piper voice (one model, one voice).</summary>
    Piper,

    /// <summary>A voice inside a downloaded Supertonic 3 package (one model, ten voices: F1 to F5, M1 to M5; M30 step 2).</summary>
    Supertonic,

    /// <summary>
    /// Chatterbox Turbo's one voice (M30 step 3), spoken on the graphics card by the voice engine: "chatterbox:&lt;folder&gt;/default".
    /// </summary>
    Chatterbox,

    /// <summary>
    /// A voice the owner made from a clip (M30 step 4), spoken by Qwen3-TTS on the graphics card: "cloned:&lt;id&gt;", the
    /// id of its row in the database (its name and clip are there).
    /// </summary>
    Cloned,
}

/// <summary>
/// Names one voice, saved as text in settings, on characters and on stories:
/// "windows:Microsoft Zira Desktop", "kokoro:kokoro-multi-lang-v1_0/af_heart", "piper:vits-piper-en_US-amy-medium",
/// "supertonic:sherpa-onnx-supertonic-3-tts-int8-2026-05-11/M5".
/// Downloaded voices are named by their folder inside the voice folder, so moving the models folder keeps them.
/// </summary>
public sealed record VoiceId(VoiceKind Kind, string Model, string? Speaker = null)
{
    public override string ToString() => Kind switch
    {
        VoiceKind.Windows => "windows:" + Model,
        VoiceKind.Kokoro => $"kokoro:{Model}/{Speaker}",
        VoiceKind.Supertonic => $"supertonic:{Model}/{Speaker}",
        VoiceKind.Chatterbox => $"chatterbox:{Model}/{Speaker}",
        VoiceKind.Piper => "piper:" + Model,
        VoiceKind.Cloned => "cloned:" + Model,
        _ => throw new InvalidOperationException($"Unknown voice kind {Kind}."),
    };

    /// <summary>Reads a saved voice name. Null for empty or unreadable text, which means "the default voice".</summary>
    public static VoiceId? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var colon = text.IndexOf(':');
        if (colon <= 0 || colon == text.Length - 1) return null;
        var rest = text[(colon + 1)..].Trim();
        switch (text[..colon].Trim().ToLowerInvariant())
        {
            case "windows":
                return new VoiceId(VoiceKind.Windows, rest);
            case "piper":
                return rest.Contains('/') || rest.Contains('\\') ? null : new VoiceId(VoiceKind.Piper, rest);
            case "kokoro":
                return InPack(VoiceKind.Kokoro, rest);
            case "supertonic":
                return InPack(VoiceKind.Supertonic, rest);
            case "chatterbox":
                return InPack(VoiceKind.Chatterbox, rest);
            case "cloned":
                return long.TryParse(rest, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0
                    ? Cloned(id) : null;
            default:
                return null;
        }
    }

    /// <summary>The cloned voice kept as row <paramref name="id"/>.</summary>
    public static VoiceId Cloned(long id) => new(VoiceKind.Cloned, id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The row id of a cloned voice; null for any other kind.</summary>
    public long? ClonedId => Kind == VoiceKind.Cloned && long.TryParse(Model, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : null;

    /// <summary>"folder/voice": one folder inside the voice folder, then the voice's name in that pack.</summary>
    private static VoiceId? InPack(VoiceKind kind, string rest)
    {
        var slash = rest.LastIndexOf('/');
        if (slash <= 0 || slash == rest.Length - 1) return null;
        var folder = rest[..slash];
        return folder.Contains('/') || folder.Contains('\\') ? null : new VoiceId(kind, folder, rest[(slash + 1)..]);
    }

    /// <summary>
    /// The voice's name as lists show it: "Heart (American English, female)", "M5 (English, male)", a Piper voice's
    /// title, or a Windows voice's own name.
    /// </summary>
    public string Describe() => Kind switch
    {
        VoiceKind.Kokoro => KokoroVoices.Describe(Speaker ?? ""),
        VoiceKind.Supertonic => SupertonicVoices.Describe(Speaker ?? ""),
        VoiceKind.Chatterbox => Chatterbox.VoiceLabel,
        // Its name is the owner's, in the database: lists carry it on the VoiceOption.
        VoiceKind.Cloned => "A cloned voice",
        VoiceKind.Windows => Model.Replace("Microsoft ", ""),
        VoiceKind.Piper => VoiceCatalog.Title(Model),
        _ => VoiceCatalog.Title(Model),
    };
}

/// <summary>A voice that can be picked, with the words shown for it.</summary>
/// <param name="Group">Heading in pickers: "Windows", or the voice pack's name.</param>
/// <param name="Card">"Uses the graphics card · about 2.5 GB" for a voice on the graphics card (<see cref="CardVoices.Mark"/>), else null.</param>
public sealed record VoiceOption(VoiceId Id, string Label, string Group, string? Language = null, string? Card = null);
