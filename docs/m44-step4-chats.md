# M44 step 4: Chats and characters, before and after

Covers General, Characters, group chats, the character editor, Lore, Personas, Assistants and prompts, and the shared chat pieces (composer, replies, Memory panel). Some cells are fragments of a longer string or of a line of markup (a `title="…"` shows without its attribute).

**Left as they are:**
- Labels, and everything sent to a model: the card builder, the role-play instruction, the summary instruction, the "write mine" directive.
- Help lines that already read plainly: the Memory states, the thinking notes, the "No answer" lines, the style editor's number hints, the Lore and Personas hints, Search, and the Library's empty state.
- Disabled-reason titles and error sentences that already say what happened and what to do.

**Rules applied:** tooltips are fragments of at most eight words. A tooltip goes where the label says it all (rows 9, 18, 23, 26, 31). The sentence-length tooltip in row 13 stays because it carries a requirement. Old verbs follow the new labels: "kept" becomes "saved" (row 38) and "draw" becomes "illustrate" (row 39).

| # | Kind | Where | Before | After |
|---|---|---|---|---|
| 1 | Tooltip | AnswerNowButton.razor | End the thinking and write the answer now | Stop thinking, write the answer |
| 2 | Tooltip | ChatComposer.razor | Hands-free: talk, then pause, and your message is sent. Click again to stop. | Hands-free: pause to send. Click to stop. |
| 3 | Tooltip | ChatComposer.razor | "Done talking: write it down" : "Talk instead of typing (or hold Ctrl+Space)" | "Stop and write it down" : "Talk instead of typing (Ctrl+Space)" |
| 4 | Tooltip | ChatComposer.razor | "Replies are read aloud as they’re written. Click to stop." : "Read replies aloud as they’re written" | "Reading replies aloud. Click to stop." : "Read replies aloud" |
| 5 | Tooltip | ChatComposer.razor | The model writes your next message here, for you to change before sending | Drafts your next message for you to edit |
| 6 | Tooltip | ChatComposer.razor | How much of the model's context window this chat is using | Context used by this chat |
| 7 | Tooltip | ComposerPictures.cs | Add pictures for the model to look at (you can also paste or drop them here) | Add pictures (or paste or drop them here) |
| 8 | Tooltip | ChatThread.razor | aria-label="Write another version" title="Write another version" | aria-label="Regenerate" title="Regenerate" |
| 9 | Tooltip | ChatThread.razor | Carry on writing this reply | *(no tooltip)* |
| 10 | Tooltip | ChatThread.razor | Open the picture large | Open larger |
| 11 | Tooltip | ChatThread.razor | The new version goes without this picture | Leave it out of the new version |
| 12 | Tooltip | ChatThread.razor | Keep this picture on the new version | Include it in the new version |
| 13 | Tooltip | MemoryPanel.razor | Older messages that no longer fit but match your newest one are sent with it. This uses the document search model. | Sends older messages that match your newest one. Requires the document search model. |
| 14 | Tooltip | MemoryPanel.razor | Write a fresh summary when one is next needed | Writes a new one when needed |
| 15 | Tooltip | CharacterList.razor | Import a character card (PNG or JSON) | Import a card (PNG or JSON) |
| 16 | Tooltip | CharacterList.razor | A chat with several characters at once | Chat with several characters |
| 17 | Tooltip | General.razor | Rename or delete this folder | Rename or delete |
| 18 | Tooltip | General.razor | Save this conversation as a markdown file | *(no tooltip)* |
| 19 | Tooltip | Characters.razor | The card stays linked, so the story follows changes to it. | The card stays linked. |
| 20 | Tooltip | Characters.razor | Facts about the world that are added to the prompt when their keywords come up | World facts, added when keywords come up |
| 21 | Tooltip | Characters.razor | A picture with the card inside, which other apps can import | A PNG other apps can import |
| 22 | Tooltip | Characters.razor | An adventure that carries on from this chat, with {_character.Name} linked. This chat stays as it is. | A story that carries on from this chat. The chat stays as it is. |
| 23 | Tooltip | CharacterEditor.razor | Plan and draw a picture of them with the picture engine | *(no tooltip)* |
| 24 | Tooltip | CharacterEditor.razor | Choose the part shown in lists and chats | Pick what lists and chats show |
| 25 | Tooltip | CharacterEditor.razor | How much of the model's context window the card takes in every reply | Context the card uses in each reply |
| 26 | Tooltip | Personas.razor | Plan and draw a picture of you with the picture engine | *(no tooltip)* |
| 27 | Tooltip | GroupChat.razor | Turn order picks someone: whoever was just named, else whoever has been quiet longest | The one just named, else the quietest |
| 28 | Tooltip | GroupChat.razor | "Let them answer on their own again" : "Let them speak only when picked" | "Let them answer again" : "Speak only when picked" |
| 29 | Tooltip | GroupChat.razor | A fresh chat with the same members | New chat, same members |
| 30 | Tooltip | LoreEditor.razor | An entry's own text can bring in other entries whose keywords it mentions | Entry text can trigger other entries |
| 31 | Tooltip | LoreEditor.razor | Only fire when one of the second keywords appears as well | *(no tooltip)* |
| 32 | Tooltip | LoreEditor.razor | When lore runs out of room, lower priority entries are left out first | Lowest priority is left out first |
| 33 | Tooltip | LoreEditor.razor | From a SillyTavern World Info file, or from another character card | From a World Info file or another card |
| 34 | Help / placeholder | RoleplayPanels.razor | Optional. Where the group is, what’s going on, or anything else every member should know. For this chat only. | Optional. Where the group is, or what’s going on. For this chat only. |
| 35 | Help / placeholder | RoleplayPanels.razor | Optional. DOG.ai adds this to the character’s card, for this chat only. | Optional. Added to the character’s card, for this chat only. |
| 36 | Help / placeholder | RoleplayPanels.razor | Optional. A short reminder, such as the mood or the weather. DOG.ai puts it near the end of the chat with every reply. | Optional. A short reminder, like the mood or the weather. Sent near the end of the chat with every reply. |
| 37 | Empty state | Characters.razor | No greeting: you start. | This character has no greeting, so you start. |
| 38 | Error | ChatService.cs | Pictures can’t be kept here. | Pictures can’t be saved here. |
| 39 | Help / placeholder | ChatPictures.cs | (at most {Illustrations.MaxPeople} people) to draw. | (at most {Illustrations.MaxPeople} people) to illustrate. |
| 40 | Help / placeholder | General.razor | Its chats are kept and move to the main list. | Its chats move to the main list. |
| 41 | Help / placeholder | ComposerPictures.cs | the rest kept for the reply) | the rest reserved for the reply) |
