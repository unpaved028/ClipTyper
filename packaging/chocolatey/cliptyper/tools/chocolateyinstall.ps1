$ErrorActionPreference = 'Stop'

$packageArgs = @{
  packageName    = $env:ChocolateyPackageName
  fileType       = 'exe'
  url64bit       = 'https://github.com/unpaved028/ClipTyper/releases/download/v1.8.1/ClipTyper-Setup.exe'
  checksum64     = '61c0ed3398f49c985f6c0c6ec68720fbc02691f0075e90b6b9c4cec925a17dea'
  checksumType64 = 'sha256'
  # Inno Setup, per-user. /NOLAUNCH: do not start ClipTyper after the unattended install.
  silentArgs     = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /NOLAUNCH'
  validExitCodes = @(0)
}

Install-ChocolateyPackage @packageArgs
