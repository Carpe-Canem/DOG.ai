# M44 step 1: the rename table

For the owner's yes or veto, row by row. **Nothing is renamed until you answer**; step 2 renames only the rows you
approve. In each row's **Your answer**, change ☐ to ☒ by the choice (**approve** = as proposed, **keep** = today's name stays, **modify** = write the name you want after the colon), save the file, and tell me it's done. A row left unmarked keeps today's name.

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
   Your answer: ☐ approve ☐ keep ☐ modify: 
2. **Keep has four meanings; only one becomes Save.** Keeping a picture or clip → **Save**. **Keep** under **Seed** (reuse
   this seed) → **Same seed**. **Keep it** / **Keep them** in a delete dialog (don't delete) → **Cancel**. **Keep my
   data locked** on the lock screen stays.
   Your answer: ☐ approve ☐ keep ☐ modify: 
3. **Save would sit beside Save as a file…** on the same row (Images, Video, the large views). Proposed: **Save as a
   file…** → **Export…**, and **Save without lettering…** → **Export without text…**. Without this, a stray click on
   the wrong "Save" is easy.
   Your answer: ☐ approve ☐ keep ☐ modify: 
4. **Redraw → Regenerate?** Follows fork 1. Proposed yes everywhere (the maker, a passage's picture, Upscale's way).
   Your answer: ☐ approve ☐ keep ☐ modify: 
5. **On this PC → Installed?** A Models group used in many paths ("**Models › On this PC › Chat models**"). Proposed
   yes: shorter and the usual word. It would sit beside the heading **Installed models** and the **Installed** chip on
   download rows, which then say the same thing in the same word (fine, or the heading becomes **Models**). Veto if you
   like the current one.
   Your answer: ☐ approve ☐ keep ☐ modify: 
6. **Settings titles that are sentences** ("Closing the window keeps DOG.ai running", "Show DOG.ai in the notification
   area") become short nouns ("Close to tray", "Tray icon").
   Your answer: ☐ approve ☐ keep ☐ modify: 
7. **Tooltips:** fragments of at most 8 words, none on a button whose label says it all; a disabled button's tooltip
   stays a short sentence saying why. This loosens your "natural, not shorthand" rule (2026-11-30) for hover titles only:
   help lines, ⓘ text, warnings and errors stay full sentences. See `docs/wording.md`.
   Your answer: ☐ approve ☐ keep ☐ modify: 

## A. Make, Draw, Create, Generate

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| A1 | **Make** (tab) | **Create** | Images, Video | **Generate** | "the Make tab" in hints and errors; Ctrl+K | ☐ approve ☐ keep ☐ modify:  |
| A2 | **Draw** | **Generate** | Images, Video, the picture maker | **Create** | every "**Draw** makes…" line, refusals, the queue's words | ☐ approve ☐ keep ☐ modify:  |
| A3 | **Draw this** | **Generate this** | the maker's prompt review | **Generate** | | ☐ approve ☐ keep ☐ modify:  |
| A4 | **Don’t draw** | **Cancel** | the maker's prompt review | | | ☐ approve ☐ keep ☐ modify:  |
| A5 | **Pictures per Draw** | **Pictures per run** | Images side panel | **How many** | its summary pill | ☐ approve ☐ keep ☐ modify:  |
| A6 | **Draw a test picture** | **Generate a test picture** | Models › Pictures › Test picture | **Test** | | ☐ approve ☐ keep ☐ modify:  |
| A7 | **Draw again and compare** | **Generate again and compare** | Test picture | **Compare** | | ☐ approve ☐ keep ☐ modify:  |
| A8 | **Draw with this** | **Set as default** | Models › Pictures, a checkpoint row (it sets Settings' checkpoint) | **Use by default** | | ☐ approve ☐ keep ☐ modify:  |
| A9 | **Draw with** (list label) | **Checkpoint** | Test picture | | | ☐ approve ☐ keep ☐ modify:  |
| A10 | **Show me the prompt before drawing** | **Review the prompt first** | Settings › Pictures | **Preview prompt** | | ☐ approve ☐ keep ☐ modify:  |
| A11 | **Redraw** | **Regenerate** | the maker, a passage's large picture | | | ☐ approve ☐ keep ☐ modify:  |
| A12 | **Redraw picture** | **Regenerate picture** | a passage, a chat reply | | | ☐ approve ☐ keep ☐ modify:  |
| A13 | **Edit and redraw** | **Edit and regenerate** | the maker | **Edit…** | | ☐ approve ☐ keep ☐ modify:  |
| A14 | **Redraw larger** | **Regenerate larger** | Upscale | **Upscale with detail** | its ⓘ | ☐ approve ☐ keep ☐ modify:  |
| A15 | **Redraw it at** (label) | **Size** | Upscale | | | ☐ approve ☐ keep ☐ modify:  |
| A16 | **Draw it larger, then refine it** | **Enlarge, then refine** | Images › Hires fix tick | | | ☐ approve ☐ keep ☐ modify:  |
| A17 | **Make one like this** | **Create another like this** | Kept pictures, Kept videos | **Remix** | its titles, notes | ☐ approve ☐ keep ☐ modify:  |
| A18 | **Make larger** | **Larger** | the maker | **Enlarge** | the try's line "Made larger ×1.5" (not **Upscale**: that is already the dialog's name) | ☐ approve ☐ keep ☐ modify:  |
| A19 | **Make a voice…** / **Make a voice** | **Create a voice…** / **Create a voice** | Settings › Voice, On this PC › Voice | | "Press **Make a voice…**" hints | ☐ approve ☐ keep ☐ modify:  |
| A20 | **Make a persona** | **Create a persona** | Characters › Personas | | | ☐ approve ☐ keep ☐ modify:  |
| A21 | **Make a copy** | **Duplicate** | style editor | | "**Make a copy** to adjust one" | ☐ approve ☐ keep ☐ modify:  |
| A22 | **Make the copy** | **Prepare** | On this PC › Video, LTX-2.3 checkpoint | **Prepare checkpoint** | the copy's notes and the Video page's warning | ☐ approve ☐ keep ☐ modify:  |
| A23 | **Make clips faster** | **Faster** | Video, the Faster group's tick | | | ☐ approve ☐ keep ☐ modify:  |
| A24 | **Make every correction** | **Fix all** | Check my tags | | | ☐ approve ☐ keep ☐ modify:  |
| A25 | **Generate picture** | (stays) | character and persona editors | | | ☐ approve ☐ keep ☐ modify:  |

## B. Keep, Kept, Save

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| B1 | **Keep** (a picture or clip) | **Save** | Images, Video, the queue | | "Saved to **Kept pictures**" becomes "Saved to **Saved pictures**" → reworded "Saved." | ☐ approve ☐ keep ☐ modify:  |
| B2 | **Kept** (the same button, done) | **Saved** | Images, Video | | | ☐ approve ☐ keep ☐ modify:  |
| B3 | **Kept pictures** (tab) | **Saved pictures** | Images | **Gallery** | Ctrl+K, many hints | ☐ approve ☐ keep ☐ modify:  |
| B4 | **Kept videos** (tab) | **Saved videos** | Video | **Gallery** | Ctrl+K, many hints | ☐ approve ☐ keep ☐ modify:  |
| B5 | **Kept picture** / **Kept video** (large view titles) | **Saved picture** / **Saved video** | the large views | | | ☐ approve ☐ keep ☐ modify:  |
| B6 | **Keep it** (Upscale's result) | **Save** | Upscale | | | ☐ approve ☐ keep ☐ modify:  |
| B8 | **Keep every finished clip** | **Save every finished clip** | Video queue | **Save each clip** | | ☐ approve ☐ keep ☐ modify:  |
| B9 | **Keep** (under **Seed**) | **Same seed** | Images, Video seed row | **Reuse** | every "press **Keep** under **Seed**" line | ☐ approve ☐ keep ☐ modify:  |
| B10 | **Keep it** / **Keep them** / **Keep** (in delete dialogs) | **Cancel** | every delete and remove dialog | | | ☐ approve ☐ keep ☐ modify:  |
| B17 | "Keep this picture on the new version" (a tooltip when editing a question with pictures) | (stays: a fifth sense, keeping an attachment) | a chat's edit box | | | ☐ approve ☐ keep ☐ modify:  |
| B11 | **Save as a file…** | **Export…** | Images, Kept pictures, Video, Kept videos, a passage's picture | **Download…** | "Only **Save as a file** takes one out" | ☐ approve ☐ keep ☐ modify:  |
| B12 | **Save without lettering…** | **Export without text…** | lettered pictures | | | ☐ approve ☐ keep ☐ modify:  |
| B15 | **Save a copy** (a story's export group: Markdown, web, EPUB) | **Export** | Story side panel | | | ☐ approve ☐ keep ☐ modify:  |
| B16 | **Save as card**, **Save as JSON**, **Save as markdown** | **Export card**, **Export JSON**, **Export markdown** | a character's page, a chat | (stay) | follows B11 | ☐ approve ☐ keep ☐ modify:  |
| B13 | **Saved prompts** | (stays) | Images | | | ☐ approve ☐ keep ☐ modify:  |
| B14 | **Keep my data locked** | (stays) | lock screen | | | ☐ approve ☐ keep ☐ modify:  |

## C. Use, put back, write

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| C1 | **Use these settings** | **Reuse settings** | Images | | its note | ☐ approve ☐ keep ☐ modify:  |
| C2 | **Use this seed** | **Reuse seed** | Video | | | ☐ approve ☐ keep ☐ modify:  |
| C3 | **Use the picture shown** | **Use current picture** | Write it for me | | | ☐ approve ☐ keep ☐ modify:  |
| C4 | **Write it for me…** / **Write it for me** | **Write for me…** / **Write for me** | Images, Video | **Help me write…** | its hints | ☐ approve ☐ keep ☐ modify:  |
| C5 | **Write a prompt from it…** | **Write a prompt from this…** | Kept pictures | | | ☐ approve ☐ keep ☐ modify:  |
| C6 | **Write mine** | **Write my reply** | chats | **Draft my reply** | | ☐ approve ☐ keep ☐ modify:  |
| C7 | **Check my tags** | **Check tags** | Images | | | ☐ approve ☐ keep ☐ modify:  |
| C8 | **Draft from the description** / **Draft from the portrait** | **From description** / **From portrait** | Looks box | | | ☐ approve ☐ keep ☐ modify:  |
| C9 | **Forget summary** | **Clear summary** | Memory panel | | | ☐ approve ☐ keep ☐ modify:  |
| C10 | **Pin to top** | **Pin** | General chat menu | | | ☐ approve ☐ keep ☐ modify:  |

## D. Video

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| D1 | **Continue the clip** | **Continue** | Video, Kept videos | **Extend** | notes | ☐ approve ☐ keep ☐ modify:  |
| D2 | **Join with the clip before** | **Join with previous** | Video | | `TourTests.BuiltInCode` | ☐ approve ☐ keep ☐ modify:  |
| D3 | **Cancel the clip** | **Cancel clip** | queue | | | ☐ approve ☐ keep ☐ modify:  |
| D4 | **Start from a picture…** | **Add a first frame…** | Video | **Start from picture…** | | ☐ approve ☐ keep ☐ modify:  |
| D5 | **Stop after this clip** | (stays) | queue | | | ☐ approve ☐ keep ☐ modify:  |
| D6 | **Animate…** | (stays) | every picture | | | ☐ approve ☐ keep ☐ modify:  |

## E. Lettering

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| E1 | **Letter…** | **Add text…** | Images, Kept pictures, a passage's picture | **Lettering…** | | ☐ approve ☐ keep ☐ modify:  |
| E2 | **Lettering** (the editor's title) | **Text and bubbles** | lettering editor | (stays) | | ☐ approve ☐ keep ☐ modify:  |

## F. Models

| # | Now | Proposed | Where | Alternative | Drags | Your answer |
|---|---|---|---|---|---|---|
| F1 | **On this PC** | **Installed** | Models' group, every path | (stays) | every "**Models › On this PC › …**" line (built from `ModelsPlaces`) | ☐ approve ☐ keep ☐ modify:  |
| F2 | **Get models** | (stays) | Models' group | **Download** | | ☐ approve ☐ keep ☐ modify:  |
| F3 | **Unload everything** | **Unload all** | Models side panel | | | ☐ approve ☐ keep ☐ modify:  |
| F4 | **Measure again** | **Re-measure** | Models side panel | **Refresh** | | ☐ approve ☐ keep ☐ modify:  |
| F5 | **Look again** | **Refresh** | the folder lists | | | ☐ approve ☐ keep ☐ modify:  |
| F6 | **How fit is judged** | **About fit** | Models side panel | | | ☐ approve ☐ keep ☐ modify:  |
| F7 | **Picture models that write words** | **Text-capable models** | Get models › Pictures | **Models that write text** | | ☐ approve ☐ keep ☐ modify:  |
| F8 | **Files DOG.ai can’t use** | **Unusable files** | On this PC › Pictures | | | ☐ approve ☐ keep ☐ modify:  |
| F9 | **Show models too large for this PC** | **Show models too large** | Browse | | | ☐ approve ☐ keep ☐ modify:  |

## G. Settings titles (Settings and Ctrl+K)

| # | Now | Proposed | Alternative | Your answer |
|---|---|---|---|---|
| G1 | **Show DOG.ai in the notification area** | **Tray icon** | | ☐ approve ☐ keep ☐ modify:  |
| G2 | **Closing the window keeps DOG.ai running** | **Close to tray** | | ☐ approve ☐ keep ☐ modify:  |
| G3 | **Talk into any program** | **Dictate anywhere** | | ☐ approve ☐ keep ☐ modify:  |
| G4 | **Quality to start at** | **Default quality** | | ☐ approve ☐ keep ☐ modify:  |
| G5 | **Start pictures at** | **Default size** | | ☐ approve ☐ keep ☐ modify:  |
| G6 | **Rating pictures aim for** | **Rating** | | ☐ approve ☐ keep ☐ modify:  |
| G7 | **Color spoken lines and actions** | **Color dialogue and actions** | | ☐ approve ☐ keep ☐ modify:  |
| G8 | **Language you speak** | **Your language** | **Speech language** | ☐ approve ☐ keep ☐ modify:  |
| G9 | **Voices with their own speed** | **Per-voice speeds** | | ☐ approve ☐ keep ☐ modify:  |
| G10 | **About this install** | **About** | | ☐ approve ☐ keep ☐ modify:  |
| G11 | **Lock with a password**, **Interface size**, **Default voice**, **Speaking speed**, **Speakers**, **Microphone**, **Read replies aloud**, **Hands-free listening**, **Speech recognition**, **Your voices**, **Checkpoint**, **Back up and restore**, the three **Thinking in …** | (stay) | | ☐ approve ☐ keep ☐ modify:  |

## H. Chats, characters, stories, the lock screen

| # | Now | Proposed | Where | Your answer |
|---|---|---|---|---|
| H1 | **Don't lock my data after all** | **Turn the lock off** | lock screen | ☐ approve ☐ keep ☐ modify:  |
| H2 | **Don't lock after all** | **Turn the lock off** | Settings › Privacy | ☐ approve ☐ keep ☐ modify:  |
| H3 | **Open with {name}'s first message** | **Start with {name}'s greeting** | new chat | ☐ approve ☐ keep ☐ modify:  |
| H4 | **Also find older messages that matter to the newest one** | **Recall older messages** | Memory panel (chats) | ☐ approve ☐ keep ☐ modify:  |
| H5 | **Also find earlier passages that matter to what happens next** | **Recall earlier passages** | Memory panel (stories) | ☐ approve ☐ keep ☐ modify:  |
| H6 | **How it was drawn** | **Prompt and settings** | the maker, a picture's details | ☐ approve ☐ keep ☐ modify:  |
| H7 | **Write it** | **Write** | Write it for me, a story's Rewrite dialog | ☐ approve ☐ keep ☐ modify:  |
| H8 | **Turn into a story**, **Do it** (an adventure's send button), **Use for new chats**, **Edit styles…**, **Branch map**, **Write next**, **Begin the story**, **Draft the card**, **Draft the story bible**, **Illustrate**, **Read aloud** | (stay) | | ☐ approve ☐ keep ☐ modify:  |

## Not proposed (they read well already)

The rail (**General**, **Characters**, **Story**, **Images**, **Video**, **Models**, **Search**, **Settings**),
**New chat**, **Send**, **Stop**, **Regenerate**, **Continue**, **Delete…**, **Remove**, **Cancel**, **Load**,
**Unload**, **Download**, **Go online**, **Upscale…**, **Enlarge only**, **Saved prompts**, **Try again**, **New idea**,
**Enable sound**, **Length**, **Model**, **LoRAs**, **Seed**, **Size**, **Sampling**, **Hires fix**, **Quality**,
**Shape**, **Faster**, every group name in the chat side panels, every Settings category.
