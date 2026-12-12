// Pannello dei file: schede (come Dolphin e Nautilus), barra del percorso a "briciole" con l'elenco delle sottocartelle
// (Ctrl+L per scriverlo), filtro immediato (Ctrl+I, come Dolphin), elenco dettagliato veloce (ListView virtuale),
// ricerca a sinistra della tastiera (scrivi le prime lettere), ".." per salire come in Total Commander e Midnight Commander,
// trascinamento da e verso Esplora file, aggiornamento automatico quando la cartella cambia.
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CorbolFile
{
    class PaneTab
    {
        public string Path = Files.Computer;
        public readonly List<string> Back = new List<string>(), Fwd = new List<string>();
        public string FocusName;                 // elemento da rimettere a fuoco tornando qui
        public List<Entry> Results;              // risultati di una ricerca (null = cartella normale)
        public SearchSpec Search;
        public CancellationTokenSource SearchCancel;
        public string SearchStatus = "";
        public string Title
        {
            get
            {
                if (Results != null) return "🔍 " + (Search != null && Search.Name.Length > 0 ? Search.Name : L.T("Ricerca", "Search"));
                if (Path == Files.Computer) return Files.ComputerName;
                string n = System.IO.Path.GetFileName(Path.TrimEnd('\\'));
                return n.Length > 0 ? n : Path;
            }
        }
    }

    class FilePane : UserControl
    {
        public static bool ShowHidden, ShowUp = true;
        public static readonly Color Accent = Color.FromArgb(217, 119, 6), AccentLight = Color.FromArgb(254, 243, 199);

        public readonly ListView List = new ListView
        {
            View = View.Details, VirtualMode = true, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None, AllowDrop = true, LabelEdit = false, HeaderStyle = ColumnHeaderStyle.Clickable
        };
        readonly TabControl tabBar = new TabControl { Dock = DockStyle.Top, Height = 28, Padding = new Point(18, 4), DrawMode = TabDrawMode.OwnerDrawFixed };
        int hoverCloseTab = -1;
        readonly Panel top = new Panel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(0, 3, 0, 3) };
        readonly Panel activeBar = new Panel { Dock = DockStyle.Top, Height = 3 };
        readonly ToolStrip nav = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Left, AutoSize = true, RenderMode = ToolStripRenderMode.System, Padding = new Padding(0), CanOverflow = false, Font = new Font("Segoe UI", 12f) };
        readonly ToolStrip crumbs = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Fill, RenderMode = ToolStripRenderMode.System, Padding = new Padding(2, 0, 2, 0), CanOverflow = false, BackColor = Color.White, Font = new Font("Segoe UI", 12f), LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow };
        readonly TextBox pathBox = new TextBox { Dock = DockStyle.Fill, Visible = false, Font = new Font("Segoe UI", 12f) };
        readonly Panel pathHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White };
        readonly Panel filterBar = new Panel { Dock = DockStyle.Top, Height = 32, Visible = false, Padding = new Padding(4, 3, 4, 3), BackColor = AccentLight };
        readonly TextBox filterBox = new TextBox { Dock = DockStyle.Fill };
        readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 26, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.DimGray, Padding = new Padding(4, 0, 0, 0) };
        readonly TextBox renameBox = new TextBox { Visible = false, BorderStyle = BorderStyle.FixedSingle };
        ToolStripButton btBack, btFwd, btUp;
        readonly System.Windows.Forms.Timer refreshTimer = new System.Windows.Forms.Timer { Interval = 400 }, selTimer = new System.Windows.Forms.Timer { Interval = 120 };
        FileSystemWatcher watcher;

        public readonly List<PaneTab> Tabs = new List<PaneTab>();
        public PaneTab Tab;
        List<Entry> all = new List<Entry>(), view = new List<Entry>();
        int sortCol;
        bool sortDesc, active, loading;
        int loadGen;
        string loadError, loaded;
        Entry renaming;
        CancellationTokenSource sizeCancel;

        public event Action Activated, SelectionChanged, PathChanged, TabsChanged;
        public event Action<string[], string, DragDropEffects> FilesDropped;   // percorsi, cartella di destinazione, copia/sposta
        public event Action<FilePane, Point> ContextMenuRequested;

        public string Path { get { return Tab.Path; } }
        public bool IsSearch { get { return Tab.Results != null; } }
        public bool IsComputer { get { return Tab.Path == Files.Computer && !IsSearch; } }
        public IList<Entry> Entries { get { return view; } }

        public FilePane()
        {
            DoubleBuffered = true;
            BackColor = Color.White;
            List.SmallImageList = Shell.Small;
            SetColumns();
            List.RetrieveVirtualItem += OnRetrieve;
            List.SearchForVirtualItem += OnSearchItem;
            List.ColumnClick += (s, e) => { if (sortCol == e.Column) sortDesc = !sortDesc; else { sortCol = e.Column; sortDesc = e.Column == 1 || e.Column == 3; } ApplyView(true); };
            List.DoubleClick += delegate { OpenFocused(); };
            List.KeyDown += OnListKey;
            List.KeyPress += (s, e) => { if (e.KeyChar == ' ') e.Handled = true; };   // lo Spazio seleziona, non cerca
            List.SelectedIndexChanged += delegate { selTimer.Stop(); selTimer.Start(); };
            List.VirtualItemsSelectionRangeChanged += delegate { selTimer.Stop(); selTimer.Start(); };
            selTimer.Tick += delegate { selTimer.Stop(); UpdateStatus(); if (SelectionChanged != null) SelectionChanged(); };
            List.Enter += delegate { if (Activated != null) Activated(); };
            List.MouseDown += (s, e) => { if (Activated != null) Activated(); if (e.Button == MouseButtons.XButton1) GoBack(); if (e.Button == MouseButtons.XButton2) GoForward(); };
            List.MouseUp += (s, e) =>
            {
                if (e.Button != MouseButtons.Right) return;
                var hit = List.HitTest(e.Location);
                if (hit.Item == null) List.SelectedIndices.Clear();
                if (ContextMenuRequested != null) ContextMenuRequested(this, List.PointToScreen(e.Location));
            };
            List.ItemDrag += OnItemDrag;
            List.DragEnter += OnDragOver;
            List.DragOver += OnDragOver;
            List.DragDrop += OnDragDrop;
            List.Resize += delegate { FitColumns(); };

            // barra del percorso
            btBack = NavButton("◀", L.T("Indietro (Alt+←)", "Back (Alt+←)"), delegate { GoBack(); });
            btFwd = NavButton("▶", L.T("Avanti (Alt+→)", "Forward (Alt+→)"), delegate { GoForward(); });
            btUp = NavButton("▲", L.T("Cartella superiore (Backspace)", "Parent folder (Backspace)"), delegate { GoUp(); });
            NavButton("⟳", L.T("Aggiorna (F5 in Esplora file; qui Ctrl+R)", "Refresh (Ctrl+R)"), delegate { Reload(); });
            crumbs.Resize += delegate { FitCrumbs(); };
            crumbs.MouseDown += (s, e) => { if (crumbs.GetItemAt(e.Location) == null) EditPath(); };
            crumbs.Click += delegate { if (Activated != null) Activated(); };
            pathBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; string p = pathBox.Text; EndEditPath(); NavigateTyped(p); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEditPath(); List.Focus(); }
            };
            pathBox.Leave += delegate { EndEditPath(); };
            pathBox.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            pathBox.AutoCompleteSource = AutoCompleteSource.FileSystemDirectories;
            pathHost.Controls.Add(crumbs);
            pathHost.Controls.Add(pathBox);
            top.Controls.Add(pathHost);
            top.Controls.Add(nav);

            // filtro
            var lf = new Label { Text = L.T("Filtro:", "Filter:"), Dock = DockStyle.Left, AutoSize = true, Padding = new Padding(0, 3, 4, 0) };
            var closeF = new Button { Text = "✕", Dock = DockStyle.Right, Width = 26, FlatStyle = FlatStyle.Flat };
            closeF.FlatAppearance.BorderSize = 0;
            closeF.Click += delegate { HideFilter(); };
            filterBar.Controls.Add(filterBox);
            filterBar.Controls.Add(lf);
            filterBar.Controls.Add(closeF);
            filterBox.TextChanged += delegate { ApplyView(false); };
            filterBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; HideFilter(); }
                else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; List.Focus(); if (view.Count > 0 && List.SelectedIndices.Count == 0) Select(0); }
            };

            // schede
            tabBar.SelectedIndexChanged += delegate
            {
                if (tabBar.SelectedIndex >= 0 && tabBar.SelectedIndex < Tabs.Count && Tabs[tabBar.SelectedIndex] != Tab) SwitchTab(Tabs[tabBar.SelectedIndex]);
            };
            // ogni scheda ha la sua X per chiuderla, come in CorbolPad
            tabBar.DrawItem += (s, e) =>
            {
                if (e.Index < 0 || e.Index >= tabBar.TabCount) return;
                var r = e.Bounds;
                bool sel = e.Index == tabBar.SelectedIndex;
                using (var bg = new SolidBrush(sel ? Color.White : SystemColors.Control)) e.Graphics.FillRectangle(bg, r);
                var cr = TabCloseRect(r);
                var tr = new Rectangle(r.Left + 6, r.Top, cr.Left - r.Left - 8, r.Height);
                TextRenderer.DrawText(e.Graphics, tabBar.TabPages[e.Index].Text, tabBar.Font, tr, SystemColors.ControlText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                if (e.Index == hoverCloseTab) e.Graphics.FillEllipse(Brushes.Gainsboro, cr);
                int h = Math.Max(3, cr.Width / 4), cx = cr.Left + cr.Width / 2, cy = cr.Top + cr.Height / 2;
                using (var p = new Pen(sel || e.Index == hoverCloseTab ? Color.Black : Color.DimGray, 1.4f))
                {
                    e.Graphics.DrawLine(p, cx - h, cy - h, cx + h, cy + h);
                    e.Graphics.DrawLine(p, cx - h, cy + h, cx + h, cy - h);
                }
            };
            tabBar.MouseMove += (s, e) =>
            {
                int hc = -1;
                for (int i = 0; i < tabBar.TabCount; i++) if (TabCloseRect(tabBar.GetTabRect(i)).Contains(e.Location)) { hc = i; break; }
                if (hc != hoverCloseTab) { hoverCloseTab = hc; tabBar.Invalidate(); }
            };
            tabBar.MouseLeave += delegate { if (hoverCloseTab != -1) { hoverCloseTab = -1; tabBar.Invalidate(); } };
            tabBar.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                for (int i = 0; i < tabBar.TabCount; i++)
                    if (TabCloseRect(tabBar.GetTabRect(i)).Contains(e.Location)) { hoverCloseTab = -1; var t = Tabs[i]; BeginInvoke((Action)(() => CloseTab(t))); break; }
            };
            tabBar.MouseUp += (s, e) =>
            {
                int i = TabAt(e.Location);
                if (i < 0) return;
                if (e.Button == MouseButtons.Middle) CloseTab(Tabs[i]);
                else if (e.Button == MouseButtons.Right) ShowTabMenu(Tabs[i], e.Location);
            };

            renameBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EndRename(true); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndRename(false); }
            };
            renameBox.Leave += delegate { EndRename(true); };
            List.Controls.Add(renameBox);

            refreshTimer.Tick += delegate { refreshTimer.Stop(); if (!IsSearch) Reload(); };

            Controls.Add(List);
            Controls.Add(filterBar);
            Controls.Add(top);
            Controls.Add(tabBar);
            Controls.Add(activeBar);
            Controls.Add(status);
            SetActive(false);
        }

        ToolStripButton NavButton(string text, string tip, EventHandler click)
        {
            var b = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(6, 0, 6, 0) };
            b.Click += (s, e) => { if (Activated != null) Activated(); click(s, e); };
            nav.Items.Add(b);
            return b;
        }

        // ---------- colonne ----------

        void SetColumns()
        {
            List.Columns.Clear();
            List.Columns.Add(L.T("Nome", "Name"), 260);
            List.Columns.Add(L.T("Dimensione", "Size"), 80, HorizontalAlignment.Right);
            List.Columns.Add(L.T("Tipo", "Type"), 110);
            List.Columns.Add(L.T("Modificato", "Modified"), 118);
            if (IsSearchSafe) List.Columns.Add(L.T("Cartella", "Folder"), 240);
            if (IsSemantic) List.Columns.Add(L.T("Perché", "Why"), 360);
            FitColumns();
        }

        bool IsSearchSafe { get { return Tab != null && Tab.Results != null; } }
        bool IsSemantic { get { return IsSearchSafe && Tab.Search != null && Tab.Search.Semantic != null; } }

        void FitColumns()
        {
            if (List.Columns.Count < 4) return;
            // pannello stretto: la colonna Tipo si nasconde (l'icona dice già il tipo)
            List.Columns[2].Width = List.ClientSize.Width < 560 ? 0 : 110;
            int others = 0;
            for (int i = 1; i < List.Columns.Count; i++) others += List.Columns[i].Width;
            int w = List.ClientSize.Width - others - SystemInformation.VerticalScrollBarWidth - 2;
            List.Columns[0].Width = Math.Max(150, w);
        }

        void SortGlyphs()
        {
            string[] names = { L.T("Nome", "Name"), L.T("Dimensione", "Size"), L.T("Tipo", "Type"), L.T("Modificato", "Modified"), L.T("Cartella", "Folder"), L.T("Perché", "Why") };
            for (int i = 0; i < List.Columns.Count; i++)
                List.Columns[i].Text = names[i] + (i == sortCol ? (sortDesc ? "  ▼" : "  ▲") : "");
        }

        // ---------- stato attivo ----------

        public void SetActive(bool on)
        {
            active = on;
            activeBar.BackColor = on ? Accent : Color.FromArgb(225, 225, 225);
            List.BackColor = Color.White;
        }

        public bool IsActive { get { return active; } }

        // ---------- schede ----------

        public PaneTab NewTab(string path, bool select)
        {
            var t = new PaneTab { Path = path ?? Files.Computer };
            int at = Tab != null ? Tabs.IndexOf(Tab) + 1 : Tabs.Count;
            Tabs.Insert(at, t);
            if (select) SwitchTab(t); else RefreshTabs();
            return t;
        }

        // Schede salvate alla chiusura: si ricreano e si carica quella che era aperta
        public void InitTabs(IList<string> paths, int sel)
        {
            Tabs.Clear();
            foreach (var p in paths)
                if (!Tabs.Any(x => SamePath(x.Path, p))) Tabs.Add(new PaneTab { Path = p });   // schede doppie salvate: una sola
            if (Tabs.Count == 0) Tabs.Add(new PaneTab());
            Tab = null;
            string selPath = sel >= 0 && sel < paths.Count ? paths[sel] : null;
            SwitchTab(Tabs.FirstOrDefault(x => SamePath(x.Path, selPath)) ?? Tabs[0]);
        }

        public void CloseTab(PaneTab t)
        {
            if (Tabs.Count <= 1) return;
            if (t.SearchCancel != null) t.SearchCancel.Cancel();
            int i = Tabs.IndexOf(t);
            Tabs.Remove(t);
            if (t == Tab) SwitchTab(Tabs[Math.Min(i, Tabs.Count - 1)]);
            else RefreshTabs();
        }

        public void CloseCurrentTab() { CloseTab(Tab); }

        // Apre la cartella in una scheda: se è già aperta in un'altra scheda passa a quella, senza doppioni
        public PaneTab OpenTab(string path)
        {
            var t = Tabs.FirstOrDefault(x => x.Results == null && SamePath(x.Path, path));
            if (t == null) return NewTab(path, true);
            if (t != Tab) SwitchTab(t);
            return t;
        }

        static bool SamePath(string a, string b)
        {
            return Files.Same((a ?? "").TrimEnd('\\'), (b ?? "").TrimEnd('\\'));
        }

        public void CloseOtherTabs(PaneTab keep)
        {
            foreach (var t in Tabs.Where(x => x != keep && x.SearchCancel != null)) t.SearchCancel.Cancel();
            Tabs.RemoveAll(x => x != keep);
            if (keep != Tab) SwitchTab(keep); else RefreshTabs();
        }

        public void CloseTabsToRight(PaneTab t)
        {
            int i = Tabs.IndexOf(t);
            var drop = Tabs.Skip(i + 1).ToList();
            if (drop.Count == 0) return;
            foreach (var x in drop) { if (x.SearchCancel != null) x.SearchCancel.Cancel(); Tabs.Remove(x); }
            if (!Tabs.Contains(Tab)) SwitchTab(t); else RefreshTabs();
        }

        int TabAt(Point pt)
        {
            for (int i = 0; i < tabBar.TabCount; i++) if (tabBar.GetTabRect(i).Contains(pt)) return i;
            return -1;
        }

        Rectangle TabCloseRect(Rectangle r)
        {
            int s = Math.Min(r.Height - 6, 18);
            return new Rectangle(r.Right - s - 4, r.Top + (r.Height - s) / 2, s, s);
        }

        void ShowTabMenu(PaneTab t, Point pt)
        {
            var m = new ContextMenuStrip { Font = new Font("Segoe UI", 12f) };
            int i = Tabs.IndexOf(t);
            m.Items.Add(L.T("Chiudi la scheda", "Close tab") + "\tCtrl+W", null, delegate { CloseTab(t); });
            m.Items.Add(L.T("Chiudi le altre schede", "Close other tabs"), null, delegate { CloseOtherTabs(t); });
            var right = m.Items.Add(L.T("Chiudi le schede a destra", "Close tabs to the right"), null, delegate { CloseTabsToRight(t); });
            right.Enabled = i < Tabs.Count - 1;
            m.Closed += delegate { BeginInvoke((Action)(() => m.Dispose())); };
            MenuScreen.Keep(m);
            m.Show(tabBar, pt);
        }

        public void NextTab(int dir)
        {
            if (Tabs.Count < 2) return;
            int i = (Tabs.IndexOf(Tab) + dir + Tabs.Count) % Tabs.Count;
            SwitchTab(Tabs[i]);
        }

        void SwitchTab(PaneTab t)
        {
            if (Tab != null) Tab.FocusName = FocusedName();
            Tab = t;
            RefreshTabs();
            HideFilter();
            SetColumns();
            if (t.Results != null) ShowResults(); else LoadDir(t.Path, t.FocusName);
        }

        void RefreshTabs()
        {
            tabBar.SuspendLayout();
            while (tabBar.TabPages.Count > Tabs.Count) tabBar.TabPages.RemoveAt(tabBar.TabPages.Count - 1);
            while (tabBar.TabPages.Count < Tabs.Count) tabBar.TabPages.Add(new TabPage());
            for (int i = 0; i < Tabs.Count; i++)
            {
                string title = Tabs[i].Title;
                if (title.Length > 24) title = title.Substring(0, 22) + "…";
                if (tabBar.TabPages[i].Text != title) tabBar.TabPages[i].Text = title;
                tabBar.TabPages[i].ToolTipText = Tabs[i].Path;
            }
            tabBar.ShowToolTips = true;
            int sel = Tabs.IndexOf(Tab);
            if (sel >= 0 && tabBar.SelectedIndex != sel) tabBar.SelectedIndex = sel;
            tabBar.Visible = Tabs.Count > 1;   // una sola scheda: niente barra, come in Dolphin
            tabBar.ResumeLayout();
            if (TabsChanged != null) TabsChanged();
        }

        // ---------- navigazione ----------

        public void Navigate(string path) { Navigate(path, null, true); }

        public void Navigate(string path, string focus, bool history)
        {
            path = Files.Normalize(path);
            signInAsked = null;   // nuova cartella scelta da chi usa l'app: se serve, si richiede utente e password
            if (path != Files.Computer && !NetPlaces.IsServer(path) && !Directory.Exists(path))
            {
                if (File.Exists(path)) { focus = System.IO.Path.GetFileName(path); path = System.IO.Path.GetDirectoryName(path); }
                // \\PC\cartella senza accesso sembra non esistere: la si apre lo stesso, l'errore dirà se serve un utente
                else if (!path.StartsWith(@"\\")) { Flash(L.F("Cartella non trovata: {0}", "Folder not found: {0}", path)); return; }
            }
            if (Tab.Results != null) StopSearch();
            bool same = Files.Same(path, Tab.Path) && Tab.Results == null;
            if (history && !same)
            {
                Tab.Back.Add(Tab.Path);
                if (Tab.Back.Count > 100) Tab.Back.RemoveAt(0);
                Tab.Fwd.Clear();
            }
            bool wasSearch = Tab.Results != null;
            Tab.Results = null;
            Tab.Search = null;
            Tab.Path = path;
            if (wasSearch) SetColumns();
            HideFilter();
            LoadDir(path, focus);
        }

        void NavigateTyped(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return;
            // indirizzi web e comandi: si aprono con Windows
            if (text.StartsWith("http://") || text.StartsWith("https://")) { Shell.Open(FindForm(), text); return; }
            string p = text;
            if (!System.IO.Path.IsPathRooted(p) && !p.StartsWith("~") && !p.StartsWith("%") && Path != Files.Computer)
                p = System.IO.Path.Combine(Path, p);
            Navigate(p);
        }

        public void GoUp()
        {
            if (IsSearch) { Navigate(Tab.Path, null, false); return; }
            string p = Files.Parent(Path);
            if (p == null) return;
            string name = Path.Length <= 3 ? Path : System.IO.Path.GetFileName(Path);
            Navigate(p, name, true);
        }

        public void GoBack()
        {
            if (Tab.Back.Count == 0) return;
            string p = Tab.Back[Tab.Back.Count - 1];
            Tab.Back.RemoveAt(Tab.Back.Count - 1);
            Tab.Fwd.Add(Tab.Path);
            Navigate(p, null, false);
        }

        public void GoForward()
        {
            if (Tab.Fwd.Count == 0) return;
            string p = Tab.Fwd[Tab.Fwd.Count - 1];
            Tab.Fwd.RemoveAt(Tab.Fwd.Count - 1);
            Tab.Back.Add(Tab.Path);
            Navigate(p, null, false);
        }

        public void Reload() { if (IsSearch) ShowResults(); else LoadDir(Tab.Path, null); }

        void LoadDir(string path, string focus)
        {
            int gen = ++loadGen;
            loading = true;
            loadError = null;
            Watch(null);
            BuildCrumbs();
            UpdateNav();
            UpdateStatus();
            if (PathChanged != null) PathChanged();
            bool hidden = ShowHidden;
            bool same = Files.Same(path, loaded);
            var keepSel = same ? SelectedNames() : new List<string>();
            string prevFocus = same ? FocusedName() : null;
            int top = 0;
            try { if (same && List.TopItem != null) top = List.TopItem.Index; } catch { }
            loaded = path;
            bool needSignIn = false;
            Task.Factory.StartNew(() =>
            {
                try { return Files.List(path, hidden); }
                catch (Exception ex)
                {
                    needSignIn = path.StartsWith(@"\\") && NetPlaces.IsAuthError(ex);
                    loadError = ex is NetAuthException ? ex.Message
                              : ex is UnauthorizedAccessException || needSignIn ? L.T("Accesso negato a questa cartella.", "Access to this folder is denied.") : ex.Message;
                    return new List<Entry>();
                }
            }).ContinueWith(t =>
            {
                if (IsDisposed || gen != loadGen) return;
                loading = false;
                all = t.Result;
                if (loadError == null && path.StartsWith(@"\\")) NetPlaces.Remember(path);
                if (needSignIn) AskSignIn(path);
                if (ShowUp && path != Files.Computer) all.Insert(0, new Entry { Kind = EntryKind.Up, Name = "..", Path = Files.Parent(path) ?? "" });
                if (!same) ResetScroll();
                ApplyView(false);
                if (focus != null) FocusName(focus, true);
                else
                {
                    // stessa cartella ricaricata (es. cambiata da un altro programma): restano scorrimento, selezione e fuoco
                    // (TopItem di WinForms qui non funziona: si scorre in fondo e poi indietro fino alla riga che era in cima)
                    try { if (top > 0 && top < view.Count) { List.EnsureVisible(view.Count - 1); List.EnsureVisible(top); } } catch { }
                    if (keepSel.Count > 0) SelectNames(keepSel);
                    if (prevFocus != null) FocusName(prevFocus, false);
                    else if (view.Count > 0 && keepSel.Count == 0) { List.FocusedItem = List.Items[0]; List.EnsureVisible(0); }
                }
                Watch(path);
                if (PathChanged != null) PathChanged();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // Un PC della rete chiede utente e password: la finestra di Windows (con "Memorizza credenziali"), una volta sola per
        // ogni apertura; se l'accesso riesce la cartella si ricarica
        string signInAsked;

        void AskSignIn(string path)
        {
            string server = NetPlaces.ServerOf(path);
            if (server == null || Files.Same(signInAsked, server)) return;
            signInAsked = server;
            BeginInvoke((Action)(() =>
            {
                if (IsDisposed || !Files.Same(Tab.Path, path)) return;
                string err = NetPlaces.SignIn(FindForm(), server);
                if (err == null) Reload();
                else if (err.Length > 0) Flash(err);
            }));
        }

        // Aggiornamento automatico quando la cartella cambia (anche per mano di altri programmi)
        void Watch(string path)
        {
            if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); watcher = null; }
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                watcher = new FileSystemWatcher(path) { IncludeSubdirectories = false, SynchronizingObject = this,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes };
                FileSystemEventHandler h = delegate { refreshTimer.Stop(); refreshTimer.Start(); };
                watcher.Created += h; watcher.Deleted += h; watcher.Changed += h;
                watcher.Renamed += (s, e) => { refreshTimer.Stop(); refreshTimer.Start(); };
                watcher.EnableRaisingEvents = true;
            }
            catch { watcher = null; }
        }

        // ---------- ricerca ----------

        public void StartSearch(SearchSpec spec)
        {
            if (Tab.Results != null) StopSearch();
            else Tab.Back.Add(Tab.Path);
            Tab.Fwd.Clear();
            if (spec.Semantic != null) spec.Root = spec.SemScope ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(spec.Root)) spec.Root = Tab.Path == Files.Computer ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : Tab.Path;
            Tab.Path = spec.Root;
            Tab.Search = spec;
            Tab.Results = new List<Entry>();
            var tab = Tab;
            var cts = tab.SearchCancel = new CancellationTokenSource();
            tab.SearchStatus = L.T("Ricerca in corso…", "Searching…");
            SetColumns();
            sortCol = spec.Semantic != null ? 5 : 4; sortDesc = false;   // per significato: il più pertinente in cima
            ShowResults();
            RefreshTabs();
            var ui = TaskScheduler.FromCurrentSynchronizationContext();
            DateTime lastStatus = DateTime.MinValue;
            Task.Factory.StartNew(() =>
            {
                spec.Run(batch =>
                {
                    BeginInvokeSafe(() =>
                    {
                        if (tab.Results == null || tab.SearchCancel != cts) return;
                        tab.Results.AddRange(batch);
                        if (tab == Tab) { all = tab.Results; ApplyView(false); }
                    });
                }, folder =>
                {
                    if ((DateTime.Now - lastStatus).TotalMilliseconds < 200) return;
                    lastStatus = DateTime.Now;
                    BeginInvokeSafe(() => { if (tab.SearchCancel == cts) { tab.SearchStatus = L.T("Cerco in", "Searching in") + " " + folder; if (tab == Tab) UpdateStatus(); } });
                }, cts.Token);
            }, cts.Token).ContinueWith(t =>
            {
                if (tab.SearchCancel != cts) return;
                tab.SearchCancel = null;
                int n = tab.Results != null ? tab.Results.Count : 0;
                tab.SearchStatus = (cts.IsCancellationRequested ? L.T("Ricerca interrotta", "Search stopped") : L.T("Ricerca finita", "Search finished"))
                                 + (n >= spec.Limit ? " " + L.F("(primi {0} risultati)", "(first {0} results)", spec.Limit) : "")
                                 + (spec.Note != null ? " · " + spec.Note : "");
                if (tab == Tab) { UpdateStatus(); if (PathChanged != null) PathChanged(); }
            }, ui);
        }

        void BeginInvokeSafe(Action a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { }
        }

        public bool Searching { get { return Tab.SearchCancel != null; } }

        public void StopSearch()
        {
            if (Tab.SearchCancel != null) Tab.SearchCancel.Cancel();
        }

        void ShowResults()
        {
            loadGen++;
            loading = false;
            loadError = null;
            loaded = null;
            Watch(null);
            all = Tab.Results;
            BuildCrumbs();
            UpdateNav();
            ResetScroll();
            ApplyView(false);
            if (PathChanged != null) PathChanged();
        }

        // ---------- vista: filtro e ordinamento ----------

        void ApplyView(bool keepFocus)
        {
            string focus = keepFocus ? FocusedName() : null;
            var sel = keepFocus ? SelectedNames() : null;
            var match = Files.NameMatcher(filterBar.Visible ? filterBox.Text : "");
            view = all.Where(e => e.Kind == EntryKind.Up || match(e.Name)).ToList();
            if (!IsComputer)
            {
                int col = sortCol < List.Columns.Count ? sortCol : 0;
                bool desc = sortDesc;
                view.Sort((a, b) => Files.Compare(a, b, col, desc));
            }
            // icone delle prime righe caricate prima di disegnare (non durante il disegno: vedi OnRetrieve)
            for (int i = 0; i < view.Count && i < 200; i++)
                if (view[i].Icon == -2) view[i].Icon = Shell.IconIndex(view[i]);
            List.SelectedIndices.Clear();
            List.VirtualListSize = view.Count;
            List.Invalidate();
            SortGlyphs();
            if (sel != null && sel.Count > 0) SelectNames(sel);
            if (focus != null) FocusName(focus, false);
            UpdateStatus();
        }

        // Contenuto nuovo (altra cartella, risultati): la lista riparte dall'inizio. Senza questo WinForms tiene la
        // posizione di scorrimento della cartella precedente e, se quella era più lunga, la lista resta bianca.
        bool repaintQueued;

        void ResetScroll()
        {
            // in cima PRIMA di cambiare il numero di righe: dopo, Windows non sa più scorrere indietro e la prima
            // riga resta a metà pagina (sopra bianco, e le righe sotto si vedono solo cliccandole)
            try
            {
                List.SelectedIndices.Clear();
                if (List.VirtualListSize > 0) List.EnsureVisible(0);
                List.VirtualListSize = 0;
            }
            catch { }
        }

        void OnRetrieve(object sender, RetrieveVirtualItemEventArgs e)
        {
            if (e.ItemIndex >= view.Count) { e.Item = new ListViewItem(""); return; }
            var en = view[e.ItemIndex];
            if (en.Icon == -2)
            {
                // un'icona nuova aggiunta mentre la lista si disegna può interromperne il disegno: le righe
                // successive restavano bianche (c'erano, ma si vedevano solo cliccandole). Si ridisegna tutto dopo.
                int n = Shell.Small.Images.Count;
                en.Icon = Shell.IconIndex(en);
                if (Shell.Small.Images.Count != n && !repaintQueued) { repaintQueued = true; BeginInvokeSafe(() => { repaintQueued = false; List.Invalidate(); }); }
            }
            string size;
            if (en.Kind == EntryKind.Drive) size = en.Size >= 0 ? L.F("{0} liberi su {1}", "{0} free of {1}", Shell.Size(en.Free), Shell.Size(en.Size)) : "";
            else if (en.Kind == EntryKind.Up) size = "";
            else if (en.IsDir) size = en.Size >= 0 ? Shell.Size(en.Size) : "<DIR>";
            else size = Shell.Size(en.Size);
            var it = new ListViewItem(en.Name, en.Icon);
            it.SubItems.Add(size);
            it.SubItems.Add(en.Kind == EntryKind.Up ? "" : Shell.TypeName(en));
            it.SubItems.Add(en.Kind == EntryKind.File || en.Kind == EntryKind.Dir ? en.Modified.ToString("g") : "");
            if (List.Columns.Count > 4) it.SubItems.Add(en.Folder);
            if (List.Columns.Count > 5) it.SubItems.Add(en.Snippet ?? "");
            if (en.Hidden) it.ForeColor = Color.Gray;
            e.Item = it;
        }

        void OnSearchItem(object sender, SearchForVirtualItemEventArgs e)
        {
            // ricerca con le prime lettere: dal punto attuale in avanti, poi dall'inizio
            for (int pass = 0; pass < 2; pass++)
                for (int i = pass == 0 ? Math.Max(0, e.StartIndex) : 0; i < (pass == 0 ? view.Count : Math.Min(e.StartIndex, view.Count)); i++)
                    if (view[i].Name.StartsWith(e.Text, StringComparison.CurrentCultureIgnoreCase)) { e.Index = i; return; }
        }

        // ---------- selezione ----------

        public Entry Current
        {
            get
            {
                var f = List.FocusedItem;
                int i = f != null ? f.Index : -1;
                return i >= 0 && i < view.Count ? view[i] : null;
            }
        }

        string FocusedName() { var f = Current; return f != null ? f.Name : null; }

        // Elementi selezionati (senza ".."); se nessuno è selezionato, quello a fuoco
        public List<Entry> Selected(bool orFocused = true)
        {
            var r = new List<Entry>();
            foreach (int i in List.SelectedIndices) if (i < view.Count && view[i].Kind != EntryKind.Up) r.Add(view[i]);
            if (r.Count == 0 && orFocused)
            {
                var f = Current;
                if (f != null && f.Kind != EntryKind.Up) r.Add(f);
            }
            return r;
        }

        public List<string> SelectedPaths() { return Selected(false).Where(e => e.Kind != EntryKind.Drive).Select(e => e.Path).ToList(); }

        List<string> SelectedNames() { return Selected(false).Select(e => e.Name).ToList(); }

        public void Select(int i)
        {
            if (i < 0 || i >= view.Count) return;
            List.SelectedIndices.Clear();
            List.SelectedIndices.Add(i);
            List.FocusedItem = List.Items[i];
            List.EnsureVisible(i);
        }

        public void FocusName(string name, bool select)
        {
            int i = view.FindIndex(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            if (i < 0) { if (view.Count > 0 && select) Select(0); return; }
            if (select) Select(i);
            else { List.FocusedItem = List.Items[i]; List.EnsureVisible(i); }
        }

        public void SelectNames(IEnumerable<string> names)
        {
            var set = new HashSet<string>(names.Select(n => System.IO.Path.GetFileName(n.TrimEnd('\\'))), StringComparer.OrdinalIgnoreCase);
            List.SelectedIndices.Clear();
            int first = -1;
            for (int i = 0; i < view.Count; i++)
                if (set.Contains(view[i].Name) && view[i].Kind != EntryKind.Up) { List.SelectedIndices.Add(i); if (first < 0) first = i; }
            if (first >= 0) { List.FocusedItem = List.Items[first]; List.EnsureVisible(first); }
        }

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref LVITEM l);
        [StructLayout(LayoutKind.Sequential)]
        struct LVITEM { public int mask, iItem, iSubItem, state, stateMask; public IntPtr pszText; public int cchTextMax, iImage; public IntPtr lParam; }

        public void SelectAll()
        {
            // in modalità virtuale si selezionano tutti con un solo messaggio (indice -1)
            var it = new LVITEM { mask = 8 /* LVIF_STATE */, state = 2, stateMask = 2 /* LVIS_SELECTED */ };
            SendMessage(List.Handle, 0x102B /* LVM_SETITEMSTATE */, (IntPtr)(-1), ref it);
            if (view.Count > 0 && view[0].Kind == EntryKind.Up) List.SelectedIndices.Remove(0);
            selTimer.Stop(); selTimer.Start();
        }

        public void InvertSelection()
        {
            var sel = new HashSet<int>(List.SelectedIndices.Cast<int>());
            List.SelectedIndices.Clear();
            for (int i = 0; i < view.Count; i++) if (!sel.Contains(i) && view[i].Kind != EntryKind.Up) List.SelectedIndices.Add(i);
        }

        // Seleziona (o deseleziona) per nome con caratteri jolly, come il "+" e il "-" di Total Commander e Midnight Commander
        public int SelectPattern(string pattern, bool add)
        {
            var m = Files.NameMatcher(pattern);
            int n = 0;
            for (int i = 0; i < view.Count; i++)
            {
                if (view[i].Kind == EntryKind.Up || !m(view[i].Name)) continue;
                if (add) List.SelectedIndices.Add(i); else List.SelectedIndices.Remove(i);
                n++;
            }
            return n;
        }

        // Seleziona le voci per cui test è vero (es. confronto tra i pannelli)
        public int SelectWhere(Func<Entry, bool> test)
        {
            List.SelectedIndices.Clear();
            int n = 0;
            for (int i = 0; i < view.Count; i++) if (view[i].Kind != EntryKind.Up && test(view[i])) { List.SelectedIndices.Add(i); n++; }
            return n;
        }

        // ---------- tastiera ----------

        void OnListKey(object sender, KeyEventArgs e)
        {
            if (renameBox.Visible) return;
            switch (e.KeyData)
            {
                case Keys.Enter: OpenFocused(); break;
                case Keys.Back: GoUp(); break;
                case Keys.Alt | Keys.Up: GoUp(); break;
                case Keys.Alt | Keys.Left: GoBack(); break;
                case Keys.Alt | Keys.Right: GoForward(); break;
                case Keys.Control | Keys.A: SelectAll(); break;
                case Keys.Insert: ToggleFocused(true); break;
                case Keys.Space: ToggleFocused(true); break;
                case Keys.Multiply: InvertSelection(); break;
                case Keys.Escape:
                    if (Searching) StopSearch();
                    else if (filterBar.Visible) HideFilter();
                    else List.SelectedIndices.Clear();
                    break;
                default: return;
            }
            e.Handled = e.SuppressKeyPress = true;
        }

        // Insert/Spazio: seleziona o deseleziona e passa al successivo; su una cartella ne calcola la dimensione (Total Commander)
        void ToggleFocused(bool next)
        {
            var f = List.FocusedItem;
            if (f == null) return;
            int i = f.Index;
            if (i >= view.Count) return;
            if (view[i].Kind != EntryKind.Up)
            {
                if (List.SelectedIndices.Contains(i)) List.SelectedIndices.Remove(i); else List.SelectedIndices.Add(i);
                if (view[i].Kind == EntryKind.Dir && view[i].Size < 0) ComputeSizes(new List<Entry> { view[i] });
            }
            if (next && i + 1 < view.Count) { List.FocusedItem = List.Items[i + 1]; List.EnsureVisible(i + 1); }
        }

        public void OpenFocused()
        {
            var e = Current;
            if (e == null) return;
            if (e.Kind == EntryKind.Up) GoUp();
            else if (e.IsDir) Navigate(e.Path);
            else
            {
                try { Shell.Open(FindForm(), e.Path); }
                catch (Exception ex) { Flash(ex.Message); }
            }
        }

        // ---------- dimensioni delle cartelle (calcolate su richiesta, come lo Spazio di Total Commander) ----------

        public void ComputeSizes(List<Entry> dirs)
        {
            dirs = dirs.Where(d => d.Kind == EntryKind.Dir).ToList();
            if (dirs.Count == 0) dirs = view.Where(d => d.Kind == EntryKind.Dir).ToList();
            if (dirs.Count == 0) return;
            if (sizeCancel != null) sizeCancel.Cancel();
            var cts = sizeCancel = new CancellationTokenSource();
            Flash(L.T("Calcolo delle dimensioni…", "Computing sizes…"));
            Task.Factory.StartNew(() =>
            {
                foreach (var d in dirs)
                {
                    if (cts.IsCancellationRequested) return;
                    long s = Files.DirSize(d.Path, cts.Token);
                    if (cts.IsCancellationRequested) return;
                    d.Size = s;
                    BeginInvokeSafe(() => { List.Invalidate(); UpdateStatus(); });
                }
            }, cts.Token);
        }

        // ---------- rinomina sul posto (F2) ----------

        public void BeginRename()
        {
            var e = Current;
            if (e == null || e.Kind == EntryKind.Up || e.Kind == EntryKind.Drive) return;
            int i = view.IndexOf(e);
            List.EnsureVisible(i);
            var r = List.GetItemRect(i, ItemBoundsPortion.Label);
            renaming = e;
            renameBox.Font = List.Font;
            renameBox.SetBounds(r.Left, r.Top - 1, Math.Max(200, List.Columns[0].Width - (r.Left - List.GetItemRect(i, ItemBoundsPortion.Entire).Left)), r.Height + 4);
            renameBox.Text = e.Name;
            renameBox.Visible = true;
            renameBox.Focus();
            // si seleziona il nome senza l'estensione, come in Esplora file e Dolphin
            int dot = e.IsDir ? -1 : e.Name.LastIndexOf('.');
            renameBox.Select(0, dot > 0 ? dot : e.Name.Length);
        }

        void EndRename(bool commit)
        {
            if (renaming == null) return;
            var e = renaming;
            renaming = null;
            string name = renameBox.Text.Trim();
            renameBox.Visible = false;
            List.Focus();
            if (!commit || name == e.Name) return;
            string err = FileOps.Rename(e.Path, name);
            if (err != null) { MessageBox.Show(FindForm(), err, "CorbolFile", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (IsSearch)
            {
                e.Path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(e.Path.TrimEnd('\\')), name);
                e.Name = name;
                ApplyView(false);
                FocusName(name, true);
            }
            else LoadDir(Tab.Path, name);
        }

        // ---------- filtro (Ctrl+I) ----------

        public void ShowFilter()
        {
            filterBar.Visible = true;
            filterBox.Focus();
            filterBox.SelectAll();
        }

        public void HideFilter()
        {
            if (!filterBar.Visible) return;
            filterBar.Visible = false;
            filterBox.Text = "";
            ApplyView(true);
            List.Focus();
        }

        // ---------- barra del percorso ----------

        public void EditPath()
        {
            if (Activated != null) Activated();
            pathBox.Text = Path;
            crumbs.Visible = false;
            pathBox.Visible = true;
            pathBox.Focus();
            pathBox.SelectAll();
        }

        void EndEditPath()
        {
            if (!pathBox.Visible) return;
            pathBox.Visible = false;
            crumbs.Visible = true;
        }

        void BuildCrumbs()
        {
            crumbs.SuspendLayout();
            crumbs.Items.Clear();
            var pc = new ToolStripButton("💻 " + Files.ComputerName) { DisplayStyle = ToolStripItemDisplayStyle.Text };
            pc.Click += delegate { Navigate(Files.Computer); };
            crumbs.Items.Add(pc);
            crumbs.Items.Add(SubMenu(Files.Computer));
            if (Path != Files.Computer)
            {
                var parts = new List<string>();
                string p = Path;
                while (!string.IsNullOrEmpty(p)) { parts.Insert(0, p); p = Files.Parent(p); }
                foreach (var part in parts)
                {
                    string target = part;
                    string label = part.Length <= 3 ? part.TrimEnd('\\') : System.IO.Path.GetFileName(part);
                    if (string.IsNullOrEmpty(label)) label = part;
                    var b = new ToolStripButton(label) { DisplayStyle = ToolStripItemDisplayStyle.Text };
                    if (Files.Same(part, Path) && !IsSearch) b.Font = new Font(crumbs.Font, FontStyle.Bold);
                    b.Click += delegate { Navigate(target); };
                    crumbs.Items.Add(b);
                    crumbs.Items.Add(SubMenu(target));
                }
            }
            if (IsSearch)
            {
                crumbs.Items.Add(new ToolStripLabel("🔍 " + Tab.Search.Describe()) { ForeColor = Accent });
            }
            crumbs.ResumeLayout();
            FitCrumbs();
        }

        // Percorso troppo lungo: si nascondono le prime briciole (resta visibile la parte finale, la più utile)
        void FitCrumbs()
        {
            if (crumbs.Items.Count == 0) return;
            foreach (ToolStripItem it in crumbs.Items) it.Visible = true;
            int avail = crumbs.ClientSize.Width - 8, total = 0;
            foreach (ToolStripItem it in crumbs.Items) total += it.GetPreferredSize(Size.Empty).Width + it.Margin.Horizontal;
            // si tolgono a coppie (nome + "›") partendo da dopo "Questo PC", lasciando sempre le ultime due
            for (int i = 2; total > avail && i < crumbs.Items.Count - 2; i++)
            {
                var it = crumbs.Items[i];
                total -= it.GetPreferredSize(Size.Empty).Width + it.Margin.Horizontal;
                it.Visible = false;
            }
            if (crumbs.Items.Count > 2 && !crumbs.Items[2].Visible) crumbs.Items[0].Text = "💻 …"; else crumbs.Items[0].Text = "💻 " + Files.ComputerName;
        }

        // "›" con l'elenco delle sottocartelle, come in Dolphin e in Esplora file
        ToolStripDropDownButton SubMenu(string dir)
        {
            var dd = new ToolStripDropDownButton("›") { ShowDropDownArrow = false, Padding = new Padding(0), ForeColor = Color.Gray };
            dd.DropDownItems.Add("…");            dd.DropDownOpening += delegate
            {
                dd.DropDownItems.Clear();
                try
                {
                    IEnumerable<Entry> subs = dir == Files.Computer ? Files.Drives() :
                        new DirectoryInfo(dir).EnumerateDirectories().Select(d => Entry.From(d)).Where(d => ShowHidden || !d.Hidden)
                            .OrderBy(d => d.Name, Comparer<string>.Create((a, b) => Shell.StrCmpLogicalW(a, b))).Take(300);
                    foreach (var s in subs)
                    {
                        string target = s.Path;
                        var it = new ToolStripMenuItem(s.Name, null, delegate { Navigate(target); });
                        if (Files.IsInside(Path, target)) it.Font = new Font(it.Font, FontStyle.Bold);
                        dd.DropDownItems.Add(it);
                    }
                }
                catch (Exception ex) { dd.DropDownItems.Add(new ToolStripMenuItem(ex.Message) { Enabled = false }); }
                if (dd.DropDownItems.Count == 0) dd.DropDownItems.Add(new ToolStripMenuItem(L.T("(nessuna sottocartella)", "(no subfolders)")) { Enabled = false });
            };
            MenuScreen.Keep(dd);   // dopo chi riempie l'elenco: la direzione si sceglie sulla misura vera
            return dd;
        }

        void UpdateNav()
        {
            btBack.Enabled = Tab.Back.Count > 0;
            btFwd.Enabled = Tab.Fwd.Count > 0;
            btUp.Enabled = IsSearch || Files.Parent(Path) != null;
        }

        // ---------- stato ----------

        string flash;
        DateTime flashUntil;

        public void Flash(string text)
        {
            flash = text;
            flashUntil = DateTime.Now.AddSeconds(4);
            UpdateStatus();
            var t = new System.Windows.Forms.Timer { Interval = 4100 };
            t.Tick += delegate { t.Stop(); t.Dispose(); UpdateStatus(); };
            t.Start();
        }

        public void UpdateStatus()
        {
            if (flash != null && DateTime.Now < flashUntil) { status.Text = flash; status.ForeColor = Accent; return; }
            status.ForeColor = Color.DimGray;
            if (loading) { status.Text = L.T("Caricamento…", "Loading…"); return; }
            if (loadError != null) { status.Text = "⚠ " + loadError; status.ForeColor = Color.Firebrick; return; }
            int dirs = view.Count(e => e.Kind == EntryKind.Dir), files = view.Count(e => e.Kind == EntryKind.File);
            string s = IsComputer ? L.F("{0} unità", "{0} drives", view.Count) : L.F("{0} cartelle, {1} file", "{0} folders, {1} files", dirs, files);
            var sel = Selected(false);
            if (sel.Count > 0)
            {
                long size = sel.Where(e => e.Size > 0 && e.Kind != EntryKind.Drive).Sum(e => e.Size);
                s += "  ·  " + L.F("{0} selezionati", "{0} selected", sel.Count) + (size > 0 ? " (" + Shell.Size(size) + ")" : "");
            }
            if (IsSearch) s = Tab.SearchStatus + "  ·  " + s;
            else if (!IsComputer)
            {
                try
                {
                    var d = new DriveInfo(System.IO.Path.GetPathRoot(Path));
                    if (d.IsReady) s += "  ·  " + L.F("{0} liberi", "{0} free", Shell.Size(d.AvailableFreeSpace));
                }
                catch { }
            }
            status.Text = s;
        }

        // ---------- trascinamento ----------

        void OnItemDrag(object sender, ItemDragEventArgs e)
        {
            var paths = SelectedPaths();
            if (paths.Count == 0) return;
            var data = new DataObject(DataFormats.FileDrop, paths.ToArray());
            List.DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }

        string DropTarget(Point screen)
        {
            var pt = List.PointToClient(screen);
            var hit = List.HitTest(pt);
            if (hit.Item != null && hit.Item.Index < view.Count)
            {
                var en = view[hit.Item.Index];
                if (en.IsDir) return en.Kind == EntryKind.Up ? Files.Parent(Path) : en.Path;
            }
            return IsSearch || IsComputer ? null : Path;
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            e.Effect = DragDropEffects.None;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            string target = DropTarget(new Point(e.X, e.Y));
            if (files == null || string.IsNullOrEmpty(target)) return;
            // niente dentro sé stesso o nella cartella da cui viene
            if (files.Any(f => Files.IsInside(target, f) || Files.Same(System.IO.Path.GetDirectoryName(f.TrimEnd('\\')), target))) return;
            bool ctrl = (e.KeyState & 8) != 0, shift = (e.KeyState & 4) != 0;
            if (ctrl) e.Effect = DragDropEffects.Copy;
            else if (shift) e.Effect = DragDropEffects.Move;
            else e.Effect = Files.SameVolume(files[0], target) ? DragDropEffects.Move : DragDropEffects.Copy;   // come Esplora file
            e.Effect &= e.AllowedEffect;
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            string target = DropTarget(new Point(e.X, e.Y));
            if (files == null || target == null || e.Effect == DragDropEffects.None) return;
            if (FilesDropped != null) FilesDropped(files, target, e.Effect);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Watch(null);
                foreach (var t in Tabs) if (t.SearchCancel != null) t.SearchCancel.Cancel();
                if (sizeCancel != null) sizeCancel.Cancel();
            }
            base.Dispose(disposing);
        }
    }
}
