<!-- covers: general, general/library -->
<!-- sources: src/DogAI.UI/Pages/{General,Library}.razor, src/DogAI.UI/Components/Chat/**, src/DogAI.UI/Components/{MarkdownView,MessageView,ModelPicker}.razor, src/DogAI.UI/Components/Library/{AssistantPanel,PromptPicker}.razor, src/DogAI.Core/Chat/**, src/DogAI.Core/Library/** -->
# General chat

**General** is the place for questions, code and writing. It answers with the model in memory. Everything you type and
everything it writes stays on this PC.

## Ask a question

Type in the box at the bottom and press Enter. Shift+Enter starts a new line. Your conversations are listed on the
left, newest first. **New chat** (1) starts another.

![A General chat whose reply has a second version](img/general-chat/chat.png)

Under each message are its actions:

- **Copy** puts the text on the clipboard. **Read aloud** speaks it (see [Voice](voice.md)).
- **Edit** changes a message. Edit your question and press **Save and ask again**, and the model answers the new
  wording. Edit a reply to correct it.
- **Regenerate** writes the reply again. Nothing is overwritten, here or by **Edit**. The arrows under a message (2)
  show which version you're reading ("2 of 2") and switch between them.
- **Continue** picks up a reply that stopped short.
- **Illustrate** draws a picture of a moment in the reply (see [Images](images.md)).
- **Prompt** shows exactly what the model was sent for that reply. It's there on replies written on this PC.

The box at the bottom (3) has buttons for a picture, a saved prompt, and reading replies aloud as they're written.
While a reply is being written, the box shows **Stop**. Code in a reply comes in a colored block with its own **Copy**
button, and formulas are drawn as formulas.

The side panel on the right is for this chat only:

- **Style** (4) sets how freely the model writes. **Precise** suits code and facts, **Balanced** is the default,
  **Creative** suits brainstorming and prose, and **Wild** is for surprises. **Edit styles…** changes them or makes
  your own.
- **Instructions** (5) are standing orders for this chat, such as "answer in French" or "keep it short".
- **Assistant** and **Documents** are below.

The model button at the top right shows which model is in memory and loads another. You choose the model General
starts with in **Models** › **Installed** › **Chat models** (see [Models](models.md)).

## Folders, pins and names

Open **This chat** at the bottom of the side panel (2) to rename the chat, **Pin** it, **Export markdown**, put it in a
**Folder**, or **Delete chat**. To make a folder, choose **New folder…** in the list of folders.

![This chat, open, for a chat in the Kitchen folder](img/general-chat/this-chat.png)

Pinned chats sit at the top of the list. A click folds a folder (1) open or shut, and its **⋯** button renames or
deletes it. Deleting a folder keeps its chats. They move back to the main list.

## Ask about a picture

When the model in memory can see pictures, the box has a picture button (3). Press it to choose up to four pictures,
paste one, or drag files onto the box. They wait above the box until you send, and you can take any of them out.
The picture goes with your question (1).

![A question about a picture, with the model's thinking opened](img/general-chat/picture-question.png)

DOG.ai turns each picture into a plain JPEG of at most 1,024 pixels before saving it, and keeps nothing else from the
file. A model that can't see pictures shows no picture button. **Models** marks the ones that can with "Sees pictures"
(see [Models](models.md)).

Some models think before they answer. Their thinking is folded away under **Thinking** (2). Click it to read it.
While a model is still thinking, **Answer now** beside **Stop** ends the thinking and has it answer. You set how long
a model may think in **Settings** › **Chats and stories** (see [Settings](settings-and-help.md)).

## Assistants

An **assistant** is a way to start a chat: standing instructions, a style, and a model if you want one. Choose one
under **Assistant** in a chat's side panel, and DOG.ai copies its instructions and style into that chat. DOG.ai comes
with three (Coder, Editor, Tutor). You can change them or make your own in **Assistants and prompts** at the top of the
chat list:

![Assistants and prompts, with the Coder assistant open](img/general-chat/assistants.png)

**Model** is optional. If you start a chat with an assistant that prefers another model, the side panel offers to
swap to it. DOG.ai never swaps without asking.

## Saved prompts

A **prompt** is wording you use again, with blanks you fill in each time. Write a blank as `[[name]]`, or
`[[name|a default]]` to start it with a suggestion. You make prompts under **Prompts** in **Assistants and prompts**.
Changes you haven't saved wait while DOG.ai is open. Each assistant and prompt keeps its own, and one with changes
waiting says **Unsaved changes** in the list. Open it again to see them, with **Discard them**.

In any chat, press the book button beside the message box (**Use a saved prompt**) and pick one. Fill in its blanks and
press **Use this prompt**. The finished text goes into the message box, so you can read it before sending.

![A saved prompt's blanks](img/general-chat/prompt-picker.png)

## Ask about your own files

**Documents** in the side panel lets a chat answer from files you give it, and cite them. That has its own page:
[Documents](documents.md).

[Back to the contents](README.md)
