// Assistente di CorbolFile: un modello linguistico che aiuta a gestire i file.
// L'utente scrive cosa vuole ("metti le foto del 2024 in una cartella"), il modello risponde con un JSON
// con un messaggio e un piano di operazioni (crea cartella, sposta, rinomina...) che l'utente controlla e conferma.
//   - Claude Code: il programma installato sul PC, con l'abbonamento dell'utente (niente chiave API).
//   - Claude: API Anthropic (POST /v1/messages), con la chiave dell'utente.
//   - Compatibile OpenAI: POST <url>/chat/completions (OpenAI, OpenRouter, Ollama, LM Studio...).
// Stesso schema di CorbolImg, CorbolPad e CorbolIp. Niente SDK: HTTP e JSON a mano, con JavaScriptSerializer.
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Corbol;

namespace CorbolFile
{
    // Chiavi API in settings.txt cifrate con DPAPI: le legge solo lo stesso utente Windows sullo stesso PC
    static class Secret
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CorbolFile.ai.v1");

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            return "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser));
        }

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored) || !stored.StartsWith("dpapi:")) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored.Substring(6)), Entropy, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }
    }

    // Impostazioni dell'assistente. Quelle dei servizi (servizio scelto, chiavi, modelli, anonimizzazione) stanno
    // nelle impostazioni comuni delle app Corbol (CorbolAi.cs, AiStore) se l'utente le condivide ("ai.shared"),
    // altrimenti in settings.txt (chiavi "ai.*"). Il resto (modello locale, impostazioni proprie di CorbolFile) è sempre qui.
    static class AiSettings
    {
        public const string Claude = "claude", ClaudeCode = "claudecode", OpenAi = "openai", Local = "local";

        // Impostazioni comuni a tutte le app Corbol? Chi aveva già configurato l'assistente tiene le sue finché non sceglie;
        // per chi parte da zero sono comuni.
        public static bool Shared
        {
            get { return Settings.Get("ai.shared", Settings.Get("ai.provider", null) == null); }
            set { Settings.Set("ai.shared", value); }
        }

        static string G(string key, string def) { return Shared && AiStore.IsShared(key) ? AiStore.Get(key, def) : Settings.Get("ai." + key, def); }
        static void S(string key, string v) { if (Shared && AiStore.IsShared(key)) AiStore.Set(key, v); else Settings.Set("ai." + key, v); }
        static string GSecret(string key) { return Shared ? AiStore.GetSecret(key) : Secret.Unprotect(Settings.Get("ai." + key, "")); }
        static void SSecret(string key, string v) { if (Shared) AiStore.SetSecret(key, v); else Settings.Set("ai." + key, Secret.Protect(v)); }

        // Assistente locale: modello del catalogo e variante di llama.cpp ("auto" = scheda video se c'è, "cpu")
        public static string LocalModel { get { return Settings.Get("ai.local.model", AiCatalog.Recommended().Id); } set { Settings.Set("ai.local.model", value); } }
        public static string LocalVariant { get { return Settings.Get("ai.local.variant", "auto"); } set { Settings.Set("ai.local.variant", value); } }

        public static string Provider { get { return G("provider", ClaudeCode); } set { S("provider", value); } }
        public static string ClaudeKey { get { return GSecret("claude.key"); } set { SSecret("claude.key", value); } }
        public static string ClaudeModel { get { return G("claude.model", ClaudeEngine.DefaultModel); } set { S("claude.model", value); } }
        public static string ClaudeCodeModel { get { return G("claudecode.model", ""); } set { S("claudecode.model", value); } }
        // Claude Code: account da usare = cartella di configurazione (CLAUDE_CONFIG_DIR); vuoto = predefinito
        public static string ClaudeCodeConfig { get { return G("claudecode.config", ""); } set { S("claudecode.config", value); } }
        // Servizio compatibile OpenAI: uno di AiPresets (Mistral, OpenAI...) o "" = indirizzo scritto a mano
        public static string OpenAiPreset { get { return G("openai.preset", ""); } set { S("openai.preset", value); } }
        public static string OpenAiUrl { get { return G("openai.url", "https://api.openai.com/v1"); } set { S("openai.url", value); } }
        public static string OpenAiKey { get { return GSecret("openai.key"); } set { SSecret("openai.key", value); } }
        public static string OpenAiModel { get { return G("openai.model", ""); } set { S("openai.model", value); } }
        // Claude Code può cercare e leggere siti internet (spento all'inizio)
        public static bool ClaudeCodeWeb { get { return G("claudecode.web", "0") == "1"; } set { S("claudecode.web", value ? "1" : "0"); } }
        // Dati personali verso i servizi in rete: "standard" (predefinito), "max" o "off"; parole riservate dell'utente
        public static string AnonLevel { get { return G("anon.level", Anonymizer.Standard); } set { S("anon.level", value); } }
        public static string AnonWords { get { return G("anon.words", ""); } set { S("anon.words", value); } }
        // La ricerca su internet è davvero in uso: con Claude Code e il permesso dato
        public static bool WebActive { get { return Provider == ClaudeCode && ClaudeCodeWeb; } }
        // Il contenuto dei file di testo selezionati (i primi KB) va all'assistente, per riassumerli o rinominarli in base al contenuto
        public static bool SendImage { get { return Settings.Get("ai.sendContent", true); } set { Settings.Set("ai.sendContent", value); } }

        // Tabella dei segnaposti di questa sessione: la stessa per tutte le richieste, così lo stesso valore resta lo
        // stesso segnaposto (anche nello storico rimandato). Si rifà solo se cambiano livello o parole riservate.
        static Anonymizer anon;
        static string anonKey;
        public static Anonymizer Anon
        {
            get
            {
                string k = AnonLevel + "|" + AnonWords;
                lock (typeof(AiSettings))
                {
                    if (anon == null || anonKey != k) { anon = Shared ? AiStore.NewAnonymizer(AnonLevel) : NewAnonymizer(AnonLevel, AnonWords); anonKey = k; }
                    return anon;
                }
            }
        }

        static Anonymizer NewAnonymizer(string level, string words)
        {
            var a = new Anonymizer(level);
            foreach (var w in words.Split(new[] { '\n', ';' }, StringSplitOptions.RemoveEmptyEntries))
                if (w.Trim().Length > 1) a.Words.Add(w.Trim());
            a.AddKnown();
            return a;
        }

        // Motore configurato, o null con il motivo in "missing". Verso i servizi in rete i dati personali partono
        // come segnaposti (AnonEngine), se l'anonimizzazione è accesa.
        public static IAiEngine Create(out string missing)
        {
            var e = CreateRaw(out missing);
            return e == null ? null : AnonEngine.Wrap(e, Anon);
        }

        static IAiEngine CreateRaw(out string missing)
        {
            missing = null;
            if (Provider == Local)
            {
                missing = LocalAi.NotReadyReason();
                return missing == null ? LocalAi.Instance : null;
            }
            if (Provider == Claude)
            {
                string key = ClaudeKey;
                if (key.Length > 0) return new ClaudeEngine { ApiKey = key, Model = ClaudeModel };
                missing = L.T("Manca la chiave API di Claude.", "The Claude API key is missing.");
                return null;
            }
            if (Provider == OpenAi)
            {
                if (OpenAiModel.Length > 0 && OpenAiUrl.Length > 0)
                    return new OpenAiEngine { BaseUrl = OpenAiUrl, ApiKey = OpenAiKey, Model = OpenAiModel, Local = AiCore.IsLocalUrl(OpenAiUrl) };
                missing = L.T("Manca l'indirizzo o il modello del servizio compatibile OpenAI.", "The OpenAI-compatible service address or model is missing.");
                return null;
            }
            return new ClaudeCodeEngine { Model = ClaudeCodeModel, ConfigDir = ClaudeCodeConfig, Web = ClaudeCodeWeb };
        }

        public static string Describe()
        {
            if (Provider == Local) return L.T("Assistente locale", "Local assistant") + " · " + LocalAi.ConfiguredModel().Name;
            if (Provider == Claude) return "Claude API · " + ClaudeModel;
            if (Provider == OpenAi)
            {
                var p = AiPresets.ByUrl(OpenAiUrl);
                return (OpenAiModel.Length > 0 ? OpenAiModel : "OpenAI") + " · " + (p != null ? p.Name : OpenAiUrl);
            }
            return "Claude Code" + (ClaudeCodeModel.Length > 0 ? " · " + ClaudeCodeModel : "") + " · " + (ClaudeCodeEngine.AccountEmail(ClaudeCodeConfig) ?? L.T("login non fatto", "not logged in"));
        }
    }

    // Ricerca su internet dell'assistente (Claude Code, se l'utente lo permette): pallino verde e note da mostrare
    static class AiWeb
    {
        static Bitmap dot;

        // Pallino verde da mettere dove si apre l'assistente quando la ricerca su internet è attiva
        public static Bitmap Dot(int px)
        {
            if (dot != null && dot.Width == px) return dot;
            var b = new Bitmap(px, px);
            using (var g = Graphics.FromImage(b))
            using (var br = new SolidBrush(Color.FromArgb(34, 197, 94)))
            using (var pen = new Pen(Color.FromArgb(21, 128, 61)))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(br, 0.5f, 0.5f, px - 1.5f, px - 1.5f);
                g.DrawEllipse(pen, 0.5f, 0.5f, px - 1.5f, px - 1.5f);
            }
            return dot = b;
        }

        public static string Tip { get { return L.T("Ricerca su internet attiva: l'assistente può cercare e leggere siti", "Internet search on: the assistant can search and read websites"); } }

        public static string Welcome
        {
            get
            {
                return L.T("Ricerca su internet attiva: per rispondere l'assistente può cercare e leggere siti (si cambia nelle impostazioni dell'assistente).",
                           "Internet search is on: to answer, the assistant can search and read websites (change it in the assistant settings).");
            }
        }

        // Nota per una ricerca o una pagina aperta dall'assistente ("search:<cosa>" o "fetch:<indirizzo>", da ClaudeCodeEngine.ToolUse)
        public static string Note(string use)
        {
            bool fetch = use.StartsWith("fetch:");
            string what = use.Substring(use.IndexOf(':') + 1).Trim();
            if (what.Length > 120) what = what.Substring(0, 120) + "…";
            if (fetch) return what.Length == 0 ? L.T("(apre una pagina)", "(opens a page)") : L.F("(apre {0})", "(opens {0})", what);
            return what.Length == 0 ? L.T("(cerca su internet)", "(searches the internet)") : L.F("(cerca su internet: «{0}»)", "(searches the internet: “{0}”)", what);
        }
    }

    // Finestra delle impostazioni dell'assistente
    class AiSettingsForm : Form
    {
        readonly RadioButton rCode = new RadioButton(), rClaude = new RadioButton(), rOpen = new RadioButton(), rLocal = new RadioButton();
        readonly ComboBox cCodeModel = new ComboBox(), cClaudeModel = new ComboBox();
        readonly ComboBox cCodeAccount = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly List<string> accountDirs = new List<string>();   // cartella di ogni voce di cCodeAccount ("" = predefinito)
        readonly Label lAccount = new Label { AutoSize = false, ForeColor = Color.DimGray };
        readonly TextBox tClaudeKey = new TextBox { UseSystemPasswordChar = true }, tUrl = new TextBox(), tKey = new TextBox { UseSystemPasswordChar = true }, tModel = new TextBox();
        readonly CheckBox chImage = new CheckBox(), chWeb = new CheckBox(), chShared = new CheckBox();
        // servizio compatibile OpenAI già pronto (Mistral, OpenAI...) e dati personali verso i servizi in rete
        readonly ComboBox cPreset = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly ComboBox cAnon = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox tWords = new TextBox();
        static readonly string[] AnonLevels = { Anonymizer.Standard, Anonymizer.Max, Anonymizer.Off };
        // assistente locale
        readonly ComboBox cLocalModel = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly CheckBox chGpu = new CheckBox();
        readonly Label lLocal = new Label { AutoSize = false, ForeColor = Color.DimGray };
        readonly Button btDownload = new Button();
        readonly ProgressBar bar = new ProgressBar { Maximum = 1000, Visible = false };
        readonly LinkLabel lnkRemove = new LinkLabel { AutoSize = true };
        readonly AiDownloader downloader = new AiDownloader();
        static readonly Color OkColor = Color.FromArgb(30, 130, 60), ErrColor = Color.Firebrick;

        public AiSettingsForm()
        {
            Text = L.T("Assistente IA", "AI assistant");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.White;
            ClientSize = new Size(480, 470);

            var intro = new Label
            {
                AutoSize = true, MaximumSize = new Size(440, 0), Location = new Point(20, 14), ForeColor = Color.DimGray,
                Text = L.T("L'assistente legge le tue richieste e propone le operazioni sui file; CorbolFile te le mostra e le esegue solo dopo la tua conferma. All'assistente vanno il testo, il percorso della cartella aperta, i nomi, le dimensioni e le date dei file che contiene e, se lo permetti, l'inizio dei file di testo selezionati. Con Claude Code, se lo permetti, può anche cercare su internet.",
                           "The assistant reads your requests and proposes file operations; CorbolFile shows them to you and runs them only after you confirm. The assistant gets your text, the path of the open folder, the names, sizes and dates of the files in it and, if you allow it, the beginning of the selected text files. With Claude Code, if you allow it, it can also search the internet."),
                Font = Font
            };
            // le opzioni partono sotto il testo introduttivo, qualunque sia la sua altezza (lingua, righe)
            int y = intro.Top + intro.GetPreferredSize(new Size(440, 0)).Height + 16;
            rCode.Text = L.T("Claude Code (abbonamento Claude, nessuna chiave)", "Claude Code (Claude subscription, no key)");
            rCode.Location = new Point(20, y); rCode.AutoSize = true;
            var lCodeModel = new Label { Text = L.T("Modello:", "Model:"), AutoSize = true, Location = new Point(40, y + 30) };
            cCodeModel.Location = new Point(140, y + 26); cCodeModel.Width = 200;
            cCodeModel.Items.Add(L.T("(predefinito)", "(default)")); cCodeModel.Items.AddRange(ClaudeCodeEngine.Models);
            // account: uno per ogni login di Claude Code
            var lCodeAcc = new Label { Text = L.T("Account:", "Account:"), AutoSize = true, Location = new Point(40, y + 60) };
            cCodeAccount.Location = new Point(140, y + 56); cCodeAccount.Width = 310;
            cCodeAccount.DropDown += delegate { FillAccounts(SelectedAccount()); };   // dopo il login nella finestra compare l'email
            var btAddAcc = new Button { Text = L.T("Aggiungi...", "Add..."), Location = new Point(140, y + 86), Size = new Size(110, 26) };
            var btLoginAcc = new Button { Text = L.T("Accedi di nuovo...", "Log in again..."), Location = new Point(258, y + 86), Size = new Size(150, 26) };
            btAddAcc.Click += delegate { AddAccount(); };
            btLoginAcc.Click += delegate { LoginAgain(); };
            lAccount.Location = new Point(140, y + 116); lAccount.Size = new Size(310, 34); lAccount.Font = Font;
            // internet: solo per Claude Code, spento all'inizio
            chWeb.Text = L.T("Permetti di cercare e leggere siti internet", "Allow searching and reading websites");
            chWeb.Location = new Point(40, y + 154); chWeb.AutoSize = true;
            var lWeb = new Label
            {
                Text = L.T("Parole della tua richiesta possono arrivare al motore di ricerca e ai siti aperti. Le informazioni trovate in rete vanno controllate.",
                           "Words from your request may reach the search engine and the sites opened. Check information found online."),
                AutoSize = true, MaximumSize = new Size(400, 0), Location = new Point(58, y + 178), ForeColor = Color.DimGray, Font = Font
            };
            Controls.AddRange(new Control[] { chWeb, lWeb });
            y += 178 + lWeb.GetPreferredSize(new Size(400, 0)).Height + 14;
            rClaude.Text = L.T("Claude (API Anthropic, con chiave)", "Claude (Anthropic API, with key)");
            rClaude.Location = new Point(20, y); rClaude.AutoSize = true;
            var lCk = new Label { Text = L.T("Chiave API:", "API key:"), AutoSize = true, Location = new Point(40, y + 30) };
            tClaudeKey.Location = new Point(140, y + 26); tClaudeKey.Width = 310;
            var lCm = new Label { Text = L.T("Modello:", "Model:"), AutoSize = true, Location = new Point(40, y + 60) };
            cClaudeModel.Location = new Point(140, y + 56); cClaudeModel.Width = 200; cClaudeModel.Items.AddRange(ClaudeEngine.Models);
            y += 94;
            rOpen.Text = L.T("Compatibile OpenAI (Mistral, OpenAI, OpenRouter, Ollama, LM Studio...)", "OpenAI-compatible (Mistral, OpenAI, OpenRouter, Ollama, LM Studio...)");
            rOpen.Location = new Point(20, y); rOpen.AutoSize = true;
            var lP = new Label { Text = L.T("Servizio:", "Service:"), AutoSize = true, Location = new Point(40, y + 30) };
            cPreset.Location = new Point(140, y + 26); cPreset.Width = 200;
            foreach (var pr in AiPresets.All) cPreset.Items.Add(pr.Name + (pr.Local ? " " + L.T("(sul PC)", "(on this PC)") : ""));
            cPreset.Items.Add(L.T("Altro (indirizzo a mano)", "Other (type the address)"));
            cPreset.SelectionChangeCommitted += delegate { PresetChosen(); };
            var lU = new Label { Text = L.T("Indirizzo:", "Address:"), AutoSize = true, Location = new Point(40, y + 60) };
            tUrl.Location = new Point(140, y + 56); tUrl.Width = 310;
            var lK = new Label { Text = L.T("Chiave API:", "API key:"), AutoSize = true, Location = new Point(40, y + 90) };
            tKey.Location = new Point(140, y + 86); tKey.Width = 310;
            var lM = new Label { Text = L.T("Modello:", "Model:"), AutoSize = true, Location = new Point(40, y + 120) };
            tModel.Location = new Point(140, y + 116); tModel.Width = 200;
            y += 156;
            // ---- dati personali verso i servizi in rete (catalogo dei segnaposti di CorbolAi.cs) ----
            var lAnon = new Label { Text = L.T("Dati personali:", "Personal data:"), AutoSize = true, Location = new Point(20, y + 4) };
            cAnon.Location = new Point(140, y); cAnon.Width = 310;
            cAnon.Items.AddRange(new object[] {
                L.T("Nascondili ai servizi in rete (consigliato)", "Hide them from online services (recommended)"),
                L.T("Nascondi tutto, anche IP di casa e nomi dei file", "Hide everything, also home IPs and file names"),
                L.T("Non nasconderli", "Do not hide them") });
            var lWords = new Label { Text = L.T("Parole riservate:", "Private words:"), AutoSize = true, Location = new Point(20, y + 34) };
            tWords.Location = new Point(140, y + 30); tWords.Width = 310;
            var lAnonNote = new Label
            {
                Text = L.T("Nome del PC e dell'utente, email, telefoni, IBAN, codici fiscali, chiavi API... partono come segnaposti ([PC_1]) e nella risposta tornano veri, solo qui. Le parole riservate (separate da ;) per esempio nomi di clienti o dell'azienda. L'assistente locale vede tutto: i dati non escono dal PC.",
                           "PC and user name, emails, phone numbers, IBANs, tax codes, API keys... leave as placeholders ([PC_1]) and come back real in the answer, only here. Private words (separated by ;) for example names of customers or of the company. The local assistant sees everything: data does not leave the PC."),
                AutoSize = true, MaximumSize = new Size(430, 0), Location = new Point(20, y + 58), ForeColor = Color.DimGray, Font = Font
            };
            Controls.AddRange(new Control[] { lP, cPreset, lAnon, cAnon, lWords, tWords, lAnonNote });
            y += 58 + lAnonNote.GetPreferredSize(new Size(430, 0)).Height + 14;

            // ---- assistente locale ----
            rLocal.Text = L.T("Assistente locale sul PC: gratis, i dati non escono", "Local assistant on this PC: free, data stays here");
            rLocal.Location = new Point(20, y); rLocal.AutoSize = true;
            var lLocalNote = new Label
            {
                Text = L.T("Ministral 3 (Mistral AI) o Qwen3.5 (Alibaba) con llama.cpp. Più lento e meno preciso di Claude: va bene per richieste semplici. Serve un PC con almeno 16 GB di RAM.",
                           "Ministral 3 (Mistral AI) or Qwen3.5 (Alibaba) with llama.cpp. Slower and less precise than Claude: fine for simple requests. Needs a PC with at least 16 GB of RAM."),
                AutoSize = true, MaximumSize = new Size(420, 0), Location = new Point(38, y + 24), ForeColor = Color.DimGray, Font = Font
            };
            y += 24 + lLocalNote.GetPreferredSize(new Size(420, 0)).Height + 8;
            var lLm = new Label { Text = L.T("Modello:", "Model:"), AutoSize = true, Location = new Point(40, y + 4) };
            cLocalModel.Location = new Point(140, y); cLocalModel.Width = 310;
            foreach (var m in AiCatalog.Models)
                cLocalModel.Items.Add(m.Name + " · " + AiDownloader.FormatBytes(m.TotalSize) + (m == AiCatalog.Recommended() ? " · " + L.T("consigliato", "recommended") : ""));
            y += 32;
            chGpu.Text = L.T("Usa la scheda video (più veloce)", "Use the graphics card (faster)");
            chGpu.Location = new Point(40, y); chGpu.AutoSize = true;
            var tips = new ToolTip();
            tips.SetToolTip(chGpu, L.T("Se la scheda video dà problemi, l'assistente passa da solo al processore.", "If the graphics card fails, the assistant switches to the processor on its own."));
            y += 28;
            lLocal.Location = new Point(40, y); lLocal.Size = new Size(410, 48); lLocal.Font = Font;
            y += 52;
            btDownload.Text = L.T("Scarica", "Download");
            btDownload.Location = new Point(40, y); btDownload.Size = new Size(110, 28);
            bar.Location = new Point(160, y + 9); bar.Size = new Size(290, 10);
            lnkRemove.Location = new Point(160, y + 6);
            y += 40;
            btDownload.Click += delegate { StartDownload(); };
            lnkRemove.LinkClicked += delegate { RemoveFiles(); };
            downloader.Progress += st => { try { BeginInvoke((Action)(() => OnProgress(st))); } catch { } };
            cLocalModel.SelectedIndexChanged += delegate { UpdateLocal(); };
            chGpu.CheckedChanged += delegate { UpdateLocal(); };
            rLocal.CheckedChanged += delegate { UpdateLocal(); };
            FormClosing += delegate { if (downloader.Busy) downloader.Cancel(); };   // riprende da dove era arrivato la prossima volta
            chImage.Text = L.T("Fai leggere all'assistente i file di testo selezionati", "Let the assistant read the selected text files");
            chImage.Location = new Point(20, y); chImage.AutoSize = true;
            var lImage = new Label
            {
                Text = L.T("Solo l'inizio (fino a 16 KB) di al massimo 5 file selezionati: per riassumerli o rinominarli in base al contenuto.", "Only the beginning (up to 16 KB) of at most 5 selected files: to summarise them or rename them by content."),
                AutoSize = true, MaximumSize = new Size(420, 0), Location = new Point(38, y + 24), ForeColor = Color.DimGray, Font = Font
            };
            ClientSize = new Size(ClientSize.Width, y + 24 + lImage.GetPreferredSize(new Size(420, 0)).Height + 64);
            // impostazioni comuni a tutte le app Corbol (CorbolAi.cs, AiStore)
            chShared.Text = L.T("Stesse impostazioni in tutte le app Corbol", "Same settings in all Corbol apps");
            chShared.AutoSize = true; chShared.Location = new Point(20, ClientSize.Height - 38);
            new ToolTip().SetToolTip(chShared, L.T("Servizio, chiavi, modelli e dati personali valgono anche per CorbolIp e le altre app che le condividono.",
                                                   "Service, keys, models and personal data also apply to CorbolIp and the other apps that share them."));
            chShared.CheckedChanged += delegate { if (!loading) SharedChanged(); };
            Controls.Add(chShared);

            var ok = new Button { Text = "OK", Size = new Size(90, 30), Location = new Point(ClientSize.Width - 200, ClientSize.Height - 44) };
            var cancel = new Button { Text = L.T("Annulla", "Cancel"), Size = new Size(90, 30), Location = new Point(ClientSize.Width - 104, ClientSize.Height - 44), DialogResult = DialogResult.Cancel };
            ok.Click += delegate { SaveAll(); DialogResult = DialogResult.OK; Close(); };
            cancel.Click += delegate { Close(); };
            AcceptButton = ok; CancelButton = cancel;
            Controls.AddRange(new Control[] { lCodeAcc, cCodeAccount, btAddAcc, btLoginAcc, lAccount });
            Controls.AddRange(new Control[] { intro, rCode, lCodeModel, cCodeModel, rClaude, lCk, tClaudeKey, lCm, cClaudeModel,
                                              rOpen, lU, tUrl, lK, tKey, lM, tModel, rLocal, lLocalNote, lLm, cLocalModel, chGpu, lLocal,
                                              btDownload, bar, lnkRemove, chImage, lImage, ok, cancel });

            loading = true;
            chShared.Checked = AiSettings.Shared;
            loading = false;
            cLocalModel.SelectedIndex = Math.Max(0, Array.IndexOf(AiCatalog.Models, LocalAi.ConfiguredModel()));
            chGpu.Checked = AiSettings.LocalVariant != "cpu";
            chImage.Checked = AiSettings.SendImage;
            LoadServices();
        }

        bool loading;

        // Le impostazioni dei servizi (comuni o di CorbolFile, secondo AiSettings.Shared)
        void LoadServices()
        {
            string p = AiSettings.Provider;
            rCode.Checked = p == AiSettings.ClaudeCode; rClaude.Checked = p == AiSettings.Claude; rOpen.Checked = p == AiSettings.OpenAi; rLocal.Checked = p == AiSettings.Local;
            UpdateLocal();
            string cm = AiSettings.ClaudeCodeModel;
            if (cm.Length == 0) cCodeModel.SelectedIndex = 0; else cCodeModel.Text = cm;
            FillAccounts(AiSettings.ClaudeCodeConfig);
            tClaudeKey.Text = AiSettings.ClaudeKey;
            cClaudeModel.Text = AiSettings.ClaudeModel;
            tUrl.Text = AiSettings.OpenAiUrl; tKey.Text = AiSettings.OpenAiKey; tModel.Text = AiSettings.OpenAiModel;
            var pr = AiPresets.ByUrl(AiSettings.OpenAiUrl);
            cPreset.SelectedIndex = pr != null ? Array.IndexOf(AiPresets.All, pr) : AiPresets.All.Length;
            chWeb.Checked = AiSettings.ClaudeCodeWeb;
            cAnon.SelectedIndex = Math.Max(0, Array.IndexOf(AnonLevels, AiSettings.AnonLevel));
            tWords.Text = AiSettings.AnonWords.Replace("\n", "; ");
        }

        // Spunta "Stesse impostazioni in tutte le app": se le altre app hanno già scelto un servizio si mostrano le
        // loro; se no restano queste, che diventeranno comuni con OK. Togliendola si torna a quelle di CorbolFile.
        void SharedChanged()
        {
            bool was = AiSettings.Shared;
            AiSettings.Shared = chShared.Checked;
            if (!chShared.Checked || AiStore.Exists) LoadServices();
            AiSettings.Shared = was;   // si salva solo con OK
        }

        // Scelto un servizio già pronto: indirizzo e, se manca, un modello d'esempio
        void PresetChosen()
        {
            int i = cPreset.SelectedIndex;
            if (i < 0 || i >= AiPresets.All.Length) return;
            var pr = AiPresets.All[i];
            tUrl.Text = pr.Url;
            if (tModel.Text.Trim().Length == 0 || AiPresets.All.Any(x => x.ModelHint == tModel.Text.Trim())) tModel.Text = pr.ModelHint;
            rOpen.Checked = true;
        }

        // Finestra più alta dello schermo (portatili, scala alta): il contenuto scorre, OK e Annulla restano in fondo
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);   // qui la scala per i DPI è già applicata
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            var ok = AcceptButton as Control;
            if (ok == null) return;
            int border = Height - ClientSize.Height;
            if (ok.Bottom + 14 + border <= wa.Height) return;   // ci sta (Windows accorcia da solo le finestre più alte dello schermo)
            IButtonControl accept = AcceptButton, cancel = CancelButton;
            int footTop = ok.Top - 8;
            var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var foot = new Panel { Dock = DockStyle.Bottom };
            SuspendLayout();
            foreach (Control c in Controls.Cast<Control>().ToList())
            {
                if (c.Top >= footTop) { c.Top -= footTop; foot.Controls.Add(c); }
                else body.Controls.Add(c);
            }
            foot.Height = foot.Controls.Cast<Control>().Max(c => c.Bottom) + 14;
            Controls.Add(body);
            Controls.Add(foot);   // aggiunto dopo: si aggancia in basso per primo, il corpo riempie il resto
            AcceptButton = accept; CancelButton = cancel;   // spostando i pulsanti in un altro contenitore si perdono
            ClientSize = new Size(ClientSize.Width + SystemInformation.VerticalScrollBarWidth, wa.Height - border);
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top);
            ResumeLayout();
        }

        // ---------- account di Claude Code (uno per ogni login, ognuno nella sua cartella di configurazione) ----------

        string SelectedAccount()
        {
            int i = cCodeAccount.SelectedIndex;
            return i >= 0 && i < accountDirs.Count ? accountDirs[i] : "";
        }

        void FillAccounts(string select)
        {
            cCodeAccount.Items.Clear();
            accountDirs.Clear();
            foreach (var a in ClaudeCodeEngine.Accounts()) { cCodeAccount.Items.Add(a.Label); accountDirs.Add(a.Dir); }
            int i = accountDirs.FindIndex(x => string.Equals(x, select ?? "", StringComparison.OrdinalIgnoreCase));
            if (i < 0 && !string.IsNullOrEmpty(select))
            {
                // cartella salvata che non è più tra quelle trovate: si mostra lo stesso
                cCodeAccount.Items.Add(select); accountDirs.Add(select);
                i = accountDirs.Count - 1;
            }
            cCodeAccount.SelectedIndex = Math.Max(0, i);
        }

        void AccountNote(string text, bool error)
        {
            lAccount.Text = text;
            lAccount.ForeColor = error ? ErrColor : Color.DimGray;
        }

        // Chiede un nome, crea la cartella e apre Claude Code per il login con l'altro account
        void AddAccount()
        {
            string name = Prompt(L.T("Nome del nuovo account (es. lavoro). Si apre Claude Code in una finestra: fai il login con l'altra utenza, poi chiudi la finestra.",
                                     "Name of the new account (e.g. work). Claude Code opens in a window: log in with the other account, then close the window."));
            if (name == null) return;
            string err;
            string dir = ClaudeCodeEngine.AddAccount(name, out err);
            if (dir == null) { AccountNote(err, true); return; }
            FillAccounts(dir);
            AccountNote(L.T("Fai il login nella finestra di Claude Code; poi riapri l'elenco Account per vedere l'email.",
                            "Log in in the Claude Code window; then reopen the Account list to see the email."), false);
        }

        void LoginAgain()
        {
            string exe = ClaudeCodeEngine.FindExe();
            if (exe == null) { AccountNote(L.T("Claude Code non è installato su questo PC.", "Claude Code is not installed on this PC."), true); return; }
            try { ClaudeCodeEngine.OpenLogin(exe, SelectedAccount()); }
            catch (Exception ex) { AccountNote(ex.Message, true); return; }
            AccountNote(L.T("Nella finestra di Claude Code scrivi /login ed entra con l'utenza giusta, poi riapri l'elenco Account.",
                            "In the Claude Code window type /login and sign in with the right account, then reopen the Account list."), false);
        }

        string Prompt(string text)
        {
            using (var f = new Form { Text = Text, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
                                      StartPosition = FormStartPosition.CenterParent, Font = Font, AutoScaleDimensions = new SizeF(96f, 96f), AutoScaleMode = AutoScaleMode.Dpi,
                                      ClientSize = new Size(400, 150), BackColor = Color.White })
            {
                var lbl = new Label { Text = text, AutoSize = false, Location = new Point(12, 10), Size = new Size(376, 54) };
                var txt = new TextBox { Location = new Point(12, 70), Width = 376 };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(196, 108), Size = new Size(92, 28) };
                var cancel = new Button { Text = L.T("Annulla", "Cancel"), DialogResult = DialogResult.Cancel, Location = new Point(296, 108), Size = new Size(92, 28) };
                f.Controls.AddRange(new Control[] { lbl, txt, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? txt.Text : null;
            }
        }

        // ---------- assistente locale ----------

        AiModel SelectedModel() { return AiCatalog.Models[Math.Max(0, cLocalModel.SelectedIndex)]; }
        string PackageVariant() { return chGpu.Checked ? "vulkan" : "cpu"; }

        void UpdateLocal()
        {
            if (downloader.Busy) return;
            var m = SelectedModel();
            string v = PackageVariant();
            bool model = AiDownloader.ModelReady(m);
            bool llama = AiDownloader.LlamaReady(v) || (chGpu.Checked && AiDownloader.LlamaReady("cpu"));
            string why = AiCatalog.Unsuitable(m);
            bar.Visible = false;
            if (model && llama)
            {
                string other = AiDownloader.LlamaFromOtherApp(v) ?? AiDownloader.LlamaFromOtherApp("cpu");
                lLocal.Text = L.T("Pronto.", "Ready.") + (other != null ? " " + L.F("Usa llama.cpp già scaricato da {0}.", "Uses llama.cpp already downloaded by {0}.", other) : "");
                lLocal.ForeColor = OkColor;
                btDownload.Visible = false;
            }
            else
            {
                long need = AiDownloader.ModelMissingBytes(m) + (llama ? 0 : AiDownloader.LlamaSize(v));
                lLocal.Text = why ?? (llama
                    ? L.F("Da scaricare: {0} (modello da Hugging Face; llama.cpp c'è già). Si scarica una volta sola.",
                          "To download: {0} (model from Hugging Face; llama.cpp is already here). Downloaded only once.", AiDownloader.FormatBytes(need))
                    : L.F("Da scaricare: {0} (modello da Hugging Face, llama.cpp da GitHub). Si scarica una volta sola.",
                          "To download: {0} (model from Hugging Face, llama.cpp from GitHub). Downloaded only once.", AiDownloader.FormatBytes(need)));
                lLocal.ForeColor = why != null ? ErrColor : Color.DimGray;
                btDownload.Visible = true;
                btDownload.Text = L.T("Scarica", "Download");
                btDownload.Enabled = why == null;
            }
            long used = AiDownloader.UsedBytes();
            lnkRemove.Visible = used > 0;
            lnkRemove.Left = btDownload.Visible ? 160 : 40;
            lnkRemove.Text = L.F("Elimina i file scaricati ({0})", "Delete downloaded files ({0})", AiDownloader.FormatBytes(used));
        }

        void StartDownload()
        {
            if (downloader.Busy) { downloader.Cancel(); return; }   // il pulsante diventa "Interrompi"
            btDownload.Text = L.T("Interrompi", "Stop");
            bar.Visible = true; bar.Value = 0;
            lnkRemove.Visible = false;
            lLocal.ForeColor = Color.DimGray;
            lLocal.Text = L.T("Avvio dello scaricamento…", "Starting the download…");
            downloader.Start(SelectedModel(), PackageVariant());
        }

        void OnProgress(AiDownloadStatus st)
        {
            if (IsDisposed) return;
            if (st.Finished)
            {
                UpdateLocal();
                if (st.Error != null) { lLocal.Text = st.Error; lLocal.ForeColor = ErrColor; }
                return;
            }
            string pct = st.Total > 0 ? " " + (st.Done * 100 / st.Total) + "% (" + AiDownloader.FormatBytes(st.Done) + " / " + AiDownloader.FormatBytes(st.Total) + ")" : "";
            lLocal.Text = st.Text + pct;
            lLocal.ForeColor = Color.DimGray;
            bar.Style = st.Total > 0 ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
            if (st.Total > 0) bar.Value = (int)Math.Min(1000, st.Done * 1000 / st.Total);
        }

        void RemoveFiles()
        {
            if (MessageBox.Show(this, L.F("Eliminare i file dell'assistente locale scaricati da CorbolFile ({0})? Si potranno riscaricare.",
                                          "Delete the local assistant files downloaded by CorbolFile ({0})? They can be downloaded again.", AiDownloader.FormatBytes(AiDownloader.UsedBytes())),
                                "CorbolFile", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            LocalAi.Instance.Stop();
            EmbedServer.Instance.Stop();   // usa anche lui llama-server e il suo modello sta nella stessa cartella
            AiDownloader.RemoveAll();
            UpdateLocal();
        }

        void SaveAll()
        {
            AiSettings.Shared = chShared.Checked;   // prima di tutto: decide dove vanno le impostazioni qui sotto
            AiSettings.Provider = rLocal.Checked ? AiSettings.Local : rClaude.Checked ? AiSettings.Claude : rOpen.Checked ? AiSettings.OpenAi : AiSettings.ClaudeCode;
            AiSettings.LocalModel = SelectedModel().Id;
            AiSettings.LocalVariant = chGpu.Checked ? "auto" : "cpu";
            if (AiSettings.Provider != AiSettings.Local) LocalAi.Instance.Stop();   // libera la memoria
            else LocalAi.Crashes = 0;                                               // scelta di nuovo: si riprova
            AiSettings.ClaudeCodeModel = cCodeModel.SelectedIndex == 0 ? "" : cCodeModel.Text.Trim();
            AiSettings.ClaudeCodeConfig = SelectedAccount();
            AiSettings.ClaudeKey = tClaudeKey.Text.Trim();
            AiSettings.ClaudeModel = cClaudeModel.Text.Trim().Length > 0 ? cClaudeModel.Text.Trim() : ClaudeEngine.DefaultModel;
            AiSettings.OpenAiUrl = tUrl.Text.Trim(); AiSettings.OpenAiKey = tKey.Text.Trim(); AiSettings.OpenAiModel = tModel.Text.Trim();
            var pr = AiPresets.ByUrl(tUrl.Text);
            AiSettings.OpenAiPreset = pr != null ? pr.Id : "";
            AiSettings.AnonLevel = AnonLevels[Math.Max(0, cAnon.SelectedIndex)];
            AiSettings.AnonWords = string.Join(";", tWords.Text.Split(';').Select(w => w.Trim()).Where(w => w.Length > 0));
            AiSettings.SendImage = chImage.Checked;
            AiSettings.ClaudeCodeWeb = chWeb.Checked;
            Settings.Save();
        }
    }
}
