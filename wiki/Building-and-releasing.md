# Building and releasing

No Visual Studio or .NET SDK needed: the 64-bit .NET Framework 4.x C# compiler included in Windows (`csc.exe`) is used. The code is therefore **C# 5** (no `$"..."`, `?.`, expression-bodied members, `nameof`). No NuGet packages: HTTP and JSON are done with the .NET Framework libraries.

You do need the **.NET Framework 4.x Developer Pack** (in `Reference Assemblies`): search by meaning uses the Windows 10/11 OCR and PDF APIs through the WinRT metadata in `C:\Windows\System32\WinMetadata`, and compiling them needs the `System.Runtime.dll` facade. `build.bat` finds it by itself and warns if it is missing.

## Files
| File | Content |
|---|---|
| `CorbolFile.cs` | startup, settings, main window: panes, Places, bars, keyboard, operations |
| `FilePane.cs` | the pane: tabs, breadcrumbs, filter, virtual list, search, drag and drop |
| `Files.cs` | entries, reading folders and drives, search, undo journal, zip |
| `Shell.cs` | icons, Recycle Bin and copy with the Windows dialog, thumbnails, clipboard, properties |
| `Preview.cs` | preview |
| `FileAi.cs` · `Assistant.cs` | assistant instructions and context, plan and its execution, chat panel, AI rename |
| `Tools.cs` | bulk rename, disk usage, duplicates, advanced search |
| `Semantic.cs` | search by meaning: text reading (IFilter, OCR), reader process, embeddings engine, index, windows |
| `Net.cs` | Network section of Places, shared folders of `\\PC` (NetShareEnum), sign-in with the Windows window, PCs found by CorbolIp |
| `Share.cs` | *Share on the network* and *Folders shared by this PC* (PowerShell, with administrator confirmation) |
| `Transfer.cs` · `TransferUi.cs` | direct transfer between two CorbolFiles: UDP discovery, ECDH, AES + HMAC, *Receive files* and *Send to a PC* windows |
| `Ai.cs` · `AiLocal.cs` | AI services, settings, local assistant (model catalog, verified download, `llama-server`) |
| `Lang.cs` | interface language (`L.T`, `L.F`), shared by app and installer |
| `Updater.cs` | automatic update from GitHub |
| `Setup.cs` | the installer, which contains `CorbolFile.exe` as a resource |
| `Version.cs` | version shared by app and installer |
| `lang\*.txt` | translations, embedded by the build; see [[Languages and translations|Languages-and-translations]] |
| `lang-check.ps1` | regenerates `lang\_template.txt` and checks the translations |
| `make-icon.ps1` | generates `corbolfile.ico` |
| `build.bat` | builds `CorbolFile.exe` |
| `build-installer.bat` | builds app + installer in `dist\CorbolFile-Setup-X.Y.Z.exe` |
| `bump-version.ps1` | updates the version in `Version.cs` |
| `test-net.bat` | network tests (`tests\NetTests.cs`, `tests\XferTests.cs`): paths, sharing, encryption and real transfers on 127.0.0.1; `--live` also tries the real network |

## Building
```bat
build.bat
build-installer.bat
```
Close CorbolFile before building, otherwise the exe is locked.

Every visible text is written with `L.T("italiano", "english")` (or `L.F(...)` with `{0}` placeholders); after adding or changing texts, run `lang-check.ps1`.

## New version
```bat
build-installer.bat patch     :: 0.1.1 -> 0.1.2
build-installer.bat minor     :: 0.1.2 -> 0.2.0
build-installer.bat 1.0.0     :: explicit version
```
At the end it prints the installer's `SHA-256: ...` line.

## Publishing a release
```bat
git commit -am "CorbolFile 0.1.2: ..."
git push
gh release create v0.1.2 dist\CorbolFile-Setup-0.1.2.exe --title "CorbolFile 0.1.2" --notes "What's new... SHA-256: <hash>"
```
The release notes **must contain** the `SHA-256: <hash>` line: the automatic update compares the downloaded installer with that hash. The tag must be `vX.Y.Z` and the attached installer an `.exe`.

## Third-party components
None is included in the exe. They are downloaded only if the user asks, with versions and SHA-256 hashes pinned in `AiLocal.cs`:
- [llama.cpp](https://github.com/ggml-org/llama.cpp) (MIT)
- [Ministral 3 8B](https://huggingface.co/mistralai) (Apache 2.0) and [Qwen3.5 9B](https://huggingface.co/Qwen) (Apache 2.0) for the local assistant
- [Qwen3-Embedding 0.6B](https://huggingface.co/Qwen/Qwen3-Embedding-0.6B-GGUF) (Apache 2.0) for search by meaning
