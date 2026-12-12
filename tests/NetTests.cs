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

        [STAThread]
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

            ShareChecks();
            XferTests.Run(Section, Check);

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
            System.Windows.Forms.Application.ThreadException += (s, e) => { Console.WriteLine("ERRORE: " + e.Exception); Environment.Exit(2); };
            Settings.Load();
            // prima la finestra principale: fuori da Application.Run, dopo la chiusura di un'altra finestra il suo costruttore si blocca
            L.Set("it");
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
            // il menu ⋯, disegnato senza aprirlo: il carattere deve essere quello delle altre app Corbol
            var more = (System.Windows.Forms.ToolStripDropDownButton)typeof(MainForm).GetField("moreButton", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(f);
            var dd = more.DropDown;
            Console.WriteLine("Carattere del menu ⋯: " + dd.Font.Name + " " + dd.Font.SizeInPoints);
            dd.Size = dd.GetPreferredSize(System.Drawing.Size.Empty);
            using (var bmp = new System.Drawing.Bitmap(dd.Width, dd.Height))
            {
                dd.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, dd.Width, dd.Height));
                bmp.Save(System.IO.Path.Combine(dir, "menu-altro.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            // finestre della condivisione con uno stato inventato (nessun PowerShell, niente da amministratore)
            foreach (var lang in new[] { "it", "en" })
            {
                L.Set(lang);
                var pub = ShareAdmin.ParseStatus("NET|7|Public|Internet|Casa-WiFi|Wi-Fi\nFW|1|0\nSRV|Running\n" + Status1.Replace("\r", "").Split('\n').Where(l => l.StartsWith("SHARE")).Aggregate("", (a, l) => a + l + "\n") + "END");
                var sf = new ShareForm(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Da condividere"), pub);
                Photo(sf, System.IO.Path.Combine(dir, "condividi-" + lang + ".png"), null);
                var sf2 = new ShareForm(@"D:\Lavoro", ShareAdmin.ParseStatus(Status1));
                Photo(sf2, System.IO.Path.Combine(dir, "condividi-fatto-" + lang + ".png"), frm =>
                {
                    var rbNew = frm.Controls.OfType<System.Windows.Forms.Panel>().SelectMany(p => p.Controls.OfType<System.Windows.Forms.RadioButton>()).Last();
                    rbNew.Checked = true;
                    var boxes = frm.Controls.OfType<System.Windows.Forms.Panel>().SelectMany(p => p.Controls.OfType<System.Windows.Forms.TextBox>()).ToList();
                    boxes[1].Text = boxes[2].Text = "password1";
                    frm.AcceptButton.PerformClick();
                });
                Photo(new SharesForm(ShareAdmin.ParseStatus(Status1)), System.IO.Path.Combine(dir, "condivise-" + lang + ".png"), null);
                // invio diretto: chi riceve con una richiesta in arrivo, chi invia con il codice
                var demoOffer = new XferOffer { From = "PcLavoro", Ip = "192.168.1.7", Code = "482913" };
                demoOffer.Items.Add(new XferItem { Rel = "Foto vacanze", Dir = true });
                for (int i = 1; i <= 12; i++) demoOffer.Items.Add(new XferItem { Rel = "Foto vacanze\\IMG_" + (4000 + i) + ".jpg", Size = 29L * 1024 * 1024 });
                demoOffer.Items.Add(new XferItem { Rel = "Preventivo.pdf", Size = 3L * 1024 * 1024 });
                Photo(new ReceiveForm(ShareAdmin.ParseStatus(Status1)), System.IO.Path.Combine(dir, "ricevi-" + lang + ".png"), frm => ((ReceiveForm)frm).ShowOffer(demoOffer, a => { }));
                Photo(new ReceiveForm(ShareAdmin.ParseStatus(Status1)), System.IO.Path.Combine(dir, "ricevi-fatto-" + lang + ".png"),
                      frm => ((ReceiveForm)frm).Finished(new XferResult { Ok = true, From = "PcLavoro", Files = 13, Bytes = 351L * 1024 * 1024 }));
                Photo(new ReceiveForm(ShareAdmin.ParseStatus("NET|21|Public|Internet|H6745-5G|Wi-Fi\nEND")), System.IO.Path.Combine(dir, "ricevi-pubblica-" + lang + ".png"), null);
                var peers = new List<XferPeer> { new XferPeer { Name = "PcLavoro", User = "mario", Ip = "192.168.1.7", Port = Xfer.TcpPort },
                                                 new XferPeer { Name = "AsusKatia", User = "katia", Ip = "192.168.1.12", Port = 47900 } };
                Photo(new SendForm(new[] { @"C:\Foto vacanze", @"C:\Preventivo.pdf", @"C:\nota.txt" }, peers), System.IO.Path.Combine(dir, "invia-" + lang + ".png"),
                      frm => ((SendForm)frm).ShowCode("482913", "PcLavoro"));
            }
            L.Set("it");
            Console.WriteLine("Foto in " + dir);
            Environment.Exit(fail == 0 ? 0 : 1);
        }

        static readonly string Status1 =
            "NET|12|Private|Internet|Casa-WiFi|Wi-Fi\r\n" +
            "NET|31|Public|NoTraffic|Rete non identificata|vEthernet (Default Switch)\r\n" +
            "FW|1|0\r\n" +
            "SRV|Running\r\n" +
            "SHARE|Foto|C:\\Users\\mauro\\Pictures\\Foto|Read:TER-NB-MC\\mauro\r\n" +
            "SHARE|Lavoro|D:\\Lavoro|Change:TER-NB-MC\\condivisione*Read:TER-NB-MC\\mauro\r\n" +
            "SHARE|Pubblica|D:\\Pubblica|Full:Everyone\r\n" +
            "END\r\n";

        static void ShareChecks()
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

            Section("cartelle da non condividere");
            Check("disco intero", ShareAdmin.BadFolder(@"C:\") != null, true);
            Check("disco senza barra", ShareAdmin.BadFolder("D:") != null, true);
            Check("Windows", ShareAdmin.BadFolder(win) != null, true);
            Check("System32", ShareAdmin.BadFolder(System.IO.Path.Combine(win, "System32")) != null, true);
            Check("Programmi", ShareAdmin.BadFolder(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) != null, true);
            Check("ProgramData", ShareAdmin.BadFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)) != null, true);
            Check("AppData", ShareAdmin.BadFolder(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CorbolFile")) != null, true);
            Check("profilo intero", ShareAdmin.BadFolder(profile) != null, true);
            Check("profilo con la barra", ShareAdmin.BadFolder(profile + "\\") != null, true);
            Check("C:\\Users", ShareAdmin.BadFolder(System.IO.Path.GetDirectoryName(profile)) != null, true);
            Check("cartella di rete", ShareAdmin.BadFolder(@"\\PC\Documenti") != null, true);
            Check("vuoto", ShareAdmin.BadFolder("") != null, true);
            Check("Documenti va bene", ShareAdmin.BadFolder(docs), null);
            Check("sottocartella del profilo", ShareAdmin.BadFolder(System.IO.Path.Combine(profile, "Da condividere")), null);
            Check("cartella su D:", ShareAdmin.BadFolder(@"D:\Lavoro"), null);
            Check("C:\\WindowsOld non è Windows",ShareAdmin.BadFolder(win + "Old\\Foto"), null);

            Section("nome sulla rete");
            Check("nome della cartella", ShareAdmin.NameFrom(@"D:\Lavoro", null), "Lavoro");
            Check("caratteri vietati", ShareAdmin.NameFrom(@"D:\Foto [2026], mare+monti", null), "Foto _2026__ mare_monti");
            Check("senza $ finale", ShareAdmin.NameFrom(@"D:\Segreta$", null), "Segreta");
            Check("già usato", ShareAdmin.NameFrom(@"D:\Lavoro", new[] { "lavoro", "Lavoro 2" }), "Lavoro 3");
            Check("barra finale", ShareAdmin.NameFrom(@"D:\Lavoro\", null), "Lavoro");
            Check("troppo lungo", ShareAdmin.NameFrom(@"D:\" + new string('a', 100), null).Length, 70);
            Check("nome valido", ShareAdmin.BadName("Lavoro", new[] { "Foto" }), null);
            Check("nome vuoto", ShareAdmin.BadName("  ", null) != null, true);
            Check("nome con /", ShareAdmin.BadName("a/b", null) != null, true);
            Check("nome con $ finale", ShareAdmin.BadName("Lavoro$", null) != null, true);
            Check("nome già usato", ShareAdmin.BadName("foto", new[] { "Foto" }) != null, true);
            Check("nome di 81 caratteri", ShareAdmin.BadName(new string('a', 81), null) != null, true);

            Section("utente e password");
            Check("utente valido", ShareAdmin.BadUser("condivisione"), null);
            Check("utente vuoto", ShareAdmin.BadUser("") != null, true);
            Check("utente di 21 caratteri", ShareAdmin.BadUser(new string('u', 21)) != null, true);
            Check("utente con @", ShareAdmin.BadUser("a@b") != null, true);
            Check("utente come il PC", ShareAdmin.BadUser(Environment.MachineName.ToLowerInvariant()) != null, true);
            Check("utente di soli punti", ShareAdmin.BadUser("...") != null, true);
            Check("password corta", ShareAdmin.BadPassword("1234567", "1234567") != null, true);
            Check("password diverse", ShareAdmin.BadPassword("12345678", "12345679") != null, true);
            Check("password giusta", ShareAdmin.BadPassword("12345678", "12345678"), null);
            Check("utente senza PC", ShareAdmin.UserPart(@"TER-NB-MC\mauro"), "mauro");
            Check("utente già senza PC", ShareAdmin.UserPart("Everyone"), "Everyone");

            Section("testi per PowerShell");
            Check("apice", ShareAdmin.Ps("L'archivio"), "'L''archivio'");
            Check("apice tipografico", ShareAdmin.Ps("L\u2019archivio"), "'L\u2019\u2019archivio'");
            Check("dollaro resta testo", ShareAdmin.Ps("$env:x"), "'$env:x'");

            Section("stato della rete");
            var st = ShareAdmin.ParseStatus(Status1);
            Check("reti lette", st.Nets.Count, 2);
            Check("conta solo quella con Internet", string.Join(",", st.Main.Select(n => n.Name)), "Casa-WiFi");
            Check("nessuna rete pubblica che conti", st.PublicNets.Count, 0);
            Check("firewall: regole trovate", st.FwKnown, true);
            Check("firewall: spente", st.FwOn, false);
            Check("servizio Server", st.Server, "Running");
            Check("condivisioni", string.Join(",", st.Shares.Select(s => s.Name)), "Foto,Lavoro,Pubblica");
            Check("sola lettura", st.Shares[0].Writable, false);
            Check("lettura e scrittura", st.Shares[1].Writable, true);
            Check("utenti", string.Join(",", st.Shares[1].Users), "mauro,condivisione");
            Check("Everyone", string.Join(",", st.Shares[2].Users), "Everyone");
            Check("indirizzo", st.Shares[0].Unc, @"\\" + Environment.MachineName + @"\Foto");
            Check("letto tutto", st.Error, "");
            Check("risposta troncata", ShareAdmin.ParseStatus("NET|1|Private|Internet|a|b").Error.Length > 0, true);
            var pub = ShareAdmin.ParseStatus("NET|7|Public|Internet|Bar|Wi-Fi\nFW|1|1\nSRV|Running\nEND");
            Check("rete pubblica", string.Join(",", pub.PublicNets.Select(n => n.Index)), "7");
            var desc = ShareAdmin.Describe(pub);
            Check("descrizione: rete pubblica da sistemare", desc[0].Item2, false);
            Check("descrizione: firewall a posto", desc[1].Item2, true);
            var dom = ShareAdmin.ParseStatus("NET|3|DomainAuthenticated|Internet|corp.local|Ethernet\nFW|1|1\nSRV|Running\nEND");
            Check("rete aziendale", dom.Domain, true);
            Check("descrizione del firewall spento", ShareAdmin.Describe(st).Last().Item2, false);
            var stopped = ShareAdmin.ParseStatus("NET|3|Private|Internet|Casa|Wi-Fi\nFW|1|1\nSRV|Stopped\nEND");
            Check("servizio fermo segnalato", ShareAdmin.Describe(stopped).Count, 3);

            Section("utente da eliminare");
            Check("usato anche da un'altra condivisione", ShareAdmin.OrphanUser(st.Shares[0], st.Shares, new[] { "mauro" }), null);
            Check("creato da CorbolFile e usato solo qui", ShareAdmin.OrphanUser(st.Shares[1], st.Shares, new[] { "condivisione" }), "condivisione");
            Check("non creato da CorbolFile", ShareAdmin.OrphanUser(st.Shares[2], st.Shares, new[] { "condivisione" }), null);

            Section("script da amministratore");
            byte[] entropy;
            var req = new ShareRequest { Path = @"D:\L'archivio", Name = "Archivio", Account = Environment.MachineName + @"\condivisione", Write = false, NewUser = true, Password = "Segreta-123!" };
            string script = ShareAdmin.ShareScript(req, @"C:\Temp\r.txt", out entropy);
            Check("la password non c'è in chiaro", script.Contains("Segreta-123!"), false);
            Check("sola lettura", script.Contains("-ReadAccess $acc"), true);
            Check("mai Everyone", script.Contains("Everyone"), false);
            Check("percorso con l'apice", script.Contains(@"'D:\L''archivio'"), true);
            Check("permessi di lettura della cartella", script.Contains(":(OI)(CI)RX"), true);
            Check("utente nascosto all'accesso", script.Contains("SpecialAccounts\\UserList"), true);
            Check("niente rete privata non chiesta", script.Contains("Set-NetConnectionProfile"), false);
            Check("firewall solo per le reti private", script.Contains("-match 'Private'"), true);
            var enc = System.Text.RegularExpressions.Regex.Match(script, @"FromBase64String\('([^']+)'\), \[Convert\]::FromBase64String\('([^']+)'\)");
            Check("password cifrata presente", enc.Success, true);
            if (enc.Success)
            {
                var plain = System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(enc.Groups[1].Value), Convert.FromBase64String(enc.Groups[2].Value), System.Security.Cryptography.DataProtectionScope.LocalMachine);
                Check("si decifra con l'entropy dello script", System.Text.Encoding.UTF8.GetString(plain), "Segreta-123!");
            }
            var req2 = new ShareRequest { Path = @"D:\Lavoro", Name = "Lavoro", Account = @"TER-NB-MC\mauro", Write = true, MakePrivate = true, PrivateIndexes = new List<string> { "7" } };
            string s2 = ShareAdmin.ShareScript(req2, @"C:\Temp\r.txt", out entropy);
            Check("lettura e scrittura", s2.Contains("-ChangeAccess $acc"), true);
            Check("utente esistente: nessun utente nuovo", s2.Contains("New-LocalUser"), false);
            Check("utente esistente: permessi della cartella invariati", s2.Contains("icacls"), false);
            Check("rete resa privata", s2.Contains("Set-NetConnectionProfile -InterfaceIndex 7 -NetworkCategory Private"), true);
            bool threw = false;
            try { ShareAdmin.ShareScript(new ShareRequest { Path = "D:\\x", Name = "x", Account = "a\\b", MakePrivate = true, PrivateIndexes = new List<string> { "7; rm" } }, "r", out entropy); }
            catch (FormatException) { threw = true; }
            Check("indice di rete non numerico rifiutato", threw, true);
            string un = ShareAdmin.UnshareScript(st.Shares[1], "condivisione", @"C:\Temp\r.txt");
            Check("smetti: rimuove la condivisione", un.Contains("Remove-SmbShare -Name 'Lavoro' -Force"), true);
            Check("smetti: elimina l'utente", un.Contains("Remove-LocalUser"), true);
            Check("smetti senza utente", ShareAdmin.UnshareScript(st.Shares[0], null, "r").Contains("Remove-LocalUser"), false);
        }

        static void Photo(System.Windows.Forms.Form f, string file, Action<System.Windows.Forms.Form> act)
        {
            f.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            f.Location = new System.Drawing.Point(-5000, -5000);
            f.Show();
            for (int i = 0; i < 10; i++) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(20); }
            if (act != null) { act(f); for (int i = 0; i < 10; i++) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(20); } }
            using (var bmp = new System.Drawing.Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
            f.Close();
            f.Dispose();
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
            var sw0 = System.Diagnostics.Stopwatch.StartNew();
            var st = ShareAdmin.Status();
            Console.WriteLine("Stato in " + sw0.ElapsedMilliseconds + " ms" + (st.Error.Length > 0 ? ", errore: " + st.Error : ""));
            foreach (var n in st.Nets) Console.WriteLine("  rete " + n.Index + " " + n.Category + " " + n.Connectivity + " «" + n.Name + "» " + n.Alias);
            Console.WriteLine("  firewall: regole " + st.FwKnown + ", attive " + st.FwOn + "; Server: " + st.Server);
            foreach (var s in st.Shares) Console.WriteLine("  condivisa " + s.Unc + " = " + s.Path + " (" + string.Join(", ", s.Users) + (s.Writable ? ", scrittura" : "") + ")");
            foreach (var d in ShareAdmin.Describe(st)) Console.WriteLine("  " + (d.Item2 ? "ok " : "!  ") + d.Item1);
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
