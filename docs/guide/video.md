<!-- covers: video, video/kept -->
<!-- sources: src/DogAI.UI/Pages/VideoMake.razor, src/DogAI.UI/Components/Video/**, src/DogAI.Core/Video/** -->
# Video

**Video** makes short clips on your own graphics card, from a sentence or from a sentence and a picture to start from.
DOG.ai has three video models, and you pick one under **Model** in the side panel. This page starts with Wan 2.2
TI2V-5B, which makes clips of 2 to 5 seconds (set under **Length**) at 24 frames a second, without sound. It uses
four files that **Models › Get models › Video** downloads together (see [Models](models.md)). [The other
models](#the-other-models) come after it. While a clip is made, the chat model is set aside. It comes back with
your next message.

## Create a clip

![The Create tab with a saved picture as the first frame](img/video/video-make.png)

1. **Sentence:** what the clip shows and what moves, in plain sentences (not tags). You can say how the camera moves too: "Small waves roll into the harbour at sunrise and a moored sailboat rocks gently, as the camera slowly pushes
   in."
2. **First frame** (optional): the clip begins with this picture. **Add a first frame…** opens a picture file;
   **Animate…** on a picture elsewhere in DOG.ai brings it here (a picture in Images or Saved pictures, a character's or
   a persona's portrait, a picture in a chat or a story). A picture of another shape is cut to the nearest of Tall,
   Square and Wide. **Remove** lets it go. A clip follows its first frame only loosely, and a face in particular can
   change as it moves.
3. **Write for me…** has the chat model write the sentence (see below).
4. **Generate** makes the clip. The line beside it says about how long that takes on this PC.
5. **Quality:** **Quick** is smaller and uses the fast decoder. **Better** is larger and sharper, uses the model’s own
   decoder and takes about three times as long. The line under them gives the time on this PC.
6. **Faster:** **Faster** makes a clip about a third faster at Quick and a quarter faster at Better. It looks the same to the eye,
   with fine lines a little softer.

**Shape** is Tall, Square or Wide, and with a first frame it follows the picture. **Seed** works as it does for
pictures. When it’s empty, every clip is new. The same seed, sentence and settings make the same clip again.

### While it is made

![A clip being made](img/video/video-making.png)

The bar (1) and the line beside the buttons (2) say how far it has come, and **Cancel** (3) stops it. Leaving the Video
page stops it too. At Quick on a free graphics card, the clip shows as it forms. At Better, nothing shows until it’s
done. When other programs use a good part of the card, nothing of the clip shows until it’s done either, and
the line beside the buttons says so. DOG.ai then keeps the video model on the card where there’s room for it (about
14.5 GB free), and in the PC’s own memory where there isn’t.

While a clip is made, nothing else uses the graphics card. Document search and speech recognition carry on on
the processor, more slowly, and the line under the box says so.

### A finished clip

The clip plays where the picture was, and it goes into the strip beside it with the other clips of this session (the
last four are held). Under it:

- **Save** saves it inside DOG.ai, under **Saved videos**. Clips you don’t save are gone when DOG.ai closes.
- **Continue** starts the next clip from this clip's last frame, with the same sentence for you to change.
- **Reuse seed** makes the next clip from this clip's seed.
- **Export…** saves it as a WebM video.

## Longer videos: continue and join

A clip is at most five seconds with this model. To go on, press **Continue**, and its last frame becomes the next
clip’s first frame. Change the sentence to say what happens next, or the clip repeats the same motion. Then press
**Generate**.

When that clip is done, it has **Join with previous**. The two become one video of ten seconds, added to the
strip as a new clip beside them (the two stay as they are). You can join a third clip the same way, to fifteen
seconds, which is the most one video holds. At each join the picture softens in one step and jumps a little. Each
continued clip is a little softer than the one before and drifts further from the first picture, and after two it
shows.

Join works for clips made in the same session, and for a clip continued from a saved video. DOG.ai doesn’t remember
which clip continued which once it closes, so join before you close it.

## The other models

**Model** lists every video model on this PC. **Models › Get models › Video** says which ones fit your graphics card
before you download them.

- **Wan 2.2 I2V 14B** makes a clip from a first frame and a sentence, in four steps, so it requires a first frame. It
  has no **Quality** and no **Faster**. It makes 2 to 5 seconds in one go, and 6 to 15 seconds in pieces (below).
  It's the better pick when a clip should follow its first frame closely. It takes the Wan 14B LoRAs.
- **LTX-2.3** makes a clip from a sentence, with or without a first frame, in eight steps. It has no **Quality** and
  no **Faster** either. It makes 2 to 8 seconds in one go and 10 to 15 seconds in pieces. DOG.ai downloads only
  its text encoder, Gemma 3 12B. The model itself is a checkpoint you add: put its `.safetensors` file in the
  checkpoints folder that **Models › Get models › Video** names, then press **Prepare** under
  **Models › Installed › Video**. DOG.ai makes its own copy to run, which takes a few minutes and about as much disk
  as the checkpoint. Each checkpoint is listed under **Model** by the name you give it with **Name…**. LTX-2.3
  requires the picture engine DOG.ai installs, so press **Update** in **Models › Engines** if the page says so. It
  takes LoRAs made for LTX-2.

**Length** is a slider over what the chosen model can make, and its line says how long the clip takes on this PC.
Past the longest clip a model makes in one go, DOG.ai makes the video in pieces of at most five seconds, each
starting from the last frame of the one before, and joins them. You can cancel between pieces, and the pieces
already made stay in the strip. The picture can soften a little at each join, as it does when you join clips by hand.

## Sound

LTX-2.3 can make sound to match the picture: actions, speech and music. **Enable sound** is on by default, in the
**Sound** group, and it shows only for LTX-2.3 and only for a checkpoint that has sound parts. Describing the sound in
your sentence helps. If you want speech, write what is said. The model sometimes adds music nobody asked for.

A clip with sound plays with its sound, and **Export…** saves a WebM with the sound in it. A clip that continues
another carries the sound on with it, and can be at most seven seconds. Saving a clip keeps its sound. **Write for
me…** also writes the sound when it's on. The other two models make clips without sound.

## Video LoRAs

A video LoRA adds a motion, a look or a subject on top of a model. The **LoRAs** group in the side panel has a find
box (search by name, group or trigger word), a strength for each LoRA in use, and the LoRA's trigger words, which you
press to add them to the sentence. A LoRA works only with the model it was made for, and the page says so when you
pick another one. For Wan 2.2 I2V 14B, a LoRA is often two files, one for each of its two models. DOG.ai pairs them by
"high" and "low" in their names and shows them as one LoRA.

Put the files in the video LoRAs folder. **Models › Installed › Video › LoRAs** lists them, with **Settings** to
give one your own name, a group, trigger words and a strength, and a star for the ones you use most.

## Several clips in a row

**Add to queue** puts the clip you've set up in a line instead of making it now, and **Times** makes it several
times. DOG.ai makes the queued clips one after another and, with **Save every finished clip** on, saves each one.
**Stop after this clip** finishes the current clip and pauses, **Cancel clip** stops it at once, and leaving the
Video page pauses the queue. The queue lives in memory, so closing or locking DOG.ai ends it. While it runs, the idle
lock waits.

## Write for me

**Write for me…** asks the chat model for the sentence. **From words:** say in a few words what should happen.
**From the first frame:** the model looks at the picture held as the first frame and says what could move. You can add
what should happen. It writes one to three sentences (what is seen, what moves and how the camera moves), and you
read them first. **Use this sentence** puts it in the box, where you can change it before pressing **Generate**. It
uses the chat model in memory, or the default for General if none is. From a picture, it requires one that can see
pictures.

## Saved videos

**Saved videos** shows every clip you saved, newest first. Click one to play it:

![A saved video](img/video/kept-video.png)

1. **Create another like this** puts its sentence, quality, shape, seed and first frame (if it had one) back on the Create tab:
   **Generate** makes the same clip again.
2. **Continue** starts the next clip from its last frame, on the Create tab. That clip can be joined to it.
3. **Export…** saves it as a WebM video.

**Remove** deletes it from DOG.ai, and you can’t bring it back. A joined video says so in its facts ("10 s · 2 clips
joined"). Its sentence, seed and first frame are its last clip’s, and Create another like this makes only that last clip
again. Saved videos are inside DOG.ai and are locked with the rest when the lock is on (see
[Privacy and backups](privacy-and-backups.md)).

## On a smaller graphics card

Quick clips require a card with 8 GB or more. Better requires about 14.5 GB of the card free, which a 16 GB card has.
With less than 15.5 GB free, it also requires about 27 GB of the PC’s own memory (RAM) free, and DOG.ai says so when
that’s missing. On a card that can’t make Better, the Quality part says why and offers Quick only.

On cards under 16 GB, most of the video model stays in the PC’s own memory while a clip is made, which takes about
12 GB of free memory (RAM). With less, DOG.ai says so and makes no clip until you close other programs. Where 14 GB
or more of a card is free and the RAM is still short (a larger card shared with other programs), DOG.ai still makes a
Quick clip, up to twice as slowly, with the model read from the disk. A line under the sentence says so before you
press **Generate**. On any card under 24 GB, nothing of the clip shows until it’s done.
**Models › Get models › Video** says before you download whether the model fits this PC.

[Back to the contents](README.md)
