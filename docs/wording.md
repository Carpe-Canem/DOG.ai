# How DOG.ai's screens are worded

The rules for every word on screen: labels, buttons, tabs, group names, hover titles, help lines, ⓘ text, warnings,
errors, empty pages and the lock screen. First written for M32; rewritten for M44 (Natural wording) after the owner
asked for a looser voice and much shorter tooltips (2026-12-17). Examples quote today's screens; `{…}` is a value
filled in at run time. Names of buttons and places are **bold** here, as the guide writes them.

**Not covered:** text sent to a model (planner forms, story rules, the summary instruction, the video helper's forms,
rating and quality words), which was tuned by trials and changes only with a new one; ids, addresses and saved settings'
names, which never change with a label; the made-up content of the guide's folder. **A label is renamed only with the
owner's yes** (M44 step 1's table is that yes for the names it lists).

## The voice

Talk like a friendly, competent tool: short, plain, casual where it helps. Say what something does or what to do, in
the words a person would use out loud. Prefer common app words people already know ("save", "export", "refresh")
over words DOG.ai made up. Read every new line aloud before committing it: if it sounds like a
code comment, a telegram or a legal notice, rewrite it.

## How long each kind of text is

| Kind | Form | Length |
|---|---|---|
| Button, tab, menu item, option | A verb or a noun, sentence case, no full stop | 1–3 words (4 only when 3 can't say it) |
| Group name, Settings title | A noun phrase, no full stop | 1–3 words |
| Hover title on an icon-only button | Its name | 1–3 words |
| Hover title on a labeled control | Usually none. Only when it adds a fact the label lacks, a fragment | at most 8 words |
| Hover title on a disabled control | Why it's off, a short sentence (it's a refusal, so it keeps its facts) | about 12 words |
| Help line under a control (`Hint`) | One sentence, or a fragment | about 60 characters (90 at most, `HelpLinesTests`) |
| ⓘ text | One to three short sentences | about 25 words |
| Warning (`Warn`) | Sentences, always visible, never behind an ⓘ | as short as the facts allow |
| Error or refusal | What happened, then what to do | as short as the facts allow |
| Empty page | One line, or the icon alone | one line |

**Fragments are for labels and hover titles; sentences are for lines that explain.** This keeps the owner's earlier rule
("natural, not shorthand", 2026-11-30): a help line, an ⓘ, a warning or an error is a sentence with a subject. A label or
a hover title is not a sentence at all, so it has no full stop.

## Tooltips (hover titles)

1. **Don't repeat the label.** A button that says **Upscale…** needs no title that says "Upscale this picture". Remove it.
2. **Icon-only buttons get their name**, nothing more: "Stop", "Microphone", "Pin", "Close".
3. **A fragment, not a sentence.** No "This button…", no "Click to…", no full stop.
4. **One fact.** If it needs two, the second belongs in an ⓘ or nowhere.
5. **Keyboard keys go last** in brackets: "Search (Ctrl+K)".

| Before (today) | After |
|---|---|
| Roll a 20-sided dice to decide how this action turns out | Roll a die for this action |
| The model writes your next message here, for you to change before sending | Draft my next message |
| Draw the same prompt with a new seed, for another take side by side | Same prompt, new seed |
| Put speech bubbles, captions and sound effects over this picture | Add bubbles and captions |
| Write this passage again. The earlier version is kept. | Rewrite (keeps the old version) |
| How much of the model's context window this chat is using | Context used |
| Find a LoRA by its name, its group or its trigger words. Escape empties the box. | Search by name, group or trigger word |
| The chat model looks at this picture and writes a prompt for one like it (Write it for me on the Make tab) | Write a prompt from this picture |
| Hands-free: talk, then pause, and your message is sent. Click again to stop. | Hands-free (talk, pause, it sends) |

## Labels

1. **Verbs on buttons, nouns on tabs and groups.** A button says what happens: **Load**, **Download**, **Delete…**.
2. **One word for one thing, everywhere** (see the glossary). If a picture is "saved", it's saved on every screen, in
   every hint and error, and in Ctrl+K.
3. **No "my", "the", "this" unless the label needs it**, and say what the button does, not how ("Set as default" says
   more than "Use this" for a button that changes the default).
4. **"…" at the end** of a button that opens a dialog or asks first (**Delete…**, **Upscale…**).
5. **Sentence case**, no title case, no full stop, no colon.
6. **Two buttons side by side must not read alike.** If two would start with the same verb and do different things,
   one of them gets another verb.

## Help lines, ⓘ text, warnings and errors

These keep M32's rules, loosened:

1. **The point first.** Result or what to do, then the reason if it's needed.
2. **A subject in every sentence** ("you", "DOG.ai", or the thing named). "It" only right after the thing was named.
3. **Contractions** ("don't", "it's", "you'll"), with the curly apostrophe (’).
4. **One idea per sentence.** No semicolons; a colon only before what it introduces.
5. **Active voice** when someone acts: "DOG.ai deletes…", "you can…".
6. **Talk to "you".** Never "the owner" or "the user"; DOG.ai is "DOG.ai", never "I" or "we".
7. **"Requires …"** for a requirement, never "It needs …" (the owner's rule, 2026-11-24).
8. **Nothing about DOG.ai's insides** ("in memory", "held", "the request", "the planner"). In Models and the status bar,
   graphics memory and "loaded" are facts the reader needs, so they stay.
9. **Names set apart, exactly as the screen shows them**: `**Name**` in a string DOG.ai keeps, `<UiName>` in `.razor`
   text; a path with › ("**Models › Engines**"). Titles, aria-labels, placeholders, the log, `MessageBox` and the lock
   screen can't show the look: plain text there.
10. **Errors:** what happened, then what to do. Keep every fact (sizes, names, places, what was deleted). No "Error:", no
    apology, no blame.
11. **Plain words, no filler:** "use", not "utilize"; no "please", "simply", "just", "note that", "in order to".
    "About" before a measured estimate is a fact, not a hedge.
12. **Cut what the screen already says.** A line that repeats its label or heading goes.

| Before (today) | After |
|---|---|
| Older messages that no longer fit but match your newest one are sent with it. This uses the document search model. | Brings back older messages that match your newest one. Uses the document search model. |
| The next Draw or New idea uses this model until DOG.ai closes or is locked. Tries already made keep their own. | Used for new tries until DOG.ai closes or locks. |
| An entry's own text can bring in other entries whose keywords it mentions | An entry can bring in entries it mentions |
| When lore runs out of room, lower priority entries are left out first | Low priority goes first when room runs out |

## Kept as they are

American spelling (color, favorite, canceled, license, gray). Numbers as digits with a space before the unit ("2.5 GB",
"121 frames"); "×" in a size ("960 × 640"); "…" on a state still going ("Loading…"); curly apostrophes and quotation
marks; sentence case; no em dashes; no emoji; the consent line in **Make a voice** in the speaker's own words.

## Glossary: one word per thing

Approved by the owner on 2026-12-17 (M44 step 1, `docs/m44-renames.md`: every row as proposed). Step 2 puts these on
screen; until then the old words are still there.

| Thing | Word on screen | Not |
|---|---|---|
| The Images and Video tab where things are made | **Create** | Make |
| Starting a picture or a clip | **Generate** (**Generate this**, **Generate a test picture**) | Draw, Create |
| Doing it again with a new seed or changes | **Regenerate** (**Regenerate picture**, **Edit and regenerate**, **Regenerate larger**) | Redraw |
| Putting a picture or clip in DOG.ai's own collection | **Save**, done: **Saved**; the tabs **Saved pictures**, **Saved videos** | Keep, Kept |
| Using a picture's own seed again | **Same seed** | Keep |
| Backing out of a delete dialog | **Cancel** | Keep it, Keep them |
| Writing a file outside DOG.ai | **Export…**, **Export without text…**, **Export card**, **Export JSON**, **Export markdown**, a story's **Export** | Save as a file, Save a copy, Save as |
| Taking a picture's or clip's settings back | **Reuse settings**, **Reuse seed**, **Create another like this** | Use these settings, Make one like this |
| A same-seed hires pass in the picture maker | **Larger** | Make larger, Upscale (that is the dialog) |
| Text and bubbles over a picture | **Add text…**; the editor **Text and bubbles** | Letter…, Lettering |
| What is on this PC, in Models | **Installed** | On this PC |
| The model writes something for you | **Write for me…**, **Write my reply**, **Write** | Write it for me, Write mine, Write it |
| A new thing made from nothing | **Create a voice…**, **Create a persona**; a copy is **Duplicate** | Make |

The full list of 78 renames, with where each shows, is `docs/m44-renames.md`.

## Humanizer's patterns

`humanizer:humanizer` lists the patterns of machine-written text (Wikipedia's "Signs of AI writing"). Interface text is
read in a hurry, so only the patterns that make a label or a line stiff are taken; its advice to "add soul" (opinions,
humor, mess) is not.

| Pattern | Rule here |
|---|---|
| Passive voice, subjectless sentences | Help lines 2 and 5 (labels are fragments by design) |
| Not X but Y, tailing negations (", no guessing") | Help line 4 |
| Shallow "-ing" riders (", ensuring…") | Help line 4 |
| AI and sales words ("enhance", "seamless", "robust") | Help line 11 |
| "Serves as", "features" for "is", "has" | Help line 11 |
| Synonym cycling | Label 2 and the glossary |
| A line that restates its heading | Help line 12, tooltip 1 |
| Staged run-ups, chatbot phrases ("Let's…", "please") | Help line 11 |
| Stacked hedges | Help line 11 |
| Bold as decoration | Bold marks names of controls only (help line 9) |
| Em dashes, title case, emoji | Kept out (Kept as they are) |
| Curly quotation marks | Not taken: DOG.ai's own typography |
| Rule of three | Not taken: lists of three are often the facts |

## How a line is marked (M32 and M44)

Every line is marked **keep**, **reword** (with the rules broken; **reword (light)** for a mechanical change), or
**remove** (it says nothing the screen doesn't). New wording is written area by area, each area's before and after
approved by the owner first.
