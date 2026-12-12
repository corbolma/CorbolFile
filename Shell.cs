// Funzioni della shell di Windows usate da CorbolFile: icone e nomi dei tipi di file, copia/sposta/cestino con la
// finestra di avanzamento di Windows (SHFileOperation), proprietà, "Apri con", miniature (IShellItemImageFactory),
// appunti compatibili con Esplora file, cartelle note (Download...).
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace CorbolFile
{
    static class Shell
    {
        // ---------- icone e tipi ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] public static extern int StrCmpLogicalW(string a, string b);

        const uint SHGFI_ICON = 0x100, SHGFI_SMALLICON = 0x1, SHGFI_LARGEICON = 0x0, SHGFI_TYPENAME = 0x400, SHGFI_USEFILEATTRIBUTES = 0x10;
        const uint ATTR_DIR = 0x10, ATTR_NORMAL = 0x80;

        public static readonly ImageList Small = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(16, 16) };
        static readonly Dictionary<string, int> iconIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> typeNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void SetIconSize(int px)
        {
            Small.ImageSize = new Size(px, px);   // svuota la lista: le icone si ricaricano
            iconIndex.Clear();
        }

        static Icon GetIcon(string path, bool dir, bool real, bool large)
        {
            var info = new SHFILEINFO();
            uint flags = SHGFI_ICON | (large ? SHGFI_LARGEICON : SHGFI_SMALLICON) | (real ? 0 : SHGFI_USEFILEATTRIBUTES);
            SHGetFileInfo(path, dir ? ATTR_DIR : ATTR_NORMAL, ref info, (uint)Marshal.SizeOf(info), flags);
            if (info.hIcon == IntPtr.Zero) return null;
            var ic = (Icon)Icon.FromHandle(info.hIcon).Clone();
            DestroyIcon(info.hIcon);
            return ic;
        }

        // Indice dell'icona piccola: per tipo di file (veloce), con l'icona vera per programmi, collegamenti e unità
        public static int IconIndex(Entry e)
        {
            string key;
            bool real = false;
            if (e.Kind == EntryKind.Drive) { key = e.Path; real = !Files.IsNetwork(e.Path); }   // rete: niente accesso al server (può bloccarsi)
            else if (e.IsDir) key = e.Kind == EntryKind.Up ? "<up>" : "<dir>";
            else
            {
                string ext = e.Ext;
                if (ext == ".exe" || ext == ".lnk" || ext == ".ico" || ext == ".url") { key = e.Path; real = true; }
                else key = ext.Length > 0 ? ext : "<file>";
            }
            int i;
            if (iconIndex.TryGetValue(key, out i)) return i;
            Icon ic = null;
            try
            {
                if (e.Kind == EntryKind.Up) ic = GetIcon("folder", true, false, false);
                else ic = real ? GetIcon(e.Path, e.IsDir, true, false) : GetIcon(e.IsDir ? "folder" : "file" + e.Ext, e.IsDir, false, false);
            }
            catch { }
            if (ic == null) { iconIndex[key] = -1; return -1; }
            Small.Images.Add(ic);
            ic.Dispose();
            i = Small.Images.Count - 1;
            iconIndex[key] = i;
            return i;
        }

        public static Bitmap LargeIcon(string path, bool dir)
        {
            try
            {
                bool real = !Files.IsNetwork(path) && (File.Exists(path) || Directory.Exists(path));   // rete: icona generica, senza toccare il server
                using (var ic = GetIcon(path, dir, real, true))
                    return ic != null ? ic.ToBitmap() : null;
            }
            catch { return null; }
        }

        public static string TypeName(Entry e)
        {
            if (e.Kind == EntryKind.Drive) return e.Extra ?? L.T("Unità", "Drive");
            if (e.IsDir) return L.T("Cartella", "Folder");
            string ext = e.Ext;
            string t;
            if (typeNames.TryGetValue(ext, out t)) return t;
            var info = new SHFILEINFO();
            SHGetFileInfo("file" + ext, ATTR_NORMAL, ref info, (uint)Marshal.SizeOf(info), SHGFI_TYPENAME | SHGFI_USEFILEATTRIBUTES);
            t = string.IsNullOrEmpty(info.szTypeName) ? (ext.Length > 1 ? ext.Substring(1).ToUpperInvariant() + " " + L.T("file", "file") : L.T("File", "File")) : info.szTypeName;
            typeNames[ext] = t;
            return t;
        }

        // ---------- miniature (foto, video, PDF... come in Esplora file) ----------

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int cx, cy; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
                                                       [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        // Miniatura (solo se Windows ne ha una: niente icone generiche), o null. Va chiamata da un thread STA.
        public static Bitmap Thumbnail(string path, int size)
        {
            IShellItemImageFactory f = null;
            IntPtr hbm = IntPtr.Zero;
            try
            {
                SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out f);
                if (f.GetImage(new SIZE { cx = size, cy = size }, 0x8 /* SIIGBF_THUMBNAILONLY */, out hbm) != 0 || hbm == IntPtr.Zero) return null;
                return FromHBitmap(hbm);
            }
            catch { return null; }
            finally
            {
                if (hbm != IntPtr.Zero) DeleteObject(hbm);
                if (f != null) Marshal.ReleaseComObject(f);
            }
        }

        // Image.FromHbitmap perde la trasparenza: si copiano i pixel a mano se l'immagine ha un canale alfa
        static Bitmap FromHBitmap(IntPtr hbm)
        {
            using (var b = Image.FromHbitmap(hbm))
            {
                if (Image.GetPixelFormatSize(b.PixelFormat) < 32) return new Bitmap(b);
                var rect = new Rectangle(0, 0, b.Width, b.Height);
                var src = b.LockBits(rect, ImageLockMode.ReadOnly, b.PixelFormat);
                try
                {
                    var res = new Bitmap(src.Width, src.Height, src.Stride, PixelFormat.Format32bppArgb, src.Scan0);
                    bool alpha = false;
                    for (int y = 0; y < res.Height && !alpha; y += 4)
                        for (int x = 0; x < res.Width; x += 4)
                            if (res.GetPixel(x, y).A > 0) { alpha = true; break; }
                    var copy = alpha ? new Bitmap(res) : new Bitmap(b);
                    res.Dispose();
                    return copy;
                }
                finally { b.UnlockBits(src); }
            }
        }

        // ---------- operazioni sui file con la finestra di Windows ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        const uint FO_MOVE = 1, FO_COPY = 2, FO_DELETE = 3;
        const ushort FOF_MULTIDESTFILES = 0x1, FOF_SILENT = 0x4, FOF_RENAMEONCOLLISION = 0x8, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40,
                     FOF_NOCONFIRMMKDIR = 0x200, FOF_WANTNUKEWARNING = 0x4000;

        static string Multi(IEnumerable<string> paths) { return string.Join("\0", paths) + "\0\0"; }

        // true = fatto (anche in parte), false = annullato o errore (Windows ha già mostrato il messaggio)
        static bool Run(IWin32Window owner, uint func, IEnumerable<string> from, string to, ushort flags)
        {
            var op = new SHFILEOPSTRUCT
            {
                hwnd = owner != null ? owner.Handle : IntPtr.Zero,
                wFunc = func,
                pFrom = Multi(from),
                pTo = to == null ? null : to + "\0\0",
                fFlags = flags
            };
            int r = SHFileOperation(ref op);
            return r == 0 && !op.fAnyOperationsAborted;
        }

        public static bool Copy(IWin32Window owner, IList<string> from, string toDir, bool renameOnCollision)
        {
            return Run(owner, FO_COPY, from, toDir, (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR | (renameOnCollision ? FOF_RENAMEONCOLLISION : 0)));
        }

        public static bool Move(IWin32Window owner, IList<string> from, string toDir)
        {
            return Run(owner, FO_MOVE, from, toDir, FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR);
        }

        // Spostamento verso percorsi completi (uno per sorgente), senza domande: usato per annullare e dall'assistente
        public static bool MoveExact(IWin32Window owner, IList<string> from, IList<string> to)
        {
            return Run(owner, FO_MOVE, from, Multi(to).TrimEnd('\0'), FOF_MULTIDESTFILES | FOF_NOCONFIRMATION | FOF_NOCONFIRMMKDIR | FOF_ALLOWUNDO);
        }

        // Nel Cestino (con conferma di Windows solo se un file è troppo grande per il Cestino); permanent = Maiusc+Canc
        public static bool Delete(IWin32Window owner, IList<string> paths, bool permanent)
        {
            ushort flags = permanent ? (ushort)0 : (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_WANTNUKEWARNING);
            return Run(owner, FO_DELETE, paths, null, flags);
        }

        public static bool Recycle(IList<string> paths)
        {
            return Run(null, FO_DELETE, paths, null, FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_WANTNUKEWARNING);
        }

        // ---------- apri, proprietà, apri con ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHELLEXECUTEINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public string lpVerb, lpFile, lpParameters, lpDirectory;
            public int nShow;
            public IntPtr hInstApp, lpIDList;
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon, hProcess;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);

        static bool Exec(IWin32Window owner, string verb, string file, string args)
        {
            var info = new SHELLEXECUTEINFO
            {
                fMask = 0x0000000C /* SEE_MASK_INVOKEIDLIST */,
                hwnd = owner != null ? owner.Handle : IntPtr.Zero,
                lpVerb = verb, lpFile = file, lpParameters = args, nShow = 1,
                lpDirectory = File.Exists(file) ? Path.GetDirectoryName(file) : null
            };
            info.cbSize = Marshal.SizeOf(info);
            return ShellExecuteEx(ref info);
        }

        public static void Open(IWin32Window owner, string path) { Exec(owner, null, path, null); }
        public static void Properties(IWin32Window owner, string path) { Exec(owner, "properties", path, null); }
        public static void OpenWith(IWin32Window owner, string path) { Exec(owner, "openas", path, null); }
        public static void RunAsAdmin(IWin32Window owner, string path) { Exec(owner, "runas", path, null); }

        public static void ShowInExplorer(string path)
        {
            try
            {
                if (Directory.Exists(path) && !File.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\"");
                else Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }

        // Terminale nella cartella: Windows Terminal se c'è, altrimenti PowerShell
        public static void Terminal(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            // CorbolPrompt, se c'è: una scheda nella finestra già aperta
            if (Corbol.Link.FindExe("CorbolPrompt") != null)
            {
                string d = dir;
                new System.Threading.Thread(delegate ()
                {
                    try { Corbol.Link.Open("CorbolPrompt", new[] { d }); }
                    catch { TerminalOther(d); }
                }) { IsBackground = true }.Start();
                return;
            }
            TerminalOther(dir);
        }

        static void TerminalOther(string dir)
        {
            try
            {
                string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
                if (File.Exists(wt)) { Process.Start(new ProcessStartInfo(wt, "-d \"" + dir.TrimEnd('\\') + "\\.\"") { UseShellExecute = false }); return; }
            }
            catch { }
            try { Process.Start(new ProcessStartInfo("powershell.exe", "-NoExit") { WorkingDirectory = dir, UseShellExecute = true }); }
            catch { Process.Start(new ProcessStartInfo("cmd.exe") { WorkingDirectory = dir, UseShellExecute = true }); }
        }

        // ---------- appunti (compatibili con Esplora file: Ctrl+C/X qui, Ctrl+V là e viceversa) ----------

        public static void ClipboardSet(IList<string> paths, bool cut)
        {
            if (paths.Count == 0) return;
            var data = new DataObject();
            var sc = new StringCollection();
            sc.AddRange(paths.ToArray());
            data.SetFileDropList(sc);
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));   // 2 = sposta, 5 = copia
            data.SetText(string.Join(Environment.NewLine, paths));
            Clipboard.SetDataObject(data, true);
        }

        public static string[] ClipboardGet(out bool cut)
        {
            cut = false;
            try
            {
                var data = Clipboard.GetDataObject();
                if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return new string[0];
                var ms = data.GetData("Preferred DropEffect") as MemoryStream;
                if (ms != null && ms.Length >= 4)
                {
                    var b = new byte[4];
                    ms.Read(b, 0, 4);
                    cut = (BitConverter.ToInt32(b, 0) & 2) != 0;
                }
                return (string[])data.GetData(DataFormats.FileDrop) ?? new string[0];
            }
            catch { return new string[0]; }
        }

        // ---------- cartelle note ----------

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

        public static string Downloads
        {
            get
            {
                IntPtr p;
                if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) == 0)
                {
                    string s = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    return s;
                }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
        }

        // ---------- testo per l'utente ----------

        public static string Size(long b)
        {
            if (b < 0) return "";
            if (b < 1024) return b + " B";
            string[] u = { "KB", "MB", "GB", "TB" };
            double v = b;
            int i = -1;
            do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
            return (v >= 100 ? v.ToString("0") : v >= 10 ? v.ToString("0.#") : v.ToString("0.##")) + " " + u[i];
        }

        public static bool IsTextFile(string path)
        {
            try
            {
                using (var f = File.OpenRead(path))
                {
                    var buf = new byte[4096];
                    int n = f.Read(buf, 0, buf.Length);
                    if (n >= 2 && ((buf[0] == 0xFF && buf[1] == 0xFE) || (buf[0] == 0xFE && buf[1] == 0xFF))) return true;   // UTF-16 con BOM
                    for (int i = 0; i < n; i++) if (buf[i] == 0) return false;
                    return true;
                }
            }
            catch { return false; }
        }

        public static string ReadTextStart(string path, int maxBytes)
        {
            using (var f = File.OpenRead(path))
            {
                var buf = new byte[Math.Min(maxBytes, (int)Math.Min(int.MaxValue, f.Length))];
                int n = 0, r;
                while (n < buf.Length && (r = f.Read(buf, n, buf.Length - n)) > 0) n += r;
                bool bom = n >= 2 && ((buf[0] == 0xFF && buf[1] == 0xFE) || (buf[0] == 0xFE && buf[1] == 0xFF) || (n >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF));
                if (!bom)
                {
                    // UTF-8 senza BOM: si riconosce perché la decodifica non trova byte non validi
                    // (l'ultimo carattere può essere tagliato a metà: si provano fino a 3 byte in meno)
                    var utf8 = new UTF8Encoding(false, true);
                    for (int cut = 0; cut < 4 && cut < n; cut++)
                        try { return utf8.GetString(buf, 0, n - cut); } catch { }
                }
                using (var sr = new StreamReader(new MemoryStream(buf, 0, n), Encoding.Default, true))
                    return sr.ReadToEnd();
            }
        }
    }

    // Con più schermi WinForms mette il menu sullo schermo dove ne cade la parte più grande, non su quello del pulsante:
    // vicino al bordo tra due monitor menu e sottomenu finivano sull'altro schermo. Spostarli dopo l'apertura non serve
    // (WinForms ignora la nuova posizione): si sceglie la direzione PRIMA che si aprano, in modo che ci stiano
    // sullo schermo della voce da cui partono (destra o sinistra, sotto o sopra). Vale per i sottomenu di ogni livello.
    // Stessa soluzione di CorbolPrompt.
    static class MenuScreen
    {
        static readonly HashSet<ToolStripDropDown> menus = new HashSet<ToolStripDropDown>();
        static readonly HashSet<ToolStripDropDownItem> items = new HashSet<ToolStripDropDownItem>();

        // carattere dei menu, lo stesso delle altre app Corbol (CorbolCalc, Corbol3D): le barre sono a 12 punti
        // e i loro menu lo erediterebbero
        public static readonly Font MenuFont = new Font("Segoe UI", 9f);

        // menu col tasto destro (ContextMenuStrip): i suoi sottomenu
        public static void Keep(ToolStripDropDown dd)
        {
            dd.Font = MenuFont;
            Shortcuts(dd);
            if (!menus.Add(dd)) return;
            dd.Disposed += delegate { menus.Remove(dd); };
            dd.Opening += delegate { Shortcuts(dd); };
            dd.Opened += delegate { KeepChildren(dd); };
        }

        // "Testo\tCtrl+H": il menu non allinea il tab, la scorciatoia va nella sua colonna a destra
        static void Shortcuts(ToolStripDropDown dd)
        {
            foreach (var it in dd.Items.OfType<ToolStripMenuItem>())
            {
                int t = it.Text == null ? -1 : it.Text.IndexOf('\t');
                if (t < 0) continue;
                it.ShortcutKeyDisplayString = it.Text.Substring(t + 1);
                it.Text = it.Text.Substring(0, t);
            }
        }

        static void KeepChildren(ToolStripDropDown dd)
        {
            foreach (var it in dd.Items.OfType<ToolStripDropDownItem>()) Keep(it);
        }

        // pulsante della barra o voce con sottomenu
        public static void Keep(ToolStripDropDownItem item)
        {
            item.DropDown.Font = MenuFont;
            Shortcuts(item.DropDown);
            if (!items.Add(item)) return;
            item.Disposed += delegate { items.Remove(item); };
            // registrato dopo chi riempie il menu all'apertura: la misura è quella vera
            item.DropDownOpening += delegate { Shortcuts(item.DropDown); ChooseDirection(item); };
            item.DropDownOpened += delegate { KeepChildren(item.DropDown); };   // anche i sottomenu creati all'apertura
        }

        // tutti i pulsanti con menu di una barra
        public static void KeepAll(ToolStrip bar)
        {
            foreach (var it in bar.Items.OfType<ToolStripDropDownItem>()) Keep(it);
        }

        static void ChooseDirection(ToolStripDropDownItem item)
        {
            if (item.Owner == null) return;
            var anchor = item.Owner.RectangleToScreen(item.Bounds);
            var wa = Screen.FromRectangle(anchor).WorkingArea;
            var sz = item.DropDown.GetPreferredSize(Size.Empty);
            if (item.IsOnDropDown)
                item.DropDownDirection = anchor.Right + sz.Width <= wa.Right || anchor.Left - sz.Width < wa.Left
                    ? ToolStripDropDownDirection.Right : ToolStripDropDownDirection.Left;
            else
            {
                bool right = anchor.Left + sz.Width <= wa.Right;
                bool below = anchor.Bottom + sz.Height <= wa.Bottom || anchor.Top - sz.Height < wa.Top;
                item.DropDownDirection = below ? (right ? ToolStripDropDownDirection.BelowRight : ToolStripDropDownDirection.BelowLeft)
                                               : (right ? ToolStripDropDownDirection.AboveRight : ToolStripDropDownDirection.AboveLeft);
            }
        }
    }
}
