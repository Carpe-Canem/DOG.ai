# Reading stories aloud: jump, your own voice, named speakers

Approved by the owner 2026-12-22 ("Yes, build it"). For: hearing each line in the right voice without watching over it.

## What it does

1. **Click to jump.** While a reply or passage is being read (saved, or still being written), a click in its text moves the
   voice to the start of the sentence clicked, and reading goes on from there. A selection, a double-click, a link, a
   button and a source number work as before. A click in a group reply that waits its turn skips to it.
2. **Your voice.** A persona has a voice, set as a character's is. In adventures only, lines tagged "you say" / "I say"
   go to the card the player plays (its voice, else the default persona's), or with no such card to the default persona.
   With **Read replies aloud** on, the quoted parts of what the player typed are read in that voice before the next
   passage (not again on **Rewrite**). With no voice set anywhere nothing changes.
3. **Name every speaker.** A switch per story, off by default. On, the model is told to name the speaker beside every
   spoken line. Applies from the next passage, to **Rewrite** and to the selection tools. Off, every request is as before.

## Not in it

Reading typed text without quotation marks; your voice in written stories or chats; marking the sentence being read;
changing passages already written.

## Approaches considered

- *Jump:* cutting the text at the click and reading the rest (a "she said" would lose its paragraph before, so voices could
  change) against running the whole text through the same splitter and leaving out what comes before the place. **The second.**
  The place is counted in spoken letters, so it holds however the text was cut into pieces, and while it is still arriving.
- *Your voice:* per story against per persona. **Per persona**: set once, as a character's.
- *You as a speaker:* any sentence starting "you" against speech tags only. **Tags only** ("…," you say / You say, "…"):
  "You turn to her. “Go.”" is usually her line, and a wrong voice is worse than the narrator's.
- *Naming:* a rewrite pass over each passage (doubles the wait) against an instruction. **An instruction**, counted with the
  real model before it is kept.

## Rules

- Speaker n stays cast[n]; the player is flagged on a card or added last. Colours and voices use the same people.
- Pictures and lettering keep today's people (`StoryPrompt.People`), so their requests do not change.
- `Personas.Voice` and `Stories.NameSpeakers` are one migration of plain added columns.
- A persona's voice makes an adventure be read paragraph by paragraph, as a character's voice does.
