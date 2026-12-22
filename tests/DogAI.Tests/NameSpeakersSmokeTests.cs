using System.Text.Json;
using DogAI.Core;
using DogAI.Core.Characters;
using DogAI.Core.Chat;
using DogAI.Core.Stories;
using DogAI.Core.Text;
using DogAI.Core.Voice;
using DogAI.Data;
using DogAI.Engine;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace DogAI.Tests;

/// <summary>
/// <b>Name every speaker</b> with a real model: the same three made-up stories with the switch off and on, through the real
/// chat service. Skipped unless DOGAI_TEST_MODEL points at a chat model. Counts the spoken lines that get a speaker's voice
/// and those left to the narrator (--logger "console;verbosity=detailed"). DOGAI_TEST_NAMES_RUNS passages a story and
/// setting (2 by default; 14 for a count that means something), DOGAI_TEST_NAMES_OUT = a file for every line with the
/// speaker found, to read for wrong ones. The wording is changed only with such a run.
/// </summary>
public class NameSpeakersSmokeTests(ITestOutputHelper output)
{
    private sealed record Case(string Id, StoryKind Kind, string View, string[] Cards, string Opening, string Action);

    private static readonly Dictionary<string, string> About = new()
    {
        ["Mara"] = "Mara is a ferry pilot of forty. She is dry and practical. She keeps her boat running with wire and stubbornness.",
        ["Ben"] = "Ben is a young courier. He talks when he is nervous, and he is nervous often. He owes Mara money.",
        ["Elsa"] = "Elsa is a harbor inspector. She is polite and never lets a thing go. She likes her tea black.",
    };

    private static readonly Case[] Cases =
    [
        new("two", StoryKind.Interactive, "Second person (you)", ["Mara", "Ben"],
            "The ferry office smells of diesel. Mara looks up from the ledger. “You picked a fine night for it,” Mara says. Ben stands by the stove, dripping.",
            "I ask them both what happened to the bridge, and who is to blame. \"I need to be across by morning,\" I say."),
        new("women", StoryKind.Interactive, "Second person (you)", ["Mara", "Elsa"],
            "Elsa sets her cup on the chart table. “The permit, please,” she says. Mara does not move from the wheel.",
            "I step between them and ask them to talk it out while I listen."),
        new("written", StoryKind.Authored, "Third person, close on one character", ["Mara", "Ben", "Elsa"], "",
            "Mara, Ben and Elsa argue in the wheelhouse about whether to cross tonight. Mostly dialogue."),
    ];

    [Fact]
    public async Task Naming_every_speaker_gives_more_lines_their_own_voice()
    {
        var model = Environment.GetEnvironmentVariable("DOGAI_TEST_MODEL");
        if (string.IsNullOrEmpty(model)) return;
        var runs = int.TryParse(Environment.GetEnvironmentVariable("DOGAI_TEST_NAMES_RUNS"), out var n) ? n : 2;
        var outFile = Environment.GetEnvironmentVariable("DOGAI_TEST_NAMES_OUT");
        using var results = outFile is null ? null : new StreamWriter(outFile) { AutoFlush = true };

        var root = Path.Combine(Path.GetTempPath(), "dogai-names-" + Guid.NewGuid().ToString("N"));
        var paths = new AppPaths(root);
        paths.EnsureCreated();
        await using var services = new ServiceCollection().AddSingleton(paths).AddDogData().BuildServiceProvider();
        await services.MigrateDogDatabaseAsync();
        var (store, stories, characters) = (services.GetRequiredService<IChatStore>(), services.GetRequiredService<IStoryStore>(), services.GetRequiredService<ICharacterStore>());
        using var http = new LoopbackHttp();
        using var engine = new EngineManager(http, new LlamaServerLocator(paths));
        await engine.LoadAsync(model, new EngineOptions(ContextLength: 8192));
        Assert.True(engine.IsReady, engine.Error);
        var options = new StoryOptions();
        await options.SetLevelAsync(ThinkingLevel.Off); // the passages alone: what a model writes while it thinks is not read aloud
        var chat = new ChatService(store, engine, characters: characters, stories: stories, storyOptions: options);
        var cards = new Dictionary<string, Character>();
        foreach (var (name, about) in About) cards[name] = await characters.SaveAsync(new Character { Name = name, Description = about, Voice = "windows:" + name });
        var persona = new Persona { Name = "Alex", Voice = "windows:Alex" };

        var share = new Dictionary<bool, (int Lines, int Voiced, int Words, int Passages, int NoChoices)> { [false] = default, [true] = default };
        var only = Environment.GetEnvironmentVariable("DOGAI_TEST_NAMES_ONLY"); // "women ON;two ON": only these
        foreach (var c in Cases)
        foreach (var on in new[] { false, true })
        {
            if (!string.IsNullOrEmpty(only) && !only.Split(';').Contains($"{c.Id} {(on ? "ON" : "off")}")) continue;
            int lines = 0, voiced = 0, words = 0, passages = 0, yours = 0;
            for (var run = 1; run <= runs; run++)
            {
                var story = new Story
                {
                    Kind = c.Kind, PassageWords = 180, NameSpeakers = on, TrackState = false,
                    Bible = new StoryBible { PointOfView = c.View, Tense = "Present", Premise = "The last ferry of the night, and a crossing nobody agrees on." },
                    Characters = c.Cards.Select(name => new StoryCharacter { CharacterId = cards[name].Id }).ToList(),
                };
                var conversation = await chat.StartStoryAsync($"{c.Id} {run}", story, c.Opening);
                if (c.Kind == StoryKind.Interactive) await chat.ActAsync(conversation.Id, c.Action);
                else await chat.WriteNextAsync(conversation.Id, c.Action);
                if (chat.LastError is { } error) { output.WriteLine($"{c.Id} {run}: {error.Message}"); chat.ClearError(); continue; }
                var passage = (await store.GetMessagesAsync(conversation.Id)).Last(m => m.Role == ChatRole.Assistant);
                var cast = StoryPrompt.VoicesFor(story, await chat.StoryCastAsync(story), persona)!;
                var guess = cast.NewGuess();
                passages++;
                words += passage.Content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
                if (c.Kind == StoryKind.Interactive && StoryTurn.Of(passage).Choices is not { Count: > 0 }) share[on] = share[on] with { NoChoices = share[on].NoChoices + 1 };
                results?.WriteLine($"\n===== {c.Id} {(on ? "ON" : "off")} #{run}");
                foreach (var paragraph in SpeechText.Paragraphs(passage.Content))
                {
                    var parts = Quotations.Split(paragraph);
                    var who = guess.Assign(parts);
                    var q = 0;
                    results?.WriteLine(string.Concat(parts.Select(p => p.Quoted ? $"<{(who[q++] is { } s ? cast.People[s].Name : "???")}>{p.Text}" : p.Text)));
                    lines += who.Count;
                    voiced += who.Count(s => s is not null);
                    yours += who.Count(s => s is { } y && cast.People[y].You);
                }
                await store.DeleteAsync(conversation.Id);
            }
            output.WriteLine($"{c.Id} {(on ? "ON " : "off")}: {voiced} of {lines} lines voiced ({100.0 * voiced / Math.Max(1, lines):0}%), {words / Math.Max(1, passages)} words a passage, {passages} passages, {yours} lines given to the player");
            var all = share[on];
            share[on] = all with { Lines = all.Lines + lines, Voiced = all.Voiced + voiced, Words = all.Words + words, Passages = all.Passages + passages };
        }
        foreach (var on in new[] { false, true })
            output.WriteLine($"ALL {(on ? "ON " : "off")}: {share[on].Voiced} of {share[on].Lines} ({100.0 * share[on].Voiced / Math.Max(1, share[on].Lines):0}%), {share[on].Words / Math.Max(1, share[on].Passages)} words, {share[on].NoChoices} without choices");
        await engine.UnloadAsync();
Assert.True(share[true].Voiced >= 0.9 * share[true].Lines, "fewer than nine lines in ten got a speaker with the names asked for");
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }
}
