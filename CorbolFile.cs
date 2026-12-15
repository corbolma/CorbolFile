// CorbolFile: file manager a doppio pannello con un assistente IA. Per Windows.
// Idee prese dai file manager più noti:
//   - Total Commander / Midnight Commander / Double Commander / Krusader: due pannelli, tasti funzione F2-F8 in basso,
//     F5/F6 copia e sposta nell'altro pannello, Tab per cambiare pannello, Insert/Spazio per selezionare, + e - per
//     selezionare per nome, * per invertire, Ctrl+U per scambiare i pannelli, confronto tra cartelle, dimensione cartelle.
//   - Dolphin (KDE): schede, barra del percorso a briciole, filtro immediato (Ctrl+I), pannello Luoghi, Informazioni, terminale (F9? qui F9).
//   - Nautilus / Nemo / Thunar: segnalibri (Ctrl+D), Ctrl+L per scrivere il percorso, Ctrl+H per i file nascosti, rinomina multipla.
//   - ranger / lf / nnn: anteprima del file selezionato accanto all'elenco.
//   - ncdu / Filelight / Baobab: uso del disco. fdupes / Czkawka: file duplicati.
// Più l'assistente IA (stesso schema delle altre app Corbol): riordina, rinomina, cerca e spiega i file chiedendolo a parole.
// Si compila con il csc di .NET Framework 4.x incluso in Windows (build.bat). C# 5.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CorbolFile
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);

        // Deve coincidere con quello scritto dall'installer nei collegamenti (icona fissata alla barra = finestra aperta)
        public const string AppUserModelId = "CorbolFile.App";

        static ApplicationContext context;

        [STAThread]
        static void Main(string[] args)
        {
            // lettore dei file per l'indice della ricerca per significato: un processo a parte, senza finestre
            if (args.Length > 0 && args[0] == TextWorker.Arg) { TextWorker.Serve(); return; }
            try { SetProcessDPIAware(); } catch { }
            try { SetCurrentProcessExplicitAppUserModelID(AppUserModelId); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) =>
                MessageBox.Show(L.T("Si è verificato un errore:", "An error occurred:") + "\n" + e.Exception.Message, "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Settings.Load();
            L.Set(Settings.Get("lang", "auto"));
            StartLink();
            context = new ApplicationContext(new MainForm(args.FirstOrDefault(a => !a.StartsWith("/"))));
            Application.Run(context);
        }

        // Cambio di lingua: la finestra nuova prende il posto di quella vecchia senza chiudere l'app
        public static void SetMainForm(Form f) { context.MainForm = f; }

        // Comandi dalle altre app Corbol (CorbolLink.cs): open <cartella o file> mostra la cartella (e seleziona il file);
        // search <domanda> [cartella] cerca per significato
        static void StartLink()
        {
            Corbol.Link.Start("CorbolFile", L.T);
            Corbol.Link.Handle("open", delegate (List<string> a)
            {
                var f = context.MainForm as MainForm;
                if (f == null) throw new Exception("CorbolFile: no window");
                if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                f.Activate();
                f.OpenFromLink(a);
                return "ok";
            });
            // search <domanda> [cartella]: i file più vicini per significato, come TSV (path, score, snippet). Solo lettura,
            // dall'indice già fatto; gira sul thread della pipe, non su quello della finestra
            Corbol.Link.Handle("search", false, delegate (List<string> a)
            {
                if (a.Count == 0 || a[0].Trim().Length == 0) throw new Exception("search: missing query");
                string note;
                var hits = SemIndex.Query(a[0], a.Count > 1 ? a[1] : null, 15, CancellationToken.None, out note);
                if (hits.Count == 0) return note ?? "no files found";
                var sb = new StringBuilder("path\tscore\tsnippet\n");
                foreach (var h in hits)
                    sb.Append(h.Path).Append('\t').Append(h.Score.ToString("0.000", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(System.Text.RegularExpressions.Regex.Replace(h.Snippet ?? "", @"\s+", " ")).Append('\n');
                return sb.ToString();
            });
            Corbol.Link.Ready();
        }
    }

    // Impostazioni in %APPDATA%\CorbolFile\settings.txt, righe "chiave=valore"
    static class Settings
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CorbolFile");
        static readonly string Path_ = Path.Combine(Dir, "settings.txt");
        static readonly Dictionary<string, string> values = new Dictionary<string, string>();

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path_)) return;
                foreach (var ln in File.ReadAllLines(Path_, Encoding.UTF8))
                {
                    int i = ln.IndexOf('=');
                    if (i > 0) values[ln.Substring(0, i).Trim()] = ln.Substring(i + 1).Trim();
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(Path_, values.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value), new UTF8Encoding(false));
            }
            catch { }
        }

        public static string Get(string key, string def) { string v; return values.TryGetValue(key, out v) ? v : def; }
        public static void Remove(string key) { values.Remove(key); }
        public static int Get(string key, int def) { int v; return int.TryParse(Get(key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def; }
        public static bool Get(string key, bool def) { string v = Get(key, ""); return v == "1" ? true : v == "0" ? false : def; }
        public static void Set(string key, string v) { values[key] = (v ?? "").Replace("\r", " ").Replace("\n", " "); }
        public static void Set(string key, int v) { values[key] = v.ToString(CultureInfo.InvariantCulture); }
        public static void Set(string key, bool v) { values[key] = v ? "1" : "0"; }
    }

    class MainForm : Form
    {
        readonly FilePane left = new FilePane { Dock = DockStyle.Fill }, right = new FilePane { Dock = DockStyle.Fill };
        readonly SplitContainer outer = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, SplitterWidth = 5 };
        readonly SplitContainer middle = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2, SplitterWidth = 5 };
        readonly SplitContainer panes = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 5 };
        readonly TreeView places = new TreeView { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ShowLines = false, ShowRootLines = false, FullRowSelect = true, HideSelection = true, ItemHeight = 28, Indent = 12 };
        readonly TabControl side = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 12f), Padding = new Point(12, 5) };
        readonly PreviewPanel preview = new PreviewPanel { Dock = DockStyle.Fill };
        readonly AssistantPanel assistant;
        readonly ToolStrip tools = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Font = new Font("Segoe UI", 12f), Padding = new Padding(6, 4, 6, 4), RenderMode = ToolStripRenderMode.System };
        readonly TableLayoutPanel fkeys = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 36, RowCount = 1, BackColor = Color.FromArgb(240, 240, 240) };
        readonly ToolStripMenuItem mUpdAvail = new ToolStripMenuItem { Visible = false };
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        ToolStripButton tbDual, tbSide, tbUndo;
        ToolStripDropDownButton moreButton;
        FilePane active;
        bool dual = true;
        readonly ImageList placeIcons = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(16, 16) };
        readonly System.Windows.Forms.Timer previewTimer = new System.Windows.Forms.Timer { Interval = 150 };

        public MainForm(string open)
        {
            Text = "CorbolFile";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10.5f);
            KeyPreview = true;
            Size = new Size(Settings.Get("win.w", 1360), Settings.Get("win.h", 820));
            StartPosition = FormStartPosition.CenterScreen;
            if (Settings.Get("win.max", false)) WindowState = FormWindowState.Maximized;
            FilePane.ShowHidden = Settings.Get("view.hidden", false);
            FilePane.ShowUp = Settings.Get("view.up", true);

            assistant = new AssistantPanel(() => active, () => Other);
            assistant.SettingsRequested += delegate { AiDialog(); };
            assistant.FilesChanged += delegate { RefreshAll(); };

            // pannelli
            panes.Panel1.Controls.Add(left);
            panes.Panel2.Controls.Add(right);
            foreach (var p in new[] { left, right })
            {
                var pane = p;
                pane.Activated += delegate { SetActive(pane); };
                pane.SelectionChanged += delegate { if (pane == active) { previewTimer.Stop(); previewTimer.Start(); } };
                pane.PathChanged += delegate { if (pane == active) UpdateTitle(); };
                pane.FilesDropped += (files, target, effect) => Transfer(files, target, effect == DragDropEffects.Move, false);
                pane.ContextMenuRequested += (pn, pt) => ShowMenu(pn, pt);
            }
            previewTimer.Tick += delegate { previewTimer.Stop(); UpdatePreview(); };

            // luoghi
            BuildPlaces();
            // i link della Rete non hanno icona: il testo parte dove partono le icone delle altre voci
            places.DrawMode = TreeViewDrawMode.OwnerDrawText;
            places.DrawNode += (s, e) =>
            {
                if (!(e.Node.Tag is NetAction) || e.Bounds.IsEmpty) { e.DrawDefault = true; return; }
                int shift = placeIcons.ImageSize.Width + 5;
                var r = new Rectangle(e.Bounds.X - shift, e.Bounds.Y, e.Bounds.Width + shift, e.Bounds.Height);
                using (var bg = new SolidBrush(places.BackColor)) e.Graphics.FillRectangle(bg, r);
                TextRenderer.DrawText(e.Graphics, e.Node.Text, places.Font, r, e.Node.ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            };
            places.NodeMouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && e.Node.Tag is string) { active.Navigate((string)e.Node.Tag); active.List.Focus(); }
                if (e.Button == MouseButtons.Left && e.Node.Tag is NetAction) ((NetAction)e.Node.Tag).Run();
                if (e.Button == MouseButtons.Right && e.Node.Parent != null && e.Node.Parent.Name == "bm") PlaceMenu(e.Node, places.PointToScreen(e.Location));
                if (e.Button == MouseButtons.Right && e.Node.Parent != null && e.Node.Parent.Name == "net" && e.Node.Tag is string) NetPlaceMenu(e.Node, places.PointToScreen(e.Location));
            };
            NetPlaces.Changed += delegate
            {
                try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)BuildPlaces); } catch { }
            };
            // PC della rete: se CorbolIp è aperta li chiede subito (senza avviarla)
            Shown += delegate { if (NetPlaces.CorbolIpInstalled && Corbol.Link.IsRunning("CorbolIp")) NetPlaces.Search(false); };
            places.BeforeCollapse += (s, e) => e.Cancel = true;
            places.BeforeSelect += (s, e) => e.Cancel = !(e.Node.Tag is string);   // le intestazioni non si selezionano
            places.AllowDrop = true;
            places.DragOver += (s, e) =>
            {
                var n = places.GetNodeAt(places.PointToClient(new Point(e.X, e.Y)));
                e.Effect = n != null && n.Tag is string && (string)n.Tag != Files.Computer && !NetPlaces.IsServer((string)n.Tag) && e.Data.GetDataPresent(DataFormats.FileDrop)
                    ? ((e.KeyState & 8) != 0 ? DragDropEffects.Copy : DragDropEffects.Move) : DragDropEffects.None;
            };
            places.DragDrop += (s, e) =>
            {
                var n = places.GetNodeAt(places.PointToClient(new Point(e.X, e.Y)));
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (n != null && n.Tag is string && files != null) Transfer(files, (string)n.Tag, e.Effect == DragDropEffects.Move, false);
            };
            var placesHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(248, 248, 248), Padding = new Padding(4, 6, 0, 0) };
            places.BackColor = placesHost.BackColor;
            placesHost.Controls.Add(places);

            // pannello laterale: assistente e anteprima
            var pAssist = new TabPage("🤖 " + L.T("Assistente", "Assistant")) { BackColor = Color.White };
            var pPreview = new TabPage("👁 " + L.T("Anteprima", "Preview")) { BackColor = Color.White };
            pAssist.Controls.Add(assistant);
            assistant.Dock = DockStyle.Fill;
            pPreview.Controls.Add(preview);
            side.TabPages.Add(pAssist);
            side.TabPages.Add(pPreview);
            side.SelectedIndex = Settings.Get("side.tab", 0) == 1 ? 1 : 0;
            side.SelectedIndexChanged += delegate { UpdatePreview(); };

            middle.Panel1.Controls.Add(panes);
            middle.Panel2.Controls.Add(side);
            outer.Panel1.Controls.Add(placesHost);
            outer.Panel2.Controls.Add(middle);

            BuildToolbar();
            UpdateWebDot();
            BuildFKeys();
            Controls.Add(outer);
            Controls.Add(fkeys);
            Controls.Add(tools);

            Journal.Changed += OnJournal;
            Files.NetDrivesChanged += OnNetDrives;
            Shown += delegate { if (netPending) { netPending = false; OnNetDrives(); } };
            FormClosed += delegate { Journal.Changed -= OnJournal; Updater.Available -= OnUpdateAvailable; Files.NetDrivesChanged -= OnNetDrives; };
            FormClosing += delegate { SaveState(); SemIndex.Shutdown(); };

            Load += delegate
            {
                outer.SplitterDistance = Settings.Get("win.places", 170);
                middle.SplitterDistance = Math.Max(400, middle.Width - Settings.Get("win.side", 340));
                RestorePanes(open);
                dual = Settings.Get("view.dual", true);
                SetDual(dual);
                middle.Panel2Collapsed = !Settings.Get("side.visible", true);
                tbSide.Checked = !middle.Panel2Collapsed;
                panes.SplitterDistance = Math.Max(200, panes.Width / 2);
                SetActive(left);
                left.List.Focus();
                SemIndex.Start();   // indice per la ricerca per significato: in background, parte dopo 20 secondi
                Updater.Available += OnUpdateAvailable;
                if (Updater.Version != null) OnUpdateAvailable();
                else Updater.CheckIfDue(this);
                OnJournal();
            };
        }

        FilePane Other { get { return dual ? (active == left ? right : left) : null; } }

        void SetActive(FilePane p)
        {
            if (p == active) return;
            active = p;
            left.SetActive(p == left);
            right.SetActive(p == right);
            UpdateTitle();
            UpdatePreview();
        }

        void UpdateTitle()
        {
            if (active == null) return;
            Text = (active.IsComputer ? Files.ComputerName : active.Path) + " — CorbolFile";
        }

        void UpdatePreview()
        {
            if (middle.Panel2Collapsed || side.SelectedIndex != 1 || active == null) return;
            var sel = active.Selected(false);
            var f = sel.Count == 1 ? sel[0] : sel.Count == 0 ? active.Current : sel[0];
            preview.Show(f, sel.Count, sel.Where(e => e.Size > 0 && e.Kind != EntryKind.Drive).Sum(e => e.Size));
            var targets = sel.Count > 0 ? active.SelectedPaths()
                : f != null && (f.Kind == EntryKind.File || f.Kind == EntryKind.Dir) ? new List<string> { f.Path } : null;
            preview.SetTargets(targets);
        }

        // ---------- sessione: schede e cartelle dei due pannelli ----------

        void RestorePanes(string open)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var pair in new[] { Tuple.Create(left, "left", home), Tuple.Create(right, "right", Shell.Downloads) })
            {
                var paths = Settings.Get("pane." + pair.Item2 + ".tabs", "").Split('|').Where(x => x.Length > 0).ToList();
                if (paths.Count == 0) paths.Add(pair.Item3);
                var ok = paths.Select(x => x == "::pc" ? Files.Computer : x).Select(x => x == Files.Computer || Files.DirExistsQuick(x, 1500) ? x : home).ToList();
                pair.Item1.InitTabs(ok, Settings.Get("pane." + pair.Item2 + ".sel", 0));
            }
            // aperta da "Apri con CorbolFile": la cartella in una scheda nuova del pannello sinistro
            if (!string.IsNullOrEmpty(open))
            {
                string p = Files.Normalize(open);
                if (Directory.Exists(p) || File.Exists(p))
                {
                    left.OpenTab(Directory.Exists(p) ? p : Path.GetDirectoryName(p));
                    if (File.Exists(p)) left.Navigate(p);
                }
            }
        }

        void SaveState()
        {
            foreach (var pair in new[] { Tuple.Create(left, "left"), Tuple.Create(right, "right") })
            {
                Settings.Set("pane." + pair.Item2 + ".tabs", string.Join("|", pair.Item1.Tabs.Select(t => t.Path == Files.Computer ? "::pc" : t.Path)));
                Settings.Set("pane." + pair.Item2 + ".sel", Math.Max(0, pair.Item1.Tabs.IndexOf(pair.Item1.Tab)));
            }
            Settings.Set("win.max", WindowState == FormWindowState.Maximized);
            if (WindowState == FormWindowState.Normal) { Settings.Set("win.w", Width); Settings.Set("win.h", Height); }
            Settings.Set("win.places", outer.SplitterDistance);
            if (!middle.Panel2Collapsed) Settings.Set("win.side", middle.Width - middle.SplitterDistance);
            Settings.Set("side.visible", !middle.Panel2Collapsed);
            Settings.Set("side.tab", side.SelectedIndex);
            Settings.Set("view.dual", dual);
            Settings.Set("view.hidden", FilePane.ShowHidden);
            Settings.Set("view.up", FilePane.ShowUp);
            Settings.Save();
        }

        // ---------- luoghi (come il pannello Luoghi di Dolphin e la barra laterale di Nautilus) ----------

        List<string> Bookmarks
        {
            get { return Settings.Get("bookmarks", "").Split('|').Where(x => x.Length > 0).ToList(); }
            set { Settings.Set("bookmarks", string.Join("|", value)); Settings.Save(); }
        }

        void BuildPlaces()
        {
            places.BeginUpdate();
            places.Nodes.Clear();
            placeIcons.Images.Clear();
            places.ImageList = placeIcons;
            placeIcons.Images.Add(new Bitmap(16, 16));   // 0 = nessuna icona (intestazioni)
            places.ImageIndex = places.SelectedImageIndex = 0;
            Func<string, int> icon = path =>
            {
                var b = Shell.LargeIcon(path, true);
                if (b == null) return -1;
                placeIcons.Images.Add(new Bitmap(b, 16, 16));
                b.Dispose();
                return placeIcons.Images.Count - 1;
            };
            // intestazioni in maiuscolo grigio (il grassetto nel TreeView viene tagliato)
            Func<string, string, TreeNode> header = (key, text) =>
            {
                var h = places.Nodes.Add(key, text.ToUpper());
                h.ForeColor = Color.Gray;
                h.ImageIndex = h.SelectedImageIndex = 0;
                return h;
            };
            var bm = header("bm", L.T("Preferiti", "Bookmarks"));
            foreach (var p in Bookmarks)
            {
                var n = bm.Nodes.Add(Path.GetFileName(p.TrimEnd('\\')).Length > 0 ? Path.GetFileName(p.TrimEnd('\\')) : p);
                n.Tag = p; n.ToolTipText = p;
                n.ImageIndex = n.SelectedImageIndex = icon(p);
            }
            if (bm.Nodes.Count == 0) bm.Nodes.Add(new TreeNode(L.T("vuoto · Ctrl+D", "empty · Ctrl+D")) { ForeColor = Color.Gray, ImageIndex = 0, SelectedImageIndex = 0 });
            var user = header("user", L.T("Cartelle", "Folders"));
            var known = new List<Tuple<string, string>>
            {
                Tuple.Create(L.T("Home", "Home"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                Tuple.Create(L.T("Desktop", "Desktop"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
                Tuple.Create(L.T("Documenti", "Documents"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
                Tuple.Create(L.T("Download", "Downloads"), Shell.Downloads),
                Tuple.Create(L.T("Immagini", "Pictures"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
                Tuple.Create(L.T("Musica", "Music"), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
                Tuple.Create(L.T("Video", "Videos"), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos))
            };
            string od = Environment.GetEnvironmentVariable("OneDrive");
            if (!string.IsNullOrEmpty(od) && Directory.Exists(od)) known.Add(Tuple.Create("OneDrive", od));
            foreach (var k in known)
            {
                if (string.IsNullOrEmpty(k.Item2) || !Directory.Exists(k.Item2)) continue;
                var n = user.Nodes.Add(k.Item1);
                n.Tag = k.Item2; n.ToolTipText = k.Item2;
                n.ImageIndex = n.SelectedImageIndex = icon(k.Item2);
            }
            var drives = header("drives", L.T("Dispositivi", "Devices"));
            var pc = drives.Nodes.Add(Files.ComputerName);
            pc.Tag = Files.Computer;
            pc.ImageIndex = pc.SelectedImageIndex = icon(Environment.GetFolderPath(Environment.SpecialFolder.Windows).Substring(0, 3));
            foreach (var d in Files.Drives())
            {
                // come Esplora file: "Windows (C:)"
                string vol = d.Name.Length > 2 ? d.Name.Substring(2).Trim() : "";
                string label = (vol.Length > 0 ? vol : d.Extra) + " (" + d.Path.TrimEnd('\\') + ")";
                var n = drives.Nodes.Add(label);
                n.Tag = d.Path; n.ToolTipText = d.Extra + (d.Size > 0 ? " · " + L.F("{0} liberi su {1}", "{0} free of {1}", Shell.Size(d.Free), Shell.Size(d.Size)) : "");
                n.ImageIndex = n.SelectedImageIndex = icon(d.Path);
                if (d.Size > 0 && d.Free < d.Size / 10) n.ForeColor = Color.Firebrick;   // meno del 10% libero
            }
            // rete: PC aperti di recente e quelli con cartelle condivise trovati da CorbolIp
            var net = header("net", L.T("Rete", "Network"));
            int pcIcon = -1;
            foreach (var h in NetPlaces.Hosts())
            {
                var n = net.Nodes.Add(h.Display);
                n.Tag = h.Path;
                n.ToolTipText = h.Path + (h.Ip.Length > 0 && !h.Path.EndsWith(h.Ip) ? " · " + h.Ip : "") +
                                (h.From == "corbolip" ? " · " + L.T("trovato da CorbolIp", "found by CorbolIp") : h.From == "windows" ? " · " + L.T("noto a Windows", "known to Windows") : "");
                if (pcIcon < 0) pcIcon = icon(@"\\" + Environment.MachineName);
                n.ImageIndex = n.SelectedImageIndex = Math.Max(0, pcIcon);
            }
            Func<string, string, Action, TreeNode> action = (text, tip, run) =>
            {
                var a = net.Nodes.Add(text);
                a.Tag = new NetAction { Run = run };
                a.ForeColor = Color.FromArgb(0, 95, 184);
                a.ToolTipText = tip;
                a.ImageIndex = a.SelectedImageIndex = 0;
                return a;
            };
            if (NetPlaces.Searching)
                net.Nodes.Add(new TreeNode(L.T("ricerca dei PC...", "looking for PCs...")) { ForeColor = Color.Gray, ImageIndex = 0, SelectedImageIndex = 0 });
            else if (NetPlaces.CorbolIpInstalled)
                action(L.T("Cerca i PC con CorbolIp", "Find PCs with CorbolIp"),
                       L.T("CorbolIp scansiona la rete locale e qui compaiono i PC con cartelle condivise", "CorbolIp scans the local network and the PCs with shared folders show up here") +
                       (NetPlaces.LastError.Length > 0 ? "\n" + NetPlaces.LastError : ""),
                       () => NetPlaces.Search(true));
            action(L.T("Apri un PC...", "Open a PC..."), L.T("Scrivi il nome o l'indirizzo IP di un PC della rete", "Type the name or IP address of a PC on the network"), OpenPcPrompt);
            action(L.T("Ricevi file da un PC...", "Receive files from a PC..."), L.T("Un altro PC con CorbolFile ti invia file e cartelle direttamente, cifrati", "Another PC with CorbolFile sends you files and folders directly, encrypted"), ReceiveFromPc);
            action(L.T("Condivise da questo PC...", "Shared by this PC..."), L.T("Le cartelle di questo PC che gli altri possono aprire", "The folders of this PC that the others can open"), ShowShares);
            places.ExpandAll();
            places.ShowNodeToolTips = true;
            places.SelectedNode = null;
            places.EndUpdate();
        }

        void PlaceMenu(TreeNode n, Point pt)
        {
            var m = new ContextMenuStrip();
            string p = (string)n.Tag;
            m.Items.Add(L.T("Apri in una nuova scheda", "Open in a new tab"), null, delegate { active.OpenTab(p); });
            m.Items.Add(L.T("Togli dai Preferiti", "Remove from bookmarks"), null, delegate
            {
                Bookmarks = Bookmarks.Where(b => !Files.Same(b, p)).ToList();
                BuildPlaces();
            });
            MenuScreen.Keep(m);
            m.Show(pt);
        }

        // Tasto destro su un PC della rete
        void NetPlaceMenu(TreeNode n, Point pt)
        {
            var m = new ContextMenuStrip();
            string p = (string)n.Tag;
            m.Items.Add(L.T("Apri in una nuova scheda", "Open in a new tab"), null, delegate { active.OpenTab(p); });
            m.Items.Add(L.T("Apri in Esplora file", "Open in File Explorer"), null, delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "\"" + p + "\""); } catch { }
            });
            m.Items.Add(L.T("Accedi con un altro utente...", "Sign in with another user..."), null, delegate
            {
                string err = NetPlaces.SignIn(this, p);
                if (err == null) { active.Navigate(p); active.List.Focus(); }
                else if (err.Length > 0) MessageBox.Show(this, err, "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
            if (NetPlaces.Recent.Any(r => Files.Same(r, p)))
                m.Items.Add(L.T("Togli dai recenti", "Remove from recent"), null, delegate { NetPlaces.Forget(p); });
            MenuScreen.Keep(m);
            m.Show(pt);
        }

        void ShareFolder(string path)
        {
            using (var f = new ShareForm(path)) f.ShowDialog(this);
        }

        void SendToPc(List<string> paths)
        {
            if (paths.Count == 0) return;
            new SendForm(paths) { Owner = this }.Show();
        }

        void ReceiveFromPc()
        {
            ReceiveForm.ShowOne(this, dir => { active.Navigate(dir); active.List.Focus(); Activate(); });
        }

        void ShowShares()
        {
            using (var f = new SharesForm())
                if (f.ShowDialog(this) == DialogResult.OK && f.OpenPath != null) { active.Navigate(f.OpenPath); active.List.Focus(); }
        }

        // "Apri un PC...": nome o indirizzo IP, con o senza \\ davanti
        void OpenPcPrompt()
        {
            string s = Ui.Prompt(this, L.T("Apri un PC", "Open a PC"),
                L.T("Nome o indirizzo IP del PC (es. PC-UFFICIO o 192.168.1.20):", "Name or IP address of the PC (e.g. OFFICE-PC or 192.168.1.20):"), "");
            if (string.IsNullOrWhiteSpace(s)) return;
            s = s.Trim().TrimStart('\\', '/').Replace('/', '\\');
            active.Navigate(@"\\" + s);
            active.List.Focus();
        }

        void AddBookmark()
        {
            if (active.IsComputer || active.IsSearch) return;
            var list = Bookmarks;
            if (list.Any(b => Files.Same(b, active.Path))) { active.Flash(L.T("È già nei Preferiti.", "Already in bookmarks.")); return; }
            list.Add(active.Path);
            Bookmarks = list;
            BuildPlaces();
            active.Flash(L.T("Aggiunta ai Preferiti.", "Added to bookmarks."));
        }

        // Stato delle unità di rete arrivato in background (pronte, spazio libero, o irraggiungibili)
        void OnNetDrives()
        {
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(() => { BuildPlaces(); foreach (var p in new[] { left, right }) if (p.IsComputer) p.Reload(); }));
                else netPending = true;   // arrivato prima che la finestra esista: si aggiorna appena si mostra
            }
            catch { }
        }
        volatile bool netPending;

        // Unità collegate o tolte (chiavette USB): si aggiornano i luoghi
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0219 /* WM_DEVICECHANGE */ && (m.WParam.ToInt32() == 0x8000 || m.WParam.ToInt32() == 0x8004))
            {
                BeginInvoke((Action)(() => { BuildPlaces(); foreach (var p in new[] { left, right }) if (p.IsComputer) p.Reload(); }));
            }
        }

        // ---------- barra degli strumenti ----------

        ToolStripButton Tool(string text, string tip, EventHandler click)
        {
            var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, ToolTipText = tip, Padding = new Padding(6, 4, 6, 4) };
            b.Click += click;
            tools.Items.Add(b);
            return b;
        }

        // imbuto disegnato in bianco e nero: non esiste un'emoji "filtro"
        static Bitmap FunnelIcon(int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float s = size, m = s * 0.1f;
                var pts = new[] {
                    new PointF(m, s * 0.12f), new PointF(s - m, s * 0.12f),
                    new PointF(s * 0.60f, s * 0.52f), new PointF(s * 0.60f, s * 0.80f),
                    new PointF(s * 0.40f, s * 0.92f), new PointF(s * 0.40f, s * 0.52f) };
                g.FillPolygon(Brushes.White, pts);
                using (var pen = new Pen(Color.Black, Math.Max(1.2f, s / 12f)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
                    g.DrawPolygon(pen, pts);
            }
            return bmp;
        }

        void BuildToolbar()
        {
            Tool("📁+ " + L.T("Cartella", "Folder"), L.T("Nuova cartella (F7)", "New folder (F7)"), delegate { NewFolder(); });
            Tool("📄+ " + L.T("File", "File"), L.T("Nuovo file di testo (Maiusc+F4)", "New text file (Shift+F4)"), delegate { NewFile(); });
            tools.Items.Add(new ToolStripSeparator());
            Tool("⧉ " + L.T("Copia ▸", "Copy ▸"), L.T("Copia nell'altro pannello (F5)", "Copy to the other pane (F5)"), delegate { CopyMoveToOther(false); });
            Tool("➜ " + L.T("Sposta ▸", "Move ▸"), L.T("Sposta nell'altro pannello (F6)", "Move to the other pane (F6)"), delegate { CopyMoveToOther(true); });
            Tool("✏ " + L.T("Rinomina", "Rename"), L.T("Rinomina (F2); con più file selezionati apre Rinomina più file (Ctrl+M)", "Rename (F2); with several files selected opens Rename several files (Ctrl+M)"), delegate { Rename(); });
            Tool("🗑 " + L.T("Elimina", "Delete"), L.T("Nel Cestino (Canc o F8); Maiusc+Canc elimina definitivamente", "To the Recycle Bin (Del or F8); Shift+Del deletes permanently"), delegate { Delete(false); });
            tbUndo = Tool("↶ " + L.T("Annulla", "Undo"), "Ctrl+Z", delegate { Undo(); });
            tools.Items.Add(new ToolStripSeparator());
            Tool("🔍 " + L.T("Cerca", "Search"), L.T("Cerca file nella cartella e nelle sottocartelle (Ctrl+F)", "Find files in the folder and subfolders (Ctrl+F)"), delegate { Search(); });
            Tool("✨ " + L.T("Significato", "Meaning"), L.T("Cerca per significato: descrivi il file e lo trova dal contenuto, anche nelle scansioni (Ctrl+Maiusc+F)", "Search by meaning: describe the file and it is found by its content, scans too (Ctrl+Shift+F)"), delegate { SemanticSearch(); });
            var tbFilter = Tool(L.T("Filtro", "Filter"), L.T("Mostra solo i file il cui nome contiene… (Ctrl+I)", "Show only files whose name contains… (Ctrl+I)"), delegate { active.ShowFilter(); });
            tbFilter.Image = FunnelIcon(tools.Font.Height * 3 / 4);
            tbFilter.ImageScaling = ToolStripItemImageScaling.None;
            tbFilter.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            tbFilter.TextImageRelation = TextImageRelation.ImageBeforeText;

            var tdd = new ToolStripDropDownButton("🧰 " + L.T("Strumenti", "Tools"));
            tdd.DropDownItems.Add(L.T("Rinomina più file…", "Rename several files…") + "\tCtrl+M", null, delegate { BulkRename(); });
            tdd.DropDownItems.Add(L.T("Uso del disco…", "Disk usage…"), null, delegate { DiskUsage(); });
            tdd.DropDownItems.Add(L.T("Trova file duplicati…", "Find duplicate files…"), null, delegate { Duplicates(); });
            tdd.DropDownItems.Add(L.T("Indice per la ricerca per significato…", "Index for search by meaning…"), null, delegate { using (var f = new SemanticSettingsForm()) f.ShowDialog(this); });
            tdd.DropDownItems.Add(L.T("Calcola dimensioni delle cartelle", "Compute folder sizes") + "\tAlt+Shift+Enter", null, delegate { active.ComputeSizes(active.Selected(false)); });
            tdd.DropDownItems.Add(L.T("Confronta i due pannelli", "Compare the two panes") + "\tShift+F2", null, delegate { ComparePanes(); });
            tdd.DropDownItems.Add(new ToolStripSeparator());
            tdd.DropDownItems.Add(L.T("Comprimi in ZIP…", "Compress to ZIP…"), null, delegate { Zip(); });
            tdd.DropDownItems.Add(L.T("Estrai ZIP qui", "Extract ZIP here"), null, delegate { Unzip(); });
            tdd.DropDownItems.Add(new ToolStripSeparator());
            tdd.DropDownItems.Add(L.T("Seleziona per nome…", "Select by name…") + "\tNum +", null, delegate { SelectPattern(true); });
            tdd.DropDownItems.Add(L.T("Deseleziona per nome…", "Deselect by name…") + "\tNum -", null, delegate { SelectPattern(false); });
            tdd.DropDownItems.Add(L.T("Inverti selezione", "Invert selection") + "\tNum *", null, delegate { active.InvertSelection(); });
            tdd.DropDownItems.Add(new ToolStripSeparator());
            tdd.DropDownItems.Add(L.T("Terminale qui", "Terminal here") + "\tF9", null, delegate { Shell.Terminal(active.IsComputer ? null : active.Path); });
            tdd.DropDownItems.Add(L.T("Apri in Esplora file", "Open in File Explorer"), null, delegate { if (!active.IsComputer) Shell.ShowInExplorer(active.Path); });
            var folderIn = Corbol.Link.OpenInMenu(L.T("Apri la cartella in", "Open the folder in"),
                () => active.IsComputer || active.IsSearch ? null : new[] { active.Path });
            tdd.DropDownItems.Add(folderIn);
            tdd.DropDownOpening += delegate { folderIn.Enabled = !active.IsComputer && !active.IsSearch; };
            tools.Items.Add(tdd);

            tools.Items.Add(new ToolStripSeparator());
            tbDual = Tool("◫",  L.T("Uno o due pannelli (F12)", "One or two panes (F12)"), delegate { SetDual(!dual); });
            tbSide = Tool("▥ 🤖",  L.T("Mostra o nasconde il pannello a destra (F3 anteprima, Ctrl+K assistente)", "Show or hide the right panel (F3 preview, Ctrl+K assistant)"), delegate { ToggleSide(); });

            var more = moreButton = new ToolStripDropDownButton("⋯") { Alignment = ToolStripItemAlignment.Right, ShowDropDownArrow = false, ToolTipText = L.T("Altro", "More") };
            more.DropDownItems.Add(L.T("Assistente IA…", "AI assistant…"), null, delegate { AiDialog(); });
            more.DropDownItems.Add(Corbol.Link.OpenInMenu(L.T("App Corbol", "Corbol apps"), null));
            more.DropDownItems.Add(L.T("Cartelle condivise da questo PC…", "Folders shared by this PC…"), null, delegate { ShowShares(); });
            more.DropDownItems.Add(L.T("Ricevi file da un PC…", "Receive files from a PC…"), null, delegate { ReceiveFromPc(); });
            var hidden = new ToolStripMenuItem(L.T("Mostra file nascosti", "Show hidden files") + "\tCtrl+H") { Checked = FilePane.ShowHidden };
            hidden.Click += delegate { ToggleHidden(); hidden.Checked = FilePane.ShowHidden; };
            more.DropDownItems.Add(hidden);
            var up = new ToolStripMenuItem(L.T("Mostra \"..\" per salire", "Show \"..\" to go up")) { Checked = FilePane.ShowUp, CheckOnClick = true };
            up.CheckedChanged += delegate { FilePane.ShowUp = up.Checked; RefreshAll(); };
            more.DropDownItems.Add(up);
            more.DropDownItems.Add(L.T("Scorciatoie da tastiera", "Keyboard shortcuts") + "\tF1", null, delegate { ShowHelp(); });
            var lang = new ToolStripMenuItem("Lingua / Language");
            var auto = new ToolStripMenuItem(L.T("Automatica (lingua di Windows)", "Automatic (Windows language)")) { Checked = L.Setting == "auto" };
            auto.Click += delegate { SetLanguage("auto"); };
            lang.DropDownItems.Add(auto);
            foreach (var l in L.All())
            {
                var code = l.Code;
                var it = new ToolStripMenuItem(l.Name) { Checked = L.Setting == code };
                it.Click += delegate { SetLanguage(code); };
                lang.DropDownItems.Add(it);
            }
            more.DropDownItems.Add(lang);
            more.DropDownItems.Add(new ToolStripSeparator());
            mUpdAvail.Font = new Font(mUpdAvail.Font, FontStyle.Bold);
            mUpdAvail.Click += delegate { Updater.Offer(this); };
            more.DropDownItems.Add(mUpdAvail);
            more.DropDownItems.Add(L.T("Controlla aggiornamenti", "Check for updates"), null, delegate { Updater.Check(this, true); });
            var autoUpd = new ToolStripMenuItem(L.T("Controlla automaticamente (una volta al giorno)", "Check automatically (once a day)")) { Checked = Updater.Auto, CheckOnClick = true };
            autoUpd.CheckedChanged += delegate { Updater.Auto = autoUpd.Checked; if (autoUpd.Checked) Updater.Check(this, false); };
            more.DropDownItems.Add(autoUpd);
            more.DropDownItems.Add(L.T("Pagina del progetto (GitHub)", "Project page (GitHub)"), null, delegate { Updater.OpenUrl(AppVersion.RepoUrl); });
            more.DropDownItems.Add(L.T("Informazioni su CorbolFile", "About CorbolFile"), null, delegate
            {
                MessageBox.Show(this, "CorbolFile " + AppVersion.Text + "\n" + AppVersion.Copyright + "\n\n" +
                    L.T("File manager a doppio pannello con un assistente IA.\nIspirato a Total Commander, Midnight Commander, Dolphin, Nautilus, Thunar e ranger.",
                        "Dual-pane file manager with an AI assistant.\nInspired by Total Commander, Midnight Commander, Dolphin, Nautilus, Thunar and ranger."),
                    "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
            tools.Items.Add(more);
            MenuScreen.KeepAll(tools);   // con più schermi i menu restano sullo schermo della finestra
            MenuScreen.Keep(menu);
        }

        // Barra dei tasti funzione, come in Total Commander e Midnight Commander
        void BuildFKeys()
        {
            var keys = new[]
            {
                Tuple.Create("F2", L.T("Rinomina", "Rename"), (Action)Rename),
                Tuple.Create("F3", L.T("Anteprima", "Preview"), (Action)TogglePreview),
                Tuple.Create("F4", L.T("Modifica", "Edit"), (Action)Edit),
                Tuple.Create("F5", L.T("Copia", "Copy"), (Action)(() => CopyMoveToOther(false))),
                Tuple.Create("F6", L.T("Sposta", "Move"), (Action)(() => CopyMoveToOther(true))),
                Tuple.Create("F7", L.T("Nuova cartella", "New folder"), (Action)NewFolder),
                Tuple.Create("F8", L.T("Elimina", "Delete"), (Action)(() => Delete(false))),
                Tuple.Create("F9", L.T("Terminale", "Terminal"), (Action)(() => Shell.Terminal(active.IsComputer ? null : active.Path))),
                Tuple.Create("F12", L.T("Pannelli", "Panes"), (Action)(() => SetDual(!dual)))
            };
            fkeys.ColumnCount = keys.Length;
            fkeys.Padding = new Padding(2, 2, 2, 2);
            for (int i = 0; i < keys.Length; i++)
            {
                fkeys.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / keys.Length));
                var k = keys[i];
                var b = new Button { Text = k.Item1 + "  " + k.Item2, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, Margin = new Padding(1, 0, 1, 0), Padding = new Padding(0), TabStop = false, BackColor = Color.FromArgb(248, 248, 248), AutoEllipsis = true };
                b.FlatAppearance.BorderColor = Color.FromArgb(220, 220, 220);
                b.Click += delegate { k.Item3(); active.List.Focus(); };
                fkeys.Controls.Add(b, i, 0);
            }
        }

        void SetDual(bool on)
        {
            dual = on;
            panes.Panel2Collapsed = !on;
            if (tbDual != null) tbDual.Checked = on;
            if (!on && active == right) { SetActive(left); left.List.Focus(); }
        }

        void ToggleSide()
        {
            middle.Panel2Collapsed = !middle.Panel2Collapsed;
            tbSide.Checked = !middle.Panel2Collapsed;
            UpdatePreview();
        }

        void TogglePreview()
        {
            if (!middle.Panel2Collapsed && side.SelectedIndex == 1) { ToggleSide(); return; }
            middle.Panel2Collapsed = false;
            tbSide.Checked = true;
            side.SelectedIndex = 1;
            UpdatePreview();
        }

        void FocusAssistant()
        {
            middle.Panel2Collapsed = false;
            tbSide.Checked = true;
            side.SelectedIndex = 0;
            assistant.FocusInput();
        }

        void ToggleHidden()
        {
            FilePane.ShowHidden = !FilePane.ShowHidden;
            RefreshAll();
            active.Flash(FilePane.ShowHidden ? L.T("File nascosti visibili", "Hidden files shown") : L.T("File nascosti non visibili", "Hidden files not shown"));
        }

        void RefreshAll() { left.Reload(); right.Reload(); }

        void AiDialog()
        {
            AiSettingsForm.ShowFor(this);
            assistant.UpdateService();
            UpdateWebDot();
        }

        // Ricerca su internet attiva: pallino verde sul pulsante del pannello con l'assistente (e nel suggerimento)
        void UpdateWebDot()
        {
            bool web = AiSettings.WebActive;
            tbSide.Image = web ? AiWeb.Dot((int)Math.Round(10 * DeviceDpi / 96.0)) : null;
            tbSide.DisplayStyle = web ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Text;
            tbSide.ImageScaling = ToolStripItemImageScaling.None;
            tbSide.TextImageRelation = TextImageRelation.TextBeforeImage;
            tbSide.ToolTipText = L.T("Mostra o nasconde il pannello a destra (F3 anteprima, Ctrl+K assistente)", "Show or hide the right panel (F3 preview, Ctrl+K assistant)")
                               + (web ? "\n" + AiWeb.Tip : "");
        }

        void SetLanguage(string code)
        {
            Settings.Set("lang", code);
            SaveState();
            L.Set(code);
            var f = new MainForm(null);
            f.StartPosition = FormStartPosition.Manual;
            f.Bounds = Bounds;
            f.WindowState = WindowState;
            f.Show();
            Program.SetMainForm(f);
            Close();
        }

        void OnUpdateAvailable()
        {
            if (Updater.Version == null) return;
            mUpdAvail.Text = L.F("Aggiorna a CorbolFile {0}…", "Update to CorbolFile {0}…", Updater.Version);
            mUpdAvail.Visible = true;
            moreButton.ForeColor = Color.DarkOrange;
            moreButton.ToolTipText = L.F("È disponibile CorbolFile {0}", "CorbolFile {0} is available", Updater.Version);
        }

        void OnJournal()
        {
            string next = Journal.NextLabel;
            tbUndo.Enabled = next != null;
            tbUndo.ToolTipText = next != null ? L.F("Annulla: {0} (Ctrl+Z)", "Undo: {0} (Ctrl+Z)", next) : L.T("Niente da annullare", "Nothing to undo");
        }

        // ---------- tastiera ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool typing = ActiveControl is TextBoxBase || (ActiveControl is ContainerControl && ((ContainerControl)ActiveControl).ActiveControl is TextBoxBase)
                          || FindFocused() is TextBoxBase;
            Keys code = keyData & Keys.KeyCode;
            bool fkey = code >= Keys.F1 && code <= Keys.F12;
            if (typing && !fkey && keyData != (Keys.Control | Keys.K) && keyData != (Keys.Control | Keys.T) && keyData != (Keys.Control | Keys.W)
                && keyData != (Keys.Control | Keys.Tab) && keyData != (Keys.Control | Keys.Shift | Keys.Tab))
                return base.ProcessCmdKey(ref msg, keyData);
            if (HandleKey(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        static Control FindFocused()
        {
            var h = GetFocus();
            return h == IntPtr.Zero ? null : Control.FromHandle(h);
        }
        [DllImport("user32.dll")] static extern IntPtr GetFocus();

        bool HandleKey(Keys k)
        {
            switch (k)
            {
                case Keys.F1: ShowHelp(); return true;
                case Keys.F2: Rename(); return true;
                case Keys.Shift | Keys.F2: ComparePanes(); return true;
                case Keys.F3: TogglePreview(); return true;
                case Keys.F4: Edit(); return true;
                case Keys.Shift | Keys.F4: NewFile(); return true;
                case Keys.F5: CopyMoveToOther(false); return true;
                case Keys.F6: CopyMoveToOther(true); return true;
                case Keys.Shift | Keys.F6: Rename(); return true;
                case Keys.F7: NewFolder(); return true;
                case Keys.Control | Keys.Shift | Keys.N: NewFolder(); return true;
                case Keys.F8: Delete(false); return true;
                case Keys.Delete: Delete(false); return true;
                case Keys.Shift | Keys.Delete: Delete(true); return true;
                case Keys.Shift | Keys.F8: Delete(true); return true;
                case Keys.F9: Shell.Terminal(active.IsComputer ? null : active.Path); return true;
                case Keys.F12: SetDual(!dual); return true;
                case Keys.Tab:
                    if (dual) { var o = Other; SetActive(o); o.List.Focus(); }
                    return true;
                case Keys.Control | Keys.U: SwapPanes(); return true;
                case Keys.Control | Keys.T: active.NewTab(active.Path, true); active.List.Focus(); return true;
                case Keys.Control | Keys.W: active.CloseCurrentTab(); return true;
                case Keys.Control | Keys.Tab: active.NextTab(1); return true;
                case Keys.Control | Keys.Shift | Keys.Tab: active.NextTab(-1); return true;
                case Keys.Control | Keys.L: active.EditPath(); return true;
                case Keys.Alt | Keys.D: active.EditPath(); return true;
                case Keys.Control | Keys.I: active.ShowFilter(); return true;
                case Keys.Control | Keys.F: Search(); return true;
                case Keys.Control | Keys.Shift | Keys.F: SemanticSearch(); return true;
                case Keys.Control | Keys.H: ToggleHidden(); return true;
                case Keys.Control | Keys.R: active.Reload(); return true;
                case Keys.Control | Keys.D: AddBookmark(); return true;
                case Keys.Control | Keys.Z: Undo(); return true;
                case Keys.Control | Keys.C: ClipCopy(false); return true;
                case Keys.Control | Keys.X: ClipCopy(true); return true;
                case Keys.Control | Keys.V: Paste(); return true;
                case Keys.Control | Keys.Shift | Keys.C: CopyPaths(); return true;
                case Keys.Control | Keys.M: BulkRename(); return true;
                case Keys.Control | Keys.K: FocusAssistant(); return true;
                case Keys.Add: SelectPattern(true); return true;
                case Keys.Subtract: SelectPattern(false); return true;
                case Keys.Alt | Keys.Enter: Properties(); return true;
                case Keys.Alt | Keys.Shift | Keys.Enter: active.ComputeSizes(active.Selected(false)); return true;
                case Keys.Alt | Keys.Home: active.Navigate(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); return true;
            }
            return false;
        }

        void ShowHelp()
        {
            MessageBox.Show(this, L.T(
                "Pannelli\n  Tab  cambia pannello · F12  uno/due pannelli · Ctrl+U  scambia i pannelli\n  Ctrl+T / Ctrl+W  nuova scheda / chiudi · Ctrl+Tab  scheda successiva\n" +
                "  Ctrl+L o Alt+D  scrivi il percorso · Backspace  su · Alt+← →  indietro/avanti · Alt+Home  cartella utente\n" +
                "  Ctrl+I  filtro · Ctrl+F  cerca · Ctrl+Maiusc+F  cerca per significato · Ctrl+H  file nascosti · Ctrl+R  aggiorna · Ctrl+D  aggiungi ai Preferiti\n\n" +
                "Selezione\n  Insert o Spazio  seleziona e scendi (Spazio su una cartella ne calcola la dimensione)\n  Num +  seleziona per nome · Num -  deseleziona · Num *  inverti · Ctrl+A  tutto\n\n" +
                "File\n  Invio  apri · F2  rinomina · Ctrl+M  rinomina più file · F3  anteprima · F4  modifica\n  F5  copia nell'altro pannello · F6  sposta · F7  nuova cartella · Maiusc+F4  nuovo file\n" +
                "  Canc/F8  Cestino · Maiusc+Canc  elimina definitivamente · Ctrl+C/X/V  appunti (anche con Esplora file)\n  Ctrl+Z  annulla · Ctrl+Maiusc+C  copia il percorso · Alt+Invio  proprietà · F9  terminale\n  Maiusc+F2  confronta i pannelli · Alt+Maiusc+Invio  dimensione delle cartelle\n\n" +
                "Assistente\n  Ctrl+K  scrivi all'assistente: «metti i PDF in una cartella Fatture», «trova i video più grandi di 1 GB»…",
                "Panes\n  Tab  switch pane · F12  one/two panes · Ctrl+U  swap panes\n  Ctrl+T / Ctrl+W  new tab / close · Ctrl+Tab  next tab\n" +
                "  Ctrl+L or Alt+D  type the path · Backspace  up · Alt+← →  back/forward · Alt+Home  user folder\n" +
                "  Ctrl+I  filter · Ctrl+F  search · Ctrl+Shift+F  search by meaning · Ctrl+H  hidden files · Ctrl+R  refresh · Ctrl+D  add to bookmarks\n\n" +
                "Selection\n  Insert or Space  select and move down (Space on a folder computes its size)\n  Num +  select by name · Num -  deselect · Num *  invert · Ctrl+A  all\n\n" +
                "Files\n  Enter  open · F2  rename · Ctrl+M  rename several files · F3  preview · F4  edit\n  F5  copy to the other pane · F6  move · F7  new folder · Shift+F4  new file\n" +
                "  Del/F8  Recycle Bin · Shift+Del  delete permanently · Ctrl+C/X/V  clipboard (works with Explorer too)\n  Ctrl+Z  undo · Ctrl+Shift+C  copy path · Alt+Enter  properties · F9  terminal\n  Shift+F2  compare panes · Alt+Shift+Enter  folder sizes\n\n" +
                "Assistant\n  Ctrl+K  write to the assistant: \"put the PDFs in an Invoices folder\", \"find videos larger than 1 GB\"…"),
                L.T("Scorciatoie da tastiera", "Keyboard shortcuts"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---------- menu contestuale ----------

        // Dalle altre app Corbol: la prima cartella (o il file, selezionato) nel pannello attivo, le altre in schede nuove
        public void OpenFromLink(List<string> paths)
        {
            bool first = true;
            foreach (var p in paths)
            {
                if (p.Trim().Length == 0) continue;
                if (!Directory.Exists(p) && !File.Exists(p)) throw new Exception(L.F("Cartella non trovata: {0}", "Folder not found: {0}", p));
                if (first) active.Navigate(p);
                else active.OpenTab(Directory.Exists(p) ? p : Path.GetDirectoryName(p));
                first = false;
            }
        }

        void ShowMenu(FilePane pane, Point pt)
        {
            SetActive(pane);
            menu.Items.Clear();
            var sel = pane.Selected(false);
            Func<string, string, Action, ToolStripMenuItem> add = (text, keys, act) =>
            {
                var it = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = keys };
                it.Click += delegate { act(); };
                menu.Items.Add(it);
                return it;
            };
            Action sep = () => menu.Items.Add(new ToolStripSeparator());
            if (sel.Count > 0)
            {
                var first = sel[0];
                var open = add(L.T("Apri", "Open"), "Invio", () => pane.OpenFocused());
                open.Font = new Font(open.Font, FontStyle.Bold);
                if (first.IsDir)
                {
                    add(L.T("Apri in una nuova scheda", "Open in a new tab"), "", () => pane.OpenTab(first.Path));
                    if (dual) add(L.T("Apri nell'altro pannello", "Open in the other pane"), "", () => Other.Navigate(first.Path));
                }
                else
                {
                    add(L.T("Apri con…", "Open with…"), "", () => Shell.OpenWith(this, first.Path));
                    if (first.Ext == ".zip") add(L.T("Estrai qui", "Extract here"), "", Unzip);
                }
                if (pane.IsSearch) add(L.T("Apri la cartella che lo contiene", "Open containing folder"), "", () => pane.Navigate(first.Path));
                sep();
                add(L.T("Taglia", "Cut"), "Ctrl+X", () => ClipCopy(true));
                add(L.T("Copia", "Copy"), "Ctrl+C", () => ClipCopy(false));
                add(L.T("Incolla", "Paste"), "Ctrl+V", Paste);
                if (dual)
                {
                    add(L.T("Copia nell'altro pannello", "Copy to the other pane"), "F5", () => CopyMoveToOther(false));
                    add(L.T("Sposta nell'altro pannello", "Move to the other pane"), "F6", () => CopyMoveToOther(true));
                }
                sep();
                add(L.T("Rinomina", "Rename"), "F2", Rename);
                if (sel.Count > 1) add(L.T("Rinomina più file…", "Rename several files…"), "Ctrl+M", BulkRename);
                add(L.T("Comprimi in ZIP…", "Compress to ZIP…"), "", Zip);
                add(L.T("Elimina (Cestino)", "Delete (Recycle Bin)"), "Canc", () => Delete(false));
                sep();
                add(L.T("Chiedi all'assistente…", "Ask the assistant…"), "Ctrl+K", FocusAssistant);
                add(L.T("Copia percorso", "Copy path"), "Ctrl+Maiusc+C", CopyPaths);
                add(L.T("Mostra in Esplora file", "Show in File Explorer"), "", () => Shell.ShowInExplorer(first.Path));
                var selPaths = pane.SelectedPaths();
                if (first.Kind != EntryKind.Drive && first.Kind != EntryKind.Up)
                    add(L.T("Invia a un PC…", "Send to a PC…"), "", () => SendToPc(selPaths));
                menu.Items.Add(Corbol.Link.OpenInMenu(() => selPaths));
                if (first.IsDir) add(L.T("Calcola dimensione", "Compute size"), L.T("Spazio", "Space"), () => pane.ComputeSizes(sel));
                if (first.IsDir && first.Kind == EntryKind.Dir && sel.Count == 1 && !first.Path.StartsWith(@"\\") && !Files.IsNetwork(first.Path))
                    add(L.T("Condividi sulla rete…", "Share on the network…"), "", () => ShareFolder(first.Path));
                sep();
                add(L.T("Proprietà", "Properties"), "Alt+Invio", Properties);
            }
            else
            {
                if (!pane.IsComputer && !pane.IsSearch)
                {
                    add(L.T("Nuova cartella", "New folder"), "F7", NewFolder);
                    add(L.T("Nuovo file di testo", "New text file"), "Maiusc+F4", NewFile);
                    add(L.T("Incolla", "Paste"), "Ctrl+V", Paste).Enabled = Clipboard.ContainsFileDropList();
                    sep();
                }
                add(L.T("Aggiorna", "Refresh"), "Ctrl+R", () => pane.Reload());
                add(L.T("Seleziona tutto", "Select all"), "Ctrl+A", () => pane.SelectAll());
                var h = add(L.T("Mostra file nascosti", "Show hidden files"), "Ctrl+H", ToggleHidden);
                h.Checked = FilePane.ShowHidden;
                if (!pane.IsComputer && !pane.IsSearch)
                {
                    sep();
                    add(L.T("Aggiungi ai Preferiti", "Add to bookmarks"), "Ctrl+D", AddBookmark);
                    add(L.T("Terminale qui", "Terminal here"), "F9", () => Shell.Terminal(pane.Path));
                    add(L.T("Apri in Esplora file", "Open in File Explorer"), "", () => Shell.ShowInExplorer(pane.Path));
                    var here = pane.Path;
                    menu.Items.Add(Corbol.Link.OpenInMenu(L.T("Apri la cartella in", "Open the folder in"), () => new[] { here }));
                    if (!pane.Path.StartsWith(@"\\") && !Files.IsNetwork(pane.Path) && pane.Path.Length > 3)
                        add(L.T("Condividi questa cartella sulla rete…", "Share this folder on the network…"), "", () => ShareFolder(pane.Path));
                    add(L.T("Proprietà della cartella", "Folder properties"), "", () => Shell.Properties(this, pane.Path));
                }
            }
            menu.Show(pt);
        }

        // ---------- operazioni ----------

        bool CanWriteHere(FilePane p)
        {
            if (p.IsComputer || p.IsSearch)
            {
                p.Flash(L.T("Apri prima una cartella.", "Open a folder first."));
                return false;
            }
            return true;
        }

        void NewFolder()
        {
            if (!CanWriteHere(active)) return;
            string name = Ui.Prompt(this, L.T("Nuova cartella", "New folder"), L.T("Nome della nuova cartella:", "Name of the new folder:"), L.T("Nuova cartella", "New folder"));
            if (name == null) return;
            name = name.Trim();
            string bad = Files.BadName(name);
            if (bad != null) { MessageBox.Show(this, bad, "CorbolFile"); return; }
            string p = Path.Combine(active.Path, name);
            if (Files.Exists(p)) { MessageBox.Show(this, L.F("Esiste già un elemento chiamato «{0}».", "An item named \"{0}\" already exists.", name), "CorbolFile"); return; }
            try
            {
                Directory.CreateDirectory(p);
                var s = new UndoStep { Label = L.F("nuova cartella «{0}»", "new folder \"{0}\"", name) };
                s.Created.Add(p);
                Journal.Push(s);
                active.Navigate(active.Path, name, false);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void NewFile()
        {
            if (!CanWriteHere(active)) return;
            string name = Ui.Prompt(this, L.T("Nuovo file", "New file"), L.T("Nome del nuovo file:", "Name of the new file:"), L.T("Nuovo documento.txt", "New document.txt"));
            if (name == null) return;
            name = name.Trim();
            string bad = Files.BadName(name);
            if (bad != null) { MessageBox.Show(this, bad, "CorbolFile"); return; }
            string p = Path.Combine(active.Path, name);
            if (Files.Exists(p)) { MessageBox.Show(this, L.F("Esiste già un elemento chiamato «{0}».", "An item named \"{0}\" already exists.", name), "CorbolFile"); return; }
            try
            {
                File.WriteAllBytes(p, new byte[0]);
                var s = new UndoStep { Label = L.F("nuovo file «{0}»", "new file \"{0}\"", name) };
                s.Created.Add(p);
                Journal.Push(s);
                active.Navigate(active.Path, name, false);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void Rename()
        {
            var sel = active.Selected();
            if (sel.Count > 1) { BulkRename(); return; }
            active.BeginRename();
        }

        void BulkRename()
        {
            var sel = active.Selected().Where(e => e.Kind == EntryKind.File || e.Kind == EntryKind.Dir).ToList();
            if (sel.Count == 0) { active.Flash(L.T("Seleziona i file da rinominare.", "Select the files to rename.")); return; }
            using (var f = new BulkRenameForm(sel))
                if (f.ShowDialog(this) == DialogResult.OK) active.Reload();
        }

        void Edit()
        {
            var f = active.Current;
            if (f == null || f.IsDir) return;
            try
            {
                if (Shell.IsTextFile(f.Path)) Process.Start(new ProcessStartInfo("notepad.exe", "\"" + f.Path + "\"") { UseShellExecute = true });
                else Shell.OpenWith(this, f.Path);
            }
            catch (Exception ex) { active.Flash(ex.Message); }
        }

        void Delete(bool permanent)
        {
            var paths = active.SelectedPaths();
            if (paths.Count == 0) return;
            if (paths.Any(p => p.Length <= 3)) return;
            // nel Cestino: chiede CorbolFile; definitivo: chiede Windows
            if (!permanent)
            {
                string name = System.IO.Path.GetFileName(paths[0].TrimEnd('\\'));
                string msg = paths.Count == 1
                    ? L.F("Spostare \"{0}\" nel Cestino?", "Move \"{0}\" to the Recycle Bin?", name)
                    : L.F("Spostare {0} elementi nel Cestino?", "Move {0} items to the Recycle Bin?", paths.Count);
                if (MessageBox.Show(this, msg, L.T("Elimina", "Delete"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) != DialogResult.Yes)
                    return;
            }
            if (Shell.Delete(this, paths, permanent))
                active.Flash(permanent ? L.F("{0} elementi eliminati.", "{0} items deleted.", paths.Count) : L.F("{0} elementi nel Cestino.", "{0} items moved to the Recycle Bin.", paths.Count));
            active.Reload();
            if (Other != null && Files.Same(Other.Path, active.Path)) Other.Reload();
        }

        void CopyMoveToOther(bool move)
        {
            var paths = active.SelectedPaths();
            if (paths.Count == 0) return;
            string dest = Other != null && !Other.IsComputer && !Other.IsSearch ? Other.Path : (active.IsSearch || active.IsComputer ? "" : active.Path);
            string what = paths.Count == 1 ? "«" + Path.GetFileName(paths[0].TrimEnd('\\')) + "»" : L.F("{0} elementi", "{0} items", paths.Count);
            string target = Ui.Prompt(this, move ? L.T("Sposta", "Move") : L.T("Copia", "Copy"),
                move ? L.F("Sposta {0} in:", "Move {0} to:", what) : L.F("Copia {0} in:", "Copy {0} to:", what), dest);
            if (target == null) return;
            target = Files.Normalize(target);
            if (target == Files.Computer) return;
            if (!Directory.Exists(target))
            {
                if (MessageBox.Show(this, L.F("La cartella «{0}» non esiste. Crearla?", "The folder \"{0}\" does not exist. Create it?", target), "CorbolFile", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                try { Directory.CreateDirectory(target); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "CorbolFile"); return; }
            }
            Transfer(paths.ToArray(), target, move, true);
        }

        // Copia o sposta con la finestra di Windows (avanzamento, conflitti); ciò che è nuovo finisce nel registro di "annulla"
        void Transfer(IList<string> src, string dstDir, bool move, bool fromKeyboard)
        {
            src = src.Where(s => !Files.IsInside(dstDir, s)).ToList();   // non dentro sé stessa
            if (src.Count == 0) return;
            bool sameDir = src.All(s => Files.Same(Path.GetDirectoryName(s.TrimEnd('\\')), dstDir));
            if (move && sameDir) return;
            var targets = src.Select(s => Path.Combine(dstDir, Path.GetFileName(s.TrimEnd('\\')))).ToList();
            var existed = new HashSet<string>(targets.Where(Files.Exists), StringComparer.OrdinalIgnoreCase);
            bool ok = move ? Shell.Move(this, src, dstDir) : Shell.Copy(this, src, dstDir, sameDir);
            var step = new UndoStep { Label = (move ? L.T("sposta", "move") : L.T("copia", "copy")) + " " + (src.Count == 1 ? Path.GetFileName(src[0].TrimEnd('\\')) : L.F("{0} elementi", "{0} items", src.Count)) };
            for (int i = 0; i < src.Count; i++)
            {
                if (existed.Contains(targets[i]) || !Files.Exists(targets[i])) continue;
                if (move) { if (!Files.Exists(src[i])) step.Moves.Add(new KeyValuePair<string, string>(src[i], targets[i])); }
                else step.Created.Add(targets[i]);
            }
            Journal.Push(step);
            foreach (var p in new[] { left, right }) if (!p.IsComputer && (Files.Same(p.Path, dstDir) || src.Any(s => Files.Same(Path.GetDirectoryName(s.TrimEnd('\\')), p.Path)) || p.IsSearch)) p.Reload();
            if (ok && fromKeyboard) active.Flash((move ? L.F("Spostati {0} elementi.", "Moved {0} items.", src.Count) : L.F("Copiati {0} elementi.", "Copied {0} items.", src.Count)));
        }

        void ClipCopy(bool cut)
        {
            var paths = active.SelectedPaths();
            if (paths.Count == 0) return;
            Shell.ClipboardSet(paths, cut);
            active.Flash(cut ? L.F("{0} elementi da spostare: Ctrl+V nella cartella di destinazione.", "{0} items to move: Ctrl+V in the destination folder.", paths.Count)
                             : L.F("{0} elementi copiati negli appunti.", "{0} items copied to the clipboard.", paths.Count));
        }

        void Paste()
        {
            if (!CanWriteHere(active)) return;
            bool cut;
            var files = Shell.ClipboardGet(out cut);
            if (files.Length == 0) return;
            Transfer(files, active.Path, cut, false);
            if (cut) Clipboard.Clear();
        }

        void CopyPaths()
        {
            var paths = active.SelectedPaths();
            if (paths.Count == 0 && !active.IsComputer) paths.Add(active.Path);
            if (paths.Count == 0) return;
            Clipboard.SetText(string.Join(Environment.NewLine, paths));
            active.Flash(L.T("Percorso copiato.", "Path copied."));
        }

        void Properties()
        {
            var f = active.Selected().FirstOrDefault();
            Shell.Properties(this, f != null ? f.Path : active.Path);
        }

        void Undo()
        {
            string msg = Journal.Undo(this);
            active.Flash(msg);
            RefreshAll();
        }

        void SwapPanes()
        {
            if (!dual) return;
            string a = left.Path, b = right.Path;
            if (left.IsSearch || right.IsSearch) return;
            left.Navigate(b);
            right.Navigate(a);
        }

        void SelectPattern(bool add)
        {
            string p = Ui.Prompt(this, add ? L.T("Seleziona", "Select") : L.T("Deseleziona", "Deselect"),
                L.T("Nomi da selezionare (caratteri jolly, più alternative con ;):", "Names to select (wildcards, alternatives separated by ;):"), Settings.Get("lastPattern", "*.*"));
            if (p == null) return;
            Settings.Set("lastPattern", p);
            if (p.Trim() == "*.*") p = "*";
            int n = active.SelectPattern(p, add);
            active.Flash(L.F("{0} elementi", "{0} items", n));
        }

        void Search()
        {
            string root = active.IsComputer ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : active.Path;
            using (var f = new SearchForm(root, Settings.Get("lastSearch", "")))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                Settings.Set("lastSearch", f.Spec.Name);
                active.StartSearch(f.Spec);
                active.List.Focus();
            }
        }

        void SemanticSearch()
        {
            string here = active.IsComputer || active.IsSearch ? null : active.Path;
            using (var f = new SemanticSearchForm(here, Settings.Get("lastSemSearch", "")))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                Settings.Set("lastSemSearch", f.Query);
                active.StartSearch(new SearchSpec { Semantic = f.Query, SemScope = f.Scope });
                active.List.Focus();
            }
        }

        void DiskUsage()
        {
            string dir = active.Selected(false).Where(e => e.IsDir && e.Kind != EntryKind.Up).Select(e => e.Path).FirstOrDefault()
                         ?? (active.IsComputer ? null : active.Path);
            if (dir == null) { active.Flash(L.T("Apri una cartella o un'unità.", "Open a folder or a drive.")); return; }
            var f = new DiskUsageForm(dir);
            f.FormClosed += delegate { if (f.OpenPath != null) active.Navigate(f.OpenPath); };
            f.Show(this);
        }

        void Duplicates()
        {
            if (!CanWriteHere(active)) return;
            var f = new DuplicatesForm(active.Path);
            f.FormClosed += delegate { if (f.Changed) RefreshAll(); };
            f.Show(this);
        }

        // Confronta le cartelle dei due pannelli e seleziona i file che mancano dall'altra parte o sono più recenti (Total Commander)
        void ComparePanes()
        {
            if (!dual || left.IsComputer || right.IsComputer) { active.Flash(L.T("Servono due cartelle aperte nei due pannelli.", "Two folders must be open in the two panes.")); return; }
            var l = left.Entries.Where(e => e.Kind == EntryKind.File).ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
            var r = right.Entries.Where(e => e.Kind == EntryKind.File).ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
            Func<Entry, Dictionary<string, Entry>, bool> newer = (e, other) =>
            {
                Entry o;
                return !other.TryGetValue(e.Name, out o) || e.Modified > o.Modified.AddSeconds(2) || (e.Size != o.Size && e.Modified >= o.Modified);
            };
            int a = left.SelectWhere(e => e.Kind == EntryKind.File && newer(e, r));
            int b = right.SelectWhere(e => e.Kind == EntryKind.File && newer(e, l));
            active.Flash(L.F("Selezionati i file nuovi o più recenti: {0} a sinistra, {1} a destra. F5 per copiarli dall'altra parte.",
                             "Selected new or newer files: {0} on the left, {1} on the right. F5 copies them to the other side.", a, b));
        }

        void Zip()
        {
            var paths = active.SelectedPaths();
            if (paths.Count == 0 || !CanWriteHere(active)) return;
            string def = (paths.Count == 1 ? Path.GetFileNameWithoutExtension(paths[0].TrimEnd('\\')) : Path.GetFileName(active.Path.TrimEnd('\\'))) + ".zip";
            string name = Ui.Prompt(this, L.T("Comprimi in ZIP", "Compress to ZIP"), L.T("Nome dell'archivio:", "Archive name:"), def);
            if (name == null) return;
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) name += ".zip";
            string bad = Files.BadName(name);
            if (bad != null) { MessageBox.Show(this, bad, "CorbolFile"); return; }
            string zip = Files.Unique(Path.Combine(active.Path, name));
            var pane = active;
            pane.Flash(L.T("Compressione in corso…", "Compressing…"));
            Task.Factory.StartNew(() => FileOps.Zip(paths, zip, CancellationToken.None), TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                if (t.IsFaulted) { MessageBox.Show(this, t.Exception.GetBaseException().Message, "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                var s = new UndoStep { Label = L.F("crea «{0}»", "create \"{0}\"", Path.GetFileName(zip)) };
                s.Created.Add(zip);
                Journal.Push(s);
                pane.Navigate(pane.Path, Path.GetFileName(zip), false);
                pane.Flash(L.F("Creato {0} ({1}).", "Created {0} ({1}).", Path.GetFileName(zip), Shell.Size(new FileInfo(zip).Length)));
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Unzip()
        {
            var f = active.Selected().FirstOrDefault(e => e.Ext == ".zip");
            if (f == null) { active.Flash(L.T("Seleziona un file .zip.", "Select a .zip file.")); return; }
            var pane = active;
            pane.Flash(L.T("Estrazione in corso…", "Extracting…"));
            Task.Factory.StartNew(() => FileOps.Unzip(f.Path, CancellationToken.None), TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                if (t.IsFaulted) { MessageBox.Show(this, t.Exception.GetBaseException().Message, "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                var s = new UndoStep { Label = L.F("estrai «{0}»", "extract \"{0}\"", f.Name) };
                s.Created.Add(t.Result);
                Journal.Push(s);
                pane.Navigate(pane.Path, Path.GetFileName(t.Result), false);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }
}
