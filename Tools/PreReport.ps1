<#
.SYNOPSIS
    Required check before any role reports "0 errors". Works in Windows PowerShell 5.1 and PowerShell 7.

.DESCRIPTION
    1. Editor compile (Tools/EditorCompile): the Steam s&box engine's own compiler, so every .razor file goes
       through Sandbox.Razor and the output through Sandbox.Generator, whitelist and engine diagnostics,
       client and server. This is the check that matches the editor.
    2. Analyzer build: MSBuild with Microsoft's Razor SDK and Sandbox.Generator.dll as an analyzer, client
       and server variants (Tools/AnalyzerBuild template + Tools/Variants.targets). Catches C# the editor
       compile reports differently and keeps the IDE build honest.
    Optional -Tests runs every ServerTests suite afterwards, then CheckCivic, CheckCommerce and, when node is available, the
    Node contract suites. Tools/Test-All.ps1 also runs the other check scripts.
    -Paths <files> checks HEAD plus only your change: HEAD is exported to .data_drn\test\<role>\prereport-head\tree (deleted after the run), the listed working
    files (relative to the repository root, separated by commas; a deleted file is deleted from the copy) are copied over it, and the same
    checks run there, so other roles' unsaved or uncommitted files never turn your check red. Outputs go to
    .data_drn\build\<role>\prereport-head. Without -Paths the shared working tree is checked, as before.
    -Role (required, your role name in lower case) keeps roles apart: every output goes to
    .data_drn\build\<role>\prereport (or -OutputRoot); temporary files to .data_drn\tmp\<role>. The analyzer template is built
    in place with its sources linked from Code/, so nothing is written into Code/.
    -Queue waits for a build slot first (Tools/Build/README.md). Do not add it while you hold drn-build.lock yourself.
    Reads the engine from -SboxDir and never modifies it.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/PreReport.ps1 -Role qa -Tests
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/PreReport.ps1 -Role hud -Tests -Paths Code/Roleplay/Client/Interface/HUD/DrnPlayerHud.razor,Code/Roleplay/Client/Interface/HUD/DrnPlayerHud.razor.cs
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [string]$Role,
    [string]$OutputRoot,
    [string]$SboxDir = $(if ($env:FACEPUNCH_ENGINE) { "$env:FACEPUNCH_ENGINE" } else { 'C:/Program Files (x86)/Steam/steamapps/common/sbox' }),
    [switch]$Tests,
    [string[]]$Paths,
    [switch]$Queue
)
$ErrorActionPreference = 'Stop'
# Checked here rather than with [Parameter(Mandatory)], which would wait for keyboard input when it's missing.
if ($Role -cnotmatch '^[a-z]+$') {
    Write-Output 'PRE-REPORT FAILED: -Role <your role> is required, in lower case letters (for example -Role hud)'
    exit 1
}
$root = Split-Path $PSScriptRoot
. (Join-Path $PSScriptRoot 'DataRoot.ps1')
if ($Queue) {
    . (Join-Path $PSScriptRoot 'Build\BuildQueue.ps1')
    $slot = Enter-DrnBuild -Role $Role
    $again = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath, '-Role', $Role, '-SboxDir', $SboxDir)
    if ($OutputRoot) { $again += '-OutputRoot', $OutputRoot }
    if ($Tests) { $again += '-Tests' }
    if ($Paths) { $again += '-Paths', ($Paths -join ',') }
    try { & powershell.exe @again; $code = $LASTEXITCODE } finally { if ($slot) { Exit-DrnBuild $slot } }
    exit $code
}
# Sandbox and Buildkit's addons at the locked commits: fetched when absent or outdated, or the build stops here.
if ($env:DRN_MODULE_READY -ne '1') {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Sandbox/Ensure.ps1') | ForEach-Object { Write-Output $_ }
    if ($LASTEXITCODE) { Write-Output 'PRE-REPORT FAILED: Sandbox or Buildkit files (see the [ensure] lines)'; exit 1 }
    # For what this run starts: the EditorCompile project, and the copy -Paths makes.
    $env:DRN_MODULE_READY = '1'
}
if ($PSBoundParameters.ContainsKey('Paths')) {
    # HEAD plus my change: export HEAD's tracked files, overlay only the listed working files (a listed path that
    # no longer exists is deleted from the copy), then run this same script inside that copy. Other roles' unsaved
    # or uncommitted files never reach the check. Screenshot evidence (Docs/Team/evidence) and asset binaries are
    # left out; scenes and prefabs, which the suites read, are kept.
    $base = Get-DrnData test $Role
    $head = Join-Path $base 'prereport-head\tree'
    if (!$OutputRoot) { $OutputRoot = Join-Path (Get-DrnData build $Role) 'prereport-head' }
    $null = New-Item -ItemType Directory -Force $base
    $listed = @()
    # powershell -File passes "-Paths a,b,c" as one string: split on commas and semicolons.
    foreach ($p in @($Paths | ForEach-Object { $_ -split '[,;]' })) {
        $rel = ($p -replace '\\', '/').Trim()
        if (!$rel) { continue }
        # The full path decides: ".", "Code/.." or a trailing dot cannot name the whole repository or slip past the list.
        $full = [IO.Path]::GetFullPath([IO.Path]::Combine($root, $rel)).TrimEnd('\')
        if (!$full.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) { Write-Output "PRE-REPORT FAILED: -Paths entry must be a file or folder inside the repository: $p"; exit 1 }
        $rel = $full.Substring($root.Length + 1) -replace '\\', '/'
        if ($rel -match '^(\.git|\.data_drn|\.drn-data)(/|$)') { Write-Output "PRE-REPORT FAILED: -Paths entry not allowed: $p"; exit 1 }
        $listed += $rel
    }
    if (!$listed.Count) { Write-Output 'PRE-REPORT FAILED: -Paths lists no files (give the files you changed, relative to the repository root)'; exit 1 }
    if (Test-Path $head) { Remove-Item -Recurse -Force $head }
    $null = New-Item -ItemType Directory -Force $head
    $tar = Join-Path $base 'head.tar'
    Push-Location $root
    try {
        $commit = (git rev-parse --short HEAD).Trim()
        git archive --format=tar -o $tar HEAD -- Code Tools ServerTests Localization Examples ProjectSettings @(git ls-tree --name-only HEAD -- Editor) Docs ':(exclude)Docs/Team/evidence' ':(glob)Assets/**/*.scene' ':(glob)Assets/**/*.prefab' ':(glob)Assets/**/*.drnprop' .gitignore .editorconfig darkrp_next.sbproj
        if ($LASTEXITCODE) { Write-Output 'PRE-REPORT FAILED: git archive HEAD failed'; exit 1 }
        & "$env:SystemRoot\System32\tar.exe" -xf $tar -C $head
        if ($LASTEXITCODE) { Write-Output 'PRE-REPORT FAILED: could not unpack the HEAD export'; exit 1 }
        # The Sandbox check hashes the fetched assets too: add the lock's Assets files that HEAD tracks
        # (about 40 MB), in chunks that keep each git command line short.
        $tracked = @{}
        git -c core.quotePath=false ls-tree -r --name-only HEAD -- Assets | ForEach-Object { $tracked[$_] = $true }
        $sandboxAssets = @(Get-Content (Join-Path $root 'Tools/Sandbox/sandbox.lock') |
            Where-Object { $_ -match '^[0-9a-f]{64}\s+(Assets/.+)$' -and $tracked[$Matches[1]] } | ForEach-Object { ($_ -split '\s+', 2)[1] })
        for ($i = 0; $i -lt $sandboxAssets.Count; $i += 200) {
            $chunk = $sandboxAssets[$i..([Math]::Min($i + 199, $sandboxAssets.Count - 1))]
            git archive --format=tar -o $tar HEAD -- @chunk
            if ($LASTEXITCODE) { Write-Output 'PRE-REPORT FAILED: git archive of the Sandbox assets failed'; exit 1 }
            & "$env:SystemRoot\System32\tar.exe" -xf $tar -C $head
            if ($LASTEXITCODE) { Write-Output 'PRE-REPORT FAILED: could not unpack the Sandbox assets'; exit 1 }
        }
        # Sandbox is never committed: this working tree's copy, checked against HEAD's lock.
        & "$PSScriptRoot/Sandbox/Copy-Module.ps1" -Target $head -Commit HEAD
    } finally { Pop-Location }
    Remove-Item $tar
    foreach ($rel in $listed) {
        $from = Join-Path $root $rel
        $to = Join-Path $head $rel
        if (Test-Path -LiteralPath $from) {
            $null = New-Item -ItemType Directory -Force (Split-Path $to)
            if (Test-Path -LiteralPath $to) { Remove-Item -LiteralPath $to -Recurse -Force }
            Copy-Item -LiteralPath $from -Destination $to -Recurse -Force
            Write-Output "[paths] overlay $rel"
        } elseif (Test-Path -LiteralPath $to) {
            Remove-Item -LiteralPath $to -Recurse -Force
            Write-Output "[paths] deleted $rel"
        } else { Write-Output "[paths] $rel is in neither HEAD nor the working tree; ignored" }
    }
    # Some suites ask git about ignored and untracked files; a fresh repository there answers for the copy.
    $null = git -C $head init -q
    Write-Output "== HEAD $commit plus $($listed.Count) listed path(s), in $head"
    $inner = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $head 'Tools\PreReport.ps1'), '-Role', $Role, '-OutputRoot', $OutputRoot, '-SboxDir', $SboxDir)
    if ($Tests) { $inner += '-Tests' }
    & powershell.exe @inner
    $code = $LASTEXITCODE
    Remove-Item -LiteralPath $head -Recurse -Force
    exit $code
}
if (!$OutputRoot) { $OutputRoot = Join-Path (Get-DrnData build $Role) 'prereport' }
Push-Location $root
$saved = @{}
$drnTemp = @{}
$failures = @()
try {
    foreach ($pair in @{ MSBUILDDISABLENODEREUSE = '1'; UseSharedCompilation = 'false'; DOTNET_CLI_USE_MSBUILD_SERVER = '0' }.GetEnumerator()) {
        $saved[$pair.Key] = [Environment]::GetEnvironmentVariable($pair.Key, 'Process')
        [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process')
    }
    $drnTemp = Use-DrnTemp $Role
    # The .NET SDK may live only in the user profile.
    $dotnet = Join-Path $env:USERPROFILE '.dotnet/dotnet.exe'
    if (Test-Path $dotnet) { $saved['DOTNET_ROOT'] = $env:DOTNET_ROOT; $env:DOTNET_ROOT = Split-Path $dotnet }
    else { $dotnet = 'dotnet' }
    if (!(Test-Path (Join-Path $SboxDir 'bin/managed/Sandbox.Compiling.dll'))) { throw "s&box engine not found at $SboxDir" }
    $null = New-Item -ItemType Directory -Force $OutputRoot
    # Native output never goes through PowerShell's redirection: Windows PowerShell 5.1 writes '*>' files as
    # UTF-16 and turns stderr into error records (which stop the script under 'Stop'). Start-Process writes the
    # tools' own UTF-8 bytes to files; this joins them into one UTF-8 log and returns the exit code.
    function Invoke-Logged([string]$Exe, [string[]]$Arguments, [string]$Log) {
        $quoted = foreach ($a in $Arguments) { if ($a -match '[\s"&()]') { '"' + ($a -replace '"', '\"') + '"' } else { $a } }
        $p = Start-Process -FilePath $Exe -ArgumentList ($quoted -join ' ') -NoNewWindow -PassThru `
            -RedirectStandardOutput "$Log.out" -RedirectStandardError "$Log.err"
        $null = $p.Handle   # keeps ExitCode readable in Windows PowerShell 5.1
        $p.WaitForExit()
        $lines = @(Get-Content -Encoding UTF8 "$Log.out", "$Log.err" | Where-Object { $null -ne $_ })
        [IO.File]::WriteAllLines($Log, [string[]]$lines, (New-Object Text.UTF8Encoding $false))
        Remove-Item "$Log.out", "$Log.err"
        return $p.ExitCode
    }
    function Get-LogLines([string]$Log, [string]$Pattern) { @(Get-Content -Encoding UTF8 $Log | Where-Object { $_ -match $Pattern }) }

    Write-Output '== Editor compile (Sandbox.Compiling, Sandbox.Razor, Sandbox.Generator)'
    $log = Join-Path $OutputRoot 'editor-compile.log'
    $code = Invoke-Logged $dotnet @('run', '--project', 'Tools/EditorCompile', '--artifacts-path', "$OutputRoot/editor-compile",
        "-p:SboxGame=$SboxDir", '--', '--side', 'both', '--warnings') $log
    $shown = Get-LogLines $log '^\[(client|server)\] '
    $shown | ForEach-Object { Write-Output $_ }
    if ($code) {
        $failures += 'editor compile'
        if (!$shown.Count) { Get-Content -Encoding UTF8 $log | Select-Object -Last 20 | ForEach-Object { Write-Output "[editor compile] $_" } }
        Write-Output "[editor compile] FAILED (exit $code, log: $log)"
    }

    Write-Output '== Analyzer build (MSBuild, Razor SDK, Sandbox.Generator analyzer)'
    $template = (Resolve-Path Tools/AnalyzerBuild/darkrp_next.analyzer.csproj).Path
    # Microsoft's Razor SDK rejects a few mixed component attributes in the inherited Sandbox razor that the editor's
    # Sandbox.Razor accepts. Build from a shadow copy of Code/ where only those inherited attributes are rewritten.
    $shadow = Join-Path $OutputRoot 'analyzer-code'
    & "$PSScriptRoot/AnalyzerBuild/ShadowRazor.ps1" -Code Code -Out $shadow | Where-Object { $_ -notmatch ' inherited \.razor files checked, 0 attribute' } | ForEach-Object { Write-Output $_ }
    $codeRoot = (Resolve-Path $shadow).Path + '\'
    foreach ($side in 'client', 'server') {
        $dir = (New-Item -ItemType Directory -Force (Join-Path $OutputRoot "analyzer-$side")).FullName
        $log = Join-Path $dir 'build.log'
        $code = Invoke-Logged $dotnet @('build', $template, "-p:DrnCode=$($codeRoot.TrimEnd('\'))", "-p:SboxDir=$SboxDir", "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/Variants.targets",
            "-p:DrnSide=$side", "-p:BaseIntermediateOutputPath=$dir/obj/", "-p:OutputPath=$dir/bin/", "-p:DocumentationFile=$dir/bin/game.xml",
            '--nologo', '-v:q') $log
        # MSBuild repeats each diagnostic in its summary and appends the project path; show each once, relative to Code/.
        $tidy = { process { ($_.Trim() -replace ' \[[^\]]*\.csproj\]$', '').Replace($codeRoot, '') } }
        $errors = @(Get-LogLines $log ': error ' | & $tidy | Sort-Object -Unique)
        $warnings = @(Get-LogLines $log ': warning ' | & $tidy | Sort-Object -Unique)
        # Microsoft's Razor SDK doesn't see @ref assignments, so it reports CS0649 for fields the editor's
        # Sandbox.Razor does assign. Expected only when the same .razor file binds that field with @ref.
        $expected = @($warnings | Where-Object {
            # The field may be declared in a code-behind (X.razor.cs or any partial X.*.cs) and bound in X.razor.
            if ($_ -notmatch '^(?<d>(.*[\\/])?)[^\\/(]+\.(razor|cs)\(\d+,\d+\): warning CS0649: Field ''(?<c>\w+)\.(?<n>\w+)''') { return $false }
            $d = $Matches.d; $c = $Matches.c; $n = [regex]::Escape($Matches.n); $path = Join-Path 'Code' ($d + $c + '.razor')
            (Test-Path -LiteralPath $path) -and (Select-String -LiteralPath $path -Pattern "@ref\s*=\s*`"?@?$n`"?(\s|/|>|$)" -Quiet) })
        $warnings = @($warnings | Where-Object { $expected -notcontains $_ })
        # Inherited Sandbox code (Code/ outside Code/Roleplay) stays unedited: list its warnings apart, don't count them.
        $inherited = @($warnings | Where-Object { $_ -match '^[^(:]+\.(cs|razor)\(' -and $_ -notmatch '^Roleplay[\\/]' })
        $warnings = @($warnings | Where-Object { $inherited -notcontains $_ })
        $inherited | ForEach-Object { Write-Output "[$side] inherited (Sandbox, not counted): $_" }
        # A file another role moved or deleted while MSBuild ran (CS2001) crashes Microsoft's Razor generator, which
        # then reports hundreds of follow-on errors (GetRenderTreeChecksum, missing nested types). Say so instead.
        $vanished = @($errors | Where-Object { $_ -match 'error CS2001: Source file ' })
        if ($vanished.Count) {
            Write-Output "[$side] the working tree changed during the build (a file above vanished); the other $($errors.Count - $vanished.Count) errors follow from it. Run PreReport again."
            $errors = $vanished
        }
        $errors | Select-Object -First 20 | ForEach-Object { Write-Output "[$side] $_" }
        $warnings | ForEach-Object { Write-Output "[$side] $_" }
        $expected | ForEach-Object { Write-Output "[$side] expected (Razor SDK @ref): $_" }
        $bad = $code -or $errors.Count
        # A build that compiled no sources also reports 0 errors and 0 warnings; the game assembly is several MB.
        $dll = Join-Path $dir 'bin/darkrp_next.dll'
        if (!$bad -and (!(Test-Path $dll) -or (Get-Item $dll).Length -lt 1MB)) {
            $bad = $true
            Write-Output "[$side] analyzer build produced no real assembly ($dll missing or under 1 MB): no sources compiled"
        }
        if ($bad) { $failures += "analyzer build $side" }
        Write-Output "[$side] analyzer build $(if ($bad) { 'FAILED' } else { 'succeeded' }): $($errors.Count) errors, $($warnings.Count) warnings, $($expected.Count) expected (Razor SDK @ref), $($inherited.Count) inherited (log: $log)"
    }

    # Sandbox is fetched at a locked commit (Docs/Team/Sandbox-Move.md): a hand edit to a fetched file beyond our hooks,
    # or a leftover Extender file, fails PreReport.
    Write-Output '== Sandbox unedited (Tools/Sandbox/Check.ps1)'
    $log = Join-Path $OutputRoot 'sandbox-check.log'
    $code = Invoke-Logged 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'Sandbox/Check.ps1')) $log
    Get-LogLines $log '^\[sandbox\] ' | Select-Object -Last 20 | ForEach-Object { Write-Output $_ }
    if ($code) { $failures += 'sandbox unedited' }

    # s&box drops SCSS arithmetic outside calc() without a word (Scoreboard, Theme 98b7423): fail on it instead.
    Write-Output '== SCSS arithmetic outside calc() (Tools/ScssArithmeticLint.ps1)'
    $log = Join-Path $OutputRoot 'scss-lint.log'
    $code = Invoke-Logged 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'ScssArithmeticLint.ps1')) $log
    Get-LogLines $log '^\[scss\] ' | Select-Object -First 40 | ForEach-Object { Write-Output $_ }
    if ($code) { $failures += 'scss arithmetic' }

    # Hosting contract (Plan.md boundaries, ruling 81c65c9; owner Platform & Release): one guarded startup lobby,
    # no player hosting, no migration.
    Write-Output '== Hosting contract (Tools/Release/Test-HostingContract.ps1)'
    $log = Join-Path $OutputRoot 'hosting-contract.log'
    $code = Invoke-Logged 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'Release/Test-HostingContract.ps1'), '-SelfTest') $log
    Get-LogLines $log '^\[hosting\] ' | ForEach-Object { Write-Output $_ }
    if ($code) { $failures += 'hosting contract' }

    Write-Output '== Addon packaging (Tools/Release/Test-AddonPackaging.ps1)'
    $log = Join-Path $OutputRoot 'addon-packaging.log'
    $code = Invoke-Logged 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'Release/Test-AddonPackaging.ps1')) $log
    Get-LogLines $log '^(\[|    )' | ForEach-Object { Write-Output $_ }
    if ($code) { $failures += 'addon packaging' }

    if ($Tests) {
        Write-Output '== ServerTests suites'
        foreach ($suite in Get-ChildItem ServerTests/*/*.csproj) {
            $log = Join-Path $OutputRoot "test-$($suite.BaseName).log"
            $code = Invoke-Logged $dotnet @('run', '--project', $suite.FullName, '--artifacts-path', "$OutputRoot/tests/$($suite.BaseName)") $log
            $last = Get-Content -Encoding UTF8 $log | Where-Object { $_ -notmatch '^\s+at |warning' } | Select-Object -Last 1
            if ($code) {
                $failures += $suite.BaseName
                $thrown = Get-LogLines $log 'Exception: ' | Select-Object -First 1
                if ($thrown) { $last = $thrown -replace '^.*?Exception: ', '' }
                $last = "$last (log: $log)"
            }
            Write-Output "[$($suite.BaseName)] $(if ($code) { 'FAILED' } else { 'passed' }): $last"
        }

        # Contract scripts that no csproj suite covers. Invoke-Contract.ps1 builds under the temp folder, so each run gets
        # its own: two roles checking at once never share a build.
        Write-Output '== Contract scripts (ServerTests/Contracts/CheckCivic, CheckCommerce)'
        $contractTemp = (New-Item -ItemType Directory -Force (Join-Path $OutputRoot 'contracts-temp')).FullName
        $oldTemp = $env:TEMP, $env:TMP
        $env:TEMP = $env:TMP = $contractTemp
        try {
            foreach ($name in 'CheckCivic', 'CheckCommerce') {
                $log = Join-Path $OutputRoot "test-$name.log"
                $code = Invoke-Logged 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $root "ServerTests/Contracts/$name.ps1")) $log
                $last = "$((Get-LogLines $log '^PASS ').Count) checks"
                if ($code) {
                    $failures += $name
                    $thrown = Get-LogLines $log 'Exception: | error ' | Select-Object -First 1
                    $last = "$thrown (log: $log)"
                }
                Write-Output "[$name] $(if ($code) { 'FAILED' } else { 'passed' }): $last"
            }
        } finally { $env:TEMP, $env:TMP = $oldTemp }

        # The Node contract suites (H1-20). Node is not part of the .NET SDK: DRN_NODE names a node.exe, else the one on
        # PATH. Without either they are reported as skipped, never as passed.
        Write-Output '== Node contract suites (ServerTests/Contracts, Tools/Dispatch.test.mjs)'
        $node = if ($env:DRN_NODE) { $env:DRN_NODE } else { (Get-Command node -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source }
        if (!$node) {
            Write-Output '[contracts] SKIPPED: node is not on PATH; set DRN_NODE to a node.exe to run them'
        } elseif (!(Test-Path -LiteralPath $node -PathType Leaf)) {
            $failures += 'contracts'
            Write-Output "[contracts] FAILED: DRN_NODE is not a file: $node"
        } else {
            foreach ($run in @(@{ Name = 'contracts'; Args = @('ServerTests/Contracts/run.mjs') }, @{ Name = 'dispatch'; Args = @('--test', 'Tools/Dispatch.test.mjs') })) {
                $log = Join-Path $OutputRoot "test-$($run.Name).log"
                $code = Invoke-Logged $node $run.Args $log
                $counts = @(Get-LogLines $log ' (tests|pass|fail|skipped) \d+$' | ForEach-Object { $_ -replace '^[^a-z]+', '' }) -join ', '
                if ($code) { $failures += $run.Name; $counts = "$counts (log: $log)" }
                Write-Output "[$($run.Name)] $(if ($code) { 'FAILED' } else { 'passed' }): $counts"
            }
        }
    }
} finally {
    foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key], 'Process') }
    Undo-DrnTemp $drnTemp
    Pop-Location
}
if ($failures.Count) { Write-Output "PRE-REPORT FAILED: $($failures -join ', ')"; exit 1 }
Write-Output 'PRE-REPORT PASSED: 0 errors in the editor compile and the analyzer build'
exit 0
