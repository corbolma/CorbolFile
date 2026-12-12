// Strumenti: rinomina più file (come il Multi-Rename di Total Commander e il Bulk Rename di Thunar, più l'IA),
// uso del disco (come ncdu, Filelight, Baobab), file duplicati (come fdupes e Czkawka), ricerca avanzata.
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CorbolFile
{
    static class Ui
    {
        public static void Setup(Form f, string title, int w, int h)
        {
            f.Text = title;
            f.StartPosition = FormStartPosition.CenterParent;
            f.AutoScaleDimensions = new SizeF(96f, 96f);
            f.AutoScaleMode = AutoScaleMode.Dpi;
            f.Font = new Font("Segoe UI", 9f);
            f.ClientSize = new Size(w, h);
            f.MinimizeBox = false;
            f.ShowInTaskbar = false;
            f.BackColor = Color.White;
        }

        public static string Prompt(IWin32Window owner, string title, string text, string value)
        {
            using (var f = new Form { FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false })
            {
                Setup(f, title, 420, 140);
                var lbl = new Label { Text = text, AutoSize = false, Location = new Point(12, 10), Size = new Size(396, 40) };
                var txt = new TextBox { Location = new Point(12, 54), Width = 396, Text = value ?? "" };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(216, 96), Size = new Size(92, 28) };
                var cancel = new Button { Text = L.T("Annulla", "Cancel"), DialogResult = DialogResult.Cancel, Location = new Point(316, 96), Size = new Size(92, 28) };
                f.Controls.AddRange(new Control[] { lbl, txt, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                f.Shown += delegate
                {
                    txt.Focus();
                    int dot = txt.Text.LastIndexOf('.');
                    txt.Select(0, dot > 0 ? dot : txt.Text.Length);
                };
                return f.ShowDialog(owner) == DialogResult.OK ? txt.Text : null;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    class BulkRenameForm : Form
    {
        readonly List<Entry> files;
        readonly TextBox tPattern = new TextBox { Text = "[N]" }, tFind = new TextBox(), tReplace = new TextBox(), tAi = new TextBox();
        readonly CheckBox chRegex = new CheckBox { Text = L.T("Espressione regolare", "Regular expression"), AutoSize = true };
        readonly ComboBox cCase = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        readonly NumericUpDown nStart = new NumericUpDown { Minimum = 0, Maximum = 999999, Value = 1, Width = 70 }, nStep = new NumericUpDown { Minimum = 1, Maximum = 1000, Value = 1, Width = 60 };
        readonly ListView preview = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        readonly Label lbInfo = new Label { AutoSize = false, ForeColor = Color.DimGray, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        readonly Button btAi = new Button { Text = L.T("Chiedi all'IA", "Ask the AI"), AutoSize = true }, btApply = new Button { Text = L.T("Rinomina", "Rename"), AutoSize = true, MinimumSize = new Size(100, 30) };
        List<string> aiNames;
        List<string> result = new List<string>();
        CancellationTokenSource aiCancel;

        public BulkRenameForm(List<Entry> files)
        {
            this.files = files;
            Ui.Setup(this, L.F("Rinomina {0} elementi", "Rename {0} items", files.Count), 820, 560);
            MinimumSize = new Size(640, 420);
            var grid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 170, ColumnCount = 4, Padding = new Padding(10, 10, 10, 0) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            Func<string, Label> lab = t => new Label { Text = t, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 4, 0, 0) };
            foreach (var t in new[] { tPattern, tFind, tReplace, tAi }) t.Dock = DockStyle.Fill;
            cCase.Items.AddRange(new object[] { L.T("invariato", "unchanged"), L.T("minuscolo", "lowercase"), L.T("MAIUSCOLO", "UPPERCASE"), L.T("Iniziali Maiuscole", "Title Case") });
            cCase.SelectedIndex = 0;
            var counter = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            counter.Controls.AddRange(new Control[] { nStart, new Label { Text = L.T("passo", "step"), AutoSize = true, Padding = new Padding(4, 6, 0, 0) }, nStep });
            grid.Controls.Add(lab(L.T("Nome:", "Name:")), 0, 0); grid.Controls.Add(tPattern, 1, 0);
            grid.Controls.Add(lab(L.T("Maiuscole:", "Case:")), 2, 0); grid.Controls.Add(cCase, 3, 0);
            grid.Controls.Add(lab(L.T("Cerca:", "Find:")), 0, 1); grid.Controls.Add(tFind, 1, 1);
            grid.Controls.Add(lab(L.T("Sostituisci con:", "Replace with:")), 2, 1); grid.Controls.Add(tReplace, 3, 1);
            grid.Controls.Add(lab(""), 0, 2); grid.Controls.Add(chRegex, 1, 2);
            grid.Controls.Add(lab(L.T("Contatore [C]:", "Counter [C]:")), 2, 2); grid.Controls.Add(counter, 3, 2);
            var help = new Label
            {
                AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(760, 0),
                Text = L.T("Segnaposto: [N] nome senza estensione · [E] estensione · [C] contatore ([C:3] = 001) · [D] data di modifica · [T] ora · [P] cartella. Esempio: «Vacanze [D] [C:2]»",
                           "Placeholders: [N] name without extension · [E] extension · [C] counter ([C:3] = 001) · [D] modified date · [T] time · [P] folder. Example: \"Holiday [D] [C:2]\"")
            };
            grid.Controls.Add(help, 0, 3); grid.SetColumnSpan(help, 4);
            grid.Controls.Add(lab("🤖 " + L.T("Con l'IA:", "With AI:")), 0, 4); grid.Controls.Add(tAi, 1, 4); grid.SetColumnSpan(tAi, 2); grid.Controls.Add(btAi, 3, 4);
            tAi.Text = "";
            new ToolTip().SetToolTip(tAi, L.T("Es. «data ISO all'inizio, poi il titolo del documento, tutto minuscolo con trattini»", "E.g. \"ISO date first, then the document title, lowercase with dashes\""));

            preview.Columns.Add(L.T("Nome attuale", "Current name"), 360);
            preview.Columns.Add(L.T("Nuovo nome", "New name"), 400);
            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 48, ColumnCount = 3, Padding = new Padding(10, 6, 10, 8) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var cancel = new Button { Text = L.T("Chiudi", "Close"), AutoSize = true, MinimumSize = new Size(90, 30), DialogResult = DialogResult.Cancel };
            bottom.Controls.Add(lbInfo, 0, 0); bottom.Controls.Add(btApply, 1, 0); bottom.Controls.Add(cancel, 2, 0);
            CancelButton = cancel;
            var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 0) };
            host.Controls.Add(preview);
            Controls.Add(host);
            Controls.Add(grid);
            Controls.Add(bottom);

            foreach (var t in new[] { tPattern, tFind, tReplace }) t.TextChanged += delegate { aiNames = null; Compute(); };
            chRegex.CheckedChanged += delegate { aiNames = null; Compute(); };
            cCase.SelectedIndexChanged += delegate { aiNames = null; Compute(); };
            nStart.ValueChanged += delegate { aiNames = null; Compute(); };
            nStep.ValueChanged += delegate { aiNames = null; Compute(); };
            btAi.Click += delegate { AskAi(); };
            tAi.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AskAi(); } };
            btApply.Click += delegate { Apply(); };
            FormClosing += delegate { if (aiCancel != null) aiCancel.Cancel(); };
            Resize += delegate { preview.Columns[1].Width = Math.Max(150, preview.ClientSize.Width - preview.Columns[0].Width - 4); };
            Compute();
        }

        string Expand(Entry e, int i)
        {
            string stem = e.IsDir ? e.Name : Path.GetFileNameWithoutExtension(e.Name);
            string ext = e.IsDir ? "" : Path.GetExtension(e.Name).TrimStart('.');
            long counter = (long)nStart.Value + i * (long)nStep.Value;
            string s = Regex.Replace(tPattern.Text, @"\[(N|E|D|T|P|C)(?::(\d+))?\]", m =>
            {
                switch (m.Groups[1].Value)
                {
                    case "N": return stem;
                    case "E": return ext;
                    case "D": return e.Modified.ToString("yyyy-MM-dd");
                    case "T": return e.Modified.ToString("HH.mm.ss");
                    case "P": return Path.GetFileName(Path.GetDirectoryName(e.Path.TrimEnd('\\')));
                    default: return counter.ToString(new string('0', m.Groups[2].Success ? Math.Min(9, int.Parse(m.Groups[2].Value)) : 1));
                }
            });
            if (tFind.Text.Length > 0)
            {
                if (chRegex.Checked)
                {
                    try { s = Regex.Replace(s, tFind.Text, tReplace.Text); } catch { }
                }
                else s = s.Replace(tFind.Text, tReplace.Text);
            }
            switch (cCase.SelectedIndex)
            {
                case 1: s = s.ToLowerInvariant(); ext = ext.ToLowerInvariant(); break;
                case 2: s = s.ToUpperInvariant(); break;
                case 3: s = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(s.ToLower()); break;
            }
            // se il modello non contiene [E] l'estensione resta quella di prima
            if (!e.IsDir && ext.Length > 0 && !tPattern.Text.Contains("[E]")) s += "." + (cCase.SelectedIndex == 1 ? ext.ToLowerInvariant() : ext);
            return s.Trim();
        }

        void Compute()
        {
            result = new List<string>();
            for (int i = 0; i < files.Count; i++) result.Add(aiNames != null ? aiNames[i] : Expand(files[i], i));
            preview.BeginUpdate();
            preview.Items.Clear();
            int changed = 0, bad = 0;
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                string dir = Path.GetDirectoryName(files[i].Path.TrimEnd('\\'));
                string key = Path.Combine(dir, result[i]);
                seen[key] = seen.ContainsKey(key) ? seen[key] + 1 : 1;
            }
            var own = new HashSet<string>(files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                var it = new ListViewItem(files[i].Name);
                it.SubItems.Add(result[i]);
                string dir = Path.GetDirectoryName(files[i].Path.TrimEnd('\\'));
                string target = Path.Combine(dir, result[i]);
                string err = Files.BadName(result[i]);
                if (err == null && seen[target] > 1) err = L.T("nome doppio", "duplicate name");
                if (err == null && Files.Exists(target) && !own.Contains(target)) err = L.T("esiste già", "already exists");
                if (err != null) { it.ForeColor = Color.Firebrick; it.ToolTipText = err; it.SubItems[1].Text += "   ⚠ " + err; bad++; }
                else if (result[i] != files[i].Name) { it.SubItems[1].ForeColor = Color.FromArgb(21, 128, 61); changed++; }
                it.UseItemStyleForSubItems = err != null;
                preview.Items.Add(it);
            }
            preview.EndUpdate();
            lbInfo.Text = L.F("{0} da rinominare", "{0} to rename", changed) + (bad > 0 ? "  ·  " + L.F("{0} con problemi", "{0} with problems", bad) : "") + (aiNames != null ? "  ·  🤖 " + L.T("nomi proposti dall'IA", "names proposed by the AI") : "");
            btApply.Enabled = changed > 0 && bad == 0;
        }

        void AskAi()
        {
            if (aiCancel != null) { aiCancel.Cancel(); return; }
            string instr = tAi.Text.Trim();
            if (instr.Length == 0) { tAi.Focus(); return; }
            var cts = aiCancel = new CancellationTokenSource();
            btAi.Text = L.T("Ferma", "Stop");
            lbInfo.Text = "⏳ " + L.T("L'assistente sta pensando…", "The assistant is thinking…");
            bool content = AiSettings.SendImage;
            Task.Factory.StartNew(() =>
            {
                string say, error;
                var names = AiRename.Run(files, instr, content, cts.Token, out say, out error);
                return Tuple.Create(names, say, error);
            }, TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                aiCancel = null;
                if (IsDisposed) return;
                btAi.Text = L.T("Chiedi all'IA", "Ask the AI");
                if (t.IsFaulted) { lbInfo.Text = t.Exception.GetBaseException().Message; return; }
                if (t.Result.Item1 == null) { Compute(); lbInfo.Text = "⚠ " + t.Result.Item3; return; }
                aiNames = t.Result.Item1.Select(n => n.Trim()).ToList();
                Compute();
                if (!string.IsNullOrEmpty(t.Result.Item2)) lbInfo.Text += "  ·  " + t.Result.Item2;
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // In due passaggi (prima nomi temporanei) così anche gli scambi "a"↔"b" funzionano; un solo "annulla"
        void Apply()
        {
            var step = new UndoStep { Label = L.F("rinomina {0} elementi", "rename {0} items", files.Count) };
            var temp = new List<KeyValuePair<int, string>>();
            var errors = new List<string>();
            for (int i = 0; i < files.Count; i++)
            {
                if (result[i] == files[i].Name) continue;
                string tmp = files[i].Path.TrimEnd('\\') + ".~cfren" + i;
                try { FileOps.MovePath(files[i].Path, tmp); temp.Add(new KeyValuePair<int, string>(i, tmp)); }
                catch (Exception ex) { errors.Add(files[i].Name + ": " + ex.Message); }
            }
            foreach (var kv in temp)
            {
                var f = files[kv.Key];
                string target = Path.Combine(Path.GetDirectoryName(f.Path.TrimEnd('\\')), result[kv.Key]);
                try { FileOps.MovePath(kv.Value, target); step.Moves.Add(new KeyValuePair<string, string>(f.Path, target)); }
                catch (Exception ex)
                {
                    errors.Add(f.Name + ": " + ex.Message);
                    try { FileOps.MovePath(kv.Value, f.Path); } catch { }
                }
            }
            Journal.Push(step);
            if (errors.Count > 0) MessageBox.Show(this, string.Join("\n", errors.Take(10)), "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Uso del disco: le cartelle e i file più grandi, con barre, entrando nelle cartelle con doppio clic (come ncdu)
    class DiskUsageForm : Form
    {
        class Node
        {
            public string Path, Name;
            public long Size;
            public int Files;
            public bool IsDir;
            public Node Parent;
            public List<Node> Children = new List<Node>();
        }

        readonly ListView list = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, OwnerDraw = true, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        readonly Label head = new Label { Dock = DockStyle.Top, Height = 30, Padding = new Padding(10, 8, 10, 0), AutoEllipsis = true, Font = new Font("Segoe UI Semibold", 9.5f) };
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        Node root, current;
        public string OpenPath;   // cartella da aprire nel pannello alla chiusura

        public DiskUsageForm(string dir)
        {
            Ui.Setup(this, L.T("Uso del disco", "Disk usage") + " — " + dir, 720, 520);
            ShowInTaskbar = true;
            list.Columns.Add(L.T("Nome", "Name"), 330);
            list.Columns.Add(L.T("Dimensione", "Size"), 90, HorizontalAlignment.Right);
            list.Columns.Add("%", 180);
            list.Columns.Add(L.T("File", "Files"), 80, HorizontalAlignment.Right);
            list.SmallImageList = Shell.Small;
            list.DrawColumnHeader += (s, e) => e.DrawDefault = true;
            list.DrawSubItem += DrawSub;
            list.DoubleClick += delegate { EnterNode(); };
            list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) EnterNode();
                else if (e.KeyCode == Keys.Back && current != null && current.Parent != null) ShowNode(current.Parent);
            };
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var close = new Button { Text = L.T("Chiudi", "Close"), AutoSize = true, MinimumSize = new Size(90, 28), DialogResult = DialogResult.Cancel };
            var open = new Button { Text = L.T("Apri nel pannello", "Open in pane"), AutoSize = true, MinimumSize = new Size(120, 28) };
            var up = new Button { Text = "▲ " + L.T("Su", "Up"), AutoSize = true, MinimumSize = new Size(70, 28) };
            open.Click += delegate
            {
                var n = list.SelectedItems.Count > 0 ? (Node)list.SelectedItems[0].Tag : current;
                if (n == null) return;
                OpenPath = n.IsDir ? n.Path : n.Path;
                DialogResult = DialogResult.OK;
                Close();
            };
            up.Click += delegate { if (current != null && current.Parent != null) ShowNode(current.Parent); };
            bottom.Controls.AddRange(new Control[] { close, open, up });
            CancelButton = close;
            Controls.Add(list);
            Controls.Add(head);
            Controls.Add(bottom);
            FormClosing += delegate { cancel.Cancel(); };
            Resize += delegate { list.Columns[0].Width = Math.Max(150, list.ClientSize.Width - 350 - 4); };
            head.Text = "⏳ " + L.T("Analisi in corso…", "Scanning…");
            int scanned = 0;
            var ui = TaskScheduler.FromCurrentSynchronizationContext();
            var t = new System.Windows.Forms.Timer { Interval = 300 };
            t.Tick += delegate { if (root == null) head.Text = "⏳ " + L.F("Analisi in corso… {0} file", "Scanning… {0} files", scanned); };
            t.Start();
            Task.Factory.StartNew(() => Scan(dir, null, ref scanned), TaskCreationOptions.LongRunning).ContinueWith(r =>
            {
                t.Stop(); t.Dispose();
                if (IsDisposed || cancel.IsCancellationRequested) return;
                root = r.Result;
                ShowNode(root);
            }, ui);
        }

        Node Scan(string dir, Node parent, ref int scanned)
        {
            var n = new Node { Path = dir, Name = Path.GetFileName(dir.TrimEnd('\\')), IsDir = true, Parent = parent };
            if (n.Name.Length == 0) n.Name = dir;
            try
            {
                foreach (var fi in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    if (cancel.IsCancellationRequested) break;
                    if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    var f = fi as FileInfo;
                    if (f != null)
                    {
                        long len = 0;
                        try { len = f.Length; } catch { }
                        n.Children.Add(new Node { Path = f.FullName, Name = f.Name, Size = len, Files = 1, Parent = n });
                        n.Size += len; n.Files++;
                        Interlocked.Increment(ref scanned);
                    }
                    else
                    {
                        var c = Scan(fi.FullName, n, ref scanned);
                        n.Children.Add(c);
                        n.Size += c.Size; n.Files += c.Files;
                    }
                }
            }
            catch { }
            // i file piccoli non servono nell'elenco: restano solo i 300 elementi più grandi per cartella
            n.Children = n.Children.OrderByDescending(c => c.Size).ToList();
            if (n.Children.Count > 300) n.Children = n.Children.Take(300).ToList();
            return n;
        }

        void ShowNode(Node n)
        {
            current = n;
            head.Text = n.Path + "   ·   " + Shell.Size(n.Size) + "   ·   " + L.F("{0} file", "{0} files", n.Files);
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var c in n.Children)
            {
                var e = new Entry { Kind = c.IsDir ? EntryKind.Dir : EntryKind.File, Name = c.Name, Path = c.Path };
                var it = new ListViewItem(c.Name, Shell.IconIndex(e)) { Tag = c };
                it.SubItems.Add(Shell.Size(c.Size));
                it.SubItems.Add("");
                it.SubItems.Add(c.IsDir ? c.Files.ToString("N0") : "");
                list.Items.Add(it);
            }
            list.EndUpdate();
        }

        void EnterNode()
        {
            if (list.SelectedItems.Count == 0) return;
            var n = (Node)list.SelectedItems[0].Tag;
            if (n.IsDir && n.Children.Count > 0) ShowNode(n);
        }

        void DrawSub(object s, DrawListViewSubItemEventArgs e)
        {
            if (e.ColumnIndex != 2) { e.DrawDefault = true; return; }
            e.DrawBackground();
            var n = (Node)e.Item.Tag;
            double frac = current != null && current.Size > 0 ? (double)n.Size / current.Size : 0;
            var r = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + 4, e.Bounds.Width - 50, e.Bounds.Height - 8);
            using (var bg = new SolidBrush(Color.FromArgb(240, 240, 240))) e.Graphics.FillRectangle(bg, r);
            using (var fg = new SolidBrush(FilePane.Accent)) e.Graphics.FillRectangle(fg, r.X, r.Y, (int)(r.Width * frac), r.Height);
            TextRenderer.DrawText(e.Graphics, (frac * 100).ToString("0.0") + "%", list.Font, new Point(r.Right + 4, e.Bounds.Y + 2), Color.DimGray);
        }
    }

    // ---------------------------------------------------------------------------------------------
    // File duplicati: stessi byte (prima per dimensione, poi impronta SHA-1); si tiene il più vecchio e si propone il resto
    class DuplicatesForm : Form
    {
        readonly ListView list = new ListView { View = View.Details, FullRowSelect = true, CheckBoxes = true, Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        readonly Label head = new Label { Dock = DockStyle.Top, Height = 30, Padding = new Padding(10, 8, 10, 0), AutoEllipsis = true };
        readonly Button btTrash = new Button { Text = L.T("Sposta nel Cestino le copie spuntate", "Move ticked copies to the Recycle Bin"), AutoSize = true, MinimumSize = new Size(120, 28), Enabled = false };
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        public bool Changed;

        public DuplicatesForm(string dir)
        {
            Ui.Setup(this, L.T("File duplicati", "Duplicate files") + " — " + dir, 820, 540);
            ShowInTaskbar = true;
            list.Columns.Add(L.T("File", "File"), 300);
            list.Columns.Add(L.T("Cartella", "Folder"), 320);
            list.Columns.Add(L.T("Dimensione", "Size"), 80, HorizontalAlignment.Right);
            list.Columns.Add(L.T("Modificato", "Modified"), 110);
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var close = new Button { Text = L.T("Chiudi", "Close"), AutoSize = true, MinimumSize = new Size(90, 28), DialogResult = DialogResult.Cancel };
            bottom.Controls.AddRange(new Control[] { close, btTrash });
            CancelButton = close;
            btTrash.Click += delegate { Trash(); };
            list.DoubleClick += delegate { if (list.SelectedItems.Count > 0) Shell.ShowInExplorer((string)list.SelectedItems[0].Tag); };
            Controls.Add(list);
            Controls.Add(head);
            Controls.Add(bottom);
            FormClosing += delegate { cancel.Cancel(); };
            head.Text = "⏳ " + L.T("Ricerca dei duplicati…", "Looking for duplicates…");
            string status = "";
            var t = new System.Windows.Forms.Timer { Interval = 300 };
            t.Tick += delegate { head.Text = "⏳ " + status; };
            t.Start();
            Task.Factory.StartNew(() => Find(dir, s => status = s), TaskCreationOptions.LongRunning).ContinueWith(r =>
            {
                t.Stop(); t.Dispose();
                if (IsDisposed || cancel.IsCancellationRequested) return;
                Fill(r.Result);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        List<List<FileInfo>> Find(string dir, Action<string> status)
        {
            var bySize = new Dictionary<long, List<FileInfo>>();
            int n = 0;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0 && !cancel.IsCancellationRequested)
            {
                string d = stack.Pop();
                try
                {
                    foreach (var fi in new DirectoryInfo(d).EnumerateFileSystemInfos())
                    {
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        var f = fi as FileInfo;
                        if (f == null) { stack.Push(fi.FullName); continue; }
                        if (f.Length < 1) continue;
                        List<FileInfo> l;
                        if (!bySize.TryGetValue(f.Length, out l)) bySize[f.Length] = l = new List<FileInfo>();
                        l.Add(f);
                        if (++n % 500 == 0) status(L.F("{0} file esaminati…", "{0} files examined…", n));
                    }
                }
                catch { }
            }
            var groups = new List<List<FileInfo>>();
            var candidates = bySize.Values.Where(l => l.Count > 1).ToList();
            int done = 0;
            foreach (var l in candidates)
            {
                if (cancel.IsCancellationRequested) break;
                status(L.F("Confronto dei contenuti: {0} di {1} gruppi…", "Comparing contents: {0} of {1} groups…", ++done, candidates.Count));
                var byHash = new Dictionary<string, List<FileInfo>>();
                foreach (var f in l)
                {
                    try
                    {
                        string h = Files.Hash(f.FullName);
                        List<FileInfo> g;
                        if (!byHash.TryGetValue(h, out g)) byHash[h] = g = new List<FileInfo>();
                        g.Add(f);
                    }
                    catch { }
                }
                groups.AddRange(byHash.Values.Where(g => g.Count > 1));
            }
            return groups.OrderByDescending(g => g[0].Length * (g.Count - 1)).ToList();
        }

        void Fill(List<List<FileInfo>> groups)
        {
            long waste = groups.Sum(g => g[0].Length * (g.Count - 1));
            head.Text = groups.Count == 0 ? L.T("Nessun duplicato trovato.", "No duplicates found.")
                : L.F("{0} gruppi di file uguali · {1} recuperabili. Spuntate le copie (si tiene la più vecchia); doppio clic per vederle in Esplora file.",
                      "{0} groups of identical files · {1} can be freed. The copies are ticked (the oldest is kept); double-click to see them in Explorer.", groups.Count, Shell.Size(waste));
            list.BeginUpdate();
            int gi = 0;
            foreach (var g in groups.Take(2000))
            {
                var color = gi++ % 2 == 0 ? Color.White : Color.FromArgb(250, 247, 240);
                var sorted = g.OrderBy(f => f.LastWriteTime).ThenBy(f => f.FullName.Length).ToList();
                for (int i = 0; i < sorted.Count; i++)
                {
                    var f = sorted[i];
                    var it = new ListViewItem(f.Name) { Tag = f.FullName, Checked = i > 0, BackColor = color };
                    it.SubItems.Add(f.DirectoryName);
                    it.SubItems.Add(Shell.Size(f.Length));
                    it.SubItems.Add(f.LastWriteTime.ToString("g"));
                    list.Items.Add(it);
                }
            }
            list.EndUpdate();
            btTrash.Enabled = groups.Count > 0;
        }

        void Trash()
        {
            var paths = list.CheckedItems.Cast<ListViewItem>().Select(i => (string)i.Tag).ToList();
            if (paths.Count == 0) return;
            if (MessageBox.Show(this, L.F("Spostare {0} file nel Cestino?", "Move {0} files to the Recycle Bin?", paths.Count), "CorbolFile", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (Shell.Delete(this, paths, false))
            {
                Changed = true;
                foreach (var it in list.CheckedItems.Cast<ListViewItem>().ToList()) list.Items.Remove(it);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Ricerca avanzata (come quella di Dolphin/KFind, Catfish, Total Commander Alt+F7)
    class SearchForm : Form
    {
        readonly TextBox tName = new TextBox(), tContains = new TextBox(), tRoot = new TextBox(), tMin = new TextBox(), tMax = new TextBox();
        readonly DateTimePicker dAfter = new DateTimePicker { Format = DateTimePickerFormat.Short, ShowCheckBox = true, Checked = false, Width = 130 },
                                dBefore = new DateTimePicker { Format = DateTimePickerFormat.Short, ShowCheckBox = true, Checked = false, Width = 130 };
        readonly CheckBox chSub = new CheckBox { Text = L.T("Anche nelle sottocartelle", "Include subfolders"), Checked = true, AutoSize = true },
                          chHidden = new CheckBox { Text = L.T("Anche i file nascosti", "Include hidden files"), AutoSize = true },
                          chFolders = new CheckBox { Text = L.T("Solo cartelle", "Folders only"), AutoSize = true };
        public SearchSpec Spec;

        public SearchForm(string root, string name)
        {
            Ui.Setup(this, L.T("Cerca file", "Find files"), 520, 330);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            tRoot.Text = root; tName.Text = name ?? "";
            var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Action<string, Control> row = (l, c) =>
            {
                g.Controls.Add(new Label { Text = l, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 5, 0, 0) });
                if (c is TextBox) c.Dock = DockStyle.Fill;
                g.Controls.Add(c);
            };
            row(L.T("Nome:", "Name:"), tName);
            row(L.T("Contiene il testo:", "Containing text:"), tContains);
            row(L.T("Cerca in:", "Look in:"), tRoot);
            var sizes = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            tMin.Width = tMax.Width = 80;
            sizes.Controls.AddRange(new Control[] { tMin, new Label { Text = "–", AutoSize = true, Padding = new Padding(2, 5, 2, 0) }, tMax, new Label { Text = L.T("(es. 10 MB)", "(e.g. 10 MB)"), AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(4, 5, 0, 0) } });
            row(L.T("Dimensione:", "Size:"), sizes);
            var dates = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            dates.Controls.AddRange(new Control[] { dAfter, new Label { Text = "–", AutoSize = true, Padding = new Padding(2, 5, 2, 0) }, dBefore });
            row(L.T("Modificato:", "Modified:"), dates);
            var opts = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), FlowDirection = FlowDirection.TopDown };
            opts.Controls.AddRange(new Control[] { chSub, chHidden, chFolders });
            row("", opts);
            var hint = new Label { Text = L.T("Nome: testo contenuto o caratteri jolly, più alternative con ; (es. *.jpg;*.png)", "Name: text contained or wildcards, alternatives separated by ; (e.g. *.jpg;*.png)"), AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(480, 0) };
            g.Controls.Add(hint); g.SetColumnSpan(hint, 2);
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var cancel = new Button { Text = L.T("Annulla", "Cancel"), AutoSize = true, MinimumSize = new Size(90, 28), DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = L.T("Cerca", "Search"), AutoSize = true, MinimumSize = new Size(90, 28) };
            ok.Click += delegate { if (Build()) { DialogResult = DialogResult.OK; Close(); } };
            bottom.Controls.AddRange(new Control[] { cancel, ok });
            AcceptButton = ok; CancelButton = cancel;
            Controls.Add(g);
            Controls.Add(bottom);
        }

        public static long ParseSize(string s)
        {
            s = (s ?? "").Trim().ToUpperInvariant().Replace(",", ".");
            if (s.Length == 0) return -1;
            var m = Regex.Match(s, @"^([0-9.]+)\s*(B|K|KB|M|MB|G|GB|T|TB)?$");
            if (!m.Success) return -2;
            double v;
            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return -2;
            string u = m.Groups[2].Value;
            double k = u.StartsWith("K") ? 1024 : u.StartsWith("M") ? 1024 * 1024 : u.StartsWith("G") ? 1024.0 * 1024 * 1024 : u.StartsWith("T") ? 1024.0 * 1024 * 1024 * 1024 : 1;
            return (long)(v * k);
        }

        bool Build()
        {
            string root = Files.Normalize(tRoot.Text);
            if (!Directory.Exists(root)) { MessageBox.Show(this, L.T("La cartella in cui cercare non esiste.", "The folder to search in does not exist."), Text); return false; }
            long min = ParseSize(tMin.Text), max = ParseSize(tMax.Text);
            if (min == -2 || max == -2) { MessageBox.Show(this, L.T("Dimensione non valida: scrivi per esempio 500 KB, 10 MB, 2 GB.", "Invalid size: write e.g. 500 KB, 10 MB, 2 GB."), Text); return false; }
            Spec = new SearchSpec
            {
                Root = root, Name = tName.Text.Trim(), Contains = tContains.Text, MinSize = min, MaxSize = max,
                After = dAfter.Checked ? dAfter.Value.Date : DateTime.MinValue,
                Before = dBefore.Checked ? dBefore.Value.Date.AddDays(1).AddTicks(-1) : DateTime.MaxValue,
                Recursive = chSub.Checked, Hidden = chHidden.Checked, OnlyFolders = chFolders.Checked
            };
            return true;
        }
    }
}
