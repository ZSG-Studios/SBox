<#
.SYNOPSIS
    Client artifact check: builds the client the way the s&box publisher does and fails if the client assembly or
    the shipped code archive (.cll) carries server implementation. Local only: nothing is uploaded or published.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.DESCRIPTION
    Tools/Release/ClientArtifact compiles Code/ with the local master engine's own compiler (read-only use of bin/managed):
    no SERVER define, editor/unittest ignored, StripDisabledTextTrivia on (as Editor.ProjectPublisher sets it).
    It writes darkrp_next.client.dll and darkrp_next.client.cll to the output folder, then checks:
      - every *.Server.cs entry in the archive is an empty stub (the engine wraps it in #if SERVER and strips it);
      - no name declared only in server code (*.Server.cs, #if SERVER) appears in the assembly's type/member
        definitions or references, or as an identifier or in disabled #if text in the archive;
      - no drn.* key or data path string used only in server code is in the assembly or archive;
      - nothing names the private .drn-data folder.
    Markers come from the sources, so new server code is covered without editing this check.

    -Mutant also builds with disabled text KEPT (what an unstripped archive would ship) and requires FAILURE.
    -SelfTest scans a planted text file holding one server-only name and requires FAILURE (QA's hook:
    ClientArtifact --scan-assembly <dll> / --scan-text <file> scans any artifact without building).

    Exit code 0 when the check (and any requested self-checks) behave as expected, 1 otherwise.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-ClientArtifact.ps1 -Mutant -SelfTest
#>
param(
    [string]$OutputRoot,
    # Default: the local master build (ReleaseRules.ps1). A Steam engine is refused.
    [string]$SboxDir,
    [switch]$Mutant,
    [switch]$SelfTest,
    # Code folder to check (default the repo's Code). Pass a staged HEAD copy to keep other roles' unsaved edits out.
    [string]$Code
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseRules.ps1')
$SboxDir = Resolve-ReleaseEngine $SboxDir
. (Join-Path (Split-Path $PSScriptRoot) 'DataRoot.ps1')
if (!$OutputRoot) { $OutputRoot = Get-DrnData build 'platform\client-artifact' }
$root = Split-Path (Split-Path $PSScriptRoot)
$saved = @{}
$drnTemp = Use-DrnTemp platform
$failed = $false
Push-Location $root
try {
    foreach ($pair in @{ MSBUILDDISABLENODEREUSE = '1'; UseSharedCompilation = 'false'; DOTNET_CLI_USE_MSBUILD_SERVER = '0' }.GetEnumerator()) {
        $saved[$pair.Key] = [Environment]::GetEnvironmentVariable($pair.Key, 'Process')
        [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process')
    }
    $dotnet = Join-Path $env:USERPROFILE '.dotnet/dotnet.exe'
    if (Test-Path $dotnet) { $saved['DOTNET_ROOT'] = $env:DOTNET_ROOT; $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
    $null = New-Item -ItemType Directory -Force $OutputRoot
    $codeArgs = @()
    if ($Code) {
        if (!(Test-Path -LiteralPath $Code)) { throw "Code folder not found: $Code" }
        $codeArgs = @('--code', (Resolve-Path -LiteralPath $Code).Path)
    }

    # Start-Process keeps native stderr out of PowerShell's error stream (Windows PowerShell 5.1). Progress goes to
    # Write-Host so the function's only output is the exit code.
    function Invoke-Check([string]$Name, [string[]]$Arguments) {
        $out = Join-Path $OutputRoot $Name
        $log = "$out.log"
        $all = @('run', '--project', 'Tools/Release/ClientArtifact', '--artifacts-path', (Join-Path $OutputRoot 'build'),
            "-p:SboxGame=$SboxDir", '--', '--out', $out) + $codeArgs + $Arguments
        $quoted = foreach ($a in $all) { if ($a -match '[\s"&()]') { '"' + ($a -replace '"', '\"') + '"' } else { $a } }
        $p = Start-Process -FilePath $dotnet -ArgumentList ($quoted -join ' ') -NoNewWindow -PassThru `
            -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
        $null = $p.Handle
        $p.WaitForExit()
        $lines = @(Get-Content -Encoding UTF8 "$log.out", "$log.err" | Where-Object { $null -ne $_ })
        [IO.File]::WriteAllLines($log, [string[]]$lines, (New-Object Text.UTF8Encoding $false))
        Remove-Item "$log.out", "$log.err"
        $shown = @($lines | Where-Object { $_ -match '^\[client-artifact\]' })
        if (!$shown.Count) { $shown = @($lines | Select-Object -Last 20) }
        $shown | Select-Object -First 12 | ForEach-Object { Write-Host "  $_" }
        if ($shown.Count -gt 12) { Write-Host "  ... ($log)" }
        return $p.ExitCode
    }

    Write-Output '== Client artifact (publisher settings)'
    $code = Invoke-Check 'published' @()
    if ($code -ne 0) { $failed = $true; Write-Output "[client-artifact] check FAILED (exit $code)" }

    if ($Mutant) {
        Write-Output '== Mutant: disabled #if text kept in the archive (must FAIL)'
        $code = Invoke-Check 'mutant-keep-disabled' @('--keep-disabled-text')
        # Caught means caught by the leak scan: a build error would also exit 1 and prove nothing.
        $byScan = Select-String -Quiet -Encoding UTF8 -Path (Join-Path $OutputRoot 'mutant-keep-disabled.log') -Pattern 'server markers in the client artifact'
        if ($code -ne 1 -or !$byScan) { $failed = $true; Write-Output "[client-artifact] mutant was NOT caught by the leak scan (exit $code)" }
        else { Write-Output '[client-artifact] mutant caught' }
    }
    if ($SelfTest) {
        Write-Output '== Self-test: planted server-only name (must FAIL)'
        $markers = Join-Path $OutputRoot 'published/server-markers.txt'
        $name = Get-Content -Encoding UTF8 $markers | Where-Object { $_ -match '^name  [A-Z][A-Za-z0-9_]{7,}$' } | Select-Object -First 1
        if (!$name) { $failed = $true; Write-Output '[client-artifact] self-test: no marker to plant' }
        else {
            $planted = Join-Path $OutputRoot 'planted.cs'
            [IO.File]::WriteAllText($planted, "class Planted { void Leak() { $($name.Substring(6))(); } }`n")
            $code = Invoke-Check 'self-test' @('--scan-text', $planted)
            if ($code -ne 1) { $failed = $true; Write-Output "[client-artifact] planted marker was NOT caught (exit $code)" }
            else { Write-Output '[client-artifact] planted marker caught' }
        }
    }
}
finally {
    foreach ($pair in $saved.GetEnumerator()) { [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process') }
    Pop-Location
    Undo-DrnTemp $drnTemp
}
if ($failed) { Write-Output "CLIENT ARTIFACT CHECK FAILED (outputs: $OutputRoot)"; exit 1 }
Write-Output "CLIENT ARTIFACT CHECK PASSED (outputs: $OutputRoot)"
exit 0
