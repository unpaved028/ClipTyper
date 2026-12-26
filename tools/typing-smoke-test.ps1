<#
Types for real: starts ClipTyper, presses its hotkey or clicks its overlay button, and compares what
arrives in the window of another program, which is this script. CI runs it after the unit tests:

  pwsh tools/typing-smoke-test.ps1 -Exe publish-winget/ClipTyper.exe

It takes over keyboard, mouse and clipboard, so do not run it on a PC that somebody is working on.
#>
param([Parameter(Mandatory)] [string] $Exe)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -Namespace Smoke -Name User32 -MemberDefinition @'
[DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, uint data, IntPtr extra);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string className, string title);
[DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr LoadKeyboardLayoutW(string id, uint flags);
[DllImport("user32.dll")] public static extern bool OpenClipboard(IntPtr window);
[DllImport("user32.dll")] public static extern bool CloseClipboard();
'@
$user32 = [Smoke.User32]
$CTRL = 0x11; $ALT = 0x12; $SHIFT = 0x10; $V = 0x56

# A portable copy: settings and log stay in this folder
$folder = Join-Path ([IO.Path]::GetTempPath()) 'ClipTyper typing test'
New-Item $folder -ItemType Directory -Force | Out-Null
$app = Join-Path $folder 'ClipTyper.exe'
$log = Join-Path $folder 'clip-typer.log'
Copy-Item $Exe $app -Force
New-Item (Join-Path $folder 'portable.marker') -ItemType File -Force | Out-Null

# ── Helpers ─────────────────────────────────────────────────────────

# Lets this script's windows work for a while, or until the condition is true
function Wait([int] $Milliseconds, [scriptblock] $Until = { $false }) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.ElapsedMilliseconds -lt $Milliseconds -and -not (& $Until)) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 5
    }
}

function KeyDown([byte] $Key) { $user32::keybd_event($Key, 0, 0, 0) }
function KeyUp([byte] $Key) { $user32::keybd_event($Key, 0, 2, 0) }

function Press-Hotkey {
    $CTRL, $ALT, $V | ForEach-Object { KeyDown $_; Wait 30 }
    $V, $ALT, $CTRL | ForEach-Object { KeyUp $_; Wait 30 }
}

function Click([int] $X, [int] $Y) {
    [void]$user32::SetCursorPos($X, $Y)
    Wait 50
    $user32::mouse_event(2, 0, 0, 0, 0)
    Wait 30
    $user32::mouse_event(4, 0, 0, 0, 0)
}

function Get-MessageWindow { $user32::FindWindowW([NullString]::Value, 'ClipTyper message window') }

function Stop-ClipTyper {
    [void]$user32::PostMessageW((Get-MessageWindow), 0x10, 0, 0) # WM_CLOSE
    Wait 5000 { -not (Get-Process ClipTyper -ErrorAction SilentlyContinue) }
}

function Start-ClipTyper([hashtable] $Settings) {
    if (Get-Process ClipTyper -ErrorAction SilentlyContinue) { Stop-ClipTyper }
    @{ AutoUpdateCheckEnabled = $false; KeystrokeDelayMs = 10 } + $Settings | ConvertTo-Json |
        Set-Content (Join-Path $folder 'settings.json')
    Start-Process $app
    Wait 20000 { (Get-MessageWindow) -ne 0 }
    Wait 1500
    if ((Get-MessageWindow) -eq 0) { throw 'ClipTyper did not start' }
}

function Compare-Text([string] $Name, [string] $Expected, [string] $Actual) {
    if (-not [string]::Equals($Expected, $Actual, 'Ordinal')) {
        if (Test-Path $log) { Get-Content $log -Tail 12 | Write-Host }
        throw "$Name`: expected $($Expected | ConvertTo-Json) but got $($Actual | ConvertTo-Json)"
    }
}

function New-Window([string] $Title, [Windows.Forms.Control[]] $Controls) {
    $window = [Windows.Forms.Form]::new()
    $window.Text = $Title
    $window.TopMost = $true
    $window.StartPosition = 'Manual'
    $window.SetBounds(50, 50, 600, 300)
    $window.Controls.AddRange($Controls)
    $window.Show()
    Wait 300
    return $window
}

# The user clicks into the box, so that it has the focus and Windows accepts this window as the active one
function Set-Focus([Windows.Forms.Control] $Box) {
    $middle = $Box.PointToScreen([Drawing.Point]::new($Box.Width / 2, $Box.Height / 2))
    Click $middle.X $middle.Y
    Wait 300
    if ($user32::GetForegroundWindow() -ne $Box.FindForm().Handle) { throw 'The target window is not active' }
}

$box = [Windows.Forms.TextBox]::new()
$box.Multiline = $true
$box.AcceptsTab = $true
$box.Dock = 'Fill'
$target = New-Window 'Target' $box

function Test-Typing(
    [string] $Name, [string] $Text, [hashtable] $Settings = @{}, [scriptblock] $Trigger = { Press-Hotkey }, [string] $Expected = $Text) {
    Start-ClipTyper $Settings
    $box.Clear()
    [Windows.Forms.Clipboard]::SetText($Text)
    Set-Focus $box
    & $Trigger
    Wait 20000 { $box.Text.Length -ge $Expected.Length }
    Wait 1000 # nothing may follow
    Compare-Text $Name $Expected $box.Text
    Write-Host "OK: $Name"
}

# ── Texts ───────────────────────────────────────────────────────────

$text = "Grüße, 5 € für user@example.com {x} [y] ~ \ | ^ 日本 😀`r`nsecond line`tafter a tab"
Test-Typing 'characters, with the hotkey' $text

$german = '00000407'
[void]$user32::LoadKeyboardLayoutW($german, 1) # this window now has a German keyboard, 1 = KLF_ACTIVATE
$keys = "Zürich, 5 € für user@example.com {x} [y] ~ \ | ^ ´ `` µ ² ß Ä Ö Ü `"§`" <> #+*'`r`nzweite Zeile"
Test-Typing 'key presses on a German keyboard' $keys @{ EnableVkCompatibilityMode = $true }

[void]$user32::LoadKeyboardLayoutW('00000409', 1)
$keys = 'Pa$$w0rd! zy ZY @#%^&*()_+-=[]{}\|;:''",.<>/?`~'
Test-Typing 'key presses on a US keyboard' $keys @{ EnableVkCompatibilityMode = $true; TargetKeyboardLayout = '00000409' }

# ── What gets in the way ────────────────────────────────────────────

$sentence = 'the quick brown fox jumps over the lazy dog'
Test-Typing 'Shift pressed while typing' $sentence @{ EnableVkCompatibilityMode = $true } {
    Press-Hotkey
    Wait 5000 { $box.Text.Length -ge 5 }
    KeyDown $SHIFT
    Wait 400
    KeyUp $SHIFT
}

Test-Typing 'clipboard in use for a moment' $sentence @{} {
    [void]$user32::OpenClipboard($target.Handle)
    Press-Hotkey
    Wait 1000
    [void]$user32::CloseClipboard()
}

Test-Typing 'clipboard in use for too long' $sentence @{} {
    [void]$user32::OpenClipboard($target.Handle)
    Press-Hotkey
    Wait 4000
    [void]$user32::CloseClipboard()
} -Expected ''
if (-not (Get-Content $log -Tail 1).EndsWith('the clipboard could not be read.')) { throw 'ClipTyper did not notice that the clipboard is in use' }

$screen = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
Test-Typing 'double-click on the overlay button' $sentence @{ OverlayEnabled = $true } {
    1..2 | ForEach-Object { Click ($screen.Right - 15) ($screen.Top + $screen.Height / 2); Wait 60 }
}

# ── Credentials ─────────────────────────────────────────────────────

$name = [Windows.Forms.TextBox]::new(); $name.SetBounds(20, 20, 300, 25)
$password = [Windows.Forms.TextBox]::new(); $password.SetBounds(20, 60, 300, 25)
$signIn = [Windows.Forms.Button]::new(); $signIn.SetBounds(20, 100, 100, 30)
$script:signIns = 0
$signIn.add_Click({ $script:signIns++ })
$target.Close()
$login = New-Window 'Login' $name, $password, $signIn
$login.AcceptButton = $signIn

Start-ClipTyper @{ EnableVkCompatibilityMode = $true; CredentialAutoTypeMode = 1; CredentialAutoClearClipboard = $true; CredentialAutoClearDelaySeconds = 1 }
[Windows.Forms.Clipboard]::SetText("Administrator`tS3cret!`r`n")
Set-Focus $name
Press-Hotkey
Wait 5000 { $password.Text.Length -ge 7 }
Wait 2500 # nothing may follow, and the clipboard is cleared
Compare-Text 'user name' 'Administrator' $name.Text
Compare-Text 'password' 'S3cret!' $password.Text
if ($script:signIns -ne 0) { throw 'The line break after the password was typed' }
if ([Windows.Forms.Clipboard]::ContainsText()) { throw 'The clipboard still contains the credentials' }
Write-Host 'OK: user name and password, clipboard cleared'

$login.Close()
Stop-ClipTyper
if (Get-Process ClipTyper -ErrorAction SilentlyContinue) { throw 'ClipTyper did not close' }
if (Select-String -Path $log -SimpleMatch '[ERROR]') { Get-Content $log; throw 'There are errors in the log' }
Write-Host 'OK: ClipTyper closed, no errors in its log'
