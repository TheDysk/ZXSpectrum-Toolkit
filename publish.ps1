<#
.SYNOPSIS
  Builds, tests and publishes the five programs to .\release, then proves that no Spectrum ROM is in there.
.PARAMETER SkipTests
  Skips the test run.
.PARAMETER VerifyOnly
  Only runs the ROM check on an existing output folder.
.PARAMETER Output
  Output folder. Default: release, next to this script.
#>
param([switch]$SkipTests, [switch]$VerifyOnly, [string]$Output = '')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $Output) { $Output = Join-Path $root 'release' }
$apps = 'ZXSpec-C', 'ZXSpec-C-win', 'ZXSpec-DC', 'ZXSpec-DC-win', 'ZXSpecToolkit-win'

function Invoke-Dotnet { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed (exit code $LASTEXITCODE)." } }

# Fails if the folder holds a ROM: by extension, by hash of the whole file or a 16 KB page, or embedded inside another file.
function Test-NoRoms([string]$Folder) {
    $bad = New-Object System.Collections.Generic.List[string]
    $sha = [Security.Cryptography.SHA256]::Create()
    $latin = [Text.Encoding]::GetEncoding(28591)
    function Hash([byte[]]$b, [int]$o, [int]$n) { ([BitConverter]::ToString($sha.ComputeHash($b, $o, $n)) -replace '-', '').ToLowerInvariant() }

    # Published hashes from the source code. These work on a PC that has no ROM files.
    $known = @{}
    $catalog = [IO.File]::ReadAllText((Join-Path $root 'src/ZXSpec-Core/Roms/RomCatalog.cs'))
    foreach ($m in [regex]::Matches($catalog, '"([0-9a-f]{64})"')) { $known[$m.Groups[1].Value] = 'a known Spectrum ROM' }
    if ($known.Count -lt 7) { throw 'The ROM hash table could not be read, so the check cannot be trusted.' }

    # The developer's own ROM files, when present: whole-file hashes, page hashes and content samples.
    $samples = @{}
    $dev = Join-Path $root '_dev_roms'
    if (Test-Path $dev) {
        foreach ($f in Get-ChildItem $dev -File -Recurse) {
            $b = [IO.File]::ReadAllBytes($f.FullName)
            $known[(Hash $b 0 $b.Length)] = $f.Name
            for ($p = 0; $p + 16384 -le $b.Length; $p += 16384) {
                if (@($b[$p..($p + 255)] | Select-Object -Unique).Count -gt 16) { $known[(Hash $b $p 16384)] = "a page of $($f.Name)" }
                for ($i = $p + 512; $i -lt $p + 16384; $i += 2048) {
                    $part = $b[$i..($i + 63)]
                    if (@($part | Select-Object -Unique).Count -gt 24) { $samples[$latin.GetString([byte[]]$part)] = $f.Name }
                }
            }
        }
    }

    $allowed = '.exe', '.dll', '.config', '.md', '.txt', '.bas'
    $files = @(Get-ChildItem $Folder -File -Recurse -Force)
    foreach ($f in $files) {
        $b = [IO.File]::ReadAllBytes($f.FullName)
        if ($allowed -notcontains $f.Extension.ToLowerInvariant()) { $bad.Add("$($f.Name): unexpected file type") }
        $h = Hash $b 0 $b.Length
        if ($known.ContainsKey($h)) { $bad.Add("$($f.Name): contents match $($known[$h])") }
        if ($b.Length -ge 16384 -and $b.Length % 16384 -eq 0 -and $b.Length -le 131072) {
            for ($p = 0; $p -lt $b.Length; $p += 16384) { $h = Hash $b $p 16384; if ($known.ContainsKey($h)) { $bad.Add("$($f.Name): contains $($known[$h])") } }
        }
        $text = $latin.GetString($b)
        foreach ($s in $samples.Keys) { if ($text.IndexOf($s, [StringComparison]::Ordinal) -ge 0) { $bad.Add("$($f.Name): has part of $($samples[$s]) inside it"); break } }
    }
    if ($bad.Count -gt 0) {
        $bad | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        throw "ROM check FAILED: $($bad.Count) problem(s) in $Folder. Do not distribute this folder."
    }
    Write-Host "ROM check passed: $($files.Count) files, $($known.Count) ROM hashes, $($samples.Count) content samples." -ForegroundColor Green
}

try {
    if (-not $VerifyOnly) {
        if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
        New-Item $Output -ItemType Directory | Out-Null
        if (-not $SkipTests) { Invoke-Dotnet test (Join-Path $root 'tests/ZXSpec-Core.Tests/ZXSpec-Core.Tests.csproj') -c Release --nologo }
        foreach ($a in $apps) {
            Write-Host "Publishing $a"
            Invoke-Dotnet publish (Join-Path $root "src/$a/$a.csproj") -c Release -o $Output --nologo -v quiet '-p:DebugType=none' '-p:DebugSymbols=false'
        }
        foreach ($d in 'README.md', 'LICENSE.txt', 'VERSION_HISTORY.md', 'KNOWN_ISSUES.md', 'COMMAND_COVERAGE.md', 'FEATURE_LIST.md', 'ROADMAP.md', 'TEST_PLAN.md') { Copy-Item (Join-Path $root $d) $Output }
        New-Item (Join-Path $Output 'samples') -ItemType Directory | Out-Null
        Copy-Item (Join-Path $root 'samples/*.bas') (Join-Path $Output 'samples')
        New-Item (Join-Path $Output 'samples/machine-code'), (Join-Path $Output 'docs') -ItemType Directory | Out-Null
        Copy-Item (Join-Path $root 'samples/machine-code/*.bas') (Join-Path $Output 'samples/machine-code')
        Copy-Item (Join-Path $root 'docs/MACHINE-CODE.md') (Join-Path $Output 'docs')
        foreach ($a in $apps) { if (-not (Test-Path (Join-Path $Output "$a.exe"))) { throw "$a.exe was not produced." } }
    }
    Test-NoRoms $Output
    Write-Host "Ready: $Output"
}
catch { Write-Host $_.Exception.Message -ForegroundColor Red; exit 1 }
