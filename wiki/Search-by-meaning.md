# Search by meaning ✨

Describe the file instead of remembering its name:

- *"the boiler invoice"* → `scan_0042.pdf`, a scan
- *"how much did I pay the mechanic"* → `IMG_2231.jpg`, the photo of the receipt
- *"the rental contract"* → `document1.rtf`
- *"the wedding video"* → `wedding_julia_and_mark_2019.mp4`

CorbolFile finds files **by their content**, even when the name says nothing. Everything happens **on the PC**.

## Using it
- **✨ Meaning** button in the top bar, or **Ctrl+Shift+F**.
- Write what you are looking for; *Only in…* limits the search to the open folder.
- Results appear in a tab of the pane, **most relevant first**, with the **Why** column: the piece of text that matches.
- The **[[Assistant]]** uses it too when you describe a file, and can add name, size and date filters (*"last year's PDFs about the boiler"*).

## Turning it on
The first time: **Index settings…** in the search window (or **Tools → Index for search by meaning…**):

1. **Turn on the file index**.
2. Check the **folders**: by default Desktop, Documents, Downloads and Pictures, with their subfolders. *Add…* for others (network folders are not indexed: if the server is off they would slow everything down).
3. **Download** the model (about 610 MB, only once; if llama.cpp is missing it is downloaded too).

The index is built in the background, at low priority. The window shows how many files it contains and how many are left to analyse. A few thousand documents take from a few minutes to half an hour, depending on the PC; after that only new or changed files are processed.

## What it reads
| Files | How |
|---|---|
| PDF, Word, Excel, PowerPoint, ODT, RTF, email (`.msg`, `.eml`), HTML | with the Windows filters, the same used by Windows Search (Office formats need Office or its filters) |
| Text and code files (`.txt`, `.md`, `.csv`, `.json`, `.py`…) | directly |
| Photos and images (`.jpg`, `.png`, `.tif`…) | with the **OCR built into Windows** (in the installed languages), if the option is on |
| Scanned PDFs (no text) | OCR of the first 3 pages |
| Everything else (videos, music, archives…) | only **name and folder**, if the name says something (`IMG_2041.jpg` no, `wedding_2019.mp4` yes) |

The first 3000 characters of each file are kept. Hidden and system folders, `node_modules`, `AppData`, temporary files and OneDrive *online-only* files (so they are not downloaded) are skipped.

## How it works
1. The text of each file, with name and folder at the top, becomes one or two **vectors** computed by **Qwen3-Embedding 0.6B** (Alibaba, Apache 2.0) with llama.cpp: texts about the same thing have close vectors, even with different words ("wedding" and "marriage").
2. The question becomes a vector too and is compared with all files in a few milliseconds, plus a small bonus for the question's words that really appear in the text or the name.
3. Files that are close enough are shown, most relevant first.

Without the model the index still works, but it only finds the **words** contained in the files (scans included), not the meaning.

Files are read in a **separate process** (`CorbolFile.exe /textworker`): a filter that hangs or crashes on a damaged file only closes that process, and the file is marked as unreadable. The vector engine is a small llama.cpp listening only on `127.0.0.1`, closed after 3 minutes of inactivity.

## Privacy
No text leaves the computer. The index is in `%LOCALAPPDATA%\CorbolFile\index\semantic.bin`; **Delete the index** removes it (your files are not touched). The only connection is the download of the model from Hugging Face and of llama.cpp from GitHub, both verified with SHA-256.

## If a file is not found
- Is it in an indexed folder? Check the list in the index settings.
- Has the index finished? Look at *to analyse* in the search window, or press **Update now**.
- Does the file have text? A photo without writing and named like `IMG_2041.jpg` has nothing to tell what it is about.
- Try other words or a more precise description: *"March electricity bill"* works better than *"bill"*.
