# Domande frequenti

### Windows dice "Windows ha protetto il PC"
È SmartScreen: compare perché l'installer **non è firmato digitalmente** (un certificato di firma ha un costo). Clicca **Ulteriori informazioni → Esegui comunque**.
Puoi verificare che il file sia quello originale confrontando l'hash SHA-256 riportato nelle note della [release](https://github.com/corbolma/CorbolFile/releases):
```powershell
Get-FileHash .\CorbolFile-Setup-X.Y.Z.exe -Algorithm SHA256
```

### L'assistente può cancellare i miei file?
Non da solo. Propone un piano che vedi e confermi casella per casella; le eliminazioni vanno nel **Cestino** e il resto si annulla con **Ctrl+Z**. Le cartelle di sistema e le radici delle unità sono escluse. Vedi [[Assistente]].

### Ho fatto un'operazione per sbaglio
**Ctrl+Z** annulla spostamenti, rinomine, copie e cartelle o file creati, anche quelli dell'assistente (fino alle ultime 50 operazioni). Quello che è finito nel Cestino si ripristina dal Cestino di Windows.

### All'avvio è lento
Di solito è un'**unità di rete** (`Z:`…) il cui server è spento: Windows impiega molti secondi a dire che non risponde. Dalla 0.1.1 CorbolFile non la aspetta più: la mostra subito e la segna *non raggiungibile* appena lo sa. Se l'unità non ti serve più, scollegala in Esplora file: velocizzi anche lui.

### Il pannello Luoghi è vuoto
Succedeva nella versione 0.1.1: aggiorna alla 0.1.2 o successiva.

### La ricerca per significato non trova niente
Vedi [[Se non trova un file|Ricerca-per-significato#se-non-trova-un-file]]. All'inizio l'indice deve ancora finire: la finestra di ricerca dice quanti file restano.

### La ricerca per significato rallenta il PC?
Lavora a bassa priorità, solo sui file nuovi o cambiati, e il motore si chiude dopo 3 minuti di inattività. La prima indicizzazione impegna il processore (o la scheda video) per un po': se ti dà fastidio, toglila dalle impostazioni dell'indice e riattivala quando vuoi, riprende da dove era arrivata.

### Quanto spazio occupa l'indice?
Pochi KB per file: qualche decina di MB anche per decine di migliaia di file. Il modello occupa circa 610 MB.

### Posso usare il mio abbonamento Claude invece di una chiave API?
Sì, se sul PC c'è Claude Code e hai fatto il login: in **⋯ → Assistente IA…** scegli **Claude Code**. Vedi [[Assistente|Assistente#claude-code]].

### "Claude Code si è chiuso senza rispondere"
Di solito il login è scaduto: apri un terminale, avvia `claude` e rifai il login. Se usi un account diverso dal predefinito, premi **Accedi di nuovo...** sotto Claude Code.

### L'assistente locale è lento
Su processore un modello da 8-9 miliardi di parametri scrive lentamente e il primo avvio carica 6 GB dal disco. Attiva **Usa la scheda video** se il PC ne ha una adatta, oppure usa Claude per le richieste complesse.

### Come passo dei file da un PC all'altro?
Se l'altro PC ha CorbolFile: lì apri **Ricevi file da un PC...**, qui tasto destro → **Invia a un PC...** e controllate che il codice di 6 cifre sia lo stesso. Altrimenti condividi una cartella (**Condividi sulla rete...**) e dall'altro PC aprila con `\\NOMEPC\Nome`. Vedi [[Rete e scambio di file|Rete-e-scambio-file]].

### Perché serve una rete privata?
Su una rete pubblica (bar, albergo, aeroporto) Windows nasconde il PC agli altri, ed è giusto così. CorbolFile condivide e riceve solo su reti private: rendi privata solo la rete di casa o dell'ufficio.

### L'invio diretto è sicuro?
I file viaggiano cifrati e firmati; il codice di 6 cifre uguale sui due schermi garantisce che stai parlando proprio con quel PC. Chi riceve accetta ogni invio, ascolta solo mentre la finestra è aperta (al massimo 10 minuti per volta) e non sovrascrive mai niente.

### CorbolFile è in inglese (o in italiano) ma voglio l'altra lingua
Di default segue la lingua di Windows. **⋯ → Lingua / Language** e scegli. Vuoi un'altra lingua? Vedi [[Lingue e traduzioni|Lingue-e-traduzioni]].

### CorbolFile invia dati da qualche parte?
Non c'è telemetria. Le uniche connessioni sono:
- il controllo degli aggiornamenti, una volta al giorno su `api.github.com` (si spegne da **⋯ → Controlla automaticamente**), e il download dell'installer da GitHub quando lo confermi;
- l'assistente, solo quando lo usi, verso il servizio che hai scelto (con l'assistente locale niente esce dal PC);
- il download dei modelli locali (Hugging Face) e di llama.cpp (GitHub), solo se lo chiedi;
- le funzioni di rete, solo sulla rete locale e solo quando le usi: cartelle condivise degli altri PC, ricerca dei PC con CorbolIp, invio diretto tra due CorbolFile.

La ricerca per significato non invia niente: indice e modello sono sul PC.
