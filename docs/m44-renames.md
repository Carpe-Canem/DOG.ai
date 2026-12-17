# M44 step 1: the rename table

**Answered by the owner on 2026-12-17: every proposed row approved as proposed** (the forks too, the tooltip rule
included). Step 2 renames them. This is the yes that "names are never renamed without the owner's yes" asks for.

What stays whatever you choose: ids, addresses (`images/kept`, `video/kept`, `models/library`…) and saved settings'
names; Ctrl+K and Settings search still find the old words too; text sent to a model. Every renamed label makes the
guide and the tour stale (logged under "Guide changes waiting", rewritten only when you ask).

Where a row says "drags", those sentences, hints and errors are reworded in step 2 to use the new name.

How the list was made: `tools/guide-read.ps1` walked 47 screens and Ctrl+K at 1,400 and 700 px on the scratch app (one
look, Workbench dark), plus every literal label in the `.razor` files and the labels built in code (`ImagesPanels`,
`VideoPanels`, `ModelsPlaces`, `SettingsCatalog`, the lock screen, the tray menu). Every label on the 48 walked screens is listed in `docs/m44-labels.md`. Both walks: 47 screens and
Ctrl+K, nothing past the window's edge. **Not seen on screen** (listed from the source only, since the scratch app has no
chat or video model): Video › Make with a video model, the queue, the lettering editor, Write it for me's result, a model
at work, the lock screen and the tray menu.

## The forks (decide these first: the rest follows)

1. **Draw → Generate or Create?** The tab **Make** becomes **Create**, so a **Create** button on a **Create** tab reads
   twice. Proposed: tab **Create**, button **Generate** (it matches **Generate picture**, which exists already, and
   **Regenerate** on chat replies).
   Your answer: **approved**
2. **Keep has four meanings; only one becomes Save.** Keeping a picture or clip → **Save**. **Keep** under **Seed** (reuse
   this seed) → **Same seed**. **Keep it** / **Keep them** in a delete dialog (don't delete) → **Cancel**. **Keep my
   data locked** on the lock screen stays.
   Your answer: **approved**
3. **Save would sit beside Save as a file…** on the same row (Images, Video, the large views). Proposed: **Save as a
   file…** → **Export…**, and **Save without lettering…** → **Export without text…**. Without this, a stray click on
   the wrong "Save" is easy.
   Your answer: **approved**
4. **Redraw → Regenerate?** Follows fork 1. Proposed yes everywhere (the maker, a passage's picture, Upscale's way).
   Your answer: **approved**
5. **On this PC → Installed?** A Models group used in many paths ("**Models › On this PC › Chat models**"). Proposed
   yes: shorter and the usual word. It would sit beside the heading **Installed models** and the **Installed** chip on
   download rows, which then say the same thing in the same word (fine, or the heading becomes **Models**). Veto if you
   like the current one.
   Your answer: **approved**
6. **Settings titles that are sentences** ("Closing the window keeps DOG.ai running", "Show DOG.ai in the notification
   area") become short nouns ("Close to tray", "Tray icon").
   Your answer: **approved**
7. **Tooltips:** fragments of at most 8 words, none on a button whose label says it all; a disabled button's tooltip
   stays a short sentence saying why. This loosens your "natural, not shorthand" rule (2026-11-30) for hover titles only:
   help lines, ⓘ text, warnings and errors stay full sentences. See `docs/wording.md`.
   Your answer: **approved**

## A. Make, Draw, Create, Generate

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| A1 | **Make** (tab) | **Create** | Images, Video | **Generate** | "the Make tab" in hints and errors; Ctrl+K | **approved** |
| A2 | **Draw** | **Generate** | Images, Video, the picture maker | **Create** | every "**Draw** makes…" line, refusals, the queue's words | **approved** |
| A3 | **Draw this** | **Generate this** | the maker's prompt review | **Generate** | | **approved** |
| A4 | **Don’t draw** | **Cancel** | the maker's prompt review | | | **approved** |
| A5 | **Pictures per Draw** | **Pictures per run** | Images side panel | **How many** | its summary pill | **approved** |
| A6 | **Draw a test picture** | **Generate a test picture** | Models › Pictures › Test picture | **Test** | | **approved** |
| A7 | **Draw again and compare** | **Generate again and compare** | Test picture | **Compare** | | **approved** |
| A8 | **Draw with this** | **Set as default** | Models › Pictures, a checkpoint row (it sets Settings' checkpoint) | **Use by default** | | **approved** |
| A9 | **Draw with** (list label) | **Checkpoint** | Test picture | | | **approved** |
| A10 | **Show me the prompt before drawing** | **Review the prompt first** | Settings › Pictures | **Preview prompt** | | **approved** |
| A11 | **Redraw** | **Regenerate** | the maker, a passage's large picture | | | **approved** |
| A12 | **Redraw picture** | **Regenerate picture** | a passage, a chat reply | | | **approved** |
| A13 | **Edit and redraw** | **Edit and regenerate** | the maker | **Edit…** | | **approved** |
| A14 | **Redraw larger** | **Regenerate larger** | Upscale | **Upscale with detail** | its ⓘ | **approved** |
| A15 | **Redraw it at** (label) | **Size** | Upscale | | | **approved** |
| A16 | **Draw it larger, then refine it** | **Enlarge, then refine** | Images › Hires fix tick | | | **approved** |
| A17 | **Make one like this** | **Create another like this** | Kept pictures, Kept videos | **Remix** | its titles, notes | **approved** |
| A18 | **Make larger** | **Larger** | the maker | **Enlarge** | the try's line "Made larger ×1.5" (not **Upscale**: that is already the dialog's name) | **approved** |
| A19 | **Make a voice…** / **Make a voice** | **Create a voice…** / **Create a voice** | Settings › Voice, On this PC › Voice | | "Press **Make a voice…**" hints | **approved** |
| A20 | **Make a persona** | **Create a persona** | Characters › Personas | | | **approved** |
| A21 | **Make a copy** | **Duplicate** | style editor | | "**Make a copy** to adjust one" | **approved** |
| A22 | **Make the copy** | **Prepare** | On this PC › Video, LTX-2.3 checkpoint | **Prepare checkpoint** | the copy's notes and the Video page's warning | **approved** |
| A23 | **Make clips faster** | **Faster** | Video, the Faster group's tick | | | **approved** |
| A24 | **Make every correction** | **Fix all** | Check my tags | | | **approved** |
| A25 | **Generate picture** | (stays) | character and persona editors | | | stays |

## B. Keep, Kept, Save

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| B1 | **Keep** (a picture or clip) | **Save** | Images, Video, the queue | | "Saved to **Kept pictures**" becomes "Saved to **Saved pictures**" → reworded "Saved." | **approved** |
| B2 | **Kept** (the same button, done) | **Saved** | Images, Video | | | **approved** |
| B3 | **Kept pictures** (tab) | **Saved pictures** | Images | **Gallery** | Ctrl+K, many hints | **approved** |
| B4 | **Kept videos** (tab) | **Saved videos** | Video | **Gallery** | Ctrl+K, many hints | **approved** |
| B5 | **Kept picture** / **Kept video** (large view titles) | **Saved picture** / **Saved video** | the large views | | | **approved** |
| B6 | **Keep it** (Upscale's result) | **Save** | Upscale | | | **approved** |
| B8 | **Keep every finished clip** | **Save every finished clip** | Video queue | **Save each clip** | | **approved** |
| B9 | **Keep** (under **Seed**) | **Same seed** | Images, Video seed row | **Reuse** | every "press **Keep** under **Seed**" line | **approved** |
| B10 | **Keep it** / **Keep them** / **Keep** (in delete dialogs) | **Cancel** | every delete and remove dialog | | | **approved** |
| B17 | "Keep this picture on the new version" (a tooltip when editing a question with pictures) | (stays: a fifth sense, keeping an attachment) | a chat's edit box | | | stays |
| B11 | **Save as a file…** | **Export…** | Images, Kept pictures, Video, Kept videos, a passage's picture | **Download…** | "Only **Save as a file** takes one out" | **approved** |
| B12 | **Save without lettering…** | **Export without text…** | lettered pictures | | | **approved** |
| B15 | **Save a copy** (a story's export group: Markdown, web, EPUB) | **Export** | Story side panel | | | **approved** |
| B16 | **Save as card**, **Save as JSON**, **Save as markdown** | **Export card**, **Export JSON**, **Export markdown** | a character's page, a chat | (stay) | follows B11 | **approved** |
| B13 | **Saved prompts** | (stays) | Images | | | stays |
| B14 | **Keep my data locked** | (stays) | lock screen | | | stays |

## C. Use, put back, write

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| C1 | **Use these settings** | **Reuse settings** | Images | | its note | **approved** |
| C2 | **Use this seed** | **Reuse seed** | Video | | | **approved** |
| C3 | **Use the picture shown** | **Use current picture** | Write it for me | | | **approved** |
| C4 | **Write it for me…** / **Write it for me** | **Write for me…** / **Write for me** | Images, Video | **Help me write…** | its hints | **approved** |
| C5 | **Write a prompt from it…** | **Write a prompt from this…** | Kept pictures | | | **approved** |
| C6 | **Write mine** | **Write my reply** | chats | **Draft my reply** | | **approved** |
| C7 | **Check my tags** | **Check tags** | Images | | | **approved** |
| C8 | **Draft from the description** / **Draft from the portrait** | **From description** / **From portrait** | Looks box | | | **approved** |
| C9 | **Forget summary** | **Clear summary** | Memory panel | | | **approved** |
| C10 | **Pin to top** | **Pin** | General chat menu | | | **approved** |

## D. Video

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| D1 | **Continue the clip** | **Continue** | Video, Kept videos | **Extend** | notes | **approved** |
| D2 | **Join with the clip before** | **Join with previous** | Video | | `TourTests.BuiltInCode` | **approved** |
| D3 | **Cancel the clip** | **Cancel clip** | queue | | | **approved** |
| D4 | **Start from a picture…** | **Add a first frame…** | Video | **Start from picture…** | | **approved** |
| D5 | **Stop after this clip** | (stays) | queue | | | stays |
| D6 | **Animate…** | (stays) | every picture | | | stays |

## E. Lettering

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| E1 | **Letter…** | **Add text…** | Images, Kept pictures, a passage's picture | **Lettering…** | | **approved** |
| E2 | **Lettering** (the editor's title) | **Text and bubbles** | lettering editor | (stays) | | **approved** |

## F. Models

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| F1 | **On this PC** | **Installed** | Models' group, every path | (stays) | every "**Models › On this PC › …**" line (built from `ModelsPlaces`) | **approved** |
| F2 | **Get models** | (stays) | Models' group | **Download** | | stays |
| F3 | **Unload everything** | **Unload all** | Models side panel | | | **approved** |
| F4 | **Measure again** | **Re-measure** | Models side panel | **Refresh** | | **approved** |
| F5 | **Look again** | **Refresh** | the folder lists | | | **approved** |
| F6 | **How fit is judged** | **About fit** | Models side panel | | | **approved** |
| F7 | **Picture models that write words** | **Text-capable models** | Get models › Pictures | **Models that write text** | | **approved** |
| F8 | **Files DOG.ai can’t use** | **Unusable files** | On this PC › Pictures | | | **approved** |
| F9 | **Show models too large for this PC** | **Show models too large** | Browse | | | **approved** |

## G. Settings titles (Settings and Ctrl+K)

| # | Now | Proposed | Alternative | Your answer |
|---|---|---|---|---|
| G1 | **Show DOG.ai in the notification area** | **Tray icon** | | **approved** |
| G2 | **Closing the window keeps DOG.ai running** | **Close to tray** | | **approved** |
| G3 | **Talk into any program** | **Dictate anywhere** | | **approved** |
| G4 | **Quality to start at** | **Default quality** | | **approved** |
| G5 | **Start pictures at** | **Default size** | | **approved** |
| G6 | **Rating pictures aim for** | **Rating** | | **approved** |
| G7 | **Color spoken lines and actions** | **Color dialogue and actions** | | **approved** |
| G8 | **Language you speak** | **Your language** | **Speech language** | **approved** |
| G9 | **Voices with their own speed** | **Per-voice speeds** | | **approved** |
| G10 | **About this install** | **About** | | **approved** |
| G11 | **Lock with a password**, **Interface size**, **Default voice**, **Speaking speed**, **Speakers**, **Microphone**, **Read replies aloud**, **Hands-free listening**, **Speech recognition**, **Your voices**, **Checkpoint**, **Back up and restore**, the three **Thinking in …** | (stay) | | stays |

## H. Chats, characters, stories, the lock screen

| # | Now | Proposed | Where | Your answer |
|---|---|---|---|---|
| H1 | **Don't lock my data after all** | **Turn the lock off** | lock screen | **approved** |
| H2 | **Don't lock after all** | **Turn the lock off** | Settings › Privacy | **approved** |
| H3 | **Open with {name}'s first message** | **Start with {name}'s greeting** | new chat | **approved** |
| H4 | **Also find older messages that matter to the newest one** | **Recall older messages** | Memory panel (chats) | **approved** |
| H5 | **Also find earlier passages that matter to what happens next** | **Recall earlier passages** | Memory panel (stories) | **approved** |
| H6 | **How it was drawn** | **Prompt and settings** | the maker, a picture's details | **approved** |
| H7 | **Write it** | **Write** | Write it for me, a story's Rewrite dialog | **approved** |
| H8 | **Turn into a story**, **Do it** (an adventure's send button), **Use for new chats**, **Edit styles…**, **Branch map**, **Write next**, **Begin the story**, **Draft the card**, **Draft the story bible**, **Illustrate**, **Read aloud** | (stay) | | stays |

## Not proposed (they read well already)

The rail (**General**, **Characters**, **Story**, **Images**, **Video**, **Models**, **Search**, **Settings**),
**New chat**, **Send**, **Stop**, **Regenerate**, **Continue**, **Delete…**, **Remove**, **Cancel**, **Load**,
**Unload**, **Download**, **Go online**, **Upscale…**, **Enlarge only**, **Saved prompts**, **Try again**, **New idea**,
**Enable sound**, **Length**, **Model**, **LoRAs**, **Seed**, **Size**, **Sampling**, **Hires fix**, **Quality**,
**Shape**, **Faster**, every group name in the chat side panels, every Settings category.
