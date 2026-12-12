// Voci dei pannelli (file, cartelle, unità), lettura delle cartelle, ricerca e operazioni sui file con "annulla".
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CorbolFile
{
    enum EntryKind { File, Dir, Drive, Up }

    class Entry
    {
        public EntryKind Kind;
        public string Path, Name;
        public long Size = -1;            // file: dimensione; cartella: -1 finché non si calcola; unità: spazio totale
        public long Free = -1;            // unità: spazio libero
        public DateTime Modified, Created;
        public FileAttributes Attr;
        public string Extra;              // unità: tipo ed etichetta
        public bool InSearch;             // risultato di una ricerca: si mostra anche la cartella
        public int Icon = -2;             // -2 = non ancora chiesta alla shell
        public double Rank;               // ricerca per significato: quanto è vicino alla domanda
        public string Snippet;            // ricerca per significato: il pezzo di testo che corrisponde
        string ext;

        public bool IsDir { get { return Kind != EntryKind.File; } }
        public bool Hidden { get { return (Attr & (FileAttributes.Hidden | FileAttributes.System)) != 0; } }
        public string Ext { get { return ext ?? (ext = Kind == EntryKind.File ? System.IO.Path.GetExtension(Name).ToLowerInvariant() : ""); } }
        public string Folder { get { return Kind == EntryKind.Drive ? "" : System.IO.Path.GetDirectoryName(Path) ?? ""; } }

        public static Entry From(FileSystemInfo fi)
        {
            var e = new Entry { Path = fi.FullName, Name = fi.Name };
            try { e.Attr = fi.Attributes; e.Modified = fi.LastWriteTime; e.Created = fi.CreationTime; } catch { }
            var f = fi as FileInfo;
            if (f != null) { e.Kind = EntryKind.File; try { e.Size = f.Length; } catch { } }
            else e.Kind = EntryKind.Dir;
            return e;
        }

        public static Entry FromPath(string path)
        {
            try
            {
                if (Directory.Exists(path)) return From(new DirectoryInfo(path));
                if (File.Exists(path)) return From(new FileInfo(path));
            }
            catch { }
            return null;
        }
    }

    static class Files
    {
        public const string Computer = "";   // percorso speciale: "Questo PC" (elenco delle unità)

        public static string ComputerName { get { return L.T("Questo PC", "This PC"); } }

        public static List<Entry> Drives()
        {
            var list = new List<Entry>();
            foreach (var d in DriveInfo.GetDrives())
            {
                var e = new Entry { Kind = EntryKind.Drive, Path = d.Name, Name = d.Name.TrimEnd('\\') };
                string type;
                switch (d.DriveType)
                {
                    case DriveType.Removable: type = L.T("Unità rimovibile", "Removable drive"); break;
                    case DriveType.Network: type = L.T("Unità di rete", "Network drive"); break;
                    case DriveType.CDRom: type = L.T("Unità CD/DVD", "CD/DVD drive"); break;
                    default: type = L.T("Disco locale", "Local disk"); break;
                }
                e.Extra = type;
                // un'unità di rete con il server spento blocca ogni accesso per secondi (fino a ~20):
                // non si aspetta mai, si usa l'ultimo stato noto e lo si aggiorna in background
                bool known = true;
                var info = d.DriveType == DriveType.Network ? NetDriveInfo(d, out known) : ReadDrive(d);
                if (info == null && known && d.DriveType == DriveType.Network) e.Extra = type + " · " + L.T("non raggiungibile", "unreachable");
                if (info != null)
                {
                    if (info.Item1.Length > 0) e.Name += "  " + info.Item1;
                    e.Size = info.Item2;
                    e.Free = info.Item3;
                }
                list.Add(e);
            }
            return list;
        }

        static Tuple<string, long, long> ReadDrive(DriveInfo d)
        {
            try { return d.IsReady ? Tuple.Create(d.VolumeLabel, d.TotalSize, d.AvailableFreeSpace) : null; }
            catch { return null; }
        }

        // Quando arriva lo stato di un'unità di rete (pronta o no) diverso da quello mostrato
        public static event Action NetDrivesChanged;
        static readonly Dictionary<string, Tuple<string, long, long>> netInfo = new Dictionary<string, Tuple<string, long, long>>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> netPending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static Tuple<string, long, long> NetDriveInfo(DriveInfo d, out bool have)
        {
            lock (netInfo)
            {
                Tuple<string, long, long> known;
                have = netInfo.TryGetValue(d.Name, out known);
                if (!netPending.Contains(d.Name))
                {
                    netPending.Add(d.Name);
                    Task.Factory.StartNew(() =>
                    {
                        var now = ReadDrive(d);
                        bool changed;
                        lock (netInfo)
                        {
                            Tuple<string, long, long> old;
                            bool had = netInfo.TryGetValue(d.Name, out old);
                            changed = !had || (old == null) != (now == null) || (now != null && !now.Equals(old));
                            netInfo[d.Name] = now;
                            netPending.Remove(d.Name);
                        }
                        if (changed && NetDrivesChanged != null) NetDrivesChanged();
                    });
                }
                return have ? known : null;
            }
        }

        // Esegue f in background aspettando al massimo ms millisecondi (false se non ha finito in tempo)
        public static bool Quick(Func<bool> f, int ms)
        {
            var t = Task.Factory.StartNew(f);
            return t.Wait(ms) && t.Result;
        }

        // Unità di rete o percorso \\server\...: l'accesso può bloccarsi a lungo se il server non risponde
        public static bool IsNetwork(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path.StartsWith(@"\\")) return true;
            try { return path.Length >= 2 && path[1] == ':' && new DriveInfo(path.Substring(0, 1)).DriveType == DriveType.Network; }
            catch { return false; }
        }

        // Directory.Exists che non blocca l'avvio sulle unità di rete irraggiungibili
        public static bool DirExistsQuick(string path, int ms)
        {
            if (!IsNetwork(path)) return Directory.Exists(path);
            return Quick(() => Directory.Exists(path), ms);
        }

        // Contenuto di una cartella (o delle unità); può lanciare eccezioni (accesso negato, cartella sparita...)
        public static List<Entry> List(string dir, bool hidden)
        {
            if (dir == Computer) return Drives();
            if (NetPlaces.IsServer(dir)) return NetPlaces.Shares(dir);   // \\PC: le sue cartelle condivise
            var list = new List<Entry>();
            foreach (var fi in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                var e = Entry.From(fi);
                if (!hidden && e.Hidden) continue;
                list.Add(e);
            }
            return list;
        }

        public static string Parent(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return null;
            if (dir.Length <= 3 && dir.EndsWith(":\\")) return Computer;   // da C:\ si sale a Questo PC
            if (NetPlaces.IsServer(dir)) return Computer;                  // da \\PC si sale a Questo PC
            if (NetPlaces.IsShareRoot(dir)) return NetPlaces.ServerOf(dir); // da \\PC\cartella alle cartelle condivise di \\PC
            try { return Path.GetDirectoryName(dir.TrimEnd('\\')) ?? Computer; }
            catch { return Computer; }
        }

        public static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return Computer;
            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (path == "~") path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            else if (path.StartsWith("~\\") || path.StartsWith("~/")) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path.Substring(2));
            if (path.Length == 2 && path[1] == ':') path += "\\";
            try { path = Path.GetFullPath(path); } catch { }
            if (path.Length > 3) path = path.TrimEnd('\\');
            return path;
        }

        public static bool Same(string a, string b) { return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase); }

        // a è dentro b (o coincide)?
        public static bool IsInside(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            a = a.TrimEnd('\\') + "\\"; b = b.TrimEnd('\\') + "\\";
            return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
        }

        public static bool SameVolume(string a, string b)
        {
            try { return Same(Path.GetPathRoot(a), Path.GetPathRoot(b)); } catch { return false; }
        }

        static readonly char[] Bad = Path.GetInvalidFileNameChars();

        // Messaggio d'errore per un nome non valido, o null
        public static string BadName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return L.T("Il nome è vuoto.", "The name is empty.");
            if (name.IndexOfAny(Bad) >= 0) return L.T("Il nome non può contenere questi caratteri:", "The name cannot contain these characters:") + "  \\ / : * ? \" < > |";
            if (name.EndsWith(".") || name.EndsWith(" ")) return L.T("Il nome non può finire con un punto o uno spazio.", "The name cannot end with a dot or a space.");
            string stem = name.Split('.')[0].ToUpperInvariant();
            if (new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "LPT1", "LPT2", "LPT3" }.Contains(stem))
                return L.F("{0} è un nome riservato da Windows.", "{0} is a name reserved by Windows.", stem);
            return null;
        }

        public static bool Exists(string p) { return File.Exists(p) || Directory.Exists(p); }

        // "foto.jpg" -> "foto (2).jpg" se esiste già
        public static string Unique(string path)
        {
            if (!Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            if (Directory.Exists(path)) { name = Path.GetFileName(path); ext = ""; }
            for (int i = 2; ; i++)
            {
                string p = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!Exists(p)) return p;
            }
        }

        // Dimensione di una cartella (tutti i file dentro), interrompibile; i file non leggibili si saltano
        public static long DirSize(string dir, CancellationToken cancel)
        {
            long total = 0;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0 && !cancel.IsCancellationRequested)
            {
                string d = stack.Pop();
                try
                {
                    foreach (var fi in new DirectoryInfo(d).EnumerateFileSystemInfos())
                    {
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;   // collegamenti: non si seguono
                        var f = fi as FileInfo;
                        if (f != null) total += f.Length; else stack.Push(fi.FullName);
                    }
                }
                catch { }
            }
            return total;
        }

        public static string Hash(string path)
        {
            using (var sha = SHA1.Create())
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
        }

        // Ordinamento come Esplora file: cartelle prima, numeri in ordine naturale ("foto2" prima di "foto10")
        public static int Compare(Entry a, Entry b, int col, bool desc)
        {
            // ".." sempre in cima; confrontato con se stesso deve dare 0, altrimenti l'ordinamento di .NET mescola la lista
            if (a.Kind == EntryKind.Up || b.Kind == EntryKind.Up) return a.Kind == b.Kind ? 0 : a.Kind == EntryKind.Up ? -1 : 1;
            if (a.IsDir != b.IsDir) return a.IsDir ? -1 : 1;
            int r = 0;
            switch (col)
            {
                case 1: r = a.Size.CompareTo(b.Size); break;
                case 2: r = string.Compare(a.Ext, b.Ext, StringComparison.OrdinalIgnoreCase); break;
                case 3: r = a.Modified.CompareTo(b.Modified); break;
                case 4: r = Shell.StrCmpLogicalW(a.Folder, b.Folder); break;
                case 5: r = b.Rank.CompareTo(a.Rank); break;   // il più pertinente per primo
            }
            if (r == 0) r = Shell.StrCmpLogicalW(a.Name, b.Name);
            return desc ? -r : r;
        }

        // Filtro sui nomi: testo semplice (contiene) o caratteri jolly (* ?), più alternative separate da ; o spazio
        public static Func<string, bool> NameMatcher(string pattern)
        {
            pattern = (pattern ?? "").Trim();
            if (pattern.Length == 0) return n => true;
            var parts = pattern.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            var tests = new List<Func<string, bool>>();
            foreach (var p in parts)
            {
                if (p.IndexOfAny(new[] { '*', '?' }) >= 0)
                {
                    var re = new Regex("^" + Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    tests.Add(n => re.IsMatch(n));
                }
                else
                {
                    string q = p;
                    tests.Add(n => n.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0);
                }
            }
            return n => tests.Any(t => t(n));
        }
    }

    // Criteri di ricerca (anche quelli proposti dall'assistente)
    class SearchSpec
    {
        public string Root, Name = "", Contains = "";
        public long MinSize = -1, MaxSize = -1;
        public DateTime After = DateTime.MinValue, Before = DateTime.MaxValue;
        public bool Recursive = true, Hidden, FoldersToo = true, OnlyFolders;
        public int Limit = 5000;
        public string Semantic;           // ricerca per significato: la descrizione del file cercato
        public string SemScope;           // ricerca per significato: solo dentro questa cartella (null = tutto l'indice)
        public string Note;               // avviso da mostrare a ricerca finita (es. "solo parole: modello non scaricato")

        public string Describe()
        {
            if (Semantic != null) return "✨ \"" + Semantic + "\"" + (SemScope != null ? " " + L.T("in", "in") + " " + System.IO.Path.GetFileName(SemScope.TrimEnd('\\')) : "");
            var parts = new List<string>();
            if (Name.Length > 0) parts.Add("\"" + Name + "\"");
            if (Contains.Length > 0) parts.Add(L.T("contiene", "contains") + " \"" + Contains + "\"");
            if (MinSize >= 0) parts.Add("≥ " + Shell.Size(MinSize));
            if (MaxSize >= 0) parts.Add("≤ " + Shell.Size(MaxSize));
            if (After != DateTime.MinValue) parts.Add(L.T("dal", "from") + " " + After.ToShortDateString());
            if (Before != DateTime.MaxValue) parts.Add(L.T("fino al", "until") + " " + Before.ToShortDateString());
            if (OnlyFolders) parts.Add(L.T("solo cartelle", "folders only"));
            return parts.Count == 0 ? L.T("tutto", "everything") : string.Join(", ", parts);
        }

        // Cerca e passa i risultati man mano (a blocchi), dal thread di ricerca
        public void Run(Action<List<Entry>> found, Action<string> folder, CancellationToken cancel)
        {
            if (Semantic != null)
            {
                folder(L.T("tutto l'indice dei file…", "the whole file index…"));
                string note;
                var hits = SemIndex.Query(Semantic, SemScope, 150, cancel, out note);
                Note = note;
                var list = new List<Entry>();
                var nameOk = Files.NameMatcher(Name);
                foreach (var h in hits)
                {
                    var e = Entry.FromPath(h.Path);   // un file sparito dopo l'ultimo aggiornamento dell'indice non si mostra
                    if (e == null || !nameOk(e.Name)) continue;
                    if ((MinSize >= 0 && e.Size < MinSize) || (MaxSize >= 0 && e.Size > MaxSize) || e.Modified < After || e.Modified > Before) continue;
                    e.InSearch = true; e.Rank = h.Score; e.Snippet = h.Snippet;
                    list.Add(e);
                }
                found(list);
                return;
            }
            var match = Files.NameMatcher(Name);
            var batch = new List<Entry>();
            int count = 0;
            DateTime lastFlush = DateTime.Now;
            var stack = new Stack<string>();
            stack.Push(Root);
            while (stack.Count > 0 && !cancel.IsCancellationRequested && count < Limit)
            {
                string d = stack.Pop();
                folder(d);
                List<FileSystemInfo> items;
                try { items = new DirectoryInfo(d).EnumerateFileSystemInfos().ToList(); }
                catch { continue; }
                var subdirs = new List<string>();
                foreach (var fi in items)
                {
                    if (cancel.IsCancellationRequested) break;
                    var e = Entry.From(fi);
                    if (!Hidden && e.Hidden) continue;
                    if (e.IsDir && (e.Attr & FileAttributes.ReparsePoint) == 0) subdirs.Add(e.Path);
                    if (Test(e, match))
                    {
                        e.InSearch = true;
                        batch.Add(e);
                        count++;
                    }
                }
                if (Recursive) for (int i = subdirs.Count - 1; i >= 0; i--) stack.Push(subdirs[i]);
                if (batch.Count > 0 && (batch.Count >= 200 || (DateTime.Now - lastFlush).TotalMilliseconds > 250))
                {
                    found(batch);
                    batch = new List<Entry>();
                    lastFlush = DateTime.Now;
                }
            }
            if (batch.Count > 0) found(batch);
        }

        bool Test(Entry e, Func<string, bool> match)
        {
            if (OnlyFolders && !e.IsDir) return false;
            if (e.IsDir && !FoldersToo && !OnlyFolders) return false;
            if (!match(e.Name)) return false;
            if (!e.IsDir)
            {
                if (MinSize >= 0 && e.Size < MinSize) return false;
                if (MaxSize >= 0 && e.Size > MaxSize) return false;
            }
            else if (MinSize >= 0 || MaxSize >= 0 || Contains.Length > 0) return false;
            if (e.Modified < After || e.Modified > Before) return false;
            if (Contains.Length > 0)
            {
                if (e.Size > 50L * 1024 * 1024 || !Shell.IsTextFile(e.Path)) return false;
                try
                {
                    foreach (var ln in File.ReadLines(e.Path))
                        if (ln.IndexOf(Contains, StringComparison.CurrentCultureIgnoreCase) >= 0) return true;
                }
                catch { }
                return false;
            }
            return true;
        }
    }

    // Registro delle operazioni fatte da CorbolFile, per annullarle (Ctrl+Z). Il Cestino ha il suo "ripristina".
    class UndoStep
    {
        public string Label;
        public readonly List<KeyValuePair<string, string>> Moves = new List<KeyValuePair<string, string>>();   // da -> a (si annulla al contrario)
        public readonly List<string> Created = new List<string>();                                             // si annulla mandando nel Cestino
        public bool Empty { get { return Moves.Count == 0 && Created.Count == 0; } }
    }

    static class Journal
    {
        static readonly List<UndoStep> steps = new List<UndoStep>();
        public static event Action Changed;

        public static void Push(UndoStep s)
        {
            if (s == null || s.Empty) return;
            steps.Add(s);
            if (steps.Count > 50) steps.RemoveAt(0);
            if (Changed != null) Changed();
        }

        public static string NextLabel { get { return steps.Count > 0 ? steps[steps.Count - 1].Label : null; } }

        // Restituisce un messaggio per l'utente
        public static string Undo(IWin32Window owner)
        {
            if (steps.Count == 0) return L.T("Niente da annullare.", "Nothing to undo.");
            var s = steps[steps.Count - 1];
            steps.RemoveAt(steps.Count - 1);
            int ok = 0, fail = 0;
            for (int i = s.Moves.Count - 1; i >= 0; i--)
            {
                string from = s.Moves[i].Value, to = s.Moves[i].Key;
                try
                {
                    if (!Files.Exists(from) || Files.Exists(to)) { fail++; continue; }
                    FileOps.MovePath(from, to);
                    ok++;
                }
                catch { fail++; }
            }
            var del = s.Created.Where(Files.Exists).ToList();
            if (del.Count > 0 && Shell.Recycle(del)) ok += del.Count;
            if (Changed != null) Changed();
            string msg = L.F("Annullato: {0}", "Undone: {0}", s.Label);
            if (fail > 0) msg += " " + L.F("({0} elementi non ripristinati: spostati o cambiati nel frattempo)", "({0} items not restored: moved or changed in the meantime)", fail);
            return msg;
        }
    }

    static class FileOps
    {
        // Sposta o rinomina un file o una cartella (anche su un'altra unità)
        public static void MovePath(string from, string to)
        {
            string dir = Path.GetDirectoryName(to);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(from)) { File.Move(from, to); return; }
            if (Files.SameVolume(from, to))
            {
                // cambio solo di maiuscole: Windows vuole un passaggio intermedio
                if (Files.Same(from, to)) { string tmp = from + ".~cf"; Directory.Move(from, tmp); Directory.Move(tmp, to); }
                else Directory.Move(from, to);
                return;
            }
            CopyDir(from, to);
            Directory.Delete(from, true);
        }

        public static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
            foreach (var d in Directory.GetDirectories(from))
            {
                if ((new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) continue;
                CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
            }
        }

        public static void CopyPath(string from, string to)
        {
            string dir = Path.GetDirectoryName(to);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(from)) File.Copy(from, to);
            else CopyDir(from, to);
        }

        // Rinomina con il registro per annullare; null = fatto, altrimenti il messaggio d'errore
        public static string Rename(string path, string newName)
        {
            string bad = Files.BadName(newName);
            if (bad != null) return bad;
            string to = Path.Combine(Path.GetDirectoryName(path.TrimEnd('\\')), newName);
            if (to == path) return null;
            if (Files.Exists(to) && !Files.Same(to, path)) return L.F("Esiste già un elemento chiamato «{0}».", "An item named \"{0}\" already exists.", newName);
            try
            {
                MovePath(path, to);
                var s = new UndoStep { Label = L.F("rinomina «{0}»", "rename \"{0}\"", newName) };
                s.Moves.Add(new KeyValuePair<string, string>(path, to));
                Journal.Push(s);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // Sistemi da non toccare con le operazioni proposte dall'assistente
        public static bool Protected(string path)
        {
            string p = Files.Normalize(path);
            if (p.Length <= 3) return true;   // radice di un'unità
            foreach (var sf in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                                       Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.System })
            {
                string d = Environment.GetFolderPath(sf);
                if (d.Length > 0 && Files.IsInside(p, d)) return true;
            }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (Files.Same(p, home)) return true;
            // AppData no (impostazioni dei programmi), tranne la cartella dei file temporanei
            string temp = Files.Normalize(Path.GetTempPath());
            if (Files.IsInside(p, temp) && !Files.Same(p, temp)) return false;
            if (Files.IsInside(p, Path.Combine(home, "AppData"))) return true;
            return false;
        }

        // Crea uno zip con i percorsi dati (file e cartelle); restituisce il percorso dello zip
        public static string Zip(IList<string> paths, string zipPath, CancellationToken cancel)
        {
            using (var fs = new FileStream(zipPath, FileMode.CreateNew))
            using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach (var p in paths)
                {
                    if (cancel.IsCancellationRequested) break;
                    if (File.Exists(p)) AddFile(zip, p, Path.GetFileName(p));
                    else if (Directory.Exists(p))
                    {
                        string baseDir = Path.GetDirectoryName(p.TrimEnd('\\'));
                        foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                        {
                            if (cancel.IsCancellationRequested) break;
                            AddFile(zip, f, f.Substring(baseDir.Length).TrimStart('\\').Replace('\\', '/'));
                        }
                    }
                }
            }
            if (cancel.IsCancellationRequested) { try { File.Delete(zipPath); } catch { } }
            return zipPath;
        }

        static void AddFile(System.IO.Compression.ZipArchive zip, string file, string name)
        {
            var en = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal);
            try { en.LastWriteTime = File.GetLastWriteTime(file); } catch { }
            using (var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var dst = en.Open()) src.CopyTo(dst);
        }

        // Estrae uno zip in una cartella nuova accanto; controlla che nessun file esca dalla cartella (zip slip)
        public static string Unzip(string zipPath, CancellationToken cancel)
        {
            string target = Files.Unique(Path.Combine(Path.GetDirectoryName(zipPath), Path.GetFileNameWithoutExtension(zipPath)));
            string root = Path.GetFullPath(target) + "\\";
            using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
            {
                foreach (var en in zip.Entries)
                {
                    if (cancel.IsCancellationRequested) break;
                    string dest = Path.GetFullPath(Path.Combine(target, en.FullName.Replace('/', '\\')));
                    if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    if (en.FullName.EndsWith("/")) { Directory.CreateDirectory(dest); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var src = en.Open())
                    using (var dst = File.Create(dest)) src.CopyTo(dst);
                    try { File.SetLastWriteTime(dest, en.LastWriteTime.DateTime); } catch { }
                }
            }
            return target;
        }
    }
}
