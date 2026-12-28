<#
.SYNOPSIS
  Applies a reviewed list of patches in order on a copy of the working tree, compiles once, runs the tests, and says
  per patch what failed. With -Apply it then writes the patches that passed into the working tree. It never commits.

.DESCRIPTION
  The list is a text file, one patch per line (relative to the repository root), applied top to bottom; # comments.
  Patches are -p1: git apply is tried first, then GNU patch. A patch already in the tree is skipped.
  Only on a failure are more runs made: each failure is checked on the tree without the patches (already failing),
  then traced to the patch that causes it, which is left out before checking the rest again.
  Exit 0 = every patch passed or was already there; 1 = some did not; 2 = nothing could be checked or written.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Integrate.ps1 -List .data_drn/tmp/main/reviewed.txt
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Build/Integrate.ps1 -List .data_drn/tmp/main/reviewed.txt -Apply
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory)][string]$List,
    [ValidatePattern('^[a-z]+$')][string]$Role = 'main',
    [switch]$Apply,
    [string]$Only,          # passed to Test-All: a regular expression on suite names
    [switch]$SkipCompile,
    [switch]$SkipTests,
    [string]$Root,          # the tree to integrate into; default is this repository
    [string]$SboxDir,       # default: FACEPUNCH_ENGINE unless it is Steam's, else the local master build
    [switch]$Keep           # keep the copy for a look
)
$ErrorActionPreference = 'Stop'
$repo = (Split-Path (Split-Path $PSScriptRoot))
. (Join-Path $PSScriptRoot 'BuildQueue.ps1')
if (!$SboxDir) {
    $master = Join-Path $env:USERPROFILE 'Documents\Codex\2026-12-21\gr\outputs\sbox\game'
    $SboxDir = if ($env:FACEPUNCH_ENGINE -and $env:FACEPUNCH_ENGINE -notmatch 'steamapps') { $env:FACEPUNCH_ENGINE } elseif (Test-Path $master) { $master } else { 'C:/Program Files (x86)/Steam/steamapps/common/sbox' }
}
$Root = if ($Root) { (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\') } else { $repo }
$base = Get-DrnData test "$Role\integrate"
$tree = Join-Path $base 'tree'
$originals = Join-Path $base 'originals'
$logs = Join-Path $base 'logs'
$gnuPatch = Join-Path $env:ProgramFiles 'Git\usr\bin\patch.exe'

$patches = @(foreach ($line in Get-Content -LiteralPath $List) {
    $name = ($line -replace '#.*$', '').Trim()
    if (!$name) { continue }
    $full = if ([IO.Path]::IsPathRooted($name)) { $name } else { Join-Path $repo $name }
    if (!(Test-Path -LiteralPath $full -PathType Leaf)) { Write-Output "INTEGRATE: no such patch: $name"; exit 2 }
    [pscustomobject]@{ Name = $name; Path = (Resolve-Path -LiteralPath $full).Path; Files = @(); Result = ''; Dropped = $false }
})
if (!$patches.Count) { Write-Output "INTEGRATE: $List names no patches"; exit 2 }

function Get-PatchFiles([string]$Path) {
    $lines = @(Get-Content -LiteralPath $Path -Encoding UTF8)
    $files = for ($i = 0; $i -lt $lines.Count - 1; $i++) {
        if ($lines[$i] -notmatch '^--- ' -or $lines[$i + 1] -notmatch '^\+\+\+ ') { continue }
        foreach ($head in $lines[$i], $lines[$i + 1]) {
            $f = ($head.Substring(4) -split "`t")[0].Trim()
            if ($f -ne '/dev/null') { $f -replace '^[^/]+/', '' }
        }
    }
    @($files | Sort-Object -Unique)
}

# Runs a program in the copy; returns its exit code and leaves everything it wrote in $Log.
function Invoke-InTree([string]$Exe, [string]$Arguments, [string]$Log) {
    $p = Start-Process -FilePath $Exe -ArgumentList $Arguments -WorkingDirectory $tree -NoNewWindow -PassThru `
        -RedirectStandardOutput $Log -RedirectStandardError "$Log.err"
    $null = $p.Handle; $p.WaitForExit()
    $p.ExitCode
}

# 'applied', 'present' or 'failed'.
function Add-Patch($Patch) {
    $log = Join-Path $logs "apply-$([IO.Path]::GetFileNameWithoutExtension($Patch.Path)).log"
    $file = "`"$($Patch.Path)`""
    if (!(Invoke-InTree 'git' "apply --check --reverse --ignore-space-change $file" $log)) { return 'present' }
    foreach ($how in 'apply', 'apply --ignore-space-change') {
        if (!(Invoke-InTree 'git' "$how $file" $log)) { return 'applied' }
    }
    if (Test-Path -LiteralPath $gnuPatch) {
        $options = "-p1 --binary -F1 --no-backup-if-mismatch -r - -i $file"
        if (!(Invoke-InTree $gnuPatch "--reverse --dry-run -f $options" $log)) { return 'present' }
        if (!(Invoke-InTree $gnuPatch "--forward --dry-run $options" $log)) {
            if (!(Invoke-InTree $gnuPatch "--forward $options" $log)) { return 'applied' }
        }
    }
    'failed'
}

# Puts the copy back to "originals plus the first $Count patches that are still in".
function Set-Patched([int]$Count) {
    foreach ($rel in $script:touched.Keys) {
        $to = Join-Path $tree $rel
        if ($script:touched[$rel]) {
            $null = New-Item -ItemType Directory -Force (Split-Path $to)
            Copy-Item -LiteralPath (Join-Path $originals $rel) -Destination $to -Force
        } elseif (Test-Path -LiteralPath $to) { Remove-Item -LiteralPath $to -Force }
    }
    foreach ($p in @($patches | Where-Object { !$_.Dropped } | Select-Object -First $Count)) {
        if ((Add-Patch $p) -eq 'failed') { $p.Dropped = $true; $p.Result = 'DOES NOT APPLY' }
    }
}

# The failures of one run, as keys that stay the same from run to run (no line numbers).
function Get-CompileFailures {
    if ($SkipCompile) { return }
    $script:run++
    $log = Join-Path $logs "compile-$($script:run).log"
    $out = Join-Path (Get-DrnData build $Role) 'integrate'
    $code = Invoke-InTree 'powershell.exe' "-NoProfile -ExecutionPolicy Bypass -File `"$tree\Tools\PreReport.ps1`" -Role $Role -OutputRoot `"$out`" -SboxDir `"$SboxDir`"" $log
    # No verdict line means the check itself broke: that must never count for or against a patch.
    if (!(Select-String -LiteralPath $log -Pattern '^PRE-REPORT (PASSED|FAILED)' -Quiet)) { throw "PreReport did not finish (exit $code, log: $log)" }
    if (!$code) { return }
    $errors = @(Get-Content -LiteralPath $log | Where-Object { $_ -match '^\[(client|server)\] .*\berror\b' -and $_ -notmatch 'build (FAILED|succeeded)' } |
        ForEach-Object { 'compile: ' + ($_ -replace '\(\d+(,\d+)?\)', '' -replace ':\d+(:\d+)?\b', '').Replace("$tree\", '') } | Sort-Object -Unique)
    if ($errors.Count) { return $errors }
    $summary = Get-Content -LiteralPath $log | Where-Object { $_ -match '^PRE-REPORT FAILED' } | Select-Object -Last 1
    "compile: $(if ($summary) { $summary } else { "PreReport exit $code" })"
}

function Get-TestFailures([string]$Filter) {
    if ($SkipTests) { return }
    $script:run++
    $log = Join-Path $logs "tests-$($script:run).log"
    $args = "-NoProfile -ExecutionPolicy Bypass -File `"$tree\Tools\Test-All.ps1`" -Role $Role-integrate"
    if ($Filter) { $args += " -Only `"$Filter`"" }
    $code = Invoke-InTree 'powershell.exe' $args $log
    # A new suite does not exist without the patches; "nothing matches" is not a failure of that tree.
    if ($Filter -and (Select-String -LiteralPath $log -Pattern '^Nothing matches' -Quiet)) { return }
    $failed = @(Get-Content -LiteralPath $log | ForEach-Object { if ($_ -match '^FAIL\s+(\S+)') { "test: $($Matches[1])" } })
    if (!(Select-String -LiteralPath $log -Pattern '^\d+ passed, \d+ failed' -Quiet) -or ($code -and !$failed.Count)) {
        throw "Test-All did not finish (exit $code, log: $log and $log.err)"
    }
    $failed
}

function Test-Failure([string]$Key) {
    if ($Key -like 'compile: *') { return @(Get-CompileFailures) -contains $Key }
    $name = $Key.Substring(6)
    @(Get-TestFailures "^$([regex]::Escape($name))`$") -contains $Key
}

$script:run = 0
$slot = $null
$exit = 2
$report = @()
try {
    $slot = Enter-DrnBuild -Role $Role -MemGB 6
    if (Test-Path -LiteralPath $base) { Remove-Item -LiteralPath $base -Recurse -Force }
    $null = New-Item -ItemType Directory -Force $tree, $originals, $logs
    Write-Output "== Copying $Root"
    & robocopy.exe $Root $tree /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP /XD (Join-Path $Root '.git') (Join-Path $Root '.data_drn') (Join-Path $Root '.drn-data') (Join-Path $Root 'Docs\Team\evidence') bin obj | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE)" }
    # Its own repository: git apply would silently skip files inside an ignored folder, and checks ask git about files.
    $ErrorActionPreference = 'Continue'
    & git -C $tree init -q 2>&1 | Out-Null
    & git -C $tree config core.autocrlf false 2>&1 | Out-Null
    $ErrorActionPreference = 'Stop'

    Write-Output "== Applying $($patches.Count) patch(es)"
    $script:touched = [ordered]@{}
    foreach ($p in $patches) {
        $p.Files = @(Get-PatchFiles $p.Path)
        $bad = @($p.Files | Where-Object { $_ -match '(^|/)(\.\.|\.git|\.data_drn|\.drn-data)(/|$)|^[A-Za-z]:|^/' })
        if (!$p.Files.Count -or $bad.Count) { $p.Dropped = $true; $p.Result = "DOES NOT APPLY: $(if ($bad.Count) { "path not allowed: $($bad -join ', ')" } else { 'no file headers' })"; continue }
        foreach ($rel in $p.Files) {
            if ($script:touched.Contains($rel)) { continue }
            $from = Join-Path $tree $rel
            $script:touched[$rel] = Test-Path -LiteralPath $from -PathType Leaf
            if ($script:touched[$rel]) {
                $to = Join-Path $originals $rel
                $null = New-Item -ItemType Directory -Force (Split-Path $to)
                Copy-Item -LiteralPath $from -Destination $to
            }
        }
        switch (Add-Patch $p) {
            'present' { $p.Dropped = $true; $p.Result = 'already in the tree' }
            'failed' { $p.Dropped = $true; $p.Result = "DOES NOT APPLY (log: $logs)" }
        }
        Write-Output "  $(if ($p.Result) { $p.Result } else { 'applied' }): $($p.Name)"
    }

    $preexisting = @()
    $unexplained = @()
    while (@($patches | Where-Object { !$_.Dropped }).Count) {
        Write-Output '== Compile'
        $failures = @(Get-CompileFailures)
        if (@($failures | Where-Object { $preexisting -notcontains $_ }).Count -eq 0) {
            Write-Output '== Tests'
            $failures = @($failures) + @(Get-TestFailures $Only)
        }
        $new = @($failures | Where-Object { $_ -and $preexisting -notcontains $_ })
        if (!$new.Count) { break }
        $key = $new[0]
        Write-Output "== Tracing: $key"
        $in = @($patches | Where-Object { !$_.Dropped })
        Set-Patched 0
        if (Test-Failure $key) {
            $preexisting += $key
            Set-Patched $in.Count
            continue
        }
        $low = 0; $high = $in.Count    # passes with $low patches, fails with $high
        Set-Patched $high
        if (!(Test-Failure $key)) { $unexplained += $key; $preexisting += $key; Write-Output '  did not fail again (unsteady)'; continue }
        while ($high - $low -gt 1) {
            $mid = [int][Math]::Floor(($low + $high) / 2)
            Set-Patched $mid
            if (Test-Failure $key) { $high = $mid } else { $low = $mid }
        }
        $culprit = $in[$high - 1]
        $culprit.Dropped = $true
        $culprit.Result = "FAILS: $key"
        Write-Output "  caused by $($culprit.Name)"
        Set-Patched $patches.Count
    }

    $good = @($patches | Where-Object { !$_.Dropped })
    foreach ($p in $good) { $p.Result = if ($SkipCompile -or $SkipTests -or $Only) { 'passed (partial check)' } else { 'passed' } }
    $report += "Patches from $List, against $Root"
    $report += $patches | ForEach-Object { "  $($_.Result): $($_.Name)" }
    $report += $preexisting | Where-Object { $unexplained -notcontains $_ } | ForEach-Object { "  already failing without the patches: $_" }
    $report += $unexplained | ForEach-Object { "  failed once, not again: $_" }
    if ($SkipCompile) { $report += '  compile skipped' }
    if ($SkipTests) { $report += '  tests skipped' } elseif ($Only) { $report += "  only suites matching $Only ran" }
    $exit = [int][bool]@($patches | Where-Object { $_.Result -match '^(FAILS|DOES NOT)' }).Count

    if ($unexplained.Count) {
        $exit = 1
        $report += 'Nothing written: a failure did not repeat, so no patch is cleared. Run again.'
    } elseif ($Apply -and $good.Count) {
        $files = @($good | ForEach-Object { $_.Files } | Sort-Object -Unique)
        # Another chat may have saved one of these since the copy was taken: then nothing is written.
        $changed = @($files | Where-Object {
            $now = Join-Path $Root $_
            if (!$script:touched[$_]) { Test-Path -LiteralPath $now }
            else { !(Test-Path -LiteralPath $now) -or (Get-FileHash -LiteralPath $now).Hash -ne (Get-FileHash -LiteralPath (Join-Path $originals $_)).Hash }
        })
        if ($changed.Count) {
            $report += "NOT WRITTEN: changed since the check started, run again: $($changed -join ', ')"
            $exit = 2
        } else {
            foreach ($rel in $files) {
                $from = Join-Path $tree $rel
                $to = Join-Path $Root $rel
                if (Test-Path -LiteralPath $from) {
                    $null = New-Item -ItemType Directory -Force (Split-Path $to)
                    Copy-Item -LiteralPath $from -Destination $to -Force
                } elseif (Test-Path -LiteralPath $to) { Remove-Item -LiteralPath $to -Force }
            }
            $report += "Written to $Root, not committed:"
            $report += $files | ForEach-Object { "  $_" }
        }
    } elseif ($good.Count) { $report += 'Nothing written. Add -Apply to write the passed patches.' }
} catch {
    $report += "INTEGRATE COULD NOT RUN: $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"
    $exit = 2
} finally {
    if (!$Keep -and (Test-Path -LiteralPath $tree)) { Remove-Item -LiteralPath $tree, $originals -Recurse -Force -ErrorAction SilentlyContinue }
    if ($slot) { Exit-DrnBuild $slot }
}
Write-Output ''
$report
if (Test-Path -LiteralPath $base) { [IO.File]::WriteAllLines((Join-Path $base 'report.txt'), [string[]]@($report)) }
exit $exit
