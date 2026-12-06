using DogAI.Core.Settings;
using DogAI.Core.Voice;

namespace DogAI.Tests;

/// <summary>A voice's own speed on screen (M36 step 3): the words, the list in Settings › Voice, and where the row is.</summary>
public class VoiceSpeedScreenTests
{
    private static string Ui(params string[] parts) =>
        File.ReadAllText(Path.Combine([TestPaths.Repo, "src", "DogAI.UI", .. parts])).Replace("\r\n", "\n");

    private static VoiceId Id(string text) => VoiceId.Parse(text)!;

    [Theory]
    [InlineData(1.0, "1.0×")]
    [InlineData(1.2, "1.2×")]
    [InlineData(1.25, "1.25×")]
    [InlineData(0.9, "0.9×")]
    [InlineData(0.5, "0.5×")]
    [InlineData(2.0, "2.0×")]
    public void A_speed_is_written_as_the_slider_shows_it(double speed, string written) =>
        Assert.Equal(written, VoiceSpeedWords.Times(speed));

    [Fact]
    public void The_range_line_names_what_is_on_this_pc()
    {
        Assert.Equal("Chatterbox and cloned voices go from 0.9× to 1.25×.", CardVoices.RangeNote(true, true));
        Assert.Equal("Chatterbox goes from 0.9× to 1.25×.", CardVoices.RangeNote(true, false));
        Assert.Equal("Cloned voices go from 0.9× to 1.25×.", CardVoices.RangeNote(false, true));
        Assert.Equal("At a slower or faster setting, they stay at 0.9× or 1.25×.", CardVoices.RangeMore(true, true));
        Assert.Equal("At a slower or faster setting, Chatterbox stays at 0.9× or 1.25×.", CardVoices.RangeMore(true, false));
        Assert.Equal("At a slower or faster setting, they stay at 0.9× or 1.25×.", CardVoices.RangeMore(false, true));
    }

    [Fact]
    public void The_untrue_lines_of_M30_are_gone_from_the_screen()
    {
        var settings = Ui("Components", "Voice", "VoiceSettings.razor");
        Assert.DoesNotContain("voice-speed-card", settings);
        Assert.DoesNotContain("voice-speed-cloned", settings);
        Assert.Contains("id=\"voice-speed-range\"", settings);
        Assert.Contains("CardVoices.RangeNote(_onCard, _cloned)", settings);
        Assert.Contains("<Hint id=\"voice-speed-general\">@VoiceSpeedWords.GeneralLine</Hint>", settings);
        // Supertonic's own line stays.
        Assert.Contains("id=\"voice-speed-supertonic\"", settings);
    }

    [Fact]
    public void A_voice_list_marks_a_voice_with_a_speed_of_its_own()
    {
        var heart = new VoiceOption(Id("kokoro:kokoro-en/af_heart"), "Heart (American English, female)", "Kokoro");
        Assert.Equal("Heart (American English, female) · 1.2×", VoiceSpeedWords.Option(heart, 1.2));
        Assert.Equal("Heart (American English, female)", VoiceSpeedWords.Option(heart, null));
        var chatterbox = new VoiceOption(Id("chatterbox:chatterbox-turbo-GGUF/default"), "Chatterbox", "Chatterbox", Card: CardVoices.Mark(VoiceKind.Chatterbox));
        Assert.Equal("Chatterbox · 1.1× · " + CardVoices.Mark(VoiceKind.Chatterbox), VoiceSpeedWords.Option(chatterbox, 1.1));
    }

    [Fact]
    public void Settings_lists_every_voice_with_a_speed_of_its_own_also_one_not_on_this_pc()
    {
        var heart = new VoiceOption(Id("kokoro:kokoro-en/af_heart"), "Heart (American English, female)", "Kokoro");
        var speeds = new Dictionary<string, double>
        {
            ["kokoro:kokoro-en/af_heart"] = 1.2,
            ["kokoro:kokoro-en/am_adam"] = 0.8,
            ["cloned:3"] = 1.1,
            ["cloned:9"] = 0.95,
            ["not a voice"] = 1.5,
        };
        var list = VoiceSpeedWords.List(speeds, [heart], new Dictionary<long, string> { [3] = "Bria" });
        Assert.Equal(4, list.Count);
        Assert.Equal(
            ["A deleted cloned voice", "Adam (American English, male) (not on this PC)", "Bria (Qwen3-TTS isn’t on this PC)", "Heart (American English, female)"],
            list.Select(l => l.Name));
        Assert.True(list.Single(l => l.Name.StartsWith("Heart", StringComparison.Ordinal)).Here);
        Assert.All(list.Where(l => !l.Name.StartsWith("Heart", StringComparison.Ordinal)), l => Assert.False(l.Here));
        Assert.Equal(1.1, list.Single(l => l.Id.ClonedId == 3).Speed);
    }

    [Fact]
    public void The_row_saves_at_once_and_is_made_anew_for_each_voice()
    {
        var row = Ui("Components", "Voice", "VoiceSpeedRow.razor");
        // Saved at once in VoiceSpeeds: no page's Save carries it (the plan's default 7).
        Assert.Contains("await Speeds.SetAsync(Voice, speed);", row);
        Assert.Contains("Speeds.SetAsync(Voice, null)", row);
        // The slider's range is the voice's kind's, and a voice that follows the general speed shows it held to that range.
        Assert.Contains("VoiceSpeeds.RangeOf(Voice.Kind)", row);
        Assert.Contains("Own ?? VoiceSpeeds.Held(Voice.Kind, General ?? _general)", row);
        Assert.Contains("Speeds.GeneralChanged += OnGeneral;", row);
        Assert.Contains("Speeds.GeneralChanged -= OnGeneral;", row);
        Assert.Contains("Speeds.Changed -= Refresh;", row);

        // Every host keys it on the voice, so a slider of another range is never reused.
        var picker = Ui("Components", "VoicePicker.razor");
        Assert.Contains("<VoiceSpeedRow @key=\"chosen.Id.ToString()\" Voice=\"@chosen.Id\" General=\"@General\" SupertonicLine=\"@(General is null)\" />", picker);
        Assert.Contains("@if (Chosen is { } chosen)", picker);
        Assert.Contains("@VoiceSpeedWords.Option(v, Speeds.Own(v.Id))", picker);
        var cloned = Ui("Components", "Voice", "ClonedVoicesBox.razor");
        Assert.Contains("<VoiceSpeedRow @key=\"v.Id\" Voice=\"@VoiceId.Cloned(v.Id)\"", cloned);

        // The editors keep only the voice in their form: the speed is not part of what Save, Cancel or Discard handle.
        foreach (var page in new[] { "CharacterEditor.razor", "StoryEditor.razor" })
            Assert.DoesNotContain("VoiceSpeeds", Ui("Pages", page));
    }

    [Fact]
    public void Settings_tells_rows_that_follow_the_general_speed_when_it_moves()
    {
        var settings = Ui("Components", "Voice", "VoiceSettings.razor");
        Assert.Contains("if (speedMoved) Speeds.TellGeneral(changed.VoiceSpeed);", settings);
        Assert.Contains("General=\"@s.VoiceSpeed\"", settings);
        Assert.Contains("id=\"set-voice-speeds\"", settings);
        Assert.Contains(SettingsCatalog.Entries, e => e.Anchor == "set-voice-speeds" && e.Title == VoiceSpeedWords.ListTitle);
    }

    [Fact]
    public void The_general_speed_is_passed_to_whoever_listens()
    {
        var speeds = new VoiceSpeeds();
        double? heard = null;
        speeds.GeneralChanged += s => heard = s;
        speeds.TellGeneral(1.35);
        Assert.Equal(1.35, heard);
    }
}
