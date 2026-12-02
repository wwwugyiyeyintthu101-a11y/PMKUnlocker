# Bench test for the userland (session) root helper. Nothing is flashed and nothing is
# installed: it pushes three files to /data/local/tmp, starts the daemon, runs probes and
# then removes everything again.
#
#   .\bench.ps1                      # uses PMKUnlocker\bundled-tools\adb.exe
#   .\bench.ps1 -Adb 'C:\adb\adb.exe' -Serial d3964a60
[CmdletBinding()]
param(
    [string]$Adb = '',
    [string]$Serial = '',
    [string]$NativeDir = ''
)

$ErrorActionPreference = 'Stop'
if (-not $NativeDir) { $NativeDir = Join-Path $PSScriptRoot 'out\arm64-v8a' }
if (-not $Adb) {
    $repoAdb = Join-Path $PSScriptRoot '..\..\bundled-tools\adb.exe'
    if (Test-Path $repoAdb) { $Adb = (Resolve-Path $repoAdb).Path }
}
if (-not $Adb -or -not (Test-Path $Adb)) { throw 'adb.exe not found; pass -Adb <path>' }

$dev = @('/data/local/tmp/pmkroot')
$dir = $dev[0]

function Invoke-Adb([string]$line, [int]$timeoutMs = 60000) {
    $args = @()
    if ($Serial) { $args += @('-s', $Serial) }
    $args += @('shell', $line)
    $out = & $Adb @args 2>&1 | Out-String
    return $out.Trim()
}

$ver = & $Adb version 2>&1 | Select-Object -First 1
$args0 = @()
if ($Serial) { $args0 += @('-s', $Serial) }
$args0 += 'devices'
$list = & $Adb @args0 2>&1 | Out-String
if ($list -notmatch "\tdevice") { throw "no device attached.`n$list" }

$results = New-Object System.Collections.Generic.List[object]
function Check-Bench([string]$name, [bool]$ok, [string]$detail) {
    $results.Add([pscustomobject]@{ Check = $name; Result = $(if ($ok) { 'PASS' } else { 'FAIL' }); Detail = $detail })
}

Write-Host "device : $($list.Trim())" -ForegroundColor Cyan
Write-Host "adb    : $ver" -ForegroundColor Cyan
$before = Invoke-Adb 'id; getenforce; getprop ro.debuggable'
Write-Host "before : $before"
Check-Bench 'device shell is not root before the session' ($before -notmatch 'uid=0\(root\)') $before

foreach ($f in 'libpmkroot.so', 'pmkrootd', 'pmksu') {
    $local = Join-Path $NativeDir $f
    if (-not (Test-Path $local)) { throw "missing $local (run build.ps1 first)" }
    $argsPush = @()
    if ($Serial) { $argsPush += @('-s', $Serial) }
    $argsPush += @('push', $local, "$dir/$f")
    & $Adb @argsPush | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "push $f failed" }
}
Invoke-Adb "chmod 755 $dir/pmkrootd $dir/pmksu" | Out-Null
Invoke-Adb "ls -l $dir" | Write-Host

Invoke-Adb "nohup $dir/pmkrootd >/dev/null 2>&1 &" | Out-Null
Start-Sleep -Seconds 2
$check = Invoke-Adb "$dir/pmksu --check"
Write-Host "check  : $check"
Check-Bench 'session reports uid 0 and permissive SELinux' (($check -match 'uid=0\(root\)') -and ($check -match 'Permissive')) ($check -replace "`r?`n", ' | ')

$probes = [ordered]@{
    'id'                    = 'uid=0(root)'
    'getenforce'            = 'Permissive'
    'getprop ro.debuggable' = '1'
    'getprop ro.secure'     = '0'
    'ls /data/local/tmp/pmkroot' = 'pmkrootd'
}
foreach ($k in $probes.Keys) {
    $out = Invoke-Adb "$dir/pmksu -c '$k'"
    Check-Bench "session: $k" ($out -match [regex]::Escape($probes[$k])) ($out -replace "`r?`n", ' | ')
}

$denied = Invoke-Adb "$dir/pmksu -c 'ls /data/data'"
Check-Bench 'session still cannot read /data/data (no kernel root claim)' ($denied -match 'Permission denied') ($denied -replace "`r?`n", ' | ')

$outside = Invoke-Adb 'id'
Check-Bench 'plain adb shell stays uid 2000 (no global effect)' ($outside -notmatch 'uid=0\(root\)') $outside

$exitProbe = Invoke-Adb ("$dir/pmksu -c 'exit 7'; echo code=" + '$?')
Check-Bench 'client returns the command exit status' ($exitProbe -match 'code=7') ($exitProbe -replace "`r?`n", ' | ')

$daemonPid = Invoke-Adb 'pidof pmkrootd'
Check-Bench 'daemon is running while the session is open' ($daemonPid -match '\d') $daemonPid
Invoke-Adb 'pkill -x pmkrootd' | Out-Null
Start-Sleep -Seconds 1
$afterStop = Invoke-Adb 'pidof pmkrootd'
Check-Bench 'daemon stops on request' ($afterStop -notmatch '\d') $afterStop
Invoke-Adb "rm -rf $dir" | Out-Null
$afterClean = Invoke-Adb "test -e $dir && echo present || echo gone"
Check-Bench 'payload is removed after teardown' ($afterClean -match 'gone') $afterClean

$failed = @($results | Where-Object { $_.Result -eq 'FAIL' }).Count
$results | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
if ($failed -gt 0) { Write-Host "$failed check(s) FAILED" -ForegroundColor Red; exit 1 }
Write-Host "$($results.Count) bench checks passed" -ForegroundColor Green