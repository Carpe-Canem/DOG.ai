<!-- covers: characters, characters/new, characters/group/new, characters/personas -->
<!-- sources: src/DogAI.UI/Pages/{Characters,CharacterEditor,GroupChat,Personas,LoreEditor}.razor, src/DogAI.UI/Components/Characters/**, src/DogAI.UI/Components/Images/{LooksBox,PictureMaker,MessagePictures,PictureSave}.razor, src/DogAI.Core/Characters/** -->
# Characters and group chats

**Characters** is for chatting with characters: people, creatures or anything else the model plays, each described on
a card. Several of them can share one chat. You join in as a **persona**, a short description of who you are.

## A character

The list on the left holds your characters, your group chats and **Your personas**. **New** makes a character.
**Import** reads a character card, either a `.png` with the card inside or a `.json`, like the ones shared for other
character-chat apps. Click a character to see its page:

![Biscuit's page](img/characters/character-page.png)

1. **New chat** starts a chat with the character.
2. **Start a story** starts a [story](stories.md) with the character in it.
3. **Edit** opens the card.
4. **Lore** holds facts the model is told only when they come up (below).
5. The character's chats, newest first.

**Export card** writes the character as a `.png` picture with the card inside, which other apps can import. **Export
JSON** writes the card alone. **Delete** asks first, and says how many chats go with it.

## The card

![Editing Biscuit's card](img/characters/character-editor.png)

The card is in five parts (1):

- **Basics:** the name, tags and the picture. **Generate picture** (2) draws a portrait with the picture model (see
  [Images](images.md)). **Change** (**Add picture** on a new card) takes a picture file, **Crop** chooses the part
  shown in lists and chats, and **Animate…** makes a short clip of it (see [Video](video.md)).
- **Personality and scenario:** **Description** is who the character is, and the most important part. **Personality**
  adds how they act, and **Scenario** sets where and when the chat takes place.
- **Messages:** the **First message** the character opens a chat with, **Other greetings** you can choose between with
  the arrows, greetings for group chats only, and **Example dialogue** that shows how the character talks.
- **Looks and voice:** the words that go into every picture of the character, a **Character LoRA** if you have one
  trained on it, and the voice that reads its replies aloud. You pick the LoRA with the same find box as in Images,
  and it shows when there are LoRAs in the loras folder.
- **Advanced:** instructions that replace or follow DOG.ai's own, and the creator's notes, which are never sent to the
  model.

Write `{{char}}` for the character's name and `{{user}}` for yours. DOG.ai fills them in during the chat. **Save** (3)
keeps the card, and the line beside it says how much of the model's context the card takes in every reply. A new
card has **Draft the card** at the top. Write a sentence or two about the character, and the model in memory fills in
the parts for you to change.

## Lore

Lore is facts about the character's world. The model gets one only when one of its keywords comes up in the latest
messages, so a long list costs nothing until it's needed. Open it with **Lore** on the character's page.

![Biscuit's lore, with one entry open](img/characters/lore.png)

Each entry (1) has a **Name** (for you), **Keywords**, and the **Text** the model is given. **Always included** sends
it with every reply, keywords or not. **Needs a second keyword** fires only when a word from a second set comes up
too. **Add an entry** adds one, **Import lore…** reads a lorebook file, and **Save lore** saves your changes. Lore that
comes with an imported card stays with it.

## Chatting

![A chat with Mara, with a picture on her last reply and the memory open](img/characters/character-chat.png)

A chat works as in [General](general-chat.md). **Edit**, **Regenerate** and **Continue** are under each message, and
nothing is overwritten. The arrows under the last reply (2) flip through its versions, and the right arrow past the
newest writes another one. What a character says out loud and what it does are in different colors. You can turn
that off in **Settings** › **Chats and stories**.

- **Write my reply** beside **Send** has the model write your next message in the box. You can change it before
  sending.
- **Illustrate** under a reply draws a picture of that moment with the characters' looks (1). Click the picture to see
  it large, and **Regenerate picture** draws another. Drawing requires the picture model (see [Images](images.md)).
  The picture maker's **Checkpoint** list draws the next picture with another checkpoint until DOG.ai closes or locks.
- **Memory** (3): when a chat grows past what the model can see at once, DOG.ai summarizes the older messages and
  sends the summary instead of them. The summary shows here, and you can correct it. **Clear summary** throws it away.
  **Recall older messages** also finds older messages that matter to the newest one and sends them along.
- **You are** at the top of the side panel is the persona you play in this chat. **Author's note** is a short
  reminder placed near the end of what the model reads, such as "it's raining". **This chat** renames or deletes the
  chat, and **Turn into a story** carries it on as an [adventure](stories.md).

## Personas

**Your personas** is who you are in character chats. The character sees your persona's name and description.

![Your personas, with Sam open](img/characters/personas.png)

**Use for new chats** makes one the persona every new chat starts with. Any chat can change it under **You are**.
**Looks** are your words in pictures, just as a character's are. **From description** writes them from your
description, and **From portrait** from your picture. **Your LoRA**, under them, is a LoRA trained on how you look,
if you have one. You pick it with the same find box as in Images.

Changes you haven't saved wait for you while DOG.ai is open, in a card, in lore and in your personas. Go to Settings
or to another character and back, and they're still there, with a note and **Discard them**. Each persona keeps its
own, and one with changes waiting says **Unsaved changes** in the list. DOG.ai never writes them anywhere. Closing or
locking DOG.ai lets them go.

## Group chats

A group chat has several characters in one scene. **New group** in the list starts one. Tick two or more characters
(1) in the order they should speak, and choose who answers when you write (2).

![A new group chat with both characters ticked](img/characters/group-new.png)

- **Natural:** whoever your message names answers. If you name nobody, whoever has been quiet longest answers.
- **Everyone in turn:** every member who isn't muted answers once, in order.
- **You choose:** nobody answers on their own.

![The group chat, with its members and turn order](img/characters/group-chat.png)

In the chat, **Members** (1) changes the order with the arrows, **Mute**s a member (they speak only when picked), or
takes one out with ×. What they already said stays. **Turn order** (2) changes how answers are chosen. The row above
the message box (3) has a member speak now, or **Anyone** for the next in turn.

[Back to the contents](README.md)
