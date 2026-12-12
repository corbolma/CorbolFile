# Rete e scambio di file

Dalla 0.3.0 CorbolFile sa passare file tra i PC della stessa rete (casa o ufficio) in tre modi:

| Modo | Quando usarlo | Serve sull'altro PC |
|---|---|---|
| [Aprire le cartelle condivise di un PC](#aprire-un-pc-della-rete) | l'altro PC ha già cartelle condivise (un NAS, il PC dell'ufficio) | la condivisione file di Windows |
| [Condividere una cartella](#condividere-una-cartella) | vuoi che gli altri aprano una tua cartella quando vogliono | niente: basta Esplora file o CorbolFile |
| [Invio diretto](#invio-diretto-tra-due-corbolfile) | vuoi mandare subito dei file a qualcuno, una volta | CorbolFile, con la finestra **Ricevi file** aperta |

Tutto resta sulla rete locale: nessun file passa da Internet o da un servizio esterno.

## La sezione Rete
Nei **Luoghi**, sotto *Dispositivi*, c'è **Rete** con:
- i **PC aperti di recente** (al massimo 12; tasto destro → *Togli dai recenti*);
- i **PC con cartelle condivise trovati da [CorbolIp](https://github.com/corbolma/CorbolIp)**: se CorbolIp è aperta vengono chiesti da soli all'avvio, altrimenti c'è la voce **Cerca i PC con CorbolIp** che la avvia e scansiona la rete. Si vede il nome che hai dato al dispositivo in CorbolIp;
- i PC che Windows conosce già (sulle reti di oggi spesso nessuno);
- **Apri un PC...**: scrivi il nome o l'indirizzo IP (`PC-UFFICIO`, `192.168.1.20`);
- **Ricevi file da un PC...** e **Condivise da questo PC...**.

## Aprire un PC della rete
Un clic su un PC (o `\\NOME` scritto nel percorso) mostra le sue **cartelle condivise**; le condivisioni nascoste (con `$`, come `C$`) e le stampanti non si vedono. Da lì si entra nelle cartelle e si lavora come sul disco: **F5/F6**, trascinamento, **Ctrl+Z**. Con `..` si torna all'elenco del PC e poi a *Questo PC*.

### Utente e password
Se il PC chiede di accedere, compare la **finestra di Windows** per utente e password: scrivi un utente **di quel PC** (es. `PC-UFFICIO\mario`, o l'email dell'account Microsoft con la sua password, non il PIN). La casella **Memorizza credenziali** è di Windows e le salva in *Gestione credenziali*: CorbolFile non vede né salva le password.

Tasto destro sul PC → **Accedi con un altro utente...** per cambiare utente. Se Windows è già collegato a quel PC con un altro utente rifiuta il cambio: chiudi le finestre aperte su quel PC (anche in Esplora file) o esci e rientra in Windows.

## Condividere una cartella
Tasto destro su una cartella → **Condividi sulla rete...** (o sullo sfondo: *Condividi questa cartella sulla rete...*).

- **Nome sulla rete**: gli altri la apriranno come `\\TUOPC\Nome`.
- **Permessi**: **sola lettura** (consigliato, scelto di base) oppure lettura e scrittura.
- **Chi può entrare**:
  - **il tuo utente**: sull'altro PC si scrivono il tuo nome utente e la tua password di Windows;
  - **un utente nuovo, solo per questa condivisione**, con una password di almeno 8 caratteri da dare a chi deve entrare. L'utente non compare nella schermata di accesso di Windows.
- **Rete**: la finestra controlla che la rete sia **privata** e che la condivisione file sia attiva. Su una rete pubblica non condivide finché non spunti *Rendi privata la rete* (fallo solo per la rete di casa o dell'ufficio). Se serve attiva la *Condivisione file e stampanti* nel firewall, **solo per le reti private**, e avvia il servizio *Server*.

Premi **Condividi**: Windows chiede la conferma da amministratore (lo scudo sul pulsante). Alla fine compare l'indirizzo da usare sugli altri PC, con il pulsante **Copia**.

Per sicurezza CorbolFile **non condivide mai con "Tutti"** né senza password, e non condivide dischi interi, cartelle di sistema (Windows, Programmi, AppData) o il profilo intero.

### Smettere di condividere
Menu **⋯** o sezione Rete → **Cartelle condivise da questo PC...**: l'elenco con nome, cartella, chi entra e permessi (in arancione quelle aperte a tutti, magari create con altri programmi). **Smetti di condividere** toglie la condivisione: la cartella e i file restano dove sono. Se l'utente era stato creato da CorbolFile e nessun'altra condivisione lo usa, propone di eliminarlo.

## Invio diretto tra due CorbolFile
Per mandare file e cartelle a un altro PC senza condividere niente.

**Sul PC che riceve**: sezione Rete → **Ricevi file da un PC...** (o menu **⋯**).
- Il PC è visibile e ascolta **solo mentre questa finestra è aperta**, per **10 minuti** (*Altri 10 minuti* per continuare), e **solo su una rete privata**.
- La prima volta può servire **Consenti nel firewall**: crea una regola per CorbolFile, solo per le reti private (chiede la conferma da amministratore). Se Windows mostra il suo avviso del firewall, consenti le reti private.
- I file arrivano in **Download\Ricevuti** (*Cambia...* per sceglierne un'altra). Non si sovrascrive mai niente: se `Foto` c'è già arriva `Foto (2)`. La data di modifica resta quella originale.

**Sul PC che invia**: seleziona file e cartelle, tasto destro → **Invia a un PC...**. Compaiono i PC con la finestra *Ricevi* aperta; se non c'è, scrivi l'indirizzo (`192.168.1.20`, o `192.168.1.20:47900` se l'altro mostra una porta diversa). Premi **Invia**.

**Il codice**: su entrambi i PC compare lo stesso **codice di 6 cifre** (es. *482 913*). Chi riceve vede chi invia, quanti file e quanto pesano, e preme **Accetta** solo se il codice è lo stesso sull'altro schermo. Se i codici sono diversi qualcuno si è messo in mezzo: **Rifiuta**. Senza risposta entro 2 minuti l'invio è rifiutato.

Si può annullare in qualsiasi momento da entrambi i lati; un file a metà non resta (si scrive come `.part` e prende il suo nome solo quando è completo).

### Com'è protetto
- I due PC si scambiano una chiave (ECDH P-256); da quella chiave nascono le chiavi di cifratura e il codice di 6 cifre.
- Ogni blocco è cifrato (AES-256) e firmato (HMAC-SHA256 con il suo numero d'ordine): un blocco cambiato, ripetuto o spostato interrompe il trasferimento.
- Chi riceve controlla ogni nome: niente `..`, percorsi assoluti o nomi riservati di Windows; una richiesta con nomi così viene rifiutata prima ancora di chiederti.
- Porte usate: TCP **47810** (se è occupata un'altra) e UDP **47811** per farsi trovare.

## Se qualcosa non va
| Problema | Cosa fare |
|---|---|
| *«... non risponde»* aprendo un PC | è acceso, sulla stessa rete, con la condivisione file attiva? Prova con l'indirizzo IP al posto del nome |
| Il PC chiede la password ma non la accetta | serve un utente **di quel PC**; con un account Microsoft si usa l'email e la password dell'account, non il PIN. Un utente senza password non può entrare dalla rete |
| Gli altri non vedono la cartella condivisa | la rete deve essere privata su **questo** PC; controlla anche un antivirus con firewall proprio |
| *Invia a un PC* non trova l'altro PC | sull'altro PC la finestra *Ricevi file* deve essere aperta (e in ascolto, in verde); prova a scrivere l'indirizzo IP. Alcune reti Wi-Fi ospiti isolano i dispositivi tra loro |
| L'invio si ferma all'inizio | sul PC che riceve premi *Consenti nel firewall* |
