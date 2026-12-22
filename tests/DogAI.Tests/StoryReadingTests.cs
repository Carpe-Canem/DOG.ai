using DogAI.Core.Characters;
using DogAI.Core.Chat;
using DogAI.Core.Stories;
using DogAI.Core.Text;
using DogAI.Core.Voice;

namespace DogAI.Tests;

/// <summary>Reading an adventure aloud with a voice of your own, and stories whose every line names its speaker.</summary>
public class StoryReadingTests
{
    private static readonly Person[] People = [new("Mara", Pronoun.She), new("Ben", Pronoun.He), new("Alex", You: true)];

    private static IReadOnlyList<int?> Guess(params string[] paragraphs) => Guess(People, paragraphs);

    private static IReadOnlyList<int?> Guess(Person[] people, string[] paragraphs)
    {
        var guess = new SpeakerGuess(people);
        return paragraphs.SelectMany(p => guess.Assign(Quotations.Split(p))).ToList();
    }

    [Theory]
    [InlineData("“Hello,” you say.")]
    [InlineData("“Hello?” you ask Mara.")]
    [InlineData("“Hello,” you quietly say, and Mara looks up.")]
    [InlineData("“Hello!” I shout.")]
    [InlineData("“Hello,” you called out.")]
    [InlineData("You say, “Hello.”")]
    [InlineData("You lean closer and whisper: “Hello.”")]
    [InlineData("You say, “Hello.” Mara smiles.")]
    [InlineData("“I am Mara,” you say.")]
    [InlineData("“Hello,” said Alex.")]
    public void A_line_you_say_is_yours(string text) => Assert.Equal([2], Guess(text));

    [Theory]
    [InlineData("You turn to her. “Go.”", null)]
    [InlineData("You hear a voice. “Who's there?”", null)]
    [InlineData("You ask her about the key. “Gone.”", null)]
    [InlineData("“Go,” you hear Mara say.", null)]
    [InlineData("You turn as the guard shouts, “Halt!”", null)]
    [InlineData("“Go.” You say nothing.", null)]
    [InlineData("“Go,” Mara says as you ask again.", 0)]
    [InlineData("“Go,” she tells you, and you say nothing. Mara waits.", null)]
    public void A_sentence_about_you_is_not_your_line(string text, int? who) => Assert.Equal([who], Guess(text));

    [Fact]
    public void You_carry_on_after_your_own_tag_and_are_never_the_she_nearby()
    {
        Assert.Equal([2, 2], Guess("“Hello,” you say. “Is anyone here?”"));
        Assert.Equal([2, 2], Guess("“Hello,” you say, “is anyone here?”"));
        Assert.Equal([2, null], Guess("“Hello,” you say. You wait. “Is anyone here?”"));
        // You play a woman; the "she" who answers is somebody else.
        Person[] women = [new("Mara", Pronoun.She, You: true), new("Elsa", Pronoun.She)];
        Assert.Equal([0, 1], Guess(women, ["Elsa stands by the door. “Hello,” you say.", "“Hello,” she says."]));
        // Without a player nothing is different: "you" is nobody.
        Assert.Equal([null], Guess([new("Mara", Pronoun.She)], ["“Hello,” you say."]));
    }

    private static StoryCastMember Card(string name, string? voice = null, bool main = false) => new(new Character { Name = name, Voice = voice }, main);
    private static Story Adventure(string cast = "") => new() { Kind = StoryKind.Interactive, Bible = new StoryBible { Cast = cast } };
    private static readonly Persona Alex = new() { Name = "Alex", Voice = "windows:Alex" };

    [Fact]
    public void The_player_is_the_card_you_play_else_your_persona_and_only_in_an_adventure()
    {
        IReadOnlyList<StoryCastMember> cast = [Card("Mara", "windows:Mara"), Card("Ben", main: true)];
        Assert.Equal([new Person("Mara"), new Person("Ben", You: true)], StoryPrompt.Speakers(Adventure(), cast, Alex));
        // The card's own voice first, else the persona's.
        Assert.Equal(["Mara", "Alex"], StoryPrompt.VoicesFor(Adventure(), cast, Alex)!.Voices.Select(v => v?.Model));
        Assert.Equal("Ben", StoryPrompt.VoicesFor(Adventure(), [Card("Ben", "windows:Ben", main: true)], Alex)!.Voices[0]!.Model);

        IReadOnlyList<StoryCastMember> played = [Card("Mara", "windows:Mara")];
        Assert.Equal([new Person("Mara"), new Person("Alex", You: true)], StoryPrompt.Speakers(Adventure(), played, Alex));
        Assert.Equal(["Mara", "Alex"], StoryPrompt.VoicesFor(Adventure(), played, Alex)!.Voices.Select(v => v?.Model));
        // "You" is no name to look for in a passage ("You turn").
        Assert.Equal("", StoryPrompt.Speakers(Adventure(), played, new Persona { Name = "You", Voice = "windows:A" })[1].Name);
        // A card of your name that the narrator plays is somebody else.
        Assert.Equal([new Person("Alex"), new Person("", You: true)], StoryPrompt.Speakers(Adventure(), [Card("Alex")], Alex));

        // The main character in the Cast box is you.
        Assert.Equal([new Person("Elara", You: true), new Person("Silas")], StoryPrompt.Speakers(Adventure("Elara: a cartographer\nSilas: a guard"), [], Alex));
        Assert.Equal([new Person("Mara"), new Person("Silas"), new Person("Jo", You: true)],
            StoryPrompt.Speakers(Adventure("Silas: a guard\nJo, the main character, whom you play."), played, Alex));
        Assert.Equal([new Person("Mara"), new Person("Silas"), new Person("Alex", You: true)], StoryPrompt.Speakers(Adventure("Silas: a guard"), played, Alex));
    }

    [Fact]
    public void Without_a_voice_or_in_a_written_story_everything_is_as_before()
    {
        IReadOnlyList<StoryCastMember> played = [Card("Mara", "windows:Mara")];
        var story = Adventure("Silas: a guard");
        Assert.Equal(StoryPrompt.People(story, played), StoryPrompt.Speakers(story, played, new Persona { Name = "Alex" }));
        Assert.Equal(StoryPrompt.People(story, played), StoryPrompt.Speakers(story, played, null));
        Assert.Null(StoryPrompt.VoicesFor(story, [Card("Mara")], new Persona { Name = "Alex" }));
        story.Kind = StoryKind.Authored;
        Assert.Equal(StoryPrompt.People(story, played), StoryPrompt.Speakers(story, played, Alex));
        Assert.Null(StoryPrompt.VoicesFor(story, [Card("Mara", main: true)], Alex));
    }

    [Fact]
    public void Colour_and_voice_agree_on_your_lines()
    {
        const string passage = "“Hello,” you say. “Anyone?”\n\nMara turns. “Me.”";
        var html = string.Concat(MarkdownRenderer.Render(passage, speech: true, speakers: [new Speaker("Mara", 1), new Speaker("Ben", 2, You: true)]).Select(s => s.Html));
        Assert.Contains("<span class=\"say tone-2\">“Hello,”</span>", html);
        Assert.Contains("<span class=\"say tone-2\">“Anyone?”</span>", html);
        Assert.Contains("<span class=\"say tone-1\">“Me.”</span>", html);
        var cast = new VoiceCast([new Person("Mara"), new Person("Ben", You: true)], [new VoiceId(VoiceKind.Windows, "M"), new VoiceId(VoiceKind.Windows, "B")]);
        Assert.Equal([1, null, 1, null, 0], VoicedPieces.Split(passage, cast).Select(p => p.Speaker));
        Assert.Empty(cast.LinesOf("I open the door."));
        Assert.Equal(["“Hi.”"], cast.LinesOf("I say “Hi.” and *wait*").Select(p => p.Text));
    }

    [Theory]
    [InlineData(StoryKind.Interactive)]
    [InlineData(StoryKind.Authored)]
    public void The_model_is_told_to_name_speakers_only_when_the_story_asks_for_it(StoryKind kind)
    {
        var story = new Story { Kind = kind, Outline = kind == StoryKind.Authored ? [new StoryChapter { Title = "The Ferry" }] : [] };
        story.Bible.PointOfView = "Second person (you)";
        string All()
        {
            var layout = StoryPrompt.Layout(story, "A summary.", new StoryState { Location = "Dock" });
            var turn = StoryPrompt.ForPrompt(story, [new ChatMessage { Id = 1, Role = ChatRole.User, Content = "Go on" }])[0].Content;
            return string.Join("\n---\n", layout.Parts.Select(p => p.Text).Append(layout.FinalInstruction ?? "").Append(turn)
                .Concat(StoryPrompt.RevisePrompt(story, "Before.", "This.", "After.", ReviseKind.Expand).Select(m => m.Content)));
        }
        var off = All();
        story.NameSpeakers = true;
        var on = All();
        Assert.DoesNotContain("speaker's name", off);
        Assert.Equal(kind == StoryKind.Interactive, on.Contains("the player says nothing but what the player typed."));
        // Taking out what was added gives the prompt as it is without it.
        var instruction = StoryPrompt.NameSpeakersInstruction.Replace("{you}", kind == StoryKind.Interactive ? " Only the other characters speak: the player says nothing but what the player typed." : "");
        Assert.Equal(off, on.Replace("\n\n" + instruction, "").Replace(" " + StoryPrompt.PlayerIsSilent, "").Replace("\n" + StoryPrompt.NameSpeakersReminder, ""));
        Assert.Equal(3, on.Split("speaker's name right beside").Length - 1); // the instruction, the reminder, the selection tools

        story.Bible.PointOfView = "First person (I)";
        Assert.Contains("write \"I say\"", All());
        story.Bible.PointOfView = "Third person, close on one character";
        Assert.DoesNotContain("write \"", All());
    }
}
