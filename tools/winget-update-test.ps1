<#
Updates ClipTyper with WinGet itself, as users do: an older version from the public source, then the
new Setup from a local manifest. Needs an administrator (local manifests) and an empty PC (CI).
Stops after a time limit and then shows what Setup is waiting for.
#>
param(
    [Parameter(Mandatory)][string]$From,
    [Parameter(Mandatory)][string]$To,        # a released version, or the version of -Setup
    [string]$Setup,                           # ClipTyper-Setup.exe to test; empty: -To from the public source
    [switch]$Silent,                          # winget upgrade --silent
    [switch]$NotRunning,                      # close ClipTyper before the update
    [int]$TimeoutSeconds = 60,
    [string]$Results = 'winget-results'
)

$ErrorActionPreference = 'Stop'
$id = 'unpaved028.ClipTyper'
$app = Join-Path $env:LOCALAPPDATA 'Programs\ClipTyper\ClipTyper.exe'
$settings = Join-Path $env:APPDATA 'ClipTyper\settings.json'
New-Item $Results -ItemType Directory -Force | Out-Null
$Results = (Resolve-Path $Results).Path

function Save-Screenshot([string]$path) {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $area = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $image = [System.Drawing.Bitmap]::new($area.Width, $area.Height)
    $graphics = [System.Drawing.Graphics]::FromImage($image)
    $graphics.CopyFromScreen($area.Location, [System.Drawing.Point]::Empty, $area.Size)
    $image.Save($path)
}

Write-Host "WinGet $(winget --version)"
winget install --id $id --exact --version $From --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity | Out-Null
if ($LASTEXITCODE -ne 0) { throw "winget install of v$From failed: $LASTEXITCODE" }
Start-Sleep -Seconds 8
$old = Get-Process ClipTyper -ErrorAction SilentlyContinue
if (-not $old) { throw "v$From is not running after its installation" }
$values = Get-Content $settings -Raw | ConvertFrom-Json
$delay = $values.KeystrokeDelayMs
Write-Host "v$From is installed and running, process $($old.Id)"
if ($NotRunning) { $old | Stop-Process -Force; Start-Sleep -Seconds 1 }

$setupLog = Join-Path $Results 'setup.log' # a local manifest does not allow --log, so it names the file itself
$options = @('upgrade')
$server = $null
if ($Setup) {
    $folder = Join-Path $Results 'manifest'
    $files = Join-Path $Results 'files'
    New-Item $folder, $files -ItemType Directory -Force | Out-Null
    Copy-Item $Setup (Join-Path $files 'ClipTyper-Setup.exe')
    $hash = (Get-FileHash $Setup).Hash
    $common = "PackageIdentifier: $id`nPackageVersion: $To`nManifestVersion: 1.6.0`n"
    Set-Content "$folder/$id.yaml" ($common + "DefaultLocale: en-US`nManifestType: version")
    Set-Content "$folder/$id.locale.en-US.yaml" ($common + "PackageLocale: en-US`nPublisher: unpaved028`nPackageName: ClipTyper`nLicense: MIT`nShortDescription: Test`nManifestType: defaultLocale")
    Set-Content "$folder/$id.installer.yaml" ($common + "InstallerType: inno`nScope: user`nUpgradeBehavior: install`nInstallers:`n- Architecture: x64`n  InstallerUrl: http://127.0.0.1:8123/ClipTyper-Setup.exe`n  InstallerSha256: $hash`n  InstallerSwitches:`n    Custom: /LOG=$setupLog`nManifestType: installer")
    winget settings --enable LocalManifestFiles | Out-Null
    # WinGet marks a checked file from its public source as "trusted zone", but one from a local manifest as
    # "internet", and Windows would ask before it starts the new Setup. So this PC trusts the test address.
    if (-not $env:CI) { throw "Only for CI: this test changes the security zones of Windows" }
    $zones = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings\ZoneMap'
    foreach ($key in "$zones\Ranges\ClipTyperTest", "$zones\EscRanges\ClipTyperTest") {
        New-Item $key -Force | Out-Null
        Set-ItemProperty $key -Name ':Range' -Value '127.0.0.1'
        Set-ItemProperty $key -Name 'http' -Value 2 -Type DWord
    }
    $env:SEE_MASK_NOZONECHECKS = '1'
    $server = Start-Process python -ArgumentList '-m', 'http.server', '8123', '--bind', '127.0.0.1', '--directory', "`"$files`"" -PassThru -WindowStyle Hidden
    Start-Sleep -Seconds 3
    $options += '--manifest', "`"$folder`""
} else {
    $options += '--id', $id, '--exact', '--version', $To, '--source', 'winget', '--log', "`"$setupLog`""
}
$options += '--accept-package-agreements', '--accept-source-agreements', '--disable-interactivity'
if ($Silent) { $options += '--silent' }

try {
    $winget = Start-Process winget -ArgumentList $options -PassThru -RedirectStandardOutput (Join-Path $Results 'winget.txt')
    $null = $winget.Handle # keeps the exit code
    $finished = $winget.WaitForExit($TimeoutSeconds * 1000)
    if (-not $finished) {
        Write-Host "winget upgrade did not finish within $TimeoutSeconds seconds. Processes:"
        Get-CimInstance Win32_Process | Where-Object Name -match 'ClipTyper|winget|taskkill|unins|WindowsPackageManager' |
            ForEach-Object { "$($_.ProcessId) <- $($_.ParentProcessId) $($_.CreationDate.ToString('HH:mm:ss')) $($_.CommandLine)" } | Write-Host
        Write-Host "Windows:"
        Get-Process | Where-Object MainWindowTitle | ForEach-Object { "$($_.Id) $($_.ProcessName): $($_.MainWindowTitle)" } | Write-Host
        Save-Screenshot (Join-Path $Results 'screen.png')
        Get-Process 'ClipTyper-Setup*' -ErrorAction SilentlyContinue | Stop-Process -Force
        $winget | Stop-Process -Force -ErrorAction SilentlyContinue
    }
} finally {
    if ($server) { Stop-Process -Id $server.Id -Force }
    if (Test-Path $setupLog) { Write-Host "Log of Setup:"; Get-Content $setupLog | Write-Host }
}
if (-not $finished) { throw "winget upgrade from v$From to v$To did not finish" }
if ($winget.ExitCode -ne 0) { Get-Content (Join-Path $Results 'winget.txt') -TotalCount 12 | Write-Host; throw "winget upgrade failed: $($winget.ExitCode)" }

Start-Sleep -Seconds 8
$new = @(Get-Process ClipTyper -ErrorAction SilentlyContinue)
if ($new.Count -ne 1 -or $new[0].Id -eq $old.Id) { throw "ClipTyper was not closed and started again" }
$version = (Get-Item $app).VersionInfo.ProductVersion
if ($version -notlike "$To*") { throw "ClipTyper.exe is version $version instead of $To" }
if ((Get-Content $settings -Raw | ConvertFrom-Json).KeystrokeDelayMs -ne $delay) { throw "The update did not keep the settings" }
$list = winget list --id $id --exact --accept-source-agreements --disable-interactivity | Out-String
if ($list -notmatch [regex]::Escape($To)) { throw "WinGet does not list version ${To}: $list" }
Write-Host "OK: WinGet updated v$From to v$To and ClipTyper runs again"
