// Test automatici della rete di CorbolFile (Net.cs e i percorsi \\PC in Files.cs).
// Si lanciano con test-net.bat; "test-net.bat --live" legge anche le cartelle condivise vere.
// Non toccano le impostazioni dell'app (nessuna chiamata a NetPlaces.Remember / Recent).
using System;
using System.Collections.Generic;
using System.Linq;

namespace CorbolFile
{
    static class NetTests
    {
        static int fail, total;
        static string section;

        static void Section(string name) { section = name; }

        static void Check(string what, object got, object expected)
        {
            total++;
            string g = got == null ? "null" : got.ToString(), e = expected == null ? "null" : expected.ToString();
            if (g == e) return;
            fail++;
            Console.WriteLine("FALLITO [" + section + "] " + what);
            Console.WriteLine("    dato:   " + g);
            Console.WriteLine("    atteso: " + e);
        }

        static int Main(string[] args)
        {
            L.Set("it");

            Section("PC");
            Check("\\\\PC", NetPlaces.IsServer(@"\\PC"), true);
            Check("\\\\PC\\", NetPlaces.IsServer(@"\\PC\"), true);
            Check("\\\\192.168.1.7", NetPlaces.IsServer(@"\\192.168.1.7"), true);
            Check("cartella condivisa", NetPlaces.IsServer(@"\\PC\Documenti"), false);
            Check("solo \\\\", NetPlaces.IsServer(@"\\"), false);
            Check("disco", NetPlaces.IsServer(@"C:\"), false);
            Check("vuoto", NetPlaces.IsServer(""), false);
            Check("caratteri non validi", NetPlaces.IsServer(@"\\PC:1"), false);

            Section("PC di un percorso");
            Check("sottocartella", NetPlaces.ServerOf(@"\\PcLavoro\Documenti\2026"), @"\\PcLavoro");
            Check("PC", NetPlaces.ServerOf(@"\\PcLavoro"), @"\\PcLavoro");
            Check("disco", NetPlaces.ServerOf(@"C:\Temp"), null);
            Check("solo \\\\", NetPlaces.ServerOf(@"\\"), null);

            Section("radice di una condivisione");
            Check("\\\\PC\\cartella", NetPlaces.IsShareRoot(@"\\PC\Documenti"), true);
            Check("\\\\PC\\cartella\\", NetPlaces.IsShareRoot(@"\\PC\Documenti\"), true);
            Check("sottocartella", NetPlaces.IsShareRoot(@"\\PC\Documenti\2026"), false);
            Check("PC", NetPlaces.IsShareRoot(@"\\PC"), false);

            Section("cartella superiore");
            Check("da una condivisione al PC", Files.Parent(@"\\PC\Documenti"), @"\\PC");
            Check("dal PC a Questo PC", Files.Parent(@"\\PC"), Files.Computer);
            Check("dentro una condivisione", Files.Parent(@"\\PC\Documenti\2026"), @"\\PC\Documenti");
            Check("disco locale invariato", Files.Parent(@"C:\Temp"), @"C:\");
            Check("radice del disco", Files.Parent(@"C:\"), Files.Computer);

            Section("percorsi scritti a mano");
            Check("\\\\PC resta com'è", Files.Normalize(@"\\PcLavoro"), @"\\PcLavoro");
            Check("\\\\PC\\ senza la barra finale", Files.Normalize(@"\\PcLavoro\"), @"\\PcLavoro");
            Check("condivisione", Files.Normalize(@"\\PcLavoro\Documenti\"), @"\\PcLavoro\Documenti");

            Section("cartelle condivise da mostrare");
            Check("cartella", NetPlaces.ShowShare("Documenti", 0), true);
            Check("C$", NetPlaces.ShowShare("C$", 0x80000000u), false);
            Check("ADMIN$", NetPlaces.ShowShare("ADMIN$", 0x80000000u), false);
            Check("IPC$", NetPlaces.ShowShare("IPC$", 0x80000003u), false);
            Check("nascosta dall'utente", NetPlaces.ShowShare("Segreta$", 0), false);
            Check("stampante", NetPlaces.ShowShare("EPSON", 1), false);
            Check("cartella temporanea (flag)", NetPlaces.ShowShare("Temp", 0x40000000u), true);
            Check("nome vuoto", NetPlaces.ShowShare("", 0), false);

            Section("errori di accesso");
            Check("accesso negato", NetPlaces.IsAuthError(5), true);
            Check("utente o password sbagliati", NetPlaces.IsAuthError(1326), true);
            Check("account disattivato", NetPlaces.IsAuthError(1331), true);
            Check("percorso non trovato", NetPlaces.IsAuthError(53), false);
            Check("eccezione accesso negato", NetPlaces.IsAuthError(new UnauthorizedAccessException()), true);
            Check("eccezione dell'app", NetPlaces.IsAuthError(new NetAuthException("x")), true);
            var io = new System.IO.IOException("logon", unchecked((int)0x8007052E));
            Check("IOException 1326", NetPlaces.IsAuthError(io), true);
            Check("IOException rete", NetPlaces.IsAuthError(new System.IO.IOException("net", unchecked((int)0x80070035))), false);

            Section("risposta di CorbolIp");
            string tsv = "ip\tname\tlabel\ttype\tmanufacturer\tmac\treply_ms\tports\tnew\n" +
                         "192.168.1.1\tH6745v3.home\t\tRouter\t\t7C:7D:21:B8:75:5E\t2\t80 443\t\n" +
                         "192.168.1.4\tTER-NB-MC\t\tthis PC\t\t58:96:71:C5:EB:84\t0\t445 22 80\t\n" +
                         "192.168.1.7\tPcLavoro.home\tPC di lavoro\tWindowsPc\t\t9C:67:D6:75:66:97\t7\t445\t\n" +
                         "192.168.1.20\t\t\tNas\tSynology\t00:11:32:7C:AA:05\t1\t445 22 443\tyes\n" +
                         "192.168.1.30\tstampante\t\tPrinter\tEpson\tE0:BB:9E:AA:DD:56\t7\t80 9100\t\n";
            var hosts = NetPlaces.ParseScan(tsv);
            Check("solo i PC con condivisioni, non questo", string.Join(",", hosts.Select(h => h.Ip)), "192.168.1.7,192.168.1.20");
            Check("nome corto", hosts[0].Name, "PcLavoro");
            Check("percorso per nome", hosts[0].Path, @"\\PcLavoro");
            Check("nome dato in CorbolIp", hosts[0].Display, "PC di lavoro");
            Check("senza nome: percorso per IP", hosts[1].Path, @"\\192.168.1.20");
            Check("senza nome: si vede l'IP", hosts[1].Display, "192.168.1.20");
            Check("da CorbolIp", hosts[1].From, "corbolip");
            Check("con a capo di Windows", NetPlaces.ParseScan(tsv.Replace("\n", "\r\n")).Count, 2);
            Check("risposta vuota", NetPlaces.ParseScan("").Count, 0);
            Check("intestazione sbagliata", NetPlaces.ParseScan("a\tb\n1\t2").Count, 0);

            Section("nome corto");
            Check("dominio del router", NetPlaces.ShortName("PcLavoro.home"), "PcLavoro");
            Check("IP", NetPlaces.ShortName("192.168.1.7"), "192.168.1.7");
            Check("vuoto", NetPlaces.ShortName(null), "");

            Section("recenti");
            var r = NetPlaces.AddRecent(new[] { @"\\A", @"\\B", @"\\C" }, @"\\B");
            Check("in cima senza doppioni", string.Join(",", r), @"\\B,\\A,\\C");
            Check("maiuscole e minuscole", string.Join(",", NetPlaces.AddRecent(new[] { @"\\pclavoro" }, @"\\PcLavoro")), @"\\PcLavoro");
            var many = Enumerable.Range(1, 20).Select(i => @"\\PC" + i).ToList();
            Check("al massimo " + NetPlaces.MaxRecent, NetPlaces.AddRecent(many, @"\\NUOVO").Count, NetPlaces.MaxRecent);

            Console.WriteLine(fail == 0 ? "Tutti i " + total + " controlli passati." : fail + " controlli falliti su " + total + ".");
            if (args.Contains("--live")) Live();
            int shot = Array.IndexOf(args, "--shot");
            if (shot >= 0 && shot + 1 < args.Length) Shot(args[shot + 1]);
            return fail == 0 ? 0 : 1;
        }

        // Fotografa la finestra principale fuori schermo (Luoghi con la sezione Rete). Le impostazioni si leggono ma non si
        // salvano: la finestra non si chiude, il processo esce subito dopo la foto.
        static void Shot(string dir)
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            Settings.Load();
            var f = new MainForm(null) { StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(-5000, -5000), ShowInTaskbar = false };
            f.WindowState = System.Windows.Forms.FormWindowState.Normal;
            f.Size = new System.Drawing.Size(1200, 760);
            f.Show();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 20000)
            {
                System.Windows.Forms.Application.DoEvents();
                System.Threading.Thread.Sleep(50);
                if (sw.ElapsedMilliseconds > 1500 && !NetPlaces.Searching) break;
            }
            for (int i = 0; i < 10; i++) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(30); }
            using (var bmp = new System.Drawing.Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(System.IO.Path.Combine(dir, "corbolfile-rete.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            Console.WriteLine("Foto in " + dir);
            Environment.Exit(fail == 0 ? 0 : 1);
        }

        // Cartelle condivise vere: di questo PC e, se CorbolIp è aperta, dei PC che trova (non è un test: si guarda cosa esce)
        static void Live()
        {
            Console.WriteLine();
            var servers = new List<string> { @"\\" + Environment.MachineName, @"\\localhost" };
            if (Corbol.Link.IsRunning("CorbolIp"))
            {
                try
                {
                    var hosts = NetPlaces.ParseScan(Corbol.Link.Call("CorbolIp", "scan", null, 60000, false));
                    Console.WriteLine("CorbolIp ha trovato " + hosts.Count + " PC con cartelle condivise: " + string.Join(", ", hosts.Select(h => h.Display + " " + h.Path)));
                    servers.AddRange(hosts.Select(h => h.Path));
                }
                catch (Exception ex) { Console.WriteLine("CorbolIp: " + ex.Message); }
            }
            else Console.WriteLine("CorbolIp non è aperta: provo solo questo PC.");
            foreach (var s in servers)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var shares = NetPlaces.Shares(s);
                    Console.WriteLine(s + ": " + shares.Count + " cartelle condivise in " + sw.ElapsedMilliseconds + " ms" +
                                      (shares.Count > 0 ? " (" + string.Join(", ", shares.Select(e => e.Name + (e.Extra.Length > 0 ? " - " + e.Extra : ""))) + ")" : ""));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(s + ": " + ex.GetType().Name + " in " + sw.ElapsedMilliseconds + " ms: " + ex.Message +
                                      (NetPlaces.IsAuthError(ex) ? "  -> l'app chiederebbe utente e password" : ""));
                }
            }
        }
    }
}
