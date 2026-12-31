$ErrorActionPreference = 'Stop'

$packageArgs = @{
  packageName    = $env:ChocolateyPackageName
  fileType       = 'exe'
  url64bit       = 'https://github.com/unpaved028/ClipTyper/releases/download/v1.8.2/ClipTyper-Setup.exe'
  checksum64     = 'eabca4ebd174caefcf075ae914eb93d759e13d5ed4243dedd92162c490844a1c'
  checksumType64 = 'sha256'
  # Inno Setup, per-user. /NOLAUNCH: do not start ClipTyper after the unattended install.
  silentArgs     = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /NOLAUNCH'
  validExitCodes = @(0)
}

Install-ChocolateyPackage @packageArgs
