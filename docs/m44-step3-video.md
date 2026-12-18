# M44 step 3: Video, before and after

Same rules as the Images table: hover titles are fragments of at most 8 words or go where the label says it all (*no title*); help lines keep full sentences, looser. Some cells are fragments of a longer string. Left as they are: the queue's lock line (your own words), the refusals that name a place and a fact, the sound lines, `VideoLoras` and `VideoEstimate`'s memory sentences, and everything sent to a model. The Models side of video (Get models and Installed › Video, the LTX copy) is in the Models table.

| # | Kind | Where | Before | After |
|---|---|---|---|---|
| 1 | Hover title | KeptVideos.razor | Save this video as a WebM file | Export as WebM |
| 2 | Hover title | KeptVideos.razor | Remove it from DOG.ai. This can’t be undone. | Can’t be undone |
| 3 | Hover title | KeptVideos.razor | The newer video" aria-label | Newer" aria-label |
| 4 | Hover title | KeptVideos.razor | The older video" aria-label | Older" aria-label |
| 5 | Hover title | KeptVideos.razor | Start a new clip from this video’s last frame, with its sentence for you to change | Starts from its last frame |
| 6 | Hover title | VideoMake.razor | Start the next clip from this clip’s last frame, with the same sentence for you to change | Starts from its last frame |
| 7 | Hover title | VideoMake.razor | Save in DOG.ai | *(no title)* |
| 8 | Hover title | VideoMake.razor | Already saved | *(no title)* |
| 9 | Hover title | VideoMake.razor | Make the next clip from this clip’s seed. With the same sentence and settings, it’s the same clip. | Reuses this clip’s seed |
| 10 | Hover title | VideoMake.razor | Save this joined video as one WebM file" : "Save this clip as a WebM file | Export as one WebM file" : "Export as WebM |
| 11 | Hover title | VideoMake.razor | Make clips from the sentence alone | Use the sentence alone |
| 12 | Hover title | VideoMake.razor | Open a picture file ({ComposerPictures.Kinds}) for the clip to begin with | Open a picture file ({ComposerPictures.Kinds}) |
| 13 | Hover title | VideoMake.razor | Put this sentence, first frame, model and settings in the queue | Adds this clip to the queue |
| 14 | Hover title | VideoMake.razor | How many clips of it the queue makes | Clips to make |
| 15 | Hover title | VideoQueuePanel.razor | How many clips of it") | Clips to make") |
| 16 | Hover title | VideoMake.razor | The video model DOG.ai makes clips with here | *(no title)* |
| 17 | Hover title | VideoMake.razor | How long the video is | *(no title)* |
| 18 | Hover title | VideoMake.razor | Stop using every LoRA | *(no title)* |
| 19 | Hover title | VideoMake.razor | Stop using it | Remove |
| 20 | Hover title | VideoMake.razor | How strongly it’s used | Strength |
| 21 | Hover title | VideoMake.razor | The strength in its settings in Models | Use the strength from its settings |
| 22 | Hover title | VideoQueuePanel.razor | Being made"> | > |
| 23 | Hover title | VideoQueuePanel.razor | Make it earlier | Move up |
| 24 | Hover title | VideoQueuePanel.razor | Make it later | Move down |
| 25 | Hover title | VideoQueuePanel.razor | Take it out of the queue | Remove |
| 26 | Hover title | VideoQueuePanel.razor | The queue pauses when this clip is done. Press again to go on after all." : "Let this clip finish, then pause the queue | Pauses after this clip. Press again to undo." : "Finish this clip, then pause |
| 27 | Hover title | VideoQueuePanel.razor | Stop this clip now. Start queue goes on with it. | Stops this clip. Start queue resumes it. |
| 28 | Hover title | VideoQueuePanel.razor | : "Make the queue's clips one after another") | : null) |
| 29 | Hover title | VideoQueuePanel.razor | Take every entry out of the queue | *(no title)* |
| 30 | Hover title | VideoWriterBox.razor | In place of the sentence in the box | *(no title)* |
| 31 | Help / ⓘ | VideoWriterBox.razor | It replaces the sentence in the box. | Replaces the sentence in the box. |
| 32 | Hover title | VideoWriter.cs | The chat model writes the sentence, from a few words of yours or from the first frame | Writes the sentence from a few words or the first frame |
| 33 | Hover title | VideoSession.cs | This video is {ClipsJoined(parts)}. Its last clip’s {what} go to the Create tab with a new seed, and Generate makes a clip like its last one (Same seed under Seed takes its own) | The last clip’s {what} go to Create with a new seed |
| 34 | Hover title | VideoSession.cs | The {what} go to the Create tab with a new seed. Generate makes another clip like it (Same seed under Seed takes its own) | The {what} go to Create with a new seed |
| 35 | Hover title | VideoSession.cs | Put this clip and the clip before into one video, as a new clip beside them. The two stay as they are. | Makes a new clip from both. The originals stay |
| 36 | Help / ⓘ | VideoSession.cs | Saved videos stay in DOG.ai, locked with the rest of your data. Only **Export** takes one out. | Saved videos stay in DOG.ai, locked with your other data. **Export** takes one out. |
| 37 | Help / ⓘ | VideoSession.cs | No saved videos yet. Clips you save on the **Create** tab show here. | No saved videos yet. Save one on the **Create** tab and it shows up here. |
| 38 | Help / ⓘ | VideoSession.cs | The next clip will start from {frame.From}. Change the sentence below to say what happens next, then press **Generate**. | The next clip starts from {frame.From}. Change the sentence to say what happens next, then press **Generate**. |
| 39 | Help / ⓘ | VideoSession.cs | The clip will start from {frame.From}. Say below what moves, then press **Generate**. | The clip starts from {frame.From}. Say below what moves, then press **Generate**. |
| 40 | Help / ⓘ | VideoSession.cs | DOG.ai sets the chat model aside while a clip is made, and it comes back with your next message. Clips aren’t saved until you press **Save**. Saved clips stay in DOG.ai, locked with the rest of your data when the lock is on. | DOG.ai sets the chat model aside while a clip is made. It comes back with your next message. Clips aren’t saved until you press **Save**. Saved clips stay in DOG.ai, locked with your other data when the lock is on. |
| 41 | Help / ⓘ | VideoSession.cs | DOG.ai’s own picture sizes, so a picture drawn in **Images** can start a clip without being cut. | DOG.ai’s own picture sizes, so a picture from **Images** can start a clip without being cut. |
| 42 | Help / ⓘ | VideoSession.cs | Its frames show here every few steps while it is drawn. | Its frames show here every few steps. |
| 43 | Help / ⓘ | VideoQueue.cs | **Cancel clip** pauses the queue, and so does leaving the **Video** page. **Start queue** then goes on with that clip. **Stop after this clip** lets it finish first. Pressing **Generate** while the queue waits pauses it until that clip is done. A clip that’s refused or fails is marked, and the queue goes on. | **Cancel clip** pauses the queue, and so does leaving the **Video** page. **Start queue** then resumes that clip. **Stop after this clip** lets it finish first. If you press **Generate** while the queue waits, the queue pauses until that clip is done. A clip that’s refused or fails is marked, and the queue goes on. |
