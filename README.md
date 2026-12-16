<h1 align="center">CorbolFile</h1>

<p align="center">
  File manager a doppio pannello con un assistente IA. Per Windows.<br>
  Naviga, copia e rinomina come in Total Commander e Dolphin; per il resto chiedi a parole: «metti le foto in una cartella per anno».
</p>

<p align="center">
  <a href="https://github.com/corbolma/CorbolFile/releases/latest"><b>⬇ Scarica l'ultima versione</b></a> ·
  <a href="https://github.com/corbolma/CorbolFile/issues">Segnala un problema</a>
</p>

---

## Cosa prende dai file manager più noti

| Da | Cosa |
|---|---|
| **Total Commander**, **Midnight Commander**, Double Commander, Krusader | Due pannelli, barra dei tasti funzione in basso (F2 rinomina, F3 anteprima, F4 modifica, F5 copia e F6 sposta nell'altro pannello, F7 nuova cartella, F8 elimina), Tab per cambiare pannello, Insert/Spazio per selezionare, Num + / − / * per selezionare per nome e invertire, Ctrl+U per scambiare i pannelli, `..` per salire, dimensione delle cartelle su richiesta (Spazio), confronto tra cartelle (Maiusc+F2) |
| **Dolphin** (KDE) | Schede (Ctrl+T, Ctrl+W, tasto centrale per chiudere), barra del percorso a briciole con l'elenco delle sottocartelle (›), filtro immediato (Ctrl+I), pannello Luoghi, pannello Informazioni, terminale nella cartella (F9) |
| **Nautilus**, Nemo, Thunar | Ctrl+L per scrivere il percorso, Ctrl+H per i file nascosti, segnalibri (Ctrl+D), rinomina di più file con anteprima (Ctrl+M) |
| **ranger**, lf, nnn | Anteprima accanto all'elenco: immagini, miniature di Windows (video, PDF, documenti), inizio dei file di testo, contenuto delle cartelle |
| **ncdu**, Filelight, Baobab | Uso del disco: cartelle e file più grandi con barre, entrando nelle cartelle |
| **fdupes**, Czkawka | File duplicati (stessa dimensione, poi impronta SHA-1), copie spuntate pronte per il Cestino |
| **Esplora file** | Cestino, appunti compatibili (Ctrl+C qui, Ctrl+V là e viceversa), trascinamento da e verso Esplora file, Proprietà, Apri con, ordinamento naturale ("foto2" prima di "foto10") |

## L'assistente
Scrivi nel riquadro **Assistente** (Ctrl+K) cosa vuoi fare con i file della cartella aperta:

- *«riordina questa cartella per tipo»*, *«metti le foto in una cartella per anno»*
- *«trova i PDF più grandi di 10 MB nei Documenti»*, *«dove sono i video dell'anno scorso?»* → parte una ricerca nel pannello
- *«rinomina le scansioni selezionate con data e argomento»*
- *«cosa c'è in questo file?»*, *«riassumi i file selezionati»* (file di testo selezionati)
- *«quali sono i file più grandi qui?»* → li seleziona

Oppure i pulsanti rapidi: **Riordina**, **Rinomina**, **Riassumi**, **Più grandi**, **Pulizia**.

**L'assistente non tocca mai i file da solo.** Risponde con un piano (crea cartella, sposta, rinomina, copia, nel Cestino, nuovo file di testo) che CorbolFile mostra in una finestra con le caselle: togli quello che non vuoi e premi *Esegui*. Le destinazioni già occupate prendono un nome nuovo (`foto (2).jpg`), le cartelle di sistema (Windows, Programmi, AppData, radici delle unità) sono escluse, le eliminazioni vanno nel Cestino e tutto il resto si annulla con **Ctrl+Z**.

All'assistente vanno: la richiesta, il percorso della cartella aperta e dell'altro pannello, nomi, dimensioni e date degli elementi visibili (al massimo 400) e, se lo permetti nelle impostazioni, l'inizio (16 KB) di al massimo 5 file di testo selezionati.

Anche **Rinomina più file** (Ctrl+M) ha una casella *Con l'IA*: descrivi lo schema dei nomi e l'anteprima si riempie con le proposte, da controllare prima di applicarle.

### Servizi IA
Come nelle altre app Corbol: **Claude Code** (abbonamento Claude, nessuna chiave: predefinito), **Claude** (API Anthropic, con chiave), l'**assistente locale sul PC** (Ministral 3 o Qwen3.5 con llama.cpp, gratis, i dati non escono; usa llama.cpp già scaricato da un'altra app Corbol) oppure un servizio **compatibile OpenAI** (OpenAI, OpenRouter, Ollama, LM Studio…). Le chiavi sono cifrate con DPAPI. Si sceglie dal menu ⋯ → *Assistente IA*.

## Ricerca per significato ✨
Descrivi il file invece di ricordarne il nome: **«la fattura della caldaia»**, **«il contratto d'affitto»**, **«lo scontrino del meccanico»**, **«il video del matrimonio»**. CorbolFile lo trova dal contenuto, anche se si chiama `scan_0042.pdf` o `IMG_2231.jpg`. Pulsante **✨ Significato** o **Ctrl+Maiusc+F**; anche l'assistente la usa quando descrivi un file.

- **Cosa legge:** testo di PDF, Word, Excel, PowerPoint, ODT, RTF, email e HTML con i filtri di Windows (gli stessi di Windows Search), file di testo e codice, e con l'**OCR integrato in Windows** il testo nelle foto e nei PDF scansionati. Anche nome e cartella contano.
- **Come capisce:** ogni file diventa un vettore calcolato da **Qwen3-Embedding 0.6B** (Alibaba, Apache 2.0, 610 MB da scaricare una volta) con llama.cpp, sul PC; la domanda si confronta con tutti in pochi millisecondi, più un premio per le parole che compaiono davvero. Senza il modello l'indice trova comunque le parole dentro i file.
- **Tutto sul PC:** l'indice sta in `%LOCALAPPDATA%\CorbolFile\index`, nessun testo esce dal computer. Si attiva dalla finestra della ricerca (*Impostazioni indice…*, o menu Strumenti); cartelle predefinite Desktop, Documenti, Download e Immagini, a scelta altre (non di rete).
- **Leggero:** lavora in background a bassa priorità, solo sui file nuovi o cambiati (si accorge delle modifiche), salta cartelle nascoste e di sistema, `node_modules`, file solo online di OneDrive. I file si leggono in un processo a parte: un filtro che si blocca su un file rovinato non tocca CorbolFile.

## Rete e scambio di file
Per passare file tra i PC di casa o dell'ufficio, senza Internet né servizi esterni:

- **Sezione Rete nei Luoghi**: i PC aperti di recente e quelli con cartelle condivise trovati da [CorbolIp](https://github.com/corbolma/CorbolIp). Un clic su `\\PC` mostra le sue cartelle condivise; se chiede utente e password compare la finestra di Windows (le credenziali le salva Windows, se vuoi, non CorbolFile).
- **Condividi sulla rete...** (tasto destro su una cartella): sola lettura di base, con il tuo utente o con un utente nuovo solo per quella condivisione, mai con *Tutti* né senza password; niente dischi interi o cartelle di sistema. Controlla che la rete sia privata e attiva la condivisione file nel firewall solo per le reti private, con la conferma da amministratore. **Cartelle condivise da questo PC...** per vederle e smettere di condividere.
- **Invia a un PC...** / **Ricevi file da un PC...**: invio diretto tra due CorbolFile. Chi riceve ascolta solo mentre la finestra è aperta (10 minuti per volta) e solo su una rete privata; i due PC si scambiano una chiave ECDH e mostrano lo **stesso codice di 6 cifre**, che chi riceve controlla prima di accettare. I file viaggiano cifrati (AES-256) e firmati (HMAC-SHA256), arrivano in `Download\Ricevuti` senza sovrascrivere niente.

Dettagli nella wiki: [Rete e scambio di file](https://github.com/corbolma/CorbolFile/wiki/Rete-e-scambio-file).

## Tastiera
| Tasti | |
|---|---|
| Tab · F12 · Ctrl+U | cambia pannello · uno/due pannelli · scambia i pannelli |
| Ctrl+T · Ctrl+W · Ctrl+Tab | nuova scheda · chiudi · scheda successiva |
| Ctrl+L / Alt+D · Backspace · Alt+← → | scrivi il percorso · su · indietro/avanti |
| Ctrl+I · Ctrl+F · Ctrl+Maiusc+F · Ctrl+H · Ctrl+R · Ctrl+D | filtro · cerca · cerca per significato · file nascosti · aggiorna · Preferiti |
| Insert/Spazio · Num + − * · Ctrl+A | seleziona · per nome / togli / inverti · tutto |
| Invio · F2 · Ctrl+M · F3 · F4 | apri · rinomina · rinomina più file · anteprima · modifica |
| F5 · F6 · F7 · Maiusc+F4 | copia · sposta (nell'altro pannello) · nuova cartella · nuovo file |
| Canc/F8 · Maiusc+Canc | Cestino · elimina definitivamente (chiede Windows) |
| Ctrl+C/X/V · Ctrl+Z · Ctrl+Maiusc+C | appunti · annulla · copia il percorso |
| Alt+Invio · F9 · Maiusc+F2 · Ctrl+K · F1 | proprietà · terminale · confronta pannelli · assistente · aiuto |

Condividere una cartella e aprire il firewall per ricevere file sono le uniche cose che chiedono i permessi di amministratore, con la conferma di Windows.

Le schede aperte nei due pannelli si ritrovano alla riapertura.

## Installazione
1. Scarica `CorbolFile-Setup-X.Y.Z.exe` dalle Releases e avvialo.
2. Si installa **solo per il tuo utente**, senza permessi di amministratore, in `%LOCALAPPDATA%\Programs\CorbolFile`: menu Start, desktop (a scelta) e, a scelta, la voce **Apri con CorbolFile** nel menu delle cartelle e delle unità di Esplora file.
3. Al primo avvio scegli il servizio dell'assistente (menu ⋯ → *Assistente IA*); con Claude Code installato non serve nessuna chiave.

Installazione silenziosa: `CorbolFile-Setup-X.Y.Z.exe /silent` · Disinstallazione: Impostazioni → App, oppure `"%LOCALAPPDATA%\Programs\CorbolFile\Uninstall.exe" /uninstall /silent` (i tuoi file non vengono toccati).

Aggiornamenti: controllo giornaliero su GitHub (disattivabile), niente viene scaricato senza conferma e l'installer è verificato con lo SHA-256 delle note della release.

## Compilare
Serve Windows 10/11 con il **.NET Framework 4.x Developer Pack** (per la facade `System.Runtime.dll` con cui si usano OCR e PDF di Windows): `build.bat` usa il compilatore C# di .NET Framework 4.x incluso nel sistema e crea `CorbolFile.exe`; `build-installer.bat [patch|minor|major|X.Y.Z]` crea `dist\CorbolFile-Setup-X.Y.Z.exe` e stampa lo SHA-256 da mettere nelle note della release.

| File | |
|---|---|
| `CorbolFile.cs` | avvio, impostazioni, finestra principale: pannelli, Luoghi, barre, tastiera, operazioni |
| `FilePane.cs` | il pannello: schede, briciole, filtro, elenco virtuale, ricerca, trascinamento |
| `Files.cs` | voci, lettura delle cartelle, ricerca, registro per annullare, zip |
| `Shell.cs` | icone, Cestino e copia con la finestra di Windows, miniature, appunti, proprietà |
| `Preview.cs` | anteprima |
| `FileAi.cs` · `Assistant.cs` | istruzioni e contesto dell'assistente, piano e sua esecuzione, pannello chat, rinomina con l'IA |
| `Tools.cs` | rinomina più file, uso del disco, duplicati, ricerca avanzata |
| `Semantic.cs` | ricerca per significato: lettura del testo (IFilter, OCR), processo lettore, motore degli embeddings, indice, finestre |
| `Net.cs` · `Share.cs` | sezione Rete, cartelle condivise degli altri PC, *Condividi sulla rete* |
| `Transfer.cs` · `TransferUi.cs` | invio diretto tra due CorbolFile (ECDH, AES + HMAC, codice di 6 cifre) |
| `Ai.cs` · `AiLocal.cs` · `Lang.cs` · `Updater.cs` · `Setup.cs` | in comune con le altre app Corbol |

Test della rete: `test-net.bat` (percorsi, condivisione, cifratura e invii veri su 127.0.0.1; `--live` prova anche la rete vera).

### Lingua
Italiano e inglese; menu ⋯ → *Lingua / Language*. Altre lingue con un file di testo: vedi [lang/README.md](lang/README.md).

### Assistente IA e dati personali

**Assistente IA e dati personali.** Verso i servizi in rete (Claude, Claude Code, OpenAI, Mistral...) nome del PC e dell'utente, email, telefoni, IBAN, codici fiscali e chiavi partono come segnaposti e tornano veri solo sul PC. Con **Stesse impostazioni in tutte le app Corbol** servizio, chiavi, modelli e dati personali sono in comune con le altre app (`%APPDATA%\Corbol\ai.txt`, chiavi cifrate); si possono scegliere anche da CorbolSuite, pulsante **Assistente IA**. L'interruttore **Memoria** è comune a tutte le app: per ora la memoria la usa CorbolPrompt.

## In English
CorbolFile is a dual-pane file manager for Windows with an AI assistant (Italian and English interface). Since 0.3.0 it also moves files between the PCs of your network: a **Network** section in Places opens the shared folders of other PCs (including the ones found by CorbolIp), **Share on the network...** shares a folder read-only by default with a user that has a password (never *Everyone*), and **Send to a PC...** / **Receive files from a PC...** sends files directly to another CorbolFile, encrypted, after both PCs show the same 6-digit code. See the [wiki](https://github.com/corbolma/CorbolFile/wiki/Network-and-file-exchange).

## Licenza
MIT — © 2026 Mauro Corboli

### AI assistant and personal data

**AI assistant and personal data.** Towards online services (Claude, Claude Code, OpenAI, Mistral...) the PC and user name, emails, phone numbers, IBANs, tax codes and keys leave as placeholders and come back real only on this PC. With **Same settings in all Corbol apps** service, keys, models and personal data are shared with the other apps (`%APPDATA%\Corbol\ai.txt`, keys encrypted); they can also be chosen from CorbolSuite, **AI assistant** button. The **Memory** switch is shared by all the apps: for now the memory is used by CorbolPrompt.
