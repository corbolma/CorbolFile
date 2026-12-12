# Compilare e rilasciare

Non serve Visual Studio né l'SDK .NET: si usa il compilatore C# di .NET Framework 4.x a 64 bit incluso in Windows (`csc.exe`). Il codice è quindi in **C# 5** (niente `$"..."`, `?.`, `=>` nei membri, `nameof`). Niente pacchetti NuGet: HTTP e JSON sono fatti con le librerie di .NET Framework.

Serve però il **.NET Framework 4.x Developer Pack** (in `Reference Assemblies`): la ricerca per significato usa OCR e PDF di Windows 10/11 tramite i metadati WinRT di `C:\Windows\System32\WinMetadata`, e per compilarli serve la facade `System.Runtime.dll`. `build.bat` la cerca da solo e avvisa se manca.

## File
| File | Contenuto |
|---|---|
| `CorbolFile.cs` | avvio, impostazioni, finestra principale: pannelli, Luoghi, barre, tastiera, operazioni |
| `FilePane.cs` | il pannello: schede, briciole, filtro, elenco virtuale, ricerca, trascinamento |
| `Files.cs` | voci, lettura delle cartelle e delle unità, ricerca, registro per annullare, zip |
| `Shell.cs` | icone, Cestino e copia con la finestra di Windows, miniature, appunti, proprietà |
| `Preview.cs` | anteprima |
| `FileAi.cs` · `Assistant.cs` | istruzioni e contesto dell'assistente, piano e sua esecuzione, pannello chat, rinomina con l'IA |
| `Tools.cs` | rinomina più file, uso del disco, duplicati, ricerca avanzata |
| `Semantic.cs` | ricerca per significato: lettura del testo (IFilter, OCR), processo lettore, motore degli embeddings, indice, finestre |
| `Net.cs` | sezione Rete dei Luoghi, cartelle condivise di `\\PC` (NetShareEnum), accesso con la finestra di Windows, PC trovati da CorbolIp |
| `Share.cs` | *Condividi sulla rete* e *Cartelle condivise da questo PC* (PowerShell, con la conferma da amministratore) |
| `Transfer.cs` · `TransferUi.cs` | invio diretto tra due CorbolFile: ricerca UDP, ECDH, AES + HMAC, finestre *Ricevi file* e *Invia a un PC* |
| `Ai.cs` · `AiLocal.cs` | servizi IA, impostazioni, assistente locale (catalogo dei modelli, download verificato, `llama-server`) |
| `Lang.cs` | lingua dell'interfaccia (`L.T`, `L.F`), condiviso da app e installer |
| `Updater.cs` | aggiornamento automatico da GitHub |
| `Setup.cs` | l'installer, che contiene `CorbolFile.exe` come risorsa |
| `Version.cs` | versione condivisa da app e installer |
| `lang\*.txt` | traduzioni, incorporate dalla build; vedi [[Lingue e traduzioni|Lingue-e-traduzioni]] |
| `lang-check.ps1` | rigenera `lang\_template.txt` e controlla le traduzioni |
| `make-icon.ps1` | genera `corbolfile.ico` |
| `build.bat` | compila `CorbolFile.exe` |
| `build-installer.bat` | compila app + installer in `dist\CorbolFile-Setup-X.Y.Z.exe` |
| `bump-version.ps1` | aggiorna la versione in `Version.cs` |
| `test-net.bat` | test della rete (`tests\NetTests.cs`, `tests\XferTests.cs`): percorsi, condivisione, cifratura e invii veri su 127.0.0.1; `--live` prova anche la rete vera |

## Compilare
```bat
build.bat
build-installer.bat
```
Chiudi CorbolFile prima di compilare, altrimenti l'exe è bloccato.

Ogni testo visibile va scritto con `L.T("italiano", "english")` (o `L.F(...)` con segnaposto `{0}`); dopo aver aggiunto o cambiato testi, lancia `lang-check.ps1`.

## Nuova versione
```bat
build-installer.bat patch     :: 0.1.1 -> 0.1.2
build-installer.bat minor     :: 0.1.2 -> 0.2.0
build-installer.bat 1.0.0     :: versione esplicita
```
Alla fine stampa la riga `SHA-256: ...` dell'installer.

## Pubblicare una release
```bat
git commit -am "CorbolFile 0.1.2: ..."
git push
gh release create v0.1.2 dist\CorbolFile-Setup-0.1.2.exe --title "CorbolFile 0.1.2" --notes "Novità... SHA-256: <impronta>"
```
Le note della release **devono contenere** la riga `SHA-256: <impronta>`: l'aggiornamento automatico confronta l'installer scaricato con quell'impronta. Il tag deve essere `vX.Y.Z` e l'installer allegato un `.exe`.

## Componenti di terze parti
Nessuno è incluso nell'exe. Si scaricano solo se l'utente li chiede, con versioni e impronte SHA-256 fissate in `AiLocal.cs`:
- [llama.cpp](https://github.com/ggml-org/llama.cpp) (MIT)
- [Ministral 3 8B](https://huggingface.co/mistralai) (Apache 2.0) e [Qwen3.5 9B](https://huggingface.co/Qwen) (Apache 2.0) per l'assistente locale
- [Qwen3-Embedding 0.6B](https://huggingface.co/Qwen/Qwen3-Embedding-0.6B-GGUF) (Apache 2.0) per la ricerca per significato
