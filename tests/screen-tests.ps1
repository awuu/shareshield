# Runs every test that needs the real screen, one after another. Windows open and move by themselves.
# Leave the computer alone while it runs. Results and pictures go to TestResults\screen.
param([string]$Exe = "$PSScriptRoot\..\publish\app\ShareShield.exe", [int]$SoakMinutes = 120, [string[]]$Only = @())
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'TestResults\screen'
New-Item -ItemType Directory -Force $out | Out-Null
Set-Location $root
dotnet build "$PSScriptRoot\StageLab" -c Release -v q
if ($LASTEXITCODE -ne 0) { throw 'StageLab does not build.' }
$lab = (Get-ChildItem "$PSScriptRoot\StageLab\bin\Release" -Recurse -Filter StageLab.exe | Select-Object -First 1).FullName
$Exe = (Resolve-Path $Exe).Path

$tests = [ordered]@{
    'check-1'  = 'check', '--exe', $Exe, '--out', "$out\checks", '--limit', 240, '--only', '"curtain shortcut,interruptions,menus,window states,keyboard"'
    'check-2'  = 'check', '--exe', $Exe, '--out', "$out\checks", '--limit', 240, '--only', '"taken shortcuts,background work,single copy,quit,start time,crash,scaling,live language"'
    'tour'     = 'tour', '--exe', $Exe, '--out', "$out\tour", '--languages', 'en,pl,ru,zh-CN', '--themes', 'Light,Dark', '--limit', 600
    'gif'      = 'gif', '--exe', $Exe, '--out', "$out\demo.gif", '--limit', 90
    'measure'  = 'measure', '--limit', 90
    'browser'  = 'browser', '--limit', 90
    'sabotage' = 'leak', '--sabotage', 'true', '--limit', 90
    'leak-1'   = 'leak', '--seed', 101, '--limit', 2400
    'leak-2'   = 'leak', '--seed', 202, '--limit', 2400
    'leak-3'   = 'leak', '--seed', 303, '--limit', 2400
    'leak-exe' = 'leak', '--exe', $Exe, '--seed', 404, '--limit', 2400
    'soak'     = 'soak', '--exe', $Exe, '--minutes', $SoakMinutes, '--limit', ($SoakMinutes * 60 + 300)
}
$failed = 0
foreach ($name in $tests.Keys) {
    if ($Only.Count -gt 0 -and $name -notin $Only) { continue }
    if ($name -eq 'soak' -and $SoakMinutes -le 0) { continue }
    $p = Start-Process $lab $tests[$name] -NoNewWindow -Wait -PassThru -RedirectStandardOutput "$out\$name.txt" -RedirectStandardError "$out\$name.err.txt"
    if ($p.ExitCode -ne 0) { $failed++ }
    "{0:HH:mm}  {1,-9} {2}" -f (Get-Date), $name, $(if ($p.ExitCode -eq 0) { 'ok' } else { "FAILED ($($p.ExitCode))" }) | Tee-Object "$out\summary.txt" -Append
}
exit $failed
