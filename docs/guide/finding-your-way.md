<!-- covers: search -->
<!-- sources: src/DogAI.UI/Layout/**, src/DogAI.UI/Components/{AsideDrawer,ChangedDot,EmptyState,EngineStatus,Fold,GroupHead,Hint,Icon,InfoButton,JumpBox,LinkGuard,Logo,Marked,Modal,MoreMenu,NavButtons,OfflineBadge,PageTabs,UiName,Warn}.razor, src/DogAI.UI/Components/Modes.cs, src/DogAI.UI/Components/Chat/{AsideRegion,AsideToggle,SidePanel}.razor, src/DogAI.UI/Pages/{Home,Search}.razor, src/DogAI.Core/Search/**, src/DogAI.Core/Appearance/AppearanceState.cs, src/DogAI.Core/Settings/SettingsCatalog.cs -->
# Finding your way

## The parts of the window

Every screen has the same parts. Here's General with a chat open:

![The parts of the window](img/finding-your-way/main-parts.png)

1. **The places.** General (questions, code and writing), Characters (character chats and group chats), Story,
   Images, Video, and Models (getting and managing models).
2. **The list** for the place you're in: chats, characters or stories. **New chat** and similar buttons are at its top.
3. **The main area:** the chat, the story, the picture.
4. **The box you type in.** Enter sends; Shift+Enter starts a new line.
5. **The side panel:** what you can change for this chat or screen. Click a part's heading to fold it. DOG.ai
   remembers which parts you keep open.
6. **Search, Settings and Offline.** Offline turns green and says Online while the Models section is downloading or
   looking something up. Every other part of DOG.ai always stays offline.
7. **The status bar:** the model in memory, how much of a conversation it sees at once (its context), its speed and
   how much of the graphics card is in use.

The button at the top right of a chat, beside the model's name, hides the side panel and shows it again.

## On a small window

When the window gets narrow, the list and the side panel make room for the chat. The side panel then opens from the right,
over the page, with the button at the top right. Close it with its × (1), Escape or a click beside it:

![The side panel as a drawer in a narrow window](img/finding-your-way/narrow-drawer.png)

Where the list holds the parts of a place, as in Models and Settings, a narrow window shows them as a row of tabs
above the page. You then open chats, characters and stories with Ctrl+K, and assistants and prompts from the **Open** list
at the top of their page.

## Jump anywhere: Ctrl+K

Press **Ctrl+K** anywhere and type a few letters. DOG.ai lists the screens, characters, chats, stories, document
collections and settings that match. After three letters it also finds words inside your chats. Use the arrow keys and
Enter, or click. Escape closes it. With nothing typed, it lists the five chats you used last.

![Ctrl+K with "bis" typed](img/finding-your-way/quick-jump.png)

## Search

**Search** (bottom left) finds words in every chat and story. Click a result to open the chat at that message.

![Search for "fog"](img/finding-your-way/search.png)

## Settings

**Settings** (bottom left) lists its parts on the left. The box at the top (1) finds a setting by name. Search and
Settings each have a way back to where you were.

![Settings](img/finding-your-way/settings.png)

The [Settings page](settings-and-help.md) describes every setting.

## Earlier looks

DOG.ai has one look now: dark, with the places in a list on the left. Earlier versions also had other looks, which
you may see in older pictures:

| Workbench (light) | Fireside (dark) | Playhouse (dark) |
|---|---|---|
| ![Workbench, light](img/finding-your-way/look-workbench-light.png) | ![Fireside, dark](img/finding-your-way/look-fireside.png) | ![Playhouse, dark](img/finding-your-way/look-playhouse.png) |

[Back to the contents](README.md)
