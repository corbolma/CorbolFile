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

        // Assistente acceso (si spegne dalle impostazioni): da spento nessuna richiesta parte
        public static bool Enabled { get { return Settings.Get("ai.enabled", true); } set { Settings.Set("ai.enabled", value); } }
        public static string Provider { get { return G("provider", ClaudeCode); } set { S("provider", value); } }
        public static string ClaudeKey { get { return GSecret("claude.key"); } set { SSecret("claude.key", value); } }
        public static string ClaudeModel { get { return G("claude.model", ClaudeEngine.DefaultModel); } set { S("claude.model", value); } }
        // Impegno di Claude: "" = predefinito del modello, "low", "medium", "high"
        public static string ClaudeEffort { get { return G("claude.effort", ""); } set { S("claude.effort", value); } }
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
        public static bool WebActive { get { return Enabled && Provider == ClaudeCode && ClaudeCodeWeb; } }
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
            if (!Enabled)
            {
                missing = L.T("L'assistente è spento: si accende dalle sue impostazioni.", "The assistant is off: turn it on in its settings.");
                return null;
            }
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
                if (key.Length > 0) return new ClaudeEngine { ApiKey = key, Model = ClaudeModel, Effort = ClaudeEffort };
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
            if (!Enabled) return L.T("Assistente spento", "Assistant off");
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
}
