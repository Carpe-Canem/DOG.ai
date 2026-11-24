# How DOG.ai's screens are worded

The rules every line shown on screen follows: help lines, warnings, notes, errors, empty pages, button titles, placeholders
and the lock screen. Written for M32 (Natural wording) and approved by the owner before any line changed. Each rule has a
before and after from the app. A "before" is quoted exactly as the source has it today, `{…}` standing for a value filled
in at run time; an "after" keeps every fact of its "before". Names of buttons and places are written **bold** here, as
the guide writes them; how they look on screen is decided in M32 step 2.

**Not covered by these rules:** text sent to a model (the planner forms, story rules, the summary instruction, the video
helper's forms, rating and quality words), which was tuned by trials and does not change; names of buttons, tabs, places
and settings, which stay as they are unless the owner says otherwise; the made-up content of the guide's folder.

## The rules

### 1. Say what to do or what happens, not how DOG.ai works inside

Words like "in memory", "held", "the request", "the planner", "the engine is told" describe DOG.ai's insides. Say what
the reader can do, or what they will see. Keep a fact the reader needs (that nothing is saved until they keep it, that a
picture is locked with the rest) and say it in plain words.

| Before | After |
|---|---|
| In memory until you keep it; the original is not changed. (Images, Upscale) | Nothing is saved until you press **Keep it**. The original stays as it is. |
| Kept inside DOG.ai and locked with the rest. Only Save as a file takes one out. (Images, Kept pictures) | Kept pictures stay in DOG.ai, locked with the rest of your data. Only **Save as a file** takes one out. |

**Where memory is the point:** in the Models section, the status bar and the search model's panel, graphics memory and
"loaded" are what the reader needs to know. There they are facts, not insides.

### 2. Every sentence has a subject

A sentence that explains something says who does it: **you**, **DOG.ai**, or the thing named ("the picture", "this
model"). A fragment is fine for a label, a state or a count ("Not installed", "Saving…", "3 entries"), never for a line
that explains.

| Before | After |
|---|---|
| The same name replaces. (Images, Saved prompts) | Saving under a name you used before replaces that prompt. |
| Flipped through with the arrows in a chat. (character editor, Other greetings) | In a chat, the arrows switch between them. |
| One line for the list. (Assistants, Description) | The list shows this line under the name. |

### 3. The point first

Start with the result or with what to do; the reason or the workings come after, if they are needed at all.

| Before | After |
|---|---|
| The boxes and the side panel now hold the settings of try {…}, with a new seed: Draw gives another picture like it. Press Keep under Seed for the same picture (seed {…}). (Images, Use these settings) | Try {…}'s prompt and settings are back, with a new seed. **Draw** makes a picture like it. For the same picture, press **Keep** under **Seed** first (seed {…}). |

### 4. Contractions

Write "don't", "doesn't", "isn't", "aren't", "can't", "won't", "it's", "there's", "you'll", as people say them. A
warning keeps its contraction too ("Don't close DOG.ai while…"): a contraction is not weaker.

| Before | After |
|---|---|
| This PDF has no text in it. It is probably scanned pages (pictures of text), which DOG.ai cannot read. (Documents) | This PDF has no text in it. It's probably scanned pages (pictures of text), which DOG.ai can't read. |

### 5. Nothing the screen already says

A line that repeats its label, its heading or what the control plainly does is removed, not reworded.

| Before | After |
|---|---|
| Draw what is typed (Images, the title on **Draw**) | (removed) |

### 6. "It" only after the thing is named

A sentence starts with "It" only when the sentence just before named the thing, in the same line. Otherwise name it
("This file…", "This model…") or talk to the reader.

| Before | After |
|---|---|
| It is larger than 200 MB, which is more than DOG.ai reads. (Documents, adding a file) | This file is larger than 200 MB, the most DOG.ai reads. |
| It watches only for this key combination; no keys are kept or sent anywhere. (Settings › Windows) | DOG.ai watches only for **Ctrl+Alt+Space** and never keeps or sends your keys. |

### 7. A requirement starts "Requires …"

Never "It needs …" or "… needs X, which …" (the owner's rule, 2026-11-24).

| Before | After |
|---|---|
| {…} needs the voice engine, which is not installed. Install it in {…}. (Voice) | {…} requires the voice engine, which isn't installed. Install it in **Models › Engines**. |
| The picture engine needs an NVIDIA graphics card, and no NVIDIA driver was found. (Models › Engines) | The picture engine requires an NVIDIA graphics card, and no NVIDIA driver was found. |

### 8. Names exactly as the screen shows them, set apart

A button, tab, option, setting or place named inside a help line, warning, note or error is written exactly as its
label reads, and set apart: bold in the accent color (the owner's pick in M32 step 2), in a warning or an error bold in the line's own color. A place inside the Models section or Settings is
written as a path with ›, as the app's links already do ("**Models › Get models › Voice**").

| Before | After |
|---|---|
| Press Keep under Seed for its own seed ({…}). (Video, Make one like this) | Press **Keep** under **Seed** for its own seed ({…}). |

### 9. One idea per sentence

No semicolons in help text, notes, titles or errors. A colon only before what it introduces (a list, an example, a
name), never to glue a reason onto a sentence.

| Before | After |
|---|---|
| DOG.ai draws the picture again from its seed, with its own checkpoint and settings, enlarges it and refines the enlarged picture. It adds detail; small things can change. (Upscale, Redraw larger) | DOG.ai draws the picture again from its seed, checkpoint and settings, then enlarges and refines it. This adds detail, and small things can change. |

### 10. Active where someone acts

When someone does something, say who: "DOG.ai deletes…", "you can…". The passive is fine for a state where the doer
does not matter ("Not found", "Downloaded", "Locked").

| Before | After |
|---|---|
| Changes will be saved. (Images, the Model group) | DOG.ai saves your changes. |
| This restore is finished the next time DOG.ai is unlocked. (Settings › Backup) | DOG.ai finishes the restore the next time you unlock it. |

### 11. Talk to "you"

The reader is "you", never "the owner" or "the user". DOG.ai is "DOG.ai", never "I" or "we". (No line on screen breaks
this today; text sent to a model may say "the user", and stays as it is.)

### 12. Short

One line under a control, about 80 characters (90 at most for a `Hint` written in place: `HelpLinesTests`). An ⓘ holds
three or four short sentences, about 50 words; a longer one is cut to what the reader needs, every fact kept. A warning
never goes behind an ⓘ (M28's rule stands).

| Before | After |
|---|---|
| It loads when a search or a new document needs it. It runs beside the chat model and takes some graphics memory while it is in. It also leaves at once when a chat model or a picture needs the room, but never while documents are being indexed or searched. To use another, pick it in {…} (Documents, the search model's ⓘ) | The search model loads when a search or a new document needs it. It runs beside the chat model and takes some graphics memory. It makes room at once for a chat model or a picture, except while it's indexing or searching. To use another, pick it in **Models › On this PC › Chat models › Default models**. |

### 13. Errors and refusals

Say what happened, then what to do. Keep every fact: sizes, names, places, what was deleted. Start with the thing
("This file…", "The picture engine…"), not "It". No "Error:", no apology, no blame.

| Before | After |
|---|---|
| It does not look like a text file, and DOG.ai reads only PDF, Word (.docx), and text or code files. (Documents) | This doesn't look like a text file. DOG.ai reads PDF, Word (.docx), and text or code files. |

### 14. Plain words, no filler

"Use", not "utilize"; "about", not "approximately". No "please", "simply", "just", "note that", "in order to". "May",
"might" and "probably" only where DOG.ai really cannot know.

| Before | After |
|---|---|
| Encrypting your data. This can take up to a minute; please leave DOG.ai open. (the lock screen) | Encrypting your data. This can take up to a minute. Keep DOG.ai open until it's done. |

### 15. American spelling

Every text on screen is American (color, favorite, summarize, canceled, license, gray): the owner's rule of 2026-11-22.
That includes text only a screen reader says.

| Before | After |
|---|---|
| speech colours (Settings › Chats and stories, the name of an ⓘ: "More about speech colours") | speech colors |

### Kept as they are

Numbers as digits with a space before the unit ("2.5 GB", "121 frames"), "about" before an estimate, "×" in a size
("960 × 640"), "…" at the end of a button that opens a dialog and of a state that is still going ("Loading…"), curly
apostrophes and quotation marks, sentence case on buttons and headings, the consent line in **Make a voice** in the
speaker's own words ("This is my own voice…").

## Humanizer's patterns, and which were taken

Humanizer (`humanizer:humanizer`) lists 29 patterns of machine-written text, from Wikipedia's "Signs of AI writing". It
was used in its detect-only mode: a script sorted every line first by the patterns that can be told by their words
(passive and subjectless sentences, uncontracted forms, semicolons and colons, "It" at the start, filler, hedging,
chatbot phrases), then every line was read against the patterns and this sheet. Its voice fingerprint and its rewrite
mode were not used: DOG.ai has no writer's texts to learn from, and the rewrite adds personality and detail, which
interface text must not have.

| # | Pattern | Taken? | Why |
|---|---|---|---|
| 1 | Significance inflation ("a pivotal moment") | Checked; none found | Interface text states facts |
| 2 | Notability and media coverage | No | Not met in an app |
| 3 | Shallow "-ing" endings (", ensuring…") | Yes, rule 9 | Glued clauses read stiffly |
| 4 | Promotional words ("stunning", "seamless") | Yes, rule 14 | |
| 5 | Vague attributions ("experts say") | No | Not met in an app |
| 6 | "Challenges and future" sections | No | Not met in an app |
| 7 | AI vocabulary ("delve", "crucial", "enhance") | Yes, rule 14 | |
| 8 | "Serves as" for "is" | Yes, rule 14 | |
| 9 | "Not only… but", tailing negations (", no guessing") | Yes, rule 9 | |
| 10 | Rule of three | No | Lists of three are often the facts (the three looks, three shapes) |
| 11 | Synonym cycling | Yes, rule 8 | One thing keeps one name |
| 12 | False ranges ("from X to Y") | Checked; none found | |
| 13 | Passive voice and subjectless fragments | Yes, rules 2 and 10 | The pattern behind most stiff lines in DOG.ai |
| 14 | Em dash overuse | Yes, kept as today | DOG.ai uses none; keep it so |
| 15 | Boldface overuse | Changed | Bold marks names of controls only (rule 8, the owner's decision 3), nothing else |
| 16 | Inline-header lists | No | Not met on screen |
| 17 | Title case in headings | Yes, kept as today | DOG.ai already uses sentence case |
| 18 | Emojis | Yes, kept as today | None on screen |
| 19 | Curly quotation marks | No | Curly apostrophes and quotes are DOG.ai's own typography, chosen on purpose |
| 20 | Chatbot phrases ("Let me know", "please") | Yes, rule 14 | |
| 21 | Knowledge-cutoff disclaimers | No | Not met in an app |
| 22 | Sycophancy ("Great question!") | Yes, rule 14 | |
| 23 | Filler ("in order to", "the ability to") | Yes, rule 14 | |
| 24 | Hedging | Yes, rule 14 | "About" before a measured estimate is a fact, not a hedge |
| 25 | Upbeat conclusions | Checked; none found | |
| 26 | Hyphenated word pairs | No | Compound modifiers need their hyphens ("mixture-of-experts model") |
| 27 | Authority tropes ("at its core") | Checked; none found | |
| 28 | Signposting ("Let's dive in") | Yes, rule 14 | |
| 29 | A line that restates its heading | Yes, rule 5 | |

Humanizer's advice to "add soul" (opinions, first person, humor, mess) is not taken: interface text is read in a hurry
and must be plain.

## How a line is marked (M32 step 1)

Every line on screen is listed by the screen it shows on and marked:

- **keep**: it follows the rules.
- **reword**: it breaks a rule; the rules broken are listed. A line whose only change is mechanical (a contraction,
  "Requires", a spelling, a name set apart) is marked **reword (light)**, so it can be changed without a table of its own.
- **remove**: it says nothing the screen does not already say (rule 5), or nothing the reader needs.

New wording is written in steps 3 and 4, area by area, each area's before and after approved by the owner.
