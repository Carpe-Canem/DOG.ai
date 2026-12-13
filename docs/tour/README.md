# The DOG.ai tour (M39)

A second guide, as a page: chapters, a screenshot each step, amber spots on the controls, and Scout, a puppy who runs to each spot and says what it is. `docs/guide` stays the reference; this is the friendly front door.

- `index.html`: the page (M39 step 2). It reads `words.json` and `spots.json` beside it, so it needs a web server to open (`python -m http.server` in this folder); a file opened from the disk shows "The tour didn't load". Published as the private claude.ai artifact "DOG.ai tour" from `index.html`, both JSON files, `img/` and `scout/` (never `art/` or this README).
- `words.json`: the chapters in the tour's order, each picture's place line, and what Scout says at each spot, keyed by the spot's selector. `**Name**` is a control's or place's name exactly as DOG.ai shows it. The page says so on screen when a spot has no words or words have no spot.
- `checked/<shot>` (when there is one): a note that a tour picture flagged by `tools/guide-stale.ps1` was read against the app and is right as it is (`-CheckedTour <shot>`). Never published.

## Kept current

Like the guide, the tour is not changed as screens change: `pwsh tools/guide-stale.ps1` lists a tour picture once the sources of the guide pages that cover its address change, and the line goes into the plan's "Guide changes waiting" until the owner asks for an update. `TourTests` (tests/DogAI.Tests) fails when a spot names an id, class, attribute or link no `.razor` file has, when `words.json` and `spots.json` disagree, or when a bold name is no label on screen.

## What is here

- `img/<chapter>/<name>.png`: the pictures, 1,400 × 860, Workbench dark, nothing drawn on them. Made only by `tools/guide-shots.ps1 -ShotList tools/tour-shots.json` (the guide's machinery and its refusals) on the made-up folder, with the tour's own made-up content added by `tools/GuideData tour`.
- `spots.json`: where each spot is on its picture, written by the same run. One entry per shot: its chapter (`page`), the address it shows, and `spots`, each a selector (`sel`, a control's id where it has one) with its box as fractions of the picture (`x`, `y`, `w`, `h`, from the top left). A spot follows the screen when the layout changes: take the pictures again and the file is rewritten.
- `scout/scout-<pose>.png`: Scout's frames, 200 px high, cut from the sheets by `tools/tour/scout.ps1`. The walk is `w0` to `w9`, the run `r0` to `r7`; the poses are `sit`, `smile`, `tilt`, `wave`, `sleep` (from `poses`), `crouch`, `jump`, `land`, `bow`, `bark` (from `acts`), `point`, `pointup`, `stand`, `peek`, `rest` (from `point`). Frames of one sheet share their size and ground line.
- `art/`: Leonardo's sheets, as Leonardo delivered them (with their C2PA content credentials): `design` (the design sheet the others were drawn from, Nano Banana Pro), `walk` and `run` (Nano Banana Pro), `poses` and `acts` (Nano Banana 2), `point` (Nano Banana Pro). `design-try-1` and `design-try-2` are two earlier tries of the design sheet, kept for the record and not used.

## Making them again

```
dotnet publish src/DogAI.App -p:PublishProfile=win-x64
pwsh tools/guide-shots.ps1 -ShotList tools/tour-shots.json -ModelSource <a folder of the tour's models> -AlsoForbid <the owner's model folders> -Live -Online
pwsh tools/tour/scout.ps1
```

`-ModelSource` is a folder made for the tour, holding only what may be seen in a picture: the guide's chat model, search model, checkpoint and voice set, the 5B and the 14B video models, Gemma 3 12B, the five picture models that write words, Anima's two shared files and Anima Turbo 1.2, the two card voices, M37's zero-weight made-up video LoRAs and a made-up LTX-2.3 checkpoint (headers only). Every file was picked by name and checked against its pin in DOG.ai's Core. `-AlsoForbid` names the owner's own folders, so their model names are refused in a picture as the guide's run refuses them. The picture engine linked is the pinned one (master-1221-9e2415c).

`images-make` and `images-words` are `live` (a picture is drawn: the first with a kept picture's own seed, the second with Qwen-Image-2512 and seed 4242) and go last in the list, since a draw sets the chat model aside; `recommended` is `online` (Hugging Face only) and is never compared run to run.
