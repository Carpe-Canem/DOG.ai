# M44 step 3: Images, before and after

Hover titles become fragments of at most 8 words, or go where the label says it all (*no title*). Help lines, ⓘ text and errors keep full sentences, looser and shorter. Some "before" and "after" cells are fragments of a longer string. Text sent to a model is not in this table. Left as they are: the labels, the refusals of `ImagesControls` and `SavedPicturePrompts`, the internal `Lettering` problems (never shown), and the short fragments in `PictureLevels`.

| # | Kind | Where | Before | After |
|---|---|---|---|---|
| 1 | Hover title | KeptPictures.razor | The chat model looks at this picture and writes a prompt for one like it (Write for me on the Create tab) | Write a prompt from this picture |
| 2 | Hover title | KeptPictures.razor | Put speech bubbles, captions and sound effects over this picture | *(no title)* |
| 3 | Hover title | MessagePictures.razor | Put speech bubbles, captions and sound effects over this picture | *(no title)* |
| 4 | Hover title | ImagesMake.razor | Put speech bubbles, captions and sound effects over this picture | *(no title)* |
| 5 | Hover title | KeptPictures.razor | Remove it from DOG.ai. This can’t be undone. | Can’t be undone |
| 6 | Hover title | KeptPictures.razor | The newer picture" aria-label="The newer picture | Newer" aria-label="The newer picture |
| 7 | Hover title | KeptPictures.razor | The older picture" aria-label="The older picture | Older" aria-label="The older picture |
| 8 | Hover title | KeptPictures.razor | Its checkpoint, prompts and settings go to the Create tab with a new seed (Same seed under Seed takes its own) | Prompt and settings go to Create, with a new seed |
| 9 | Hover title | ImagesMake.razor | Put this picture’s prompt, checkpoint and settings back, with a new seed (Same seed under Seed takes its own) | Prompt and settings back, with a new seed |
| 10 | Hover title | ImagesMake.razor | Save in DOG.ai | *(no title)* |
| 11 | Hover title | ImagesMake.razor | Already saved | *(no title)* |
| 12 | Hover title | ImagesMake.razor | Put in a saved prompt, or save what’s typed | Load or save a prompt |
| 13 | Hover title | ImagesMake.razor | The chat model turns a sentence into a prompt you can change | *(no title)* |
| 14 | Hover title | ImagesMake.razor | Look up every tag in the tag list. Nothing changes unless you accept it. | Checks every tag. Nothing changes unless you accept. |
| 15 | Hover title | ImagesMake.razor | The checkpoint DOG.ai draws with here | Checkpoint for this tab |
| 16 | Hover title | ImagesMake.razor | Sampler, steps and guidance as the model’s own settings say | The model’s own settings |
| 17 | Hover title | ImagesMake.razor | Sampler, steps, guidance, clip skip and VAE as the settings card says | The checkpoint card’s settings |
| 18 | Hover title | ImagesMake.razor | Stop using every LoRA | *(no title)* |
| 19 | Hover title | ImagesMake.razor | Stop using it | Remove |
| 20 | Hover title | ImagesMake.razor | How strongly it’s used | Strength |
| 21 | Hover title | ImagesMake.razor | The strength on its card in Models | Use the card’s strength |
| 22 | Hover title | ImagesMake.razor | Put {tag} at the end of the prompt" : "Take the bubble tags out of the prompt | Adds {tag} to the prompt" : "Removes the bubble tags |
| 23 | Hover title | PromptHelperBox.razor | Let this picture go | Forget this picture |
| 24 | Hover title | PromptHelperBox.razor | After what is in the prompt box, with a comma | *(no title)* |
| 25 | Hover title | PromptHelperBox.razor | In place of what is in the prompt box | Replaces what’s in the prompt box |
| 26 | Hover title | SavedPromptsBox.razor | The boxes start with this after DOG.ai starts | Fills the boxes when DOG.ai starts |
| 27 | Hover title | SavedPromptsBox.razor | Put this in the boxes in place of what is typed | Replaces what’s typed |
| 28 | Hover title | SavedPromptsBox.razor | Add this after what is typed, with a comma | Adds after what’s typed |
| 29 | Hover title | LetteringEditor.razor | Look for empty bubbles the picture drew, and use them | Uses empty bubbles the picture already has |
| 30 | Hover title | LetteringEditor.razor | Add a speech bubble for each speaker, along the top" : "Add a speech bubble along the top | One bubble per speaker, along the top" : "One bubble along the top |
| 31 | Hover title | LetteringEditor.razor | The chat model fills two bubbles from the {What} | Fills two bubbles from the {What} |
| 32 | Hover title | LetteringEditor.razor | Take every piece of lettering off this picture (Save to keep that) | Removes all text and bubbles until you save |
| 33 | Hover title | LooksBox.razor | The loaded chat model reads the description and writes the looks for you to change | *(no title)* |
| 34 | Hover title | UpscaleBox.razor | Save as a new picture | *(no title)* |
| 35 | Hover title | UpscaleBox.razor | Close without saving. Nothing was saved. | *(no title)* |
| 36 | Hover title | SeedRow.razor | This picture’s own seed. With nothing else changed, it draws the same picture. | Reuses this picture’s seed |
| 37 | Hover title | SeedRow.razor | DOG.ai picks a new seed at each Generate, for another take on the same prompt | A new random seed each time |
| 38 | Hover title | PictureMaker.razor | The next Generate or New idea uses this model until DOG.ai closes or is locked. Tries already made keep their own. | Used for new tries until DOG.ai closes or locks |
| 39 | Hover title | PictureMaker.razor | The chat model plans a picture from what’s written about them, then DOG.ai draws it | *(no title)* |
| 40 | Hover title | PictureMaker.razor | Generate the same prompt with a new seed, for another take side by side | Same prompt, new seed |
| 41 | Hover title | PictureMaker.razor | Generate the same picture larger from its seed. The layout stays and the detail grows. Small things can change. | Same picture, larger. Small details can change |
| 42 | Hover title | PictureMaker.razor | @ScreenNames.Plain(BubbleRoom.About) | Leaves empty bubbles for Add text… |
| 43 | Hover title | LoraFinder.cs | Find a LoRA by its name, its group or its trigger words. Enter takes the first one found. Escape empties the box. | Search by name, group or trigger word |
| 44 | Hover title | ImagesSession.cs | “{word}” is in the prompt. Press to take it out." : "Put “{word}” into the prompt | Remove “{word}” from the prompt" : "Add “{word}” to the prompt |
| 45 | Hover title | LetteringSave.cs | Save this picture with its lettering as a PNG file | Export as PNG, with text |
| 46 | Hover title | LetteringSave.cs | Save this picture as a WebP file | Export as WebP |
| 47 | Hover title | LetteringSave.cs | Save the picture alone, without its lettering, as a WebP file | Export as WebP, without text |
| 48 | Hover title | ImagesHelpers.cs | The chat model looks at the picture and writes the lasting features (no clothes, pose or place) for you to change | Lasting features only: no clothes, pose or place |
| 49 | Help / ⓘ | KeptPictures.razor | The picture and its settings leave DOG.ai for good. Export it first to keep a copy. | This deletes the picture and its settings for good. Export it first to keep a copy. |
| 50 | Help / ⓘ | ImagesSession.cs | Saved pictures stay in DOG.ai, locked with the rest of your data. Only **Export** takes one out. | Saved pictures stay in DOG.ai, locked with your other data. **Export** takes one out. |
| 51 | Help / ⓘ | ImagesSession.cs | No saved pictures yet. Pictures you save on the **Create** tab show here. | No saved pictures yet. Save one on the **Create** tab and it shows up here. |
| 52 | Help / ⓘ | ImagesSession.cs | Click trigger words to add to prompt. | Click a trigger word to add it to the prompt. |
| 53 | Help / ⓘ | ImagesSession.cs | DOG.ai draws with each LoRA in use at the strength beside it. It never adds trigger words by itself. Press a trigger word to put it into the prompt, and press it again to take it out. | Each LoRA in use runs at the strength beside it. DOG.ai never adds trigger words for you. Click one to add it to the prompt, and click again to remove it. |
| 54 | Help / ⓘ | ImagesSession.cs | None of your LoRAs was made for {(anima ? "Anima" : "SDXL")} checkpoints. | None of your LoRAs work with {(anima ? "Anima" : "SDXL")} checkpoints. |
| 55 | Help / ⓘ | ImagesSession.cs | There’s no checkpoint here. Pick a picture model that writes words to draw with: | There’s no checkpoint. Pick a picture model that can write words: |
| 56 | Help / ⓘ | ImagesSession.cs | {kind.Name} draws from sentences and can write words into the picture: a title, a sign or what a speech bubble says. Say where the words go and who says them.  | {kind.Name} reads sentences and can write words into the picture, like a title, a sign or a speech bubble. Say where the words go and who says them.  |
| 57 | Help / ⓘ | ImagesSession.cs | It takes no LoRAs, no hires fix and no clip skip, and it draws at its own sizes. DOG.ai sets the chat model aside for each picture.  | It doesn’t use LoRAs, the hires fix or clip skip, and it has its own sizes. DOG.ai sets the chat model aside for each picture.  |
| 58 | Help / ⓘ | ImagesSession.cs | {kind.Name} draws at its own sizes, about one megapixel. | {kind.Name} has its own sizes, about one megapixel. |
| 59 | Help / ⓘ | ImagesSession.cs | To make a picture you like larger, use **Upscale** under it. | To enlarge a picture you like, use **Upscale** under it. |
| 60 | Help / ⓘ | ImagesSession.cs | **Strength** is how much the second pass may change. **Lanczos** keeps faces and hair as drawn. **Latent** redraws more. | **Strength** is how much the second pass can change. **Lanczos** keeps faces and hair as they are. **Latent** changes more. |
| 61 | Help / ⓘ | ImagesSession.cs | is in use but wasn’t found in the LoRA folder. Stop using it to draw. | wasn’t found in the LoRA folder. Remove it to generate. |
| 62 | Help / ⓘ | ImagesSession.cs | LoRAs in use weren’t found in the LoRA folder ({string.Join(", ", names)}). Stop using them to draw. | LoRAs in use weren’t found in the LoRA folder ({string.Join(", ", names)}). Remove them to generate. |
| 63 | Error / refusal | ImagesSession.cs | The picture’s seed isn’t known, so it can’t be drawn again. | This picture’s seed isn’t known, so it can’t be regenerated. |
| 64 | Help / ⓘ | BubbleRoom.cs | **Speech** and **Thought** put a bubble tag at the end of the prompt, so the picture comes with empty bubbles to fill with **Add text…**. Some checkpoints draw speech bubbles better. Others draw thought bubbles better. | **Speech** and **Thought** add a bubble tag to the end of the prompt, so the picture comes with empty bubbles for **Add text…**. Some checkpoints do speech bubbles better, others thought bubbles. |
| 65 | Help / ⓘ | PictureUpscale.cs | DOG.ai draws it again from its seed, larger and refined. More detail, small changes. | Regenerates it from its seed, larger and refined. Adds detail, and small things can change. |
| 66 | Help / ⓘ | PictureUpscale.cs | An upscaler file enlarges it as it is. Nothing in it changes. | Enlarges it with an upscaler file. Nothing else changes. |
| 67 | Help / ⓘ | PictureUpscale.cs | DOG.ai draws the picture again from its seed, checkpoint and settings, then enlarges and refines it. This adds detail, and small things can change. | DOG.ai regenerates the picture from its seed, checkpoint and settings, then enlarges and refines it. This adds detail, and small things can change. |
| 68 | Help / ⓘ | PictureUpscale.cs | An upscaler file makes the picture larger as it is. Nothing is drawn again, so nothing in it changes, and it takes little graphics memory. | An upscaler file enlarges the picture as it is. Nothing is regenerated, so nothing changes, and it uses little graphics memory. |
| 69 | Error / refusal | PictureUpscale.cs | No upscaler file was found. Put an ESRGAN .safetensors file at the top of the upscalers folder. | No upscaler file found. Put an ESRGAN .safetensors file at the top of the upscalers folder. |
| 70 | Help / ⓘ | ImagesHelpers.cs | The model only looks at the picture. DOG.ai draws nothing from it and saves it nowhere. | The model only looks at the picture. Nothing is drawn from it or saved. |
| 71 | Help / ⓘ | ImagesHelpers.cs | The chat model looks at the picture at 1,024 pixels and writes a prompt for a picture like it. The picture stays here until DOG.ai closes, and isn’t saved. | The chat model looks at the picture (at 1,024 pixels) and writes a prompt for one like it. DOG.ai keeps the picture only until it closes. |
| 72 | Help / ⓘ | ImagesHelpers.cs | DOG.ai drafted these from the picture, lasting features only. Change what you like. They’re saved with the rest. | Drafted from the picture, lasting features only. Change what you like. They’re saved with the rest. |
| 73 | Help / ⓘ | LetteringEditor.razor | Drag the round handle at the end of a tail to point it at the speaker. The arrow keys move the chosen bubble too. | Drag the round handle on a tail to point it at the speaker. Arrow keys move the chosen bubble. |
| 74 | Help / ⓘ | LetteringEditor.razor | It fills two bubbles at a time. Your own words stay. | It fills up to two empty bubbles. Your own words stay. |
| 75 | Help / ⓘ | LetteringEditor.razor | The words only fit at a size that’s hard to read. Make the bubble larger, or shorten them. | The words only fit at a hard-to-read size. Enlarge the bubble or shorten them. |
| 76 | Help / ⓘ | LetteringEditor.razor | The picture drew this bubble, so it stays where it is. DOG.ai paints its inside white. | This bubble is part of the picture, so it stays put. DOG.ai paints its inside white. |
| 77 | Help / ⓘ | PictureSettings.razor | Each picture can be drawn again at another quality. | Each picture can be regenerated at another quality. |
| 78 | Help / ⓘ | PictureSettings.razor | On, you see what the chat model planned, the prompt, and what the tag check corrected or left out, and can change the prompt before it is drawn. | You see the plan, the prompt, and what the tag check changed or left out, and can edit the prompt before the picture is generated. |
| 79 | Help / ⓘ | PictureSettings.razor | Off, a picture is drawn as soon as the chat model has planned it. | Off, DOG.ai generates as soon as the plan is ready. |
| 80 | Help / ⓘ | PictureMaker.razor | With the seed kept, changing only the quality keeps the picture and draws it faster or finer. Changing the shape or the prompt changes more. A new seed gives another take on it. The picture you started from stays as it is until you use another one. | With the seed kept, changing only the quality keeps the picture and makes it faster or finer. Changing the shape or the prompt changes more. A new seed gives another take. The picture you started from stays as it is until you use another one. |
| 81 | Help / ⓘ | PictureMaker.razor | DOG.ai draws it as a new try. | DOG.ai makes it as a new try. |
| 82 | Help / ⓘ | AnimaWords.cs | Anima is licensed for non-commercial use only. You may use the pictures it draws for anything, commercial use too. | Anima’s license is for non-commercial use only. You can use the pictures it makes for anything, commercial use included. |
| 83 | Help / ⓘ | AnimaWords.cs | Being downloaded. Its progress is in the downloads button above. | Downloading. Progress is in the downloads button above. |
| 84 | Help / ⓘ | AnimaWords.cs | Ready: both files are here and are the right ones. | Ready. Both files are here and correct. |
| 85 | Error / refusal | AnimaWords.cs | A picture is being drawn. Delete when it has finished. | A picture is being generated. Delete when it’s done. |
| 86 | Error / refusal | AnimaWords.cs | Anima’s shared files are in the download list. Cancel that download first (the downloads button above). | Anima’s shared files are still downloading. Cancel that download first, in the downloads button above. |
| 87 | Help / ⓘ | AnimaWords.cs | An Anima checkpoint draws with Anima’s own text encoder and VAE, so it has no VAE, clip skip or prediction to set. | Anima has its own text encoder and VAE, so there’s no VAE, clip skip or prediction to set. |
| 88 | Help / ⓘ | LoraFinder.cs | Its file says it was made for {FamilyNames.Title(made)} checkpoints, and the checkpoint in use is {FamilyNames.Title(used)}.  | This LoRA was made for {FamilyNames.Title(made)} checkpoints, but you’re using {FamilyNames.Title(used)}.  |
| 89 | Help / ⓘ | LoraFinder.cs | It may change the picture less than it should, or spoil it. Nothing stops you trying it. | It may have less effect, or spoil the picture. You can still try it. |
