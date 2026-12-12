// Anteprima dell'elemento selezionato, come il pannello Informazioni di Dolphin e l'anteprima di ranger/lf:
// immagini, miniature di Windows (video, PDF, documenti), inizio dei file di testo, contenuto delle cartelle, dettagli.
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace CorbolFile
{
    class PreviewPanel : UserControl
    {
        readonly PictureBox pic = new PictureBox { Dock = DockStyle.Top, Height = 220, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(246, 246, 246) };
        readonly Label title = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 48, Font = new Font("Segoe UI Semibold", 13f), Padding = new Padding(6, 6, 6, 0), AutoEllipsis = true };
        readonly Label info = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 130, ForeColor = Color.DimGray, Padding = new Padding(6, 2, 6, 4) };
        readonly TextBox text = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
            Font = new Font("Consolas", 10.5f), BackColor = Color.White, BorderStyle = BorderStyle.None, MaxLength = 0
        };
        // "Apri in…": manda il file mostrato (o i file selezionati) a un'altra app Corbol
        readonly MenuStrip bar = new MenuStrip { Dock = DockStyle.Top, BackColor = Color.White, Font = new Font("Segoe UI", 11f), Padding = new Padding(2, 0, 0, 2), GripStyle = ToolStripGripStyle.Hidden };
        IList<string> targets;
        // "Manda il testo a…": il contenuto del file di testo mostrato alle app che ricevono testo o tabelle
        readonly ToolStripMenuItem sendText;
        string textPath;     // il file di testo mostrato (null: nessuno)
        const int SendMax = 8 * 1024 * 1024;
        int gen;

        static readonly HashSet<string> ImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".ico" };

        public PreviewPanel()
        {
            BackColor = Color.White;
            Controls.Add(text);
            Controls.Add(info);
            Controls.Add(bar);
            Controls.Add(title);
            Controls.Add(pic);
            var openIn = Corbol.Link.OpenInMenu(L.T("Apri in", "Open in") + " ▾", () => targets);
            openIn.ToolTipText = L.T("Apri in un'altra app Corbol", "Open in another Corbol app");
            bar.Items.Add(openIn);
            sendText = Corbol.Link.OpenInMenu(L.T("Manda il testo a", "Send the text to") + " ▾", null, () =>
            {
                if (textPath == null) return null;
                string body = Shell.ReadTextStart(textPath, SendMax);   // il file intero (fino a 8 MB), non solo l'inizio mostrato
                return new Corbol.LinkContent(Path.GetFileName(textPath), body);
            });
            sendText.ToolTipText = L.T("Manda il contenuto del file a un'altra app Corbol (testo o tabella)", "Send the file's content to another Corbol app (text or table)");
            sendText.Visible = false;
            bar.Items.Add(sendText);
            Clear();
        }

        // I percorsi che "Apri in…" manda alle altre app (null o vuoto: il pulsante si nasconde)
        public void SetTargets(IList<string> paths)
        {
            targets = paths;
            bar.Visible = paths != null && paths.Count > 0;
        }

        public void Clear()
        {
            gen++;
            SetImage(null);
            title.Text = "";
            info.Text = L.T("Seleziona un file per vederne l'anteprima.", "Select a file to preview it.");
            text.Text = "";
            text.Visible = false;
            textPath = null;
            sendText.Visible = false;
            SetTargets(null);
        }

        void SetImage(Image img)
        {
            var old = pic.Image;
            pic.Image = img;
            pic.Visible = img != null;
            if (old != null) old.Dispose();
        }

        public void Show(Entry e, int selCount, long selSize)
        {
            int g = ++gen;
            text.Text = "";
            text.Visible = false;
            textPath = null;
            sendText.Visible = false;
            if (e == null) { Clear(); return; }
            if (selCount > 1)
            {
                SetImage(null);
                title.Text = L.F("{0} elementi selezionati", "{0} items selected", selCount);
                info.Text = selSize > 0 ? L.F("Dimensione totale: {0}", "Total size: {0}", Shell.Size(selSize)) : "";
                return;
            }
            title.Text = e.Name;
            SetImage(Shell.LargeIcon(e.Path, e.IsDir));
            pic.Height = 96;
            var lines = new List<string>();
            if (e.Kind == EntryKind.Drive)
            {
                lines.Add(e.Extra);
                if (e.Size > 0) lines.Add(L.F("{0} liberi su {1} ({2:0}% occupato)", "{0} free of {1} ({2:0}% used)", Shell.Size(e.Free), Shell.Size(e.Size), 100.0 * (e.Size - e.Free) / e.Size));
                info.Text = string.Join("\n", lines);
                return;
            }
            if (e.Kind == EntryKind.Up) { info.Text = L.T("Cartella superiore", "Parent folder"); return; }
            lines.Add(Shell.TypeName(e) + (e.IsDir ? "" : "  ·  " + Shell.Size(e.Size)));
            lines.Add(L.T("Modificato:", "Modified:") + " " + e.Modified.ToString("g"));
            lines.Add(L.T("Creato:", "Created:") + " " + e.Created.ToString("g"));
            var attrs = new List<string>();
            if ((e.Attr & FileAttributes.ReadOnly) != 0) attrs.Add(L.T("sola lettura", "read-only"));
            if ((e.Attr & FileAttributes.Hidden) != 0) attrs.Add(L.T("nascosto", "hidden"));
            if ((e.Attr & FileAttributes.System) != 0) attrs.Add(L.T("di sistema", "system"));
            if ((e.Attr & FileAttributes.ReparsePoint) != 0) attrs.Add(L.T("collegamento", "link"));
            if (attrs.Count > 0) lines.Add(string.Join(", ", attrs));
            if (e.InSearch) lines.Add(e.Folder);
            info.Text = string.Join("\n", lines);

            string path = e.Path;
            bool dir = e.IsDir;
            long size = e.Size;
            string ext = e.Ext;
            // il lavoro lento (immagini, miniature, lettura) va su un thread STA a parte: la shell lo richiede
            var th = new Thread(() =>
            {
                Image img = null;
                string body = null, extra = null;
                try
                {
                    if (dir)
                    {
                        int files = 0, dirs = 0;
                        var names = new List<string>();
                        foreach (var fi in new DirectoryInfo(path).EnumerateFileSystemInfos())
                        {
                            if (g != gen) return;
                            if (fi is DirectoryInfo) dirs++; else files++;
                            if (names.Count < 200) names.Add((fi is DirectoryInfo ? "📁 " : "    ") + fi.Name);
                        }
                        extra = L.F("Contiene {0} cartelle e {1} file", "Contains {0} folders and {1} files", dirs, files);
                        body = string.Join(Environment.NewLine, names) + (dirs + files > names.Count ? Environment.NewLine + "…" : "");
                    }
                    else if (ImageExt.Contains(ext) && size < 60L * 1024 * 1024)
                    {
                        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var src = Image.FromStream(fs, false, false))
                        {
                            extra = src.Width + " × " + src.Height + " px";
                            img = Thumb(src, 640);
                        }
                    }
                    else
                    {
                        if (size < 200L * 1024 * 1024 && Shell.IsTextFile(path))
                        {
                            body = Shell.ReadTextStart(path, 64 * 1024).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                            if (size > 64 * 1024) body += Environment.NewLine + "…";
                        }
                        else img = Shell.Thumbnail(path, 512);   // video, PDF, Office... se Windows ha una miniatura
                    }
                }
                catch (Exception ex) { extra = ex.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (g != gen) { if (img != null) img.Dispose(); return; }
                        if (img != null) { SetImage(img); pic.Height = Math.Min(260, Math.Max(120, Width * img.Height / Math.Max(1, img.Width))); }
                        if (extra != null) info.Text += "\n" + extra;
                        if (body != null) { text.Text = body; text.Visible = true; }
                        if (body != null && !dir) { textPath = path; sendText.Visible = true; }
                    }));
                }
                catch { if (img != null) img.Dispose(); }
            });
            th.IsBackground = true;
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }

        static Image Thumb(Image src, int max)
        {
            // foto ruotate dalla fotocamera (EXIF orientation)
            try
            {
                if (src.PropertyIdList.Contains(0x0112))
                {
                    int o = src.GetPropertyItem(0x0112).Value[0];
                    var r = o == 3 ? RotateFlipType.Rotate180FlipNone : o == 6 ? RotateFlipType.Rotate90FlipNone : o == 8 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.RotateNoneFlipNone;
                    if (r != RotateFlipType.RotateNoneFlipNone) src.RotateFlip(r);
                }
            }
            catch { }
            double k = Math.Min(1.0, (double)max / Math.Max(src.Width, src.Height));
            int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
            var b = new Bitmap(w, h);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, 0, 0, w, h);
            }
            return b;
        }
    }
}
