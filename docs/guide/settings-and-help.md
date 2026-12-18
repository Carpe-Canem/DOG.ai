<!-- covers: settings, settings/chats, settings/windows, settings/about -->
<!-- sources: src/DogAI.UI/Pages/Settings.razor, src/DogAI.UI/Components/Library/WindowsSettings.razor, src/DogAI.Core/Settings/SettingsCatalog.cs, src/DogAI.Core/Chat/ThinkingLevel.cs, src/DogAI.UI/Components/SizeKeys.razor, src/DogAI.Core/Settings/InterfaceSize.cs -->
# Settings, keys and when something goes wrong

## Settings

**Settings** lists its seven parts on the left. Every change applies at once, so there's no Save button. The box above
the list finds a setting by name, and so does Ctrl+K.

Settings holds what applies everywhere. What belongs to one chat (its style, instructions, persona and documents) is in
that chat's side panel. Which model does which job is in **Models › Installed › Chat models**.

### Chats and stories

![Settings, Chats and stories](img/settings-and-help/settings-chats.png)

1. **Color dialogue and actions:** in character chats, group chats and stories, "quoted speech" takes a color
   and *actions* are toned down; in a group chat each member speaks in their own color. General chats are never
   colored.
2. **Thinking in General**
3. **Thinking in character and group chats**
4. **Thinking in stories**

Some models think silently before they write. Each of the three lists says how long they may think, for its own kind of
chat:

| Level | What it does |
|---|---|
| **Off** | Models that think answer at once. |
| **Short** (up to 512 tokens) | The model plans briefly, then answers. It takes a few seconds more. |
| **Normal** (up to 1,536 tokens) | The model has room to plan, and the answer starts later. |
| **Long** (up to 4,096 tokens) | The model may plan at length. The answer can take most of a minute to start. |
| **No limit** | The model plans as long as it likes. That's slower, and a long think can leave no room to answer. |

General starts at No limit, and the other two start at Short. When thinking reaches its limit, DOG.ai cuts it and the model goes on to
its answer. The reply says so in small type. While a reply thinks, **Answer now** beside **Stop** ends the thinking.
Models that don't think aren't affected.

### Voice

**Default voice**, **Speaking speed**, **Speakers**, **Microphone**, **Read replies aloud**, **Your language**,
**Hands-free listening** and **Speech recognition** are explained on the [Voice](voice.md#settings--voice) page.
**Your voices** holds the voices you made from a clip of someone speaking (Qwen3-TTS, on the graphics card).
**Per-voice speeds** lists every voice you gave a speed of its own, each with **Use the general speed**.

### Pictures

**Checkpoint**, **Default quality**, **Default size**, **Rating** and
**Review the prompt first** are explained on the [Images](images.md#settings--pictures) page.

### Privacy

**Lock with a password:** DOG.ai stores everything it keeps encrypted and asks for the password at every start.
See [Privacy and backups](privacy-and-backups.md).

### Windows

**Interface size** makes everything in the window larger or smaller, from 90 % to 150 % (100 % at first).
**Ctrl+=** and **Ctrl+−** change it too, and so does turning the mouse wheel while holding Ctrl. **Ctrl+0** sets 100 %.
Each PC keeps its own size. A backup restored on another PC leaves that PC's size as it was.

The three below are off until you turn them on.

![Settings, Windows](img/settings-and-help/settings-windows.png)

1. **Tray icon:** a small icon near the clock. Click it to open DOG.ai; right-click it
   for **Open DOG.ai** and **Quit**.
2. **Close to tray:** requires the icon. The window's × then only hides the window, and a
   loaded model stays loaded until it times out. **Quit** in the icon's menu really exits.
3. **Dictate anywhere:** hold **Ctrl+Alt+Space**, speak, then let go. DOG.ai types what you said where your cursor
   is, in whatever program has the focus. This requires a speech model (**Models › Get models › Voice**). DOG.ai watches
   for this one key combination only and keeps no record of keys.

### Backup

**Back up and restore:** one file with everything you made, and how to bring it back. See
[Privacy and backups](privacy-and-backups.md#back-up).

### About

**About** shows the version, where DOG.ai keeps its data and models, whether it's online, and how
many connections it has refused since it started:

![Settings, About](img/settings-and-help/settings-about.png)

## Keys

| Key | Where | What it does |
|---|---|---|
| **Enter** | The box you type in | Sends the message. |
| **Shift+Enter** | The box you type in | Starts a new line. |
| **Ctrl+K** | Anywhere | Opens the jump box: screens, chats, characters, stories, settings. Press it again to close it. |
| **↑ ↓**, **Enter** | The jump box | Choose a result and open it. |
| **Escape** | Anywhere | Closes what is open on top: a dialog, a menu, the jump box, the side panel on a small window. |
| **Ctrl+L** | Anywhere, with the password lock on | Locks DOG.ai. |
| **Ctrl+=**, **Ctrl+−**, **Ctrl+0** | Anywhere | Makes everything larger, smaller, or 100 % again (**Interface size**). |
| **Ctrl+Space** (hold) | The box you type in, with a speech model | Listens while you hold it and types what you said. |
| **Ctrl+Alt+Space** (hold) | Any program, once turned on in **Settings** › **Windows** | Types what you say where the cursor is. |
| **Ctrl+Enter** | **Write for me…** in Images and Video | Writes the prompt from your words. |

## When something goes wrong

**The box says "Load a model to start chatting."** No model is in memory. Click the model button at the top right of
the chat and pick one. Or set a default for the place in **Models › Installed › Chat models**, and it loads by itself.
If you have no model on the PC yet, see [Install and set up](install.md).

**Chat engine says "Not found".** The chat engine isn't installed. Go to **Models › Engines**, press **Go online**, then
**Check for updates** and **Install** ([Install and set up](install.md#3-get-the-chat-engine)).

**Windows asks whether to run DOG.ai, or says it protected your PC.** You didn't unblock the zip before unzipping it
([Install and set up](install.md#1-download-and-unzip)).

**A reply shows only thinking, with "No answer".** The model's thinking used up all its room. The note under the reply
says what to change: a shorter level for that kind of chat (above), or a larger **Context size** in
**Models › Installed › Chat models**. Then press **Regenerate**.

**A reply stops in the middle.** Press **Continue** under it.

**"What was sent needs … tokens, and the model was loaded with room for …".** Your message and its pictures are larger
than the model's context. Send fewer pictures or a shorter message, or choose a larger **Context size**.

**A long chat forgets how it began.** A model sees only as much as its context size holds (the status bar shows it).
DOG.ai stops sending the oldest messages, though they stay in the chat. A larger **Context size** sends more. Character
chats, group chats and stories keep a summary of the older part under **Memory** in the side panel.

**Replies are slow.** The model's row in **Models › Installed › Chat models** says how it fits. **Partly on GPU**
means part of it runs from the PC's own memory, which is much slower. Choose a smaller version of the model or a
smaller **Context size**. Thinking also takes time, so check the levels above.

**The graphics card is full, or another program needs it.** **Unload all** in the Models side panel frees
DOG.ai's share of the card. Models load again the next time you use them.

**A download failed or stopped.** Open **Downloads** at the top of Models. **Retry** or **Resume** carries on from
where it stopped. Press **Go online** first if DOG.ai is offline. A model that asks you to
accept its terms on Hugging Face requires a **Hugging Face token**, in the side panel of **Models › Get models**.

**No microphone buttons.** They appear once you have a speech model on this PC. Get one in **Models › Get models › Voice**.

**"The picture engine is not installed yet."** Install it in **Models › Engines**. If pictures worked before and have
stopped, **Install again** there replaces a damaged copy.

**A video can't be made, or Better isn't offered.** The Video page says why: the graphics card or the PC's free
memory is too small right now. Closing other programs that use the card helps
([Video](video.md)).

**You forgot the password.** **I forgot my password** on the lock screen asks for the recovery key
([Privacy and backups](privacy-and-backups.md#the-lock-screen)). Without the password and the recovery key, nobody
can open the data.

**Something else.** DOG.ai writes a log for each day into the `logs` folder inside its data folder
(**Settings** › **About** shows where that is): `DOG.ai-<date>.log`. Its last lines usually say what failed. Read a log
before you pass it on to someone, because it can name your folders and model files.

[Back to the contents](README.md)
