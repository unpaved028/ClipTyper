<#
Types for real: starts ClipTyper, presses its hotkey or clicks its overlay button, and compares what
arrives in the window of another program, which is this script. CI runs it after the unit tests.

It takes over keyboard, mouse and clipboard, so do not run it on a PC that somebody is working on.
#>
param(
    [Parameter(Mandatory)] [string] $Exe,

    # An account without administrator rights. With it, an administrator also checks what ClipTyper does
    # in front of an administrator window.
    [pscredential] $NormalUser
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -Namespace Smoke -Name User32 -MemberDefinition @'
[DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, uint data, IntPtr extra);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string className, string title);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string title);
[DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr window);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, [Out] int[] rectangle);
[DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
[DllImport("user32.dll")] public static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr LoadKeyboardLayoutW(string id, uint flags);
[DllImport("user32.dll")] public static extern bool OpenClipboard(IntPtr window);
[DllImport("user32.dll")] public static extern bool CloseClipboard();
'@
$user32 = [Smoke.User32]
$CTRL = 0x11; $ALT = 0x12; $SHIFT = 0x10; $V = 0x56

# A portable copy keeps its settings and its log in its own folder, which every user of this PC can open
$folder = Join-Path $env:PUBLIC 'ClipTyper typing test'
New-Item $folder -ItemType Directory -Force | Out-Null
icacls $folder /grant '*S-1-5-32-545:(OI)(CI)M' | Out-Null
$app = Join-Path $folder 'ClipTyper.exe'
$log = Join-Path $folder 'clip-typer.log'
Copy-Item $Exe $app -Force
New-Item (Join-Path $folder 'portable.marker') -ItemType File -Force | Out-Null
trap { if (Test-Path $log) { Get-Content $log -Tail 20 | Write-Host }; break }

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

function Wait-UntilReady {
    Wait 20000 { (Get-MessageWindow) -ne 0 }
    if ((Get-MessageWindow) -eq 0) { throw 'ClipTyper did not start' }
    Wait 1500 # it registers the hotkey and shows the overlay button
}

function Stop-ClipTyper {
    [void]$user32::PostMessageW((Get-MessageWindow), 0x10, 0, 0) # WM_CLOSE
    Wait 5000 { -not (Get-Process ClipTyper -ErrorAction SilentlyContinue) }
}

function Start-ClipTyper([hashtable] $Settings, [pscredential] $User) {
    if (Get-Process ClipTyper -ErrorAction SilentlyContinue) { Stop-ClipTyper }
    @{ AutoUpdateCheckEnabled = $false; KeystrokeDelayMs = 10 } + $Settings | ConvertTo-Json |
        Set-Content (Join-Path $folder 'settings.json')
    if ($User) {
        # ClipTyper.exe unpacks its libraries into TEMP, and ours is closed to other users
        $env:TEMP = $env:TMP = $folder
        Start-Process $app -Credential $User -LoadUserProfile -WorkingDirectory $folder
    }
    else {
        Start-Process $app
    }
    Wait-UntilReady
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

function Compare-Text([string] $Name, [string] $Expected, [string] $Actual) {
    if (-not [string]::Equals($Expected, $Actual, 'Ordinal')) {
        throw "$Name`: expected $($Expected | ConvertTo-Json) but got $($Actual | ConvertTo-Json)"
    }
}

function Compare-Log([string] $ExpectedEnd) {
    $last = Get-Content $log -Tail 1
    if (-not $last.EndsWith($ExpectedEnd)) { throw "The log does not end with '$ExpectedEnd'" }
}

$box = [Windows.Forms.TextBox]::new()
$box.Multiline = $true
$box.AcceptsTab = $true
$box.Dock = 'Fill'
$target = New-Window 'Target' $box

function Test-Typing([string] $Name, [string] $Text, [scriptblock] $Trigger = { Press-Hotkey }, [string] $Expected = $Text) {
    $box.Clear()
    [Windows.Forms.Clipboard]::SetText($Text)
    Set-Focus $box
    & $Trigger
    Wait 20000 { $box.Text.Length -ge $Expected.Length }
    Wait 1000 # nothing may follow
    Compare-Text $Name $Expected $box.Text
    Write-Host "OK: $Name"
}

# ── Characters, and a clipboard that another program is using ───────

$sentence = 'the quick brown fox jumps over the lazy dog'
Start-ClipTyper @{}
Test-Typing 'characters' "Grüße, 5 € für user@example.com {x} [y] ~ \ | ^ 日本 😀`r`nsecond line`tafter a tab"

Test-Typing 'clipboard in use for a moment' $sentence {
    [void]$user32::OpenClipboard($target.Handle)
    Press-Hotkey
    Wait 1000
    [void]$user32::CloseClipboard()
}

Test-Typing 'clipboard in use for too long' $sentence {
    [void]$user32::OpenClipboard($target.Handle)
    Press-Hotkey
    Wait 4000
    [void]$user32::CloseClipboard()
} -Expected ''
Compare-Log 'the clipboard could not be read.'

# ── Key presses (VK mode) ───────────────────────────────────────────

[void]$user32::LoadKeyboardLayoutW('00000407', 1) # gives this window a German keyboard, 1 = KLF_ACTIVATE
Start-ClipTyper @{ EnableVkCompatibilityMode = $true }
Test-Typing 'German keyboard' "Zürich, 5 € für user@example.com {x} [y] ~ \ | ^ ´ `` µ ² ß Ä Ö Ü `"§`" <> #+*'`r`nzweite Zeile"

Test-Typing 'Shift pressed while typing' $sentence {
    Press-Hotkey
    Wait 5000 { $box.Text.Length -ge 5 }
    KeyDown $SHIFT
    Wait 400
    KeyUp $SHIFT
}

[void]$user32::LoadKeyboardLayoutW('00000409', 1)
Start-ClipTyper @{ EnableVkCompatibilityMode = $true; TargetKeyboardLayout = '00000409' }
Test-Typing 'US keyboard' 'Pa$$w0rd! zy ZY @#%^&*()_+-=[]{}\|;:''",.<>/?`~'

# ── Overlay ─────────────────────────────────────────────────────────

$screen = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
Start-ClipTyper @{ OverlayEnabled = $true }
Test-Typing 'double-click on the overlay button' $sentence {
    1..2 | ForEach-Object { Click ($screen.Right - 15) ($screen.Top + $screen.Height / 2); Wait 60 }
}

# ── Text through a pipe (--type) ────────────────────────────────────

# Runs a command that ends in "ClipTyper.exe --type" while another window is in front, then clicks into
# the target and on "Type", as a user does. The clipboard has to stay as it is.
function Test-TypeCommand([string] $Name, [string] $Program, [string] $Arguments, [string] $Expected) {
    $box.Clear()
    [Windows.Forms.Clipboard]::SetText('clipboard before')
    Set-Focus $startBox
    $start = [Diagnostics.ProcessStartInfo]::new($Program, $Arguments)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WorkingDirectory = $folder
    $command = [Diagnostics.Process]::Start($start)

    $script:typeButton = [IntPtr]::Zero
    Wait 20000 {
        $window = $user32::FindWindowW([NullString]::Value, 'ClipTyper')
        if ($window -ne 0) { $script:typeButton = $user32::FindWindowExW($window, 0, [NullString]::Value, 'Type') }
        $script:typeButton -ne 0
    }
    if ($script:typeButton -eq 0) { throw "$Name`: the window of --type did not open" }
    Wait 1000
    if ($user32::IsWindowEnabled($script:typeButton)) { throw "$Name`: it offers to type before a target was chosen" }

    Set-Focus $box
    Wait 10000 { $user32::IsWindowEnabled($script:typeButton) }
    if (-not $user32::IsWindowEnabled($script:typeButton)) { throw "$Name`: the button stays disabled" }
    $edges = [int[]]::new(4)
    [void]$user32::GetWindowRect($script:typeButton, $edges)
    Click (($edges[0] + $edges[2]) / 2) (($edges[1] + $edges[3]) / 2)

    Wait 20000 { $command.HasExited -and $box.Text.Length -ge $Expected.Length }
    if (-not $command.HasExited) { throw "$Name`: the command did not end" }
    Wait 500
    Compare-Text $Name $Expected $box.Text
    Compare-Text "$Name, exit code" '0' "$($command.ExitCode)"
    Compare-Text "$Name, clipboard" 'clipboard before' ([Windows.Forms.Clipboard]::GetText())
    Write-Host "OK: $Name"
}

$startBox = [Windows.Forms.TextBox]::new()
$startBox.Dock = 'Fill'
$startWindow = New-Window 'Start' $startBox
$startWindow.SetBounds(50, 370, 400, 120)
$secret = 'Grüße-5€-Pa$$w0rd!'
# With the line break that command line tools add; it must not press Enter
[IO.File]::WriteAllText((Join-Path $folder 'secret.txt'), "$secret`r`n", [Text.UTF8Encoding]::new($false))
$utf8 = '$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)'
$pipe = '(Get-Content secret.txt -Encoding UTF8) | .\ClipTyper.exe --type; exit $LASTEXITCODE'

Start-ClipTyper @{ AllowTypeCommand = $true } # the command works beside the ClipTyper in the tray
Test-TypeCommand 'pipe: Command Prompt' 'cmd.exe' '/c type secret.txt | ClipTyper.exe --type' $secret
Test-TypeCommand 'pipe: Windows PowerShell' 'powershell.exe' "-NoProfile -Command `"$utf8; $pipe`"" $secret
Test-TypeCommand 'pipe: PowerShell 7' 'pwsh.exe' "-NoProfile -Command `"$pipe`"" $secret
if (Select-String -Path $log -SimpleMatch 'w0rd') { throw 'The text from the pipe is in the log' }
$startWindow.Close()

# ── Administrator windows ───────────────────────────────────────────

if ($NormalUser) {
    # Our window belongs to an administrator, so Windows does not let the ClipTyper of this user type into it
    Start-ClipTyper @{} $NormalUser
    Test-Typing 'administrator window: nothing typed' $sentence -Expected ''
    Compare-Log 'Input blocked by UIPI.'

    # The user does what ClipTyper has just suggested and starts it as administrator
    $first = (Get-Process ClipTyper).Id
    Start-Process $app
    Wait 10000 { $user32::FindWindowW('#32770', 'ClipTyper') -ne 0 }
    $question = $user32::FindWindowW('#32770', 'ClipTyper')
    if ($question -eq 0) { throw 'ClipTyper did not ask whether to restart as administrator' }
    [void]$user32::SendMessageW($question, 0x466, 100, 0) # TDM_CLICK_BUTTON, the first button: Restart
    Wait 15000 { -not (Get-Process -Id $first -ErrorAction SilentlyContinue) }
    if (Get-Process -Id $first -ErrorAction SilentlyContinue) { throw 'The running ClipTyper did not make room' }
    Wait-UntilReady
    Test-Typing 'administrator window: typed after the restart as administrator' $sentence
}

# ── User name and password ──────────────────────────────────────────

$target.Close()
$name = [Windows.Forms.TextBox]::new(); $name.SetBounds(20, 20, 300, 25)
$password = [Windows.Forms.TextBox]::new(); $password.SetBounds(20, 60, 300, 25)
$signIn = [Windows.Forms.Button]::new(); $signIn.SetBounds(20, 100, 100, 30)
$script:signIns = 0
$signIn.add_Click({ $script:signIns++ })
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
if ([Windows.Forms.Clipboard]::ContainsText()) { throw 'The clipboard still contains the password' }
Write-Host 'OK: user name and password, clipboard cleared'

$login.Close()
Stop-ClipTyper
if (Get-Process ClipTyper -ErrorAction SilentlyContinue) { throw 'ClipTyper did not close' }
if (Select-String -Path $log -SimpleMatch '[ERROR]') { throw 'There are errors in the log' }
Write-Host 'OK: ClipTyper closed, no errors in its log'
