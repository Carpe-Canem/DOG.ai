<!-- covers: images, images/kept, settings/pictures -->
<!-- sources: src/DogAI.UI/Pages/ImagesMake.razor, src/DogAI.UI/Components/Images/{KeptPictures,LetteringEditor,LetteringLayer,LoraFinderBox,LoraName,LoraStar,PictureSave,PictureSettings,PromptHelperBox,SavedPromptsBox,SeedRow,TagCheckBox,UpscaleBox}.razor, src/DogAI.Core/Images/Images*.cs, src/DogAI.Core/Images/{LoraFinder,PictureUpscale,SavedPicturePrompts}.cs -->
# Images

**Images** draws pictures from a prompt you write, with the picture model on your own graphics card. What you type is
sent exactly as typed. A picture stays in memory until you save it.

Drawing requires the picture engine and a checkpoint (the model that draws). When one is missing, the page says so, and
**Open Models** takes you to the place to get it (see [Models](models.md)).

## Create a picture

![The Create tab, holding a saved picture's prompt and settings, with a LoRA in use](img/images/images-make.png)

1. **Create** draws; **Saved pictures** holds the pictures you saved.
2. This is the checkpoint pictures are drawn with. Choosing another one here changes nothing elsewhere in DOG.ai.
3. **Prompt** is what to draw, and **Negative** is what to keep out. Most checkpoints DOG.ai recommends read tags
   separated by commas ("scenery, harbor, sunrise"). The checkpoint’s own quality words go at the start or the end.
4. **Write for me…** and the two helpers beside it, **Saved prompts** and **Check tags** (see below).
5. **Generate** draws what you typed. With more than one picture per run, it says how many ("Generate 3").
6. **Seed**, in the side panel.
7. A LoRA in use: its star and name, a × to stop using it, its strength, and its trigger words as buttons.
8. The find box for the other LoRAs, with the ones it lists under it.

Every setting is in the side panel, each part folding open and shut:

- **Model:** the checkpoint and its **VAE** ("The checkpoint's own" unless pictures come out black or washed out). The
  numbers start from the checkpoint’s settings card in **Models › Installed › Pictures**. What you change here is
  remembered for this checkpoint, and **Back to the card's numbers** undoes it.
- **LoRAs:** the LoRAs in use are on top, each with its whole name, a star, its strength and a × to stop using it.
  Under them a find box ("Find a LoRA…") lists the others. With nothing typed, it shows your favorites (the starred
  ones), the ones you used lately, your groups (shut until you open one), then all of them, the first ten until
  **Show all**. Type a few letters of a name, a group or a trigger word. Every word you type must start a word of it,
  so "anime" finds "RetroAnime90s". **Enter** takes the first one found and empties the box, **Esc** empties it, and a
  click takes the one you clicked. A LoRA you take starts at the strength on its own card. **Back to its own strength**
  puts a changed strength back, and **Clear all** stops using every LoRA. Its trigger words show as buttons under it.
  Press one to put it into the prompt, and press it again to take it out. DOG.ai never adds them by itself.
  "Made for Pony" (or another family) marks a LoRA whose file says it was made for checkpoints of another family than
  the one in use. It may still work. A LoRA in use whose file has gone (renamed, moved or deleted) shows as
  **(not found)**, and **Generate** waits until you stop using it. You give names, stars and groups in **Models › Installed › Pictures › LoRAs** (see the Models
  page).
- **Size:** **Small** (faster) or **Normal**, then **Tall**, **Square** or **Wide**; or type a width and height
  (multiples of 8).
- **Sampling:** sampler, scheduler, steps, guidance and clip skip.
- **Seed** (6): when it's empty, every picture gets a new seed. With a number, the same seed and settings draw the same
  picture again. **Same seed** takes the seed of the picture shown, and **New seed** goes back to a new one each time.
- **Hires fix:** "Enlarge, then refine".
- **Pictures per run:** up to 8, drawn one after another.

The picture above shows the Create tab after **Create another like this** on a saved picture. The boxes and the side panel hold
that picture’s prompt and settings, its seed too, so **Generate** would give the same picture. Then a LoRA was taken from
the find box (7), so **Generate** would now draw it with that LoRA. The LoRAs in the guide’s pictures are made up.
"Saltmere watercolour" is its own name, given in Models, with the file name small under it, and the star makes it a
favorite. Under the find box are the group "Detail", shut, and "All", where "Made for Pony" marks a LoRA made for
another family than this checkpoint’s.

### While it draws

![A picture being drawn](img/images/images-drawing.png)

The picture shows as it forms (1), the line beside the buttons says how far it has come (2), and **Cancel** (3) stops
it. Pictures already finished in the same run stay. When a chat model is in memory and the graphics card has no room
for both, DOG.ai sets the chat model aside while it draws. It comes back with your next message.

### A finished picture

![A finished picture and what can be done with it](img/images/images-drawn.png)

Each picture goes into the strip (1), and you can click one to see it again. Under the picture are its facts (its try
number, size, seed, sampler and how long it took), and:

2. **Save** saves it inside DOG.ai, under **Saved pictures**. Pictures you don’t save are gone when DOG.ai closes.
3. **Reuse settings** puts that picture's prompt, checkpoint and settings back, seed included.
4. **Upscale…** makes a larger picture from it (see below).
5. **Animate…** starts a short video clip from it (see [Video](video.md)). It shows only when a video model is
   installed.
6. **Export…** saves it as a WebP picture.

## The helpers

### Write for me

![Write for me, with a sentence typed](img/images/prompt-helper.png)

**From words** (1): describe the picture in a sentence (3) and press **Write** (4). The chat model writes tags for
this checkpoint. DOG.ai looks each one up in its tag list and keeps them to the rating in **Settings** › **Pictures**.
It adds no quality words. Read what it wrote, then press **Add after the prompt** or **Replace the prompt**. Nothing
reaches the boxes until you do.

**From a picture** (2): the chat model looks at a picture and writes a prompt for one like it. Press **Use the picture
shown** for the picture on the Create tab, or **Choose a file…**. A saved picture has **Write a prompt from this…** in its
large view. This requires a chat model that can see pictures ("Sees pictures" in [Models](models.md)).

Both use the chat model in memory, or the default for General if none is.

### Check tags

![Check tags on a prompt with a few slips](img/images/tag-check.png)

DOG.ai looks up each piece of the two boxes in its tag list, which a checkpoint of this kind was trained on. A piece
that looks like a slip gets **Change** (2), with the tag it probably meant ("sunsett → sunset"). A piece that isn’t a
tag gets **Take it out** (3), and DOG.ai says when only part of it is a tag ("only "ocean" is"). **Leave it** keeps a
piece as it is, and **Fix all** (1) presses every Change at once. Nothing changes unless you press.

### Saved prompts

**Saved prompts** keeps prompts you use again. **Save these as…** stores what’s in the two boxes under a name.
Each saved prompt has **Replace** (put it in the boxes in place of what you typed) and **Add** (after what you typed).
Its **⋯** menu has **Edit…**, **Delete…** and **Start with this**. A prompt marked that way fills the boxes whenever
DOG.ai starts. With none marked, they start with the checkpoint’s own quality words and negative prompt.

## Models that write words

Most checkpoints draw from tags and can't spell. A few picture models read sentences and can write words into the
picture: titles, signs, speech bubbles. When one is on this PC, **Checkpoint** lists it in a group called "Writes
words". DOG.ai offers Qwen-Image-2512 first, and Z-Image Turbo, Qwen Image 2.1 and two FLUX.2 klein models as optional
downloads (see [Models](models.md)).

When you pick one, the page changes:

- You write sentences, not tags, and **Check tags** is off. Put the words you want in the picture in double quotes,
  exactly as they should read: a sign that says "OPEN".
- The picture is one of the three shapes at the model's own size. There's no **Size**, **Hires fix**, VAE or clip
  skip, and no LoRAs. Your LoRAs and settings for checkpoints stay as you left them.
- **Upscale…** is off for these pictures, with the reason in the line beside it.
- These models fill the graphics card. DOG.ai sets the chat model aside while one draws, and it comes back with your
  next message. A picture takes a minute or two the first time, and DOG.ai says first if the card or the PC's memory
  is short.
- **Write for me…** writes sentences for them.

Models that write words aren't perfect. Look at the words before you save the picture.

## Text and bubbles

**Add text…** is under a picture in Images, in Saved pictures, and in the large view of a story or chat picture. It
opens **Text and bubbles**, where you put speech bubbles, thought bubbles, captions and sound effects on top of the
picture. The picture itself never changes. DOG.ai keeps the text beside it, and a picture you regenerate keeps its text.

- **Add…** adds a speech or thought bubble, a caption or a sound effect. **Add bubbles**, beside it, adds one bubble for
  each speaker in a story or chat picture.
- Drag a bubble to move it, a corner to resize it, and the dot to aim its tail. Type the words in the box, and choose
  the font, its size, bold and italic.
- **Find bubbles** finds blank bubbles that the picture model drew into the picture, and puts the words inside them.
- **Write the lines** fills in the empty bubbles of a story or chat picture. The chat model reads the passage and
  writes a short line for each speaker, short enough to fit the bubble. The line is a draft, so read it.
- **Save** keeps the text beside the picture.

**Export…** on a picture with text writes a PNG with the text on it, and **Export without text…** writes the clean
WebP. A story's **Web page** and **EPUB** exports include the text too.

To leave room for bubbles when you generate, use **Bubbles** under **Prompt** in Images: **None**, **Speech** or
**Thought** adds a tag such as "blank speech bubble" to a prompt of tags. It shows for checkpoints that read tags.
In a story or chat picture, you can tick lines from the passage under **Words in the picture** when the picture is
drawn by a model that writes words: up to two lines of at most twelve words each, and one sound effect, title or
sign you type.

## Saved pictures

**Saved pictures** shows every picture you saved, newest first. **Find by words in the prompt** and the two lists beside
it (**Every checkpoint**, **Every shape**) narrow it down. Click a picture to see it large, with its facts, its prompt
and its negative prompt:

![A saved picture](img/images/kept-picture.png)

1. **Create another like this** puts its prompt, checkpoint and settings back on the Create tab, seed included.
2. **Write a prompt from this…** opens Write for me with this picture.
3. **Upscale…** makes a larger copy (see below).
4. **Animate…** starts a video clip from it.
5. **Export…** saves it as a WebP picture.

**Remove** deletes it from DOG.ai, and you can’t bring it back. The arrows at the bottom right go to the next and the
previous picture. Saved pictures are inside DOG.ai and are locked with the rest when the lock is on (see
[Privacy and backups](privacy-and-backups.md)). A picture leaves only through **Export…**.

## Upscale

![Upscale, from a saved picture](img/images/upscale.png)

**Upscale…** makes a larger picture beside the original, which stays as it is. There are two ways to do it:

1. **Regenerate larger:** DOG.ai draws the picture again from its seed, with its own checkpoint and settings, enlarges it
   and refines the enlarged picture. It adds detail, and small things can change. Choose the size under **Size**
   (3).
2. **Enlarge only:** an upscaler file makes the picture larger as it is. Nothing is drawn again, so nothing in it
   changes. It requires an upscaler (an ESRGAN `.safetensors` file) at the top of the upscalers folder.
   **Models › Get models › Pictures** has one to download (Real-ESRGAN x4plus).

**Upscale** (4) starts it. On the Create tab the larger picture goes into the strip; from Saved pictures it is shown in
the dialog, with **Save** and **Discard**.

## Pictures in chats and stories

**Illustrate** under a reply or a story passage, and **Generate picture** in a character's editor, draw with the
picture maker. There the chat model plans the picture from what is written, from what each character’s card says
about them (how they are built, how tall, what they are when not human) and from the people’s **Looks** (see
[Characters](characters.md)). DOG.ai builds the prompt from that plan, and the picture model draws it. A person’s
**Looks** go in first, exactly as you wrote them. The plan may add a few lasting features their card describes that
the **Looks** don’t say (never another hair or eye color). Here it is opened with **Regenerate picture** on a story's
picture:

![The picture maker, holding the picture in use](img/images/picture-maker.png)

1. **Generate** plans and draws; once there is a picture it says **New idea** (a new plan).
2. **Try again** draws the same plan with a new seed, without asking the chat model again.
3. **Larger** draws the picture shown at a larger size.
4. **Edit and regenerate** lets you change the prompt, the quality, the shape and the LoRAs the picture has (each
   under the name you gave it). It draws with the same seed.
5. **Use this picture** puts the picture where it belongs.

**Checkpoint**, **Quality**, **Size** and **Shape** at the top apply to the next picture; **Prompt and settings** shows
the prompt. **Checkpoint** starts on the one Settings › Pictures names. If you pick another, every picture maker you open
afterwards starts on it until DOG.ai closes or is locked, while Settings keeps its own (the line under it says so).
**New idea** plans again for it, because a checkpoint that reads sentences gets another plan than one that reads tags.
**Try again**, **Larger** and **Edit and regenerate** keep the checkpoint the picture was drawn with, which its line
names. Tries stay in memory only until you use one.

## Settings › Pictures

![Settings, Pictures](img/images/settings-pictures.png)

**Checkpoint** is the one the picture maker starts on. It’s also the Pictures default in [Models](models.md).

1. **Default quality:** Draft, Standard or Fine. You can draw each picture again at another quality.
2. **Default size:** Small (faster, and leaves more room for the chat model) or Normal. It is also where the
   Images section's size starts.
3. **Rating:** General, Sensitive, Questionable or Explicit. The chat model plans to it, and DOG.ai
   adds the checkpoint’s word for it. The words for the ratings above it go into the negative prompt. Checkpoints don’t
   always obey. The Images section sends your prompt as you typed it, without rating words.
4. **Review the prompt first:** the picture maker shows you the planned prompt, and the place and light it
   chose, before it draws, so you can change them.

[Back to the contents](README.md)
