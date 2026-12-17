# The six looks, before M42

DOG.ai had three looks (Workbench, Fireside, Playhouse), each in dark and light. M42 (the owner, 2026-12-17: "streamline by cutting the fat") keeps one: **Workbench dark**.

**The tag is `looks-before-m42`**: the last commit (`0565ed7`, end of M40) with all six looks.

## What was removed

- Fireside and Playhouse: `FiresideShell.razor`, `PlayhouseShell.razor`, their rules in `app.css` (sections 3b and 3c, every `.skin-fireside` and `.skin-playhouse` rule), Playhouse's home screen (`Pages/Home.razor` now only goes to General; its tile CSS), Playhouse's per-mode colors (`--c-*`), Fireside's serif reading font.
- Workbench light, and every `[data-theme=light]` rule.
- Settings: the **Look** and **Light or dark** choices, and with them the **Appearance** category (**Chats and stories** opens first now).
- `AppSettings.Skin` and `AppSettings.Theme`, `Skins` and `Themes`, `ISystemTheme` and `WindowsSystemTheme` (Windows' light/dark detection: nothing else used it).
- The lock screen's look: `LockFile` no longer has `Skin` and `Theme`, `LockLook` is only the tray flag, `LockPalette` is the one Workbench dark palette.

## What still opens

- Saved settings with another look or theme load (the two fields are ignored and left out at the next save): the app is Workbench dark.
- A `lock.json` written before still has `Skin` and `Theme`; they are ignored and left out at the next write. A backup from before restores the same way.

## Bringing the looks back

```powershell
git checkout looks-before-m42 -- src tests tools
```

restores the whole code of that commit (it replaces today's `src`, so work from a branch: `git switch -c looks-back looks-before-m42`). To bring back only the looks on top of later work, take the removed files and rules from the tag and merge them by hand: `git show looks-before-m42:src/DogAI.UI/Layout/FiresideShell.razor`, the same for `PlayhouseShell.razor`, and the `.skin-fireside`, `.skin-playhouse` and `[data-theme=light]` rules of `app.css`, `LockLooks.cs`, `AppearanceState.cs` and `WindowsSystemTheme.cs`. A later change to `src/DogAI.UI/wwwroot/css/app.css` will not merge cleanly: the file lost about 300 lines.
