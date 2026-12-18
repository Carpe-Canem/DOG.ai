<!-- covers: story, story/new -->
<!-- sources: src/DogAI.UI/Pages/{Story,StoryEditor}.razor, src/DogAI.UI/Components/Stories/**, src/DogAI.Core/Stories/** -->
# Stories

**Story** is for longer fiction with the model. There are two kinds:

- **Interactive adventure:** you're the main character. The model narrates, then offers choices. Pick one or type
  your own. Every path stays on a map.
- **Written story:** you're the author. The model writes passage by passage along your outline. You steer each one
  and rewrite any part.

## Start a story

**New story** at the top of the list opens the story bible: what the model follows for every passage.

![A new story](img/stories/story-new.png)

Choose the kind at the top. **Draft the story bible** fills in the tabs from a sentence or two of yours, using the
model in memory. Read them through and change what you like, or fill them in yourself (1):

- **Basics:** the title, the premise (who, what they want, what stands in the way), genre, tone, point of view and
  tense.
- **Cast:** character cards from your [Characters](characters.md) list, which the model gets with every passage, and
  the people of the story in your own words. In an adventure, one card can be the one you play. A card stays linked,
  so editing it later changes the story too.
- **World and style:** the setting, and how the prose should read.
- **Adventure rules** (adventures) track location, things carried, stats and facts, and decide risky actions with a
  20-sided dice. **Outline** (written stories) lists the chapters, in order.

**Create story** saves it. A character's page has **Start a story**, and a character chat has **Turn into a story**,
which starts an adventure that carries on from the chat. The chat itself doesn't change.

## Play an adventure

An adventure starts with **Begin the story**. After each passage the model offers choices (1). Click one, or type what
you do in the box and press **Do it**. A choice marked **Dice roll** could go wrong. A dice decides, and the narrator
follows the result. **Other choices** asks for new ones.

![An adventure: a passage with its picture, the choices, and what the story keeps track of](img/stories/adventure.png)

**State** (2) is what the story keeps track of: where you are, what you carry, stats and facts. The model updates it
after each passage, and you can correct it. DOG.ai sends it with each of your actions.

Under each passage:

- **Rewrite** writes the passage again. The earlier version stays.
- **Continue** carries on the last passage, and **Edit** changes its text.
- **Illustrate** draws a picture of the passage, shown above it (here, the cliffs). **Regenerate picture** draws
  another. It requires the picture model (see [Images](images.md)).
- **Go back to here** returns to an earlier moment so you can choose again. The path you took stays on the map.

**Branch map** in the side panel shows every path the story has taken. The highlighted line is the branch you're
reading. Click any point to go to it.

![The branch map](img/stories/branch-map.png)

## Write a story

A written story moves along its outline. Press **Write next** (3) for the next passage. If you like, say in the box
what should happen in it first. **Next passage goes in** chooses the chapter, and each chapter starts with its
heading (1). **Outline** in the side panel (2) shows where the story stands.

![A written story two chapters in](img/stories/written-story.png)

Select some text in a passage and a bar offers **Rewrite**, **Expand**, **Shorten**, **Change tone…** and
**Other…**. The model writes a replacement for that part only, and nothing changes until you press **Use this**.

## Everything else in the side panel

- **Story bible** opens the bible again to change it.
- **Style** is how freely the model writes, as in [General](general-chat.md).
- **Memory** summarizes earlier passages when the story outgrows what the model can see at once. **Recall earlier
  passages** also finds earlier passages that matter to what happens next.
- **Reference documents** gives the story files to draw on, such as notes about its world (see
  [Documents](documents.md)).
- **Export** writes the branch on screen as **Markdown**, a **Web page** or an **EPUB** e-book. The last two include
  the pictures.
- **This story** renames or deletes it.

[Back to the contents](README.md)
