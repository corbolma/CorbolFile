// Ricerca per significato: "la fattura della caldaia" trova scan_0042.pdf anche se il nome non dice niente.
//   - Un indice in background legge il testo dei file nelle cartelle scelte (Desktop, Documenti, Download, Immagini…):
//     file di testo direttamente, PDF/Word/Excel/PowerPoint/ODT/RTF/email con i filtri di Windows (IFilter, gli stessi
//     di Windows Search), immagini e PDF scansionati con l'OCR integrato in Windows.
//   - Ogni file diventa uno o due vettori (embeddings) calcolati da Qwen3-Embedding 0.6B con llama-server, sul PC.
//     Anche il nome e la cartella entrano nel vettore: "il video del matrimonio" trova matrimonio_2019.mp4.
//   - La domanda diventa un vettore e si confronta con tutti (prodotto scalare), più un piccolo premio per le parole
//     che compaiono davvero nel testo o nel nome.
//   - Tutto resta sul computer: indice in %LOCALAPPDATA%\CorbolFile\index, niente rete tranne il download del modello.
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5). Le API di Windows (OCR, PDF) si usano tramite i
// metadati WinRT di C:\Windows\System32\WinMetadata, aspettando le operazioni asincrone a mano (vedi WinRt).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Corbol;

namespace CorbolFile
{
    // ---------------------------------------------------------------------------------------------
    // Operazioni asincrone di WinRT senza System.Runtime.WindowsRuntime (AsTask): si controlla lo stato finché finiscono
    static class WinRt
    {
        public static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op, int timeoutMs)
        {
            WaitInfo(op, timeoutMs);
            return op.GetResults();
        }

        public static void Wait(Windows.Foundation.IAsyncAction op, int timeoutMs)
        {
            WaitInfo(op, timeoutMs);
            op.GetResults();
        }

        static void WaitInfo(Windows.Foundation.IAsyncInfo op, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            int sleep = 0;
            while (op.Status == Windows.Foundation.AsyncStatus.Started)
            {
                if (sw.ElapsedMilliseconds > timeoutMs) { try { op.Cancel(); } catch { } throw new TimeoutException(); }
                Thread.Sleep(sleep);
                if (sleep < 10) sleep++;
            }
            if (op.Status == Windows.Foundation.AsyncStatus.Error) throw op.ErrorCode ?? new Exception("WinRT error");
            if (op.Status == Windows.Foundation.AsyncStatus.Canceled) throw new OperationCanceledException();
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Testo di un file: testo semplice, filtri di Windows (IFilter) o OCR
    static class TextExtract
    {
        public const int MaxChars = 3000;   // quanto testo si tiene per file (i vettori usano i primi ~2000 caratteri)

        static readonly HashSet<string> TextExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".markdown", ".csv", ".tsv", ".log", ".json", ".xml", ".ini", ".cfg", ".conf", ".yaml", ".yml", ".toml",
            ".cs", ".py", ".js", ".ts", ".java", ".c", ".cpp", ".h", ".hpp", ".go", ".rs", ".php", ".rb", ".sql", ".bat", ".cmd", ".ps1", ".sh",
            ".srt", ".vtt", ".tex", ".nfo", ".reg", ".css", ".scss", ".vb", ".lua", ".kt", ".swift"
        };
        static readonly HashSet<string> FilterExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".docx", ".doc", ".docm", ".dotx", ".xlsx", ".xls", ".xlsm", ".pptx", ".ppt", ".pptm", ".odt", ".ods", ".odp",
            ".rtf", ".msg", ".eml", ".htm", ".html", ".mht", ".mhtml", ".xps", ".vsdx", ".one"
        };
        static readonly HashSet<string> ImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".jfif"
        };

        public static bool IsDocument(string ext) { return TextExts.Contains(ext) || FilterExts.Contains(ext); }
        public static bool IsImage(string ext) { return ImageExts.Contains(ext); }

        // Testo del file (al massimo MaxChars caratteri, spazi compattati) o "" se non ne ha. ocrUsed: si è provato l'OCR.
        public static string Read(string path, long size, bool ocr, out bool ocrUsed)
        {
            ocrUsed = false;
            string ext = Path.GetExtension(path);
            string text = "";
            if (TextExts.Contains(ext))
            {
                if (size <= 20L << 20 && Shell.IsTextFile(path)) text = Shell.ReadTextStart(path, MaxChars * 3);
            }
            else if (FilterExts.Contains(ext))
            {
                if (size <= 200L << 20) text = Filter(path, MaxChars) ?? "";
                // PDF fatto di sole immagini (una scansione): si leggono le prime pagine con l'OCR
                if (ocr && ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase) && Letters(text) < 40)
                {
                    ocrUsed = true;
                    string o = OcrPdf(path, 3);
                    if (Letters(o) > Letters(text)) text = o;
                }
            }
            else if (ImageExts.Contains(ext) && ocr && size >= 8 * 1024 && size <= 60L << 20)
            {
                ocrUsed = true;
                text = OcrImage(path);
            }
            return Clean(text);
        }

        static int Letters(string s)
        {
            int n = 0;
            if (s != null) foreach (char c in s) if (char.IsLetter(c)) n++;
            return n;
        }

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(Math.Min(s.Length, MaxChars));
            bool space = false;
            foreach (char c in s)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c) || c == '\uFFFD') { space = sb.Length > 0; continue; }
                if (space) { sb.Append(' '); space = false; }
                sb.Append(c);
                if (sb.Length >= MaxChars) break;
            }
            return sb.ToString();
        }

        // ---- IFilter (query.dll): lo stesso meccanismo con cui Windows Search legge PDF, Office, email… ----

        [ComImport, Guid("89BCB740-6119-101A-BCB7-00DD010655AF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFilter
        {
            [PreserveSig] int Init(uint grfFlags, uint cAttributes, IntPtr aAttributes, out uint pdwFlags);
            [PreserveSig] int GetChunk(out STAT_CHUNK pStat);
            [PreserveSig] int GetText(ref uint pcwcBuffer, [Out, MarshalAs(UnmanagedType.LPArray)] char[] awcBuffer);
            [PreserveSig] int GetValue(out IntPtr ppPropValue);
            [PreserveSig] int BindRegion(FILTERREGION origPos, ref Guid riid, out IntPtr ppunk);
        }
        [StructLayout(LayoutKind.Sequential)] struct PROPSPEC { public uint ulKind; public IntPtr propid; }
        [StructLayout(LayoutKind.Sequential)] struct FULLPROPSPEC { public Guid guidPropSet; public PROPSPEC psProperty; }
        [StructLayout(LayoutKind.Sequential)]
        struct STAT_CHUNK
        {
            public uint idChunk;
            public int breakType;
            public int flags;
            public uint locale;
            public FULLPROPSPEC attribute;
            public uint idChunkSource, cwcStartSource, cwcLenSource;
        }
        [StructLayout(LayoutKind.Sequential)] struct FILTERREGION { public uint idChunk, cwcStart, cwcExtent; }

        [DllImport("query.dll", CharSet = CharSet.Unicode)] static extern int LoadIFilter(string pwcsPath, IntPtr pUnkOuter, out IntPtr ppIUnk);

        const int FILTER_E_END_OF_CHUNKS = unchecked((int)0x80041700), FILTER_E_NO_MORE_TEXT = unchecked((int)0x80041701),
                  FILTER_E_NO_TEXT = unchecked((int)0x80041705), FILTER_E_EMBEDDING_UNAVAILABLE = unchecked((int)0x80041707),
                  FILTER_E_LINK_UNAVAILABLE = unchecked((int)0x80041708), FILTER_S_LAST_TEXT = 0x00041709;
        const int CHUNK_TEXT = 1;
        // CANON_PARAGRAPHS | HARD_LINE_BREAKS | CANON_HYPHENS | CANON_SPACES | APPLY_INDEX_ATTRIBUTES
        const uint InitFlags = 0x1 | 0x2 | 0x4 | 0x8 | 0x10;

        [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInitializeWithStream { [PreserveSig] int Initialize(System.Runtime.InteropServices.ComTypes.IStream pstream, uint grfMode); }
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateStreamOnFileEx(string pszFile, uint grfMode, uint dwAttributes, bool fCreate, IntPtr pstmTemplate, out System.Runtime.InteropServices.ComTypes.IStream ppstm);

        // Filtro registrato per l'estensione (HKCR\.ext\PersistentHandler → filtro IFilter), o null
        static readonly Dictionary<string, Guid?> filterClsid = new Dictionary<string, Guid?>(StringComparer.OrdinalIgnoreCase);
        static Guid? FilterClsid(string ext)
        {
            lock (filterClsid)
            {
                Guid? g;
                if (filterClsid.TryGetValue(ext, out g)) return g;
                g = null;
                try
                {
                    using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(ext + "\\PersistentHandler"))
                    {
                        string ph = k != null ? k.GetValue(null) as string : null;
                        if (ph != null)
                            using (var f = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("CLSID\\" + ph + "\\PersistentAddinsRegistered\\{89BCB740-6119-101A-BCB7-00DD010655AF}"))
                            {
                                string c = f != null ? f.GetValue(null) as string : null;
                                Guid v;
                                if (c != null && Guid.TryParse(c, out v)) g = v;
                            }
                    }
                }
                catch { }
                filterClsid[ext] = g;
                return g;
            }
        }

        // Testo con i filtri di Windows. Il modo classico (LoadIFilter) va per Office, RTF, email…; il filtro PDF di Windows
        // vuole invece essere creato dal suo CLSID e ricevere uno stream (IInitializeWithStream).
        public static string Filter(string path, int max)
        {
            IntPtr unk;
            if (LoadIFilter(path, IntPtr.Zero, out unk) == 0 && unk != IntPtr.Zero)
            {
                object o = null;
                try { o = Marshal.GetObjectForIUnknown(unk); return ReadFilter((IFilter)o, max); }
                catch { return null; }
                finally
                {
                    if (o != null) try { Marshal.ReleaseComObject(o); } catch { }
                    Marshal.Release(unk);
                }
            }
            var clsid = FilterClsid(Path.GetExtension(path));
            if (clsid == null) return null;
            object fo = null;
            System.Runtime.InteropServices.ComTypes.IStream st = null;
            try
            {
                fo = Activator.CreateInstance(Type.GetTypeFromCLSID(clsid.Value));
                var iws = fo as IInitializeWithStream;
                if (iws != null)
                {
                    if (SHCreateStreamOnFileEx(path, 0x20 /* STGM_READ | STGM_SHARE_DENY_WRITE */, 0, false, IntPtr.Zero, out st) != 0 || st == null) return null;
                    if (iws.Initialize(st, 0) < 0) return null;
                }
                else
                {
                    var pf = fo as System.Runtime.InteropServices.ComTypes.IPersistFile;
                    if (pf == null) return null;
                    pf.Load(path, 0);
                }
                var f = fo as IFilter;
                return f == null ? null : ReadFilter(f, max);
            }
            catch { return null; }
            finally
            {
                if (st != null) try { Marshal.ReleaseComObject(st); } catch { }
                if (fo != null) try { Marshal.ReleaseComObject(fo); } catch { }
            }
        }

        static string ReadFilter(IFilter f, int max)
        {
            {
                uint fl;
                if (f.Init(InitFlags, 0, IntPtr.Zero, out fl) < 0) return null;
                var sb = new StringBuilder();
                var buf = new char[4096];
                for (int chunks = 0; sb.Length < max && chunks < 100000; chunks++)
                {
                    STAT_CHUNK st;
                    int r = f.GetChunk(out st);
                    if (r == FILTER_E_EMBEDDING_UNAVAILABLE || r == FILTER_E_LINK_UNAVAILABLE) continue;
                    if (r < 0) break;   // FILTER_E_END_OF_CHUNKS o errore
                    if ((st.flags & CHUNK_TEXT) == 0) continue;
                    if (sb.Length > 0) sb.Append(' ');
                    while (sb.Length < max)
                    {
                        uint n = (uint)buf.Length;
                        int t = f.GetText(ref n, buf);
                        if (t < 0) break;   // FILTER_E_NO_MORE_TEXT, FILTER_E_NO_TEXT o errore
                        int k = (int)Math.Min(n, (uint)buf.Length);
                        while (k > 0 && buf[k - 1] == '\0') k--;
                        sb.Append(buf, 0, k);
                        if (t == FILTER_S_LAST_TEXT) break;
                    }
                }
                return sb.ToString();
            }
        }

        // ---- OCR di Windows (Windows.Media.Ocr): offline, nelle lingue installate in Windows ----

        static readonly object ocrGate = new object();
        static Windows.Media.Ocr.OcrEngine engine;
        static bool engineTried;

        static Windows.Media.Ocr.OcrEngine Engine()
        {
            lock (ocrGate)
            {
                if (!engineTried)
                {
                    engineTried = true;
                    try { engine = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages(); } catch { engine = null; }
                }
                return engine;
            }
        }

        public static bool OcrAvailable { get { return Engine() != null; } }

        public static string OcrImage(string path)
        {
            if (Engine() == null) return "";
            try
            {
                var file = WinRt.Wait(Windows.Storage.StorageFile.GetFileFromPathAsync(path), 15000);
                using (var st = WinRt.Wait(file.OpenAsync(Windows.Storage.FileAccessMode.Read), 15000)) return OcrStream(st);
            }
            catch { return ""; }
        }

        static string OcrPdf(string path, int pages)
        {
            if (Engine() == null) return "";
            var sb = new StringBuilder();
            try
            {
                var file = WinRt.Wait(Windows.Storage.StorageFile.GetFileFromPathAsync(path), 15000);
                var doc = WinRt.Wait(Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file), 30000);
                for (uint i = 0; i < Math.Min(doc.PageCount, (uint)pages) && sb.Length < MaxChars; i++)
                {
                    using (var page = doc.GetPage(i))
                    using (var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream())
                    {
                        var opt = new Windows.Data.Pdf.PdfPageRenderOptions();
                        opt.DestinationWidth = 1700;   // circa 200 dpi per un A4: abbastanza per l'OCR
                        WinRt.Wait(page.RenderToStreamAsync(ms, opt), 60000);
                        ms.Seek(0);
                        sb.Append(OcrStream(ms)).Append(' ');
                    }
                }
            }
            catch { }   // PDF protetto da password, danneggiato…
            return sb.ToString();
        }

        static string OcrStream(Windows.Storage.Streams.IRandomAccessStream st)
        {
            var eng = Engine();
            var dec = WinRt.Wait(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(st), 15000);
            uint w = dec.PixelWidth, h = dec.PixelHeight;
            if (w < 64 || h < 64) return "";
            double max = Math.Min(2600, Windows.Media.Ocr.OcrEngine.MaxImageDimension);
            double k = Math.Min(1.0, max / Math.Max(w, h));
            var tr = new Windows.Graphics.Imaging.BitmapTransform
            {
                ScaledWidth = Math.Max(1u, (uint)(w * k)), ScaledHeight = Math.Max(1u, (uint)(h * k)),
                InterpolationMode = Windows.Graphics.Imaging.BitmapInterpolationMode.Fant
            };
            using (var bmp = WinRt.Wait(dec.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
                                                                  tr, Windows.Graphics.Imaging.ExifOrientationMode.RespectExifOrientation,
                                                                  Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage), 30000))
            {
                Windows.Media.Ocr.OcrResult r;
                lock (ocrGate) r = WinRt.Wait(eng.RecognizeAsync(bmp), 60000);
                var sb = new StringBuilder();
                foreach (var line in r.Lines) sb.Append(line.Text).Append(' ');
                return sb.ToString();
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Il lettore dei file gira in un processo a parte ("CorbolFile.exe /textworker"), come SearchFilterHost di Windows Search:
    // un filtro di Windows che va in crash su un file rovinato (succede, per esempio Office su un .docx malformato) chiude
    // solo lui, non CorbolFile. Se cade o si blocca, si riavvia e il file si segna come illeggibile.
    class TextWorker
    {
        public const string Arg = "/textworker";
        public static readonly TextWorker Instance = new TextWorker();
        readonly object gate = new object();
        Process proc;

        // Lato lettore: righe "percorso in base64 \t dimensione \t ocr 0/1" su stdin, risposte "OK|ERR \t testo in base64 \t ocr usato 0/1"
        public static void Serve()
        {
            var t = new Thread(() =>
            {
                var input = new StreamReader(Console.OpenStandardInput(), Encoding.ASCII);
                var output = new StreamWriter(Console.OpenStandardOutput(), Encoding.ASCII) { AutoFlush = true };
                string line;
                while ((line = input.ReadLine()) != null)
                {
                    string text = "";
                    bool used = false, ok = true;
                    try
                    {
                        var p = line.Split('\t');
                        string path = Encoding.UTF8.GetString(Convert.FromBase64String(p[0]));
                        text = TextExtract.Read(path, long.Parse(p[1], CultureInfo.InvariantCulture), p[2] == "1", out used);
                    }
                    catch { ok = false; }
                    output.WriteLine((ok ? "OK" : "ERR") + "\t" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? "")) + "\t" + (used ? "1" : "0"));
                }
            });
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            t.Join();
        }

        // Lato CorbolFile: testo del file, o null se il lettore non ce l'ha fatta (crash, tempo scaduto, errore)
        public string Read(string path, long size, bool ocr, int timeoutMs, out bool ocrUsed)
        {
            ocrUsed = false;
            lock (gate)
            {
                try
                {
                    if (proc == null || proc.HasExited) StartLocked();
                    proc.StandardInput.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(path)) + "\t" + size.ToString(CultureInfo.InvariantCulture) + "\t" + (ocr ? "1" : "0"));
                    var task = proc.StandardOutput.ReadLineAsync();
                    if (!task.Wait(timeoutMs)) { StopLocked(); return null; }
                    string line = task.Result;
                    if (line == null) { StopLocked(); return null; }
                    var p = line.Split('\t');
                    if (p.Length < 3 || p[0] != "OK") return null;
                    ocrUsed = p[2] == "1";
                    return Encoding.UTF8.GetString(Convert.FromBase64String(p[1]));
                }
                catch { StopLocked(); return null; }
            }
        }

        void StartLocked()
        {
            StopLocked();
            string exe = System.Reflection.Assembly.GetEntryAssembly().Location;
            var psi = new ProcessStartInfo(exe, Arg)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.ASCII
            };
            var p = Process.Start(psi);
            LocalAi.AttachToJob(p);   // se CorbolFile si chiude male, Windows chiude anche il lettore
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            proc = p;
        }

        public void Stop() { lock (gate) StopLocked(); }

        void StopLocked()
        {
            var p = proc;
            proc = null;
            if (p == null) return;
            try { if (!p.HasExited) { p.StandardInput.Close(); if (!p.WaitForExit(2000)) p.Kill(); } } catch { }
            try { if (!p.HasExited) p.Kill(); } catch { }
            try { p.Dispose(); } catch { }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // llama-server con il modello di embeddings: un processo a parte, piccolo (~1 GB di RAM), solo su 127.0.0.1
    class EmbedServer
    {
        public static readonly EmbedServer Instance = new EmbedServer();
        const int IdleMinutes = 3;
        const int ContextTokens = 8192, Slots = 4;   // 4 richieste in parallelo da 2048 token: i blocchi di testo sono più corti

        readonly object gate = new object();
        Process proc;
        int port, busy;
        string key, variant;
        bool gpuFailed;
        DateTime lastUse;
        System.Threading.Timer idleTimer;

        // "Avvio del motore di ricerca…" e simili, null quando non c'è niente da dire; arriva da altri thread
        public event Action<string> StatusChanged;

        public static bool ModelReady
        {
            get { return AiDownloader.ModelPath(AiCatalog.Embedding) != null && AiDownloader.LlamaReady("cpu"); }
        }

        public bool Running { get { lock (gate) return proc != null && !proc.HasExited; } }

        // Vettori normalizzati (lunghezza 1), uno per testo, nello stesso ordine
        public float[][] Embed(IList<string> texts)
        {
            Exception last = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                int p; string k;
                lock (gate) { EnsureRunningLocked(); p = port; k = key; busy++; }
                try { return Post(p, k, texts); }
                catch (Exception ex)
                {
                    last = ex;
                    lock (gate)
                    {
                        // chiuso all'improvviso (a volte il driver della scheda video): si riprova sul processore
                        if (proc == null || proc.HasExited) { if (variant == "vulkan") gpuFailed = true; StopLocked(); }
                        else if (attempt == 0 && !(ex is WebException)) break;
                    }
                }
                finally { lock (gate) { busy--; lastUse = DateTime.Now; } }
            }
            throw last;
        }

        // Avvia il motore in background (per esempio quando si apre la finestra di ricerca), così la domanda è più veloce
        public void WarmUp()
        {
            if (!ModelReady || Running) return;
            ThreadPool.QueueUserWorkItem(delegate { try { lock (gate) EnsureRunningLocked(); } catch { } });
        }

        void EnsureRunningLocked()
        {
            if (proc != null && !proc.HasExited) return;
            StopLocked();
            string model = AiDownloader.ModelPath(AiCatalog.Embedding);
            string v = AiSettings.LocalVariant == "cpu" || gpuFailed || !AiDownloader.LlamaReady("vulkan") ? "cpu" : "vulkan";
            string exe = AiDownloader.ServerExe(v);
            if (model == null || exe == null)
                throw new Exception(L.T("Il modello per la ricerca per significato non è scaricato.", "The model for search by meaning is not downloaded."));
            Status(L.T("Avvio del motore di ricerca…", "Starting the search engine…"));
            port = LocalAi.FreePort();
            key = LocalAi.RandomKey();
            variant = v;
            var a = new StringBuilder();
            a.Append("-m \"").Append(model).Append("\" --embedding --pooling last");
            a.Append(" -c ").Append(ContextTokens).Append(" -np ").Append(Slots).Append(" -b 4096 -ub 4096");
            a.Append(" --host 127.0.0.1 --port ").Append(port).Append(" --api-key ").Append(key);
            a.Append(v == "vulkan" ? " -ngl 999" : " -ngl 0");
            a.Append(" -t ").Append(Math.Max(1, Environment.ProcessorCount / 2));
            var psi = new ProcessStartInfo(exe)
            {
                Arguments = a.ToString(), WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            var p = new Process { StartInfo = psi };
            p.OutputDataReceived += delegate { };
            p.ErrorDataReceived += delegate { };
            p.Start();
            proc = p;
            LocalAi.AttachToJob(p);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            var sw = Stopwatch.StartNew();
            while (!Healthy())
            {
                if (p.HasExited)
                {
                    proc = null;
                    if (v == "vulkan") { gpuFailed = true; EnsureRunningLocked(); return; }
                    Status(null);
                    throw new Exception(L.F("Il motore di ricerca si è chiuso durante l'avvio (codice {0}).", "The search engine closed while starting (code {0}).", p.ExitCode));
                }
                if (sw.ElapsedMilliseconds > 120000) { StopLocked(); throw new Exception(L.T("Il motore di ricerca non è partito in tempo.", "The search engine did not start in time.")); }
                Thread.Sleep(200);
            }
            lastUse = DateTime.Now;
            if (idleTimer == null) idleTimer = new System.Threading.Timer(delegate { StopIfIdle(); }, null, 30000, 30000);
            Status(null);
        }

        bool Healthy()
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/health");
                req.Timeout = 2000;
                req.Proxy = null;
                req.Headers[HttpRequestHeader.Authorization] = "Bearer " + key;
                using (var resp = (HttpWebResponse)req.GetResponse()) return resp.StatusCode == HttpStatusCode.OK;
            }
            catch { return false; }
        }

        static float[][] Post(int port, string key, IList<string> texts)
        {
            var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/v1/embeddings");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Proxy = null;
            req.Timeout = req.ReadWriteTimeout = 15 * 60 * 1000;   // su processore un blocco grande può volerci
            req.Headers[HttpRequestHeader.Authorization] = "Bearer " + key;
            byte[] body = Encoding.UTF8.GetBytes(AiJson.Json.Serialize(new Dictionary<string, object> { { "input", texts.ToArray() }, { "model", "embedding" } }));
            using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            string json;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) json = r.ReadToEnd();
            var data = AiJson.Get(AiJson.Parse(json), "data") as IList;
            if (data == null || data.Count != texts.Count) throw new Exception(L.T("Risposta non valida dal motore di ricerca.", "Invalid answer from the search engine."));
            var res = new float[texts.Count][];
            for (int i = 0; i < data.Count; i++)
            {
                var item = data[i] as IDictionary<string, object>;
                int idx = i;
                object io;
                if (item != null && item.TryGetValue("index", out io) && io != null) idx = Convert.ToInt32(io, CultureInfo.InvariantCulture);
                var arr = item != null ? AiJson.Get(item, "embedding") as IList : null;
                if (arr == null || idx < 0 || idx >= res.Length) throw new Exception(L.T("Risposta non valida dal motore di ricerca.", "Invalid answer from the search engine."));
                var v = new float[arr.Count];
                double norm = 0;
                for (int j = 0; j < v.Length; j++) { v[j] = Convert.ToSingle(arr[j], CultureInfo.InvariantCulture); norm += v[j] * v[j]; }
                norm = Math.Sqrt(norm);
                if (norm > 0) for (int j = 0; j < v.Length; j++) v[j] = (float)(v[j] / norm);
                res[idx] = v;
            }
            return res;
        }

        public void Stop() { lock (gate) StopLocked(); }

        void StopLocked()
        {
            var p = proc;
            proc = null;
            if (p == null) return;
            try { if (!p.HasExited) { p.Kill(); p.WaitForExit(5000); } } catch { }
            try { p.Dispose(); } catch { }
        }

        void StopIfIdle()
        {
            if (!Monitor.TryEnter(gate)) return;
            try { if (proc != null && busy == 0 && DateTime.Now - lastUse > TimeSpan.FromMinutes(IdleMinutes)) StopLocked(); }
            finally { Monitor.Exit(gate); }
        }

        void Status(string s)
        {
            var h = StatusChanged;
            if (h != null) try { h(s); } catch { }
        }
    }

    // ---------------------------------------------------------------------------------------------
    class SemDoc
    {
        public const byte Extracted = 1, Failed = 2, NoEmbed = 4, OcrTried = 8;
        public string Path;
        public long Size, Mtime;
        public byte Flags;
        public string Text = "";       // testo letto dal file (al massimo TextExtract.MaxChars)
        public sbyte[] Vec;            // Chunks vettori da Dim valori, quantizzati a 8 bit; null = non ancora calcolati
        public float[] Scale;          // fattore di ogni vettore quantizzato
        public bool Has(byte f) { return (Flags & f) != 0; }
        public int Chunks { get { return Scale == null ? 0 : Scale.Length; } }
    }

    class SemHit
    {
        public string Path, Snippet;
        public double Score;
    }

    // ---------------------------------------------------------------------------------------------
    // L'indice: in memoria, salvato in %LOCALAPPDATA%\CorbolFile\index\semantic.bin, aggiornato da un thread in background
    static class SemIndex
    {
        const int ChunkChars = 1000, MaxChunks = 2, Batch = 16;
        const string QueryInstruction = "Instruct: Given a description of a file the user is looking for, retrieve the files that match\nQuery: ";

        static readonly Dictionary<string, SemDoc> docs = new Dictionary<string, SemDoc>(StringComparer.OrdinalIgnoreCase);
        static int dim;
        static volatile bool dirty, loaded, stopping, restart;
        static Thread thread;
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static DateTime changedAt = DateTime.MinValue;
        static readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();

        // Stato da mostrare (già tradotto); Changed arriva da altri thread, al massimo ogni mezzo secondo
        public static volatile string Activity = "";
        public static volatile string LastError;
        public static volatile int Pending;
        public static event Action Changed;
        static DateTime lastNotify;

        public static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CorbolFile", "index", "semantic.bin"); }
        }

        // ---- Impostazioni ----

        public static bool Enabled
        {
            get { return Settings.Get("sem.enabled", false); }
            set { Settings.Set("sem.enabled", value); Settings.Save(); Kick(true); }
        }

        public static bool Ocr
        {
            get { return Settings.Get("sem.ocr", true); }
            set { Settings.Set("sem.ocr", value); Settings.Save(); Kick(true); }
        }

        public static List<string> DefaultRoots()
        {
            var l = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Shell.Downloads,
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
            };
            return l.Where(x => !string.IsNullOrEmpty(x)).ToList();
        }

        public static List<string> Roots
        {
            get
            {
                string s = Settings.Get("sem.roots", "");
                var l = s.Length == 0 ? DefaultRoots() : s.Split('|').Where(x => x.Length > 0).ToList();
                // niente cartelle una dentro l'altra (Documenti dentro OneDrive…)
                return l.Where(r => !l.Any(o => !Files.Same(o, r) && Files.IsInside(r, o))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
            set { Settings.Set("sem.roots", string.Join("|", value)); Settings.Save(); Kick(true); }
        }

        // ---- Ciclo di vita ----

        public static void Start()
        {
            if (thread != null) return;
            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "CorbolFile semantic index" };
            thread.Start();
        }

        // Alla chiusura di CorbolFile: ferma il lavoro e salva quel che c'è
        public static void Shutdown()
        {
            stopping = true;
            wake.Set();
            if (thread != null) thread.Join(3000);
            Save();
            TextWorker.Instance.Stop();
            EmbedServer.Instance.Stop();
        }

        // Ricomincia un giro (impostazioni cambiate, modello appena scaricato…)
        public static void Kick(bool reset)
        {
            if (reset) restart = true;
            changedAt = DateTime.MinValue;
            wake.Set();
        }

        static void Notify(bool force)
        {
            if (!force && (DateTime.Now - lastNotify).TotalMilliseconds < 500) return;
            lastNotify = DateTime.Now;
            var h = Changed;
            if (h != null) try { h(); } catch { }
        }

        static void SetActivity(string s, bool force) { Activity = s; Notify(force); }

        public static int Count { get { lock (docs) return docs.Count; } }
        public static int CountWithText { get { lock (docs) return docs.Values.Count(d => d.Text.Length > 0); } }
        public static int CountWithVectors { get { lock (docs) return docs.Values.Count(d => d.Vec != null); } }
        public static bool Loaded { get { return loaded; } }

        public static void Clear()
        {
            lock (docs) { docs.Clear(); dim = 0; }
            try { File.Delete(FilePath); } catch { }
            dirty = false;
            Kick(true);
        }

        static void Loop()
        {
            Load();
            // all'avvio si lascia respirare CorbolFile (e il disco) prima di cominciare
            for (int i = 0; i < 20 && !stopping && !restart; i++) wake.WaitOne(1000);
            while (!stopping)
            {
                restart = false;
                if (Enabled)
                {
                    try { Pass(); LastError = null; }
                    catch (Exception ex) { LastError = ex.Message; }
                    Save();
                }
                else { ClearWatchers(); SetActivity("", true); }
                if (stopping) break;
                // si riparte dopo 30 minuti, o 10 secondi dopo l'ultima modifica nelle cartelle indicizzate
                var until = DateTime.Now.AddMinutes(30);
                while (!stopping && !restart && DateTime.Now < until)
                {
                    wake.WaitOne(5000);
                    if (changedAt != DateTime.MinValue && (DateTime.Now - changedAt).TotalSeconds > 10) { changedAt = DateTime.MinValue; break; }
                }
            }
        }

        // ---- Un giro: elenca i file, toglie quelli spariti, legge e calcola quelli nuovi o cambiati ----

        class Found { public string Path; public long Size, Mtime; public int Prio; }

        static void Pass()
        {
            var roots = Roots.Where(r => !Files.IsNetwork(r) && Directory.Exists(r)).ToList();
            SetupWatchers(roots);
            SetActivity(L.T("Elenco dei file…", "Listing files…"), true);
            var seen = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in roots) Scan(r, seen);
            if (stopping || restart) return;

            bool ocr = Ocr && TextExtract.OcrAvailable;
            bool model = EmbedServer.ModelReady;
            var todo = new List<Found>();
            lock (docs)
            {
                foreach (var k in docs.Keys.Where(k => !seen.ContainsKey(k)).ToList()) { docs.Remove(k); dirty = true; }
                foreach (var f in seen.Values)
                {
                    SemDoc d;
                    if (!docs.TryGetValue(f.Path, out d) || d.Size != f.Size || d.Mtime != f.Mtime) { todo.Add(f); continue; }
                    if (d.Has(SemDoc.Failed)) continue;
                    if (ocr && f.Prio == 1 && !d.Has(SemDoc.OcrTried)) { todo.Add(f); continue; }   // OCR attivato dopo
                    if (model && d.Vec == null && !d.Has(SemDoc.NoEmbed)) todo.Add(f);
                }
            }
            // prima i documenti, poi le immagini (OCR), poi il resto; i più recenti per primi
            todo = todo.OrderBy(f => f.Prio).ThenByDescending(f => f.Mtime).ToList();
            Pending = todo.Count;
            Notify(true);

            var batch = new List<SemDoc>();
            var batchTexts = new List<string>();
            DateTime lastSave = DateTime.Now;
            int done = 0;
            foreach (var f in todo)
            {
                if (stopping || restart) break;
                SetActivity(L.F("Lettura di {0}", "Reading {0}", Path.GetFileName(f.Path)), false);
                var d = ReadDoc(f, ocr);
                var chunks = d.Has(SemDoc.NoEmbed) ? new List<string>() : Chunks(d);
                if (chunks.Count == 0) d.Flags |= SemDoc.NoEmbed;
                if (chunks.Count == 0 || !model) Put(d);
                else
                {
                    batch.Add(d);
                    batchTexts.AddRange(chunks);
                    d.Scale = new float[chunks.Count];   // segnaposto: quanti vettori aspetta
                    if (batchTexts.Count >= Batch && !Flush(batch, batchTexts)) model = false;
                }
                done++;
                Pending = todo.Count - done;
                if ((DateTime.Now - lastSave).TotalMinutes > 2) { Save(); lastSave = DateTime.Now; }
            }
            if (batch.Count > 0) Flush(batch, batchTexts);
            TextWorker.Instance.Stop();   // libera la memoria del lettore (OCR, filtri) fino al prossimo giro
            Pending = 0;
            SetActivity("", true);
        }

        static void Put(SemDoc d)
        {
            lock (docs) docs[d.Path] = d;
            dirty = true;
        }

        // Calcola i vettori del blocco di file; false se il motore non funziona (si continua solo a leggere il testo)
        static bool Flush(List<SemDoc> batch, List<string> texts)
        {
            try
            {
                SetActivity(L.F("Calcolo del significato di {0} file…", "Computing the meaning of {0} files…", batch.Count), false);
                var vecs = EmbedServer.Instance.Embed(texts);
                int i = 0;
                foreach (var d in batch)
                {
                    int n = d.Scale.Length;
                    var vs = vecs.Skip(i).Take(n).ToArray();
                    i += n;
                    Quantize(d, vs);
                    Put(d);
                }
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                foreach (var d in batch) { d.Scale = null; d.Vec = null; Put(d); }   // testo salvato, vettori al prossimo giro
                return false;
            }
            finally { batch.Clear(); texts.Clear(); }
        }

        static void Quantize(SemDoc d, float[][] vs)
        {
            int n = vs.Length, m = vs[0].Length;
            lock (docs)
            {
                if (dim == 0) dim = m;
                else if (dim != m) { foreach (var o in docs.Values) { o.Vec = null; o.Scale = null; } dim = m; }   // modello diverso
            }
            d.Vec = new sbyte[n * m];
            d.Scale = new float[n];
            for (int c = 0; c < n; c++)
            {
                float max = 1e-9f;
                foreach (float x in vs[c]) max = Math.Max(max, Math.Abs(x));
                float s = max / 127f;
                d.Scale[c] = s;
                for (int j = 0; j < m; j++) d.Vec[c * m + j] = (sbyte)Math.Max(-127, Math.Min(127, (int)Math.Round(vs[c][j] / s)));
            }
        }

        // Prio: 0 documenti, 1 immagini, 2 il resto
        static void Scan(string root, Dictionary<string, Found> seen)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0 && !stopping && !restart && seen.Count < 300000)
            {
                string dir = stack.Pop();
                IEnumerable<FileSystemInfo> items;
                try { items = new DirectoryInfo(dir).EnumerateFileSystemInfos().ToList(); }
                catch { continue; }
                foreach (var fi in items)
                {
                    FileAttributes a;
                    try { a = fi.Attributes; } catch { continue; }
                    if ((a & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    string n = fi.Name;
                    if (fi is DirectoryInfo)
                    {
                        if ((a & FileAttributes.ReparsePoint) != 0 || n.StartsWith(".") || SkipDirs.Contains(n)) continue;
                        stack.Push(fi.FullName);
                        continue;
                    }
                    var f = (FileInfo)fi;
                    long size;
                    try { size = f.Length; } catch { continue; }
                    if (size == 0 || n.StartsWith("~$") || SkipExts.Contains(f.Extension)) continue;
                    if ((a & (FileAttributes.Offline | (FileAttributes)0x400000 /* RECALL_ON_DATA_ACCESS: OneDrive solo online */)) != 0) continue;
                    string ext = f.Extension;
                    seen[f.FullName] = new Found
                    {
                        Path = f.FullName, Size = size, Mtime = f.LastWriteTimeUtc.Ticks,
                        Prio = TextExtract.IsDocument(ext) ? 0 : TextExtract.IsImage(ext) ? 1 : 2
                    };
                }
            }
        }

        static readonly HashSet<string> SkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "node_modules", "__pycache__", "$RECYCLE.BIN", "System Volume Information", "AppData", "venv", "bower_components", "packages"
        };
        static readonly HashSet<string> SkipExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".tmp", ".temp", ".part", ".crdownload", ".partial", ".lnk", ".url", ".ini", ".db", ".dll", ".sys", ".pdb", ".obj", ".cache", ".lock"
        };

        // Legge il file con un tempo massimo: un filtro bloccato su un file strano non ferma tutto l'indice
        static SemDoc ReadDoc(Found f, bool ocr)
        {
            var d = new SemDoc { Path = f.Path, Size = f.Size, Mtime = f.Mtime };
            SemDoc old;
            lock (docs) docs.TryGetValue(f.Path, out old);
            if (old != null && old.Size == f.Size && old.Mtime == f.Mtime && old.Has(SemDoc.Extracted) && (!ocr || f.Prio != 1 || old.Has(SemDoc.OcrTried)))
            {
                d.Text = old.Text;   // mancano solo i vettori
                d.Flags = (byte)(old.Flags & ~SemDoc.NoEmbed);
                return d;
            }
            bool ocrUsed;
            string text = TextWorker.Instance.Read(f.Path, f.Size, ocr, 90000, out ocrUsed);
            d.Text = text ?? "";
            d.Flags = (byte)(SemDoc.Extracted | (ocrUsed || (ocr && f.Prio == 1) ? SemDoc.OcrTried : 0) | (text == null ? SemDoc.Failed : 0));
            return d;
        }

        // Testi da trasformare in vettori: nome e cartella sempre in testa, poi il contenuto a blocchi.
        // Un file senza testo e con un nome che non dice niente (IMG_2041.jpg, DSC0001.JPG) non si calcola.
        static List<string> Chunks(SemDoc d)
        {
            var l = new List<string>();
            string name = Path.GetFileName(d.Path);
            string dir = Path.GetDirectoryName(d.Path) ?? "";
            string[] parts = dir.Split('\\');
            string folder = string.Join("\\", parts.Skip(Math.Max(0, parts.Length - 2)));
            string head = "File: " + name + "\nCartella: " + folder + "\n";
            if (d.Text.Length == 0)
            {
                if (Meaningful(Path.GetFileNameWithoutExtension(name))) l.Add(head.TrimEnd());
                return l;
            }
            for (int i = 0; i < MaxChunks && i * ChunkChars < d.Text.Length; i++)
            {
                if (i > 0 && d.Text.Length - i * ChunkChars < 150) break;   // l'ultimo pezzetto non vale un vettore
                l.Add(head + d.Text.Substring(i * ChunkChars, Math.Min(ChunkChars + 100, d.Text.Length - i * ChunkChars)));
            }
            return l;
        }

        static readonly Regex CameraName = new Regex(@"^(img|dsc|dscn|dcim|pxl|mvimg|vid|mov|wp|photo|image|scan|screenshot|schermata|cattura|whatsapp image|signal)[\s_\-]*", RegexOptions.IgnoreCase);

        static bool Meaningful(string s)
        {
            s = CameraName.Replace(s, "");
            return Regex.Matches(s, @"\p{L}{3,}").Count > 0;
        }

        // ---- Salvataggio ----

        static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                using (var fs = File.OpenRead(FilePath))
                using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                using (var r = new BinaryReader(gz, Encoding.UTF8))
                {
                    if (r.ReadString() != "CFSI1") return;
                    int dm = r.ReadInt32(), n = r.ReadInt32();
                    var tmp = new Dictionary<string, SemDoc>(n, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < n; i++)
                    {
                        var d = new SemDoc { Path = r.ReadString(), Size = r.ReadInt64(), Mtime = r.ReadInt64(), Flags = r.ReadByte(), Text = r.ReadString() };
                        int c = r.ReadByte();
                        if (c > 0)
                        {
                            d.Scale = new float[c];
                            for (int j = 0; j < c; j++) d.Scale[j] = r.ReadSingle();
                            var bytes = r.ReadBytes(c * dm);
                            d.Vec = new sbyte[bytes.Length];
                            Buffer.BlockCopy(bytes, 0, d.Vec, 0, bytes.Length);
                        }
                        tmp[d.Path] = d;
                    }
                    lock (docs)
                    {
                        foreach (var kv in tmp) if (!docs.ContainsKey(kv.Key)) docs[kv.Key] = kv.Value;
                        dim = dm;
                    }
                }
            }
            catch { }   // indice rovinato: si ricostruisce
            finally { loaded = true; Notify(true); }
        }

        static readonly object saveGate = new object();

        static void Save()
        {
            if (!dirty) return;
            lock (saveGate)
            {
                SemDoc[] all;
                int dm;
                lock (docs) { all = docs.Values.ToArray(); dm = dim; dirty = false; }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    string tmp = FilePath + ".tmp";
                    using (var fs = File.Create(tmp))
                    using (var gz = new GZipStream(fs, CompressionLevel.Fastest))
                    using (var w = new BinaryWriter(gz, Encoding.UTF8))
                    {
                        w.Write("CFSI1");
                        w.Write(dm);
                        w.Write(all.Length);
                        foreach (var d in all)
                        {
                            w.Write(d.Path); w.Write(d.Size); w.Write(d.Mtime); w.Write(d.Flags); w.Write(d.Text ?? "");
                            bool ok = d.Vec != null && d.Scale != null && dm > 0 && d.Vec.Length == d.Scale.Length * dm;
                            w.Write((byte)(ok ? d.Scale.Length : 0));
                            if (!ok) continue;
                            foreach (var s in d.Scale) w.Write(s);
                            var bytes = new byte[d.Vec.Length];
                            Buffer.BlockCopy(d.Vec, 0, bytes, 0, bytes.Length);
                            w.Write(bytes);
                        }
                    }
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                    else File.Move(tmp, FilePath);
                }
                catch { dirty = true; }
            }
        }

        public static long FileSize { get { try { return new FileInfo(FilePath).Length; } catch { return 0; } } }

        // ---- Cartelle sorvegliate: una modifica fa ripartire il giro dopo 10 secondi di calma ----

        static void SetupWatchers(List<string> roots)
        {
            lock (watchers)
            {
                var have = watchers.Select(w => w.Path).ToList();
                if (have.Count == roots.Count && have.All(h => roots.Any(r => Files.Same(r, h)))) return;
                ClearWatchers();
                foreach (var r in roots)
                {
                    try
                    {
                        var w = new FileSystemWatcher(r) { IncludeSubdirectories = true, InternalBufferSize = 64 * 1024,
                            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                        FileSystemEventHandler h = (s, e) => { if (!e.FullPath.StartsWith(Path.GetDirectoryName(FilePath), StringComparison.OrdinalIgnoreCase)) changedAt = DateTime.Now; };
                        w.Created += h; w.Changed += h; w.Deleted += h;
                        w.Renamed += (s, e) => changedAt = DateTime.Now;
                        w.Error += (s, e) => changedAt = DateTime.Now;
                        w.EnableRaisingEvents = true;
                        watchers.Add(w);
                    }
                    catch { }
                }
            }
        }

        static void ClearWatchers()
        {
            lock (watchers)
            {
                foreach (var w in watchers) try { w.EnableRaisingEvents = false; w.Dispose(); } catch { }
                watchers.Clear();
            }
        }

        // ---- Domanda ----

        static readonly HashSet<string> Stop = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "il", "lo", "la", "gli", "le", "un", "uno", "una", "di", "da", "in", "su", "per", "con", "tra", "fra", "che", "del", "della", "dello",
            "dei", "degli", "delle", "nel", "nella", "nei", "nelle", "sul", "sulla", "alla", "allo", "alle", "agli", "dal", "dalla", "dai", "dove",
            "quale", "quali", "mio", "mia", "miei", "mie", "cerca", "trova", "file", "documento", "documenti", "quel", "quella", "quello", "questo",
            "questa", "anno", "ultimo", "ultima", "the", "and", "for", "with", "from", "that", "this", "my", "find", "where", "which", "about"
        };

        static List<string> Terms(string q)
        {
            var l = new List<string>();
            foreach (Match m in Regex.Matches(q ?? "", @"[\p{L}\p{N}]+"))
            {
                string t = m.Value;
                if (t.Length < 3 || Stop.Contains(t)) continue;
                if (t.Length > 5 && !t.All(char.IsDigit)) t = t.Substring(0, t.Length - 2);   // fattura/fatture, contratto/contratti
                if (!l.Contains(t, StringComparer.OrdinalIgnoreCase)) l.Add(t);
            }
            return l;
        }

        static readonly CompareInfo Cmp = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

        // I file più vicini alla domanda (scope: solo dentro questa cartella, o null). note: avviso da mostrare, o null.
        public static List<SemHit> Query(string q, string scope, int limit, CancellationToken cancel, out string note)
        {
            note = null;
            if (!Enabled)
            {
                note = L.T("La ricerca per significato non è attiva: attivala con ✨ Significato nella barra in alto.", "Search by meaning is off: turn it on with ✨ Meaning in the top bar.");
                return new List<SemHit>();
            }
            float[] qv = null;
            if (EmbedServer.ModelReady)
            {
                try { qv = EmbedServer.Instance.Embed(new[] { QueryInstruction + q })[0]; }
                catch (Exception ex) { note = ex.Message; }
            }
            else note = L.T("Modello non scaricato: cerco solo le parole nel testo dei file.", "Model not downloaded: only words in the files' text are searched.");
            var terms = Terms(q);
            SemDoc[] all;
            int dm;
            lock (docs) { all = docs.Values.ToArray(); dm = dim; }
            if (qv != null && dm != qv.Length) qv = null;
            string prefix = string.IsNullOrEmpty(scope) ? null : scope.TrimEnd('\\') + "\\";
            var scores = new double[all.Length];
            var sems = new double[all.Length];
            var lexes = new double[all.Length];
            Parallel.For(0, all.Length, new ParallelOptions { CancellationToken = cancel }, i =>
            {
                var d = all[i];
                scores[i] = -1;
                if (prefix != null && !d.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return;
                double sem = -1;
                if (qv != null && d.Vec != null && d.Scale != null)
                {
                    for (int c = 0; c < d.Scale.Length; c++)
                    {
                        double dot = 0;
                        int o = c * dm;
                        for (int j = 0; j < dm; j++) dot += qv[j] * d.Vec[o + j];
                        sem = Math.Max(sem, dot * d.Scale[c]);
                    }
                }
                double lex = 0;
                if (terms.Count > 0)
                {
                    string name = Path.GetFileName(d.Path);
                    int hit = 0;
                    foreach (var t in terms) if (Cmp.IndexOf(name, t, Loose) >= 0 || Cmp.IndexOf(d.Text, t, Loose) >= 0) hit++;
                    lex = hit / (double)terms.Count;
                }
                sems[i] = sem;
                lexes[i] = lex;
                scores[i] = qv != null ? (sem >= 0 ? sem + 0.12 * lex : (lex >= 0.99 ? 0.45 : -1)) : lex;
            });
            double best = scores.Length == 0 ? 0 : scores.Max();
            var order = Enumerable.Range(0, all.Length).Where(i =>
            {
                if (scores[i] < 0) return false;
                // soglie provate con Qwen3-Embedding: i file giusti stanno da 0,5 in su, quelli a caso fra 0,3 e 0,45
                // un file senza testo conta solo per il nome: serve più somiglianza (matrimonio_2019.mp4 sta sui 0,57)
                if (qv != null) return (sems[i] >= (all[i].Text.Length > 0 ? 0.46 : 0.52) || lexes[i] >= 0.99) && scores[i] >= best - 0.15;
                return lexes[i] >= 0.5;
            }).OrderByDescending(i => scores[i]).ThenByDescending(i => all[i].Mtime).Take(limit).ToList();
            return order.Select(i => new SemHit { Path = all[i].Path, Score = scores[i], Snippet = Snippet(all[i], terms) }).ToList();
        }

        static string Snippet(SemDoc d, List<string> terms)
        {
            string t = d.Text;
            if (t.Length == 0) return "";
            int pos = -1;
            foreach (var w in terms)
            {
                int p = Cmp.IndexOf(t, w, Loose);
                if (p >= 0 && (pos < 0 || p < pos)) pos = p;
            }
            int start = pos < 0 ? 0 : Math.Max(0, pos - 50);
            if (start > 0) { int sp = t.IndexOf(' ', start); if (sp > 0 && sp < pos) start = sp + 1; }
            int len = Math.Min(180, t.Length - start);
            return (start > 0 ? "…" : "") + t.Substring(start, len) + (start + len < t.Length ? "…" : "");
        }

        // Riga di stato per le finestre
        public static string Describe()
        {
            if (!Enabled) return L.T("La ricerca per significato non è attiva.", "Search by meaning is off.");
            if (!loaded) return L.T("Caricamento dell'indice…", "Loading the index…");
            var sb = new StringBuilder(L.F("{0} file nell'indice", "{0} files in the index", Count.ToString("N0")));
            int p = Pending;
            if (p > 0) sb.Append(" · ").Append(L.F("{0} da analizzare", "{0} to analyse", p.ToString("N0")));
            else if (Activity.Length > 0) sb.Append(" · ").Append(Activity);
            else sb.Append(" · ").Append(L.T("aggiornato", "up to date"));
            if (!EmbedServer.ModelReady) sb.Append("\n").Append(L.T("Modello non scaricato: per ora trova solo le parole, non il significato.", "Model not downloaded: for now only words are found, not meaning."));
            if (LastError != null) sb.Append("\n⚠ ").Append(LastError);
            return sb.ToString();
        }
    }

    // ---------------------------------------------------------------------------------------------
    class SemanticSearchForm : Form
    {
        readonly TextBox query = new TextBox { Font = new Font("Segoe UI", 13f), Dock = DockStyle.Fill };
        readonly CheckBox here = new CheckBox { AutoSize = true };
        readonly Label status = new Label { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(620, 0), Margin = new Padding(0, 6, 0, 0) };
        readonly Button ok = new Button { AutoSize = true, MinimumSize = new Size(100, 32) };
        public string Query, Scope;
        readonly string folder;
        readonly Action onChanged;

        public SemanticSearchForm(string folder, string last)
        {
            this.folder = folder;
            Ui.Setup(this, "✨ " + L.T("Cerca per significato", "Search by meaning"), 660, 360);
            Font = new Font("Segoe UI", 10.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            query.Text = last ?? "";
            here.Text = folder != null ? L.F("Solo in {0}", "Only in {0}", folder) : "";
            here.Visible = folder != null;

            var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(16, 12, 16, 4) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(new Label { Text = L.T("Descrivi il file che cerchi:", "Describe the file you are looking for:"), AutoSize = true, Font = new Font("Segoe UI Semibold", 11f), Margin = new Padding(0, 0, 0, 6) });
            var qHost = new Panel { Height = 36, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 8) };
            qHost.Controls.Add(query);
            g.Controls.Add(qHost);
            g.Controls.Add(new Label
            {
                AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(600, 0), Margin = new Padding(0, 0, 0, 8),
                Text = L.T("Esempi: «la fattura della caldaia», «il contratto d'affitto», «lo scontrino del meccanico», «la foto della lavagna con gli orari».\nCerca nel testo di PDF, Word, Excel e PowerPoint, nelle scansioni e nelle foto (OCR) e nei nomi. Tutto sul PC.",
                           "Examples: \"the boiler invoice\", \"the rental contract\", \"the mechanic's receipt\", \"the photo of the whiteboard with the timetable\".\nSearches the text of PDF, Word, Excel and PowerPoint files, scans and photos (OCR) and names. Everything stays on the PC.")
            });
            g.Controls.Add(here);
            g.Controls.Add(status);

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10) };
            var cancel = new Button { Text = L.T("Annulla", "Cancel"), AutoSize = true, MinimumSize = new Size(100, 32), DialogResult = DialogResult.Cancel };
            var settings = new Button { Text = L.T("Impostazioni indice…", "Index settings…"), AutoSize = true, MinimumSize = new Size(100, 32) };
            settings.Click += delegate { using (var f = new SemanticSettingsForm()) f.ShowDialog(this); UpdateState(); };
            ok.Click += delegate
            {
                if (!SemIndex.Enabled) { using (var f = new SemanticSettingsForm()) f.ShowDialog(this); UpdateState(); return; }
                if (query.Text.Trim().Length == 0) { query.Focus(); return; }
                Query = query.Text.Trim();
                Scope = here.Visible && here.Checked ? folder : null;
                DialogResult = DialogResult.OK;
                Close();
            };
            bottom.Controls.AddRange(new Control[] { cancel, ok, settings });
            settings.Margin = new Padding(3, 3, 60, 3);
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.Add(g);
            Controls.Add(bottom);

            onChanged = () => { try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)UpdateState); } catch { } };
            SemIndex.Changed += onChanged;
            FormClosed += delegate { SemIndex.Changed -= onChanged; };
            Shown += delegate { query.Focus(); query.SelectAll(); EmbedServer.Instance.WarmUp(); };
            UpdateState();
        }

        void UpdateState()
        {
            status.Text = SemIndex.Describe();
            ok.Text = SemIndex.Enabled ? L.T("Cerca", "Search") : L.T("Attiva…", "Turn on…");
        }
    }

    // ---------------------------------------------------------------------------------------------
    class SemanticSettingsForm : Form
    {
        readonly CheckBox chOn = new CheckBox { AutoSize = true }, chOcr = new CheckBox { AutoSize = true };
        readonly ListBox roots = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        readonly Label lbModel = new Label { AutoSize = true, MaximumSize = new Size(600, 0) }, lbStats = new Label { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(600, 0) };
        readonly Button btModel = new Button { AutoSize = true, MinimumSize = new Size(110, 30) };
        readonly ProgressBar bar = new ProgressBar { Width = 600, Height = 14, Visible = false };
        AiDownloader dl;
        readonly Action onChanged;

        public SemanticSettingsForm()
        {
            Ui.Setup(this, "✨ " + L.T("Ricerca per significato", "Search by meaning"), 660, 560);
            Font = new Font("Segoe UI", 10.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;

            var g = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(16, 12, 16, 4) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            chOn.Text = L.T("Attiva l'indice dei file (tutto resta su questo PC)", "Turn on the file index (everything stays on this PC)");
            chOn.Font = new Font("Segoe UI Semibold", 11f);
            chOn.Checked = SemIndex.Enabled;
            chOn.CheckedChanged += delegate { SemIndex.Enabled = chOn.Checked; UpdateState(); };
            g.Controls.Add(chOn);

            g.Controls.Add(new Label { Text = L.T("Cartelle da indicizzare (con le sottocartelle):", "Folders to index (with subfolders):"), AutoSize = true, Margin = new Padding(0, 10, 0, 4) });
            var rHost = new Panel { Height = 130, Dock = DockStyle.Top };
            var rButtons = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 130, FlowDirection = FlowDirection.TopDown };
            var add = new Button { Text = L.T("Aggiungi…", "Add…"), Width = 120, Height = 36 };
            var del = new Button { Text = L.T("Togli", "Remove"), Width = 120, Height = 36 };
            var def = new Button { Text = L.T("Predefinite", "Defaults"), Width = 120, Height = 36 };
            add.Click += delegate
            {
                using (var d = new FolderBrowserDialog { Description = L.T("Cartella da indicizzare", "Folder to index") })
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        if (Files.IsNetwork(d.SelectedPath)) { MessageBox.Show(this, L.T("Le cartelle di rete non si indicizzano: se il server è spento rallenterebbero tutto.", "Network folders are not indexed: if the server is off they would slow everything down."), Text); return; }
                        var l = SemIndex.Roots; l.Add(d.SelectedPath); SemIndex.Roots = l; FillRoots();
                    }
            };
            del.Click += delegate
            {
                if (roots.SelectedItem == null) return;
                var l = SemIndex.Roots.Where(r => !Files.Same(r, (string)roots.SelectedItem)).ToList();
                SemIndex.Roots = l; FillRoots();
            };
            def.Click += delegate { Settings.Set("sem.roots", ""); SemIndex.Roots = SemIndex.DefaultRoots(); FillRoots(); };
            rButtons.Controls.AddRange(new Control[] { add, del, def });
            rHost.Controls.Add(roots);
            rHost.Controls.Add(rButtons);
            g.Controls.Add(rHost);

            chOcr.Text = L.T("Leggi il testo nelle foto e nei PDF scansionati (OCR di Windows)", "Read the text in photos and scanned PDFs (Windows OCR)");
            chOcr.Checked = SemIndex.Ocr;
            chOcr.Enabled = TextExtract.OcrAvailable;
            if (!TextExtract.OcrAvailable) chOcr.Text += " — " + L.T("non disponibile in questo Windows", "not available in this Windows");
            chOcr.CheckedChanged += delegate { SemIndex.Ocr = chOcr.Checked; };
            chOcr.Margin = new Padding(0, 8, 0, 8);
            g.Controls.Add(chOcr);

            g.Controls.Add(lbModel);
            var mRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
            btModel.Click += delegate { ModelButton(); };
            mRow.Controls.Add(btModel);
            g.Controls.Add(mRow);
            g.Controls.Add(bar);
            lbStats.Margin = new Padding(0, 10, 0, 0);
            g.Controls.Add(lbStats);

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10) };
            var close = new Button { Text = L.T("Chiudi", "Close"), AutoSize = true, MinimumSize = new Size(100, 32), DialogResult = DialogResult.Cancel };
            var now = new Button { Text = L.T("Aggiorna ora", "Update now"), AutoSize = true, MinimumSize = new Size(100, 32) };
            var clear = new Button { Text = L.T("Cancella l'indice", "Delete the index"), AutoSize = true, MinimumSize = new Size(100, 32) };
            now.Click += delegate { SemIndex.Kick(true); UpdateState(); };
            clear.Click += delegate
            {
                if (MessageBox.Show(this, L.T("Cancellare l'indice? I file non si toccano; l'indice si ricostruisce da capo se la ricerca resta attiva.", "Delete the index? Files are not touched; the index is rebuilt from scratch if the search stays on."),
                                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) { SemIndex.Clear(); UpdateState(); }
            };
            bottom.Controls.AddRange(new Control[] { close, now, clear });
            CancelButton = close;
            Controls.Add(g);
            Controls.Add(bottom);

            onChanged = () => { try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)UpdateState); } catch { } };
            SemIndex.Changed += onChanged;
            FormClosing += (s, e) =>
            {
                if (dl != null && dl.Busy && MessageBox.Show(this, L.T("Il download continua in background. Chiudere?", "The download continues in the background. Close?"), Text, MessageBoxButtons.YesNo) != DialogResult.Yes) e.Cancel = true;
            };
            FormClosed += delegate { SemIndex.Changed -= onChanged; };
            FillRoots();
            UpdateState();
        }

        void FillRoots()
        {
            roots.Items.Clear();
            foreach (var r in SemIndex.Roots) roots.Items.Add(r);
        }

        void UpdateState()
        {
            var m = AiCatalog.Embedding;
            bool ready = EmbedServer.ModelReady;
            if (dl == null || !dl.Busy)
            {
                long missing = (AiDownloader.ModelPath(m) == null ? m.Size : 0) + (AiDownloader.LlamaReady("cpu") ? 0 : AiDownloader.LlamaSize(AiSettings.LocalVariant == "cpu" ? "cpu" : "vulkan"));
                lbModel.Text = ready
                    ? L.F("Modello: {0} ({1}, {2}) — pronto.", "Model: {0} ({1}, {2}) — ready.", m.Name, m.Maker, m.License)
                    : L.F("Per capire il significato serve il modello {0} ({1}, licenza {2}): {3} da scaricare una volta. Senza, l'indice trova solo le parole.",
                          "To understand meaning the {0} model is needed ({1}, {2} license): {3} to download once. Without it the index only finds words.",
                          m.Name, m.Maker, m.License, AiDownloader.FormatBytes(missing));
                btModel.Text = ready ? L.T("Scaricato ✓", "Downloaded ✓") : L.T("Scarica", "Download");
                btModel.Enabled = !ready;
            }
            lbStats.Text = SemIndex.Describe() + "\n" + L.F("{0} con testo · {1} con il significato calcolato · indice {2}", "{0} with text · {1} with meaning computed · index {2}",
                SemIndex.CountWithText.ToString("N0"), SemIndex.CountWithVectors.ToString("N0"), SemIndex.FileSize > 0 ? AiDownloader.FormatBytes(SemIndex.FileSize) : L.T("vuoto", "empty"));
        }

        void ModelButton()
        {
            if (dl != null && dl.Busy) { dl.Cancel(); return; }
            dl = new AiDownloader();
            dl.Progress += st =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed) return;
                        lbModel.Text = st.Text;
                        bar.Visible = !st.Finished;
                        if (st.Total > 0) { bar.Style = ProgressBarStyle.Continuous; bar.Maximum = 1000; bar.Value = (int)Math.Min(1000, st.Done * 1000 / st.Total); }
                        else bar.Style = ProgressBarStyle.Marquee;
                        if (st.Finished)
                        {
                            btModel.Text = L.T("Scarica", "Download");
                            if (st.Error == null) { SemIndex.Kick(true); UpdateState(); }
                            else { lbModel.Text = "⚠ " + st.Error; btModel.Enabled = true; }
                        }
                    }));
                }
                catch { }
            };
            btModel.Text = L.T("Ferma", "Stop");
            bar.Visible = true;
            dl.Start(AiCatalog.Embedding, AiSettings.LocalVariant == "cpu" ? "cpu" : "vulkan");
        }
    }
}
