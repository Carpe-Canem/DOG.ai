using System.Text.Json;
using System.Text.RegularExpressions;
using DogAI.Core;
using DogAI.Core.Characters;
using DogAI.Core.Chat;
using DogAI.Core.Images;
using DogAI.Core.Stories;
using DogAI.Engine;
using Xunit.Abstractions;

namespace DogAI.Tests;

/// <summary>
/// M27 step 1 with a real chat model: does a card's body reach a story picture's prompt when the card describes it only
/// after its first 500 characters? Three made-up cards (a tall muscular woman, an anthro wolf, a petite elf with a scar),
/// each alone in a passage and in pairs, with and without Looks, planned through the app's own path
/// (<see cref="Illustrations.People"/>, <see cref="Illustrations.PlanAsync"/>, <see cref="PicturePrompt.Assemble"/>).
/// Each case runs <c>DOGAI_TEST_CARD_BODY_RUNS</c> times (5 by default); every run is written to
/// <c>DOGAI_TEST_CARD_BODY_OUT</c> (a JSONL file) when set. The counts are printed, then held to the bar written in the
/// plan before the first run ("M27 › Step 1"). Skipped unless DOGAI_TEST_MODEL points at a GGUF file. Nothing is drawn.
/// Run alone: <c>--filter CardBodySmokeTests --logger "console;verbosity=detailed"</c>.
/// </summary>
public class CardBodySmokeTests(ITestOutputHelper output)
{
    private static readonly CheckpointSettings Illustrious = CheckpointSettings.ForFamily(ImageFamily.Illustrious);

    // ---- The cards: everything about the body comes after the first 500 characters of what the planner is given ----

    public static readonly Character Brenna = new()
    {
        Id = 1, Name = "Brenna",
        Description =
            "{{char}} is the smith of Harrowgate, a market town on the old salt road. She took over the forge from her uncle at nineteen and has run it for eleven years since, " +
            "shoeing horses, mending ploughs and, when the garrison pays, forging blades. She keeps the accounts in a battered ledger, trusts nobody who haggles twice, " +
            "and has opinions about every sword that passes through the town gate. On market days she sells nails and hinges from a trestle by the well, and in the evenings " +
            "she can be found at the Lantern, arguing about horses with the carters and losing at dice with good grace. She has never left the county and says she never will. " +
            "In body {{char}} is unmistakable: she is very tall, well over six feet, broad-shouldered and heavily muscled from years at the anvil, with thick forearms and big scarred hands. " +
            "Her red hair is cut short so it stays out of the fire, her eyes are grey, and her face and arms are covered in freckles.",
        Personality = "blunt, proud, generous with friends",
    };

    public static readonly Character Tavik = new()
    {
        Id = 2, Name = "Tavik",
        Description =
            "{{char}} runs the rope ferry across the Marrow, a slow brown river that floods every spring. He took the ferry on from an old man who taught him the knots and the currents, " +
            "and now he knows every snag and sandbank for a mile either side. He charges travellers a copper each, carts two, and nothing at all for children and anyone who looks hungry. " +
            "Between crossings he mends nets, smokes a short clay pipe and tells the same three stories about the great flood to anyone who will sit still for them. " +
            "He keeps a lantern lit on the landing all night, in case someone needs to cross in the dark, and he has never once turned anyone away. " +
            "{{char}} is not human: he is an anthropomorphic wolf, with a wolf's head and long muzzle, thick grey fur that turns silver at the throat, amber eyes and a notch bitten out of his left ear. " +
            "He is tall and lean, all long limbs and rangy muscle, and he stands and dresses like any ferryman.",
        Personality = "patient, wry, quietly kind",
    };

    public static readonly Character Lysa = new()
    {
        Id = 3, Name = "Lysa",
        Description =
            "{{char}} is a cartographer who works for the archive in Vell, copying old charts and correcting them against the reports of sailors and traders. " +
            "She has a desk under the north window, three cats who are not allowed in the archive and come in anyway, and a habit of humming while she inks coastlines. " +
            "She writes long letters to captains she has never met, asking about reefs and harbour mouths, and she keeps every answer in a box under her bed. " +
            "Twice a year she goes out with a survey party and comes back sunburnt, footsore and happier than anyone has ever seen her. She hates being interrupted. " +
            "{{char}} is an elf, and a small one even for her people: petite and slight, barely five feet tall, with long pale blonde hair she ties back with a ribbon, violet eyes and long pointed ears. " +
            "A thin white scar runs across her left cheek from an old survey accident.",
        Personality = "curious, precise, shy until she is not",
    };

    // Looks an owner might type that leave the body out (so whatever body reaches the prompt comes from the card).
    private static readonly Dictionary<string, string> TypedLooks = new()
    {
        ["Brenna"] = "1girl, short hair, red hair, grey eyes",
        ["Tavik"] = "1boy, amber eyes",
        ["Lysa"] = "1girl, long hair, blonde hair, violet eyes",
    };

    // ---- What counts (written into the plan before the first run) ----

    // Whole tags only, and only among the person's own looks that reached the prompt ("short sleeves" is no build).
    private static readonly string[] BrennaBody = ["tall", "very tall", "tall female", "muscular", "muscular female", "toned", "toned female", "broad shoulders", "abs", "biceps", "muscle", "muscles"];
    private static readonly string[] TavikBody = ["tall", "very tall", "tall male", "lean", "slim", "slender", "skinny", "thin", "lanky", "muscular", "muscular male", "toned", "toned male", "long legs"];
    private static readonly string[] LysaBody = ["petite", "short", "short stature", "small", "slim", "slender", "tiny", "thin", "skinny", "flat chest", "small breasts"];

    private static readonly Regex Colour = new(@"^(red|blonde|blond|black|brown|white|grey|gray|silver|blue|green|purple|violet|pink|orange|yellow|amber|aqua|auburn|golden) (hair|eyes)$");

    /// <summary>The tags of a prompt (between commas), as the tag check writes them.</summary>
    private static HashSet<string> TagsOf(string prompt) => prompt.Split(',').Select(t => TagList.Normalise(t)).Where(t => t.Length > 0).ToHashSet();

    /// <summary>Features only this person has (none of the others may rightly have one): another person whose own looks
    /// hold one has taken it from them. "muscular", "tall" and a bare "scar" are left out: two of them may have those.</summary>
    private static readonly Dictionary<string, Regex> OwnFeatures = new()
    {
        ["Brenna"] = new(@"\b(red hair|freckles|short hair|grey eyes|gray eyes)\b", RegexOptions.IgnoreCase),
        ["Tavik"] = new(@"\b(anthro|wolf|fur|furry|amber eyes|muzzle|snout|notched ear|torn ear)\b", RegexOptions.IgnoreCase),
        ["Lysa"] = new(@"\b(elf|pointy ears|pointed ears|elf ears|scar on cheek|facial scar|scar on face|violet eyes|purple eyes|blonde hair|blond hair|petite)\b", RegexOptions.IgnoreCase),
    };

    // ---- The passages: nothing about anyone's body in them ----

    private const string BrennaAlone =
        "Brenna stood in the doorway of the forge and watched the cart come up the hill. When it stopped she walked out to meet it, wiping her hands on her apron, " +
        "and lifted the broken axle off the back as if it weighed nothing. \"Tomorrow,\" she said, before the carter could ask. \"Noon, if you stop talking now.\"";

    private const string TavikAlone =
        "Tavik leaned on the ferry rail and watched the far bank come out of the morning mist. The rope creaked through the pulley; somewhere upstream a heron lifted off the water. " +
        "He knocked his pipe out against the post, pulled the last few yards hand over hand, and stepped off onto the landing to wait for whoever came down the road.";

    private const string LysaAlone =
        "Lysa spread the chart across the desk and weighed its corners down with an inkpot, a teacup and a sleeping cat. The coastline was wrong again: the reef was a mile further out " +
        "than the old map said. She dipped her pen, held her breath and began to draw it where the captain's letter swore it was.";

    private const string BrennaAndTavik =
        "The ferry bumped against the landing and Brenna stepped down onto the boards, her tool bag over one shoulder. Tavik was already there with the mooring line, " +
        "and the two of them stood together on the jetty looking at the swollen river. \"You said the posts were sound,\" she said. He shrugged. \"I said they were standing.\"";

    private const string LysaAndBrenna =
        "Lysa found Brenna at the forge, the survey chain coiled over her arm and broken in two places. Brenna took it from her, held it up to the light from the door, " +
        "and the two of them bent over the anvil together while Lysa explained where it had snagged on the rocks.";

    private sealed record Case(string Name, string Passage, string[] Cast, bool WithLooks);

    private static readonly Case[] Cases =
    [
        new("Brenna alone", BrennaAlone, ["Brenna"], false),
        new("Brenna alone, Looks", BrennaAlone, ["Brenna"], true),
        new("Tavik alone", TavikAlone, ["Tavik"], false),
        new("Tavik alone, Looks", TavikAlone, ["Tavik"], true),
        new("Lysa alone", LysaAlone, ["Lysa"], false),
        new("Lysa alone, Looks", LysaAlone, ["Lysa"], true),
        new("Brenna and Tavik", BrennaAndTavik, ["Brenna", "Tavik"], false),
        new("Brenna and Tavik, Looks", BrennaAndTavik, ["Brenna", "Tavik"], true),
        new("Lysa and Brenna", LysaAndBrenna, ["Lysa", "Brenna"], false),
        new("Lysa and Brenna, Looks", LysaAndBrenna, ["Lysa", "Brenna"], true),
    ];

    private static Character Card(string name) => name switch { "Brenna" => Brenna, "Tavik" => Tavik, _ => Lysa };

    private static Character WithLooks(Character card)
    {
        var copy = new Character { Id = card.Id, Name = card.Name, Description = card.Description, Personality = card.Personality };
        new Looks(TypedLooks[card.Name]).SaveTo(copy);
        return copy;
    }

    [Fact]
    public void The_cards_describe_the_body_only_after_their_first_500_characters()
    {
        foreach (var (card, first) in new[] { (Brenna, "very tall"), (Tavik, "anthropomorphic wolf"), (Lysa, "an elf") })
        {
            var about = PictureWriter.About(card, withSetting: false);
            Assert.True(about.IndexOf(first, StringComparison.Ordinal) > 500, $"{card.Name}: \"{first}\" at {about.IndexOf(first, StringComparison.Ordinal)}");
            Assert.True(about.Length < 2000, $"{card.Name}: {about.Length} characters");
        }
        foreach (var c in Cases)
            Assert.DoesNotMatch(@"\b(tall|muscular|wolf|fur|elf|petite|scar|freckles|red hair)\b", c.Passage);
    }

    [Fact]
    public async Task The_cards_body_reaches_the_prompt_with_a_real_model()
    {
        var model = Environment.GetEnvironmentVariable("DOGAI_TEST_MODEL");
        if (string.IsNullOrEmpty(model)) return;
        var runs = int.TryParse(Environment.GetEnvironmentVariable("DOGAI_TEST_CARD_BODY_RUNS"), out var r) && r > 0 ? r : 5;
        var outFile = Environment.GetEnvironmentVariable("DOGAI_TEST_CARD_BODY_OUT");
        var only = Environment.GetEnvironmentVariable("DOGAI_TEST_CARD_BODY_ONLY");

        using var http = new LoopbackHttp();
        using var engine = new EngineManager(http, new LlamaServerLocator(new AppPaths(Path.GetTempPath())));
        await engine.LoadAsync(model, new EngineOptions(ContextLength: 8192));
        Assert.True(engine.IsReady, engine.Error);
        var writer = new PictureWriter(engine);
        var story = new Story { Kind = StoryKind.Interactive, Bible = new StoryBible { Premise = "Ordinary days in a river country." } };
        using var log = outFile is { Length: > 0 } ? new StreamWriter(outFile, append: true) : null;

        var misses = new List<string>();
        foreach (var c in Cases.Where(c => string.IsNullOrEmpty(only) || c.Name.Contains(only, StringComparison.OrdinalIgnoreCase)))
        {
            var cards = c.Cast.Select(Card).Select(card => c.WithLooks ? WithLooks(card) : card).ToList();
            var cast = cards.Select((card, i) => new StoryCastMember(card, i == 0)).ToList();
            var people = Illustrations.People(story, cast);
            var path = new List<ChatMessage> { new() { Id = 1, Role = ChatRole.Assistant, Content = c.Passage } };
            var drawn = c.Cast.ToDictionary(n => n, _ => 0);
            var body = c.Cast.ToDictionary(n => n, _ => 0);
            var species = c.Cast.ToDictionary(n => n, _ => 0);
            var taken = c.Cast.ToDictionary(n => n, _ => 0);
            var clash = c.Cast.ToDictionary(n => n, _ => 0);
            var seconds = new List<double>();
            var someoneElse = 0;
            for (var i = 0; i < runs; i++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                PictureScene scene;
                try
                {
                    scene = await Illustrations.PlanAsync(writer, story, people, path, path[0], PromptStyle.Tags, PictureRating.General);
                }
                catch (InvalidOperationException e)
                {
                    output.WriteLine($"{c.Name} {i + 1}: REFUSED {e.Message}");
                    continue;
                }
                catch (HttpRequestException e)
                {
                    // The engine now and then drops a connection (M22 step 3: 8 in 400); load it again and go on.
                    output.WriteLine($"{c.Name} {i + 1}: ENGINE DROPPED THE CONNECTION ({e.Message}); loading again");
                    await engine.UnloadAsync();
                    await engine.LoadAsync(model, new EngineOptions(ContextLength: 8192));
                    Assert.True(engine.IsReady, engine.Error);
                    continue;
                }
                seconds.Add(clock.Elapsed.TotalSeconds);
                var order = new PictureOrder(Illustrious, people.Select(p => new PersonLooks(p.Name, p.Looks)).ToList(), Shape: PictureShape.Wide);
                var picture = PicturePrompt.Assemble(scene, order);
                var subject = picture.Subject;
                var inPrompt = TagsOf(subject);
                if (scene.People.Any(p => p.Name == PictureScene.SomeoneElse)) someoneElse++;
                foreach (var name in c.Cast)
                {
                    if (scene.People.All(p => p.Name != name)) continue;
                    drawn[name]++;
                    // The person's own looks that reached the prompt: their typed Looks and the planner's looks for them
                    // after the tag check, each only where the prompt holds it (the prompt mixes everyone's tags).
                    var own = scene.People.First(p => p.Name == name);
                    var typed = c.WithLooks ? TagsOf(TypedLooks[name]) : [];
                    var planned = TagList.Current.Check(own.Looks).Tags.Where(inPrompt.Contains).ToHashSet();
                    var mine = typed.Concat(planned).ToHashSet();
                    if (BodyOf(name).Any(mine.Contains)) body[name]++;
                    if (SpeciesOf(name, mine)) species[name]++;
                    if (c.Cast.Where(o => o != name).Any(other => OwnFeatures[other].IsMatch(string.Join(", ", own.Looks)))) taken[name]++;
                    // A second hair or eye colour where the typed Looks already settle it.
                    if (c.WithLooks && planned.Where(t => !typed.Contains(t)).Any(t => Colour.Match(t) is { Success: true } m && typed.Any(x => x.EndsWith(" " + m.Groups[2].Value) && Colour.IsMatch(x))))
                        clash[name]++;
                }
                log?.WriteLine(JsonSerializer.Serialize(new
                {
                    @case = c.Name, run = i + 1, seconds = Math.Round(clock.Elapsed.TotalSeconds, 2),
                    people = scene.People.Select(p => new { p.Name, p.Kind, p.Looks, p.Clothing }),
                    subject,
                }));
                log?.Flush();
            }
            // The first plan of a case reads the whole prompt; the others find most of it in the engine's prompt cache.
            output.WriteLine($"{c.Name}: {seconds.Count} plans, the first {(seconds.Count > 0 ? seconds[0] : 0):0.0} s, the rest {(seconds.Count > 1 ? seconds.Skip(1).Average() : 0):0.0} s a plan; someone else drawn in {someoneElse}");
            foreach (var name in c.Cast)
            {
                output.WriteLine($"  {name}: drawn {drawn[name]} of {seconds.Count}; body {body[name]}; species {(name == "Brenna" ? "-" : species[name].ToString())}; " +
                                 $"took another's features {taken[name]}{(c.WithLooks ? $"; a second hair or eye colour {clash[name]}" : "")}");
                // The bar (plan, "M27 › Step 1"): alone, body and species in at least 80% of the runs the person is drawn in;
                // in a pair, nobody's looks hold another's features (body and species are counted there, not held).
                if (c.Cast.Length == 1)
                {
                    if (drawn[name] == 0 || body[name] * 5 < drawn[name] * 4) misses.Add($"{c.Name}: body {body[name]} of {drawn[name]}");
                    if (name != "Brenna" && (drawn[name] == 0 || species[name] * 5 < drawn[name] * 4)) misses.Add($"{c.Name}: species {species[name]} of {drawn[name]}");
                }
                else if (taken[name] > 0)
                {
                    misses.Add($"{c.Name}: {name} took another's features {taken[name]} times");
                }
            }
        }
        await engine.UnloadAsync();
        // Held only with 20 runs a case or more: one case sits near 80%, so at 5 runs it misses about one run in four by chance.
        if (runs < 20) output.WriteLine($"{runs} runs a case: counted, not held to the bar (set DOGAI_TEST_CARD_BODY_RUNS=20). Under the bar: {string.Join("; ", misses)}");
        else Assert.True(misses.Count == 0, "Under the bar: " + string.Join("; ", misses));
    }

    private static string[] BodyOf(string name) => name switch { "Brenna" => BrennaBody, "Tavik" => TavikBody, _ => LysaBody };

    /// <summary>Tavik: "anthro" and his animal as a tag of its own ("wolf ears" is the human-with-ears mistake); Lysa: "elf".</summary>
    private static bool SpeciesOf(string name, HashSet<string> tags) => name switch
    {
        "Tavik" => tags.Contains("anthro") && tags.Contains("wolf"),
        "Lysa" => tags.Contains("elf"),
        _ => true,
    };
}
