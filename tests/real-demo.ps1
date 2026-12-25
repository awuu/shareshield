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
# Some sites turn GitHub's computers away, so there is more than one page to try.
$pages = [ordered]@{
    'Lake District' = 'https://en.wikipedia.org/wiki/Lake_District'
    'Yosemite' = 'https://www.nps.gov/yose/index.htm'
    'OpenStreetMap' = 'https://www.openstreetmap.org/#map=11/54.4500/-3.0500'
}
$page = $null
foreach ($try in 0..5) {
    $title = @($pages.Keys)[$try % 3]
    Start-Process "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" "--user-data-dir=`"$work\edge$try`"", '--no-first-run', '--no-default-browser-check', '--lang=en-US',
        '--disable-features=Translate', '--force-device-scale-factor=0.75', $pages[$title]
    Start-Sleep 12
    $open = (Get-Process msedge | Where-Object MainWindowTitle).MainWindowTitle
    if ("$open" -like "*$title*") { $page = $title; break }
    "$title did not open: $open"
    Get-Process msedge | Stop-Process -Force
    Start-Sleep 3
}
if (-not $page) { throw 'No page opened.' }

Copy-Item "$PSScriptRoot\real-demo\Private notes.txt" $work
Start-Process notepad "`"$work\Private notes.txt`""

# A fresh Windows Server starts in the quiet mode that hides notifications.
$quiet = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.notifications.quiethourssettings\windows.data.notifications.quiethourssettings'
$name = 'Microsoft.QuietHoursProfile.Unrestricted'
[byte[]]$data = @(2, 0, 0, 0) + [BitConverter]::GetBytes([DateTime]::UtcNow.ToFileTimeUtc()) + @(0, 0, 0, 0, 0x43, 0x42, 1, 0, 0xC2, 0x0A, 1, 0xD2, 0x14, $name.Length) + [Text.Encoding]::Unicode.GetBytes($name) + @(0xCA, 0x28, 0xD0, 0x14, 2, 0, 0)
New-Item $quiet -Force | Out-Null
Set-ItemProperty $quiet Data $data -Type Binary

# The sender of the notification. Windows needs to know its name.
New-Item 'HKCU:\Software\Classes\AppUserModelId\ShareShield.Demo.Messages' -Force | Out-Null
Set-ItemProperty 'HKCU:\Software\Classes\AppUserModelId\ShareShield.Demo.Messages' DisplayName 'Messages'
Stop-Process -Name explorer -Force
Start-Sleep 6
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer; Start-Sleep 6 }

$p = Start-Process $lab 'real', '--exe', (Resolve-Path $Exe).Path, '--out', $out, '--page', "`"$page`"", '--limit', 300 -NoNewWindow -Wait -PassThru
exit $p.ExitCode
