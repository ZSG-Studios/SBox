<#
.SYNOPSIS
    Dedicated bundle check: stages what an operator hosts from the committed HEAD, builds it, and verifies it holds
    everything an operator needs, with release IDs aligned. Local only: nothing is uploaded, published or started.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.DESCRIPTION
    Stage (git archive of HEAD, so other roles' uncommitted edits never enter it) into
    %TEMP%\drn-platform\bundle\<commit>\ with the repository's own layout:
      game:      darkrp_next.sbproj, Code, Assets, Localization, ProjectSettings (operators can read what they host)
      operator:  Docs/Release (hosting guide), Docs/Configuration (schemas, examples, presets, docs),
                 Docs/Operations, Tools/Ops (install check, backup, restore, rollback; not its tests)
    Then checks, each reported as PASS or FAIL:
      1. contents: required game files, scenes named in the .sbproj, a compiled *_c matching HEAD for every committed
         resource (from -CompiledAssets, default the editor snapshot, because sbox-server does not compile resources;
         Tools/Release/CompiledResources.ps1), operator docs, schemas with examples,
         the Ops install check; nothing private (.drn-data, .git, obj/bin, *.user, keys, .env)
      2. release IDs: the game is Type game, LaunchMode DedicatedServerOnly, IncludeSourceFiles false; every addon
         manifest (Examples/Addons, Docs/Addons) is Type addon, IncludeSourceFiles false and has
         ParentPackage = the game's Org.Ident. With -ReleaseId org.ident: the game must be that non-local ID too.
      3. build: the staged Code compiles client and server with the Steam engine's compiler (Tools/EditorCompile)
      4. client artifact: the staged Code's client build carries no server implementation (Tools/Release/ClientArtifact)
      5. install check: Tools/Ops/Test-DrnInstall.ps1 from the bundle on the bundle, with every shipped
         <name>.example.json seeded as darkrp/<name>.json in a scratch data folder and checked against its schema
    Writes MANIFEST.sha256 and BUNDLE.txt (commit, date, contents) in the stage. Exit code 0 when all pass.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-DedicatedBundle.ps1
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-DedicatedBundle.ps1 -ReleaseId myorg.darkrp_next
#>
param(
    [string]$OutputRoot,
    [string]$SboxDir = 'C:/Program Files (x86)/Steam/steamapps/common/sbox',
    [string]$ReleaseId,
    [switch]$SkipBuild,
    # Compiled resources (*_c) to add: gitignored, and sbox-server does not compile them. Default: the editor snapshot.
    [string]$CompiledAssets = (Join-Path ([IO.Path]::GetTempPath()) 'drn-editor-snapshot/shared/Assets'),
    # Pass even when committed resources lack a matching compiled copy (diagnostics only).
    [switch]$AllowUncompiled
)
$ErrorActionPreference = 'Stop'
if (!$OutputRoot) { $OutputRoot = Join-Path ([IO.Path]::GetTempPath()) 'drn-platform\bundle' }
$root = Split-Path (Split-Path $PSScriptRoot)
$game = @('darkrp_next.sbproj', 'Code', 'Assets', 'Localization', 'ProjectSettings')
$operator = @('Docs/Release', 'Docs/Configuration', 'Docs/Operations', 'Tools/Ops')
$results = New-Object System.Collections.Generic.List[object]
function Add-Result([string]$Check, [bool]$Ok, [string]$Detail) {
    $results.Add([pscustomobject]@{ Check = $Check; Ok = $Ok; Detail = $Detail })
    Write-Output ("[{0}] {1}: {2}" -f $(if ($Ok) { 'PASS' } else { 'FAIL' }), $Check, $Detail)
}
function Read-Json([string]$Path) { [IO.File]::ReadAllText($Path) | ConvertFrom-Json }
function Get-Prop($Object, [string]$Name) { if ($null -ne $Object -and $Object.PSObject.Properties[$Name]) { $Object.PSObject.Properties[$Name].Value } }

# Start-Process keeps native stderr out of PowerShell's error stream (Windows PowerShell 5.1).
function Invoke-Logged([string]$Exe, [string[]]$Arguments, [string]$Log) {
    $quoted = foreach ($a in $Arguments) { if ($a -match '[\s"&()]') { '"' + ($a -replace '"', '\"') + '"' } else { $a } }
    $p = Start-Process -FilePath $Exe -ArgumentList ($quoted -join ' ') -NoNewWindow -PassThru `
        -RedirectStandardOutput "$Log.out" -RedirectStandardError "$Log.err"
    $null = $p.Handle
    $p.WaitForExit()
    $lines = @(Get-Content -Encoding UTF8 "$Log.out", "$Log.err" | Where-Object { $null -ne $_ })
    [IO.File]::WriteAllLines($Log, [string[]]$lines, (New-Object Text.UTF8Encoding $false))
    Remove-Item "$Log.out", "$Log.err"
    return $p.ExitCode
}

$saved = @{}
Push-Location $root
try {
    foreach ($pair in @{ MSBUILDDISABLENODEREUSE = '1'; UseSharedCompilation = 'false'; DOTNET_CLI_USE_MSBUILD_SERVER = '0' }.GetEnumerator()) {
        $saved[$pair.Key] = [Environment]::GetEnvironmentVariable($pair.Key, 'Process')
        [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process')
    }
    $dotnet = Join-Path $env:USERPROFILE '.dotnet/dotnet.exe'
    if (Test-Path $dotnet) { $saved['DOTNET_ROOT'] = $env:DOTNET_ROOT; $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }

    # ---- Stage from HEAD
    $commit = (& git rev-parse --short=12 HEAD).Trim()
    $stage = Join-Path $OutputRoot $commit
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    $null = New-Item -ItemType Directory -Force $stage
    $tar = Join-Path $OutputRoot "$commit.tar"
    $missing = @($game + $operator | Where-Object { -not (& git ls-files -- $_ | Select-Object -First 1) })
    $paths = @($game + $operator | Where-Object { $missing -notcontains $_ })
    & git archive --format=tar -o $tar HEAD -- @paths
    if ($LASTEXITCODE) { throw 'git archive failed' }
    & "$env:SystemRoot\System32\tar.exe" -xf $tar -C $stage
    if ($LASTEXITCODE) { throw 'tar extract failed' }
    Remove-Item -LiteralPath $tar
    $testsDir = Join-Path $stage 'Tools/Ops/Tests'
    if (Test-Path -LiteralPath $testsDir) { Remove-Item -LiteralPath $testsDir -Recurse -Force }
    # Compiled resources: without them sbox-server stops with "Couldn't find 'scenes/minimal.scene'" (Docs/Release/LocalMultiplayer.md).
    . (Join-Path $PSScriptRoot 'CompiledResources.ps1')
    $res = Copy-CompiledResources $CompiledAssets (Join-Path $stage 'Assets')
    $uncompiled = @($res.Stale) + @($res.Missing | Where-Object { $gapName = $_; -not ($res.Stale | Where-Object { $_.StartsWith($gapName + ' ') }) })
    [IO.File]::WriteAllLines((Join-Path $stage 'UNCOMPILED.txt'), [string[]]$uncompiled, (New-Object Text.UTF8Encoding $false))
    $files = @(Get-ChildItem -LiteralPath $stage -Recurse -File -Force)
    $stageFull = (Resolve-Path -LiteralPath $stage).Path.TrimEnd('\') + '\'
    $relative = @($files | ForEach-Object { $_.FullName.Substring($stageFull.Length).Replace('\', '/') })
    Write-Output "== Staged $($files.Count) files from HEAD $commit at $stage"

    # ---- 1. Contents
    $need = New-Object System.Collections.Generic.List[string]
    foreach ($m in $missing) { $need.Add("$m (nothing committed)") }
    foreach ($req in 'darkrp_next.sbproj', 'ProjectSettings/Networking.config', 'Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs',
        'Localization/en', 'Docs/Release/Hosting.md', 'Docs/Configuration/README.md', 'Docs/Configuration/FirstInstall.md',
        'Docs/Configuration/settings.schema.json', 'Docs/Operations/README.md', 'Docs/Operations/InstallCheck.md',
        'Tools/Ops/Test-DrnInstall.ps1', 'Tools/Ops/DrnOps.Common.ps1', 'Tools/Ops/Backup-DrnData.ps1', 'Tools/Ops/Restore-DrnData.ps1') {
        if (-not (Test-Path -LiteralPath (Join-Path $stage $req))) { $need.Add($req) }
    }
    $sbproj = Read-Json (Join-Path $stage 'darkrp_next.sbproj')
    foreach ($key in 'MenuScene', 'StartupScene', 'SystemScene') {
        $scene = Get-Prop $sbproj.Metadata $key
        if (-not $scene -or -not (Test-Path -LiteralPath (Join-Path $stage "Assets/$scene"))) { $need.Add("Metadata.$key scene Assets/$scene") }
        elseif (-not (Test-Path -LiteralPath (Join-Path $stage "Assets/$($scene)_c"))) { $need.Add("compiled Assets/$($scene)_c (open the project once in the editor, or pass -CompiledAssets)") }
    }
    $schemas = @($relative | Where-Object { $_ -match '^Docs/Configuration/[^/]+\.schema\.json$' })
    $examples = @($relative | Where-Object { $_ -match '^Docs/Configuration/[^/]+\.example\.json$' })
    $badJson = @($relative | Where-Object { $_ -match '^Docs/Configuration/.*\.json$' } | Where-Object {
        try { $null = Read-Json (Join-Path $stage $_); $false } catch { $true } })
    if ($schemas.Count -lt 10) { $need.Add("only $($schemas.Count) configuration schemas") }
    foreach ($b in $badJson) { $need.Add("$b is not valid JSON") }
    if ($uncompiled.Count -and -not $AllowUncompiled) { $need.Add("$($uncompiled.Count) committed resources without a compiled copy matching HEAD (UNCOMPILED.txt; first: $($uncompiled[0])). Compile every resource in one editor run, or -AllowUncompiled") }
    elseif ($uncompiled.Count) { Write-Output "   WARNING -AllowUncompiled: $($uncompiled.Count) resources without a compiled copy (UNCOMPILED.txt)" }
    Add-Result 'contents' ($need.Count -eq 0) $(if ($need.Count) { 'missing or broken: ' + ($need -join '; ') }
        else { "game files, $(if ($uncompiled.Count) { "PARTIAL: $($uncompiled.Count) resources uncompiled (-AllowUncompiled), " } else { 'every resource compiled, ' })$($res.Copied) compiled copies matching HEAD from $CompiledAssets, $($schemas.Count) schemas, $($examples.Count) examples, hosting guide, ops docs and install check present" })

    $private = @($relative | Where-Object { $_ -match '(^|/)(\.drn-data|\.git|\.vs|obj|bin|\.reference)/|\.(user|pfx|p12|key|pem|env)$|(^|/)\.env|secret' })
    Add-Result 'nothing private' ($private.Count -eq 0) $(if ($private.Count) { ($private | Select-Object -First 10) -join ', ' } else { 'no data, VCS, build output, keys or secrets in the stage' })

    # ---- 2. Release IDs
    $ids = New-Object System.Collections.Generic.List[string]
    $gameId = "$($sbproj.Org).$($sbproj.Ident)"
    if ($sbproj.Type -cne 'game' -or $sbproj.Ident -cne 'darkrp_next') { $ids.Add("game manifest is $($sbproj.Type) $gameId") }
    if ((Get-Prop $sbproj.Metadata 'LaunchMode') -cne 'DedicatedServerOnly') { $ids.Add('LaunchMode is not DedicatedServerOnly (player hosting allowed)') }
    if ($sbproj.IncludeSourceFiles -ne $false) { $ids.Add('game IncludeSourceFiles is not false') }
    if ($ReleaseId) {
        if ($ReleaseId -cnotmatch '^(?!local\.)[a-z0-9_]+\.[a-z0-9_]+$') { $ids.Add("-ReleaseId $ReleaseId is not a non-local org.ident") }
        elseif ($gameId -cne $ReleaseId) { $ids.Add("game is $gameId, expected release $ReleaseId") }
    }
    $parent = if ($ReleaseId) { $ReleaseId } else { $gameId }
    $addons = @(Get-ChildItem -LiteralPath (Join-Path $root 'Examples/Addons'), (Join-Path $root 'Docs/Addons') -Recurse -Filter '*.sbproj' -File)
    foreach ($a in $addons) {
        $rel = $a.FullName.Substring($root.Length + 1).Replace('\', '/')
        if (-not (& git ls-files -- $rel)) { continue }
        $p = Read-Json $a.FullName
        $pp = Get-Prop $p.Metadata 'ParentPackage'
        if ($p.Type -cne 'addon' -or $p.IncludeSourceFiles -ne $false -or $pp -cne $parent) {
            $ids.Add("$rel ($($p.Org).$($p.Ident), Type $($p.Type), IncludeSourceFiles $($p.IncludeSourceFiles), ParentPackage $pp)")
        }
        if ($ReleaseId -and $p.Org -ceq 'local') { $ids.Add("$rel is still org local") }
    }
    Add-Result 'release IDs' ($ids.Count -eq 0) $(if ($ids.Count) { ($ids | Select-Object -First 8) -join '; ' }
        else { "game $gameId dedicated-only without source files; $($addons.Count) addon manifests parent $parent" })

    # ---- 3. Build and 4. client artifact, on the staged Code
    if ($SkipBuild) { Write-Output '[SKIP] build and client artifact (-SkipBuild)' }
    elseif (!(Test-Path (Join-Path $SboxDir 'bin/managed/Sandbox.Compiling.dll'))) { Add-Result 'build' $false "s&box engine not found at $SboxDir" }
    else {
        $log = Join-Path $OutputRoot "$commit-build.log"
        $code = Invoke-Logged $dotnet @('run', '--project', 'Tools/EditorCompile', '--artifacts-path', (Join-Path $OutputRoot 'editor-compile'),
            "-p:SboxGame=$SboxDir", '--', '--side', 'both', '--code', (Join-Path $stage 'Code')) $log
        $summary = @(Get-Content -Encoding UTF8 $log | Where-Object { $_ -match 'editor compile (succeeded|FAILED)' })
        Add-Result 'build' ($code -eq 0) $(if ($summary.Count) { ($summary -replace '^\[(\w+)\] editor compile ', '$1 ') -join '; ' } else { "exit $code, see $log" })

        $log = Join-Path $OutputRoot "$commit-client-artifact.log"
        $code = Invoke-Logged $dotnet @('run', '--project', 'Tools/Release/ClientArtifact', '--artifacts-path', (Join-Path $OutputRoot 'client-artifact-build'),
            "-p:SboxGame=$SboxDir", '--', '--out', (Join-Path $OutputRoot "$commit-client-artifact"), '--code', (Join-Path $stage 'Code')) $log
        $last = @(Get-Content -Encoding UTF8 $log | Where-Object { $_ -match '\] (PASSED|FAILED)' }) | Select-Object -Last 1
        Add-Result 'client artifact' ($code -eq 0) $(if ($last) { $last -replace '^\[client-artifact\] ', '' } else { "exit $code, see $log" })
    }

    # ---- 5. Ops install check from the bundle, with the shipped examples as operator configuration
    $data = Join-Path $OutputRoot "$commit-data"
    if (Test-Path -LiteralPath $data) { Remove-Item -LiteralPath $data -Recurse -Force }
    $null = New-Item -ItemType Directory -Force (Join-Path $data 'darkrp')
    $seeded = 0
    foreach ($e in $examples) {
        $name = [IO.Path]::GetFileName($e) -replace '\.example\.json$', ''
        if ($schemas -contains "Docs/Configuration/$name.schema.json") {
            Copy-Item -LiteralPath (Join-Path $stage $e) -Destination (Join-Path $data "darkrp/$name.json")
            $seeded++
        }
    }
    $log = Join-Path $OutputRoot "$commit-install-check.log"
    $shell = if ($PSVersionTable.PSEdition -eq 'Core') { (Get-Process -Id $PID).Path } else { 'powershell' }
    $code = Invoke-Logged $shell @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $stage 'Tools/Ops/Test-DrnInstall.ps1'),
        '-InstallRoot', $stage, '-DataRoot', $data) $log
    $errorsSeen = @(Get-Content -Encoding UTF8 $log | Where-Object { $_ -match '^\s*(ERROR|FAIL)' })
    Add-Result 'install check' ($code -eq 0) $(if ($code -eq 0) { "Tools/Ops/Test-DrnInstall.ps1 passed on the bundle with $seeded shipped examples checked against their schemas" }
        else { "exit ${code}: " + (($errorsSeen | Select-Object -First 5) -join ' | ') + " (log $log)" })

    # ---- Manifest and summary
    $manifest = foreach ($f in $files) { "$((Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash)  $($f.FullName.Substring($stageFull.Length).Replace('\', '/'))" }
    [IO.File]::WriteAllLines((Join-Path $stage 'MANIFEST.sha256'), [string[]]$manifest, (New-Object Text.UTF8Encoding $false))
    $summaryLines = @("DarkRP Next dedicated bundle (private, local; never upload this folder)",
        "Commit $commit, staged $((Get-Date).ToUniversalTime().ToString('u'))", "Game $gameId, $($files.Count) files",
        "Start here: Docs/Release/Hosting.md", '') + ($results | ForEach-Object { "$(if ($_.Ok) { 'PASS' } else { 'FAIL' })  $($_.Check): $($_.Detail)" })
    [IO.File]::WriteAllLines((Join-Path $stage 'BUNDLE.txt'), [string[]]$summaryLines, (New-Object Text.UTF8Encoding $false))
}
finally {
    foreach ($pair in $saved.GetEnumerator()) { [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process') }
    Pop-Location
}
$failed = @($results | Where-Object { -not $_.Ok })
if ($failed.Count) { Write-Output "DEDICATED BUNDLE CHECK FAILED: $($failed.Count) of $($results.Count) checks (stage $stage)"; exit 1 }
Write-Output "DEDICATED BUNDLE CHECK PASSED: $($results.Count) checks (stage $stage)"
exit 0
