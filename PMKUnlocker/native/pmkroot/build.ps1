# Builds the PMK userland root helper (arm64-v8a) with the Android NDK.
#
#   .\build.ps1 -Ndk 'C:\Android\ndk\27.2.12479018'
#
# The NDK is only needed at build time; the device needs nothing but the
# three output files under out\arm64-v8a.
[CmdletBinding()]
param(
    [string]$Ndk = $env:ANDROID_NDK_HOME,
    [string]$Api = '26',
    [string]$OutDir = ''
)

if (-not $OutDir) { $OutDir = Join-Path $PSScriptRoot 'out\arm64-v8a' }

$ErrorActionPreference = 'Stop'

if (-not $Ndk) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Android\Sdk\ndk'),
        'C:\Android\ndk',
        'C:\Users\Public\ndk'
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) {
            $latest = Get-ChildItem $c -Directory | Sort-Object Name -Descending | Select-Object -First 1
            if ($latest) { $Ndk = $latest.FullName; break }
        }
    }
}
if (-not $Ndk -or -not (Test-Path $Ndk)) {
    throw 'Android NDK not found. Pass -Ndk <path> or set ANDROID_NDK_HOME.'
}

$bin = Join-Path $Ndk 'toolchains\llvm\prebuilt\windows-x86_64\bin'
$clang = Join-Path $bin 'clang.exe'
$strip = Join-Path $bin 'llvm-strip.exe'
$readelf = Join-Path $bin 'llvm-readelf.exe'
if (-not (Test-Path $clang)) { throw "clang not found under $bin" }

$target = "--target=aarch64-linux-android$Api"
$common = @($target, '-O2', '-fPIC', '-fstack-protector-strong', '-fvisibility=hidden',
            '-Wall', '-Wextra', '-Werror', '-Wno-unused-parameter',
            '-ffunction-sections', '-fdata-sections')
$link = @('-Wl,--gc-sections', '-Wl,-z,relro', '-Wl,-z,now', '-Wl,-z,noexecstack')

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function Invoke-Clang([string[]]$args2, [string]$what) {
    & $clang @args2
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit $LASTEXITCODE)" }
}

$src = $PSScriptRoot
Invoke-Clang (@($common + $link + @('-shared', '-o', (Join-Path $OutDir 'libpmkroot.so'),
    (Join-Path $src 'pmkroot.c')))) 'libpmkroot.so'

Invoke-Clang (@($common + $link + @('-fPIE', '-pie', '-o', (Join-Path $OutDir 'pmkrootd'),
    (Join-Path $src 'pmkrootd.c')))) 'pmkrootd'

Invoke-Clang (@($common + $link + @('-fPIE', '-pie', '-o', (Join-Path $OutDir 'pmksu'),
    (Join-Path $src 'pmksu.c')))) 'pmksu'

foreach ($f in 'libpmkroot.so', 'pmkrootd', 'pmksu') {
    & $strip --strip-unneeded (Join-Path $OutDir $f)
    if ($LASTEXITCODE -ne 0) { throw "strip $f failed" }
}

foreach ($f in 'libpmkroot.so', 'pmkrootd', 'pmksu') {
    $p = Join-Path $OutDir $f
    '{0,-16} {1,10:N0} B' -f $f, (Get-Item $p).Length
}

$hdr = (& $readelf -h (Join-Path $OutDir 'libpmkroot.so')) -join "`n"
if ($hdr -notmatch 'AArch64') { throw 'libpmkroot.so is not AArch64' }
$dyn = & $readelf -d (Join-Path $OutDir 'libpmkroot.so')
$needed = ($dyn | Select-String 'NEEDED').Count
"libpmkroot.so: AArch64, $needed shared dependency(ies)"

Write-Host "Built into $OutDir"