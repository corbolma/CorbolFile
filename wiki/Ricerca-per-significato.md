# Ricerca per significato ✨

Descrivi il file invece di ricordarne il nome:

- *«la fattura della caldaia»* → `scan_0042.pdf`, una scansione
- *«quanto ho pagato il meccanico»* → `IMG_2231.jpg`, la foto dello scontrino
- *«il contratto dell'affitto»* → `documento1.rtf`
- *«il video del matrimonio»* → `matrimonio_giulia_e_marco_2019.mp4`

CorbolFile trova i file **dal contenuto**, anche quando il nome non dice niente. Tutto avviene **sul PC**.

## Usarla
- Pulsante **✨ Significato** nella barra in alto, oppure **Ctrl+Maiusc+F**.
- Scrivi cosa cerchi; con *Solo in…* limiti la ricerca alla cartella aperta.
- I risultati compaiono in una scheda del pannello, **dal più pertinente**, con la colonna **Perché**: il pezzo di testo che corrisponde.
- Anche l'**[[Assistente]]** la usa quando descrivi un file, e può aggiungere filtri di nome, dimensione e data (*«i PDF dell'anno scorso sulla caldaia»*).

## Attivarla
La prima volta: **Impostazioni indice…** nella finestra di ricerca (o **Strumenti → Indice per la ricerca per significato…**):

1. **Attiva l'indice dei file**.
2. Controlla le **cartelle**: di serie Desktop, Documenti, Download e Immagini, con le sottocartelle. *Aggiungi…* per altre (le cartelle di rete non si indicizzano: se il server è spento rallenterebbero tutto).
3. **Scarica** il modello (circa 610 MB, una volta sola; se manca anche llama.cpp si scarica anche quello).

L'indice si costruisce in background, a bassa priorità. La finestra mostra quanti file ci sono e quanti restano da analizzare. Per qualche migliaio di documenti servono da pochi minuti a mezz'ora, secondo il PC; poi si lavora solo sui file nuovi o cambiati.

## Cosa legge
| File | Come |
|---|---|
| PDF, Word, Excel, PowerPoint, ODT, RTF, email (`.msg`, `.eml`), HTML | con i filtri di Windows, gli stessi di Windows Search (per i formati Office serve Office o i suoi filtri) |
| File di testo e codice (`.txt`, `.md`, `.csv`, `.json`, `.py`…) | direttamente |
| Foto e immagini (`.jpg`, `.png`, `.tif`…) | con l'**OCR integrato in Windows** (nelle lingue installate), se l'opzione è attiva |
| PDF scansionati (senza testo) | OCR delle prime 3 pagine |
| Tutti gli altri (video, musica, archivi…) | solo **nome e cartella**, se il nome dice qualcosa (`IMG_2041.jpg` no, `matrimonio_2019.mp4` sì) |

Si tengono i primi 3000 caratteri di ogni file. Si saltano le cartelle nascoste e di sistema, `node_modules`, `AppData`, i file temporanei e i file di OneDrive *solo online* (per non scaricarli).

## Come funziona
1. Il testo di ogni file, con il nome e la cartella in testa, diventa uno o due **vettori** calcolati da **Qwen3-Embedding 0.6B** (Alibaba, Apache 2.0) con llama.cpp: testi che parlano della stessa cosa hanno vettori vicini, anche con parole diverse («nozze» e «matrimonio»).
2. Anche la domanda diventa un vettore e si confronta con tutti i file in pochi millisecondi, più un piccolo premio per le parole della domanda che compaiono davvero nel testo o nel nome.
3. Si mostrano i file abbastanza vicini, dal più pertinente.

Senza il modello l'indice funziona lo stesso, ma trova solo le **parole** contenute nei file (anche nelle scansioni), non il significato.

I file si leggono in un **processo separato** (`CorbolFile.exe /textworker`): un filtro che si blocca o va in crash su un file rovinato chiude solo quel processo, e il file si segna come illeggibile. Il motore dei vettori è un piccolo llama.cpp che ascolta solo su `127.0.0.1` e si chiude dopo 3 minuti di inattività.

## Privacy
Nessun testo esce dal computer. L'indice sta in `%LOCALAPPDATA%\CorbolFile\index\semantic.bin`; **Cancella l'indice** lo elimina (i tuoi file non si toccano). L'unica connessione è il download del modello da Hugging Face e di llama.cpp da GitHub, entrambi verificati con SHA-256.

## Se non trova un file
- È in una cartella indicizzata? Controlla l'elenco nelle impostazioni dell'indice.
- L'indice ha finito? Guarda *da analizzare* nella finestra di ricerca, oppure premi **Aggiorna ora**.
- Il file ha testo? Una foto senza scritte e con un nome come `IMG_2041.jpg` non ha niente da cui capire di cosa parla.
- Prova con altre parole o con una descrizione più precisa: *«bolletta della luce di marzo»* funziona meglio di *«bolletta»*.
