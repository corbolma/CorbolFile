// PC della rete locale e loro cartelle condivise (sezione "Rete" dei Luoghi).
// - \\PC (senza cartella) mostra le cartelle condivise di quel PC: Windows non le elenca come una cartella normale,
//   si leggono con NetShareEnum (solo le cartelle, non le condivisioni nascoste con $ né le stampanti).
// - Accesso negato: si chiede utente e password con la finestra di Windows (WNetAddConnection3 con CONNECT_PROMPT),
//   che ha la sua casella "Memorizza credenziali" e le salva in Gestione credenziali; CorbolFile non le vede né le salva.
// - PC da mostrare: quelli aperti di recente, quelli con cartelle condivise trovati da CorbolIp (comando "scan",
//   solo se CorbolIp è aperta o se lo chiedi tu) e quelli che Windows conosce già (NetServerEnum, spesso vuoto).
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CorbolFile
{
    class NetHost
    {
        public string Name = "", Ip = "", Label = "", From = "";   // From: "recent", "corbolip", "windows"
        public string Path { get { return @"\\" + (Name.Length > 0 ? Name : Ip); } }
        public string Display { get { return Label.Length > 0 ? Label : Name.Length > 0 ? Name : Ip; } }
    }

    // Voce dei Luoghi che fa qualcosa invece di aprire una cartella ("Apri un PC...", "Cerca i PC con CorbolIp")
    class NetAction
    {
        public Action Run;
    }

    // Accesso al PC rifiutato: serve un utente con password (la finestra lo chiede e riprova)
    class NetAuthException : Exception
    {
        public NetAuthException(string msg) : base(msg) { }
    }

    static class NetPlaces
    {
        public const int MaxRecent = 12;

        // ---------- percorsi (provati da tests\NetTests.cs) ----------

        // "\\PC" o "\\192.168.1.7": un PC, non ancora una sua cartella
        public static bool IsServer(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith(@"\\")) return false;
            string rest = path.Substring(2).TrimEnd('\\');
            return rest.Length > 0 && rest.IndexOf('\\') < 0 && rest.IndexOfAny(new[] { '/', ':', '*', '?', '"', '<', '>', '|' }) < 0;
        }

        // "\\PC\cartella\sotto" -> "\\PC"; null se non è un percorso di rete
        public static string ServerOf(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith(@"\\")) return null;
            string rest = path.Substring(2);
            int i = rest.IndexOf('\\');
            string host = i < 0 ? rest : rest.Substring(0, i);
            return host.Length > 0 ? @"\\" + host : null;
        }

        // "\\PC\cartella" -> la radice di una condivisione
        public static bool IsShareRoot(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith(@"\\")) return false;
            var parts = path.Substring(2).TrimEnd('\\').Split('\\');
            return parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0;
        }

        // Cartelle condivise da mostrare: solo dischi (tipo 0), niente condivisioni speciali (ADMIN$, C$, IPC$)
        public static bool ShowShare(string name, uint type)
        {
            if (string.IsNullOrEmpty(name) || name.EndsWith("$")) return false;
            if ((type & 0x80000000u) != 0) return false;   // STYPE_SPECIAL
            return (type & 0xFF) == 0;                     // STYPE_DISKTREE
        }

        // Errori Windows che vogliono dire "serve accedere con un altro utente"
        public static bool IsAuthError(int code)
        {
            return code == 5 || code == 86 || code == 1326 || code == 1327 || code == 1330 || code == 1331 || code == 1907 || code == 1909 || code == 2242;
        }

        public static bool IsAuthError(Exception ex)
        {
            if (ex is NetAuthException || ex is UnauthorizedAccessException) return true;
            var io = ex as IOException;
            return io != null && IsAuthError(io.HResult & 0xFFFF);
        }

        // Il comando "scan" di CorbolIp risponde con una tabella TSV: ip, name, label, type, manufacturer, mac, reply_ms, ports, new.
        // Si tengono i PC con le cartelle condivise (porta 445), escluso questo PC.
        public static List<NetHost> ParseScan(string tsv)
        {
            var res = new List<NetHost>();
            if (string.IsNullOrEmpty(tsv)) return res;
            var lines = tsv.Replace("\r", "").Split('\n');
            if (lines.Length == 0) return res;
            var head = lines[0].Split('\t').ToList();
            int ip = head.IndexOf("ip"), name = head.IndexOf("name"), label = head.IndexOf("label"), type = head.IndexOf("type"), ports = head.IndexOf("ports");
            if (ip < 0 || ports < 0) return res;
            foreach (var ln in lines.Skip(1))
            {
                var c = ln.Split('\t');
                Func<int, string> col = i => i >= 0 && i < c.Length ? c[i].Trim() : "";
                if (col(ip).Length == 0) continue;
                if (!col(ports).Split(' ').Contains("445")) continue;
                if (col(type) == "this PC") continue;
                res.Add(new NetHost { Ip = col(ip), Name = ShortName(col(name)), Label = col(label), From = "corbolip" });
            }
            return res;
        }

        // "PcLavoro.home" -> "PcLavoro" (\\PcLavoro si raggiunge anche senza il dominio del router); gli IP restano interi
        public static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            IPAddress a;
            if (IPAddress.TryParse(name, out a)) return name;
            int dot = name.IndexOf('.');
            return dot > 0 ? name.Substring(0, dot) : name;
        }

        // Elenco dei recenti con un PC aggiunto in cima (senza doppioni, al massimo MaxRecent)
        public static List<string> AddRecent(IEnumerable<string> list, string server)
        {
            var res = new List<string> { server };
            res.AddRange(list.Where(s => s.Length > 0 && !Files.Same(s, server)));
            return res.Take(MaxRecent).ToList();
        }

        // ---------- cartelle condivise ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHARE_INFO_1 { public string netname; public uint type; public string remark; }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        static extern int NetShareEnum(string server, int level, out IntPtr buf, int prefmaxlen, out int read, out int total, ref int resume);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr buf);

        // Le cartelle condivise di \\PC come voci del pannello; NetAuthException se serve un utente, IOException per gli altri errori
        public static List<Entry> Shares(string server)
        {
            server = server.TrimEnd('\\');
            IntPtr buf;
            int read, total, resume = 0;
            int rc = NetShareEnum(server, 1, out buf, -1, out read, out total, ref resume);
            if (rc == 5 || IsAuthError(rc))
                throw new NetAuthException(L.F("{0} chiede di accedere con un utente e una password.", "{0} asks you to sign in with a user and password.", server));
            if (rc != 0 && rc != 234)
                throw new IOException(rc == 53 || rc == 2114 || rc == 51
                    ? L.F("{0} non risponde: è acceso, sulla stessa rete e con la condivisione file attiva?", "{0} does not answer: is it on, on the same network and with file sharing turned on?", server)
                    : new Win32Exception(rc).Message);
            var list = new List<Entry>();
            try
            {
                int size = Marshal.SizeOf(typeof(SHARE_INFO_1));
                for (int i = 0; i < read; i++)
                {
                    var si = (SHARE_INFO_1)Marshal.PtrToStructure(buf + i * size, typeof(SHARE_INFO_1));
                    if (!ShowShare(si.netname, si.type)) continue;
                    list.Add(new Entry { Kind = EntryKind.Dir, Name = si.netname, Path = server + "\\" + si.netname, Extra = si.remark ?? "" });
                }
            }
            finally { if (buf != IntPtr.Zero) NetApiBufferFree(buf); }
            return list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // ---------- accesso con utente e password ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NETRESOURCE
        {
            public int scope, type, displayType, usage;
            public string localName, remoteName, comment, provider;
        }

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetAddConnection3(IntPtr owner, ref NETRESOURCE res, string password, string user, int flags);

        const int CONNECT_INTERACTIVE = 0x8, CONNECT_PROMPT = 0x10;

        // Mostra la finestra di Windows per utente e password e collega \\PC (IPC$: vale per tutte le sue cartelle).
        // null = fatto; "" = annullato; altrimenti il messaggio d'errore.
        public static string SignIn(IWin32Window owner, string server)
        {
            server = ServerOf(server) ?? server;
            var res = new NETRESOURCE { type = 0, remoteName = server + @"\IPC$" };
            int rc = WNetAddConnection3(owner != null ? owner.Handle : IntPtr.Zero, ref res, null, null, CONNECT_INTERACTIVE | CONNECT_PROMPT);
            if (rc == 0) return null;
            if (rc == 1223) return "";   // annullato
            if (rc == 1219)
                return L.F("Windows è già collegato a {0} con un altro utente. Chiudi le finestre aperte su quel PC (anche in Esplora file) e riprova, oppure riavvia la sessione.",
                           "Windows is already connected to {0} with another user. Close the windows open on that PC (in File Explorer too) and try again, or sign out and back in.", server);
            return new Win32Exception(rc).Message;
        }

        // ---------- PC da mostrare ----------

        public static event Action Changed;
        static List<NetHost> found = new List<NetHost>();
        static volatile bool searching;
        public static string LastError = "";
        public static bool Searching { get { return searching; } }

        public static List<string> Recent
        {
            get { return Settings.Get("net.recent", "").Split('|').Where(x => x.Length > 0).ToList(); }
            set { Settings.Set("net.recent", string.Join("|", value)); Settings.Save(); }
        }

        public static void Remember(string path)
        {
            string s = ServerOf(path);
            if (s == null) return;
            var cur = Recent;
            if (cur.Count > 0 && Files.Same(cur[0], s)) return;
            Recent = AddRecent(cur, s);
            if (Changed != null) Changed();
        }

        public static void Forget(string server)
        {
            Recent = Recent.Where(s => !Files.Same(s, server)).ToList();
            if (Changed != null) Changed();
        }

        // Tutti i PC da mostrare: prima i recenti, poi quelli trovati (senza doppioni per nome o IP)
        public static List<NetHost> Hosts()
        {
            var res = Recent.Select(s => new NetHost { Name = s.Substring(2), From = "recent" }).ToList();
            List<NetHost> f;
            lock (found) f = found.ToList();
            foreach (var h in f)
            {
                var same = res.FirstOrDefault(r => Files.Same(r.Path, @"\\" + h.Name) || Files.Same(r.Path, @"\\" + h.Ip));
                if (same != null) { if (same.Label.Length == 0) same.Label = h.Label; if (same.Ip.Length == 0) same.Ip = h.Ip; continue; }
                res.Add(h);
            }
            return res;
        }

        public static bool CorbolIpInstalled { get { return Corbol.Link.FindExe("CorbolIp") != null; } }

        // Cerca i PC in background: da CorbolIp (solo se è aperta, oppure avviandola se launch) e dall'elenco di Windows
        public static void Search(bool launch)
        {
            if (searching) return;
            searching = true;
            if (Changed != null) Changed();
            Task.Factory.StartNew(() =>
            {
                var list = new List<NetHost>();
                string err = "";
                try
                {
                    if (launch || Corbol.Link.IsRunning("CorbolIp"))
                        list.AddRange(ParseScan(Corbol.Link.Call("CorbolIp", "scan", null, 60000, launch)));
                }
                catch (Exception ex) { err = ex.Message; }
                try { foreach (var n in WindowsServers()) if (!list.Any(h => Files.Same(h.Name, n))) list.Add(new NetHost { Name = n, From = "windows" }); }
                catch { }
                lock (found) found = list;
                LastError = err;
                searching = false;
                if (Changed != null) Changed();
            });
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SERVER_INFO_100 { public int platform; public string name; }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        static extern int NetServerEnum(string server, int level, out IntPtr buf, int prefmaxlen, out int read, out int total, uint type, string domain, IntPtr resume);

        // I PC che Windows conosce già (servizio Browser di una volta: sulle reti di oggi spesso non risponde)
        static List<string> WindowsServers()
        {
            // può restare appeso a lungo: al massimo 5 secondi, poi si lascia perdere
            var t = Task.Factory.StartNew(() => ReadServers());
            return t.Wait(5000) ? t.Result : new List<string>();
        }

        static List<string> ReadServers()
        {
            var res = new List<string>();
            IntPtr buf;
            int read, total;
            if (NetServerEnum(null, 100, out buf, -1, out read, out total, 0x3 /* workstation | server */, null, IntPtr.Zero) != 0) return res;
            try
            {
                int size = Marshal.SizeOf(typeof(SERVER_INFO_100));
                for (int i = 0; i < read; i++)
                {
                    var si = (SERVER_INFO_100)Marshal.PtrToStructure(buf + i * size, typeof(SERVER_INFO_100));
                    if (!string.IsNullOrEmpty(si.name) && !Files.Same(si.name, Environment.MachineName)) res.Add(si.name);
                }
            }
            finally { if (buf != IntPtr.Zero) NetApiBufferFree(buf); }
            return res;
        }
    }
}
