# Installazione

## Requisiti
- Windows 10 o Windows 11 a 64 bit
- .NET Framework 4.x (già incluso in Windows)
- **Non servono permessi di amministratore**
- Facoltativo: almeno 16 GB di RAM per l'assistente locale; 4 GB bastano per la [[ricerca per significato|Ricerca-per-significato]]

## Installare
1. Scarica `CorbolFile-Setup-X.Y.Z.exe` dalla pagina [Releases](https://github.com/corbolma/CorbolFile/releases/latest).
2. Avvialo. Se Windows mostra *"Windows ha protetto il PC"*, clicca **Ulteriori informazioni → Esegui comunque** (vedi [[Domande frequenti|Domande-frequenti]]).
3. Scegli le opzioni:
   - **Aggiungi "Apri con CorbolFile" al menu delle cartelle** (tasto destro su cartelle e unità in Esplora file)
   - **Crea un collegamento sul desktop**
   - **Avvia CorbolFile al termine**
4. Clicca **Installa**.

CorbolFile viene installato solo per il tuo utente in `%LOCALAPPDATA%\Programs\CorbolFile` e compare nel menu Start.

Al primo avvio scegli il servizio dell'assistente dal menu **⋯ → Assistente IA…**; con Claude Code installato non serve nessuna chiave. Vedi [[Assistente]].

## Aggiornare
CorbolFile controlla **una volta al giorno** se su GitHub c'è una versione nuova. Quando c'è, nel menu **⋯** compare **Aggiorna a CorbolFile X.Y.Z…**: con un clic scarica l'installer, lo verifica con l'impronta SHA-256 pubblicata nelle note della release e lo avvia. L'installer chiude CorbolFile, sostituisce i file e **mantiene impostazioni, Preferiti e schede aperte**. Niente viene scaricato senza la tua conferma.

- **⋯ → Controlla aggiornamenti** controlla subito.
- **⋯ → Controlla automaticamente (una volta al giorno)** attiva o spegne il controllo.

Puoi anche scaricare e avviare a mano il nuovo installer. Il pulsante indica cosa succederà:

| Pulsante | Significato |
|---|---|
| **Installa** | CorbolFile non è installato |
| **Aggiorna** | è installata una versione più vecchia |
| **Reinstalla** | è già installata la stessa versione |
| **Installa comunque** | è installata una versione **più recente**: attenzione, tornerai indietro |

## Disinstallare
**Impostazioni → App → App installate → CorbolFile → Disinstalla**.

**I tuoi file non vengono toccati.** Si rimuovono il programma, i collegamenti, la voce "Apri con CorbolFile" e i dati di CorbolFile: impostazioni, Preferiti, file scaricati per l'assistente locale e indice della ricerca per significato.

## Installazione silenziosa
Per installare su più PC o da uno script:

| Comando | Effetto |
|---|---|
| `CorbolFile-Setup-X.Y.Z.exe /silent` | installa o aggiorna senza finestre, mantenendo le opzioni già scelte |
| `CorbolFile-Setup-X.Y.Z.exe /silent /force` | come sopra, anche se è installata una versione più recente |
| `"%LOCALAPPDATA%\Programs\CorbolFile\Uninstall.exe" /uninstall /silent` | disinstalla senza finestre |

Codici di uscita dell'installazione: `0` riuscita, `2` errore, `3` non installato perché c'è già una versione più recente (senza `/force`).

## Dove salva i dati
| Cosa | Dove |
|---|---|
| Impostazioni, Preferiti, schede aperte | `%APPDATA%\CorbolFile\settings.txt` |
| Assistente locale (modelli e llama.cpp) | `%LOCALAPPDATA%\CorbolFile\ai\` |
| Indice della ricerca per significato | `%LOCALAPPDATA%\CorbolFile\index\semantic.bin` |
| Programma | `%LOCALAPPDATA%\Programs\CorbolFile\` |
