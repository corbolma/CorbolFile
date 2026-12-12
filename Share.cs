// "Condividi sulla rete...": una cartella di questo PC diventa \\PC\Nome per gli altri PC della rete.
// Regole: si condivide solo con un utente che ha una password (il tuo o uno nuovo solo per la condivisione), mai con
// "Everyone"/"Tutti"; di base in sola lettura; niente dischi interi né cartelle di sistema; la rete deve essere privata.
// Il lavoro da amministratore (condivisione, utente nuovo, firewall, rete privata) lo fa uno script PowerShell avviato con
// la conferma di Windows; la password dell'utente nuovo arriva allo script cifrata (DPAPI) e il file si cancella subito.
// "Cartelle condivise da questo PC": l'elenco con "Smetti di condividere".
// Compatibile con il compilatore csc di .NET Framework 4.x (C# 5).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CorbolFile
{
    class NetProfile { public string Index = "", Category = "", Name = "", Alias = "", Connectivity = ""; }

    class ShareInfo
    {
        public string Name = "", Path = "";
        public List<string> Read = new List<string>(), Change = new List<string>(), Full = new List<string>();   // account (senza il nome del PC)
        public string Unc { get { return @"\\" + Environment.MachineName + "\\" + Name; } }
        public IEnumerable<string> Users { get { return Read.Concat(Change).Concat(Full).Distinct(StringComparer.OrdinalIgnoreCase); } }
        public bool Writable { get { return Change.Count > 0 || Full.Count > 0; } }
    }

    class ShareStatus
    {
        public List<NetProfile> Nets = new List<NetProfile>();
        public bool FwKnown, FwOn;            // regole "Condivisione file e stampanti" in ingresso per le reti private
        public string Server = "";            // stato del servizio Server (LanmanServer)
        public List<ShareInfo> Shares = new List<ShareInfo>();
        public string Error = "";

        // Le reti che contano: quelle con Internet, altrimenti quelle locali (le schede virtuali senza traffico non contano)
        public List<NetProfile> Main
        {
            get
            {
                var net = Nets.Where(n => n.Connectivity == "Internet").ToList();
                if (net.Count == 0) net = Nets.Where(n => n.Connectivity == "LocalNetwork").ToList();
                return net.Count > 0 ? net : Nets.ToList();
            }
        }
        public List<NetProfile> PublicNets { get { return Main.Where(n => n.Category == "Public").ToList(); } }
        public bool Domain { get { return Main.Any(n => n.Category == "DomainAuthenticated"); } }
    }

    class ShareRequest
    {
        public string Path = "", Name = "", Account = "";   // Account: "PC\utente"
        public bool Write, NewUser, MakePrivate;
        public string Password = "";
        public List<string> PrivateIndexes = new List<string>();
    }

    static class ShareAdmin
    {
        // ---------- controlli (provati da tests\NetTests.cs) ----------

        // Cartelle che non si condividono: null se va bene, altrimenti il motivo
        public static string BadFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) return L.T("Scegli una cartella.", "Choose a folder.");
            if (path.StartsWith(@"\\") || Files.IsNetwork(path))
                return L.T("Si possono condividere solo le cartelle di questo PC.", "Only folders on this PC can be shared.");
            string full;
            try { full = Path.GetFullPath(path).TrimEnd('\\'); } catch { return L.T("Percorso non valido.", "Invalid path."); }
            if (full.Length <= 2 || Files.Same(Path.GetPathRoot(full).TrimEnd('\\'), full))
                return L.T("Non si condivide un disco intero: scegli una cartella.", "A whole drive is not shared: choose a folder.");
            Func<Environment.SpecialFolder, string> sf = f => { try { return Environment.GetFolderPath(f); } catch { return ""; } };
            string profile = sf(Environment.SpecialFolder.UserProfile);
            var inside = new[] { sf(Environment.SpecialFolder.Windows), sf(Environment.SpecialFolder.ProgramFiles), sf(Environment.SpecialFolder.ProgramFilesX86),
                                 sf(Environment.SpecialFolder.CommonApplicationData), sf(Environment.SpecialFolder.ApplicationData), sf(Environment.SpecialFolder.LocalApplicationData) };
            var exact = new[] { profile, Path.GetDirectoryName(profile) ?? "" };
            if (inside.Any(d => d.Length > 0 && Files.IsInside(full, d)) || exact.Any(d => d.Length > 0 && Files.Same(full, d)))
                return L.T("Questa è una cartella di sistema o del tuo profilo: condividi una cartella più specifica (es. Documenti\\Da condividere).",
                           "This is a system or profile folder: share a more specific folder (e.g. Documents\\To share).");
            return null;
        }

        static readonly char[] BadShareChars = "\\/[]:|<>+=;,?*\"%".ToCharArray();

        // Nome sulla rete proposto: il nome della cartella, senza caratteri vietati e diverso da quelli già usati
        public static string NameFrom(string folder, IEnumerable<string> existing)
        {
            string n = Path.GetFileName((folder ?? "").TrimEnd('\\')) ?? "";
            foreach (var c in BadShareChars) n = n.Replace(c, '_');
            n = n.Trim().TrimEnd('$', '.').Trim();
            if (n.Length > 70) n = n.Substring(0, 70).Trim();
            if (n.Length == 0) n = L.T("Condivisa", "Shared");
            var used = new HashSet<string>(existing ?? new string[0], StringComparer.OrdinalIgnoreCase);
            string res = n;
            for (int i = 2; used.Contains(res); i++) res = n + " " + i;
            return res;
        }

        public static string BadName(string name, IEnumerable<string> existing)
        {
            name = name ?? "";
            if (name.Trim().Length == 0) return L.T("Scrivi il nome che avrà la cartella sulla rete.", "Type the name the folder will have on the network.");
            if (name.IndexOfAny(BadShareChars) >= 0) return L.T("Il nome sulla rete non può contenere \\ / [ ] : | < > + = ; , ? * \" %", "The network name cannot contain \\ / [ ] : | < > + = ; , ? * \" %");
            if (name.Length > 80) return L.T("Il nome sulla rete è troppo lungo (al massimo 80 caratteri).", "The network name is too long (80 characters at most).");
            if (name.EndsWith("$")) return L.T("Un nome che finisce con $ resta nascosto: scegline un altro.", "A name ending with $ stays hidden: choose another one.");
            if (existing != null && existing.Any(e => string.Equals(e, name.Trim(), StringComparison.OrdinalIgnoreCase)))
                return L.F("C'è già una cartella condivisa con il nome «{0}».", "There is already a shared folder named \"{0}\".", name.Trim());
            return null;
        }

        public static string BadUser(string user)
        {
            user = user ?? "";
            if (user.Trim().Length == 0) return L.T("Scrivi il nome dell'utente nuovo.", "Type the name of the new user.");
            if (user.Length > 20) return L.T("Il nome dell'utente può avere al massimo 20 caratteri.", "The user name can have 20 characters at most.");
            if (user.IndexOfAny("\"/\\[]:;|=,+*?<>@".ToCharArray()) >= 0) return L.T("Il nome dell'utente non può contenere \" / \\ [ ] : ; | = , + * ? < > @", "The user name cannot contain \" / \\ [ ] : ; | = , + * ? < > @");
            if (user.Trim('.', ' ').Length == 0) return L.T("Nome utente non valido.", "Invalid user name.");
            if (string.Equals(user, Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return L.T("L'utente non può chiamarsi come il PC.", "The user cannot have the same name as the PC.");
            return null;
        }

        public const int MinPassword = 8;

        public static string BadPassword(string pw, string again)
        {
            if ((pw ?? "").Length < MinPassword) return L.F("La password deve avere almeno {0} caratteri.", "The password must have at least {0} characters.", MinPassword);
            if (pw != again) return L.T("Le due password non sono uguali.", "The two passwords are different.");
            return null;
        }

        // Testo tra apici singoli per PowerShell (l'apice si raddoppia)
        public static string Ps(string s) { return "'" + (s ?? "").Replace("'", "''").Replace("\u2018", "\u2018\u2018").Replace("\u2019", "\u2019\u2019") + "'"; }

        // "PC\utente" -> "utente"
        public static string UserPart(string account)
        {
            if (string.IsNullOrEmpty(account)) return "";
            int i = account.LastIndexOf('\\');
            return i >= 0 ? account.Substring(i + 1) : account;
        }

        // ---------- stato della rete e delle condivisioni (senza permessi da amministratore) ----------

        const string StatusScript = @"
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$ErrorActionPreference = 'SilentlyContinue'
Get-NetConnectionProfile | ForEach-Object { 'NET|' + $_.InterfaceIndex + '|' + $_.NetworkCategory + '|' + $_.IPv4Connectivity + '|' + $_.Name + '|' + $_.InterfaceAlias }
$fw = @(Get-NetFirewallRule -Group '@FirewallAPI.dll,-28502' | Where-Object { $_.Direction -eq 'Inbound' -and ($_.Profile -match 'Private' -or $_.Profile -eq 'Any') })
'FW|' + [int]($fw.Count -gt 0) + '|' + [int](@($fw | Where-Object { $_.Enabled -eq 'True' }).Count -gt 0)
'SRV|' + (Get-Service LanmanServer).Status
Get-SmbShare | Where-Object { -not $_.Special -and $_.ShareType -eq 'FileSystemDirectory' -and -not $_.Name.EndsWith('$') } | ForEach-Object {
  $a = @(Get-SmbShareAccess -Name $_.Name | Where-Object { $_.AccessControlType -eq 'Allow' } | ForEach-Object { [string]$_.AccessRight + ':' + $_.AccountName }) -join '*'
  'SHARE|' + $_.Name + '|' + $_.Path + '|' + $a
}
'END'
";

        public static ShareStatus Status()
        {
            var st = new ShareStatus();
            try { st = ParseStatus(RunPs(StatusScript, 30000)); }
            catch (Exception ex) { st.Error = ex.Message; }
            return st;
        }

        public static ShareStatus ParseStatus(string text)
        {
            var st = new ShareStatus();
            bool end = false;
            foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                var c = raw.Split('|');
                switch (c[0])
                {
                    case "NET":
                        if (c.Length >= 6) st.Nets.Add(new NetProfile { Index = c[1], Category = c[2], Connectivity = c[3], Name = c[4], Alias = string.Join("|", c.Skip(5)) });
                        break;
                    case "FW":
                        if (c.Length >= 3) { st.FwKnown = c[1] == "1"; st.FwOn = c[2] == "1"; }
                        break;
                    case "SRV":
                        st.Server = c.Length > 1 ? c[1] : "";
                        break;
                    case "SHARE":
                        if (c.Length < 4) break;
                        var s = new ShareInfo { Name = c[1], Path = c[2] };
                        foreach (var a in string.Join("|", c.Skip(3)).Split(new[] { '*' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            int i = a.IndexOf(':');
                            if (i < 0) continue;
                            string right = a.Substring(0, i), who = UserPart(a.Substring(i + 1));
                            (right == "Full" ? s.Full : right == "Change" ? s.Change : s.Read).Add(who);
                        }
                        st.Shares.Add(s);
                        break;
                    case "END": end = true; break;
                }
            }
            if (!end) st.Error = L.T("Non sono riuscito a leggere lo stato della rete (PowerShell non ha risposto).", "Could not read the network status (PowerShell did not answer).");
            return st;
        }

        // Testi della finestra per lo stato della rete: (testo, va bene?)
        public static List<Tuple<string, bool>> Describe(ShareStatus st)
        {
            var res = new List<Tuple<string, bool>>();
            if (st.Error.Length > 0) { res.Add(Tuple.Create(st.Error, false)); return res; }
            var main = st.Main;
            if (main.Count == 0) res.Add(Tuple.Create(L.T("Questo PC non è collegato a nessuna rete.", "This PC is not connected to any network."), false));
            foreach (var n in main)
            {
                string name = n.Name.Length > 0 ? n.Name : n.Alias;
                if (n.Category == "Private") res.Add(Tuple.Create(L.F("Rete «{0}»: privata.", "Network \"{0}\": private.", name), true));
                else if (n.Category == "DomainAuthenticated") res.Add(Tuple.Create(L.F("Rete «{0}»: aziendale (dominio). Le condivisioni le decide di solito l'amministratore della rete.", "Network \"{0}\": corporate (domain). Shares are usually decided by the network administrator.", name), false));
                else res.Add(Tuple.Create(L.F("Rete «{0}»: pubblica. Gli altri PC non vedono le cartelle condivise finché la rete non è privata.", "Network \"{0}\": public. Other PCs cannot see shared folders until the network is private.", name), false));
            }
            if (st.FwKnown && st.FwOn) res.Add(Tuple.Create(L.T("Condivisione file attiva per le reti private.", "File sharing is on for private networks."), true));
            else res.Add(Tuple.Create(L.T("Condivisione file non attiva: la attivo io, solo per le reti private.", "File sharing is off: I will turn it on, only for private networks."), false));
            if (st.Server.Length > 0 && st.Server != "Running") res.Add(Tuple.Create(L.T("Il servizio Server di Windows è fermo: lo avvio io.", "The Windows Server service is stopped: I will start it."), false));
            return res;
        }

        // ---------- lavoro da amministratore ----------

        // Lo script che crea la condivisione. La password non c'è in chiaro: è cifrata con DPAPI (computer + "entropy" casuale).
        public static string ShareScript(ShareRequest r, string resultFile, out byte[] entropy)
        {
            entropy = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(entropy);
            string enc = "";
            if (r.NewUser)
                enc = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(r.Password), entropy, DataProtectionScope.LocalMachine));
            string user = UserPart(r.Account);
            var sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("$out = " + Ps(resultFile));
            sb.AppendLine("$created = $false");
            sb.AppendLine("try {");
            sb.AppendLine("  $path = " + Ps(r.Path) + "; $name = " + Ps(r.Name) + "; $acc = " + Ps(r.Account) + "; $user = " + Ps(user));
            if (r.MakePrivate)
                foreach (var ix in r.PrivateIndexes) sb.AppendLine("  Set-NetConnectionProfile -InterfaceIndex " + int.Parse(ix) + " -NetworkCategory Private");
            sb.AppendLine("  Get-NetFirewallRule -Group '@FirewallAPI.dll,-28502' | Where-Object { $_.Direction -eq 'Inbound' -and ($_.Profile -match 'Private' -or $_.Profile -eq 'Any') } | Enable-NetFirewallRule");
            sb.AppendLine("  $srv = Get-Service LanmanServer");
            sb.AppendLine("  if ($srv.Status -ne 'Running') { Set-Service LanmanServer -StartupType Automatic; Start-Service LanmanServer }");
            if (r.NewUser)
            {
                sb.AppendLine("  Add-Type -AssemblyName System.Security");
                sb.AppendLine("  $pw = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([Convert]::FromBase64String('" + enc + "'), [Convert]::FromBase64String('" + Convert.ToBase64String(entropy) + "'), 'LocalMachine'))");
                sb.AppendLine("  New-LocalUser -Name $user -Password (ConvertTo-SecureString $pw -AsPlainText -Force) -PasswordNeverExpires -UserMayNotChangePassword -Description 'CorbolFile' | Out-Null");
                sb.AppendLine("  $pw = $null; $created = $true");
                // l'utente non compare nella schermata di accesso di Windows
                sb.AppendLine("  $k = 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon\\SpecialAccounts\\UserList'");
                sb.AppendLine("  if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }");
                sb.AppendLine("  New-ItemProperty $k -Name $user -Value 0 -PropertyType DWord -Force | Out-Null");
                // permessi della cartella per l'utente nuovo (il tuo utente li ha già)
                sb.AppendLine("  & icacls.exe $path /grant ('*' + (New-Object Security.Principal.NTAccount($acc)).Translate([Security.Principal.SecurityIdentifier]).Value + ':(OI)(CI)" + (r.Write ? "M" : "RX") + "') | Out-Null");
                sb.AppendLine("  if ($LASTEXITCODE -ne 0) { throw 'icacls: ' + $LASTEXITCODE }");
            }
            sb.AppendLine("  New-SmbShare -Name $name -Path $path " + (r.Write ? "-ChangeAccess" : "-ReadAccess") + " $acc -Description 'CorbolFile' | Out-Null");
            sb.AppendLine("  Set-Content -LiteralPath $out -Value 'ok' -Encoding UTF8");
            sb.AppendLine("} catch {");
            sb.AppendLine("  $msg = $_.Exception.Message");
            if (r.NewUser)
            {
                sb.AppendLine("  if ($created) { try { Remove-LocalUser -Name $user } catch { }");
                sb.AppendLine("    try { Remove-ItemProperty 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon\\SpecialAccounts\\UserList' -Name $user } catch { } }");
            }
            sb.AppendLine("  Set-Content -LiteralPath $out -Value ('error|' + $msg) -Encoding UTF8");
            sb.AppendLine("}");
            return sb.ToString();
        }

        // Lo script che smette di condividere (e se chiesto elimina l'utente creato da CorbolFile)
        public static string UnshareScript(ShareInfo s, string removeUser, string resultFile)
        {
            var sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("$out = " + Ps(resultFile));
            sb.AppendLine("try {");
            sb.AppendLine("  Remove-SmbShare -Name " + Ps(s.Name) + " -Force");
            if (!string.IsNullOrEmpty(removeUser))
            {
                sb.AppendLine("  $user = " + Ps(removeUser));
                sb.AppendLine("  try { $sid = (Get-LocalUser -Name $user).SID.Value; & icacls.exe " + Ps(s.Path) + " /remove ('*' + $sid) | Out-Null } catch { }");
                sb.AppendLine("  Remove-LocalUser -Name $user");
                sb.AppendLine("  try { Remove-ItemProperty 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon\\SpecialAccounts\\UserList' -Name $user } catch { }");
            }
            sb.AppendLine("  Set-Content -LiteralPath $out -Value 'ok' -Encoding UTF8");
            sb.AppendLine("} catch { Set-Content -LiteralPath $out -Value ('error|' + $_.Exception.Message) -Encoding UTF8 }");
            return sb.ToString();
        }

        // Esegue uno script come amministratore (conferma di Windows). null = fatto, "" = annullato, altrimenti l'errore.
        public static string RunAdmin(Func<string, string> makeScript)
        {
            string id = Guid.NewGuid().ToString("N");
            string ps1 = Path.Combine(Path.GetTempPath(), "CorbolFile-" + id + ".ps1"), res = Path.Combine(Path.GetTempPath(), "CorbolFile-" + id + ".txt");
            try
            {
                File.WriteAllText(ps1, makeScript(res), new UTF8Encoding(true));
                var psi = new ProcessStartInfo(PowerShellExe(), "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\"")
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                Process p;
                try { p = Process.Start(psi); }
                catch (Win32Exception ex) { return ex.NativeErrorCode == 1223 ? "" : ex.Message; }
                using (p) if (!p.WaitForExit(120000)) return L.T("PowerShell non ha finito in tempo.", "PowerShell did not finish in time.");
                string text = File.Exists(res) ? File.ReadAllText(res).Trim() : "";
                if (text == "ok") return null;
                if (text.StartsWith("error|")) return text.Substring(6);
                return L.T("Lo script da amministratore non ha risposto.", "The administrator script did not answer.");
            }
            finally
            {
                try { File.Delete(ps1); } catch { }
                try { File.Delete(res); } catch { }
            }
        }

        static string PowerShellExe()
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            // da un processo a 32 bit su Windows a 64 bit, System32 è quello a 32 bit (senza i comandi per gli utenti locali)
            string dir = !Environment.Is64BitProcess && Environment.Is64BitOperatingSystem ? "Sysnative" : "System32";
            string p = Path.Combine(win, dir + @"\WindowsPowerShell\v1.0\powershell.exe");
            return File.Exists(p) ? p : "powershell.exe";
        }

        internal static string RunPs(string script, int timeout)
        {
            var psi = new ProcessStartInfo(PowerShellExe(), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
            using (var p = Process.Start(psi))
            {
                var read = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(timeout)) { try { p.Kill(); } catch { } throw new TimeoutException(L.T("PowerShell non ha risposto in tempo.", "PowerShell did not answer in time.")); }
                return read.Result;
            }
        }

        // Utenti creati da CorbolFile per le condivisioni (si propone di eliminarli quando non servono più)
        public static List<string> CreatedUsers
        {
            get { return Settings.Get("share.users", "").Split('|').Where(x => x.Length > 0).ToList(); }
            set { Settings.Set("share.users", string.Join("|", value.Distinct(StringComparer.OrdinalIgnoreCase))); Settings.Save(); }
        }

        // L'utente creato da CorbolFile che resta inutile se si smette di condividere s (nessun'altra condivisione lo usa)
        public static string OrphanUser(ShareInfo s, IEnumerable<ShareInfo> all, IEnumerable<string> created)
        {
            foreach (var u in s.Users)
            {
                if (!created.Any(c => string.Equals(c, u, StringComparison.OrdinalIgnoreCase))) continue;
                if (all.Any(o => o != s && !string.Equals(o.Name, s.Name, StringComparison.OrdinalIgnoreCase) && o.Users.Any(x => string.Equals(x, u, StringComparison.OrdinalIgnoreCase)))) continue;
                return u;
            }
            return null;
        }

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        // Lo scudo di Windows sul pulsante: chiede la conferma da amministratore
        public static void Shield(Button b)
        {
            b.FlatStyle = FlatStyle.System;
            try { SendMessage(b.Handle, 0x160C /* BCM_SETSHIELD */, IntPtr.Zero, (IntPtr)1); } catch { }
        }
    }

    // ---------- finestra "Condividi sulla rete" ----------

    class ShareForm : Form
    {
        readonly string folder;
        ShareStatus status;
        readonly bool demo;
        readonly TextBox txtName = new TextBox(), txtUser = new TextBox { Text = L.T("condivisione", "sharing") },
            txtPw = new TextBox { UseSystemPasswordChar = true }, txtPw2 = new TextBox { UseSystemPasswordChar = true };
        readonly RadioButton rbRead = new RadioButton { Checked = true }, rbWrite = new RadioButton(), rbMe = new RadioButton { Checked = true }, rbNew = new RadioButton();
        readonly CheckBox chkPrivate = new CheckBox { Visible = false };
        readonly Panel netBox = new Panel();
        readonly Label lblError = new Label { ForeColor = Color.Firebrick, AutoSize = false };
        readonly Button btnShare = new Button(), btnClose = new Button();
        readonly Panel donePanel = new Panel { Visible = false, BackColor = Color.FromArgb(232, 245, 233) };
        readonly TextBox txtUnc = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 12f) };
        public bool Shared { get; private set; }

        public ShareForm(string folder) : this(folder, null) { }

        // status già pronto: per le prove (nessun PowerShell)
        internal ShareForm(string folder, ShareStatus given)
        {
            this.folder = folder;
            demo = given != null;
            Text = L.T("Condividi sulla rete", "Share on the network");
            Font = new Font("Segoe UI", 10.5f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 620);
            BackColor = Color.White;

            int y = 14, w = 612, x = 14;
            Func<string, int, Label> label = (text, top) =>
            {
                var l = new Label { Text = text, Location = new Point(x, top), AutoSize = false, Size = new Size(w, 22) };
                Controls.Add(l);
                return l;
            };
            Func<string, int, Label> head = (text, top) =>
            {
                var l = label(text, top);
                l.Font = new Font("Segoe UI Semibold", 11f);
                l.ForeColor = Color.FromArgb(0, 70, 140);
                return l;
            };

            var intro = label(L.T("Gli altri PC della rete potranno aprire questa cartella con un nome utente e una password.",
                                  "The other PCs on the network will be able to open this folder with a user name and a password."), y);
            intro.Height = 22;
            y += 30;

            head(L.T("Cartella", "Folder"), y); y += 26;
            var lblPath = label(folder, y); lblPath.AutoEllipsis = true; lblPath.ForeColor = Color.DimGray; y += 26;
            label(L.T("Nome sulla rete:", "Network name:"), y + 3).Width = 140;
            txtName.Location = new Point(x + 145, y); txtName.Width = 300; Controls.Add(txtName);
            y += 38;

            head(L.T("Permessi", "Permissions"), y); y += 26;
            rbRead.Text = L.T("Solo lettura: possono aprire e copiare i file (consigliato)", "Read only: they can open and copy the files (recommended)");
            rbWrite.Text = L.T("Lettura e scrittura: possono anche modificare, aggiungere ed eliminare file", "Read and write: they can also change, add and delete files");
            foreach (var rb in new[] { rbRead, rbWrite }) { rb.Location = new Point(x + 4, y); rb.Size = new Size(w - 4, 24); Controls.Add(rb); y += 26; }
            y += 10;

            var who = new Panel { Location = new Point(x, y), Size = new Size(w, 190) };
            Controls.Add(who);
            var whoHead = new Label { Text = L.T("Chi può entrare", "Who can get in"), Location = new Point(0, 0), Size = new Size(w, 22), Font = new Font("Segoe UI Semibold", 11f), ForeColor = Color.FromArgb(0, 70, 140) };
            rbMe.Text = L.F("Il tuo utente ({0})", "Your user ({0})", Environment.UserName);
            rbMe.Location = new Point(4, 26); rbMe.Size = new Size(w - 4, 24);
            var meHint = new Label { Text = L.T("Sull'altro PC si scrivono il tuo nome utente e la tua password di Windows (con un account Microsoft: l'email e la sua password, non il PIN).",
                                                "On the other PC you type your Windows user name and password (with a Microsoft account: the email and its password, not the PIN)."),
                                     Location = new Point(24, 50), Size = new Size(w - 24, 40), ForeColor = Color.DimGray };
            rbNew.Text = L.T("Un utente nuovo, solo per questa condivisione", "A new user, only for this share");
            rbNew.Location = new Point(4, 92); rbNew.Size = new Size(w - 4, 24);
            who.Controls.AddRange(new Control[] { whoHead, rbMe, meHint, rbNew });
            // nome, password e ripeti affiancati, con l'etichetta sopra
            var cols = new[] { Tuple.Create(L.T("Nome utente", "User name"), txtUser, 24), Tuple.Create(L.T("Password", "Password"), txtPw, 220), Tuple.Create(L.T("Ripeti la password", "Repeat the password"), txtPw2, 416) };
            foreach (var c in cols)
            {
                who.Controls.Add(new Label { Text = c.Item1, Location = new Point(c.Item3, 120), Size = new Size(190, 20), ForeColor = Color.DimGray });
                c.Item2.Location = new Point(c.Item3, 142); c.Item2.Width = 180;
                who.Controls.Add(c.Item2);
            }
            who.Controls.Add(new Label { Text = L.F("Almeno {0} caratteri. L'utente non compare nella schermata di accesso di Windows.", "At least {0} characters. The user does not show up on the Windows sign-in screen.", ShareAdmin.MinPassword),
                                         Location = new Point(24, 168), Size = new Size(w - 24, 20), ForeColor = Color.DimGray });
            y += 196;

            head(L.T("Rete", "Network"), y); y += 26;
            netBox.Location = new Point(x, y); netBox.Size = new Size(w, 88);   // fino a 4 righe
            Controls.Add(netBox);
            y += 88;
            chkPrivate.Location = new Point(x + 4, y); chkPrivate.Size = new Size(w - 4, 24);
            Controls.Add(chkPrivate);
            y += 32;

            // errore e "fatto" nello stesso posto (quando c'è uno, l'altro è vuoto)
            lblError.Location = new Point(x, y); lblError.Size = new Size(w, 44);
            Controls.Add(lblError);

            donePanel.Location = new Point(x, y - 4); donePanel.Size = new Size(w, 68);
            var doneLbl = new Label { Text = L.T("Fatto. Dagli altri PC si apre con:", "Done. From the other PCs open it with:"), Location = new Point(10, 6), Size = new Size(w - 20, 22), Font = new Font("Segoe UI Semibold", 10.5f) };
            txtUnc.Location = new Point(12, 34); txtUnc.Width = 440; txtUnc.BackColor = donePanel.BackColor;
            var btnCopy = new Button { Text = L.T("Copia", "Copy"), Location = new Point(w - 110, 28), Size = new Size(96, 30) };
            btnCopy.Click += delegate { try { Clipboard.SetText(txtUnc.Text); btnCopy.Text = L.T("Copiato", "Copied"); } catch { } };
            donePanel.Controls.AddRange(new Control[] { doneLbl, txtUnc, btnCopy });
            Controls.Add(donePanel);

            y += 72;
            ClientSize = new Size(640, y + 50);
            var lnkList = new LinkLabel { Text = L.T("Cartelle già condivise...", "Folders already shared..."), Location = new Point(x, y + 8), AutoSize = true };
            lnkList.LinkClicked += delegate { using (var f = new SharesForm()) f.ShowDialog(this); };
            Controls.Add(lnkList);

            btnShare.Text = L.T("Condividi", "Share");
            btnShare.Size = new Size(150, 34); btnShare.Location = new Point(640 - 14 - 150 - 8 - 110, y);
            btnClose.Text = L.T("Chiudi", "Close");
            btnClose.Size = new Size(110, 34); btnClose.Location = new Point(640 - 14 - 110, y);
            btnClose.DialogResult = DialogResult.Cancel;
            Controls.Add(btnShare); Controls.Add(btnClose);
            CancelButton = btnClose;
            AcceptButton = btnShare;
            ShareAdmin.Shield(btnShare);

            rbMe.CheckedChanged += delegate { UpdateUser(); };
            rbNew.CheckedChanged += delegate { UpdateUser(); };
            btnShare.Click += delegate { DoShare(); };
            UpdateUser();

            string bad = ShareAdmin.BadFolder(folder);
            if (bad != null) { lblError.Text = bad; btnShare.Enabled = false; txtName.Text = ShareAdmin.NameFrom(folder, null); }

            if (given != null) { status = given; ShowStatus(); }
            else
            {
                btnShare.Enabled = false;
                SetNet(new[] { Tuple.Create(L.T("Controllo la rete...", "Checking the network..."), true) });
                Shown += delegate
                {
                    Task.Factory.StartNew(() => ShareAdmin.Status()).ContinueWith(t =>
                    {
                        if (IsDisposed) return;
                        status = t.Result;
                        ShowStatus();
                    }, TaskScheduler.FromCurrentSynchronizationContext());
                };
            }
        }

        void UpdateUser()
        {
            foreach (var t in new[] { txtUser, txtPw, txtPw2 }) t.Enabled = rbNew.Checked;
        }

        void SetNet(IEnumerable<Tuple<string, bool>> lines)
        {
            netBox.Controls.Clear();
            int y = 0;
            foreach (var l in lines)
            {
                // il segno a sinistra, il testo accanto e a capo se serve
                var color = l.Item2 ? Color.FromArgb(30, 120, 50) : Color.FromArgb(180, 90, 0);
                int tw = netBox.Width - 24;
                int h = TextRenderer.MeasureText(l.Item1, Font, new Size(tw, 1000), TextFormatFlags.WordBreak).Height;
                h = Math.Max(22, Math.Min(h + 2, 44));
                netBox.Controls.Add(new Label { Text = l.Item2 ? "✓" : "!", Location = new Point(4, y), Size = new Size(18, 22), ForeColor = color });
                netBox.Controls.Add(new Label { Text = l.Item1, Location = new Point(22, y), Size = new Size(tw, h), AutoEllipsis = true, ForeColor = color });
                y += h;
            }
        }

        void ShowStatus()
        {
            SetNet(ShareAdmin.Describe(status));
            var pub = status.PublicNets;
            chkPrivate.Visible = pub.Count > 0;
            if (pub.Count > 0)
                chkPrivate.Text = L.F("Rendi privata la rete «{0}» (solo se è la rete di casa o dell'ufficio)", "Make the \"{0}\" network private (only if it is your home or office network)",
                                      string.Join(", ", pub.Select(n => n.Name.Length > 0 ? n.Name : n.Alias)));
            if (txtName.Text.Length == 0) txtName.Text = ShareAdmin.NameFrom(folder, status.Shares.Select(s => s.Name));
            var already = status.Shares.FirstOrDefault(s => Files.Same(s.Path.TrimEnd('\\'), folder.TrimEnd('\\')));
            if (already != null && lblError.Text.Length == 0)
                lblError.Text = L.F("Questa cartella è già condivisa come {0}. Puoi condividerla anche con un altro nome.", "This folder is already shared as {0}. You can share it with another name too.", already.Unc);
            btnShare.Enabled = ShareAdmin.BadFolder(folder) == null && status.Error.Length == 0;
        }

        void DoShare()
        {
            lblError.Text = "";
            var names = status.Shares.Select(s => s.Name);
            string err = ShareAdmin.BadName(txtName.Text, names);
            if (err == null && rbNew.Checked) err = ShareAdmin.BadUser(txtUser.Text) ?? ShareAdmin.BadPassword(txtPw.Text, txtPw2.Text);
            if (err == null && status.PublicNets.Count > 0 && !chkPrivate.Checked)
                err = L.T("La rete è pubblica: spunta «Rendi privata la rete» se è la rete di casa o dell'ufficio, altrimenti non condividere.",
                          "The network is public: tick \"Make the network private\" if it is your home or office network, otherwise do not share.");
            if (err != null) { lblError.Text = err; return; }

            var req = new ShareRequest
            {
                Path = folder, Name = txtName.Text.Trim(), Write = rbWrite.Checked, NewUser = rbNew.Checked,
                Account = rbNew.Checked ? Environment.MachineName + "\\" + txtUser.Text.Trim() : Environment.UserDomainName + "\\" + Environment.UserName,
                Password = rbNew.Checked ? txtPw.Text : "", MakePrivate = chkPrivate.Visible && chkPrivate.Checked,
                PrivateIndexes = status.PublicNets.Select(n => n.Index).ToList()
            };
            if (demo) { Done(req); return; }
            UseWaitCursor = true;
            btnShare.Enabled = btnClose.Enabled = false;
            Task.Factory.StartNew(() =>
            {
                byte[] entropy;
                return ShareAdmin.RunAdmin(res => ShareAdmin.ShareScript(req, res, out entropy));
            }).ContinueWith(t =>
            {
                if (IsDisposed) return;
                UseWaitCursor = false;
                btnShare.Enabled = btnClose.Enabled = true;
                string r = t.Exception != null ? t.Exception.InnerException.Message : t.Result;
                if (r == null)
                {
                    if (req.NewUser) ShareAdmin.CreatedUsers = ShareAdmin.CreatedUsers.Concat(new[] { ShareAdmin.UserPart(req.Account) }).ToList();
                    Done(req);
                }
                else if (r.Length > 0) lblError.Text = r;
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Done(ShareRequest req)
        {
            Shared = true;
            txtPw.Text = txtPw2.Text = "";
            txtUnc.Text = @"\\" + Environment.MachineName + "\\" + req.Name;
            donePanel.Visible = true;
            lblError.Text = "";
            lblError.Visible = false;
            donePanel.BringToFront();
            btnShare.Enabled = false;
            btnClose.Text = L.T("Fine", "Done");
            btnClose.Focus();
        }
    }

    // ---------- finestra "Cartelle condivise da questo PC" ----------

    class SharesForm : Form
    {
        readonly ListView list = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, GridLines = false };
        readonly Label lbl = new Label { AutoSize = false, ForeColor = Color.DimGray };
        readonly Button btnStop = new Button(), btnCopy = new Button(), btnOpen = new Button(), btnClose = new Button();
        ShareStatus status;
        readonly bool demo;
        public string OpenPath { get; private set; }

        public SharesForm() : this(null) { }

        internal SharesForm(ShareStatus given)
        {
            demo = given != null;
            Text = L.T("Cartelle condivise da questo PC", "Folders shared by this PC");
            Font = new Font("Segoe UI", 10.5f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(760, 400);
            MinimumSize = new Size(560, 300);

            lbl.Location = new Point(12, 10); lbl.Size = new Size(736, 22); lbl.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            list.Location = new Point(12, 36); list.Size = new Size(736, 300); list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            list.Columns.Add(L.T("Nome sulla rete", "Network name"), 170);
            list.Columns.Add(L.T("Cartella", "Folder"), 250);
            list.Columns.Add(L.T("Chi", "Who"), 150);
            list.Columns.Add(L.T("Permessi", "Permissions"), 150);
            ShowIcon = false;
            Controls.Add(lbl); Controls.Add(list);

            int bx = 12;
            foreach (var b in new[] { Tuple.Create(btnOpen, L.T("Apri la cartella", "Open the folder"), 150), Tuple.Create(btnCopy, L.T("Copia l'indirizzo", "Copy the address"), 150), Tuple.Create(btnStop, L.T("Smetti di condividere", "Stop sharing"), 190) })
            {
                b.Item1.Text = b.Item2; b.Item1.Size = new Size(b.Item3, 34); b.Item1.Location = new Point(bx, 350);
                b.Item1.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                Controls.Add(b.Item1);
                bx += b.Item3 + 8;
            }
            btnClose.Text = L.T("Chiudi", "Close"); btnClose.Size = new Size(110, 34); btnClose.Location = new Point(638, 350);
            btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right; btnClose.DialogResult = DialogResult.Cancel;
            Controls.Add(btnClose);
            CancelButton = btnClose;
            ShareAdmin.Shield(btnStop);

            list.SelectedIndexChanged += delegate { UpdateButtons(); };
            list.DoubleClick += delegate { OpenSelected(); };
            btnOpen.Click += delegate { OpenSelected(); };
            btnCopy.Click += delegate { var s = Sel(); if (s != null) try { Clipboard.SetText(s.Unc); } catch { } };
            btnStop.Click += delegate { StopSelected(); };

            if (given != null) { status = given; Fill(); }
            else { lbl.Text = L.T("Leggo le cartelle condivise...", "Reading the shared folders..."); UpdateButtons(); Shown += delegate { Load_(); }; }
        }

        void Load_()
        {
            Task.Factory.StartNew(() => ShareAdmin.Status()).ContinueWith(t =>
            {
                if (IsDisposed) return;
                status = t.Result;
                Fill();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Fill()
        {
            list.Items.Clear();
            foreach (var s in status.Shares)
            {
                var it = new ListViewItem(new[] { s.Name, s.Path, string.Join(", ", s.Users.Select(u => u == "Everyone" ? L.T("Tutti", "Everyone") : u)),
                                                  s.Writable ? L.T("lettura e scrittura", "read and write") : L.T("solo lettura", "read only") }) { Tag = s };
                if (s.Users.Any(u => u == "Everyone" || u == "Tutti")) it.ForeColor = Color.FromArgb(180, 90, 0);
                list.Items.Add(it);
            }
            lbl.Text = status.Error.Length > 0 ? status.Error
                : status.Shares.Count == 0 ? L.T("Nessuna cartella condivisa. Per condividerne una: tasto destro sulla cartella, «Condividi sulla rete...».", "No shared folders. To share one: right-click the folder, \"Share on the network...\".")
                : L.F("Dagli altri PC: \\\\{0}\\nome. In arancione quelle aperte a tutti.", "From the other PCs: \\\\{0}\\name. In orange the ones open to everyone.", Environment.MachineName);
            if (list.Items.Count > 0) list.Items[0].Selected = true;
            UpdateButtons();
        }

        ShareInfo Sel() { return list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as ShareInfo : null; }

        void UpdateButtons() { btnStop.Enabled = btnCopy.Enabled = btnOpen.Enabled = Sel() != null; }

        void OpenSelected()
        {
            var s = Sel();
            if (s == null) return;
            OpenPath = s.Path;
            DialogResult = DialogResult.OK;
        }

        void StopSelected()
        {
            var s = Sel();
            if (s == null) return;
            string orphan = ShareAdmin.OrphanUser(s, status.Shares, ShareAdmin.CreatedUsers);
            using (var ask = new Form { Text = L.T("Smetti di condividere", "Stop sharing"), Font = Font, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                                        ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(480, orphan != null ? 160 : 120),
                                        AutoScaleDimensions = new SizeF(96f, 96f), AutoScaleMode = AutoScaleMode.Dpi })
            {
                ask.Controls.Add(new Label { Text = L.F("Gli altri PC non potranno più aprire {0}. La cartella e i suoi file restano dove sono.", "The other PCs will no longer be able to open {0}. The folder and its files stay where they are.", s.Unc),
                                             Location = new Point(12, 12), Size = new Size(456, 44) });
                var chk = new CheckBox { Text = L.F("Elimina anche l'utente «{0}», creato da CorbolFile per questa condivisione", "Also delete the user \"{0}\", created by CorbolFile for this share", orphan),
                                         Location = new Point(12, 60), Size = new Size(456, 44), Checked = true, Visible = orphan != null };
                ask.Controls.Add(chk);
                var ok = new Button { Text = L.T("Smetti di condividere", "Stop sharing"), Size = new Size(190, 32), Location = new Point(480 - 12 - 100 - 8 - 190, ask.ClientSize.Height - 44), DialogResult = DialogResult.OK };
                var no = new Button { Text = L.T("Annulla", "Cancel"), Size = new Size(100, 32), Location = new Point(480 - 12 - 100, ask.ClientSize.Height - 44), DialogResult = DialogResult.Cancel };
                ask.Controls.Add(ok); ask.Controls.Add(no);
                ask.AcceptButton = ok; ask.CancelButton = no;
                ShareAdmin.Shield(ok);
                if (ask.ShowDialog(this) != DialogResult.OK) return;
                string user = chk.Visible && chk.Checked ? orphan : null;
                if (demo) { status.Shares.Remove(s); Fill(); return; }
                UseWaitCursor = true;
                Task.Factory.StartNew(() => ShareAdmin.RunAdmin(res => ShareAdmin.UnshareScript(s, user, res))).ContinueWith(t =>
                {
                    if (IsDisposed) return;
                    UseWaitCursor = false;
                    string r = t.Exception != null ? t.Exception.InnerException.Message : t.Result;
                    if (r == null && user != null) ShareAdmin.CreatedUsers = ShareAdmin.CreatedUsers.Where(u => !string.Equals(u, user, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (!string.IsNullOrEmpty(r)) MessageBox.Show(this, r, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    if (r == null) Load_();
                }, TaskScheduler.FromCurrentSynchronizationContext());
            }
        }
    }
}
