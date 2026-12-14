// Pannello dell'assistente: chat con richieste rapide, risposta con messaggio + piano/ricerca/selezione,
// e la rinomina in blocco chiesta all'IA (usata dalla finestra Rinomina più file).
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corbol;

namespace CorbolFile
{
    class AssistantPanel : UserControl
    {
        readonly RichTextBox chat = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.White, DetectUrls = false, Font = new Font("Segoe UI", 11f) };
        readonly TextBox input = new TextBox { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, Font = new Font("Segoe UI", 11.5f) };
        readonly Button btSend = new Button(), btStop = new Button(), btNew = new Button();
        readonly Label lbService = new Label { Dock = DockStyle.Top, Height = 28, AutoEllipsis = true, ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.Hand };
        readonly Label lbBusy = new Label { Dock = DockStyle.Bottom, Height = 0, ForeColor = Color.DimGray, Padding = new Padding(2, 2, 0, 0) };
        readonly FlowLayoutPanel chips = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 4, 0, 2), WrapContents = true };
        readonly System.Windows.Forms.Timer busyTimer = new System.Windows.Forms.Timer { Interval = 500 };
        readonly List<AiMessage> history = new List<AiMessage>();
        CancellationTokenSource cancel;
        DateTime started;
        string localStatus;
        readonly Func<FilePane> activePane, otherPane;

        public event Action SettingsRequested, FilesChanged;

        public AssistantPanel(Func<FilePane> active, Func<FilePane> other)
        {
            activePane = active;
            otherPane = other;
            BackColor = Color.White;
            Padding = new Padding(6);
            lbService.Click += delegate { if (SettingsRequested != null) SettingsRequested(); };

            Chip("🧹 " + L.T("Riordina", "Tidy up"), L.T("Riordina questa cartella: raggruppa i file in sottocartelle per tipo (immagini, documenti, archivi, installer…). Lascia stare le cartelle che ci sono già.",
                                                      "Tidy up this folder: group the files into subfolders by type (images, documents, archives, installers…). Leave the existing folders alone."));
            Chip("✏️ " + L.T("Rinomina", "Rename"), L.T("Dai nomi chiari e coerenti ai file selezionati (usa il contenuto se lo hai, altrimenti nome e data).",
                                                      "Give the selected files clear, consistent names (use their content if you have it, otherwise name and date)."));
            Chip("📄 " + L.T("Riassumi", "Summarise"), L.T("Riassumi il contenuto dei file selezionati.", "Summarise the content of the selected files."));
            Chip("📦 " + L.T("Più grandi", "Largest"), L.T("Quali sono i file più grandi qui? Selezionali e dimmi se qualcuno si può eliminare.", "Which are the largest files here? Select them and tell me if any can be deleted."));
            Chip("🗑 " + L.T("Pulizia", "Clean up"), L.T("Cosa potrei eliminare qui per liberare spazio (copie, installer vecchi, file temporanei)? Proponi con prudenza.",
                                                      "What could I delete here to free up space (copies, old installers, temporary files)? Be careful."));

            btSend.Text = L.T("Chiedi", "Ask");
            btStop.Text = L.T("Ferma", "Stop");
            btNew.Text = L.T("Nuova chat", "New chat");
            foreach (var b in new[] { btSend, btStop, btNew }) { b.AutoSize = true; b.MinimumSize = new Size(70, 28); }
            btStop.Enabled = false;
            btSend.Click += delegate { Send(); };
            btStop.Click += delegate { if (cancel != null) cancel.Cancel(); };
            btNew.Click += delegate { NewChat(); };
            input.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; Send(); }
            };
            var tips = new ToolTip();
            tips.SetToolTip(btSend, L.T("Invio per chiedere, Maiusc+Invio per andare a capo", "Enter to ask, Shift+Enter for a new line"));
            tips.SetToolTip(lbService, L.T("Clic per cambiare servizio", "Click to change service"));

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 4, 0, 0) };
            buttons.Controls.AddRange(new Control[] { btSend, btStop, btNew });
            var inputHost = new Panel { Dock = DockStyle.Bottom, Height = 80, Padding = new Padding(0, 4, 0, 0) };
            inputHost.Controls.Add(input);
            var chatHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(6), BackColor = Color.White };
            chatHost.Controls.Add(chat);

            Controls.Add(chatHost);
            Controls.Add(lbBusy);
            Controls.Add(chips);
            Controls.Add(inputHost);
            Controls.Add(buttons);
            Controls.Add(lbService);

            busyTimer.Tick += delegate { UpdateBusy(); };
            Action<string> onLocal = st => { try { BeginInvoke((Action)(() => { localStatus = st; UpdateBusy(); })); } catch { } };
            LocalAi.Instance.StatusChanged += onLocal;
            Disposed += delegate { LocalAi.Instance.StatusChanged -= onLocal; if (cancel != null) cancel.Cancel(); };
            UpdateService();
            Welcome();
        }

        void Chip(string text, string prompt)
        {
            var b = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = FilePane.AccentLight, Margin = new Padding(0, 0, 4, 4), Padding = new Padding(2, 0, 2, 0) };
            b.FlatAppearance.BorderColor = Color.FromArgb(240, 200, 140);
            b.Click += delegate { input.Text = prompt; Send(); };
            new ToolTip().SetToolTip(b, prompt);
            chips.Controls.Add(b);
        }

        public void FocusInput() { input.Focus(); }

        public void Ask(string text) { input.Text = text; Send(); }

        public void UpdateService() { lbService.Text = "🤖 " + AiSettings.Describe() + "  ⚙"; }

        void Welcome()
        {
            Say("CorbolFile", L.T("Chiedimi qualcosa sui file della cartella aperta, per esempio:\n" +
                "• «metti le foto in una cartella per anno»\n• «trova i PDF più grandi di 10 MB nei Documenti»\n" +
                "• «rinomina le scansioni selezionate con data e contenuto»\n• «cosa c'è in questo file?» (con il file selezionato)\n" +
                "Prima di toccare qualcosa ti mostro il piano: decidi tu cosa eseguire, e Ctrl+Z annulla.",
                "Ask me something about the files in the open folder, for example:\n" +
                "• \"put the photos in one folder per year\"\n• \"find PDFs larger than 10 MB in Documents\"\n" +
                "• \"rename the selected scans with date and content\"\n• \"what is in this file?\" (with the file selected)\n" +
                "Before touching anything I show you the plan: you decide what to run, and Ctrl+Z undoes it."), Color.DimGray);
            if (AiSettings.WebActive) Say("CorbolFile", AiWeb.Welcome, Color.DimGray);
        }

        void NewChat()
        {
            if (cancel != null) cancel.Cancel();
            history.Clear();
            chat.Clear();
            Welcome();
            input.Focus();
        }

        void Say(string who, string text, Color color)
        {
            chat.SelectionStart = chat.TextLength;
            chat.SelectionFont = new Font(chat.Font, FontStyle.Bold);
            chat.SelectionColor = color == Color.DimGray ? Color.FromArgb(90, 90, 90) : color;
            chat.AppendText(who + "\n");
            chat.SelectionFont = chat.Font;
            chat.SelectionColor = color == Color.DimGray ? Color.DimGray : Color.FromArgb(30, 30, 30);
            chat.AppendText(text.Trim() + "\n\n");
            chat.SelectionStart = chat.TextLength;
            chat.ScrollToCaret();
        }

        void UpdateBusy()
        {
            if (cancel == null) { lbBusy.Height = 0; busyTimer.Stop(); return; }
            lbBusy.Height = 26;
            lbBusy.Text = "⏳ " + (localStatus ?? L.T("L'assistente sta pensando…", "The assistant is thinking…")) + "  " + (int)(DateTime.Now - started).TotalSeconds + " s";
        }

        void Send()
        {
            string text = input.Text.Trim();
            if (text.Length == 0 || cancel != null) return;
            string missing;
            var provider = AiSettings.Create(out missing);
            if (provider == null)
            {
                Say("CorbolFile", missing + "\n" + L.T("Scegli il servizio dal menu ⋯ → Assistente IA.", "Choose the service in the ⋯ menu → AI assistant."), Color.Firebrick);
                return;
            }
            var pane = activePane();
            string baseDir = pane.IsComputer ? null : pane.Path;
            string context = FilePrompt.Context(pane, otherPane(), AiSettings.SendImage);
            input.Clear();
            Say(L.T("Tu", "You"), text, Color.FromArgb(30, 64, 175));

            var req = new AiRequest { System = FilePrompt.System() + Corbol.Link.AiPrompt() +
                "In CorbolFile the reply is JSON: put any <corbol> tag inside the \"say\" text (with its quotes escaped as JSON requires)." };
            req.Messages.AddRange(history);
            req.Messages.Add(new AiMessage("user", context + "\nRequest: " + text));
            cancel = new CancellationTokenSource();
            var cts = cancel;
            started = DateTime.Now;
            localStatus = null;
            var cc = AiCore.Unwrap(provider) as ClaudeCodeEngine;   // il motore vero, dentro l'anonimizzazione
            if (cc != null && cc.Web)   // ricerche su internet: si vedono nella riga di attesa
                cc.ToolUse = use => { try { BeginInvoke((Action)(() => { if (cancel == cts) { localStatus = AiWeb.Note(use).Trim('(', ')'); UpdateBusy(); } })); } catch { } };
            btSend.Enabled = false; btStop.Enabled = true;
            busyTimer.Start();
            UpdateBusy();
            Task.Factory.StartNew(() => provider.Run(req, null, cts.Token), TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                cancel = null;
                btSend.Enabled = true; btStop.Enabled = false;
                UpdateBusy();
                if (IsDisposed) return;
                var res = t.IsFaulted ? new AiResult { Error = t.Exception.GetBaseException().Message } : t.Result;
                if (res.Cancelled) { Say("CorbolFile", L.T("Richiesta interrotta.", "Request stopped."), Color.DimGray); return; }
                if (!res.Ok) { Say("CorbolFile", res.Error, Color.Firebrick); return; }
                HandleReply(text, res.Text, pane, baseDir);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void HandleReply(string request, string raw, FilePane pane, string baseDir)
        {
            var r = ReplyParser.Parse(raw, baseDir);
            string cleanSay;
            var links = Corbol.Link.TakeActions(r.Say, out cleanSay);
            r.Say = cleanSay ?? "";
            string who = L.T("Assistente", "Assistant");
            Say(who, r.Say.Length > 0 ? r.Say : L.T("(nessun messaggio)", "(no message)"), Color.FromArgb(180, 83, 9));
            Corbol.Link.RunActions(this, links, (a, txt, ok) => Say("CorbolFile", Corbol.Link.Note(a, txt, ok), ok ? Color.DimGray : Color.Firebrick),
                sum =>
                {
                    if (sum == null) return;
                    history.Add(new AiMessage("user", "(Results of the commands for the other Corbol apps:)\n" + sum));
                    history.Add(new AiMessage("assistant", "{\"say\": \"OK.\"}"));
                });

            // in memoria la richiesta senza il contesto (che cambia ogni volta) e un riassunto della risposta
            history.Add(new AiMessage("user", "Request (folder " + (baseDir ?? "This PC") + "): " + request));
            var summary = new StringBuilder();
            summary.Append("{\"say\": ").Append(AiJson.Json.Serialize(r.Say));
            if (r.Actions.Count > 0) summary.Append(", \"actions\": \"(").Append(r.Actions.Count).Append(" actions proposed: ")
                .Append(string.Join("; ", r.Actions.Take(6).Select(a => a.Op + " " + Path.GetFileName(a.From ?? a.To ?? "")))).Append(r.Actions.Count > 6 ? "; ..." : "").Append(")\"");
            if (r.Search != null) summary.Append(", \"search\": ").Append(AiJson.Json.Serialize(r.Search.Describe()));
            summary.Append('}');
            history.Add(new AiMessage("assistant", summary.ToString()));
            while (history.Count > 16) history.RemoveAt(0);

            if (r.Navigate != null) pane.Navigate(r.Navigate);
            if (r.Search != null) pane.StartSearch(r.Search);
            if (r.Select.Count > 0 && r.Search == null && r.Navigate == null) pane.SelectNames(r.Select);
            if (r.Actions.Count > 0)
            {
                Plan.Check(r.Actions);
                using (var f = new PlanForm(r.Say, r.Actions, baseDir))
                {
                    if (f.ShowDialog(FindForm()) != DialogResult.OK || !r.Actions.Any(a => a.Checked))
                    {
                        Say("CorbolFile", L.T("Piano non eseguito: nessun file è stato toccato.", "Plan not run: no file was touched."), Color.DimGray);
                        history.Add(new AiMessage("user", "(I did not run that plan.)"));
                        history.Add(new AiMessage("assistant", "{\"say\": \"OK.\"}"));
                        return;
                    }
                }
                var touched = new List<string>();
                string msg = Plan.Run(FindForm(), r.Actions, L.F("piano dell'assistente ({0} operazioni)", "assistant's plan ({0} operations)", r.Actions.Count(a => a.Checked)), touched);
                Say("CorbolFile", msg, Color.FromArgb(21, 128, 61));
                if (FilesChanged != null) FilesChanged();
                if (baseDir != null && !pane.IsSearch)
                {
                    // si selezionano i risultati che stanno nella cartella aperta
                    var here = touched.Where(p => Files.Same(Path.GetDirectoryName(p), pane.Path)).ToList();
                    if (here.Count > 0)
                    {
                        var tm = new System.Windows.Forms.Timer { Interval = 500 };
                        tm.Tick += delegate { tm.Stop(); tm.Dispose(); pane.SelectNames(here); };
                        tm.Start();
                    }
                }
            }
        }
    }

    // Rinomina in blocco con l'IA: nuovi nomi per una lista di file, nello stesso ordine
    static class AiRename
    {
        public static List<string> Run(IList<Entry> files, string instruction, bool sendContent, CancellationToken cancel, out string say, out string error)
        {
            say = null; error = null;
            string missing;
            var provider = AiSettings.Create(out missing);
            if (provider == null) { error = missing; return null; }
            var cc = AiCore.Unwrap(provider) as ClaudeCodeEngine;   // il motore vero, dentro l'anonimizzazione
            if (cc != null) cc.Web = false;   // per rinominare non serve internet
            var sb = new StringBuilder();
            sb.Append("Instruction: ").Append(instruction).Append("\nToday: ").Append(DateTime.Now.ToString("yyyy-MM-dd")).Append("\nFiles:\n");
            for (int i = 0; i < files.Count; i++)
            {
                var e = files[i];
                sb.Append(i + 1).Append(". ").Append(e.Name).Append(" | ").Append(e.IsDir ? "folder" : Shell.Size(e.Size)).Append(" | ").Append(e.Modified.ToString("yyyy-MM-dd HH:mm")).Append('\n');
            }
            if (sendContent)
                for (int i = 0, n = 0; i < files.Count && n < 10; i++)
                {
                    var e = files[i];
                    if (e.IsDir || e.Size > 50L * 1024 * 1024 || !Shell.IsTextFile(e.Path)) continue;
                    try { sb.Append("<file n=\"").Append(i + 1).Append("\">\n").Append(Shell.ReadTextStart(e.Path, 4096)).Append("\n</file>\n"); n++; } catch { }
                }
            var req = new AiRequest { System = FilePrompt.RenameSystem() };
            req.Messages.Add(new AiMessage("user", sb.ToString()));
            var res = provider.Run(req, null, cancel);
            if (res.Cancelled) { error = L.T("Interrotto.", "Stopped."); return null; }
            if (!res.Ok) { error = res.Error; return null; }
            var o = AiJson.ExtractObject(ReplyParser.StripFences(res.Text));
            var names = AiJson.Get(o, "names") as IList;
            say = AiJson.Str(o, "say");
            if (names == null || names.Count != files.Count)
            {
                error = L.T("L'assistente non ha restituito un nome per ogni file. Riprova.", "The assistant did not return one name per file. Try again.");
                return null;
            }
            return names.Cast<object>().Select(x => Convert.ToString(x) ?? "").ToList();
        }
    }
}
