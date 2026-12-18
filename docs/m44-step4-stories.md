# M44 step 4: Stories, before and after

Covers the story page, its thread, the Story bible editor and the branch map. Some cells are fragments of a line of markup.

**Left as they are:**
- Labels, and everything sent to a model: the story rules, the cast text, the choices form and the bible draft.
- Every help line, empty state and error. They already read plainly: the branch map and state hints, "Write one with the model, or play one as an adventure.", the story plan errors, and the editor's field hints.

**What changes:** tooltips only (11 rows), shortened to fragments or dropped where the label says it all (row 4). Rows 3 and 5 also drop "kept", since nothing is saved or kept there.

| # | Kind | Where | Before | After |
|---|---|---|---|---|
| 1 | Tooltip | StoryThread.razor | A 20-sided dice decided how this went | Decided by a 20-sided dice |
| 2 | Tooltip | StoryThread.razor | Open the picture large | Open larger |
| 3 | Tooltip | StoryThread.razor | Write this passage again. The earlier version is kept. | Write it again. The old version stays. |
| 4 | Tooltip | StoryThread.razor | Carry on writing this passage | *(no tooltip)* |
| 5 | Tooltip | StoryThread.razor | "Go back to this moment and choose again. The path you took stays on the map." : "Go back to here and write on from this point. What follows is kept as another version." | "Go back and choose again. The map keeps your path." : "Write on from here. What follows stays as another version." |
| 6 | Tooltip | StoryThread.razor | This could go wrong: a dice roll decides | A dice roll decides |
| 7 | Tooltip | Story.razor | Roll a 20-sided dice to decide how this action turns out | Roll a 20-sided dice for the outcome |
| 8 | Tooltip | Story.razor | The premise, cast, world and style the model follows, and this story's settings | Premise, cast, world, style and settings |
| 9 | Tooltip | Story.razor | Every path taken so far. Go back to any point. | Every path so far |
| 10 | Tooltip | Story.razor | An e-book for e-readers and reading apps | For e-readers and reading apps |
| 11 | Tooltip | StoryEditor.razor | "Tick to play this character yourself. Unticked, the narrator plays them." : "Tick if the story is told about this character." | "Play this character yourself" : "The story is about this character" |
