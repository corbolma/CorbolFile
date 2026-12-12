# Network and file exchange

Since 0.3.0 CorbolFile can move files between the PCs of the same network (home or office) in three ways:

| Way | When to use it | Needed on the other PC |
|---|---|---|
| [Open the shared folders of a PC](#opening-a-pc-on-the-network) | the other PC already has shared folders (a NAS, the office PC) | Windows file sharing |
| [Share a folder](#sharing-a-folder) | you want the others to open one of your folders whenever they like | nothing: File Explorer or CorbolFile is enough |
| [Direct transfer](#direct-transfer-between-two-corbolfiles) | you want to send some files to someone right now, once | CorbolFile, with the **Receive files** window open |

Everything stays on the local network: no file goes through the Internet or an external service.

## The Network section
In **Places**, under *Devices*, there is **Network** with:
- the **recently opened PCs** (12 at most; right click → *Remove from recent*);
- the **PCs with shared folders found by [CorbolIp](https://github.com/corbolma/CorbolIp)**: if CorbolIp is open they are asked for at startup, otherwise the **Find PCs with CorbolIp** item starts it and scans the network. You see the name you gave the device in CorbolIp;
- the PCs Windows already knows (on today's networks often none);
- **Open a PC...**: type the name or the IP address (`OFFICE-PC`, `192.168.1.20`);
- **Receive files from a PC...** and **Shared by this PC...**.

## Opening a PC on the network
A click on a PC (or `\\NAME` typed in the path) shows its **shared folders**; hidden shares (with `$`, like `C$`) and printers are not shown. From there you go into the folders and work as on the disk: **F5/F6**, drag and drop, **Ctrl+Z**. `..` goes back to the PC list and then to *This PC*.

### User and password
If the PC asks you to sign in, the **Windows window** for user and password shows up: type a user **of that PC** (e.g. `OFFICE-PC\mario`, or the Microsoft account email with its password, not the PIN). The **Remember my credentials** box belongs to Windows and saves them in *Credential Manager*: CorbolFile neither sees nor saves passwords.

Right click on the PC → **Sign in with another user...** to switch user. If Windows is already connected to that PC with another user it refuses the switch: close the windows open on that PC (in File Explorer too) or sign out of Windows and back in.

## Sharing a folder
Right click on a folder → **Share on the network...** (or on the background: *Share this folder on the network...*).

- **Network name**: the others will open it as `\\YOURPC\Name`.
- **Permissions**: **read only** (recommended, the default) or read and write.
- **Who can get in**:
  - **your user**: on the other PC you type your Windows user name and password;
  - **a new user, only for this share**, with a password of at least 8 characters to give to whoever needs to get in. The user does not show up on the Windows sign-in screen.
- **Network**: the window checks that the network is **private** and that file sharing is on. On a public network it does not share until you tick *Make the network private* (do it only for your home or office network). If needed it turns on *File and Printer Sharing* in the firewall, **only for private networks**, and starts the *Server* service.

Press **Share**: Windows asks for administrator confirmation (the shield on the button). At the end the address to use on the other PCs shows up, with the **Copy** button.

For safety CorbolFile **never shares with "Everyone"** or without a password, and does not share whole drives, system folders (Windows, Program Files, AppData) or the whole profile.

### Stop sharing
**⋯** menu or Network section → **Folders shared by this PC...**: the list with name, folder, who gets in and permissions (in orange the ones open to everyone, maybe created with other programs). **Stop sharing** removes the share: the folder and its files stay where they are. If the user was created by CorbolFile and no other share uses it, it offers to delete it.

## Direct transfer between two CorbolFiles
To send files and folders to another PC without sharing anything.

**On the receiving PC**: Network section → **Receive files from a PC...** (or **⋯** menu).
- The PC is visible and listens **only while this window is open**, for **10 minutes** (*10 more minutes* to go on), and **only on a private network**.
- The first time **Allow in the firewall** may be needed: it creates a rule for CorbolFile, only for private networks (it asks for administrator confirmation). If Windows shows its own firewall alert, allow private networks.
- Files arrive in **Downloads\Received** (*Change...* to choose another one). Nothing is ever overwritten: if `Photos` is already there, `Photos (2)` arrives. The modification date stays the original one.

**On the sending PC**: select files and folders, right click → **Send to a PC...**. The PCs with the *Receive* window open show up; if it is not there, type the address (`192.168.1.20`, or `192.168.1.20:47900` if the other one shows a different port). Press **Send**.

**The code**: the same **6-digit code** (e.g. *482 913*) shows up on both PCs. The receiver sees who is sending, how many files and how big, and presses **Accept** only if the code is the same on the other screen. If the codes are different someone got in the middle: **Refuse**. Without an answer within 2 minutes the transfer is refused.

Either side can cancel at any time; a half file does not stay (it is written as `.part` and takes its name only when complete).

### How it is protected
- The two PCs exchange a key (ECDH P-256); the encryption keys and the 6-digit code come from that key.
- Every block is encrypted (AES-256) and signed (HMAC-SHA256 with its sequence number): a changed, repeated or moved block stops the transfer.
- The receiver checks every name: no `..`, absolute paths or Windows reserved names; a request with names like these is refused before even asking you.
- Ports: TCP **47810** (another one if it is busy) and UDP **47811** to be found.

## If something goes wrong
| Problem | What to do |
|---|---|
| *"... does not answer"* when opening a PC | is it on, on the same network, with file sharing on? Try the IP address instead of the name |
| The PC asks for the password but does not accept it | you need a user **of that PC**; with a Microsoft account use the account email and password, not the PIN. A user without a password cannot get in from the network |
| The others do not see the shared folder | the network must be private on **this** PC; also check an antivirus with its own firewall |
| *Send to a PC* does not find the other PC | on the other PC the *Receive files* window must be open (and listening, in green); try typing the IP address. Some guest Wi-Fi networks isolate devices from each other |
| The transfer stops at the beginning | on the receiving PC press *Allow in the firewall* |
