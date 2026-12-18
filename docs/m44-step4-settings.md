# M44 step 4: Settings, before and after

Covers the Settings page and its categories except Privacy (its own table next): Chats and stories, Reading, Windows, Backup, About, and **Settings › Pictures** and **Settings › Voice**. Some cells are fragments of a longer string.

**Left as they are:** everything not listed. Settings already reads plainly: its labels, the thinking-level blurbs, the rating and size blurbs, the Windows and Backup help lines, the Voice lines reworded in step 3, and the search box. Settings has no tooltips to shorten beyond the one in row 2. Row 3 follows **Regenerate**.

| # | Kind | Where | Before | After |
|---|---|---|---|---|
| 1 | Help / ⓘ | Settings.razor | With a limit, DOG.ai cuts the thinking at the limit and the model goes on to its answer, and the reply says so in small type. With no limit, they may plan as long as they like. That’s slower, and a long think can fill the whole context and leave no answer at all (the reply says so). | With a limit, DOG.ai cuts the thinking there, the model moves on to its answer, and the reply says so in small type. With no limit, they plan as long as they like. That’s slower, and a long think can fill the whole context and leave no room for an answer (the reply says so). |
| 2 | Help / ⓘ | Settings.razor | Holding Ctrl and turning the mouse wheel changes it as well. Each PC keeps its own size, so a backup restored on another PC doesn’t change it there. | Ctrl and the mouse wheel change it too. Each PC keeps its own size, so restoring a backup on another PC leaves it alone. |
| 3 | Help / ⓘ | PictureSettings.razor | redraws a picture from its seed with more detail | regenerates a picture from its seed with more detail |
| 4 | Help / ⓘ | PictureLevels.cs | Enlarged and refined: slower, and small details can change. | Enlarged and refined. It’s slower, and small details can change. |
