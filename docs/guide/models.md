<!-- covers: models, models/downloads, models/browse, models/get-pictures, models/get-video, models/get-voice, models/library, models/pictures, models/pictures/loras, models/pictures/tags, models/video, models/video/loras, models/voice, models/engines -->
<!-- sources: src/DogAI.UI/Pages/Models.razor, src/DogAI.UI/Components/Models/**, src/DogAI.UI/Components/Images/{ExtraTagsBox,LoraChosen}.razor, src/DogAI.Core/Models/** -->
# Models

**Models** is where DOG.ai gets models, keeps track of the ones on this PC, and installs the engines that run them.
It has three parts, listed on the left:

- **Get models:** everything you can download. **Recommended**, **Browse Hugging Face**, **Pictures**, **Video** and
  **Voice**.
- **Installed:** what's installed, its settings, and deleting it. **Chat models**, **Pictures**, **Video** and
  **Voice**.
- **Engines:** the programs that run the models (see [Install and set up](install.md) for the first one).

DOG.ai is offline. **Go online** at the top of Models opens a connection to Hugging Face and GitHub, and to nothing
else. DOG.ai goes offline again when you leave the Models section, unless a download is still running. **Downloads**
beside it lists what's downloading.

## Which models fit this PC

Every chat model on offer says how it fits on this PC. DOG.ai judges it from the graphics card, the memory it measures
(**Your hardware** in the side panel) and the context size models load with:

- **Fits on GPU:** the whole model goes on the graphics card. This is the fast case.
- **Partly on GPU:** part of the model runs from the PC's own memory, which is slower.
- **Too large for this PC:** graphics and system memory together don't have enough room.

Each verdict comes with an estimate of how many tokens (pieces of words) a second the model writes. Here's
**Models › Get models › Recommended** as DOG.ai judges it for a PC with a 12 GB graphics card. DOG.ai was told the
card has 12 GB, so the side panel still names the card in this PC:

![Recommended chat models, judged for a 12 GB graphics card](img/models/smaller-card.png)

The larger models only partly fit (1), and the smaller ones fit whole (2). For each model, DOG.ai offers the version (the
quantization, such as Q5_K_M) that fits this PC best, and marks the best pick for each use. **Uncensored versions**
lists community versions with their refusals removed.

A few large models are a kind called mixture of experts (their names often end like "35B-A3B"). For each word,
they read only a small part of themselves. When such a model doesn't fit the card whole, DOG.ai keeps all its
layers on the card and puts only the bulky expert parts in the PC's own memory. The verdict still reads **Partly on GPU**,
but the model writes up to three times as fast as it would split the usual way, and the estimate beside the verdict
counts that. Hold the pointer over a verdict to see how the model is placed.

Two more marks may appear on a model. **Fits beside pictures:** the model can stay in memory while DOG.ai makes a picture.
Without this mark, DOG.ai sets the model aside for the picture, and it loads again with your next message. **Sees pictures:**
the model can look at pictures you put in a chat. This requires a second file beside the model, its picture input,
which DOG.ai downloads with it.

You can still download a model that's too large, after a warning (**Download anyway**), for another PC or for when
this one has more memory. DOG.ai won't load it here.

## Browse Hugging Face

**Models › Get models › Browse Hugging Face** searches Hugging Face for models in the GGUF format DOG.ai runs. Type a
few words, or a maker and a name as here, and press **Search** (1):

![Search results on Hugging Face](img/models/browse.png)

Each result (2) says who made it, what it's based on, its size, and how many people downloaded and liked it. The list
beside the search box sorts them (**Trending**, most downloaded, recently updated, most liked). **All usable**, **Top
rated** and **Top rated uncensored** choose what's listed. DOG.ai leaves out results that are too large for this PC unless
you tick **Show models too large**. Click a result to see its versions:

![A model's versions, each judged for this PC](img/models/repository.png)

Each version shows its size, how it fits, and **Download**. The one marked as best for this PC is a good start. **Model
card** has the maker's own description.

On a smaller card, a large model's versions say so. Here's a 70B model, again judged for a 12 GB card:

![A large model's versions, judged for a 12 GB graphics card](img/models/too-large.png)

## Downloads

**Downloads** at the top of Models lists every download. Downloads carry on while you use the rest of DOG.ai, and
DOG.ai checks each file against its published checksum before using it. **Pause** stops one for now. **Cancel** stops it
and deletes the part already downloaded. **Clear finished** tidies the list. After you leave
Models, the connection closes when the last download finishes.

## Chat models on this PC

![Chat models on this PC](img/models/chat-models.png)

1. **Default models:** the model each part of DOG.ai loads when it opens: **General**, **Characters**, **Story**,
   **Document search** (see [Documents](documents.md)) and **Pictures** (the checkpoint, see [Images](images.md)).
   "No default" loads nothing until you pick a model there.
2. **Context size:** how much of a conversation a model sees at once. A larger size takes more graphics memory. Models load
   with it.
3. **Load** loads a model now.
4. **⋯** has **Benchmark** (measures how fast the model writes here and finds the best way to load it, which DOG.ai then
   uses), **Show in folder**, **Get picture input…** or **Remove picture input…** (the second file that lets it see
   pictures), and **Delete…**.
5. **Unload all** frees the graphics card for other programs. Models load again the next time you use them.

**Folders** lists where DOG.ai looks for models. **Add a folder…** adds one that already holds `.gguf` files, so
models you have elsewhere need no copy.

The side panel's **Graphics memory** shows how much of the card is in use and by what. DOG.ai shares the card on its
own. When there's no room for both, a picture or a clip sets the chat model aside, and the model comes back with your next
message. **Re-measure** reads the card again.

## Picture models

**Models › Get models › Pictures** offers checkpoints (the models that draw), a VAE, a LoRA and an upscaler. DOG.ai downloads each
from Hugging Face and checks it. DOG.ai never goes to Civitai. Download a file from there in your browser and
put it in the image models folder.

Two kinds of model are more than a single file:

- **Anima** checkpoints (Turbo and Aesthetic are offered) read tags and sentences. They share two files, a text encoder
  and a VAE, which DOG.ai downloads once for all of them. A checkpoint waits until both are there. Anima's license is
  for non-commercial use only, and the page says so before you download.
- **Text-capable models** write words into a picture. Qwen-Image-2512 is the best pick. Z-Image Turbo, Qwen Image
  2.1 and the FLUX.2 klein models are optional downloads. Each is a set of three files, downloaded together and
  checked, and each says whether it fits this PC and what it requires. See [Images](images.md#models-that-write-words).

**Models › Installed › Pictures** has three parts:

- **Checkpoints:** each checkpoint DOG.ai found, its family (Illustrious, NoobAI, Pony, SDXL, Anima) and the settings it
  draws with. **Settings** opens its card (sampler, steps, guidance, clip skip, VAE, the words for each rating, style
  LoRAs). **Set as default** makes it the one pictures in chats and stories use. **Test picture** draws a fixed
  subject to check that drawing works, with one LoRA if you pick one. You pick style LoRAs and the test picture's LoRA
  with the same find box as in Images. What you chose is listed above it, with a × to stop using it.
- **LoRAs** (**Models › Installed › Pictures › LoRAs**): one line for each LoRA, with its star, its name, then its
  group, the family it was made for, its size, its strength and its trigger words. The find box above searches by
  name, group or trigger word. The list beside it sorts **By name**, **Newest file first** or **Largest first**
  (starred ones always first). The count says how many there are, or how many were found ("12 of 89").

  ![Installed › Pictures › LoRAs](img/models/loras.png)

  The find box (1) and the order (2). The star (3) makes a LoRA a favorite, and **Settings** (4) opens it. The tick box
  left of the star chooses a LoRA for a group. The three LoRAs in the picture are made up for the guide. The first has its own name
  and a star, the second has its own name and no group, and the third has only its file name.
  **Settings** opens a LoRA:
  - **Your name for it:** the name DOG.ai shows wherever it names the LoRA, with the file name small under it. If it's empty, DOG.ai uses the
    file name. DOG.ai never puts it in a prompt, and the LoRA is still found by its file name.
  - **Group:** pick one or type a new one (Style, Character and Detail are offered). It's only a label in DOG.ai.
    The file doesn't move, so nothing drawn with it changes. A LoRA in a subfolder of the loras folder is in that
    folder's group until you give it another.
  - The star: a favorite is listed first in every find box.
  - **Trigger words** and **Default strength**: the card. Only a change to these makes it your settings. The name,
    the group and the star never do.
  To put several LoRAs into one group, tick them in the list. **Put in this group** puts them in the group you typed or
  picked beside it, **Take out of their group** takes away the group you gave them, and **Choose none** unticks them.
- **Tags** (**Models › Installed › Pictures › Tags**): DOG.ai checks the tags of planned pictures against its own
  tag list, which leaves some tags out. **Add the full tag list…** adds them. It's a file you choose or download.

**Open folder** opens the image models folder, where checkpoints, LoRAs, VAEs and upscalers each have their own
folder. **Refresh** reads it after you add files. DOG.ai uses only `.safetensors` files.

## The video model

![The video model in Get models](img/models/get-video.png)

**Models › Get models › Video** offers three video models:

- **Wan 2.2 TI2V-5B** is four files, downloaded together and each checked against its published checksum. The page says
  first whether it fits this PC (1), then lists the four files (2): the model, its text encoder, its decoder, and the
  fast decoder that Quick clips use.
- **Wan 2.2 I2V 14B** is a set of files too, with its own fit line. Its text encoder is the same file as the 5B's, so
  DOG.ai doesn't download it twice.
- **LTX-2.3** downloads only its text encoder, Gemma 3 12B. The model is a checkpoint you add yourself, so the page names
  the folder to put it in.

**Models › Installed › Video** shows each model's files, with **Delete…** (a file another model shares stays) and **Open
folder**. For LTX-2.3 it lists each checkpoint with **Prepare**, which makes DOG.ai's own copy to run, a **Name…**
box and **Delete…**. **Models › Installed › Video › LoRAs** lists your video LoRAs. See [Video](video.md).

## Voice models

Speech recognition and natural voices are in **Models › Get models › Voice** and **Models › Installed › Voice**: Whisper
for listening, and Kokoro, Piper, Supertonic, Chatterbox Turbo and Qwen3-TTS for speaking. Chatterbox and Qwen3-TTS
need the voice engine. See [Voice](voice.md).

## Engines

**Models › Engines** shows the engines DOG.ai installed: the chat engine (llama.cpp) and, under it, the picture
engine (stable-diffusion.cpp), which also makes clips, and the voice engine, which speaks for Chatterbox and
cloned voices. Each says which version DOG.ai has. To update, press **Go online**, then **Check for updates** (or
**Check for the picture engine**), then **Update**. The picture and voice engines install the one version DOG.ai was
tested with, not the newest, and a newer DOG.ai brings a newer one. Installing the chat engine unloads the model in
memory first. DOG.ai installs one engine at a time. Each engine has **Remove…**, which deletes only DOG.ai's own copy.

[Back to the contents](README.md)
