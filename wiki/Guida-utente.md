# Guida utente

## La finestra
- **Barra in alto**: nuova cartella e nuovo file, copia e sposta nell'altro pannello, rinomina, elimina, annulla, cerca, ✨ significato, filtro, **Strumenti**, uno o due pannelli, pannello laterale e il menu **⋯** (assistente IA, file nascosti, lingua, aggiornamenti).
- **Luoghi** (a sinistra): **Preferiti** (Ctrl+D aggiunge la cartella aperta; tasto destro per toglierla), le **cartelle dell'utente** (Home, Desktop, Documenti, Download, Immagini, Musica, Video, OneDrive) e i **Dispositivi** con lo spazio libero (in rosso sotto il 10%). Le chiavette USB compaiono e spariscono da sole; un'unità di rete spenta è segnata *non raggiungibile* e non rallenta l'avvio. Sotto c'è **Rete**: i PC aperti di recente e quelli trovati da CorbolIp, *Apri un PC...*, *Ricevi file da un PC...* e *Condivise da questo PC...*.
- **Due pannelli** al centro, ognuno con le sue schede: quello attivo ha la riga colorata in alto. **Tab** passa all'altro, **F12** mostra uno o due pannelli, **Ctrl+U** li scambia.
- **Pannello laterale** (a destra): **Assistente** e **Anteprima**.
- **Tasti funzione** in basso, cliccabili come in Total Commander.

## Navigare
- **Percorso a briciole**: clic su una parte per andarci, **›** per l'elenco delle sottocartelle. **Ctrl+L** o **Alt+D** (o un clic sullo spazio vuoto) per scrivere il percorso, anche `%APPDATA%` o `~`.
- **Backspace** o `..` sale, **Alt+← →** indietro e avanti, **Alt+Home** cartella utente.
- **Schede**: **Ctrl+T** nuova, **Ctrl+W** chiude, **Ctrl+Tab** la successiva, tasto centrale per chiudere. Con una sola scheda la barra delle schede si nasconde. Alla riapertura ritrovi le schede dei due pannelli.
- **Ctrl+I** filtro immediato sui nomi della cartella aperta; **Ctrl+H** mostra o nasconde i file nascosti.
- Le cartelle si aggiornano da sole quando un altro programma le cambia; **Ctrl+R** ricarica.

## Selezionare
- **Insert** o **Spazio**: seleziona e scende (Spazio su una cartella ne calcola anche la dimensione).
- **Num +** seleziona per nome (es. `*.jpg`), **Num −** deseleziona, **Num *** inverte, **Ctrl+A** tutto.

## Operazioni sui file
| Tasto | |
|---|---|
| **Invio** | apri (le cartelle si aprono nel pannello) |
| **F2** | rinomina; con più file selezionati apre *Rinomina più file* |
| **F3** | anteprima nel pannello laterale |
| **F4** | modifica con l'editor di testo |
| **F5 / F6** | copia / sposta nell'altro pannello |
| **F7** · **Maiusc+F4** | nuova cartella · nuovo file di testo |
| **Canc** o **F8** | nel Cestino · **Maiusc+Canc** elimina definitivamente (chiede Windows) |
| **Ctrl+C / X / V** | appunti, compatibili con Esplora file in entrambe le direzioni |
| **Ctrl+Z** | annulla l'ultima operazione (spostamenti, rinomine, copie, cartelle e file creati) |
| **Ctrl+Maiusc+C** | copia il percorso |
| **Alt+Invio** · **F9** | proprietà · terminale nella cartella |

Si può anche **trascinare** tra i pannelli, verso i Luoghi e da e verso Esplora file (Ctrl durante il trascinamento per copiare). Copie e spostamenti grandi usano la finestra di avanzamento di Windows.

## Cercare
- **Ctrl+F** apre *Cerca file*: nome (testo o caratteri jolly, più alternative con `;`), testo contenuto, dimensione, date, sottocartelle, file nascosti, solo cartelle. I risultati arrivano man mano in una scheda, con la colonna *Cartella*.
- **Ctrl+Maiusc+F** apre la [[ricerca per significato|Ricerca-per-significato]]: descrivi il file e lo trova dal contenuto.

## Strumenti
Dal menu **Strumenti**:
- **Rinomina più file** (Ctrl+M): cerca e sostituisci (anche con espressioni regolari), maiuscole/minuscole, contatore, anteprima prima di applicare; casella *Con l'IA* per descrivere lo schema dei nomi a parole.
- **Uso del disco**: cartelle e file più grandi con barre, entrando nelle cartelle.
- **Trova file duplicati**: stessa dimensione e poi stessa impronta; spunta le copie e mandale nel Cestino.
- **Calcola dimensioni delle cartelle** (Alt+Maiusc+Invio) e **Confronta i due pannelli** (Maiusc+F2).
- **Comprimi in ZIP** ed **Estrai ZIP qui**.
- **Seleziona / deseleziona per nome**, **inverti selezione**.
- **Indice per la ricerca per significato**.

## Rete
- Un clic su un PC della sezione **Rete** (o `\\NOME` nel percorso) mostra le sue cartelle condivise; se chiede utente e password compare la finestra di Windows.
- Tasto destro su una cartella → **Condividi sulla rete...**; menu **⋯** → **Cartelle condivise da questo PC...** per vederle e smettere di condividere.
- Tasto destro su file e cartelle → **Invia a un PC...**; sull'altro PC **Ricevi file da un PC...** e lo stesso codice di 6 cifre sui due schermi.

Tutti i dettagli in [[Rete e scambio di file|Rete-e-scambio-file]].

## Anteprima
**F3** apre l'anteprima: immagini, miniature di Windows (video, PDF, documenti), inizio dei file di testo, contenuto delle cartelle, con dimensione e date. Con più file selezionati mostra quanti sono e quanto occupano.

**F1** mostra tutte le scorciatoie.
