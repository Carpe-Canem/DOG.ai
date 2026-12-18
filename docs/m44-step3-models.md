# M44 step 3: Models, before and after

Hover titles shortened, one wording for the picture engine's and voice engine's **Install again**, and the download and delete lines made looser. Left as they are: the fit badges, the memory and speed sentences, the picture-input sentences, the LTX copy's explanations (already specific), and the Models place descriptions. Some cells are fragments of a longer string. Nothing sent to a model is in this table.

| # | Kind | Where | Before | After |
|---|---|---|---|---|
| 1 | Hover title | PictureEngineBox.razor | Downloads the same version again and replaces DOG.ai’s copy, for when its files are damaged or incomplete | Replaces DOG.ai’s copy with a fresh download |
| 2 | Hover title | VoiceEngineBox.razor | Downloads the same version again and replaces DOG.ai’s copy, for when its files are damaged or incomplete | Replaces DOG.ai’s copy with a fresh download |
| 3 | Hover title | ImagesTab.razor | Find a LoRA by its name, its group or its trigger words. Escape empties the box. | Search by name, group or trigger word |
| 4 | Hover title | VideoLorasPart.razor | Find a LoRA by its name, its group or its trigger words. Escape empties the box. | Search by name, group or trigger word |
| 5 | Hover title | ImagesTab.razor | Take them out of the groups you gave them (a LoRA in a subfolder goes back to its folder’s group) | A LoRA in a subfolder goes back to that folder’s group |
| 6 | Hover title | ImagesTab.razor | Choose it, to put several into a group at once | Select, to group several at once |
| 7 | Help / ⓘ | ConnectionPanel.razor | You need this only for gated models. Accept the model’s terms on huggingface.co, create a read token there, and paste it here. | Only gated models need this. Accept the model’s terms on huggingface.co, create a read token there, and paste it here. |
| 8 | Help / ⓘ | ImagesTab.razor | A checkpoint is the model that draws. | A checkpoint is a picture model. |
| 9 | Help / ⓘ | ImagesTab.razor | Used in every picture drawn with this checkpoint. | Used in every picture made with this checkpoint. |
| 10 | Help / ⓘ | ImagesTab.razor | Pictures in DOG.ai are drawn with this checkpoint, its settings and its style LoRAs. | Pictures in DOG.ai are made with this checkpoint, its settings and its style LoRAs. |
| 11 | Help / ⓘ | KindDownloads.razor | Each is three files: the model that draws, a language model that reads the prompt, and the part that turns the drawing into a picture. DOG.ai checks each file against its published checksum and sets the chat model aside for every picture, because these models take most of the graphics card. | Each is three files: the model that makes the picture, a language model that reads the prompt, and the part that turns the result into a picture. DOG.ai checks each file against its published checksum. It sets the chat model aside for every picture, because these models take most of the graphics card. |
| 12 | Help / ⓘ | BesidePictures.cs | This model can stay in memory while a picture is drawn. A model without this mark is usually set aside for the picture and loads again with your next message. | This model can stay in memory while a picture is generated. Without this mark, a model is usually set aside and loads again with your next message. |
| 13 | Help / ⓘ | BesidePictures.cs | DOG.ai sets other models aside while a picture is drawn. | DOG.ai sets other models aside while a picture is generated. |
| 14 | Help / ⓘ | VideoKindDownloads.cs | Being downloaded. Its progress is in the downloads button above. | Downloading. Progress is in the downloads button above. |
| 15 | Help / ⓘ | PictureKindDownloads.cs | Being downloaded. Its progress is in the downloads button above. | Downloading. Progress is in the downloads button above. |
| 16 | Help / ⓘ | VideoKindDownloads.cs | files are here and are the right ones. | files are here and correct. |
| 17 | Help / ⓘ | PictureKindDownloads.cs | Ready: all three files are here and are the right ones. | Ready. All three files are here and correct. |
| 18 | Error / refusal | VideoKindDownloads.cs | A video model is in the download list. Cancel it there (the downloads button above) to delete. | A video model is still downloading. Cancel it in the downloads button above, then delete. |
| 19 | Error / refusal | VideoKindDownloads.cs | A video is being made. Delete when it has finished. | A video is being made. Delete when it’s done. |
| 20 | Error / refusal | VideoKindDownloads.cs | A video is being made. Prepare it when the video has finished. | A video is being made. Prepare it when it’s done. |
| 21 | Help / ⓘ | VideoKindDownloads.cs | The checkpoint has changed since DOG.ai made its copy, so the copy has to be made again. Press **Prepare** to make it. | The checkpoint changed since DOG.ai made its copy. Press **Prepare** to make the copy again. |
| 22 | Help / ⓘ | VideoKindDownloads.cs | DOG.ai runs a copy of this checkpoint. Press **Prepare** to make it. For a usual checkpoint it takes about two minutes. | DOG.ai runs a copy of this checkpoint. **Prepare** makes it, usually in about two minutes. |
