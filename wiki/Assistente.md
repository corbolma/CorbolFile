# Assistente

Nel pannello **Assistente** (a destra, **Ctrl+K** per scriverci) chiedi a parole cosa fare con i file della cartella aperta:

- *«riordina questa cartella per tipo»*, *«metti le foto in una cartella per anno»*
- *«trova i PDF più grandi di 10 MB nei Documenti»*, *«dove sono i video dell'anno scorso?»* → parte una ricerca nel pannello
- *«trova la fattura della caldaia»* → [[ricerca per significato|Ricerca-per-significato]], se l'indice è attivo
- *«rinomina le scansioni selezionate con data e argomento»*
- *«cosa c'è in questo file?»*, *«riassumi i file selezionati»*
- *«quali sono i file più grandi qui?»* → li seleziona

Oppure i pulsanti rapidi: **Riordina**, **Rinomina**, **Riassumi**, **Più grandi**, **Pulizia**. **Nuova chat** ricomincia da capo.

## L'assistente non tocca mai i file da solo
Risponde con un **piano**: crea cartella, sposta, rinomina, copia, nel Cestino, nuovo file di testo. CorbolFile lo mostra in una finestra con le caselle: togli quello che non vuoi e premi **Esegui**.

- Le destinazioni già occupate prendono un nome nuovo (`foto (2).jpg`): niente viene sovrascritto.
- Le cartelle di sistema (Windows, Programmi, AppData) e le radici delle unità sono escluse.
- Le eliminazioni vanno nel **Cestino**; tutto il resto si annulla con **Ctrl+Z**.

Anche **Rinomina più file** (Ctrl+M) ha la casella *Con l'IA*: descrivi lo schema dei nomi e l'anteprima si riempie con le proposte, da controllare prima di applicarle.

## Cosa riceve l'assistente
- la richiesta;
- il percorso della cartella aperta e dell'altro pannello;
- nomi, dimensioni e date degli elementi visibili (al massimo 400) e dei file selezionati;
- solo se lo permetti (*Fai leggere all'assistente i file di testo selezionati*), l'inizio (fino a 16 KB) di al massimo 5 file di testo selezionati.

Con l'assistente locale tutto resta sul PC.

## Servizi
Si sceglie dal menu **⋯ → Assistente IA…**.

### Claude Code
Usa l'**abbonamento Claude** tramite Claude Code installato sul PC: nessuna chiave da inserire. È la scelta predefinita. Se hai più utenze Claude, la riga **Account** sceglie quale usare: *Aggiungi…* crea un secondo account e apre Claude Code per il login, *Accedi di nuovo...* rifà il login dell'account scelto.

### Claude (API Anthropic)
Con una chiave API di Anthropic e il modello scelto. La chiave è cifrata con DPAPI di Windows.

### Assistente locale sul PC
**Ministral 3 8B** (Mistral AI) o **Qwen3.5 9B** (Alibaba), entrambi Apache 2.0, con [llama.cpp](https://github.com/ggml-org/llama.cpp). Gratis e **i dati non escono dal PC**. È più lento e meno preciso di Claude: va bene per richieste semplici. Serve un PC con almeno **16 GB di RAM**.

- Modello e llama.cpp si scaricano una volta (circa 6 GB), verificati con SHA-256; un download interrotto riprende da dove era arrivato. Se un'altra app Corbol ha già scaricato llama.cpp, si usa quello.
- **Usa la scheda video** è più veloce; se la scheda dà problemi l'assistente passa da solo al processore.
- llama.cpp parte alla prima richiesta e si chiude dopo 5 minuti di inattività, liberando la memoria.
- *Elimina i file scaricati* libera lo spazio.

### Compatibile OpenAI
OpenAI, OpenRouter, Ollama, LM Studio… con indirizzo, modello e, se serve, chiave.

## Memoria (tutte le app Corbol)
*Dalla 0.5.1.* Nelle impostazioni dell'assistente la casella **Ricorda le risposte e riusale senza richiederle all'IA** accende o spegne la memoria. È una sola per tutte le app e tutti i servizi, ed è accesa all'inizio.

Per ora la usa soltanto la scheda Lisp di **CorbolPrompt**, con `(know "domanda")`: CorbolFile non salva e non riusa risposte. Le risposte restano su questo PC, in file leggibili (`%LOCALAPPDATA%\Corbol\brain`); password e chiavi riconosciute non si salvano. Spegnerla non cancella niente. Vedi [la memoria](https://github.com/corbolma/CorbolPrompt/wiki/Lisp#la-memoria) nella wiki di CorbolPrompt.
