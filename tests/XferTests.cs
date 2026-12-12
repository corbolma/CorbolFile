// Test dell'invio diretto tra due CorbolFile (Transfer.cs): nomi, elenco, cifratura e trasferimenti veri su 127.0.0.1.
// Fanno parte di test-net.bat (NetTests chiama XferTests.Run). Lavorano in una cartella temporanea che poi cancellano.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace CorbolFile
{
    static class XferTests
    {
        static Action<string, object, object> Check;

        public static void Run(Action<string> section, Action<string, object, object> check)
        {
            Check = check;
            sectionAct = section;

            section("nomi arrivati dalla rete");
            Check("semplice", Xfer.SafeRel("Foto\\mare.jpg"), "Foto\\mare.jpg");
            Check("barre normali", Xfer.SafeRel("Foto/mare.jpg"), "Foto\\mare.jpg");
            Check("risale con ..", Xfer.SafeRel("..\\Windows\\x.dll"), null);
            Check(".. in mezzo", Xfer.SafeRel("Foto\\..\\..\\x"), null);
            Check("percorso assoluto", Xfer.SafeRel("C:\\Windows\\x"), null);
            Check("percorso di rete", Xfer.SafeRel("\\\\PC\\c$\\x"), null);
            Check("radice", Xfer.SafeRel("\\x"), null);
            Check("flusso alternativo", Xfer.SafeRel("a.txt:segreto"), null);
            Check("nome riservato", Xfer.SafeRel("Foto\\CON"), null);
            Check("nome riservato con estensione", Xfer.SafeRel("nul.txt"), null);
            Check("punto finale", Xfer.SafeRel("Foto."), null);
            Check("spazio finale", Xfer.SafeRel("Foto \\a"), null);
            Check("doppia barra", Xfer.SafeRel("Foto\\\\a"), null);
            Check("carattere vietato", Xfer.SafeRel("a<b"), null);
            Check("vuoto", Xfer.SafeRel(""), null);
            Check("CONSOLE va bene", Xfer.SafeRel("CONSOLE.txt"), "CONSOLE.txt");
            Check("accenti", Xfer.SafeRel("Città\\perché.txt"), "Città\\perché.txt");

            section("nomi liberi");
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"D:\R\a.txt", @"D:\R\a (2).txt", @"D:\R\Foto" };
            Check("file libero", Xfer.Unique(@"D:\R", "b.txt", false, taken.Contains), @"D:\R\b.txt");
            Check("file occupato", Xfer.Unique(@"D:\R", "a.txt", false, taken.Contains), @"D:\R\a (3).txt");
            Check("cartella occupata", Xfer.Unique(@"D:\R", "Foto", true, taken.Contains), @"D:\R\Foto (2)");
            Check("cartella con un punto", Xfer.Unique(@"D:\R", "v1.2", true, p => p == @"D:\R\v1.2"), @"D:\R\v1.2 (2)");

            section("indirizzi e codice");
            string h; int port;
            Check("IP", Xfer.ParseTarget("192.168.1.7", out h, out port) && h == "192.168.1.7" && port == Xfer.TcpPort, true);
            Check("IP e porta", Xfer.ParseTarget("192.168.1.7:47900", out h, out port) && port == 47900, true);
            Check("nome con \\\\", Xfer.ParseTarget(@"\\PcLavoro", out h, out port) && h == "PcLavoro", true);
            Check("porta sbagliata", Xfer.ParseTarget("1.2.3.4:99999", out h, out port), false);
            Check("vuoto", Xfer.ParseTarget(" ", out h, out port), false);
            Check("codice", Xfer.FormatCode("482913"), "482 913");
            var peer = Xfer.ParseAnswer(Xfer.AnswerText("PcLavoro", "mario", 47810), "192.168.1.7");
            Check("risposta letta", peer != null && peer.Name == "PcLavoro" && peer.User == "mario" && peer.Port == 47810 && peer.Ip == "192.168.1.7", true);
            Check("risposta estranea", Xfer.ParseAnswer("CIAO|x|y|1", "1.2.3.4"), null);
            Check("porta fuori misura", Xfer.ParseAnswer("CORBOLFILE!1|a|b|70000", "1.2.3.4"), null);

            section("elenco dei file");
            Check("elenco vuoto", Bad(new byte[] { 0, 0, 0, 0 }), true);
            Check("voce che risale", Bad(List(Tuple.Create("..\\x", false, 1L))), true);
            Check("file dentro una cartella non annunciata", Bad(List(Tuple.Create("Foto\\a.jpg", false, 1L))), true);
            Check("doppione", Bad(List(Tuple.Create("a.txt", false, 1L), Tuple.Create("A.TXT", false, 1L))), true);
            Check("dimensione negativa", Bad(List(Tuple.Create("a.txt", false, -5L))), true);
            Check("cartella con dimensione", Bad(List(Tuple.Create("Foto", true, 9L))), true);
            Check("troncato", Bad(List(Tuple.Create("a.txt", false, 1L)).Take(10).ToArray()), true);
            Check("in più alla fine", Bad(List(Tuple.Create("a.txt", false, 1L)).Concat(new byte[] { 1 }).ToArray()), true);
            Check("valido", Xfer.ReadList(List(Tuple.Create("Foto", true, 0L), Tuple.Create("Foto\\a.jpg", false, 3L))).Count, 2);

            section("cifratura");
            using (var a = new XferCrypto())
            using (var b = new XferCrypto())
            using (var c = new XferCrypto())
            {
                var pa = a.PublicKey; var pb = b.PublicKey;
                a.Derive(pb, true); b.Derive(pa, false);
                Check("stesso codice sui due PC", a.Code, b.Code);
                Check("codice di 6 cifre", a.Code.Length == 6 && a.Code.All(char.IsDigit), true);
                c.Derive(pb, true);
                Check("con un altro PC il codice cambia", c.Code != a.Code, true);
                var msg = Encoding.UTF8.GetBytes("ciao dal PC di lavoro");
                byte t;
                var f1 = a.Seal(Xfer.Data, msg, 0, msg.Length);
                Check("si legge", Encoding.UTF8.GetString(b.Open(f1, out t)), "ciao dal PC di lavoro");
                Check("tipo", t, Xfer.Data);
                Check("non c'è in chiaro", Encoding.UTF8.GetString(f1).Contains("ciao"), false);
                Check("ripetuto: rifiutato", Throws(() => b.Open(f1, out t)), true);
                var f2 = a.Seal(Xfer.Data, msg, 0, msg.Length);
                var f3 = a.Seal(Xfer.Data, msg, 0, msg.Length);
                Check("fuori ordine: rifiutato", Throws(() => b.Open(f3, out t)), true);
                using (var a2 = new XferCrypto())
                using (var b2 = new XferCrypto())
                {
                    var k1 = a2.PublicKey; a2.Derive(b2.PublicKey, true); b2.Derive(k1, false);
                    var g = a2.Seal(Xfer.Data, msg, 0, msg.Length);
                    g[20] ^= 1;
                    Check("un bit cambiato: rifiutato", Throws(() => b2.Open(g, out t)), true);
                    var g2 = a2.Seal(Xfer.Data, msg, 0, msg.Length);
                    g2[0] = Xfer.Done;
                    Check("tipo cambiato: rifiutato", Throws(() => b2.Open(g2, out t)), true);
                    var back = b2.Seal(Xfer.Ack, new byte[0], 0, 0);
                    Check("i messaggi di chi riceve li legge chi invia", Throws(() => a2.Open(back, out t)) == false && t == Xfer.Ack, true);
                }
                Check("chiave dell'altro di misura sbagliata", Throws(() => new XferCrypto().Derive(new byte[10], true)), true);
            }

            Transfers();
        }

        static byte[] List(params Tuple<string, bool, long>[] items)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write(items.Length);
                foreach (var i in items) { w.Write(i.Item1); w.Write(i.Item2); w.Write(i.Item3); w.Write(DateTime.UtcNow.Ticks); }
                w.Flush();
                return ms.ToArray();
            }
        }

        static bool Bad(byte[] data) { return Throws(() => Xfer.ReadList(data)); }

        static bool Throws(Action a) { try { a(); return false; } catch { return true; } }

        // ---------- trasferimenti veri su 127.0.0.1 ----------

        static void Transfers()
        {
            string root = Path.Combine(Path.GetTempPath(), "CorbolFile-xfer-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string src = Path.Combine(root, "src"), dst = Path.Combine(root, "dst");
            try
            {
                Directory.CreateDirectory(Path.Combine(src, "Foto", "Mare"));
                Directory.CreateDirectory(Path.Combine(src, "Foto", "Vuota"));
                var big = new byte[3 * 1024 * 1024 + 123];
                new Random(7).NextBytes(big);
                File.WriteAllBytes(Path.Combine(src, "Foto", "Mare", "grande.bin"), big);
                File.WriteAllText(Path.Combine(src, "Foto", "Mare", "città.txt"), "spiaggia", Encoding.UTF8);
                File.WriteAllBytes(Path.Combine(src, "Foto", "vuoto.txt"), new byte[0]);
                File.WriteAllText(Path.Combine(src, "nota.txt"), "ciao", Encoding.UTF8);
                var old = new DateTime(2020, 5, 17, 10, 30, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(Path.Combine(src, "nota.txt"), old);
                Directory.CreateDirectory(Path.Combine(dst, "Foto"));   // c'è già: deve arrivare "Foto (2)"
                File.WriteAllText(Path.Combine(dst, "nota.txt"), "vecchia");

                section_("trasferimento su 127.0.0.1");
                var items = Xfer.BuildList(new[] { Path.Combine(src, "Foto"), Path.Combine(src, "nota.txt") });
                Check("elenco: cartelle e file", items.Count, 7);
                Check("elenco: le cartelle prima del contenuto", items[0].Rel + "|" + items[1].Rel, "Foto|Foto\\Mare");

                using (var rx = new XferReceiver { Dest = dst, Name = "RICEVENTE", User = "test" })
                {
                    string rxCode = null;
                    XferResult rxRes = null;
                    var done = new ManualResetEvent(false);
                    rx.Ask = o => { rxCode = o.Code; return o.Files == 4; };
                    rx.Finished = r => { rxRes = r; done.Set(); };
                    rx.Start(0, 0);
                    Check("porta scelta", rx.Port > 0, true);

                    var peers = Xfer.Discover(rx.UdpPort, 800, new[] { IPAddress.Loopback });
                    Check("ricerca: trovato", peers.Count == 1 && peers[0].Name == "RICEVENTE" && peers[0].Port == rx.Port, true);

                    string txCode = null, txName = null;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var res = new XferSender().Send("127.0.0.1", rx.Port, items, (code, name) => { txCode = code; txName = name; }, null);
                    done.WaitOne(10000);
                    Check("inviato", res.Ok && res.Files == 4 && res.Bytes == items.Where(i => !i.Dir).Sum(i => i.Size), true);
                    Check("nome di chi riceve", txName, "RICEVENTE");
                    Check("stesso codice", txCode != null && txCode == rxCode, true);
                    Check("ricevuto", rxRes != null && rxRes.Ok && rxRes.Files == 4, true);
                    Check("cartella già presente: Foto (2)", Directory.Exists(Path.Combine(dst, "Foto (2)", "Mare")), true);
                    Check("la cartella vecchia resta vuota", Directory.GetFileSystemEntries(Path.Combine(dst, "Foto")).Length, 0);
                    Check("file grande identico", File.ReadAllBytes(Path.Combine(dst, "Foto (2)", "Mare", "grande.bin")).SequenceEqual(big), true);
                    Check("nome con accento", File.ReadAllText(Path.Combine(dst, "Foto (2)", "Mare", "città.txt")), "spiaggia");
                    Check("file vuoto", new FileInfo(Path.Combine(dst, "Foto (2)", "vuoto.txt")).Length, 0L);
                    Check("cartella vuota", Directory.Exists(Path.Combine(dst, "Foto (2)", "Vuota")), true);
                    Check("non sovrascrive", File.ReadAllText(Path.Combine(dst, "nota.txt")), "vecchia");
                    Check("nota (2).txt", File.ReadAllText(Path.Combine(dst, "nota (2).txt")), "ciao");
                    Check("data di modifica", File.GetLastWriteTimeUtc(Path.Combine(dst, "nota (2).txt")), old);
                    Check("nessun .part rimasto", Directory.GetFiles(dst, "*.part", SearchOption.AllDirectories).Length, 0);
                    Check("cartelle in cima", string.Join(",", rxRes.TopPaths.Select(Path.GetFileName)), "Foto (2),nota (2).txt");
                    Console.WriteLine("    (3 MB su 127.0.0.1 in " + sw.ElapsedMilliseconds + " ms)");

                    section_("rifiuto, annullamento, elenco cattivo");
                    done.Reset();
                    rx.Ask = o => false;
                    Check("rifiutato", Throws(() => new XferSender().Send("127.0.0.1", rx.Port, items, null, null)), true);
                    try { new XferSender().Send("127.0.0.1", rx.Port, items, null, null); }
                    catch (Exception ex) { Check("rifiuto riconosciuto", ex is XferRefused, true); }
                    done.WaitOne(5000);

                    done.Reset();
                    rx.Ask = o => true;
                    Func<int> full = () => Directory.GetFiles(dst, "*", SearchOption.AllDirectories).Count(x => new FileInfo(x).Length > 0);
                    int before = full();
                    var snd = new XferSender();
                    bool cancelled = Throws(() => snd.Send("127.0.0.1", rx.Port, items, (c, n) => snd.Cancelled = true, null));
                    done.WaitOne(5000);
                    Check("annullato da chi invia", cancelled, true);
                    Check("chi riceve lo sa", rxRes != null && !rxRes.Ok && rxRes.Error.Length > 0, true);
                    Check("nessun .part dopo l'annullamento", Directory.GetFiles(dst, "*.part", SearchOption.AllDirectories).Length, 0);
                    Check("nessun file in più dopo l'annullamento", full(), before);

                    // un "CorbolFile" cattivo che manda un nome che risale
                    done.Reset();
                    bool asked = false;
                    rx.Ask = o => { asked = true; return true; };
                    var tcp = new TcpClient();
                    tcp.Connect(IPAddress.Loopback, rx.Port);
                    using (var ch = new XferChannel(tcp))
                    {
                        ch.Timeout = 5000;
                        ch.SendHello("CATTIVO", 1);
                        ch.ReadHello(2, true);
                        ch.Send(Xfer.Manifest, List(Tuple.Create("..\\..\\evil.txt", false, 4L)));
                        done.WaitOne(5000);
                    }
                    Check("elenco cattivo: non chiede nemmeno", asked, false);
                    Check("elenco cattivo: nessun file fuori", File.Exists(Path.Combine(root, "evil.txt")) || File.Exists(Path.Combine(Path.GetTempPath(), "evil.txt")), false);

                    // uno sconosciuto che si collega e non dice niente non blocca il ricevitore
                    var mute = new TcpClient();
                    mute.Connect(IPAddress.Loopback, rx.Port);
                    mute.Close();
                    Thread.Sleep(200);
                    done.Reset();
                    rx.Ask = o => true;
                    var again = new XferSender().Send("127.0.0.1", rx.Port, Xfer.BuildList(new[] { Path.Combine(src, "nota.txt") }), null, null);
                    Check("dopo un collegamento muto riceve ancora", again.Ok, true);
                    done.WaitOne(5000);
                }
                Check("porta chiusa: messaggio chiaro", Throws(() => new XferSender().Send("127.0.0.1", 1, new List<XferItem>(), null, null)), true);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        static Action<string> sectionAct;
        static void section_(string s) { if (sectionAct != null) sectionAct(s); }
    }
}
