# M44 step 4: Privacy and the lock screen, before and after

Covers **Settings › Privacy** and the lock screen (the unlock, recovery-key and Windows Hello pages).

This area already follows the style sheet, and it carries the warnings that matter most (the recovery key, plain files after turning the lock off, "gone for good"). So the table is one row: a colon that glues two sentences becomes a full stop. Every warning, requirement and error keeps its words. The lock screen carries no marks and no tooltips. Its log lines ("The data lock was turned on: the database is now encrypted.") are not shown to the owner and stay as they are.

| # | Kind | Where | Before | After |
|---|---|---|---|---|
| 1 | Help | LockWindow.cs | your data is gone for good: nobody can open it, not even DOG.ai. | your data is gone for good. Nobody can open it, not even DOG.ai. |
