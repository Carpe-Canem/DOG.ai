using DogAI.Core.Text;
using DogAI.Core.Voice;

namespace DogAI.Tests;

/// <summary>A click in a text being read: which sentence it is, whatever the text was cut into.</summary>
public class ReadingPlaceTests
{
    private static List<string> Spoken(string markdown, VoiceCast? cast = null) =>
        (cast is null ? (ISpokenSplitter)new SentencePieces() : new VoicedPieces(cast)).Finish(markdown)
        .Select(p => p.Plain ? p.Text : SpeechText.ForSpeech(p.Text)).ToList();

    /// <summary>What would be read after a click right before <paramref name="click"/> on screen.</summary>
    private static string? ReadFrom(string markdown, string shown, string click, int occurrence = 1, VoiceCast? cast = null)
    {
        var at = -1;
        for (var i = 0; i < occurrence; i++) at = shown.IndexOf(click, at + 1, StringComparison.Ordinal);
        Assert.True(at >= 0, $"“{click}” is not on screen");
        var spoken = Spoken(markdown, cast);
        if (ReadingPlace.Find(spoken, shown, at) is not { } skip) return null;
        return string.Join(" ", spoken.Select(w => ReadingPlace.After(w, ref skip)).Where(w => w is { Length: > 0 }));
    }

    [Fact]
    public void A_click_anywhere_in_a_sentence_starts_at_that_sentence()
    {
        const string text = "First sentence here. The second one is longer. A third follows.";
        Assert.Equal("The second one is longer. A third follows.", ReadFrom(text, text, "longer"));
        Assert.Equal("The second one is longer. A third follows.", ReadFrom(text, text, "The second"));
        Assert.Equal("The second one is longer. A third follows.", ReadFrom(text, text, ". A third"));
        Assert.Equal(text, ReadFrom(text, text, "sentence"));
        Assert.Equal("A third follows.", ReadFrom(text, text, "third"));
        Assert.Equal("A third follows.", string.Join("", Tail(text)));
        static IEnumerable<string> Tail(string t)
        {
            var spoken = Spoken(t);
            var skip = ReadingPlace.Find(spoken, t, t.Length)!.Value;
            return spoken.Select(w => ReadingPlace.After(w, ref skip)).OfType<string>();
        }
    }

    [Fact]
    public void The_same_sentence_twice_is_read_from_the_one_clicked()
    {
        const string text = "No. She waits a while by the door. No. He leaves.";
        Assert.Equal("No. He leaves.", ReadFrom(text, text, "No", occurrence: 2));
        Assert.Equal(text, ReadFrom(text, text, "No", occurrence: 1));
    }

    [Fact]
    public void Marks_the_page_does_not_show_and_things_that_are_not_said_do_not_move_the_place()
    {
        Assert.Equal("She smiled again. The end.", ReadFrom("Mara was **very** late. She *smiled* again. The end.",
            "Mara was very late. She smiled again. The end.", "smiled"));
        Assert.Equal("pears. plums.", ReadFrom("Buy:\n\n1. apples\n2. pears\n3. plums", "Buy:\n\napples\npears\nplums", "pears"));
        const string code = "Run this command now.\n\n```\nvar x = 1;\n```\n\nThen look at the result. It says one.";
        const string shown = "Run this command now.\nvar x = 1;\nThen look at the result. It says one.";
        Assert.Equal("Then look at the result. It says one.", ReadFrom(code, shown, "x ="));
        Assert.Equal("It says one.", ReadFrom(code, shown, "says"));
        // An address is left out of what is said.
        const string link = "Start with this one. See https://example.com/page for the longer story. Then stop there.";
        Assert.Equal("Then stop there.", ReadFrom(link, link, "stop"));
        // Nothing is said from there on.
        Assert.Null(ReadFrom("Look at this.\n\n```\nlast words\n```", "Look at this.\nlast words", "words"));
        Assert.Null(ReadingPlace.Find([], "", 0));
    }

    [Fact]
    public void A_tag_belongs_to_the_line_it_follows_and_each_line_keeps_its_place()
    {
        var cast = new VoiceCast(new[] { "Mara", "Ben" }, [new VoiceId(VoiceKind.Windows, "M"), new VoiceId(VoiceKind.Windows, "B")]);
        const string text = "Mara looked up. “You're late!” she said. “The bridge was out,” Ben said.\n\nThe rain fell.";
        Assert.Equal("“You're late!” she said. “The bridge was out,” Ben said. The rain fell.", ReadFrom(text, text, "she said", cast: cast));
        Assert.Equal("“The bridge was out,” Ben said. The rain fell.", ReadFrom(text, text, "“The bridge", cast: cast));
        Assert.Equal("“The bridge was out,” Ben said. The rain fell.", ReadFrom(text, text, "Ben said", cast: cast));
        Assert.Equal("The rain fell.", ReadFrom(text, text, "rain", cast: cast));
    }

    [Fact]
    public void What_is_left_of_a_piece_starts_with_its_own_words()
    {
        var skip = 3;
        Assert.Equal("“Then?”", ReadingPlace.After("“Now.” “Then?”", ref skip));
        Assert.Equal(0, skip);
        skip = 10;
        Assert.Null(ReadingPlace.After("Four, five.", ref skip));
        Assert.Equal(2, skip);
        Assert.Equal("d here.", ReadingPlace.After("End here.", ref skip));
    }
}
