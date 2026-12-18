# M44 step 4: Documents, before and after

Covers the Documents page, a chat's Documents panel, the search model panel and the passage viewer. Some cells are fragments of a longer string.

**Left as they are:** labels, the passages and instructions sent to a model, and every line that already reads plainly (the empty states, the file-type hint, the search-model warning, the extraction errors other than row 7). Documents has no tooltips of its own to shorten.

**Also changes:** rows 3 and 4 say "Create" where they said "Make", to match **New collection** and the other new labels.

| # | Kind | Where | Before | After |
|---|---|---|---|---|
| 1 | Help / ⓘ | PassageViewer.razor | The original file has moved or been deleted, but DOG.ai keeps its text. | The original file moved or was deleted. DOG.ai still has its text. |
| 2 | Help / ⓘ | SearchModelPanel.razor | The search model loads when a search or a new document needs it. It runs beside the chat model and takes some graphics memory. It makes room at once for a chat model or a picture, except while it’s indexing or searching. | It loads when a search or a new document needs it, and runs beside the chat model using some graphics memory. It steps aside at once for a chat model or a picture, unless it’s indexing or searching. |
| 3 | Help / ⓘ | DocumentsPanel.razor | "Make a collection" | "Create a collection" |
| 4 | Help / ⓘ | Documents.razor | Make one here, then tick it under | Create one here, then tick it under |
| 5 | Help / ⓘ | Documents.razor | DOG.ai cuts each file into passages of a few hundred words. The document search model turns each passage, once, into numbers that capture its meaning. | DOG.ai splits each file into passages of a few hundred words. The document search model turns each one into numbers that capture its meaning, just once. |
| 6 | Help / ⓘ | Documents.razor | When you send a message, the passages closest to it in meaning, or sharing its rare words, are sent to the model with your message. General chats cite them as [1], [2]. Press a number to see the passage in its file. | When you send a message, DOG.ai sends the passages closest to it in meaning, or sharing its rare words, along with it. General chats cite them as [1], [2]. Press a number to see the passage in its file. |
| 7 | Error | TextExtractor.cs | This PDF has no text in it. It’s probably scanned pages (pictures of text), which DOG.ai can’t read. | This PDF has no text. It’s probably scanned pages, which DOG.ai can’t read. |
