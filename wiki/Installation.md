# Installation

## Requirements
- 64-bit Windows 10 or Windows 11
- .NET Framework 4.x (already part of Windows)
- **No administrator rights needed**
- Optional: at least 16 GB of RAM for the local assistant; 4 GB are enough for [[search by meaning|Search-by-meaning]]

## Install
1. Download `CorbolFile-Setup-X.Y.Z.exe` from the [Releases](https://github.com/corbolma/CorbolFile/releases/latest) page.
2. Run it. If Windows shows *"Windows protected your PC"*, click **More info → Run anyway** (see [[FAQ]]).
3. Choose the options:
   - **Add "Open with CorbolFile" to the folder menu** (right click on folders and drives in Explorer)
   - **Create a desktop shortcut**
   - **Launch CorbolFile when finished**
4. Click **Install**.

CorbolFile is installed for your user only in `%LOCALAPPDATA%\Programs\CorbolFile` and appears in the Start menu.

On first start choose the assistant service from the **⋯ → AI assistant…** menu; with Claude Code installed no key is needed. See [[Assistant]].

## Update
CorbolFile checks GitHub for a new version **once a day**. When there is one, the **⋯** menu shows **Update to CorbolFile X.Y.Z…**: one click downloads the installer, verifies it against the SHA-256 published in the release notes and runs it. The installer closes CorbolFile, replaces the files and **keeps settings, bookmarks and open tabs**. Nothing is downloaded without your confirmation.

- **⋯ → Check for updates** checks right away.
- **⋯ → Check automatically (once a day)** turns the check on or off.

You can also download and run the new installer by hand. The button tells you what will happen:

| Button | Meaning |
|---|---|
| **Install** | CorbolFile is not installed |
| **Update** | an older version is installed |
| **Reinstall** | the same version is already installed |
| **Install anyway** | a **newer** version is installed: careful, you will go back |

## Uninstall
**Settings → Apps → Installed apps → CorbolFile → Uninstall**.

**Your files are not touched.** The program, shortcuts, the "Open with CorbolFile" entry and CorbolFile's data are removed: settings, bookmarks, files downloaded for the local assistant and the search-by-meaning index.

## Silent install
To install on several PCs or from a script:

| Command | Effect |
|---|---|
| `CorbolFile-Setup-X.Y.Z.exe /silent` | installs or updates without windows, keeping the options already chosen |
| `CorbolFile-Setup-X.Y.Z.exe /silent /force` | same, even if a newer version is installed |
| `"%LOCALAPPDATA%\Programs\CorbolFile\Uninstall.exe" /uninstall /silent` | uninstalls without windows |

Install exit codes: `0` success, `2` error, `3` not installed because a newer version is already there (without `/force`).

## Where data is stored
| What | Where |
|---|---|
| Settings, bookmarks, open tabs | `%APPDATA%\CorbolFile\settings.txt` |
| Local assistant (models and llama.cpp) | `%LOCALAPPDATA%\CorbolFile\ai\` |
| Search-by-meaning index | `%LOCALAPPDATA%\CorbolFile\index\semantic.bin` |
| Program | `%LOCALAPPDATA%\Programs\CorbolFile\` |
