# Builds the portable program, the installer and their checksums into .\publish
param([string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'publish'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }

dotnet publish "$root\src\ShareShield.App" -c Release -r win-x64 -p:PublishSingleFile=true "-p:Version=$Version" -o "$out\app"
if ($LASTEXITCODE -ne 0) { throw 'Publishing failed.' }
Copy-Item "$out\app\ShareShield.exe" "$out\ShareShield-Portable-$Version.exe"

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is missing. Install it with: winget install JRSoftware.InnoSetup' }
& $iscc /Q "/DAppVersion=$Version" "$root\installer\ShareShield.iss"
if ($LASTEXITCODE -ne 0) { throw 'The installer failed.' }

Get-ChildItem $out -Filter '*.exe' | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)" } |
    Set-Content "$out\SHA256SUMS.txt" -Encoding ascii
Get-Content "$out\SHA256SUMS.txt"
