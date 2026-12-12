# FAQ

### Windows says "Windows protected your PC"
It is SmartScreen: it appears because the installer is **not digitally signed** (a code signing certificate costs money). Click **More info → Run anyway**.
You can check that the file is the original one by comparing the SHA-256 hash shown in the [release](https://github.com/corbolma/CorbolFile/releases) notes:
```powershell
Get-FileHash .\CorbolFile-Setup-X.Y.Z.exe -Algorithm SHA256
```

### Can the assistant delete my files?
Not by itself. It proposes a plan that you see and confirm box by box; deletions go to the **Recycle Bin** and everything else can be undone with **Ctrl+Z**. System folders and drive roots are excluded. See [[Assistant]].

### I did something by mistake
**Ctrl+Z** undoes moves, renames, copies and created folders or files, the assistant's too (up to the last 50 operations). What went to the Recycle Bin is restored from the Windows Recycle Bin.

### Startup is slow
Usually it is a **network drive** (`Z:`…) whose server is off: Windows takes many seconds to say it does not answer. Since 0.1.1 CorbolFile no longer waits for it: it shows it right away and marks it *unreachable* as soon as it knows. If you no longer need the drive, disconnect it in Explorer: it speeds Explorer up too.

### The Places panel is empty
That happened in version 0.1.1: update to 0.1.2 or later.

### Search by meaning finds nothing
See [[If a file is not found|Search-by-meaning#if-a-file-is-not-found]]. At the beginning the index still has to finish: the search window says how many files are left.

### Does search by meaning slow the PC down?
It works at low priority, only on new or changed files, and the engine closes after 3 minutes of inactivity. The first indexing keeps the processor (or graphics card) busy for a while: if it bothers you, turn it off in the index settings and turn it back on when you like, it resumes where it stopped.

### How much space does the index take?
A few KB per file: a few tens of MB even for tens of thousands of files. The model takes about 610 MB.

### Can I use my Claude subscription instead of an API key?
Yes, if Claude Code is on the PC and you have logged in: in **⋯ → AI assistant…** choose **Claude Code**. See [[Assistant|Assistant#claude-code]].

### "Claude Code closed without answering"
Usually the login has expired: open a terminal, run `claude` and log in again. If you use an account other than the default one, press **Log in again...** under Claude Code.

### The local assistant is slow
On the processor an 8-9 billion parameter model writes slowly and the first start loads 6 GB from disk. Turn on **Use the graphics card** if the PC has a suitable one, or use Claude for complex requests.

### How do I move files from one PC to another?
If the other PC has CorbolFile: there open **Receive files from a PC...**, here right click → **Send to a PC...** and check that the 6-digit code is the same. Otherwise share a folder (**Share on the network...**) and open it from the other PC with `\\PCNAME\Name`. See [[Network and file exchange|Network-and-file-exchange]].

### Why is a private network needed?
On a public network (café, hotel, airport) Windows hides the PC from the others, and rightly so. CorbolFile shares and receives only on private networks: make private only your home or office network.

### Is the direct transfer safe?
Files travel encrypted and signed; the same 6-digit code on both screens guarantees you are talking to that very PC. The receiver accepts each transfer, listens only while the window is open (10 minutes at a time at most) and never overwrites anything.

### CorbolFile is in Italian (or English) but I want the other language
By default it follows the Windows language. **⋯ → Lingua / Language** and choose. Want another language? See [[Languages and translations|Languages-and-translations]].

### Does CorbolFile send data anywhere?
There is no telemetry. The only connections are:
- the update check, once a day on `api.github.com` (turn it off from **⋯ → Check automatically**), and the download of the installer from GitHub when you confirm it;
- the assistant, only when you use it, towards the service you chose (with the local assistant nothing leaves the PC);
- the download of local models (Hugging Face) and llama.cpp (GitHub), only if you ask for it;
- the network features, only on the local network and only when you use them: shared folders of other PCs, finding PCs with CorbolIp, direct transfer between two CorbolFiles.

Search by meaning sends nothing: index and model are on the PC.
