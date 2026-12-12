// Finestre dell'invio diretto tra due CorbolFile: "Ricevi file da un PC" e "Invia a un PC" (il protocollo è in Transfer.cs).
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CorbolFile
{
    static class XferAdmin
    {
        // Rete e regola del firewall per chi riceve (senza permessi da amministratore)
        const string StatusScript = @"
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$ErrorActionPreference = 'SilentlyContinue'
Get-NetConnectionProfile | ForEach-Object { 'NET|' + $_.InterfaceIndex + '|' + $_.NetworkCategory + '|' + $_.IPv4Connectivity + '|' + $_.Name + '|' + $_.InterfaceAlias }
Get-NetFirewallRule -DisplayName 'CorbolFile - ricevi file' | ForEach-Object { 'RULE|' + $_.Enabled + '|' + $_.Profile + '|' + ($_ | Get-NetFirewallApplicationFilter).Program }
'END'
";

        public static ShareStatus Status(out bool ruleOk)
        {
            ruleOk = false;
            string text;
            try { text = ShareAdmin.RunPs(StatusScript, 30000); }
            catch (Exception ex) { return new ShareStatus { Error = ex.Message }; }
            ruleOk = RuleOk(text, Application.ExecutablePath);
            return ShareAdmin.ParseStatus(text);
        }

        // C'è una regola attiva per le reti private che lascia entrare proprio questo programma?
        public static bool RuleOk(string text, string exe)
        {
            foreach (var ln in (text ?? "").Replace("\r", "").Split('\n'))
            {
                var c = ln.Split('|');
                if (c.Length < 4 || c[0] != "RULE") continue;
                if (c[1] == "True" && (c[2].Contains("Private") || c[2] == "Any") && string.Equals(c[3].Trim(), exe, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // La rete va bene per ricevere: tutte le reti che contano sono private
        public static bool PrivateOk(ShareStatus st) { var m = st.Main; return m.Count > 0 && m.All(n => n.Category == "Private"); }

        public static string FirewallScript(string exe, string resultFile)
        {
            return "$ErrorActionPreference = 'Stop'\r\n$out = " + ShareAdmin.Ps(resultFile) + "\r\n" +
                   "try {\r\n" +
                   "  Get-NetFirewallRule -DisplayName " + ShareAdmin.Ps(Xfer.FirewallRule) + " -ErrorAction SilentlyContinue | Remove-NetFirewallRule\r\n" +
                   "  New-NetFirewallRule -DisplayName " + ShareAdmin.Ps(Xfer.FirewallRule) + " -Direction Inbound -Action Allow -Program " + ShareAdmin.Ps(exe) + " -Profile Private | Out-Null\r\n" +
                   "  Set-Content -LiteralPath $out -Value 'ok' -Encoding UTF8\r\n" +
                   "} catch { Set-Content -LiteralPath $out -Value ('error|' + $_.Exception.Message) -Encoding UTF8 }\r\n";
        }

        public static string PrivateScript(IEnumerable<string> indexes, string resultFile)
        {
            return "$ErrorActionPreference = 'Stop'\r\n$out = " + ShareAdmin.Ps(resultFile) + "\r\n" +
                   "try {\r\n" +
                   string.Concat(indexes.Select(i => "  Set-NetConnectionProfile -InterfaceIndex " + int.Parse(i) + " -NetworkCategory Private\r\n")) +
                   "  Set-Content -LiteralPath $out -Value 'ok' -Encoding UTF8\r\n" +
                   "} catch { Set-Content -LiteralPath $out -Value ('error|' + $_.Exception.Message) -Encoding UTF8 }\r\n";
        }
    }

    // ---------- Ricevi file da un PC ----------

    class ReceiveForm : Form
    {
        static ReceiveForm open;

        // Una sola finestra per volta: se c'è già si porta davanti
        public static void ShowOne(Form owner, Action<string> openFolder)
        {
            if (open != null && !open.IsDisposed) { open.WindowState = FormWindowState.Normal; open.Activate(); return; }
            open = new ReceiveForm(null) { Owner = owner };
            open.OpenFolder = openFolder;
            open.Show();
        }

        public Action<string> OpenFolder;
        XferReceiver rx;
        DateTime until;
        bool busy;
        ManualResetEvent pending;
        readonly bool demo;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        readonly Label lblHead = new Label(), lblState = new Label(), lblFw = new Label(), lblDest = new Label { AutoEllipsis = true, ForeColor = Color.DimGray };
        readonly Button btnFw = new Button(), btnPrivate = new Button(), btnDest = new Button(), btnMore = new Button(), btnClose = new Button();
        readonly Panel offer = new Panel { Visible = false, BackColor = Color.FromArgb(255, 248, 225) };
        readonly Label lblOffer = new Label(), lblNames = new Label { ForeColor = Color.DimGray }, lblCode = new Label(), lblCodeHint = new Label();
        readonly Button btnAccept = new Button(), btnRefuse = new Button();
        readonly ProgressBar bar = new ProgressBar { Visible = false, Maximum = 1000 };
        readonly Label lblProg = new Label { AutoEllipsis = true };
        readonly Button btnOpen = new Button { Visible = false };
        string lastFolder;
        List<NetProfile> publicNets = new List<NetProfile>();

        internal ReceiveForm(ShareStatus given)
        {
            demo = given != null;
            Text = L.T("Ricevi file da un PC", "Receive files from a PC");
            Font = new Font("Segoe UI", 10.5f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;
            ShowIcon = false;
            int x = 14, w = 572, y = 14;

            lblHead.Text = L.F("Finché questa finestra è aperta, gli altri PC con CorbolFile ti vedono come {0} e possono inviarti file. Ogni invio lo accetti tu.",
                               "While this window is open, the other PCs with CorbolFile see you as {0} and can send you files. You accept each transfer.", Environment.MachineName);
            lblHead.SetBounds(x, y, w, 44); y += 50;
            lblState.SetBounds(x, y, w, 22); lblState.Font = new Font("Segoe UI Semibold", 10.5f); y += 26;
            lblFw.SetBounds(x, y, w - 200, 40); lblFw.ForeColor = Color.FromArgb(180, 90, 0);
            btnFw.Text = L.T("Consenti nel firewall", "Allow in the firewall"); btnFw.SetBounds(x + w - 190, y, 190, 32); btnFw.Visible = false;
            btnPrivate.Text = L.T("Rendi privata la rete", "Make the network private"); btnPrivate.SetBounds(x + w - 190, y, 190, 32); btnPrivate.Visible = false;
            y += 46;
            var lblIn = new Label { Text = L.T("I file arrivano in:", "Files arrive in:"), Bounds = new Rectangle(x, y + 4, 130, 22) };
            lblDest.SetBounds(x + 132, y + 4, w - 132 - 110, 22);
            btnDest.Text = L.T("Cambia…", "Change…"); btnDest.SetBounds(x + w - 100, y, 100, 30);
            y += 40;

            offer.SetBounds(x, y, w, 196);
            lblOffer.SetBounds(12, 10, w - 24, 44); lblOffer.Font = new Font("Segoe UI Semibold", 10.5f);
            lblNames.SetBounds(12, 54, w - 24, 22); lblNames.AutoEllipsis = true;
            lblCode.SetBounds(12, 80, 200, 44); lblCode.Font = new Font("Segoe UI", 24f, FontStyle.Bold); lblCode.ForeColor = Color.FromArgb(0, 70, 140);
            lblCodeHint.SetBounds(220, 82, w - 232, 44); lblCodeHint.ForeColor = Color.DimGray;
            lblCodeHint.Text = L.T("Accetta solo se sull'altro PC compare lo stesso codice.", "Accept only if the same code shows up on the other PC.");
            btnAccept.Text = L.T("Accetta", "Accept"); btnAccept.SetBounds(w - 12 - 120 - 8 - 120, 146, 120, 36);
            btnRefuse.Text = L.T("Rifiuta", "Refuse"); btnRefuse.SetBounds(w - 12 - 120, 146, 120, 36);
            offer.Controls.AddRange(new Control[] { lblOffer, lblNames, lblCode, lblCodeHint, btnAccept, btnRefuse });

            bar.SetBounds(x, y + 206, w, 22);
            lblProg.SetBounds(x, y + 232, w - 190, 44);
            btnOpen.Text = L.T("Apri la cartella", "Open the folder"); btnOpen.SetBounds(x + w - 180, y + 234, 180, 32);
            y += 284;

            btnMore.Text = L.F("Altri {0} minuti", "{0} more minutes", Xfer.ListenMinutes); btnMore.SetBounds(x, y, 160, 34);
            btnClose.Text = L.T("Chiudi", "Close"); btnClose.SetBounds(x + w - 110, y, 110, 34);
            ClientSize = new Size(600, y + 48);
            Controls.AddRange(new Control[] { lblHead, lblState, lblFw, btnFw, btnPrivate, lblIn, lblDest, btnDest, offer, bar, lblProg, btnOpen, btnMore, btnClose });
            CancelButton = btnClose;
            ShareAdmin.Shield(btnFw);
            ShareAdmin.Shield(btnPrivate);
            ShowDest();

            btnClose.Click += delegate { Close(); };
            btnMore.Click += delegate { if (rx == null) StartListening(); else until = DateTime.Now.AddMinutes(Xfer.ListenMinutes); Tick(); };
            btnDest.Click += delegate { ChooseDest(); };
            btnOpen.Click += delegate { if (lastFolder != null && OpenFolder != null) OpenFolder(lastFolder); };
            btnFw.Click += delegate { Admin(res => XferAdmin.FirewallScript(Application.ExecutablePath, res), () => { btnFw.Visible = false; lblFw.Text = ""; }); };
            btnPrivate.Click += delegate { Admin(res => XferAdmin.PrivateScript(publicNets.Select(n => n.Index), res), () => { btnPrivate.Visible = false; lblFw.Text = ""; CheckNetwork(); }); };
            timer.Tick += delegate { Tick(); };
            FormClosed += delegate
            {
                timer.Stop();
                if (pending != null) pending.Set();
                if (rx != null) rx.Dispose();
                if (open == this) open = null;
            };

            if (demo) { ApplyStatus(given, false); return; }
            lblState.Text = L.T("Controllo la rete…", "Checking the network…");
            lblState.ForeColor = Color.DimGray;
            Shown += delegate { CheckNetwork(); };
        }

        void ShowDest() { lblDest.Text = Xfer.Inbox; }

        void ChooseDest()
        {
            using (var d = new FolderBrowserDialog { Description = L.T("Dove mettere i file ricevuti", "Where to put the received files"), SelectedPath = Directory.Exists(Xfer.Inbox) ? Xfer.Inbox : Shell.Downloads })
                if (d.ShowDialog(this) == DialogResult.OK) { Xfer.Inbox = d.SelectedPath; ShowDest(); if (rx != null) rx.Dest = d.SelectedPath; }
        }

        void CheckNetwork()
        {
            Task.Factory.StartNew(() => { bool ok; var st = XferAdmin.Status(out ok); return Tuple.Create(st, ok); }).ContinueWith(t =>
            {
                if (IsDisposed) return;
                ApplyStatus(t.Result.Item1, t.Result.Item2);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // Rete privata: si ascolta. Pubblica o aziendale: no, con il motivo
        void ApplyStatus(ShareStatus st, bool ruleOk)
        {
            publicNets = st.PublicNets;
            if (st.Error.Length > 0) { SetState(st.Error, false); return; }
            if (!XferAdmin.PrivateOk(st))
            {
                string names = string.Join(", ", st.Main.Select(n => n.Name.Length > 0 ? n.Name : n.Alias));
                if (st.Main.Count == 0) SetState(L.T("Questo PC non è collegato a nessuna rete.", "This PC is not connected to any network."), false);
                else if (st.Domain) SetState(L.T("Rete aziendale: qui non si ricevono file da CorbolFile.", "Corporate network: files from CorbolFile are not received here."), false);
                else
                {
                    SetState(L.F("Rete «{0}» pubblica: non ascolto.", "Network \"{0}\" is public: not listening.", names), false);
                    lblFw.Text = L.T("Si ricevono file solo su una rete privata. Rendila privata solo se è la rete di casa o dell'ufficio.",
                                     "Files are received only on a private network. Make it private only if it is your home or office network.");
                    btnPrivate.Visible = true;
                }
                btnMore.Enabled = false;
                return;
            }
            btnMore.Enabled = true;
            if (!ruleOk && !demo)
            {
                lblFw.Text = L.T("Il firewall di Windows potrebbe bloccare gli invii: consenti CorbolFile sulle reti private.",
                                 "The Windows firewall may block transfers: allow CorbolFile on private networks.");
                btnFw.Visible = true;
            }
            if (demo) { until = DateTime.Now.AddMinutes(Xfer.ListenMinutes); Tick(); return; }
            StartListening();
        }

        void SetState(string text, bool ok)
        {
            lblState.Text = text;
            lblState.ForeColor = ok ? Color.FromArgb(30, 120, 50) : Color.FromArgb(180, 90, 0);
        }

        void StartListening()
        {
            try
            {
                rx = new XferReceiver { Dest = Xfer.Inbox };
                rx.Ask = AskUser;
                rx.Started = o => BeginInvoke((Action)(() => { busy = true; bar.Visible = true; bar.Value = 0; btnOpen.Visible = false; lblProg.Text = L.F("Ricevo da {0}…", "Receiving from {0}…", o.From); }));
                rx.Progress = p => BeginInvoke((Action)(() => ShowProgress(p)));
                rx.Finished = r => BeginInvoke((Action)(() => Finished(r)));
                rx.Start(Xfer.TcpPort, Xfer.UdpPort);
            }
            catch (Exception ex) { rx = null; SetState(ex.Message, false); return; }
            until = DateTime.Now.AddMinutes(Xfer.ListenMinutes);
            timer.Start();
            Tick();
        }

        void Tick()
        {
            if (rx == null && !demo) return;
            var left = until - DateTime.Now;
            if (left.TotalSeconds <= 0 && !busy)
            {
                timer.Stop();
                if (rx != null) { rx.Dispose(); rx = null; }
                SetState(L.T("Non sono più in ascolto.", "No longer listening."), false);
                btnMore.Text = L.T("Ascolta di nuovo", "Listen again");
                return;
            }
            if (left.TotalSeconds < 0) left = TimeSpan.Zero;
            btnMore.Text = L.F("Altri {0} minuti", "{0} more minutes", Xfer.ListenMinutes);
            string port = rx != null && rx.Port != Xfer.TcpPort ? " · " + L.F("porta {0}", "port {0}", rx.Port) : "";
            string disc = rx != null && !rx.Discoverable ? " · " + L.T("da cercare per indirizzo", "to be found by address") : "";
            SetState(L.F("In ascolto ancora {0}:{1:00}", "Listening for {0}:{1:00} more", (int)left.TotalMinutes, left.Seconds) + port + disc, true);
        }

        // Dal thread del collegamento: mostra la richiesta e aspetta la risposta (al massimo 2 minuti)
        bool AskUser(XferOffer o)
        {
            var ev = pending = new ManualResetEvent(false);
            bool ok = false;
            BeginInvoke((Action)(() => ShowOffer(o, a => { ok = a; ev.Set(); })));
            bool answered = ev.WaitOne(TimeSpan.FromMinutes(2));
            pending = null;
            try { BeginInvoke((Action)(() => { offer.Visible = false; if (!answered) lblProg.Text = L.T("Nessuna risposta in tempo: invio rifiutato.", "No answer in time: transfer refused."); })); } catch { }
            return answered && ok && !IsDisposed;
        }

        internal void ShowOffer(XferOffer o, Action<bool> answer)
        {
            lblOffer.Text = L.F("{0} ({1}) vuole inviarti {2} ({3}).", "{0} ({1}) wants to send you {2} ({3}).", o.From, o.Ip,
                                o.Files == 1 ? L.T("1 file", "1 file") : L.F("{0} file", "{0} files", o.Files), Shell.Size(o.Total));
            var names = o.TopNames;
            lblNames.Text = string.Join(", ", names.Take(6)) + (names.Count > 6 ? L.F(" e altri {0}", " and {0} more", names.Count - 6) : "");
            lblCode.Text = Xfer.FormatCode(o.Code);
            EventHandler acc = null, refuse = null;
            acc = delegate { btnAccept.Click -= acc; btnRefuse.Click -= refuse; offer.Visible = false; answer(true); };
            refuse = delegate { btnAccept.Click -= acc; btnRefuse.Click -= refuse; offer.Visible = false; lblProg.Text = L.T("Invio rifiutato.", "Transfer refused."); answer(false); };
            btnAccept.Click += acc;
            btnRefuse.Click += refuse;
            offer.Visible = true;
            btnRefuse.Focus();   // Invio per sbaglio non accetta
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            try { SystemSounds.Asterisk.Play(); } catch { }
        }

        void ShowProgress(XferProgress p)
        {
            bar.Visible = true;
            bar.Value = p.Total > 0 ? (int)Math.Min(1000, p.Done * 1000 / p.Total) : 1000;
            lblProg.Text = Shell.Size(p.Done) + " / " + Shell.Size(p.Total) + " · " + p.Current;
        }

        internal void Finished(XferResult r)
        {
            busy = false;
            bar.Visible = r.Ok;
            if (r.Ok)
            {
                bar.Value = bar.Maximum;
                lastFolder = r.TopPaths.Count == 1 && Directory.Exists(r.TopPaths[0]) ? r.TopPaths[0] : rx != null ? rx.Dest : Xfer.Inbox;
                lblProg.Text = L.F("Ricevuti da {0}: {1} ({2}).", "Received from {0}: {1} ({2}).", r.From,
                                   r.Files == 1 ? L.T("1 file", "1 file") : L.F("{0} file", "{0} files", r.Files), Shell.Size(r.Bytes));
                btnOpen.Visible = true;
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
            else if (!r.Refused) lblProg.Text = L.F("Ricezione da {0} interrotta: {1}", "Receiving from {0} stopped: {1}", r.From, r.Error);
            Tick();
        }

        void Admin(Func<string, string> script, Action ok)
        {
            UseWaitCursor = true;
            Task.Factory.StartNew(() => ShareAdmin.RunAdmin(script)).ContinueWith(t =>
            {
                if (IsDisposed) return;
                UseWaitCursor = false;
                string r = t.Exception != null ? t.Exception.InnerException.Message : t.Result;
                if (r == null) ok();
                else if (r.Length > 0) MessageBox.Show(this, r, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    // ---------- Invia a un PC ----------

    class SendForm : Form
    {
        readonly List<string> paths;
        List<XferItem> items;
        XferSender sender;
        bool sending;
        readonly bool demo;
        readonly Label lblWhat = new Label { AutoEllipsis = true }, lblHint = new Label { ForeColor = Color.DimGray };
        readonly ListView list = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false };
        readonly Button btnSearch = new Button(), btnSend = new Button(), btnClose = new Button();
        readonly TextBox txtAddr = new TextBox();
        readonly Panel codePanel = new Panel { Visible = false, BackColor = Color.FromArgb(232, 240, 250) };
        readonly Label lblCode = new Label(), lblCodeHint = new Label();
        readonly ProgressBar bar = new ProgressBar { Visible = false, Maximum = 1000 };
        readonly Label lblProg = new Label { AutoEllipsis = true };

        public SendForm(IEnumerable<string> paths) : this(paths, null) { }

        internal SendForm(IEnumerable<string> paths, List<XferPeer> demoPeers)
        {
            this.paths = paths.ToList();
            demo = demoPeers != null;
            Text = L.T("Invia a un PC", "Send to a PC");
            Font = new Font("Segoe UI", 10.5f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;
            ShowIcon = false;
            int x = 14, w = 572, y = 14;

            lblWhat.SetBounds(x, y, w, 22); lblWhat.Font = new Font("Segoe UI Semibold", 10.5f); y += 30;
            var lblList = new Label { Text = L.T("PC con CorbolFile pronti a ricevere:", "PCs with CorbolFile ready to receive:"), Bounds = new Rectangle(x, y + 6, w - 150, 22) };
            btnSearch.Text = L.T("Cerca di nuovo", "Search again"); btnSearch.SetBounds(x + w - 140, y, 140, 30); y += 36;
            list.SetBounds(x, y, w, 140);
            list.Columns.Add(L.T("PC", "PC"), 230); list.Columns.Add(L.T("Utente", "User"), 150); list.Columns.Add(L.T("Indirizzo", "Address"), 170);
            y += 146;
            lblHint.Text = L.T("Non c'è? Sull'altro PC apri CorbolFile e scegli «Ricevi file da un PC…» (sezione Rete a sinistra).",
                               "Not there? On the other PC open CorbolFile and choose \"Receive files from a PC…\" (Network section on the left).");
            lblHint.SetBounds(x, y, w, 40); y += 44;
            var lblAddr = new Label { Text = L.T("Oppure scrivi l'indirizzo:", "Or type the address:"), Bounds = new Rectangle(x, y + 3, 190, 22) };
            txtAddr.SetBounds(x + 195, y, 220, 26); y += 40;

            codePanel.SetBounds(x, y, w, 76);
            lblCode.SetBounds(12, 12, 200, 50); lblCode.Font = new Font("Segoe UI", 24f, FontStyle.Bold); lblCode.ForeColor = Color.FromArgb(0, 70, 140);
            lblCodeHint.SetBounds(220, 12, w - 232, 56); lblCodeHint.ForeColor = Color.DimGray;
            codePanel.Controls.AddRange(new Control[] { lblCode, lblCodeHint });
            y += 84;
            bar.SetBounds(x, y, w, 22); y += 26;
            lblProg.SetBounds(x, y, w, 44); y += 50;

            btnSend.Text = L.T("Invia", "Send"); btnSend.SetBounds(x + w - 110 - 8 - 130, y, 130, 34);
            btnClose.Text = L.T("Chiudi", "Close"); btnClose.SetBounds(x + w - 110, y, 110, 34);
            ClientSize = new Size(600, y + 48);
            Controls.AddRange(new Control[] { lblWhat, lblList, btnSearch, list, lblHint, lblAddr, txtAddr, codePanel, bar, lblProg, btnSend, btnClose });
            AcceptButton = btnSend;

            btnSearch.Click += delegate { Search(); };
            btnSend.Click += delegate { Start(); };
            btnClose.Click += delegate { if (sending) { sender.Stop(); } else Close(); };
            list.SelectedIndexChanged += delegate { if (list.SelectedItems.Count > 0) txtAddr.Text = ""; UpdateButtons(); };
            list.DoubleClick += delegate { Start(); };
            txtAddr.TextChanged += delegate { if (txtAddr.Text.Length > 0) foreach (ListViewItem it in list.SelectedItems) it.Selected = false; UpdateButtons(); };
            FormClosing += (s, e) =>
            {
                if (sending && MessageBox.Show(this, L.T("Interrompere l'invio?", "Stop the transfer?"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) e.Cancel = true;
                else if (sending) sender.Stop();
            };

            if (demo) { items = new List<XferItem>(); ShowWhat(3, 12, 356L * 1024 * 1024); Fill(demoPeers); return; }
            lblWhat.Text = L.T("Preparo l'elenco…", "Preparing the list…");
            Shown += delegate
            {
                Task.Factory.StartNew(() => Xfer.BuildList(this.paths)).ContinueWith(t =>
                {
                    if (IsDisposed) return;
                    if (t.Exception != null) { lblWhat.Text = t.Exception.InnerException.Message; return; }
                    items = t.Result;
                    ShowWhat(this.paths.Count, items.Count(i => !i.Dir), items.Where(i => !i.Dir).Sum(i => i.Size));
                    UpdateButtons();
                }, TaskScheduler.FromCurrentSynchronizationContext());
                Search();
            };
            UpdateButtons();
        }

        void ShowWhat(int sel, int files, long bytes)
        {
            lblWhat.Text = L.F("Da inviare: {0} · {1} · {2}", "To send: {0} · {1} · {2}",
                               sel == 1 ? Path.GetFileName(paths.Count > 0 ? paths[0].TrimEnd('\\') : "") : L.F("{0} elementi", "{0} items", sel),
                               files == 1 ? L.T("1 file", "1 file") : L.F("{0} file", "{0} files", files), Shell.Size(bytes));
        }

        void Search()
        {
            btnSearch.Enabled = false;
            list.Items.Clear();
            lblProg.Text = L.T("Cerco i PC…", "Looking for PCs…");
            Task.Factory.StartNew(() => Xfer.Discover(Xfer.UdpPort, 1500, Xfer.Broadcasts())).ContinueWith(t =>
            {
                if (IsDisposed) return;
                btnSearch.Enabled = true;
                lblProg.Text = "";
                Fill(t.Exception != null ? new List<XferPeer>() : t.Result.Where(p => !string.Equals(p.Name, Environment.MachineName, StringComparison.OrdinalIgnoreCase)).ToList());
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Fill(List<XferPeer> peers)
        {
            list.Items.Clear();
            foreach (var p in peers) list.Items.Add(new ListViewItem(new[] { p.Name, p.User, p.Ip + (p.Port != Xfer.TcpPort ? ":" + p.Port : "") }) { Tag = p });
            if (list.Items.Count == 1) list.Items[0].Selected = true;
            if (list.Items.Count == 0) lblProg.Text = L.T("Nessun PC trovato.", "No PC found.");
            UpdateButtons();
        }

        void UpdateButtons()
        {
            string h; int p;
            btnSend.Enabled = !sending && items != null && (items.Count > 0 || demo) && (list.SelectedItems.Count > 0 || Xfer.ParseTarget(txtAddr.Text, out h, out p));
            list.Enabled = txtAddr.Enabled = btnSearch.Enabled = !sending;
        }

        void Start()
        {
            if (!btnSend.Enabled) return;
            string host; int port;
            var peer = list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as XferPeer : null;
            if (peer != null) { host = peer.Ip; port = peer.Port; }
            else if (!Xfer.ParseTarget(txtAddr.Text, out host, out port)) return;
            if (demo) { ShowCode("482913", peer != null ? peer.Name : host); return; }
            sending = true;
            sender = new XferSender();
            UpdateButtons();
            btnClose.Text = L.T("Annulla", "Cancel");
            lblProg.Text = L.F("Mi collego a {0}…", "Connecting to {0}…", host);
            var snd = sender;
            Task.Factory.StartNew(() => snd.Send(host, port, items,
                (code, name) => BeginInvoke((Action)(() => ShowCode(code, name))),
                p => BeginInvoke((Action)(() => ShowProgress(p))))).ContinueWith(t =>
            {
                if (IsDisposed) return;
                sending = false;
                btnClose.Text = L.T("Chiudi", "Close");
                codePanel.Visible = false;
                if (t.Exception == null)
                {
                    var r = t.Result;
                    bar.Value = bar.Maximum;
                    lblProg.Text = L.F("Inviati a {0}: {1} ({2}).", "Sent to {0}: {1} ({2}).", r.From,
                                       r.Files == 1 ? L.T("1 file", "1 file") : L.F("{0} file", "{0} files", r.Files), Shell.Size(r.Bytes));
                    try { SystemSounds.Asterisk.Play(); } catch { }
                }
                else
                {
                    var ex = t.Exception.InnerException;
                    bar.Visible = false;
                    lblProg.Text = ex is XferRefused ? ex.Message
                                 : snd.Cancelled ? L.T("Invio annullato.", "Transfer cancelled.")
                                 : L.F("Invio non riuscito: {0}", "Transfer failed: {0}", ex.Message);
                }
                UpdateButtons();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        internal void ShowCode(string code, string name)
        {
            lblCode.Text = Xfer.FormatCode(code);
            lblCodeHint.Text = L.F("Su {0} deve comparire lo stesso codice: lì si accetta l'invio. Se il codice è diverso, annulla.",
                                   "The same code must show up on {0}: the transfer is accepted there. If the code is different, cancel.", name);
            codePanel.Visible = true;
            lblProg.Text = L.F("Aspetto che {0} accetti…", "Waiting for {0} to accept…", name);
        }

        void ShowProgress(XferProgress p)
        {
            codePanel.Visible = false;
            bar.Visible = true;
            bar.Value = p.Total > 0 ? (int)Math.Min(1000, p.Done * 1000 / p.Total) : 1000;
            lblProg.Text = Shell.Size(p.Done) + " / " + Shell.Size(p.Total) + " · " + p.Current;
        }
    }
}
