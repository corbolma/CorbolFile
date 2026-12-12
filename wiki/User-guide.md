# User guide

## The window
- **Top bar**: new folder and new file, copy and move to the other pane, rename, delete, undo, search, ✨ meaning, filter, **Tools**, one or two panes, side panel and the **⋯** menu (AI assistant, hidden files, language, updates).
- **Places** (left): **Bookmarks** (Ctrl+D adds the open folder; right click to remove it), the **user folders** (Home, Desktop, Documents, Downloads, Pictures, Music, Videos, OneDrive) and **Devices** with free space (red below 10%). USB sticks appear and disappear by themselves; a network drive whose server is off is marked *unreachable* and does not slow down startup. Below there is **Network**: the recently opened PCs and the ones found by CorbolIp, *Open a PC...*, *Receive files from a PC...* and *Shared by this PC...*.
- **Two panes** in the middle, each with its own tabs: the active one has the colored line on top. **Tab** switches pane, **F12** shows one or two panes, **Ctrl+U** swaps them.
- **Side panel** (right): **Assistant** and **Preview**.
- **Function keys** at the bottom, clickable as in Total Commander.

## Browsing
- **Breadcrumb path**: click a part to go there, **›** for the list of subfolders. **Ctrl+L** or **Alt+D** (or a click on the empty space) to type the path, `%APPDATA%` or `~` too.
- **Backspace** or `..` goes up, **Alt+← →** back and forward, **Alt+Home** user folder.
- **Tabs**: **Ctrl+T** new, **Ctrl+W** close, **Ctrl+Tab** next, middle click to close. With a single tab the tab bar hides. The tabs of both panes are back when you reopen.
- **Ctrl+I** instant filter on the names in the open folder; **Ctrl+H** shows or hides hidden files.
- Folders refresh by themselves when another program changes them; **Ctrl+R** reloads.

## Selecting
- **Insert** or **Space**: select and move down (Space on a folder also computes its size).
- **Num +** select by name (e.g. `*.jpg`), **Num −** deselect, **Num *** invert, **Ctrl+A** all.

## File operations
| Key | |
|---|---|
| **Enter** | open (folders open in the pane) |
| **F2** | rename; with several files selected opens *Rename several files* |
| **F3** | preview in the side panel |
| **F4** | edit with the text editor |
| **F5 / F6** | copy / move to the other pane |
| **F7** · **Shift+F4** | new folder · new text file |
| **Del** or **F8** | to the Recycle Bin · **Shift+Del** delete permanently (Windows asks) |
| **Ctrl+C / X / V** | clipboard, compatible with Explorer both ways |
| **Ctrl+Z** | undo the last operation (moves, renames, copies, created folders and files) |
| **Ctrl+Shift+C** | copy the path |
| **Alt+Enter** · **F9** | properties · terminal in the folder |

You can also **drag** between panes, onto Places and to and from Explorer (hold Ctrl while dragging to copy). Large copies and moves use the Windows progress window.

## Searching
- **Ctrl+F** opens *Find files*: name (text or wildcards, alternatives separated by `;`), contained text, size, dates, subfolders, hidden files, folders only. Results arrive as they are found in a tab, with the *Folder* column.
- **Ctrl+Shift+F** opens [[search by meaning|Search-by-meaning]]: describe the file and it is found by its content.

## Tools
From the **Tools** menu:
- **Rename several files** (Ctrl+M): find and replace (regular expressions too), upper/lower case, counter, preview before applying; *With AI* box to describe the naming scheme in plain words.
- **Disk usage**: largest folders and files with bars, going into folders.
- **Find duplicate files**: same size and then same fingerprint; tick the copies and send them to the Recycle Bin.
- **Compute folder sizes** (Alt+Shift+Enter) and **Compare the two panes** (Shift+F2).
- **Compress to ZIP** and **Extract ZIP here**.
- **Select / deselect by name**, **invert selection**.
- **Index for search by meaning**.

## Network
- A click on a PC in the **Network** section (or `\\NAME` in the path) shows its shared folders; if it asks for user and password the Windows window shows up.
- Right click on a folder → **Share on the network...**; **⋯** menu → **Folders shared by this PC...** to see them and stop sharing.
- Right click on files and folders → **Send to a PC...**; on the other PC **Receive files from a PC...** and the same 6-digit code on both screens.

All the details in [[Network and file exchange|Network-and-file-exchange]].

## Preview
**F3** opens the preview: images, Windows thumbnails (videos, PDFs, documents), the beginning of text files, folder contents, with size and dates. With several files selected it shows how many they are and how much space they take.

**F1** shows all shortcuts.
