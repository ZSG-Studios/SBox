<#
.SYNOPSIS
    Dedicated bundle check: stages what an operator hosts from the committed HEAD, builds it, and verifies it holds
    everything an operator needs, with release IDs aligned. Local only: nothing is uploaded, published or started.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.DESCRIPTION
    Stage (git archive of HEAD, so other roles' uncommitted edits never enter it) into
    .data_drn\runs\platform\bundle\stage\ (deleted on a pass unless -Keep) with the repository's own layout:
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
         -Rehearse (with -ReleaseId) first writes that ID into the staged copy and copies of the addon manifests, so a
         candidate ID is proven before anyone edits the repository; it then lists the committed files that still name
         local.darkrp_next.
      3. build: the staged Code compiles client and server with the local master engine's compiler (Tools/EditorCompile)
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
    # Default: the local master build (ReleaseRules.ps1). A Steam engine is refused.
    [string]$SboxDir,
    [string]$ReleaseId,
    [switch]$Rehearse,
    [switch]$SkipBuild,
    # Compiled resources (*_c) to add: gitignored, and sbox-server does not compile them. Default: this checkout's Assets.
    [string]$CompiledAssets = (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'Assets'),
    # Pass even when committed resources lack a matching compiled copy (diagnostics only).
    [switch]$AllowUncompiled,
    # Keep the staged bundle (large) after the checks pass, to copy it to a server.
    [switch]$Keep,
    # Fallback: a bundle whose server sends Sandbox's files to players (Get-SandboxAssets.ps1 -Into Assets). Default:
    # players load Sandbox from their own s&box, and the bundle names nothing extra to send.
    [switch]$ServeSandboxFiles
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseRules.ps1')
. (Join-Path $PSScriptRoot 'SandboxAssets.ps1')
$SboxDir = Resolve-ReleaseEngine $SboxDir
. (Join-Path (Split-Path $PSScriptRoot) 'DataRoot.ps1')
if (!$OutputRoot) { $OutputRoot = Get-DrnData runs 'platform\bundle' }
$root = Split-Path (Split-Path $PSScriptRoot)
$game = @('darkrp_next.sbproj', 'Code', 'Assets', 'Localization', 'ProjectSettings')
$operator = @('Docs/Release', 'Docs/Configuration', 'Docs/Operations', 'Tools/Ops')
if ($Rehearse -and $ReleaseId -cnotmatch '^(?!local\.)[a-z0-9_]+\.darkrp_next$') { throw '-Rehearse needs -ReleaseId <org>.darkrp_next (only the organisation changes).' }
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
$drnTemp = Use-DrnTemp platform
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
    $stage = Join-Path $OutputRoot 'stage'
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    $null = New-Item -ItemType Directory -Force $stage
    $tar = Join-Path $OutputRoot "$commit.tar"
    $missing = @($game + $operator | Where-Object { -not (& git ls-files -- $_ | Select-Object -First 1) })
    $paths = @($game + $operator | Where-Object { $missing -notcontains $_ })
    & git archive --format=tar -o $tar HEAD -- @paths
    if ($LASTEXITCODE) { throw 'git archive failed' }
    & "$env:SystemRoot\System32\tar.exe" -xf $tar -C $stage
    if ($LASTEXITCODE) { throw 'tar extract failed' }
    & (Join-Path $PSScriptRoot '../Sandbox/Copy-Module.ps1') -Target $stage
    Remove-Item -LiteralPath $tar
    # Fallback only. A server sends joining players its compiled files by itself, but pictures only when Resources names them,
    # and some of Sandbox's are plain .png (Docs/Team/Sandbox-Move.md, section 6). Never in the package's project file.
    if ($ServeSandboxFiles) {
        $projectFile = Join-Path $stage 'darkrp_next.sbproj'
        $text = [IO.File]::ReadAllText($projectFile)
        $key = '"Resources": "'
        if (!$text.Contains($key)) { throw 'The staged project file has no Resources list.' }
        [IO.File]::WriteAllText($projectFile, $text.Replace($key, $key + 'ui/*.png\nui/hud/*.png\nui/weapons/*.png\nui/weapons/melee/*.png\n'), (New-Object Text.UTF8Encoding $false))
    }
    # Buildkit's addons are linked in a development checkout and not in git: a server needs their files.
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Tools/Sandbox/Get-Addons.ps1') -Target $stage
    if ($LASTEXITCODE) { throw 'Get-Addons failed' }
    $testsDir = Join-Path $stage 'Tools/Ops/Tests'
    if (Test-Path -LiteralPath $testsDir) { Remove-Item -LiteralPath $testsDir -Recurse -Force }
    # Compiled resources: without them sbox-server stops with "Couldn't find 'scenes/minimal.scene'" (Docs/Release/LocalMultiplayer.md).
    . (Join-Path $PSScriptRoot 'CompiledResources.ps1')
    $res = Copy-CompiledResources $CompiledAssets (Join-Path $stage 'Assets')
    # Sandbox's files are never in what we hand out.
    $sandbox = Get-SandboxAssets $SboxDir
    $left = Remove-SandboxAssets (Join-Path $stage 'Assets') $sandbox (Join-Path $stage 'SANDBOX-FILES.txt')
    Write-SandboxHashes (Join-Path $stage 'SANDBOX-FILES.txt') $CompiledAssets (Join-Path $stage 'SANDBOX-HASHES.txt')
    $res.Stale = @($res.Stale | Where-Object { !(Test-SandboxPath $sandbox ($_ -replace ' \(.*$')) }); $res.Missing = @($res.Missing | Where-Object { !(Test-SandboxPath $sandbox $_) })
    $uncompiled = @($res.Stale) + @($res.Missing | Where-Object { $gapName = $_; -not ($res.Stale | Where-Object { $_.StartsWith($gapName + ' ') }) })
    [IO.File]::WriteAllLines((Join-Path $stage 'UNCOMPILED.txt'), [string[]]$uncompiled, (New-Object Text.UTF8Encoding $false))
    $addons = @(Get-ChildItem -LiteralPath (Join-Path $root 'Examples/Addons'), (Join-Path $root 'Docs/Addons') -Recurse -Filter '*.sbproj' -File |
        Where-Object { & git ls-files -- $_.FullName.Substring($root.Length + 1).Replace('\', '/') } |
        ForEach-Object { [pscustomobject]@{ Name = $_.FullName.Substring($root.Length + 1).Replace('\', '/'); Path = $_.FullName } })
    if ($Rehearse) {
        # The ID goes into copies only: the staged game manifest and addon manifests kept beside the stage.
        $org = $ReleaseId.Split('.')[0]
        $copies = Join-Path $OutputRoot "$commit-addons"
        $null = New-Item -ItemType Directory -Force $copies
        $n = 0
        foreach ($target in @(@{ Path = (Join-Path $stage 'darkrp_next.sbproj') }) + $addons) {
            $p = Read-Json $target.Path
            $p.Org = $org
            if ($p.Type -ceq 'addon') { $p.Metadata | Add-Member -Force NoteProperty ParentPackage $ReleaseId; $n++; $target.Path = Join-Path $copies "$n.sbproj" }
            [IO.File]::WriteAllText($target.Path, ($p | ConvertTo-Json -Depth 20), (New-Object Text.UTF8Encoding $false))
        }
        Write-Output "== REHEARSAL of release ID $ReleaseId on copies (game and $n addon manifests); the repository is unchanged"
    }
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
    # Assets loaded by name must be there even when their source was never committed. -AllowUncompiled does not cover them.
    $gaps = @(Get-CompiledGaps (Join-Path $stage 'Assets') (Get-RequiredAssets (Join-Path $stage 'Assets') (Join-Path $stage 'Code') $sbproj $sandbox) $sandbox)
    if ($gaps.Count) { $need.Add("$($gaps.Count) required compiled assets absent: " + (($gaps | Select-Object -First 12) -join ', ')) }
    # A compiled file of Buildkit's tools from before the last fetch. -AllowUncompiled does not cover it: it is there, but wrong.
    . (Join-Path (Split-Path $PSScriptRoot) 'Sandbox/Compiled.ps1')
    $outdated = @(Get-OutdatedCompiled (Split-Path (Resolve-Path -LiteralPath $CompiledAssets).Path))
    if ($outdated.Count) { $need.Add("$($outdated.Count) compiled files older than their source ($(($outdated | Select-Object -First 12 | ForEach-Object { $_.Path }) -join ', ')). Open the project once in the editor, so it compiles them again") }
    if ($uncompiled.Count -and -not $AllowUncompiled) { $need.Add("$($uncompiled.Count) committed resources without a compiled copy matching HEAD (UNCOMPILED.txt; first: $($uncompiled[0])). Compile every resource in one editor run, or -AllowUncompiled") }
    elseif ($uncompiled.Count) { Write-Output "   WARNING -AllowUncompiled: $($uncompiled.Count) resources without a compiled copy (UNCOMPILED.txt)" }
    Add-Result 'contents' ($need.Count -eq 0) $(if ($need.Count) { 'missing or broken: ' + ($need -join '; ') }
        else { "game files, $(if ($uncompiled.Count) { "PARTIAL: $($uncompiled.Count) resources uncompiled (-AllowUncompiled), " } else { 'every resource compiled, ' })$($res.Copied) compiled copies matching HEAD from $CompiledAssets, $($schemas.Count) schemas, $($examples.Count) examples, hosting guide, ops docs and install check present" })

    # The word "secret" as Circuit's speech plays it: a sound, by exact name. Any other name with "secret" still fails.
    $spoken = 'Assets/circuit/speech/w_secret.wav', 'Assets/circuit/speech/w_secret.vsnd_c'
    $private = @($relative | Where-Object { $_ -match '(^|/)(\.data_drn|\.drn-data|\.git|\.vs|obj|bin|\.reference)/|\.(user|pfx|p12|key|pem|env)$|(^|/)\.env|secret' -and $_ -notin $spoken })
    Add-Result 'nothing private' ($private.Count -eq 0) $(if ($private.Count) { ($private | Select-Object -First 10) -join ', ' } else { 'no data, VCS, build output, keys or secrets in the stage' })

    $theirs = @(Get-SandboxLeaks $stage $sandbox $SboxDir) + @(Get-SandboxMissing (Join-Path $stage 'Assets') $sandbox)
    Add-Result 'no Sandbox assets' ($theirs.Count -eq 0) $(if ($theirs.Count) { "$($theirs.Count) Sandbox files refused or absent: " + (($theirs | Select-Object -First 8) -join ', ') } else { "none, by name and content; $left left out of the stage" })

    # ---- 2. Release IDs
    $ids = New-Object System.Collections.Generic.List[string]
    $gameId = "$($sbproj.Org).$($sbproj.Ident)"
    if ($sbproj.Type -cne 'game' -or $sbproj.Ident -cne 'darkrp_next') { $ids.Add("game manifest is $($sbproj.Type) $gameId") }
    if ((Get-Prop $sbproj.Metadata 'LaunchMode') -cne 'DedicatedServerOnly') { $ids.Add('LaunchMode is not DedicatedServerOnly (player hosting allowed)') }
    if ($sbproj.IncludeSourceFiles -ne $false) { $ids.Add('game IncludeSourceFiles is not false') }
    if (Test-SandboxReference $sbproj) { $ids.Add("the bundle's project file references $ReleaseSandboxReference (the server would load Sandbox's code beside ours)") }
    if ($ReleaseId) {
        if ($ReleaseId -cnotmatch '^(?!local\.)[a-z0-9_]+\.[a-z0-9_]+$') { $ids.Add("-ReleaseId $ReleaseId is not a non-local org.ident") }
        elseif ($gameId -cne $ReleaseId) { $ids.Add("game is $gameId, expected release $ReleaseId") }
    }
    $parent = if ($ReleaseId) { $ReleaseId } else { $gameId }
    foreach ($a in $addons) {
        $rel = $a.Name
        $p = Read-Json $a.Path
        $pp = Get-Prop $p.Metadata 'ParentPackage'
        if ($p.Type -cne 'addon' -or $p.IncludeSourceFiles -ne $false -or $pp -cne $parent) {
            $ids.Add("$rel ($($p.Org).$($p.Ident), Type $($p.Type), IncludeSourceFiles $($p.IncludeSourceFiles), ParentPackage $pp)")
        }
        if ($ReleaseId -and $p.Org -ceq 'local') { $ids.Add("$rel is still org local") }
    }
    Add-Result 'release IDs' ($ids.Count -eq 0) $(if ($ids.Count) { ($ids | Select-Object -First 8) -join '; ' }
        else { "game $gameId dedicated-only without source files; $($addons.Count) addon manifests parent $parent" })

    if ($Rehearse) {
        $named = @(& git grep -l -F 'local.darkrp_next' HEAD -- . ':!Docs/Team' | ForEach-Object { $_ -replace '^HEAD:', '' } | Where-Object { $_ -notmatch '\.sbproj$' })
        [IO.File]::WriteAllLines((Join-Path $stage 'STILL-LOCAL.txt'), [string[]]$named)
        Write-Output "   $($named.Count) committed files still name local.darkrp_next (STILL-LOCAL.txt): $(@($named | Where-Object { $_ -like 'Code/*' }).Count) in Code"
    }

    # ---- 3. Build and 4. client artifact, on the staged Code
    if ($SkipBuild) { Write-Output '[SKIP] build and client artifact (-SkipBuild)' }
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
        '-InstallRoot', $stage, '-DataRoot', $data, '-BeforeFetch') $log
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
    Undo-DrnTemp $drnTemp
}
$failed = @($results | Where-Object { -not $_.Ok })
if ($failed.Count) { Write-Output "DEDICATED BUNDLE CHECK FAILED: $($failed.Count) of $($results.Count) checks (stage $stage)"; exit 1 }
if ($Keep) { Write-Output "DEDICATED BUNDLE CHECK PASSED: $($results.Count) checks (stage $stage)" }
else {
    Copy-Item -LiteralPath (Join-Path $stage 'BUNDLE.txt'), (Join-Path $stage 'MANIFEST.sha256') -Destination $OutputRoot
    Remove-Item -LiteralPath $stage -Recurse -Force
    Write-Output "DEDICATED BUNDLE CHECK PASSED: $($results.Count) checks (BUNDLE.txt and MANIFEST.sha256 in $OutputRoot; -Keep keeps the stage)"
}
exit 0
