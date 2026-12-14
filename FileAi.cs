// Assistente dei file: istruzioni, contesto mandato al modello, lettura delle risposte e piano di operazioni.
// L'assistente non tocca mai i file da solo: propone un piano (crea cartelle, sposta, rinomina, copia, Cestino, nuovo file
// di testo) che CorbolFile mostra in una finestra con le caselle; si esegue solo dopo la conferma e si annulla con Ctrl+Z.
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Corbol;

namespace CorbolFile
{
    static class FilePrompt
    {
        public const int MaxListed = 400;

        public static string System()
        {
            return @"You are the assistant of CorbolFile, a Windows file manager (dual pane, like Total Commander and Dolphin).
The user asks in plain words to find, tidy up, rename, move or understand their files. You see the open folder (names, sizes, dates), the selection and sometimes the beginning of selected text files.
You never touch files yourself: you propose a plan of operations; CorbolFile shows it to the user, who ticks and confirms it. Everything can be undone (Ctrl+Z) and deletions go to the Recycle Bin.

# Answer format
Answer ONLY with one JSON object, no text before or after, no code fences:
{""say"": ""short message for the user"", ""actions"": [ ... ], ""select"": [ ... ], ""search"": { ... }, ""navigate"": ""path""}
All fields except ""say"" are optional: include only what is needed.
- ""say"": 1-5 sentences in the user's language. Explain the plan briefly (how many files, where they go), or answer the question. Plain text, no markdown tables.
- ""actions"": operations, executed in order. Paths are relative to the current folder, or absolute. Use \ or / as separator.
  {""op"":""mkdir"", ""path"":""Photos/2024""}            create a folder (parents too)
  {""op"":""move"", ""from"":""IMG_001.jpg"", ""to"":""Photos/2024/""}   move into a folder (a ""to"" ending with / keeps the name) or to a full new path
  {""op"":""rename"", ""from"":""scan 3.pdf"", ""name"":""2024-03 Invoice ACME.pdf""}   new name in the same folder (name only, keep the extension)
  {""op"":""copy"", ""from"":""report.docx"", ""to"":""Backup/""}
  {""op"":""delete"", ""path"":""old.tmp""}                 to the Recycle Bin. Only when the user clearly asks to delete or clean up
  {""op"":""write"", ""path"":""notes.txt"", ""text"":""...""} create a NEW text file (never overwrites)
- ""select"": names (or paths) to highlight in the current folder, e.g. to answer ""which files are the biggest?"".
- ""search"": run a search in the active pane when the user looks for files that may be in subfolders or the listing does not show:
  {""root"":""C:/Users/me/Documents"", ""name"":""*.pdf;*.docx"", ""contains"":""text inside"", ""min_bytes"":1048576, ""max_bytes"":0, ""modified_after"":""2024-01-01"", ""modified_before"":""2024-12-31"", ""recursive"":true, ""only_folders"":false, ""hidden"":false}
  ""name"": wildcards * ? or plain text contained in the name, several separated by ; . Omit fields you do not need (root defaults to the current folder).
  Search by meaning: add ""meaning"":""what the file is about"" (e.g. ""invoice for the boiler repair"", ""rental contract"", ""photo of a receipt"") to search the local index of the user's folders by CONTENT (PDF, Office, text, OCR of scans and photos) and name. Use it when the user describes a file's content or subject rather than its name; omit ""root"" to search the whole index; ""name"", sizes and dates still filter the results. Do not add ""contains"" together with ""meaning"".
- ""navigate"": open a folder in the active pane (absolute path, or relative to the current folder).

# Rules
- Work only on files you were shown, or that a search can find. Never invent file names. If the listing was truncated, say so or use a search.
- Keep names meaningful and valid on Windows (no \ / : * ? "" < > |), keep extensions, avoid collisions (CorbolFile also adds "" (2)"" if needed).
- To tidy up a folder group files sensibly: by type (Images, Documents, Music, Videos, Archives, Installers, Code...), by date (year/month from the modification date) or by project, as the user asks; do not move folders the user did not mention; leave files already in good places.
- Never touch system folders (Windows, Program Files, AppData) or drive roots.
- If the request is ambiguous, choose a sensible interpretation and say it, or ask one short question (with no actions).
- When asked about a file's content and you have it, answer from the content; if you do not have it, say the user should select it (text files only).
- Large plans are fine (hundreds of moves), but every action must be explicit: no wildcards in actions.";
        }

        public static string RenameSystem()
        {
            return @"You rename files for CorbolFile, a Windows file manager. You get a numbered list of file names (with size and date, sometimes the beginning of the content) and the user's instruction.
Answer ONLY with one JSON object, no text before or after: {""names"": [""new name 1"", ""new name 2"", ...], ""say"": ""one short sentence""}
- Exactly one new name per file, in the same order. Keep the extension unless told otherwise. Valid Windows names (no \ / : * ? "" < > |), no duplicates.
- If a file must keep its name, repeat it unchanged.";
        }

        // Contesto della richiesta: cartella, selezione, contenuto (troncato) e inizio dei file di testo selezionati
        public static string Context(FilePane pane, FilePane other, bool sendContent)
        {
            var sb = new StringBuilder();
            sb.Append("<context>\n");
            sb.Append("Today: ").Append(DateTime.Now.ToString("yyyy-MM-dd")).Append('\n');
            sb.Append("Current folder: ").Append(pane.IsComputer ? "(This PC: list of drives)" : pane.Path).Append('\n');
            if (pane.IsSearch) sb.Append("The active pane shows SEARCH RESULTS (").Append(pane.Tab.Search.Describe()).Append(") under ").Append(pane.Path).Append(": use full paths.\n");
            if (other != null) sb.Append("Other pane folder: ").Append(other.IsComputer ? "(This PC)" : other.Path).Append('\n');
            sb.Append("User folders: Desktop=").Append(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))
              .Append(", Documents=").Append(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))
              .Append(", Downloads=").Append(Shell.Downloads)
              .Append(", Pictures=").Append(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)).Append('\n');
            var sel = pane.Selected(false);
            if (sel.Count > 0)
                sb.Append("Selected (").Append(sel.Count).Append("): ").Append(string.Join(" | ", sel.Take(100).Select(e => pane.IsSearch ? e.Path : e.Name)))
                  .Append(sel.Count > 100 ? " | ..." : "").Append('\n');
            var items = pane.Entries.Where(e => e.Kind != EntryKind.Up).ToList();
            sb.Append("Listing: ").Append(items.Count).Append(" items");
            if (items.Count > MaxListed) sb.Append(" (only the first ").Append(MaxListed).Append(" shown)");
            sb.Append(". Format: [D] = folder; name | size | modified\n");
            foreach (var e in items.Take(MaxListed))
            {
                sb.Append(e.IsDir ? "[D] " : "");
                sb.Append(pane.IsSearch ? e.Path : e.Name);
                if (e.Kind == EntryKind.Drive) sb.Append(" | ").Append(e.Extra).Append(" | free ").Append(Shell.Size(e.Free)).Append(" of ").Append(Shell.Size(e.Size));
                else
                {
                    sb.Append(" | ").Append(e.IsDir ? (e.Size >= 0 ? Shell.Size(e.Size) : "-") : Shell.Size(e.Size));
                    sb.Append(" | ").Append(e.Modified.ToString("yyyy-MM-dd HH:mm"));
                }
                sb.Append('\n');
            }
            sb.Append("</context>\n");
            if (sendContent)
            {
                foreach (var e in sel.Where(x => x.Kind == EntryKind.File).Take(5))
                {
                    if (e.Size > 100L * 1024 * 1024 || !Shell.IsTextFile(e.Path)) continue;
                    try
                    {
                        string t = Shell.ReadTextStart(e.Path, 16 * 1024);
                        sb.Append("<file path=\"").Append(e.Path).Append("\"").Append(e.Size > 16 * 1024 ? " truncated=\"true\"" : "").Append(">\n")
                          .Append(t).Append("\n</file>\n");
                    }
                    catch { }
                }
            }
            return sb.ToString();
        }
    }

    class PlanAction
    {
        public string Op, From, To, Text;   // From/To = percorsi completi
        public string Problem;              // null = si può fare
        public bool Renamed;                // destinazione cambiata per non sovrascrivere
        public bool Checked = true;

        public string Describe(string baseDir)
        {
            Func<string, string> rel = p =>
            {
                if (string.IsNullOrEmpty(p)) return "";
                if (!string.IsNullOrEmpty(baseDir) && Files.IsInside(p, baseDir) && !Files.Same(p, baseDir)) return p.Substring(baseDir.TrimEnd('\\').Length + 1);
                return p;
            };
            switch (Op)
            {
                case "mkdir": return L.T("Nuova cartella", "New folder") + "  " + rel(To);
                case "move": return L.T("Sposta", "Move") + "  " + rel(From) + "  →  " + rel(To);
                case "rename": return L.T("Rinomina", "Rename") + "  " + rel(From) + "  →  " + Path.GetFileName(To);
                case "copy": return L.T("Copia", "Copy") + "  " + rel(From) + "  →  " + rel(To);
                case "delete": return L.T("Nel Cestino", "To Recycle Bin") + "  " + rel(From);
                case "write": return L.T("Nuovo file", "New file") + "  " + rel(To) + "  (" + (Text ?? "").Length + " " + L.T("caratteri", "characters") + ")";
            }
            return Op;
        }
    }

    class AssistantReply
    {
        public string Say = "";
        public List<PlanAction> Actions = new List<PlanAction>();
        public List<string> Select = new List<string>();
        public SearchSpec Search;
        public string Navigate;
        public bool IsJson;
    }

    static class ReplyParser
    {
        public static string StripFences(string t)
        {
            if (t == null) return null;
            t = t.Trim();
            if (t.StartsWith("```"))
            {
                int nl = t.IndexOf('\n');
                if (nl > 0) t = t.Substring(nl + 1);
                if (t.EndsWith("```")) t = t.Substring(0, t.Length - 3);
            }
            return t;
        }

        static string Resolve(string baseDir, string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return null;
            p = p.Trim().Replace('/', '\\');
            bool dirMark = p.EndsWith("\\");
            if (!Path.IsPathRooted(p))
            {
                if (string.IsNullOrEmpty(baseDir)) return null;
                p = Path.Combine(baseDir, p);
            }
            try { p = Path.GetFullPath(p); } catch { return null; }
            if (dirMark && !p.EndsWith("\\")) p += "\\";
            return p;
        }

        public static AssistantReply Parse(string text, string baseDir)
        {
            var r = new AssistantReply();
            var o = AiJson.ExtractObject(StripFences(text)) as IDictionary<string, object>;
            if (o == null) { r.Say = (text ?? "").Trim(); return r; }
            r.IsJson = true;
            r.Say = AiJson.Str(o, "say") ?? AiJson.Str(o, "message") ?? "";
            var acts = AiJson.Get(o, "actions") as IList;
            if (acts != null)
                foreach (var a in acts)
                {
                    string op = (AiJson.Str(a, "op") ?? "").ToLowerInvariant();
                    var pa = new PlanAction { Op = op };
                    switch (op)
                    {
                        case "mkdir": pa.To = Resolve(baseDir, AiJson.Str(a, "path") ?? AiJson.Str(a, "to")); break;
                        case "move":
                        case "copy":
                            pa.From = Resolve(baseDir, AiJson.Str(a, "from") ?? AiJson.Str(a, "path"));
                            pa.To = Resolve(baseDir, AiJson.Str(a, "to"));
                            if (pa.From != null && pa.To != null && pa.To.EndsWith("\\")) pa.To = Path.Combine(pa.To, Path.GetFileName(pa.From.TrimEnd('\\')));
                            break;
                        case "rename":
                            pa.From = Resolve(baseDir, AiJson.Str(a, "from") ?? AiJson.Str(a, "path"));
                            string name = AiJson.Str(a, "name") ?? AiJson.Str(a, "to");
                            if (pa.From != null && name != null)
                            {
                                name = Path.GetFileName(name.Replace('/', '\\').TrimEnd('\\'));
                                pa.To = Path.Combine(Path.GetDirectoryName(pa.From.TrimEnd('\\')), name);
                                string bad = Files.BadName(name);
                                if (bad != null) pa.Problem = bad;
                            }
                            break;
                        case "delete":
                        case "trash":
                            pa.Op = "delete";
                            pa.From = Resolve(baseDir, AiJson.Str(a, "path") ?? AiJson.Str(a, "from"));
                            break;
                        case "write":
                            pa.To = Resolve(baseDir, AiJson.Str(a, "path") ?? AiJson.Str(a, "to"));
                            pa.Text = AiJson.Str(a, "text") ?? "";
                            break;
                        default:
                            pa.Problem = L.F("operazione sconosciuta «{0}»", "unknown operation \"{0}\"", op);
                            break;
                    }
                    if (pa.From != null) pa.From = pa.From.TrimEnd('\\');
                    if (pa.To != null && pa.To.Length > 3) pa.To = pa.To.TrimEnd('\\');
                    r.Actions.Add(pa);
                }
            var sel = AiJson.Get(o, "select") as IList;
            if (sel != null) foreach (var s in sel) if (s is string) r.Select.Add((string)s);
            var se = AiJson.Get(o, "search") as IDictionary<string, object>;
            if (se != null)
            {
                var spec = new SearchSpec
                {
                    Root = Resolve(baseDir, AiJson.Str(se, "root")) ?? baseDir,
                    Name = AiJson.Str(se, "name") ?? "",
                    Contains = AiJson.Str(se, "contains") ?? "",
                    Recursive = !(AiJson.Get(se, "recursive") is bool) || (bool)AiJson.Get(se, "recursive"),
                    OnlyFolders = AiJson.Get(se, "only_folders") is bool && (bool)AiJson.Get(se, "only_folders"),
                    Hidden = AiJson.Get(se, "hidden") is bool && (bool)AiJson.Get(se, "hidden")
                };
                long v;
                if (long.TryParse(AiJson.Str(se, "min_bytes") ?? "", NumberStyles.Any, CultureInfo.InvariantCulture, out v) && v > 0) spec.MinSize = v;
                if (long.TryParse(AiJson.Str(se, "max_bytes") ?? "", NumberStyles.Any, CultureInfo.InvariantCulture, out v) && v > 0) spec.MaxSize = v;
                DateTime d;
                if (DateTime.TryParse(AiJson.Str(se, "modified_after") ?? "", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) spec.After = d;
                if (DateTime.TryParse(AiJson.Str(se, "modified_before") ?? "", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) spec.Before = d.Date.AddDays(1).AddTicks(-1);
                if (spec.Root != null) spec.Root = spec.Root.TrimEnd('\\').Length <= 2 ? spec.Root : spec.Root.TrimEnd('\\');
                string meaning = AiJson.Str(se, "meaning");
                if (!string.IsNullOrWhiteSpace(meaning))
                {
                    spec.Semantic = meaning.Trim();
                    spec.SemScope = string.IsNullOrWhiteSpace(AiJson.Str(se, "root")) ? null : spec.Root;   // senza "root": tutto l'indice
                    spec.Contains = "";
                }
                r.Search = spec;
            }
            string nav = AiJson.Str(o, "navigate");
            if (!string.IsNullOrWhiteSpace(nav)) r.Navigate = Resolve(baseDir, nav);
            return r;
        }
    }

    static class Plan
    {
        // Controlla il piano simulando le operazioni in ordine: sorgenti mancanti, destinazioni occupate (si aggiunge " (2)"),
        // cartelle di sistema. Le cartelle create da mkdir valgono per le azioni successive.
        public static void Check(List<PlanAction> actions)
        {
            var created = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Func<string, bool> exists = p => (Files.Exists(p) || created.Contains(p) || taken.Contains(p)) && !gone.Contains(p);
            foreach (var a in actions)
            {
                if (a.Problem != null) continue;
                if ((a.Op == "move" || a.Op == "copy" || a.Op == "rename" || a.Op == "delete") && a.From == null) { a.Problem = L.T("percorso mancante", "missing path"); continue; }
                if ((a.Op == "move" || a.Op == "copy" || a.Op == "rename" || a.Op == "mkdir" || a.Op == "write") && a.To == null) { a.Problem = L.T("destinazione mancante", "missing destination"); continue; }
                if (a.From != null && !exists(a.From)) { a.Problem = L.T("non esiste", "does not exist"); continue; }
                if (a.From != null && FileOps.Protected(a.From) || a.To != null && FileOps.Protected(a.To)) { a.Problem = L.T("cartella di sistema: non si tocca", "system folder: left alone"); continue; }
                if (a.From != null && a.To != null && Files.IsInside(a.To, a.From) && !Files.Same(a.To, a.From)) { a.Problem = L.T("dentro sé stessa", "into itself"); continue; }
                switch (a.Op)
                {
                    case "mkdir":
                        created.Add(a.To);
                        break;
                    case "move":
                    case "rename":
                    case "copy":
                        if (Files.Same(a.From, a.To) && a.From == a.To) { a.Problem = L.T("nessun cambiamento", "no change"); break; }
                        if (exists(a.To) && !Files.Same(a.From, a.To))
                        {
                            string u = a.To;
                            for (int i = 2; exists(u); i++)
                                u = Path.Combine(Path.GetDirectoryName(a.To), Path.GetFileNameWithoutExtension(a.To) + " (" + i + ")" + Path.GetExtension(a.To));
                            a.To = u;
                            a.Renamed = true;
                        }
                        taken.Add(a.To);
                        if (a.Op != "copy") { gone.Add(a.From); taken.Remove(a.From); }
                        break;
                    case "delete":
                        gone.Add(a.From);
                        break;
                    case "write":
                        if (exists(a.To)) { a.Problem = L.T("esiste già: non si sovrascrive", "already exists: not overwritten"); break; }
                        string bad = Files.BadName(Path.GetFileName(a.To));
                        if (bad != null) { a.Problem = bad; break; }
                        taken.Add(a.To);
                        break;
                }
            }
            foreach (var a in actions) if (a.Problem != null) a.Checked = false;
        }

        // Esegue le azioni spuntate; restituisce il riepilogo. Tutto finisce in un solo passo di "annulla".
        public static string Run(IWin32Window owner, List<PlanAction> actions, string label, List<string> touched)
        {
            var step = new UndoStep { Label = label };
            int ok = 0;
            var errors = new List<string>();
            var trash = new List<string>();
            foreach (var a in actions.Where(x => x.Checked && x.Problem == null))
            {
                try
                {
                    switch (a.Op)
                    {
                        case "mkdir":
                            if (!Directory.Exists(a.To))
                            {
                                // si registrano solo le cartelle create davvero (per annullare)
                                var missing = new List<string>();
                                for (string d = a.To; !string.IsNullOrEmpty(d) && !Directory.Exists(d); d = Path.GetDirectoryName(d)) missing.Insert(0, d);
                                Directory.CreateDirectory(a.To);
                                step.Created.AddRange(missing.Take(1));
                            }
                            break;
                        case "move":
                        case "rename":
                            if (Files.Exists(a.To) && !Files.Same(a.From, a.To)) a.To = Files.Unique(a.To);
                            string parent = Path.GetDirectoryName(a.To);
                            if (!Directory.Exists(parent)) { Directory.CreateDirectory(parent); step.Created.Add(parent); }
                            FileOps.MovePath(a.From, a.To);
                            step.Moves.Add(new KeyValuePair<string, string>(a.From, a.To));
                            break;
                        case "copy":
                            if (Files.Exists(a.To)) a.To = Files.Unique(a.To);
                            FileOps.CopyPath(a.From, a.To);
                            step.Created.Add(a.To);
                            break;
                        case "delete":
                            trash.Add(a.From);
                            break;
                        case "write":
                            if (Files.Exists(a.To)) throw new IOException(L.T("esiste già", "already exists"));
                            Directory.CreateDirectory(Path.GetDirectoryName(a.To));
                            File.WriteAllText(a.To, a.Text ?? "", new UTF8Encoding(false));
                            step.Created.Add(a.To);
                            break;
                    }
                    if (a.To != null) touched.Add(a.To);
                    ok++;
                }
                catch (Exception ex) { errors.Add(Path.GetFileName(a.From ?? a.To) + ": " + ex.Message); }
            }
            if (trash.Count > 0 && !Shell.Delete(owner, trash, false)) errors.Add(L.T("Cestino: operazione non completata", "Recycle Bin: operation not completed"));
            Journal.Push(step);
            string msg = L.F("Fatto: {0} operazioni.", "Done: {0} operations.", ok);
            if (trash.Count > 0) msg += " " + L.F("{0} elementi nel Cestino.", "{0} items moved to the Recycle Bin.", trash.Count);
            if (!step.Empty) msg += " " + L.T("Ctrl+Z per annullare.", "Ctrl+Z to undo.");
            if (errors.Count > 0) msg += "\n" + L.F("{0} errori:", "{0} errors:", errors.Count) + "\n" + string.Join("\n", errors.Take(8)) + (errors.Count > 8 ? "\n…" : "");
            return msg;
        }
    }

    // Finestra del piano: l'utente vede ogni operazione, toglie le spunte che non vuole e conferma
    class PlanForm : Form
    {
        readonly ListView list = new ListView { View = View.Details, CheckBoxes = true, FullRowSelect = true, Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable };

        public PlanForm(string say, List<PlanAction> actions, string baseDir)
        {
            Text = L.T("Piano dell'assistente", "Assistant's plan");
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9f);
            ClientSize = new Size(760, 480);
            MinimizeBox = false;
            ShowInTaskbar = false;
            var head = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 64, Padding = new Padding(10, 8, 10, 4), Text = say, AutoEllipsis = true };
            int ok = actions.Count(a => a.Problem == null), bad = actions.Count - ok;
            var note = new Label
            {
                Dock = DockStyle.Top, Height = 24, Padding = new Padding(10, 2, 10, 0), ForeColor = Color.DimGray,
                Text = L.F("{0} operazioni", "{0} operations", actions.Count) + (bad > 0 ? "  ·  " + L.F("{0} non eseguibili (senza spunta)", "{0} not possible (unticked)", bad) : "")
                     + "  ·  " + L.T("Le eliminazioni vanno nel Cestino; il resto si annulla con Ctrl+Z.", "Deletions go to the Recycle Bin; the rest can be undone with Ctrl+Z.")
            };
            list.Columns.Add(L.T("Operazione", "Operation"), 560);
            list.Columns.Add(L.T("Note", "Notes"), 170);
            foreach (var a in actions)
            {
                var it = new ListViewItem(a.Describe(baseDir)) { Tag = a, Checked = a.Checked };
                it.SubItems.Add(a.Problem ?? (a.Renamed ? L.T("nome cambiato: esisteva già", "renamed: name was taken") : ""));
                if (a.Problem != null) it.ForeColor = Color.Gray;
                else if (a.Op == "delete") it.ForeColor = Color.Firebrick;
                list.Items.Add(it);
            }
            list.ItemCheck += (s, e) => { var a = (PlanAction)list.Items[e.Index].Tag; if (a.Problem != null) e.NewValue = CheckState.Unchecked; };
            list.ItemChecked += (s, e) => ((PlanAction)e.Item.Tag).Checked = e.Item.Checked;
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var run = new Button { Text = L.T("Esegui", "Run"), AutoSize = true, MinimumSize = new Size(100, 30), DialogResult = DialogResult.OK };
            var cancel = new Button { Text = L.T("Annulla", "Cancel"), AutoSize = true, MinimumSize = new Size(90, 30), DialogResult = DialogResult.Cancel };
            var all = new Button { Text = L.T("Tutte", "All"), AutoSize = true, MinimumSize = new Size(70, 30) };
            var none = new Button { Text = L.T("Nessuna", "None"), AutoSize = true, MinimumSize = new Size(70, 30) };
            all.Click += delegate { foreach (ListViewItem it in list.Items) if (((PlanAction)it.Tag).Problem == null) it.Checked = true; };
            none.Click += delegate { foreach (ListViewItem it in list.Items) it.Checked = false; };
            bottom.Controls.AddRange(new Control[] { run, cancel, none, all });
            AcceptButton = run; CancelButton = cancel;
            Controls.Add(list);
            Controls.Add(note);
            Controls.Add(head);
            Controls.Add(bottom);
            Resize += delegate { list.Columns[0].Width = Math.Max(200, list.ClientSize.Width - list.Columns[1].Width - 4); };
        }
    }
}
