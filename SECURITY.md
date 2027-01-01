# Security Policy & Threat Model

ClipTyper is designed from the ground up for use by IT professionals, system administrators, and security-conscious users. This document describes ClipTyper's security posture, threat model, and vulnerability reporting procedures.

---

## 🔒 Zero Telemetry & Privacy Commitment

* **Zero Telemetry:** ClipTyper collects, logs, and transmits **zero telemetry or analytics**.
* **Zero Cloud Services:** ClipTyper has no backend servers and relies on no cloud infrastructure.
* **Network Activity:** The **only** network interaction is an optional, throttled check against the public GitHub Releases API (`https://api.github.com/repos/unpaved028/ClipTyper/releases/latest`) to inform users of new releases. This can be disabled in Settings at any time.
* **No Credential Persistence:** Clipboard contents and auto-typed credentials are processed entirely in volatile memory and are **never** written to disk or configuration files.
* **Diagnostic Log:** A local file that you can turn off in Settings. For each run it notes the start and end in whole seconds, the typing settings and the name of the target program, never the text or its length. From the times, the length can only be estimated roughly.

---

## 🛡️ Threat Model

### What ClipTyper Does
* Reads the current Windows Clipboard content upon user trigger (global hotkey or overlay button click).
* Simulates standard keyboard input using the Windows `SendInput` API into the currently focused foreground window.
* If you have turned it on: `ClipTyper.exe --type` types text that another program hands over through standard input (see below).
* Persists user preferences locally in a standard JSON file (`settings.json`).

### What ClipTyper Does NOT Do
* **Does NOT hook system-wide keystrokes:** ClipTyper is not a keylogger. It registers specific Windows global hotkeys via `RegisterHotKey` and does not install low-level keyboard hooks (`WH_KEYBOARD_LL`).
* **Does NOT monitor clipboard history:** ClipTyper reads the clipboard **only** when explicitly triggered by the user. It does not run clipboard listeners or retain clipboard history.
* **Does NOT bypass Windows security controls:** ClipTyper respects Windows User Interface Privilege Isolation (UIPI). A non-elevated ClipTyper process cannot inject keystrokes into elevated (Administrator) windows without user awareness.
* **Does NOT require Administrator privileges:** ClipTyper runs entirely in standard user space (Medium Integrity Level).

---

## 🛑 Windows Security & Isolation Boundaries

### User Interface Privilege Isolation (UIPI)
Windows prevents lower-integrity applications from sending input messages to higher-integrity windows. When ClipTyper detects that the active target window is elevated while ClipTyper is running as a standard user, it types nothing and shows a notification from the tray icon. ClipTyper only gets these rights if you start it as administrator yourself.

### Credential Auto-Type Safety
When using two-stage credential typing:
1. ClipTyper performs an active focus verification check between Stage 1 (Username) and Stage 2 (Password) to ensure focus was not stolen. The Tab or Enter in between is only sent while the target window has the focus, and the password is not typed if Windows blocks that key.
2. Trailing line terminators are trimmed from the password stage to prevent unintended form submission.
3. An optional post-type clipboard auto-clear can wipe the clipboard after credential typing. It is off by default. When enabled, ClipTyper waits the configured delay before clearing (default 5 seconds, allowed range 1–60 seconds). The clipboard is only cleared if it still holds the typed text. While another program is using the clipboard, ClipTyper keeps trying for up to 30 seconds, then it shows a warning. Windows clipboard history (`Win+V`) and cloud clipboard sync are not cleared; turn them off if you copy credentials.

### Text From Other Programs (`--type`)
The command is off by default (Settings → Credentials). When it is on:
1. Text is only accepted through standard input. Arguments are refused, because other programs can see them. There is no network port, no link scheme such as `cliptyper://`, and no way to reach the ClipTyper in the tray: each command runs in a process of its own, which ends after one attempt.
2. Nothing is typed until you have chosen the target window and clicked **Type**. The window shows the program and title of the target, never the text. The focus, administrator and `Esc` checks are the same as for the clipboard.
3. The clipboard is neither read nor changed, and the text is not written to disk or to the log.

**What it does not protect against:** a program that already runs under your Windows account can turn the setting on, simulate the click, or send keystrokes itself without ClipTyper. Windows offers no boundary there.

---

## 🔍 Antivirus & EDR Heuristic Detections (False Positives)

Because ClipTyper calls native Windows APIs (`SendInput`, `RegisterHotKey`, `AttachThreadInput`) to simulate raw keystrokes and restore window focus in RDP environments, some Endpoint Detection and Response (EDR) or Antivirus engines may flag it heuristically.

ClipTyper is 100% open-source C# with no obfuscation. We encourage security teams and administrators to review and build the source code directly:
* Reproducible build instructions are available in [CONTRIBUTING.md](CONTRIBUTING.md).
* Cryptographic release checksums (`SHA256SUMS.txt`) are provided with every GitHub release.
* Proof of origin (from v1.8.2): `gh attestation verify ClipTyper-Setup.exe --repo unpaved028/ClipTyper` confirms that a file was built by GitHub Actions from this repository.
* Code signing policy (build, approval and planned signing of releases): [CODE_SIGNING.md](CODE_SIGNING.md).
* VirusTotal (latest installer, v1.8.2): [0 of 69](https://www.virustotal.com/gui/file/eabca4ebd174caefcf075ae914eb93d759e13d5ed4243dedd92162c490844a1c) (`eabca4ebd174caefcf075ae914eb93d759e13d5ed4243dedd92162c490844a1c`), scanned 31 December 2026. `ClipTyper.exe` is the same file as Portable: [0 of 63](https://www.virustotal.com/gui/file/223393c23e222b341775616da6bf90d03a35568f1f2f03ae22ef45b0efb6f1db). Slim: [0 of 70](https://www.virustotal.com/gui/file/658c7cc98d9254d57f0790b2a74478a142a3e0991bc44a0f158374f3bd158f54). Previous installer v1.8.1: [0 of 69](https://www.virustotal.com/gui/file/61c0ed3398f49c985f6c0c6ec68720fbc02691f0075e90b6b9c4cec925a17dea). Installer v1.8.0: [0 of 68](https://www.virustotal.com/gui/file/d115c50fbdbea9e48f90871cf70c3650bb146c10521d086335d770b3b2ef48fc), re-scanned after Microsoft removed a false positive (see below). Re-scan after each release; unsigned `SendInput` utilities can still trigger heuristic detections that are not malware.

### Known false positive: Microsoft Defender flags the v1.8.0 installer

* **Resolved on 25 October 2026:** Microsoft removed the detection. The analyst found that the file does not meet Microsoft's criteria for malware or potentially unwanted applications. Downloads and `winget upgrade unpaved028.ClipTyper` work again.
* **History:** on 25 October 2026 Microsoft Defender reported `Trojan:Win32/Wacatac.B!ml` (also shown as `Trojan:Win32/Wacatac.C!ml`) for `ClipTyper-Setup.exe` v1.8.0, SHA-256 `d115c50fbdbea9e48f90871cf70c3650bb146c10521d086335d770b3b2ef48fc`, as the only one of 69 engines on VirusTotal. The `!ml` suffix marks a verdict of Defender's machine-learning model, not a signature of known malware; new, unsigned programs that simulate keystrokes are a typical trigger. It blocked the download and `winget upgrade` until the file, submitted as a false positive, was cleared. On 31 December 2026 it reported the same name for `ClipTyper-Setup.exe` and `ClipTyper.exe` v1.8.2, again as the only engine. Both were clean in a new scan later that day, and only then was v1.8.2 offered as an update.
* **If Defender still blocks it:** update the definitions (Windows Security → Virus & threat protection → Protection updates), then download again.

---

## 📬 Reporting a Vulnerability

If you discover a potential security vulnerability in ClipTyper, please report it privately:

* **GitHub (preferred):** [Report a vulnerability](https://github.com/unpaved028/ClipTyper/security/advisories/new). Only you and the maintainer can see the report.
* **Email:** `cliptyper-support.payroll373@passmail.com`
* **Response SLA:** We commit to acknowledging receipt within 48 hours and providing regular remediation updates.
* **Public Disclosure:** Please do not open public GitHub issues for undisclosed vulnerabilities until a fix has been coordinated.
