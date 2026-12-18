<!-- covers: settings/voice -->
<!-- sources: src/DogAI.UI/Components/Voice/**, src/DogAI.UI/Components/VoicePicker.razor, src/DogAI.UI/Components/Chat/ReadAloudButton.razor, src/DogAI.Core/Voice/** -->
# Voice

DOG.ai can listen and speak. You can talk instead of typing, have a chat go back and forth by voice, and have replies
read aloud, each character in a voice of its own. Listening and speaking run on this PC, and nothing you say or hear
leaves it.

## Voice models

Reading aloud works from the start with Windows’ own voices. Three kinds of download do more, all in
**Models › Get models › Voice**:

- **Listening:** a speech recognition model turns what you say into text. **Whisper large-v3 turbo** is the best pick
  (99 languages, fast on a graphics card). **Whisper small** and **Whisper base (English only)** are lighter.
  Without one, the microphone buttons don’t show.
- **Voices** that sound far more natural than Windows’ own: **Kokoro v1.0** (54 voices: American and British English,
  Spanish, French, Hindi, Italian, Japanese, Portuguese and Chinese), a few single **Piper** voices, and
  **Supertonic 3** (ten English voices, F1 to F5 and M1 to M5). They run on the processor.
- **Voices that use the graphics card:** **Chatterbox Turbo** is a natural English voice. It stays loaded beside the
  chat model while voices are in use, and gives its memory back after ten minutes unused. **Qwen3-TTS** is for
  cloned voices (below). Both need the voice engine, which you install in **Models › Engines**. Every list says
  "Uses the graphics card" beside them. If the card has no room, or a video is being made, another voice reads that
  piece, and the chat says so.

What is installed is in **Models › Installed › Voice**, where **Delete** removes a model:

![Voice models on this PC](img/voice/voice-models.png)

## Talk in a chat

![The voice buttons in the message box](img/voice/voice-buttons.png)

1. **The microphone:** click it and speak, then click it again ("Done talking: write it down"). What you said appears
   in the box, and you can read and change it before you send it. Or hold **Ctrl+Space** while you speak.
2. **Hands-free:** talk, pause, and DOG.ai sends it. It doesn’t listen while the reply is written (or read aloud, with the
   speaker on). Then it listens again, so a chat can go back and forth by voice. Click it again to stop.
3. **The speaker:** read every reply aloud as it’s written. **Read aloud** under a message reads that one.

The same buttons are in character chats, group chats and stories.

## Settings › Voice

![Settings, Voice](img/voice/voice-settings.png)

1. **Default voice:** the voice for General chats, and for characters and stories without a voice of their own.
   "Pick one automatically" chooses for you. **Listen** plays a sample, and **Speed** sets how fast voices speak.
2. **Read replies aloud as they are written:** the same as the speaker button.
3. **Hands-free listening:** how easily hands-free hears you. **Noisy room** takes only clear, loud speech, and **Quiet
   room** picks up soft voices.
4. **Speech recognition:** the model that listens, with **Try listening** to check the microphone.

**Speakers** and **Microphone** choose the devices ("Windows default" follows Windows). **Your language** is
"Detect it each time" unless you choose one.

To talk into any other program on the PC, turn on **Dictate anywhere** in **Settings** › **Windows**: hold
**Ctrl+Alt+Space**, speak, let go, and DOG.ai types the words where the cursor is.

## A voice's own speed

**Speed** sets how fast voices speak. Every voice picker also has **Speed of this voice**, a slider for that voice
alone, and **Use the general speed** takes it away again. **Per-voice speeds** in **Settings › Voice** lists every
voice with its own speed. Most voices go from 0.5 to 2 times. Chatterbox and cloned voices go from 0.9 to 1.25 times,
and Supertonic voices can't speak faster than a pace of about 1.4, though the slider goes higher.

## Your voices

**Your voices** in **Settings › Voice** are voices cloned from a clip of someone speaking. They need Qwen3-TTS from
**Models › Get models › Voice** and the voice engine. Press **Create a voice…**, then record 5 to 30 seconds of the
person speaking naturally in a quiet room, or choose a sound file. Give it a name, tick that the speaker has said
yes, and save it. Copy only a voice you have the right to copy, such as your own. The clip is kept inside DOG.ai, and it
goes with a backup and is locked with the rest when the lock is on. A cloned voice appears in every voice list under
"Your voices", and **Listen** plays a sample.

## A voice for each character

You choose a character’s own voice in its editor, on **Looks and voice**, under **Voice for reading replies aloud**
(1); **Listen** plays it.

![Choosing Biscuit's voice](img/voice/voice-picker.png)

In a group chat, each reply is read in its speaker’s voice. You choose a story’s narrator voice in the story bible, on
**World and style**. In a story, the lines a character says in quotes are read in that character’s voice.

[Back to the contents](README.md)
