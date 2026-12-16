# Assistant

In the **Assistant** panel (on the right, **Ctrl+K** to write to it) ask in plain words what to do with the files in the open folder:

- *"tidy up this folder by type"*, *"put the photos in one folder per year"*
- *"find PDFs larger than 10 MB in Documents"*, *"where are last year's videos?"* → a search starts in the pane
- *"find the boiler invoice"* → [[search by meaning|Search-by-meaning]], if the index is on
- *"rename the selected scans with date and subject"*
- *"what is in this file?"*, *"summarize the selected files"*
- *"which are the largest files here?"* → it selects them

Or the quick buttons: **Tidy up**, **Rename**, **Summarise**, **Largest**, **Clean up**. **New chat** starts over.

## The assistant never touches files by itself
It answers with a **plan**: create folder, move, rename, copy, to the Recycle Bin, new text file. CorbolFile shows it in a window with check boxes: untick what you don't want and press **Run**.

- Destinations already taken get a new name (`photo (2).jpg`): nothing is overwritten.
- System folders (Windows, Program Files, AppData) and drive roots are excluded.
- Deletions go to the **Recycle Bin**; everything else can be undone with **Ctrl+Z**.

**Rename several files** (Ctrl+M) also has a *With AI* box: describe the naming scheme and the preview fills with suggestions, to check before applying them.

## What the assistant receives
- your request;
- the path of the open folder and of the other pane;
- names, sizes and dates of the visible items (400 at most) and of the selected files;
- only if you allow it (*Let the assistant read the selected text files*), the beginning (up to 16 KB) of at most 5 selected text files.

With the local assistant everything stays on the PC.

## Services
Chosen from the **⋯ → AI assistant…** menu.

### Claude Code
Uses your **Claude subscription** through Claude Code installed on the PC: no key to enter. It is the default. If you have several Claude accounts, the **Account** row chooses which one to use: *Add…* creates a second account and opens Claude Code for the login, *Log in again...* repeats the login of the chosen account.

### Claude (Anthropic API)
With an Anthropic API key and the chosen model. The key is encrypted with Windows DPAPI.

### Local assistant on the PC
**Ministral 3 8B** (Mistral AI) or **Qwen3.5 9B** (Alibaba), both Apache 2.0, with [llama.cpp](https://github.com/ggml-org/llama.cpp). Free, and **data never leaves the PC**. It is slower and less precise than Claude: fine for simple requests. It needs a PC with at least **16 GB of RAM**.

- Model and llama.cpp are downloaded once (about 6 GB), verified with SHA-256; an interrupted download resumes where it stopped. If another Corbol app has already downloaded llama.cpp, that one is used.
- **Use the graphics card** is faster; if the card causes problems the assistant switches to the processor by itself.
- llama.cpp starts with the first request and closes after 5 minutes of inactivity, freeing the memory.
- *Delete downloaded files* frees the space.

### OpenAI-compatible
OpenAI, OpenRouter, Ollama, LM Studio… with address, model and, if needed, key.

## Memory (all Corbol apps)
*Since 0.5.1.* In the assistant settings the box **Remember the answers and reuse them without asking the AI again** turns the memory on or off. There is one switch for all the apps and services, and it is on at first.

For now only **CorbolPrompt**'s Lisp tab uses it, with `(know "question")`: CorbolFile neither saves nor reuses answers. The answers stay on this PC, in readable files (`%LOCALAPPDATA%\Corbol\brain`); recognized passwords and keys are not saved. Turning it off deletes nothing. See [the memory](https://github.com/corbolma/CorbolPrompt/wiki/Lisp-guide#the-memory) in CorbolPrompt's wiki.
