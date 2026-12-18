<!-- covers: general/documents -->
<!-- sources: src/DogAI.UI/Pages/Documents.razor, src/DogAI.UI/Components/Documents/**, src/DogAI.Core/Documents/** -->
# Documents

A chat can answer from your own files: manuals, notes, a story's world. DOG.ai splits each file into passages of a few
hundred words. When you send a message, it sends the passages closest to it along with it. A General chat says which
passages it used, as [1], [2]. Character chats and stories use them as background. Nothing leaves this PC.

This requires a **document search model**, a small model that turns each passage into numbers that capture its meaning,
just once. Get one in **Models** › **Get models** › **Recommended** (see [Models](models.md)). Until you do, the
**Documents** panel says so.

## Files for one chat

Open **Documents** in a chat's side panel and press **Add files…**. You can add PDF, Word (`.docx`), markdown, text
and code files. DOG.ai copies their text, so you can move or delete the files afterwards. These files belong to that
chat alone and go when you delete it.

## Collections

A **collection** is a set of files that any chat or story can search. **Document collections** at the top of
General's chat list opens them, and **New collection** makes one.

![A collection with one file, and a search tried in it](img/documents/collection.png)

1. **Add files…** adds files to the collection. DOG.ai indexes each one in the background, and its line says when
   it's ready and how many passages it has. **Remove** takes it out.
2. The files in the collection.
3. **Try a search** shows which passages a question would find, closest first. That's what a chat would get.

The side panel says whether the document search model is in memory. It loads when a search or a new file needs it,
and leaves memory after two minutes unused. **Delete collection** deletes the collection and its passages. The
original files on your PC aren't touched.

## Ask with a collection

In a chat's side panel, open **Documents** (2) and tick the collections the chat should search under **Collections to
search**. Stories and character chats have the same panel, called **Reference documents**.

![A chat that searches the Saltmere visitor notes, with its sources under the reply](img/documents/chat-documents.png)

The reply marks what it took from the files with numbers, and lists them under **Sources** (1). Click a number or a
source to see the passage in its file:

![A passage, highlighted in its file](img/documents/passage.png)

**Copy passage** copies it. If the original file moved or was deleted, DOG.ai still has its text, and says so.

[Back to the contents](README.md)
