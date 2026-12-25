# Records the README pictures with real programs. Only for GitHub's computer: it photographs the whole desktop.
param([string]$Exe = "$PSScriptRoot\..\publish\app\ShareShield.exe")
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'This recording only runs on GitHub''s computer.' }
$root = Split-Path $PSScriptRoot
Set-Location $root
$out = Join-Path $root 'TestResults\screen\real'
$work = Join-Path $env:RUNNER_TEMP 'demo'
New-Item -ItemType Directory -Force $out, $work, "$work\office\user" | Out-Null

dotnet build "$PSScriptRoot\StageLab" -c Release -v q
if ($LASTEXITCODE -ne 0) { throw 'StageLab does not build.' }
$lab = (Get-ChildItem "$PSScriptRoot\StageLab\bin\Release" -Recurse -Filter StageLab.exe | Select-Object -First 1).FullName

# The spreadsheet, without the tips and news that a first start shows.
$office = "$env:ProgramFiles\LibreOffice\program\soffice.exe"
$now = [DateTimeOffset]::Now.ToUnixTimeSeconds()
$version = ((Get-Item $office).VersionInfo.ProductVersion -split '\.')[0..1] -join '.'
@"
<?xml version="1.0" encoding="UTF-8"?>
<oor:items xmlns:oor="http://openoffice.org/2001/registry" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
<item oor:path="/org.openoffice.Office.Common/Misc"><prop oor:name="ShowTipOfTheDay" oor:op="fuse"><value>false</value></prop></item>
<item oor:path="/org.openoffice.Office.Common/Misc"><prop oor:name="FirstRun" oor:op="fuse"><value>false</value></prop></item>
<item oor:path="/org.openoffice.Office.Linguistic/SpellChecking"><prop oor:name="IsSpellAuto" oor:op="fuse"><value>false</value></prop></item>
<item oor:path="/org.openoffice.Setup/Product"><prop oor:name="WhatsNew" oor:op="fuse"><value>false</value></prop></item>
<item oor:path="/org.openoffice.Setup/Product"><prop oor:name="ooSetupLastVersion" oor:op="fuse"><value>$version</value></prop></item>
<item oor:path="/org.openoffice.Setup/Product"><prop oor:name="LastTimeGetInvolvedShown" oor:op="fuse"><value>$now</value></prop></item>
<item oor:path="/org.openoffice.Setup/Product"><prop oor:name="LastTimeDonateShown" oor:op="fuse"><value>$now</value></prop></item>
</oor:items>
"@ | Set-Content "$work\office\user\registrymodifications.xcu" -Encoding utf8
$profileArg = "-env:UserInstallation=file:///$($work -replace '\\','/')/office"
Start-Process $office $profileArg, '--headless', '--convert-to', 'xlsx', '--outdir', "`"$work`"", "`"$PSScriptRoot\real-demo\Quarterly plan.fods`"" -Wait
Start-Process $office $profileArg, '--norestore', '--nologo', "`"$work\Quarterly plan.xlsx`""

# The browser with an empty profile. Donation banners would cover the page.
Add-Content "$env:SystemRoot\System32\drivers\etc\hosts" "`r`n127.0.0.1 meta.wikimedia.org"
New-Item 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' -Force | Out-Null
Set-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' HideFirstRunExperience 1
Set-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' HubsSidebarEnabled 0
# Wikipedia sometimes turns GitHub's computers away for a moment.
foreach ($try in 1..6) {
    Start-Process "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" "--user-data-dir=`"$work\edge$try`"", '--no-first-run', '--no-default-browser-check', '--lang=en-US',
        '--disable-features=Translate', '--force-device-scale-factor=0.75', 'https://en.wikipedia.org/wiki/Lake_District'
    Start-Sleep 12
    if (Get-Process msedge | Where-Object MainWindowTitle -like 'Lake District*') { break }
    "Try ${try}: the page did not open."
    Get-Process msedge | Stop-Process -Force
    Start-Sleep 15
}

Copy-Item "$PSScriptRoot\real-demo\Private notes.txt" $work
Start-Process notepad "`"$work\Private notes.txt`""

# The sender of the notification. Windows needs to know its name.
New-Item 'HKCU:\Software\Classes\AppUserModelId\ShareShield.Demo.Messages' -Force | Out-Null
Set-ItemProperty 'HKCU:\Software\Classes\AppUserModelId\ShareShield.Demo.Messages' DisplayName 'Messages'
powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\notify.ps1"
Start-Sleep 8

$p = Start-Process $lab 'real', '--exe', (Resolve-Path $Exe).Path, '--out', $out, '--limit', 240 -NoNewWindow -Wait -PassThru
exit $p.ExitCode
