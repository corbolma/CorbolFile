// Invio diretto di file e cartelle da CorbolFile a CorbolFile sulla rete locale ("Invia a un PC...", "Ricevi file...").
// - Chi riceve ascolta solo mentre la sua finestra è aperta (al massimo 10 minuti alla volta) e solo su una rete privata;
//   risponde alla ricerca dei PC (UDP 47811) e accetta un collegamento alla volta (TCP 47810, o un'altra porta se è occupata).
// - Le due app si scambiano una chiave ECDH (P-256): dalla chiave comune nascono le chiavi di cifratura e un codice di
//   6 cifre che compare su entrambi i PC. Chi riceve accetta solo se il codice è lo stesso: così nessuno in mezzo può
//   fingersi l'altro PC.
// - Ogni blocco è cifrato (AES-256-CBC) e firmato (HMAC-SHA256, con il numero d'ordine del blocco): un blocco cambiato,
//   ripetuto o spostato interrompe il trasferimento.
// - Chi riceve controlla ogni nome (niente "..", percorsi assoluti, nomi riservati di Windows), non sovrascrive mai
//   (aggiunge " (2)") e scrive in un file .part che rinomina solo a file completo.
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace CorbolFile
{
    class XferItem
    {
        public string Rel = "";          // percorso relativo con "\" (la prima parte è il nome scelto da chi invia)
        public bool Dir;
        public long Size;
        public long MtimeUtc;            // ticks
        public string Src;               // solo da chi invia: il file sul disco
    }

    class XferPeer
    {
        public string Name = "", User = "", Ip = "";
        public int Port;
        public string Display { get { return Name + (User.Length > 0 ? " · " + User : ""); } }
    }

    class XferOffer
    {
        public string From = "", Ip = "", Code = "", Dest = "";
        public List<XferItem> Items = new List<XferItem>();
        public long Total { get { return Items.Where(i => !i.Dir).Sum(i => i.Size); } }
        public int Files { get { return Items.Count(i => !i.Dir); } }
        public List<string> TopNames { get { return Items.Select(i => i.Rel.Split('\\')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); } }
    }

    class XferProgress
    {
        public long Done, Total;
        public string Current = "";
    }

    class XferResult
    {
        public bool Ok, Refused;
        public string Error = "", From = "";
        public int Files;
        public long Bytes;
        public List<string> TopPaths = new List<string>();
    }

    class XferRefused : Exception { public XferRefused(string m) : base(m) { } }

    static class Xfer
    {
        public const int TcpPort = 47810, UdpPort = 47811;
        public const int Chunk = 256 * 1024, MaxFrame = 1024 * 1024, MaxItems = 200000;
        public const int ListenMinutes = 10;
        public const string FirewallRule = "CorbolFile - ricevi file";
        const string Ask = "CORBOLFILE?1", Answer = "CORBOLFILE!1";

        public const byte Manifest = 2, Decision = 3, Data = 5, Done = 7, Cancel = 8, Ack = 9;

        // ---------- nomi e percorsi (provati da tests\NetTests.cs) ----------

        static readonly string[] Reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
                                              "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        // Un percorso relativo arrivato dalla rete: null se non è sicuro
        public static string SafeRel(string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.Length > 1000) return null;
            rel = rel.Replace('/', '\\');
            if (rel.StartsWith("\\") || rel.IndexOf(':') >= 0) return null;
            var bad = Path.GetInvalidFileNameChars();
            var parts = rel.Split('\\');
            if (parts.Length > 64) return null;
            foreach (var p in parts)
            {
                if (p.Length == 0 || p == "." || p == ".." || p.Length > 255) return null;
                if (p.IndexOfAny(bad) >= 0) return null;
                if (p.TrimEnd(' ', '.') != p || p.TrimStart(' ') != p) return null;   // Windows toglierebbe spazi e punti: due nomi per lo stesso file
                string stem = p.Split('.')[0].ToUpperInvariant();
                if (Reserved.Contains(stem)) return null;
            }
            return string.Join("\\", parts);
        }

        // "a.txt" -> "a (2).txt" finché il nome non è libero; le cartelle non hanno estensione
        public static string Unique(string dir, string name, bool isDir, Func<string, bool> exists)
        {
            string path = Path.Combine(dir, name);
            if (!exists(path)) return path;
            string stem = isDir ? name : Path.GetFileNameWithoutExtension(name), ext = isDir ? "" : Path.GetExtension(name);
            for (int i = 2; ; i++)
            {
                path = Path.Combine(dir, stem + " (" + i + ")" + ext);
                if (!exists(path)) return path;
            }
        }

        static bool Exists(string p) { return File.Exists(p) || Directory.Exists(p); }

        public static string FormatCode(string code) { return code.Length == 6 ? code.Substring(0, 3) + " " + code.Substring(3) : code; }

        // Cartella dove arrivano i file: Download\Ricevuti, a meno che non se ne sia scelta un'altra
        public static string Inbox
        {
            get
            {
                string s = Settings.Get("xfer.dir", "");
                return s.Length > 0 ? s : Path.Combine(Shell.Downloads, L.T("Ricevuti", "Received"));
            }
            set { Settings.Set("xfer.dir", value ?? ""); Settings.Save(); }
        }

        // ---------- elenco da inviare ----------

        public static List<XferItem> BuildList(IEnumerable<string> paths)
        {
            var list = new List<XferItem>();
            foreach (var raw in paths)
            {
                string p = raw.TrimEnd('\\');
                string name = Path.GetFileName(p);
                if (string.IsNullOrEmpty(name)) continue;   // un disco intero non si invia
                if (Directory.Exists(p)) AddDir(list, p, name);
                else if (File.Exists(p)) AddFile(list, p, name);
            }
            return list;
        }

        static void AddFile(List<XferItem> list, string path, string rel)
        {
            if (list.Count >= MaxItems) throw new IOException(L.F("Troppi file (più di {0}).", "Too many files (more than {0}).", MaxItems));
            var fi = new FileInfo(path);
            list.Add(new XferItem { Rel = rel, Size = fi.Length, MtimeUtc = fi.LastWriteTimeUtc.Ticks, Src = path });
        }

        static void AddDir(List<XferItem> list, string path, string rel)
        {
            if (list.Count >= MaxItems) throw new IOException(L.F("Troppi file (più di {0}).", "Too many files (more than {0}).", MaxItems));
            list.Add(new XferItem { Rel = rel, Dir = true, MtimeUtc = Directory.GetLastWriteTimeUtc(path).Ticks, Src = path });
            foreach (var d in Directory.GetDirectories(path).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                // collegamenti e giunzioni no: potrebbero girare in tondo
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                AddDir(list, d, rel + "\\" + Path.GetFileName(d));
            }
            foreach (var f in Directory.GetFiles(path).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) AddFile(list, f, rel + "\\" + Path.GetFileName(f));
        }

        public static byte[] WriteList(List<XferItem> items)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write(items.Count);
                foreach (var i in items) { w.Write(i.Rel); w.Write(i.Dir); w.Write(i.Size); w.Write(i.MtimeUtc); }
                w.Flush();
                return ms.ToArray();
            }
        }

        // L'elenco arrivato dalla rete, controllato voce per voce; eccezione se qualcosa non va
        public static List<XferItem> ReadList(byte[] data)
        {
            var bad = new InvalidDataException(L.T("L'elenco dei file ricevuto non è valido.", "The received file list is not valid."));
            var list = new List<XferItem>();
            try
            {
                using (var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
                {
                    int n = r.ReadInt32();
                    if (n < 1 || n > MaxItems) throw bad;
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int k = 0; k < n; k++)
                    {
                        var it = new XferItem { Rel = r.ReadString(), Dir = r.ReadBoolean(), Size = r.ReadInt64(), MtimeUtc = r.ReadInt64() };
                        it.Rel = SafeRel(it.Rel);
                        if (it.Rel == null || it.Size < 0 || (it.Dir && it.Size != 0) || !seen.Add(it.Rel)) throw bad;
                        // ogni voce dentro una cartella arriva dopo la sua cartella
                        int cut = it.Rel.LastIndexOf('\\');
                        if (cut > 0 && !list.Any(x => x.Dir && string.Equals(x.Rel, it.Rel.Substring(0, cut), StringComparison.OrdinalIgnoreCase))) throw bad;
                        list.Add(it);
                    }
                    if (r.BaseStream.Position != r.BaseStream.Length) throw bad;
                }
            }
            catch (EndOfStreamException) { throw bad; }
            return list;
        }

        // ---------- ricerca dei PC ----------

        public static string AnswerText(string name, string user, int port) { return Answer + "|" + name.Replace("|", " ") + "|" + user.Replace("|", " ") + "|" + port; }

        public static XferPeer ParseAnswer(string text, string ip)
        {
            var c = (text ?? "").Split('|');
            int port;
            if (c.Length < 4 || c[0] != Answer || !int.TryParse(c[3], out port) || port <= 0 || port > 65535) return null;
            return new XferPeer { Name = c[1], User = c[2], Ip = ip, Port = port };
        }

        // Indirizzi di broadcast delle schede di rete attive (192.168.1.255 ecc.)
        public static List<IPAddress> Broadcasts()
        {
            var res = new List<IPAddress>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        var a = ua.Address.GetAddressBytes(); var m = ua.IPv4Mask.GetAddressBytes();
                        if (a[0] == 169 && a[1] == 254) continue;
                        var b = new byte[4];
                        for (int i = 0; i < 4; i++) b[i] = (byte)(a[i] | ~m[i]);
                        var ip = new IPAddress(b);
                        if (!res.Contains(ip)) res.Add(ip);
                    }
                }
            }
            catch { }
            res.Add(IPAddress.Broadcast);
            return res;
        }

        // Chiede chi è in ascolto e raccoglie le risposte per waitMs
        public static List<XferPeer> Discover(int udpPort, int waitMs, IEnumerable<IPAddress> targets)
        {
            var found = new List<XferPeer>();
            using (var u = new UdpClient(0) { EnableBroadcast = true })
            {
                var msg = Encoding.UTF8.GetBytes(Ask);
                foreach (var t in targets) try { u.Send(msg, msg.Length, new IPEndPoint(t, udpPort)); } catch { }
                var until = DateTime.UtcNow.AddMilliseconds(waitMs);
                while (true)
                {
                    int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0) break;
                    u.Client.ReceiveTimeout = left;
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        var data = u.Receive(ref from);
                        var p = ParseAnswer(Encoding.UTF8.GetString(data), from.Address.ToString());
                        if (p != null && !found.Any(f => f.Ip == p.Ip && f.Port == p.Port)) found.Add(p);
                    }
                    catch (SocketException) { break; }
                }
            }
            return found.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // "192.168.1.7" o "192.168.1.7:47900" o "PC-UFFICIO"
        public static bool ParseTarget(string text, out string host, out int port)
        {
            host = (text ?? "").Trim().TrimStart('\\', '/'); port = TcpPort;
            if (host.Length == 0) return false;
            int colon = host.LastIndexOf(':');
            if (colon > 0 && host.IndexOf(':') == colon)
            {
                if (!int.TryParse(host.Substring(colon + 1), out port) || port <= 0 || port > 65535) return false;
                host = host.Substring(0, colon);
            }
            return host.Length > 0 && host.IndexOfAny(new[] { ' ', '\\', '/' }) < 0;
        }

        // ---------- utili per i flussi ----------

        public static void ReadFull(Stream s, byte[] b, int off, int n)
        {
            while (n > 0)
            {
                int r = s.Read(b, off, n);
                if (r <= 0) throw new IOException(L.T("Il collegamento si è interrotto.", "The connection was lost."));
                off += r; n -= r;
            }
        }

        public static void PutInt(byte[] b, int off, long v, int bytes)
        {
            for (int i = bytes - 1; i >= 0; i--) { b[off + i] = (byte)v; v >>= 8; }
        }

        public static int GetInt(byte[] b, int off)
        {
            return (b[off] << 24) | (b[off + 1] << 16) | (b[off + 2] << 8) | b[off + 3];
        }
    }

    // Chiavi e cifratura di un collegamento
    class XferCrypto : IDisposable
    {
        readonly ECDiffieHellmanCng ecdh = new ECDiffieHellmanCng(256);
        byte[] encOut, macOut, encIn, macIn;
        long seqOut, seqIn;
        public string Code { get; private set; }
        public byte[] PublicKey { get { return ecdh.PublicKey.ToByteArray(); } }

        public void Derive(byte[] other, bool sender)
        {
            if (other == null || other.Length != 72) throw new InvalidDataException(L.T("Chiave non valida dall'altro PC.", "Invalid key from the other PC."));
            byte[] secret;
            using (var k = ECDiffieHellmanCngPublicKey.FromByteArray(other, CngKeyBlobFormat.EccPublicBlob)) secret = ecdh.DeriveKeyMaterial(k);
            byte[] mine = PublicKey;
            byte[] tr = (sender ? mine : other).Concat(sender ? other : mine).ToArray();
            Func<string, byte[]> key = label => { using (var h = new HMACSHA256(secret)) return h.ComputeHash(Encoding.ASCII.GetBytes(label).Concat(tr).ToArray()); };
            byte[] s2rE = key("s2r-enc"), s2rM = key("s2r-mac"), r2sE = key("r2s-enc"), r2sM = key("r2s-mac");
            encOut = sender ? s2rE : r2sE; macOut = sender ? s2rM : r2sM;
            encIn = sender ? r2sE : s2rE; macIn = sender ? r2sM : s2rM;
            var c = key("code");
            uint v = ((uint)c[0] << 24) | ((uint)c[1] << 16) | ((uint)c[2] << 8) | c[3];
            Code = (v % 1000000).ToString("000000");
        }

        // Corpo del messaggio: tipo, IV, testo cifrato, HMAC(numero d'ordine, tipo, IV, testo cifrato)
        public byte[] Seal(byte type, byte[] data, int off, int count)
        {
            var iv = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(iv);
            byte[] ct;
            using (var aes = new AesCryptoServiceProvider { Key = encOut, IV = iv, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 })
            using (var e = aes.CreateEncryptor()) ct = e.TransformFinalBlock(data, off, count);
            var body = new byte[1 + 16 + ct.Length + 32];
            body[0] = type;
            Buffer.BlockCopy(iv, 0, body, 1, 16);
            Buffer.BlockCopy(ct, 0, body, 17, ct.Length);
            var mac = Mac(macOut, seqOut++, body, 1 + 16 + ct.Length);
            Buffer.BlockCopy(mac, 0, body, 17 + ct.Length, 32);
            return body;
        }

        public byte[] Open(byte[] body, out byte type)
        {
            if (body.Length < 1 + 16 + 16 + 32) throw new InvalidDataException(L.T("Dati non validi dall'altro PC.", "Invalid data from the other PC."));
            int n = body.Length - 32;
            var mac = Mac(macIn, seqIn, body, n);
            int diff = 0;
            for (int i = 0; i < 32; i++) diff |= mac[i] ^ body[n + i];
            if (diff == 0) seqIn++;   // il numero d'ordine avanza solo con un blocco buono
            else throw new CryptographicException(L.T("I dati arrivati sono stati alterati o non vengono dall'altro PC: trasferimento interrotto.",
                                                                 "The data received was altered or does not come from the other PC: transfer stopped."));
            type = body[0];
            var iv = new byte[16];
            Buffer.BlockCopy(body, 1, iv, 0, 16);
            using (var aes = new AesCryptoServiceProvider { Key = encIn, IV = iv, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 })
            using (var d = aes.CreateDecryptor()) return d.TransformFinalBlock(body, 17, n - 17);
        }

        static byte[] Mac(byte[] key, long seq, byte[] body, int count)
        {
            using (var h = new HMACSHA256(key))
            {
                var s = new byte[8];
                Xfer.PutInt(s, 0, seq, 8);
                h.TransformBlock(s, 0, 8, null, 0);
                h.TransformFinalBlock(body, 0, count);
                return h.Hash;
            }
        }

        public void Dispose() { ecdh.Dispose(); }
    }

    // Un collegamento: presentazione in chiaro (nome e chiave pubblica), poi solo messaggi cifrati
    class XferChannel : IDisposable
    {
        readonly TcpClient tcp;
        readonly NetworkStream ns;
        public readonly XferCrypto Crypto = new XferCrypto();
        public string Remote { get; private set; }

        public XferChannel(TcpClient c)
        {
            tcp = c;
            tcp.NoDelay = true;
            ns = c.GetStream();
            try { Remote = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString(); } catch { Remote = ""; }
        }

        public int Timeout { set { ns.ReadTimeout = value; ns.WriteTimeout = Math.Max(value, 60000); } }

        public void SendHello(string name, byte role)
        {
            var nb = Encoding.UTF8.GetBytes(name.Length > 60 ? name.Substring(0, 60) : name);
            var pk = Crypto.PublicKey;
            var body = new byte[4 + 1 + 2 + nb.Length + 2 + pk.Length];
            Encoding.ASCII.GetBytes("CFX1").CopyTo(body, 0);
            body[4] = role;
            Xfer.PutInt(body, 5, nb.Length, 2); nb.CopyTo(body, 7);
            Xfer.PutInt(body, 7 + nb.Length, pk.Length, 2); pk.CopyTo(body, 9 + nb.Length);
            WriteFrame(body);
        }

        // Il nome dell'altro PC; la sua chiave va in Crypto.Derive
        public string ReadHello(byte role, bool sender)
        {
            var b = ReadFrame(4096);
            var bad = new InvalidDataException(L.T("L'altro PC non è CorbolFile o ha una versione che non va d'accordo con questa.", "The other PC is not CorbolFile or has a version that does not work with this one."));
            if (b.Length < 9 || Encoding.ASCII.GetString(b, 0, 4) != "CFX1" || b[4] != role) throw bad;
            int nl = (b[5] << 8) | b[6];
            if (7 + nl + 2 > b.Length) throw bad;
            string name = Encoding.UTF8.GetString(b, 7, nl);
            int kl = (b[7 + nl] << 8) | b[8 + nl];
            if (9 + nl + kl != b.Length) throw bad;
            var key = new byte[kl];
            Buffer.BlockCopy(b, 9 + nl, key, 0, kl);
            Crypto.Derive(key, sender);
            return name;
        }

        public void Send(byte type, byte[] data) { Send(type, data, 0, data.Length); }
        public void Send(byte type, byte[] data, int off, int count) { WriteFrame(Crypto.Seal(type, data, off, count)); }

        public byte[] Read(out byte type) { return Crypto.Open(ReadFrame(Xfer.MaxFrame), out type); }

        void WriteFrame(byte[] body)
        {
            var len = new byte[4];
            Xfer.PutInt(len, 0, body.Length, 4);
            ns.Write(len, 0, 4);
            ns.Write(body, 0, body.Length);
        }

        byte[] ReadFrame(int max)
        {
            var len = new byte[4];
            Xfer.ReadFull(ns, len, 0, 4);
            int n = Xfer.GetInt(len, 0);
            if (n <= 0 || n > max) throw new InvalidDataException(L.T("Dati non validi dall'altro PC.", "Invalid data from the other PC."));
            var b = new byte[n];
            Xfer.ReadFull(ns, b, 0, n);
            return b;
        }

        public void Dispose()
        {
            try { tcp.Close(); } catch { }
            Crypto.Dispose();
        }
    }

    // ---------- chi invia ----------

    class XferSender
    {
        public volatile bool Cancelled;
        XferChannel channel;

        public void Stop() { Cancelled = true; var c = channel; if (c != null) c.Dispose(); }

        // Invia l'elenco. onCode: codice e nome dell'altro PC appena collegati. Eccezione se qualcosa va storto.
        public XferResult Send(string host, int port, List<XferItem> items, Action<string, string> onCode, Action<XferProgress> progress)
        {
            var res = new XferResult();
            var tcp = new TcpClient();
            var ar = tcp.BeginConnect(host, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(6000) || !tcp.Connected)
            {
                try { tcp.Close(); } catch { }
                throw new IOException(L.F("{0} non risponde: su quel PC CorbolFile deve avere aperta la finestra «Ricevi file».", "{0} does not answer: on that PC CorbolFile must have the \"Receive files\" window open.", host));
            }
            tcp.EndConnect(ar);
            using (var ch = channel = new XferChannel(tcp))
            {
                ch.Timeout = 15000;
                ch.SendHello(Environment.MachineName, 1);
                res.From = ch.ReadHello(2, true);
                if (onCode != null) onCode(ch.Crypto.Code, res.From);
                ch.Send(Xfer.Manifest, Xfer.WriteList(items));
                ch.Timeout = 3 * 60 * 1000;   // chi riceve guarda il codice e decide
                byte type;
                var dec = ch.Read(out type);
                if (type != Xfer.Decision || dec.Length < 1) throw new InvalidDataException(L.T("Risposta non valida dall'altro PC.", "Invalid answer from the other PC."));
                if (dec[0] != 1)
                {
                    string why = dec.Length > 1 ? Encoding.UTF8.GetString(dec, 1, dec.Length - 1) : "";
                    throw new XferRefused(why.Length > 0 ? why : L.F("{0} ha rifiutato l'invio.", "{0} refused the transfer.", res.From));
                }
                ch.Timeout = 60000;
                var p = new XferProgress { Total = items.Where(i => !i.Dir).Sum(i => i.Size) };
                var buf = new byte[Xfer.Chunk];
                var last = DateTime.MinValue;
                foreach (var it in items.Where(i => !i.Dir))
                {
                    p.Current = it.Rel;
                    using (var fs = new FileStream(it.Src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, Xfer.Chunk))
                    {
                        long left = it.Size;
                        while (left > 0)
                        {
                            if (Cancelled) { try { ch.Send(Xfer.Cancel, new byte[0]); } catch { } throw new OperationCanceledException(); }
                            int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                            if (n <= 0) throw new IOException(L.F("«{0}» è cambiato durante l'invio.", "\"{0}\" changed while it was being sent.", it.Rel));
                            ch.Send(Xfer.Data, buf, 0, n);
                            left -= n; p.Done += n;
                            if (progress != null && (DateTime.UtcNow - last).TotalMilliseconds > 100) { last = DateTime.UtcNow; progress(p); }
                        }
                    }
                    res.Files++;
                }
                ch.Send(Xfer.Done, new byte[0]);
                ch.Read(out type);
                if (type != Xfer.Ack) throw new InvalidDataException(L.T("L'altro PC non ha confermato l'arrivo.", "The other PC did not confirm the arrival."));
                if (progress != null) progress(p);
                res.Bytes = p.Total;
                res.Ok = true;
            }
            channel = null;
            return res;
        }
    }

    // ---------- chi riceve ----------

    class XferReceiver : IDisposable
    {
        TcpListener tcp;
        UdpClient udp;
        volatile bool stopped;
        XferChannel current;
        public int Port { get; private set; }
        public int UdpPort { get; private set; }
        public bool Discoverable { get { return udp != null; } }
        public string Name = Environment.MachineName, User = Environment.UserName;
        public string Dest = Xfer.Inbox;

        public Func<XferOffer, bool> Ask;               // chiamato dal thread del collegamento: true = accetta
        public Action<XferOffer> Started;
        public Action<XferProgress> Progress;
        public Action<XferResult> Finished;

        public void Start(int tcpPort, int udpPort)
        {
            try { tcp = new TcpListener(IPAddress.Any, tcpPort); tcp.Start(); }
            catch (SocketException) { tcp = new TcpListener(IPAddress.Any, 0); tcp.Start(); }   // porta occupata: un'altra qualsiasi
            Port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            try { udp = new UdpClient(new IPEndPoint(IPAddress.Any, udpPort)); UdpPort = ((IPEndPoint)udp.Client.LocalEndPoint).Port; }
            catch (SocketException) { udp = null; }   // un altro CorbolFile risponde già: si raggiunge scrivendo l'indirizzo
            new Thread(AcceptLoop) { IsBackground = true, Name = "xfer-accept" }.Start();
            if (udp != null) new Thread(AnswerLoop) { IsBackground = true, Name = "xfer-discovery" }.Start();
        }

        void AnswerLoop()
        {
            var reply = Encoding.UTF8.GetBytes(Xfer.AnswerText(Name, User, Port));
            while (!stopped)
            {
                try
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    var data = udp.Receive(ref from);
                    if (Encoding.UTF8.GetString(data) == "CORBOLFILE?1") udp.Send(reply, reply.Length, from);
                }
                catch { if (stopped) return; }
            }
        }

        void AcceptLoop()
        {
            while (!stopped)
            {
                TcpClient c;
                try { c = tcp.AcceptTcpClient(); }
                catch { if (stopped) return; continue; }
                if (current != null) { try { c.Close(); } catch { } continue; }   // uno alla volta
                var ch = current = new XferChannel(c);
                new Thread(() => Serve(ch)) { IsBackground = true, Name = "xfer-receive" }.Start();
            }
        }

        void Serve(XferChannel ch)
        {
            var res = new XferResult();
            string part = null;
            bool asked = false;
            try
            {
                ch.Timeout = 15000;
                res.From = ch.ReadHello(1, false);
                ch.SendHello(Name, 2);
                byte type;
                var list = ch.Read(out type);
                if (type != Xfer.Manifest) throw new InvalidDataException(L.T("Dati non validi dall'altro PC.", "Invalid data from the other PC."));
                var offer = new XferOffer { From = res.From, Ip = ch.Remote, Code = ch.Crypto.Code, Items = Xfer.ReadList(list), Dest = Dest };
                asked = true;
                bool ok = Ask != null && Ask(offer);
                if (!ok)
                {
                    ch.Send(Xfer.Decision, new byte[] { 0 });
                    res.Refused = true;
                    return;
                }
                Directory.CreateDirectory(Dest);
                long free = -1;
                try { free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Dest))).AvailableFreeSpace; } catch { }
                if (free >= 0 && free < offer.Total + 50L * 1024 * 1024)
                {
                    string msg = L.F("Sul PC che riceve non c'è abbastanza spazio ({0} liberi).", "There is not enough space on the receiving PC ({0} free).", Shell.Size(free));
                    ch.Send(Xfer.Decision, new byte[] { 0 }.Concat(Encoding.UTF8.GetBytes(msg)).ToArray());
                    throw new IOException(msg);
                }
                ch.Send(Xfer.Decision, new byte[] { 1 });
                if (Started != null) Started(offer);
                ch.Timeout = 60000;

                // nomi in cima: mai sovrascrivere, "Foto" diventa "Foto (2)" se c'è già
                var top = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var it in offer.Items)
                {
                    string first = it.Rel.Split('\\')[0];
                    if (top.ContainsKey(first)) continue;
                    bool isDir = it.Dir || it.Rel.Contains("\\");
                    top[first] = Xfer.Unique(Dest, first, isDir, q => File.Exists(q) || Directory.Exists(q) || File.Exists(q + ".part"));
                    res.TopPaths.Add(top[first]);
                }
                Func<XferItem, string> target = it =>
                {
                    int cut = it.Rel.IndexOf('\\');
                    return cut < 0 ? top[it.Rel] : Path.Combine(top[it.Rel.Substring(0, cut)], it.Rel.Substring(cut + 1));
                };
                var p = new XferProgress { Total = offer.Total };
                var last = DateTime.MinValue;
                foreach (var it in offer.Items)
                {
                    string dst = target(it);
                    if (it.Dir) { Directory.CreateDirectory(dst); continue; }
                    p.Current = it.Rel;
                    part = dst + ".part";
                    using (var fs = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, Xfer.Chunk))
                    {
                        long left = it.Size;
                        while (left > 0)
                        {
                            if (stopped) throw new OperationCanceledException();
                            var data = ch.Read(out type);
                            if (type == Xfer.Cancel) throw new OperationCanceledException(L.F("{0} ha annullato l'invio.", "{0} cancelled the transfer.", res.From));
                            if (type != Xfer.Data || data.Length > left) throw new InvalidDataException(L.T("Dati non validi dall'altro PC.", "Invalid data from the other PC."));
                            fs.Write(data, 0, data.Length);
                            left -= data.Length; p.Done += data.Length;
                            if (Progress != null && (DateTime.UtcNow - last).TotalMilliseconds > 100) { last = DateTime.UtcNow; Progress(p); }
                        }
                    }
                    // a file completo prende il suo nome (se nel frattempo è comparso un file con quel nome, " (2)")
                    string final = File.Exists(dst) || Directory.Exists(dst) ? Xfer.Unique(Path.GetDirectoryName(dst), Path.GetFileName(dst), false, x => File.Exists(x) || Directory.Exists(x)) : dst;
                    File.Move(part, final);
                    part = null;
                    try { File.SetLastWriteTimeUtc(final, new DateTime(it.MtimeUtc, DateTimeKind.Utc)); } catch { }
                    res.Files++;
                    res.Bytes += it.Size;
                }
                foreach (var it in offer.Items.Where(i => i.Dir))
                    try { Directory.SetLastWriteTimeUtc(target(it), new DateTime(it.MtimeUtc, DateTimeKind.Utc)); } catch { }
                ch.Read(out type);
                if (type != Xfer.Done) throw new InvalidDataException(L.T("Dati non validi dall'altro PC.", "Invalid data from the other PC."));
                ch.Send(Xfer.Ack, new byte[0]);
                if (Progress != null) Progress(p);
                res.Ok = true;
            }
            catch (Exception ex)
            {
                res.Error = ex is OperationCanceledException && ex.Message.Length > 0 && !(ex.Message.StartsWith("The operation") || ex.Message.StartsWith("L'operazione"))
                    ? ex.Message : ex is OperationCanceledException ? L.T("Trasferimento interrotto.", "Transfer stopped.") : ex.Message;
                if (part != null) try { File.Delete(part); } catch { }
            }
            finally
            {
                // prima si libera il posto (un nuovo invio può arrivare subito), poi si avvisa
                ch.Dispose();
                current = null;
                // un collegamento che non arriva nemmeno a chiedere (porta provata da altri programmi) non si segnala
                if (Finished != null && (asked || res.Error.Length == 0 && res.Ok)) Finished(res);
            }
        }

        public void Dispose()
        {
            stopped = true;
            try { tcp.Stop(); } catch { }
            try { if (udp != null) udp.Close(); } catch { }
            var c = current;
            if (c != null) c.Dispose();
        }
    }
}
