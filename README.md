# ClipTyper

**The last mile for text that cannot be pasted.**

ClipTyper is a free, open-source Windows tool that types your clipboard as keystrokes into windows where `Ctrl+V` does not work. Press a hotkey and it "pastes as keystrokes" into VM consoles (VMware vSphere/VMRC, Proxmox noVNC, Hyper-V), server consoles (Dell iDRAC, HPE iLO, IPMI, KVM-over-IP), serial consoles, and RDP, Citrix or Horizon sessions without a shared clipboard.

[![Latest Release](https://img.shields.io/github/v/release/unpaved028/ClipTyper?label=latest%20release&color=0B5FFF)](https://github.com/unpaved028/ClipTyper/releases/latest)
[![WinGet](https://img.shields.io/badge/winget-unpaved028.ClipTyper-0B5FFF)](https://github.com/microsoft/winget-pkgs/tree/master/manifests/u/unpaved028/ClipTyper)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-111827)](https://github.com/unpaved028/ClipTyper/releases/latest)
[![License: MIT](https://img.shields.io/github/license/unpaved028/ClipTyper)](LICENSE)
[![CI](https://github.com/unpaved028/ClipTyper/actions/workflows/ci.yml/badge.svg)](https://github.com/unpaved028/ClipTyper/actions/workflows/ci.yml)

```powershell
winget install unpaved028.ClipTyper
```

Or grab **[ClipTyper-Setup.exe](https://github.com/unpaved028/ClipTyper/releases/latest/download/ClipTyper-Setup.exe)** · **[Portable](https://github.com/unpaved028/ClipTyper/releases/latest/download/ClipTyper-Portable.exe)** · **[All releases](https://github.com/unpaved028/ClipTyper/releases/latest)**

> **Official downloads only from GitHub Releases, Winget, Chocolatey and the `unpaved028` Scoop bucket.** Third-party mirrors (including Softonic) may ship outdated or wrapped builds.

<p align="center">
  <img src="media/cliptyper-demo.gif" alt="In a remote console Ctrl+V does nothing; after Ctrl+Alt+V, ClipTyper types the clipboard as key presses" width="800" />
</p>

<p align="center"><sub>Demo console that only accepts key presses, like iLO, iDRAC or noVNC: Ctrl+V does nothing, Ctrl+Alt+V types the clipboard.</sub></p>

<p align="center"><a href="https://unpaved028.github.io/ClipTyper/">Website</a> · <a href="#download--installation">Install</a> · <a href="#features">Features</a> · <a href="#usage">Usage</a> · <a href="#faq">FAQ</a> · <a href="#alternatives">Alternatives</a> · <a href="#settings">Settings</a> · <a href="#changelog">Changelog</a></p>

---

## Why ClipTyper?

When `Ctrl+V` is not available, retyping passwords and commands by hand is slow and error-prone. ClipTyper reads the Windows clipboard on your trigger and types the text character by character via native `SendInput` — no agents on the remote side, no admin rights required for normal use.

What sets it apart: console keyboard layouts (type into a US iLO from a German PC), a fullscreen RDP overlay, credential auto-type, Winget installs, and an explicit [zero-telemetry](SECURITY.md) policy. See [how it compares to other tools](#alternatives) and the [FAQ](#faq).

---

## Target scenarios / tested with

| Environment | Why paste fails | What to use |
|---|---|---|
| **VMware vSphere / VMRC** | Console has no clipboard channel | Delay 30–45 ms · Unicode or VK mode |
| **Proxmox VE noVNC / SPICE** | Browser console ≠ OS clipboard | Delay 30–45 ms · Unicode · Newline: Enter |
| **Hyper-V VM Connection** | Limited clipboard bridging | Delay 25–40 ms · Unicode |
| **Dell iDRAC / HPE iLO / IPMI HTML5** | Canvas console accepts keystrokes only | Delay 40–60 ms · **Key presses (VK)** · Keyboard layout = server layout |
| **KVM-over-IP** (Raritan and similar) | No clipboard pipe into the session | Overlay or hotkey · slower delay if laggy |
| **RDP / Citrix / Horizon** without a shared clipboard | Clipboard redirection is not available in the session | Hotkey in windowed mode · **Overlay** in fullscreen |
| **AWS EC2 / Azure Serial Console** | Raw TTY stream | Delay ~30 ms |
| **MS Teams / Zoom remote control** | Viewer clipboard not bridged | **VK Compatibility Mode** · Newline: Shift+Enter for chat |
| **Web forms that do not accept paste** | The page ignores paste events | Credential Auto-Type · optional clipboard auto-clear |

> Tested another console? Open a [Target Compatibility Report](https://github.com/unpaved028/ClipTyper/issues/new?template=target_compatibility.md).

<p align="center">
  <img src="media/github-social-preview.png" alt="ClipTyper overlay on an HPE iLO remote console login — clipboard typed as keystrokes where paste is not available" width="720" />
</p>

<p align="center"><sub>HPE iLO remote console without paste: ClipTyper types the clipboard as keystrokes (overlay on the right).</sub></p>

### Quick settings cheat sheet

| Target | Recommended settings |
|---|---|
| RDP windowed | Delay `25 ms` · Unicode · `Ctrl + Alt + V` |
| RDP fullscreen | Delay `25 ms` · Unicode · **Floating Overlay** (`Ctrl + Shift + H` to toggle) |
| Citrix / Horizon | Delay `35–50 ms` · Unicode or VK |
| iLO / iDRAC HTML5 | Delay `40–60 ms` · **Key presses (VK)** · Keyboard layout = server layout |

---

## Download & installation

### Winget (recommended)

```powershell
winget install unpaved028.ClipTyper
```

### Chocolatey

```powershell
choco install cliptyper
```

Installs the same Setup build silently. ClipTyper does not start by itself after that; open it from the Start menu.

### Scoop

```powershell
scoop bucket add unpaved028 https://github.com/unpaved028/scoop-bucket
scoop install unpaved028/cliptyper
```

Installs the Portable build; settings are kept across `scoop update`.

### Manual download

| Variant | Description | .NET Runtime? | Download |
|---|---|---|---|
| **Installer** | Non-admin Setup.exe — Start Menu + Autostart | No | **[ClipTyper-Setup.exe](https://github.com/unpaved028/ClipTyper/releases/latest/download/ClipTyper-Setup.exe)** |
| **Portable** | Self-contained single `.exe` | No | **[ClipTyper-Portable.exe](https://github.com/unpaved028/ClipTyper/releases/latest/download/ClipTyper-Portable.exe)** |
| **Slim** | Under 1 MB; needs .NET 10 Desktop Runtime | [Yes](https://dotnet.microsoft.com/download/dotnet/10.0) | **[ClipTyper-Slim.exe](https://github.com/unpaved028/ClipTyper/releases/latest/download/ClipTyper-Slim.exe)** |

Not sure? Use the **Installer**.

A release also contains the plain `ClipTyper.exe`, the file that Setup installs. If you start it on its own, it asks once whether it may add itself to the Start menu and start with Windows. Its settings are in `%AppData%\ClipTyper`.

Integrity:
- The files are not code-signed yet ([code signing policy](CODE_SIGNING.md)), so Windows may show "Windows protected your PC" or "Unknown publisher". Compare the checksum before you choose **More info → Run anyway**: `Get-FileHash .\ClipTyper-Setup.exe`
- Checksums: [`SHA256SUMS.txt`](https://github.com/unpaved028/ClipTyper/releases/latest) on every release
- Origin (from v1.8.2): `gh attestation verify ClipTyper-Setup.exe --repo unpaved028/ClipTyper` confirms that GitHub built the file from this repository ([GitHub CLI](https://cli.github.com/))
- **ClipTyper-Setup.exe (v1.8.2)** SHA-256: `eabca4ebd174caefcf075ae914eb93d759e13d5ed4243dedd92162c490844a1c`
- VirusTotal: [**0 of 69**](https://www.virustotal.com/gui/file/eabca4ebd174caefcf075ae914eb93d759e13d5ed4243dedd92162c490844a1c) on the v1.8.2 installer (scanned 31 December 2026). Results for the other files are in [SECURITY.md](SECURITY.md).

---

## Trust & privacy

- **Zero telemetry** — no analytics and no product metrics. See [SECURITY.md](SECURITY.md).
- **Clipboard stays local** — read only when you trigger typing; never written to disk or sent to a server.
- **Almost offline** — the only network call is an optional GitHub Releases update check. It is on by default and can be turned off in Settings. No other outbound traffic.
- **Open source (MIT)** — review the code; verify release checksums.
- **Code signing policy** — how releases are built, approved and (once set up) signed: [CODE_SIGNING.md](CODE_SIGNING.md).
- **UIPI respected** — non-elevated ClipTyper will not silently type into Administrator windows.

---

## Features

- Works where paste is not available — KVM and VM consoles, iLO/iDRAC, serial consoles, remote sessions without a shared clipboard
- Two typing methods: **characters (Unicode)** for local apps and RDP, or **key presses (VK Compatibility Mode)** for consoles, with a selectable **console keyboard layout** (e.g. type into a US-layout iLO console from a German PC)
- Switch typing method and console layout right from the tray or overlay menu
- **Credential Auto-Type** — two-stage username/password with Tab / Newline / custom delimiters
- Flexible newlines — `Enter`, `Shift + Enter`, `Space`, or `Ignore`
- Always types the plain-text clipboard content (RTF/HTML formatting is ignored)
- Optional humanized typing jitter (±1–50 ms)
- Escape abort, focus-loss protection, single-instance guard, long-text confirmation, input sanitization
- Floating **overlay** for fullscreen RDP (edge snap, multi-monitor, size 25–200%)
- Configurable hotkeys (type + overlay toggle)
- Light and dark mode (follows Windows, or choose in Settings), Windows 11 style menus, crisp icons on scaled displays
- Portable single-exe or non-admin installer
- Optional auto update check with tray/overlay badge

---

## Usage

### Hotkey

1. Start ClipTyper — tray icon appears  
2. Copy text (`Ctrl+C`)  
3. Focus the target window  
4. Press **`Ctrl + Alt + V`** — ClipTyper types the clipboard  

Press **`Escape`** (or tray **Stop Typing**) to abort. Double-click the tray icon to open Settings, or just start ClipTyper again.

### Remote console with a different keyboard layout

Consoles such as iLO, iDRAC, vSphere/VMRC, or KVM-over-IP pass on key presses, and the server interprets them with its own keyboard layout. If your PC uses German and the server uses US, special characters in passwords come out wrong.

In **Settings → Keyboard**, choose **Key presses (VK Compatibility Mode)** and set the **keyboard layout** to the server's layout (for example *English (United States)*). ClipTyper then presses the keys that produce each character on that layout. Characters the layout cannot produce at all (such as `ä` on a US layout) are listed before typing starts, so a password is never typed wrong silently.

ClipTyper switches Caps Lock off on your PC while it types. The remote system can have its own Caps Lock: if letters arrive in the wrong case, switch it off there.

Switching between consoles: right-click the tray icon or the overlay button and pick **Keyboard layout** (choosing a layout also turns on VK Compatibility Mode) or toggle **VK Compatibility Mode**. In fullscreen RDP / KVM sessions the overlay menu is the one within reach.

### From a password manager, without the clipboard

`ClipTyper.exe --type` types text that another program hands over through a pipe. The clipboard and its history never see it. The command is off by default: turn it on under Settings → **Credentials**.

```bat
op read "op://Vault/Server/password" | ClipTyper.exe --type
bw get password my-server | ClipTyper.exe --type
```

1. Run the command, for example from a Command Prompt. If Windows does not find it, use the full path; the installer puts it at `%LocalAppData%\Programs\ClipTyper\ClipTyper.exe`. A small window opens; it waits if the password manager asks you to unlock it first
2. Click into the window that should get the text. The small window shows its program and title
3. Click **Type**. Your typing method, keyboard layout and Credential Auto-Type settings apply, and `Esc` stops

The text has to be UTF-8; anything else is refused instead of typed incorrectly. Line breaks at the end are removed, so Enter is not pressed. Never pass a password as an argument: other programs can see it.

Windows PowerShell 5.1 replaces characters such as `ä` or `€` with `?` in a pipe, and ClipTyper cannot notice that. Use the Command Prompt, or run this first: `$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)`

Exit codes: `0` typed, `1` not typed, `2` switched off or called incorrectly.

### Overlay (fullscreen RDP / KVM)

Global hotkeys are often captured by the remote session. Enable **Show the overlay button** in **Settings → Overlay** (or toggle with **`Ctrl + Shift + H`**), hover the edge icon, click to type into the previously focused window.

---

## Settings

Double-click the tray icon (or right-click → **Settings**):

| Tab | Setting | Description | Default |
|---|---|---|---|
| Typing | **Type the clipboard** | Hotkey to start typing. Settings warns if other programs use the shortcut, see [FAQ](#ctrl--alt--v-already-does-something-else-on-my-pc-what-now) | `Ctrl + Alt + V` (installations from v1.7.0 or earlier keep `Ctrl + Shift + T`) |
| Typing | **Delay between keys** | 5–100 ms | 25 ms |
| Typing | **Humanized timing** | Random variance ±1–50 ms | Off (±5 ms) |
| Typing | **Line breaks** | `Enter`, `Shift + Enter`, `Space`, or `Ignore` | `Enter` |
| Typing | **Remove invisible characters** | Strip BOM, zero-width spaces, null bytes | On |
| Typing | **Ask before typing more than** | Confirm long texts | On (5,000 characters) |
| Keyboard | **Typing method** | *Characters (Unicode)* for local apps and RDP; *Key presses (VK Compatibility Mode)* for iLO, iDRAC, VMRC, Hyper-V, KVM | Characters |
| Keyboard | **Keyboard layout** | Layout of the console (key presses only); characters it cannot type are listed before typing. Caps Lock is switched off while typing and restored | Same as this PC |
| Credentials | **Mode** | Two-stage login for text with exactly two parts (`user<Tab>password`, line break, or custom delimiter) | Disabled |
| Credentials | **Custom delimiter** | Text between user name and password, then Tab or Enter | — |
| Credentials | **Pause before password** | 50–2000 ms | 200 ms |
| Credentials | **Clear the clipboard after** | Only if it still holds the typed credentials; Windows clipboard history is not cleared | Off (5 s) |
| Credentials | **Allow the command ClipTyper.exe --type** | Types text from another program, see [above](#from-a-password-manager-without-the-clipboard) | Off |
| Overlay | **Show the overlay button** | Floating button for fullscreen RDP / KVM | Off |
| Overlay | **Size / Monitor / Reset position** | 25–200%, display, default edge position | 100%, primary |
| Overlay | **Show or hide the overlay with a shortcut** | Toggle hotkey (can be disabled) | `Ctrl + Shift + H` |
| General | **Theme** | Auto (System), Light, Dark | Auto (System) |
| General | **Start ClipTyper with Windows** | *(Installed version)* The plain `ClipTyper.exe` asks once before it turns this on | On |
| General | **Check for updates automatically** | GitHub check on launch (max 1× / 24 h) | On |
| General | **Play a sound when typing finishes** | | Off |
| General | **Write a diagnostic log** | Local `clip-typer.log`, never contains clipboard text; **Open folder** shows it | On |

---

## FAQ

### Why does Ctrl+V not work in my VM or server console?

Many consoles only pass on key presses. A browser console such as noVNC or the iLO/iDRAC HTML5 console draws the remote screen as an image, and the VMware, Hyper-V or KVM-over-IP console often has no clipboard channel into the guest. Your local clipboard never reaches the remote system. ClipTyper works around this by pressing the keys for each character, so the remote side sees normal typing.

### How do I paste a long password into an iLO, iDRAC or vSphere console?

Copy the password, click into the console, and press **`Ctrl + Alt + V`**. For iLO, iDRAC, VMRC and KVM-over-IP, set **Settings → Keyboard → Typing method** to *Key presses (VK Compatibility Mode)* and choose the server's keyboard layout. See [Remote console with a different keyboard layout](#remote-console-with-a-different-keyboard-layout). The [console guide](https://unpaved028.github.io/ClipTyper/paste-into-remote-console.html) lists the settings and built-in paste functions per console.

### Special characters come out wrong (for example `y` and `z` swapped, or `@` missing). What can I do?

The console probably uses a different keyboard layout than your PC. Choose *Key presses (VK Compatibility Mode)* and set the keyboard layout to the console's layout. ClipTyper lists characters that the layout cannot produce before it starts typing.

### Characters are skipped or doubled. What helps?

Raise **Delay between keys** in Settings. Browser and HTML5 consoles usually need 40–60 ms; local apps and RDP work with 25 ms.

### `Ctrl + Alt + V` already does something else on my PC. What now?

Choose another shortcut in **Settings → Typing**. While ClipTyper runs, its hotkey no longer reaches other programs. `Ctrl + Alt + V` is also *Paste Special* in Microsoft Office. And because Windows treats `AltGr` like `Ctrl + Alt`, a character that your keyboard has on `AltGr + V` cannot be typed either.

### The hotkey does nothing in fullscreen RDP or a KVM viewer.

Fullscreen remote sessions often grab every key combination. Turn on the **overlay button** (`Ctrl + Shift + H` or **Settings → Overlay**) and click it instead of using the hotkey.

### Can ClipTyper type into an Administrator window?

Not when ClipTyper runs as a normal user. Windows blocks input from normal programs into elevated windows (UIPI), and ClipTyper shows a warning instead of typing nothing silently. See [SECURITY.md](SECURITY.md#user-interface-privilege-isolation-uipi).

If you need it, right-click ClipTyper and choose **Run as administrator**. If ClipTyper is already running, it offers to restart with these rights. When Windows asks for the password of another account, ClipTyper runs with the settings of that account.

### Does ClipTyper need admin rights or send my clipboard anywhere?

No. It installs per user, runs without admin rights, and reads the clipboard only when you trigger typing. Nothing is written to disk or sent over the network. The only network call is the optional update check against GitHub Releases. Details: [Trust & privacy](#trust--privacy).

### Can I type a username and a password in one go?

Yes. Turn on **Credential Auto-Type**, copy `user<Tab>password` (or user and password on two lines, or with your own delimiter), and ClipTyper types the user name, switches to the password field, then types the password. It can clear the clipboard afterwards.

### Can I stop typing halfway?

Press **`Escape`**, or choose **Stop Typing** in the tray or overlay menu. Typing also stops when the target window loses focus.

### My antivirus flags ClipTyper. Is it safe?

Programs that simulate keystrokes and are not code-signed yet can trigger heuristic detections. ClipTyper is open source, every release has SHA-256 checksums, and a past Microsoft Defender false positive was removed by Microsoft. See [SECURITY.md](SECURITY.md#-antivirus--edr-heuristic-detections-false-positives).

### Does ClipTyper run on macOS or Linux?

No, ClipTyper is a Windows 10/11 app. It does work when the target is a Linux or macOS machine inside a VM, console or remote session that you open from Windows.

---

## Alternatives

Several good tools type the clipboard as keystrokes. Which one fits depends on your setup.

| Tool | Good fit when | Compared with ClipTyper |
|---|---|---|
| **The console's own paste feature** (for example a virtual clipboard or "paste text" menu in some iDRAC, iLO, Proxmox or VMware versions) | Your console has one and it works for your text | Nothing to install. ClipTyper adds one hotkey that works the same way in every console. |
| **[ClickPaste](https://github.com/Collective-Software/ClickPaste)** | You want a tiny open-source tool where you click the target window to type | ClipTyper adds console keyboard layouts, a fullscreen overlay and credential auto-type. |
| **AutoHotkey script** (`SendText` / `SendRaw`) | You already use AutoHotkey and want full control | ClipTyper needs no scripting and handles keyboard layouts, line breaks and abort for you. |
| **Remote Desktop Manager "Type clipboard"**, Splashtop "paste clipboard as keystrokes" | You already manage your sessions in that product | ClipTyper works with any window and any remote tool, and is free and standalone. |
| **Password manager auto-type** (for example KeePass) | The text is a stored credential | ClipTyper types any clipboard text, not only saved entries. Both can be used side by side. |

---

## How it works

```
Clipboard text → SendInput (Unicode or VK keystrokes) → Focused window
```

- Background typing worker; UI stays responsive  
- Single typing session at a time  
- User-space only (HKCU autostart) — no admin required for normal installs  

---

## Building from source

```bash
git clone https://github.com/unpaved028/ClipTyper.git
cd ClipTyper
dotnet test ClipTyper.sln -c Release

# Portable (self-contained + portable.marker)
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true -o ./publish-portable
New-Item -Path ./publish-portable/portable.marker -ItemType File

# Slim (framework-dependent + portable.marker)
dotnet publish -c Release -r win-x64 --self-contained false /p:PublishSingleFile=true -o ./publish-slim
New-Item -Path ./publish-slim/portable.marker -ItemType File

# Winget / installed mode (no marker; settings in AppData)
dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true -o ./publish-winget

# Installer (Inno Setup), after the Winget build
iscc setup.iss
```

Requires [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), and [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or later for the installer.

---

## Changelog

### v1.9.0
**New**
- `ClipTyper.exe --type` types text from a password manager or another program without the clipboard. Off by default; you confirm the target window each time

### v1.8.2
**Changed**
- The plain `ClipTyper.exe` from the release page asks once before it adds itself to the Start menu and starts with Windows. The installer and the portable versions work as before
- A tab in the text is now typed with the Tab key, like Enter, so forms move on to the next field
- If ClipTyper is already running, starting it again opens its settings. Started as administrator, it offers to take the place of the running one, so that it can type into administrator windows

**Improved**
- Shortcuts in Settings: readable key names, the Windows key can be used, and a warning if Microsoft Office or Edge use the shortcut or if it blocks an AltGr character
- The overlay button stays at its screen edge after a restart and returns to its own monitor after docking
- The duration shown before a long text is typed is realistic
- About shows the right update command for Winget, Chocolatey or Scoop

**Security**
- Typing never starts without a known target window. The key between username and password is only sent while that window has the focus, and the password is not typed if Windows blocks that key
- The text always goes into the window that is in front when you press the hotkey or click the overlay button, also right after switching windows, and never into ClipTyper's own windows
- After credentials, the clipboard is cleared even if another program is using it at that moment. If that does not work, ClipTyper tells you
- Esc also stops right at the start, when it is only tapped briefly, and between username and password
- Hidden text-direction characters and C1 control characters in the clipboard are no longer typed
- If Windows loads a similar keyboard layout instead of the chosen one (US instead of US-International), ClipTyper says so and does not type
- The log no longer contains the length of typed text, and stays empty from the start when it is turned off
- The update check only opens release pages of this project
- The installer calls Windows tools by their full path
- Releases have a signed proof of origin: `gh attestation verify`

**Fixed**
- ClipTyper no longer crashes, or reports an empty clipboard, when another program is using the clipboard
- Settings no longer get lost when the settings file is in use or damaged at startup. ClipTyper tells you and keeps the old file
- Ctrl, Alt, Shift or the Windows key no longer change the text when you press them while ClipTyper types. It waits until you release the key
- Holding the hotkey no longer types the text again, and the held key no longer slips into the typed text
- If Windows blocks the input, ClipTyper stops and says so instead of reporting success
- No key stays pressed when ClipTyper is closed while it types
- ClipTyper keeps running when a sign-out or shutdown is cancelled
- Protected programs such as antivirus windows are no longer mistaken for administrator windows
- The overlay button types into the window you used before, also after you have closed Settings or About
- A double-click on the overlay button no longer stops typing. The button also slides out at the edge between two monitors with different scaling, slides back after its menu is closed, and stays visible in a corner
- In Settings, the shortcut field no longer swallows the keys meant for other fields and accepts the shortcut that is in use. The two shortcuts can be swapped in one step
- The size of the overlay button is only a preview until you save, and what you change in the tray menu while Settings is open is kept
- Unusual line breaks (vertical tab, form feed, NEL) are typed as line breaks instead of joining two words
- The update check works behind a proxy that asks for your Windows sign-in
- The installer closes a running ClipTyper properly and without asking, leaves the automatic start off if you have turned it off, and does not install on 32-bit Windows, where ClipTyper cannot run

### v1.8.1
**Improved**
- When you update with the installer while ClipTyper is running, it now offers to close it for you
- The installer's last page mentions the automatic update check (at most once a day) and where to turn it off

**Fixed**
- With "Line breaks: Space" and key presses (VK Compatibility Mode), the space that replaces a line break is now typed as a key press, so consoles that only read key positions (iLO, iDRAC, KVM-over-IP) no longer drop it ([#4](https://github.com/unpaved028/ClipTyper/issues/4))

### v1.8.0
**New**
- Choose the keyboard layout of the remote console, so passwords are typed correctly even when the console uses a different layout (for example a US iLO console from a German PC)
- Before typing, ClipTyper lists characters that the console keyboard layout cannot produce, instead of typing them wrong
- Switch the typing method and the keyboard layout directly from the tray menu or the overlay menu, also inside fullscreen remote sessions
- Light and dark mode: ClipTyper follows the Windows setting, or choose Light or Dark in Settings
- A short welcome after installing, and a note about new features after an update

**Improved**
- A clearer Settings window with five tabs: Typing, Keyboard, Credentials, Overlay and General
- Modern Windows 11 style menus and crisp icons in the notification area, also on scaled displays
- Questions before typing are clearer, and affected characters stay hidden until you click "Show characters"
- Characters typed with dead keys (such as ^) or AltGr now come out correctly when typing key presses
- Caps Lock no longer inverts typed letters when typing key presses
- Better compatibility with consoles that read key positions (iLO, iDRAC, VMRC, KVM-over-IP)
- Sharper display on scaled screens (125 %, 150 % and more)
- Double-click the tray icon to open Settings
- The diagnostic log notes how each typing run was done (never the text), and Settings can open its folder for bug reports
- Easier to read update notes in the About dialog
- New default hotkey Ctrl + Alt + V for new installations, so browser and terminal shortcuts stay free; existing installations keep their hotkey

**Fixed**
- Hiding the overlay no longer closes ClipTyper
- The Portable and Slim versions now keep their settings next to the program and no longer add themselves to Windows startup
- The overlay keeps its size after a restart
- A hotkey that was taken by another app at startup is no longer lost when you save the settings
- Credential Auto-Type only reacts to text with exactly two parts, such as user name and password; other multi-line text is typed normally
- Clipboard auto-clear only clears the clipboard if it still contains the typed credentials
- Warnings while typing now appear as notifications, and questions appear in front of fullscreen remote sessions
- Text with old Mac-style line breaks keeps its line breaks
- Control characters in copied text are no longer typed, so they cannot trigger shortcuts in the target window
- Emoji and other special symbols are typed more reliably
- The Plain-Text Mode setting was removed because ClipTyper always types plain text
- Several smaller fixes for the tray icon, the update check, and the Settings and About windows

### v1.7.0
- ClipTyper now runs on the current supported .NET release (.NET 10)
- Settings are organized into Typing, Overlay, and App tabs with streamlined keyboard navigation
- Credential typing no longer writes how many characters were typed into the local log
- Clearer configuration for update checks and credential clipboard clearing delay

### v1.6.1
- Stop Typing from tray, overlay menu, or active overlay click
- Target compatibility matrix for RDP, Citrix, Horizon, iLO/iDRAC, serial consoles
- Security policy & zero-telemetry commitment (`SECURITY.md`)
- Portable read-only media fallback to LocalAppData
- Diagnostic logging toggle; clearer tray balloons
- Custom credential transition key (`Tab` / `Enter`)
- `SHA256SUMS.txt` on every release; hermetic tests & analysis cleanup

### v1.6.0
- Credential Auto-Type (Tab / Newline / custom delimiters)
- Credential safety (no password logging, focus check, optional clipboard clear)
- Configurable newlines, plain-text mode, typing jitter
- `TypingService` isolation and stability fixes

### v1.5.1
- Installer graceful shutdown while ClipTyper is running

### v1.5.0
- Escape / focus-loss abort, single-instance guard
- VK compatibility mode, input sanitization, long-text confirmation
- UIPI elevation warning, overlay/tray progress, rotating log

### v1.4.0
- Inno Setup installer, overlay scaling & multi-monitor, edge peek, overlay toggle hotkey

### v1.2.0
- Manual update check; blocked hotkey validation  
- **Deprecated for download — use [latest release](https://github.com/unpaved028/ClipTyper/releases/latest).**

---

## License

[MIT](LICENSE)
