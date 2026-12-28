<#
.SYNOPSIS
    Local packaging dry run: lays out what a public Workshop game package and each example addon package would
    contain, from the committed HEAD, and verifies the game's code on a clean client. NOTHING IS UPLOADED: this
    script never calls the publisher, Steam or the s&box backend. Works in Windows PowerShell 5.1 and PowerShell 7.

.DESCRIPTION
    Output: .data_drn\runs\platform\package-dryrun\run\ (reports kept; the copies are deleted on a pass unless -Keep)
      game\       the public game package as the editor's publisher lays it out: darkrp_next.sbproj,
                  .bin\darkrp_next.cll (client code archive, built like Editor.ProjectPublisher: no SERVER,
                  disabled text stripped), Assets, Localization, ProjectSettings. No .server.cll, no Code folder.
      addons\<org.ident>\   each Examples/Addons and Docs/Addons manifest with its Assets.
      withheld.txt          what stays out of public packages and where it lives instead.
      REPORT.md             contents, sizes and the checks below.
    Checks (PASS/FAIL):
      - client artifact: no server implementation in the client .dll/.cll (Tools/Release/ClientArtifact)
      - clean client: the .cll rebuilds alone in a fresh compiler with no source folder (--clean-client)
      - game package: no *.Server.cs bodies, no .server.cll, no shader source, nothing from Docs, Tools, ServerTests,
        Examples, Editor, .drn-data or a live data path
      - compiled assets: every asset loaded by name, and every committed resource, has a compiled copy (UNCOMPILED.txt)
      - addons: Type addon, IncludeSourceFiles false, ParentPackage = the game's ID, Resources present, no Code
        folder, unique idents, no asset path shared with the game or another addon, no .server.csx script
    Notes (not failures): PublishUsedAssetsOnly trims game assets to what scenes use, so the game Assets folder is an
    upper bound; compiled (_c) assets are not in git: they come from -CompiledAssets, one editor run on the same sources.
    -Evidence also writes the report to Docs/Team/evidence/platform/package-dryrun.md (commit it yourself).

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Invoke-PackageDryRun.ps1 -Evidence
#>
param(
    [string]$OutputRoot,
    # Default: the local master build (ReleaseRules.ps1). A Steam engine is refused.
    [string]$SboxDir,
    # An editor's compile output, matched against HEAD's sources (CompiledResources.ps1). Default: this checkout's Assets.
    [string]$CompiledAssets = (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'Assets'),
    [switch]$Evidence,
    # Keep the staged source and package copies (large) after the checks pass.
    [switch]$Keep
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseRules.ps1')
. (Join-Path $PSScriptRoot 'SandboxAssets.ps1')
$SboxDir = Resolve-ReleaseEngine $SboxDir
. (Join-Path $PSScriptRoot 'CompiledResources.ps1')
. (Join-Path (Split-Path $PSScriptRoot) 'DataRoot.ps1')
if (!$OutputRoot) { $OutputRoot = Get-DrnData runs 'platform\package-dryrun' }
$root = Split-Path (Split-Path $PSScriptRoot)
$results = New-Object System.Collections.Generic.List[object]
$drnTemp = Use-DrnTemp platform
function Add-Result([string]$Check, [bool]$Ok, [string]$Detail) {
    $results.Add([pscustomobject]@{ Check = $Check; Ok = $Ok; Detail = $Detail })
    Write-Output ("[{0}] {1}: {2}" -f $(if ($Ok) { 'PASS' } else { 'FAIL' }), $Check, $Detail)
}
function Read-Json([string]$Path) { [IO.File]::ReadAllText($Path) | ConvertFrom-Json }
function Get-Prop($Object, [string]$Name) { if ($null -ne $Object -and $Object.PSObject.Properties[$Name]) { $Object.PSObject.Properties[$Name].Value } }
function Get-VerifiedOverviewFiles([string]$Assets) {
    $overview = [ordered]@{
        'textures/drn/map/downtown_overview.png'  = 'A1A7D2C9099F09461EE5125819253A90280FA6B4FB5846A1A8A75734D91EAD73'
        'textures/drn/map/downtown_overview.json' = '83BE5C18C164A72F31BC52B99FB5ED17E147F01355B3A5A51E920FE9E04E56AD'
    }
    foreach ($name in $overview.Keys) {
        $path = Join-Path $Assets $name
        if (!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $overview[$name]) {
            throw "Missing or incorrect downtown overview: $path"
        }
    }
    return $overview.Keys
}
function Set-PublicLoadingArtwork([string]$Package) {
    $image = 'UI/drn/downtown-arrival.png'
    $expected = '39A72DFA51EFE082C95F635F32BCC4BFA4D815E344114C65C86203D5A56B06BD'
    $file = Join-Path $Package "Assets/$image"
    if (!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -cne $expected) {
        throw "Missing or incorrect staged loading artwork: $file"
    }
    # The dry layout models the explicit lean overlay rules. Never edit the checkout project.
    $path = Join-Path $Package 'darkrp_next.sbproj'
    $staged = Read-Json $path
    $mapFiles = @(Get-VerifiedOverviewFiles "$Package/Assets")
    # The archive contains source roots. Verify compiled copies separately in the lean overlay.
    $spawnRoots = @('spawnlists/drn/decor.spawn', 'spawnlists/drn/kitchen_bath.spawn', 'spawnlists/drn/lights_tech.spawn', 'spawnlists/drn/doors_fences.spawn', 'spawnlists/drn/ornaments.spawn', 'spawnlists/drn/signs_street.spawn', 'spawnlists/drn/structure.spawn', 'spawnlists/drn/shop.spawn', 'spawnlists/drn/industrial.spawn', 'spawnlists/drn/pipes.spawn', 'spawnlists/drn/toys.spawn', 'spawnlists/sandbox/steel_structures.spawn')
    foreach ($name in $spawnRoots) {
        $pathToList = Join-Path $Package "Assets/$name"
        if (!(Test-Path -LiteralPath $pathToList -PathType Leaf) -or !(Get-Item -LiteralPath $pathToList).Length) {
            throw "Missing or empty staged spawnlist: $name"
        }
    }
    $hingeRoots = @('materials/drn/door/hinge_dark.vmat', 'materials/drn/door/hinge_satin.vmat')
    foreach ($material in $hingeRoots) {
        $hinge = Join-Path $Package "Assets/$material"
        if (!(Test-Path -LiteralPath $hinge -PathType Leaf) -or !(Get-Item -LiteralPath $hinge).Length) {
            throw "Missing or empty staged hinge material: $material"
        }
    }
    $garageButton = 'entities/button/basic.prefab'
    $buttonPath = Join-Path $Package "Assets/$garageButton"
    if (!(Test-Path -LiteralPath $buttonPath -PathType Leaf) -or !(Get-Item -LiteralPath $buttonPath).Length) {
        throw "Missing or empty staged garage button: $garageButton"
    }
    $asphalt = 'materials/drn/door/manhole_asphalt.vmat'
    foreach ($name in $asphalt, 'materials/drn/door/iron_normal.png', 'materials/drn/door/iron_rough.png') {
        $asset = Join-Path $Package "Assets/$name"
        if (!(Test-Path -LiteralPath $asset -PathType Leaf) -or !(Get-Item -LiteralPath $asset).Length) {
            throw "Missing or empty staged asphalt input: $name"
        }
    }
    $skyMaterial = 'materials/drn/sky/downtown_sky.vmat'
    $skyPath = Join-Path $Package "Assets/$skyMaterial"
    if (!(Test-Path -LiteralPath $skyPath -PathType Leaf) -or !(Get-Item -LiteralPath $skyPath).Length) {
        throw "Missing or empty staged sky material: $skyMaterial"
    }
    $jambRoots = @('materials/drn/door/jamb_wood.vmat', 'materials/drn/door/jamb_steel.vmat')
    $jambMaps = foreach ($surface in 'oak','steel') {
        foreach ($map in 'color','normal','rough') { "materials/drn/door/${surface}_$map.png" }
    }
    foreach ($name in ($jambRoots + $jambMaps)) {
        $asset = Join-Path $Package "Assets/$name"
        if (!(Test-Path -LiteralPath $asset -PathType Leaf) -or !(Get-Item -LiteralPath $asset).Length) {
            throw "Missing or empty staged jamb input: $name"
        }
    }
    $rollerSteel = 'materials/drn/door/roller_steel.vmat'
    $rollerPath = Join-Path $Package "Assets/$rollerSteel"
    if (!(Test-Path -LiteralPath $rollerPath -PathType Leaf) -or !(Get-Item -LiteralPath $rollerPath).Length) {
        throw "Missing or empty staged steel door material: $rollerSteel"
    }
    $rules = $jambRoots + @($rollerSteel, $garageButton, $asphalt, $skyMaterial) + $hingeRoots + $spawnRoots + $mapFiles + @($image.ToLowerInvariant(), '!**/*.server.csx')
    $staged.Resources = (@($staged.Resources -split '\r?\n' | Where-Object { $_ -and $rules -notcontains $_ }) + $rules) -join "`n"
    [IO.File]::WriteAllText($path, ($staged | ConvertTo-Json -Depth 64), (New-Object Text.UTF8Encoding $false))
    return $expected
}
function Format-Size([long]$Bytes) { '{0:N1} MB' -f ($Bytes / 1MB) }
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

    # ---- Sources from HEAD
    $commit = (& git rev-parse --short=12 HEAD).Trim()
    $run = Join-Path $OutputRoot 'run'
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force }
    $src = Join-Path $run 'source'
    $null = New-Item -ItemType Directory -Force $src
    $tar = Join-Path $run 'source.tar'
    & git archive --format=tar -o $tar HEAD -- darkrp_next.sbproj Code Assets Localization ProjectSettings Examples/Addons Docs/Addons
    if ($LASTEXITCODE) { throw 'git archive failed' }
    & "$env:SystemRoot\System32\tar.exe" -xf $tar -C $src
    if ($LASTEXITCODE) { throw 'tar extract failed' }
    & (Join-Path $PSScriptRoot '../Sandbox/Copy-Module.ps1') -Target $src
    Remove-Item -LiteralPath $tar
    $sbproj = Read-Json (Join-Path $src 'darkrp_next.sbproj')
    $gameId = "$($sbproj.Org).$($sbproj.Ident)"
    Write-Output "== Packaging dry run of HEAD $commit ($gameId) at $run. Nothing is uploaded."

    # ---- Game code: client artifact and clean client
    $art = Join-Path $run 'client-artifact'
    $log = Join-Path $run 'client-artifact.log'
    $code = Invoke-Logged $dotnet @('run', '--project', 'Tools/Release/ClientArtifact', '--artifacts-path', (Join-Path $OutputRoot 'build'),
        "-p:SboxGame=$SboxDir", '--', '--out', $art, '--code', (Join-Path $src 'Code')) $log
    $last = @(Get-Content -Encoding UTF8 $log | Where-Object { $_ -match '\] (PASSED|FAILED)' }) | Select-Object -Last 1
    Add-Result 'client artifact' ($code -eq 0) $(if ($last) { $last -replace '^\[client-artifact\] ', '' } else { "exit $code, see $log" })
    $cll = Join-Path $art 'darkrp_next.client.cll'
    if (Test-Path -LiteralPath $cll) {
        # Public addon scripts (every .csx in a pack's Assets) compile against that archive alone, as on a clean client.
        $readers = @(Get-ChildItem -LiteralPath (Join-Path $src 'Examples/Addons'), (Join-Path $src 'Docs/Addons') -Recurse -Filter '*.csx' -File |
            Where-Object { $_.FullName -match '[\\/]Assets[\\/]' } | ForEach-Object { $_.FullName })
        $log = Join-Path $run 'clean-client.log'
        $clientArgs = @('run', '--project', 'Tools/Release/ClientArtifact', '--artifacts-path', (Join-Path $OutputRoot 'build'),
            "-p:SboxGame=$SboxDir", '--', '--out', (Join-Path $run 'clean-client'), '--clean-client', $cll, '--code', (Join-Path $src 'Code'))
        if ($readers.Count) { $clientArgs += @('--readers', ($readers -join ';')) }
        $code = Invoke-Logged $dotnet $clientArgs $log
        $all = @(Get-Content -Encoding UTF8 $log)
        $lines = @($all | Where-Object { $_ -match '^\[clean-client\]' })
        Add-Result 'clean client' (@($lines | Where-Object { $_ -match '\] PASSED' }).Count -eq 1) (($lines | ForEach-Object { $_ -replace '^\[clean-client\] ', '' }) -join '; ')
        if ($readers.Count) {
            $readerLines = @($all | Where-Object { $_ -match '^\[reader\]' } | ForEach-Object { ($_ -replace '^\[reader\] ', '') -replace [regex]::Escape(($src -replace '\\', '/') + '/'), '' })
            # Readers that, by design, need an operator adapter compiled into the parent game (Docs/Addons/<pack>.md).
            # They are expected to fail on a stock clean client and must pass on an archive with the adapter compiled in.
            $adapters = @{ 'AlderYardReader.csx' = 'Examples/Addons/Compiled/AlderYardPresentation.cs' }
            $isAdapter = { param($line) foreach ($k in $adapters.Keys) { if ($line -match [regex]::Escape($k)) { return $true } }; $false }
            $stockLines = @($readerLines | Where-Object { -not (& $isAdapter $_) })
            $stockCount = @($readers | Where-Object { -not $adapters.ContainsKey([IO.Path]::GetFileName($_)) }).Count
            $good = @($stockLines | Where-Object { $_ -match '^PASSED' })
            Add-Result 'addon scripts on a stock clean client' ($good.Count -eq $stockCount -and @($stockLines | Where-Object { $_ -match '^FAILED' }).Count -eq 0) $(
                if ($good.Count -ne $stockCount) { ($stockLines | Where-Object { $_ -notmatch '^PASSED' }) -join '; ' }
                else { "$($good.Count) public .csx readers compile against the shipped archive alone, game types from DarkRPNext only, no server names" })
            $adapterReaders = @($readers | Where-Object { $adapters.ContainsKey([IO.Path]::GetFileName($_)) })
            if ($adapterReaders.Count) {
                $stockAdapter = @($readerLines | Where-Object { (& $isAdapter $_) -and $_ -match '^(PASSED|FAILED)' }) -join '; '
                $opCode = Join-Path $run 'operator-code'
                Copy-Item -LiteralPath (Join-Path $src 'Code') -Destination $opCode -Recurse
                $null = New-Item -ItemType Directory -Force (Join-Path $opCode 'Roleplay/OperatorAdapters')
                foreach ($r in $adapterReaders) { Copy-Item -LiteralPath (Join-Path $src $adapters[[IO.Path]::GetFileName($r)]) -Destination (Join-Path $opCode 'Roleplay/OperatorAdapters') }
                # The adapter is game code once compiled in: the reader may use its namespace too.
                $adapterNs = @(foreach ($r in $adapterReaders) { Get-Content -Encoding UTF8 -LiteralPath (Join-Path $src $adapters[[IO.Path]::GetFileName($r)]) | ForEach-Object { if ($_ -match '^\s*namespace\s+([\w.]+)') { $Matches[1] } } }) | Select-Object -Unique
                $opArt = Join-Path $run 'operator-artifact'
                $log = Join-Path $run 'operator-artifact.log'
                $code = Invoke-Logged $dotnet @('run', '--project', 'Tools/Release/ClientArtifact', '--artifacts-path', (Join-Path $OutputRoot 'build'),
                    "-p:SboxGame=$SboxDir", '--', '--out', $opArt, '--code', $opCode) $log
                $opCll = Join-Path $opArt 'darkrp_next.client.cll'
                $detail = "stock clean client (expected to fail by design): $stockAdapter"
                $ok = $false
                if ($code -eq 0 -and (Test-Path -LiteralPath $opCll)) {
                    $log = Join-Path $run 'operator-clean-client.log'
                    $code = Invoke-Logged $dotnet @('run', '--project', 'Tools/Release/ClientArtifact', '--artifacts-path', (Join-Path $OutputRoot 'build'),
                        "-p:SboxGame=$SboxDir", '--', '--out', (Join-Path $run 'operator-clean-client'), '--clean-client', $opCll, '--code', $opCode,
                        '--readers', ($adapterReaders -join ';'), '--game-namespaces', ((@($adapterNs) + '') -join ';')) $log
                    $opLines = @(Get-Content -Encoding UTF8 $log | Where-Object { $_ -match '^\[reader\] (PASSED|FAILED)' } | ForEach-Object { ($_ -replace '^\[reader\] ', '') -replace [regex]::Escape(($src -replace '\\', '/') + '/'), '' })
                    $ok = $code -eq 0 -and @($opLines | Where-Object { $_ -match '^PASSED' }).Count -eq $adapterReaders.Count
                    $detail = "with operator adapter compiled in: $($opLines -join '; '); $detail"
                } else { $detail = "operator archive did not build or leaked server code (log $log); $detail" }
                Add-Result 'operator-adapter scripts' $ok $detail
            }
        }
    } else { Add-Result 'clean client' $false 'no client code archive was built' }

    # ---- Game package layout
    $pkg = Join-Path $run 'game'
    $null = New-Item -ItemType Directory -Force (Join-Path $pkg '.bin')
    Copy-Item -LiteralPath (Join-Path $src 'darkrp_next.sbproj') -Destination $pkg
    if (Test-Path -LiteralPath $cll) { Copy-Item -LiteralPath $cll -Destination (Join-Path $pkg '.bin/darkrp_next.cll') }
    # Compiled copies matching HEAD join the sources first, so the package is judged on what players would load.
    $res = Copy-CompiledResources $CompiledAssets (Join-Path $src 'Assets')
    $sandbox = Get-SandboxAssets $SboxDir
    $hostDigest = Copy-PublicGameAssets (Join-Path $src 'Assets') (Join-Path $pkg 'Assets') $sandbox
    foreach ($d in 'Localization', 'ProjectSettings') { Copy-Item -LiteralPath (Join-Path $src $d) -Destination $pkg -Recurse }
    $arrivalDigest = 'not verified'
    try { $arrivalDigest = Set-PublicLoadingArtwork $pkg; Add-Result 'package inputs' $true 'loading artwork, map overview, spawn lists, door, garage button and sky sources present' }
    catch { Add-Result 'package inputs' $false $_.Exception.Message }
    $published = Read-Json (Join-Path $pkg 'darkrp_next.sbproj')
    Add-SandboxReference $published
    [IO.File]::WriteAllText((Join-Path $pkg 'darkrp_next.sbproj'), ($published | ConvertTo-Json -Depth 64), (New-Object Text.UTF8Encoding $false))
    $own = Test-SandboxReference (Read-Json (Join-Path $src 'darkrp_next.sbproj'))
    Add-Result 'Sandbox reference' (!$own) $(if ($own) { "darkrp_next.sbproj references $ReleaseSandboxReference; only the published copy may" } else { "$ReleaseSandboxReference added to the published copy only" })
    $gaps = @(Get-CompiledGaps (Join-Path $pkg 'Assets') (Get-RequiredAssets (Join-Path $src 'Assets') (Join-Path $src 'Code') (Read-Json (Join-Path $pkg 'darkrp_next.sbproj')) $sandbox) $sandbox)
    $gaps += @($res.Stale | Where-Object { !(Test-SandboxPath $sandbox ($_ -replace ' \(.*$')) }) + @($res.Missing | Where-Object { !(Test-SandboxPath $sandbox $_) } | Where-Object { $gaps -notcontains "${_}_c" } | ForEach-Object { "${_}_c" })
    [IO.File]::WriteAllLines((Join-Path $run 'UNCOMPILED.txt'), [string[]]$gaps, (New-Object Text.UTF8Encoding $false))
    Add-Result 'compiled assets' ($gaps.Count -eq 0) $(if ($gaps.Count) { "$($gaps.Count) absent (UNCOMPILED.txt): " + (($gaps | Select-Object -First 12) -join ', ') } else { "every required asset compiled, $($res.Copied) copies matching HEAD from $CompiledAssets" })
    # Compiled files of Buildkit's tools from before the last fetch: they are there, but wrong (Tools/Sandbox/Compiled.ps1).
    . (Join-Path (Split-Path $PSScriptRoot) 'Sandbox/Compiled.ps1')
    $outdated = @(Get-OutdatedCompiled (Split-Path (Resolve-Path -LiteralPath $CompiledAssets).Path))
    Add-Result 'compiled files are current' ($outdated.Count -eq 0) $(if ($outdated.Count) { "$($outdated.Count) older than their source (open the project once in the editor): " + (($outdated | Select-Object -First 12 | ForEach-Object { $_.Path }) -join ', ') } else { 'none of the tools'' is older than its source' })
    $unpublished = @(Get-PublishGaps $src (Read-Json (Join-Path $pkg 'darkrp_next.sbproj')) | Where-Object { !(Test-SandboxPath $sandbox ($_ -split ' <- ')[0]) })
    Add-Result 'publish resources' ($unpublished.Count -eq 0) $(if ($unpublished.Count) { "$($unpublished.Count) code-named assets would not be published (Test-PublishResources.ps1): " + (($unpublished | Select-Object -First 8) -join ', ') } else { 'every code-named asset is covered' })
    $gameFiles = Get-Files $pkg
    $bad = @(Get-PackageLeaks @($gameFiles | ForEach-Object { $_.Rel }))
    $assetBytes = ($gameFiles | Where-Object { $_.Rel -like 'Assets/*' } | Measure-Object Size -Sum).Sum
    Add-Result 'game package' ($bad.Count -eq 0) $(if ($bad.Count) { 'would ship: ' + (($bad | Select-Object -First 10) -join ', ') }
        else { "$($gameFiles.Count) files, $(Format-Size (($gameFiles | Measure-Object Size -Sum).Sum)): client archive only, no server code, code or shader sources, docs or tools. Staged loading artwork SHA256 $arrivalDigest" })

    $theirs = @(Get-SandboxLeaks $pkg $sandbox $SboxDir) + @(Get-SandboxMissing (Join-Path $pkg 'Assets') $sandbox)
    Add-Result 'no Sandbox assets' ($theirs.Count -eq 0) $(if ($theirs.Count) { "$($theirs.Count) Sandbox files refused or absent: " + (($theirs | Select-Object -First 8) -join ', ') } else { 'none, by name and content' })

    # ---- Addon packages
    $addonDir = Join-Path $run 'addons'
    $issues = New-Object System.Collections.Generic.List[string]
    $notes = New-Object System.Collections.Generic.List[string]
    $owners = @{}
    foreach ($f in $gameFiles | Where-Object { $_.Rel -like 'Assets/*' }) { $owners[$f.Rel.Substring(7).ToLowerInvariant()] = $gameId }
    $addonRows = New-Object System.Collections.Generic.List[string]
    $manifests = @(Get-ChildItem -LiteralPath (Join-Path $src 'Examples/Addons'), (Join-Path $src 'Docs/Addons') -Recurse -Filter '*.sbproj' -File)
    foreach ($m in $manifests) {
        $folder = $m.Directory.FullName
        $p = Read-Json $m.FullName
        $id = "$($p.Org).$($p.Ident)"
        $rel = $m.FullName.Substring($src.Length + 1).Replace('\', '/')
        if ($p.Type -cne 'addon' -or $p.IncludeSourceFiles -ne $false) { $issues.Add("$rel is Type $($p.Type), IncludeSourceFiles $($p.IncludeSourceFiles)") }
        if ((Get-Prop $p.Metadata 'ParentPackage') -cne $gameId) { $issues.Add("$rel ParentPackage $(Get-Prop $p.Metadata 'ParentPackage'), expected $gameId") }
        if (Test-Path -LiteralPath (Join-Path $addonDir $id)) { $issues.Add("$rel duplicates package $id") }
        if (Test-Path -LiteralPath (Join-Path $folder 'Code')) { $notes.Add("$id has a Code folder: its client archive needs its own artifact check") }
        $target = Join-Path $addonDir $id
        $null = New-Item -ItemType Directory -Force $target
        Copy-Item -LiteralPath $m.FullName -Destination $target
        if (Test-Path -LiteralPath (Join-Path $folder 'Assets')) { Copy-Item -LiteralPath (Join-Path $folder 'Assets') -Destination $target -Recurse }
        $files = @(Get-Files (Join-Path $target 'Assets'))
        foreach ($r in @($p.Resources) | Where-Object { $_ }) {
            foreach ($one in ($r -split '[;\r\n]') | Where-Object { $_.Trim() }) {
                if (-not ($files | Where-Object { $_.Rel -ceq $one.Trim() })) { $issues.Add("$id Resources '$($one.Trim())' is not in its Assets") }
            }
        }
        foreach ($f in $files) {
            $key = $f.Rel.ToLowerInvariant()
            if ($owners.ContainsKey($key)) { $issues.Add("$id asset $($f.Rel) is also shipped by $($owners[$key])") } else { $owners[$key] = $id }
            if (@(Get-PackageLeaks "Assets/$($f.Rel)").Count) { $issues.Add("$id would ship private file $($f.Rel)") }
        }
        $kinds = ($files | ForEach-Object { [IO.Path]::GetExtension($_.Rel) } | Group-Object | ForEach-Object { "$($_.Count) $($_.Name)" }) -join ', '
        $addonRows.Add("| ``$id`` | ``$rel`` | $($files.Count) ($kinds) |")
    }
    Add-Result 'addon packages' ($issues.Count -eq 0) $(if ($issues.Count) { ($issues | Select-Object -First 8) -join '; ' }
        else { "$($manifests.Count) manifests: addon, no source files, parent $gameId, resources present, no shared asset paths, no server scripts" })

    # ---- Source modules (Examples/Addons/Compiled): compiled into the parent game, never a public pack
    $compiled = @(Get-ChildItem -LiteralPath (Join-Path $src 'Examples/Addons/Compiled') -Filter '*.cs' -File -ErrorAction SilentlyContinue)
    $serverModules = @($compiled | Where-Object { $_.Name -like '*.Server.cs' })
    $sharedModules = @($compiled | Where-Object { $_.Name -notlike '*.Server.cs' })

    # ---- Withheld list and report
    $withheld = @(
        "Code/ sources                -> the client gets .bin/darkrp_next.cll only; operators get Code/ in the dedicated bundle",
        "*.Server.cs and #if SERVER   -> stripped from the .cll (empty stubs); compiled only by the dedicated server",
        ".bin/*.server.cll            -> never in a Workshop item (Editor.ProjectPublisher.GoesInWorkshop)",
        "Shader sources (.shader, .slang, .hlsl) -> compiled .shader_c only. The master publisher ships any source left in the project's Assets, so the publish folder must not hold one.",
        "Assets/drn/Server/DrnBuildkit.server.csx -> dedicated input only (SHA256 $hostDigest). Lean Release excludes **/*.server.csx. Verify actual publisher preview separately.",
        "Docs/, Tools/, ServerTests/  -> repository and dedicated bundle only",
        "Examples/Addons/Compiled     -> source modules compiled into the operator's server build, not public packs",
        "Editor/, unittest/           -> editor-only, ignored by the compiler",
        ".drn-data, server data       -> never packaged; lives in the server's FileSystem.Data folder"
    )
    [IO.File]::WriteAllLines((Join-Path $run 'withheld.txt'), [string[]]$withheld, (New-Object Text.UTF8Encoding $false))
    $top = $gameFiles | Group-Object { ($_.Rel -split '/')[0] } | ForEach-Object { "| ``$($_.Name)`` | $($_.Count) | $(Format-Size (($_.Group | Measure-Object Size -Sum).Sum)) |" }
    $report = @(
        '# Packaging dry run (local only, nothing uploaded)', '',
        "Commit ``$commit``, run $((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm')) UTC by ``Tools/Release/Invoke-PackageDryRun.ps1``. Game ID ``$gameId``.", '',
        '## Checks', '', '| Check | Result | Detail |', '|---|---|---|') +
        ($results | ForEach-Object { "| $($_.Check) | $(if ($_.Ok) { 'PASS' } else { 'FAIL' }) | $($_.Detail -replace '\|', '/') |" }) + @(
        '', '## Public game package would contain', '', '| Top level | Files | Size |', '|---|---|---|') + $top + @(
        '', "Assets is an upper bound ($(Format-Size $assetBytes) of sources): ``PublishUsedAssetsOnly`` keeps only what the scenes use, and the editor adds compiled ``_c`` files at publish time.",
        '', '## Would not contain', '') + ($withheld | ForEach-Object { "- $_" }) + @(
        '', '## Example addon packages', '', '| Package | Manifest | Asset files |', '|---|---|---|') + $addonRows + @(
        '', "Source modules in ``Examples/Addons/Compiled``: $($serverModules.Count) ``*.Server.cs`` (server bundle only, stripped from any client archive) and $($sharedModules.Count) shared/client files (would ship in the game's client archive if an operator compiles them in).") +
        $(if ($notes.Count) { @('', '## Notes', '') + ($notes | ForEach-Object { "- $_" }) } else { @() }) + @(
        '', '## Not covered here', '',
        '- A real Workshop install on a second, clean Steam client: needs a published package, so it waits for a release decision.',
        '- Which assets PublishUsedAssetsOnly keeps, and the compiled asset sizes: only the editor publisher computes them.')
    [IO.File]::WriteAllLines((Join-Path $run 'REPORT.md'), [string[]]$report, (New-Object Text.UTF8Encoding $false))
    if ($Evidence) {
        $evidenceDir = Join-Path $root 'Docs/Team/evidence/platform'
        $null = New-Item -ItemType Directory -Force $evidenceDir
        [IO.File]::WriteAllLines((Join-Path $evidenceDir 'package-dryrun.md'), [string[]]$report, (New-Object Text.UTF8Encoding $false))
    }
}
finally {
    foreach ($pair in $saved.GetEnumerator()) { [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process') }
    Pop-Location
    Undo-DrnTemp $drnTemp
}
$failed = @($results | Where-Object { -not $_.Ok })
if ($failed.Count) { Write-Output "PACKAGE DRY RUN FAILED: $($failed.Count) of $($results.Count) checks (report $run\REPORT.md)"; exit 1 }
if (!$Keep) { Get-ChildItem -LiteralPath $run -Directory -Force | Remove-Item -Recurse -Force }
Write-Output "PACKAGE DRY RUN PASSED: $($results.Count) checks, nothing uploaded (report $run\REPORT.md)"
exit 0
