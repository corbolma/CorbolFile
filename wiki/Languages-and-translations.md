# Languages and translations

CorbolFile is in **English** and **Italian**. By default it follows the Windows language; to change it: **⋯ → Lingua / Language**. The installer uses the same language.

## Adding a language
Every other language is a text file in the `lang` folder of the source code, embedded into `CorbolFile.exe` and the installer at build time. No programming needed: translations are very welcome as pull requests.

1. Copy `lang\_template.txt` to `lang\<code>.txt`, with the language code used by Windows: `de.txt` (German), `fr.txt` (French), `es.txt` (Spanish), `pt-BR.txt` (Portuguese, Brazil)…
2. On the first line write the language name, in the language itself: `language = Deutsch`
3. Write each translation after ` = `:
   ```
   Refresh = Aktualisieren
   Every {0} seconds = Alle {0} Sekunden
   ```
4. Run `powershell -ExecutionPolicy Bypass -File lang-check.ps1` to see what is missing, then `build.bat` and try it: the language appears in the **Lingua / Language** menu, and *Automatic* picks it when Windows uses that language.

## Rules
- The text on the left (English) must stay exactly as it is: it is the key.
- Keep placeholders like `{0}`, `{1}` and line breaks written as `\n`.
- An empty or missing line is shown in English.
- Lines starting with `#` are comments. Save the file as UTF-8.
- Keep short texts short: the window has limited space (column headers, buttons).

## Keeping translations up to date
When texts change in the code, `lang-check.ps1` regenerates `_template.txt` and lists, for every language, the **missing** texts, the **obsolete** ones and wrong **placeholders**.
