# Lingue e traduzioni

CorbolFile è in **italiano** e **inglese**. Di default segue la lingua di Windows; per cambiarla: **⋯ → Lingua / Language**. L'installer usa la stessa lingua.

## Aggiungere una lingua
Ogni altra lingua è un file di testo nella cartella `lang` del codice, incorporato in `CorbolFile.exe` e nell'installer durante la compilazione. Non serve saper programmare: le traduzioni sono benvenute come pull request.

1. Copia `lang\_template.txt` in `lang\<codice>.txt`, con il codice di lingua di Windows: `de.txt` (tedesco), `fr.txt` (francese), `es.txt` (spagnolo), `pt-BR.txt` (portoghese del Brasile)…
2. Sulla prima riga scrivi il nome della lingua, nella lingua stessa: `language = Deutsch`
3. Scrivi ogni traduzione dopo ` = `:
   ```
   Refresh = Aktualisieren
   Every {0} seconds = Alle {0} Sekunden
   ```
4. Lancia `powershell -ExecutionPolicy Bypass -File lang-check.ps1` per vedere cosa manca, poi `build.bat` e prova: la lingua compare nel menu **Lingua / Language**, e *Automatica* la sceglie quando Windows usa quella lingua.

## Regole
- Il testo a sinistra (inglese) va lasciato com'è: è la chiave.
- Mantieni i segnaposto come `{0}`, `{1}` e gli a capo scritti `\n`.
- Una riga vuota o mancante si mostra in inglese.
- Le righe che iniziano con `#` sono commenti. Salva il file in UTF-8.
- I testi brevi restano brevi: lo spazio in finestra è limitato (intestazioni di colonna, pulsanti).

## Tenere aggiornate le traduzioni
Quando i testi cambiano nel codice, `lang-check.ps1` rigenera `_template.txt` e, per ogni lingua, elenca i testi **mancanti**, quelli **obsoleti** e i **segnaposto** sbagliati.
