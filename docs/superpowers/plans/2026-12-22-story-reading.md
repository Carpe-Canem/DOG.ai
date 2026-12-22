# Reading stories aloud: implementation plan

**Goal:** the three changes of the spec. **Spec:** `docs/superpowers/specs/2026-12-22-story-reading-design.md`.
**Stack:** .NET 9, Blazor Hybrid, EF Core SQLite, xUnit. Executed inline by the session that wrote it. No commit until the
owner asks (the tree holds earlier uncommitted work in `Personas.razor` and `docs/PLAN.md`).

## Global constraints

- Text sent to a model is byte for byte today's with the switch off. No request changes for pictures or lettering.
- Screen words follow `docs/wording.md`; American spelling; labels in `ScreenNamesTests` where built in code.
- Guide pages are logged in `docs/PLAN.md`, not changed.

## Review focus

1. The same sentence twice in a passage: the one clicked is read.
2. A click in a code block or on a source number: reading goes on from the next spoken words / the source opens.
3. A click after auto-read finished writing (the reading's key is not the message's): it still jumps.
4. "You hear a voice. “Who's there?”" is not the player's.
5. Saving a persona keeps its voice.

### Task 1: the place (Core)
`src/DogAI.Core/Voice/ReadingPlace.cs`: `static int? Find(IReadOnlyList<string> spoken, string shown, int at)` gives how many
spoken letters come before the sentence clicked; `static string? After(string words, ref int skip)` cuts a piece.
Tests `ReadingPlaceTests`: repeated sentence, bold text, list, code block, tag after a line, quotation mark, end of text.

### Task 2: the jump (Core)
`ReadAloud.JumpAsync(string key, string shown, int at)`; the session holds its newest text and restarts its reading in place
(queue behind it untouched, sessions before it dropped). `ReplyVoice.KeyOf(ChatMessage)` / `KeyOf(ActiveReply)`;
`ActiveReply.SavedId`. Tests: jump back, forward, while streaming, in a queue, voices kept, unknown key false.

### Task 3: the click (UI)
`wwwroot/js/reading.js`, `Components/Chat/ReadingJump.razor`, `data-reading` on both threads' bodies, cursor in `app.css`.

### Task 4: your voice
`Persona.Voice`, `Story.NameSpeakers`, migration `StoryReading`; `Person.You`; `SpeakerGuess` speech tags;
`StoryPrompt.Speakers(story, cast, persona)`; `ReplyVoice.CastForAsync`; `VoiceCast.You`; the typed lines as the lead of
the passage's reading; `VoicePicker` on Personas. Tests for each rule, the upgrade, the save.

### Task 5: named speakers
`StoryPrompt.NameSpeakersInstruction` in `Layout`, `Direction`, `RevisePrompt`; the switch in the story setup.
Criteria first, then 20+ passages a case with the switch off and on: right, wrong and unpinned lines, length, choices.

### Task 6: finish
Full tests, the app looked at (1,400 and 700 px), a review, `docs/PLAN.md` Status and the guide lines, `CLAUDE.md`.
