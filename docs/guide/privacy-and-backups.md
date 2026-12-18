<!-- covers: settings/privacy, settings/backup -->
<!-- sources: src/DogAI.UI/Components/Library/{PrivacySettings,BackupSettings}.razor, src/DogAI.UI/Components/LockKey.razor, src/DogAI.Core/Privacy/**, src/DogAI.Core/Backup/**, src/DogAI.App/Lock* -->
# Privacy and backups

## What stays on this PC

Everything. DOG.ai keeps your chats, characters, stories, documents, pictures and videos in its `data` folder, and
the models run on your own PC. DOG.ai has no account and sends nothing about you anywhere.

DOG.ai is offline unless you press **Go online** in the Models section. Then it talks only to Hugging Face and GitHub,
to look up and download models and engines. It goes offline again by itself when you leave the Models section. If a
download is still running then, it goes offline when the last one finishes.
**Settings** › **About** shows whether it's online, and counts any connection DOG.ai itself refused.

Without a lock, the `data` folder holds ordinary files. Anyone who can use this PC, or gets a copy of the folder, can
read them. The lock below closes that.

## Lock your data with a password

In **Settings** › **Privacy**, press **Lock DOG.ai with a password…** and choose a password of at least 8 characters.
A few unrelated words make a strong password you can remember.

DOG.ai then shows your **recovery key** (1). It's six groups of letters and digits:

![The recovery key](img/privacy-and-backups/recovery-key.png)

**The recovery key is the only way back in if you forget the password.** Write it down, or press **Print…**, and keep
it away from this PC. DOG.ai keeps no readable copy and can't show it again. Tick the box (2) and press **Next**. Then
type two of its groups to prove you wrote it down correctly, and press **Lock my data and restart**.

> If you lose both the password and the recovery key, your data is gone for good. Nobody can open it, not even DOG.ai.

DOG.ai restarts and asks for the new password. It encrypts your data when you enter it, which can take up to a
minute. Until then nothing has changed, and **Turn the lock off** backs out.

The lock covers chats, characters, stories, documents, saved pictures and videos, and settings. Nobody can
read them on this PC without the password, or from a copy of the folder or a backup. Models aren't encrypted, because they
are public downloads. Files you export yourself (a picture, a story, a chat as markdown) are ordinary files
outside the lock. DOG.ai tells you so the first time you export one.

## The lock screen

From now on DOG.ai opens with this screen, and nothing else runs until you unlock it:

![The lock screen](img/privacy-and-backups/lock-screen.png)

- Type the password and press **Unlock**.
- **I forgot my password** asks for the recovery key and a new password. The recovery key keeps working afterwards.
- After five wrong tries you have to wait before the next one: 30 seconds, then a minute, then five minutes each time.
  DOG.ai never deletes anything, however often you enter a wrong password.

On a PC with **Windows Hello**, the first unlock offers to set it up. After that, your face, fingerprint or Windows PIN
opens DOG.ai on this PC (**Use Windows Hello** on the lock screen). The password and the recovery key keep working,
and other PCs aren't affected.

## While DOG.ai is locked with a password

**Settings** › **Privacy** now looks like this:

![Settings, Privacy, with the lock on](img/privacy-and-backups/privacy-locked.png)

1. **Lock now** closes everything and shows the lock screen. So does **Ctrl+L**, anywhere in DOG.ai. If you turn on the icon
   near the clock (**Settings** › **Windows**), its menu has **Lock now** too.
2. **Lock when nobody has used this PC for** 5, 15 or 30 minutes, 1 hour, or Never. It starts at 15 minutes and counts
   from the last key press or mouse move anywhere on the PC. While DOG.ai writes or reads a reply aloud, or a model
   downloads, it waits up to the same time again. Locking unloads the model. A download that was cut carries on
   with **Resume** in Models.
3. **Change password…**, **New recovery key…** (the old one stops working) and **Turn the lock off…**. Each asks
   for the current password. Turning the lock off restarts DOG.ai and stores your data as plain files again.

**Unlock with Windows Hello on this PC** shows on a PC that has Windows Hello.

## Back up

**Settings** › **Backup** › **Back up now…** (1) saves one zip file with everything you made: chats, stories,
characters and their pictures, documents, saved pictures and videos, voices, styles, assistants, prompts and settings.
Keep it on another drive.

![Settings, Backup, with a backup chosen to restore](img/privacy-and-backups/backup.png)

A backup does **not** hold models, voice models or the engines. Download them again in Models. It also leaves out your
Hugging Face token.

A backup made while the lock is on is locked too. It opens only with the password it was made with, or with the
recovery key. A backup made without the lock is a plain file that anyone can open.

## Restore, or move to another PC

1. Press **Restore from a backup…** (2) and choose the zip. For a locked backup, type its password or recovery key
   and press **Open backup**.
2. DOG.ai says which backup is ready. Press **Restart and restore** (3), or **Cancel restore** to leave everything
   as it is.

A restore replaces what DOG.ai holds now with what's in the backup. DOG.ai makes a safety copy of the old data first, and
**Settings** › **Backup** says where that copy is. Settings that belong to the PC (where the models folder is, the
microphone and speakers, the Hugging Face token) stay as they are on this PC.

A locked backup restored into a DOG.ai without a lock brings its lock with it. From then on, DOG.ai asks for that
backup's password. A backup restored into a locked DOG.ai stays under the lock DOG.ai already has.

To move to another PC, back up here, set DOG.ai up there ([Install and set up](install.md)) and restore the backup.
Because DOG.ai is portable, you can also close it and copy its whole folder, models and all.

[Back to the contents](README.md)
