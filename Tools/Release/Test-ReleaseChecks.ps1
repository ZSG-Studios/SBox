<#
.SYNOPSIS
    Offline fixtures for the release checks. Launches nothing, builds nothing, uploads nothing.
.DESCRIPTION
    Synthetic trees under .data_drn\test\platform\checks prove that the rules the packaging scripts share
    (ReleaseRules.ps1, CompiledResources.ps1) fail when a required compiled asset is absent, empty or stale, when server
    code or shader source reaches a public package, and when a script is pointed at the Steam engine.
    -CompiledRoot <project>: also runs New-ReleaseOverlay.ps1 on a full compiled project copy (read-only) with a
    mock publisher preview, for both channels, and checks that each omission and each leak is rejected.
    Exit code 0 when every fixture behaves as expected, 1 otherwise.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-ReleaseChecks.ps1
#>
param([string]$CompiledRoot, [string]$LeanProject)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseRules.ps1')
. (Join-Path $PSScriptRoot 'SandboxAssets.ps1')
. (Join-Path $PSScriptRoot 'CompiledResources.ps1')
. (Join-Path (Split-Path $PSScriptRoot) 'DataRoot.ps1')
$work = Get-DrnData test 'platform\checks'
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
$work = (New-Item -ItemType Directory -Force $work).FullName
$script:passed = 0; $script:failures = 0
function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    if ($Ok) { $script:passed++ } else { $script:failures++; Write-Output "[release-checks] FAIL $Name $Detail" }
}
function Rejects([string]$Name, [scriptblock]$Do, [string]$Pattern) {
    $m = ''; try { $null = & $Do } catch { $m = $_.Exception.Message }
    Check $Name ($m -match $Pattern) "expected /$Pattern/, got '$m'"
}
function Put([string]$Root, [string]$Rel, $Content) {
    $f = Join-Path $Root $Rel; $null = [IO.Directory]::CreateDirectory((Split-Path $f))
    if ($Content -isnot [string]) { [IO.File]::WriteAllBytes($f, [byte[]]$Content) } else { [IO.File]::WriteAllText($f, $Content) }
}
# Smallest resource with a RERL block naming $Refs, laid out as Get-ExternalReferences reads it.
function New-Resource([string[]]$Refs) {
    $text = [Text.Encoding]::ASCII.GetBytes(($Refs -join "`0") + "`0")
    $head = [BitConverter]::GetBytes(28 + $text.Length) + [byte[]](12,0,1,0) + [BitConverter]::GetBytes(8) + [BitConverter]::GetBytes(1) +
        [Text.Encoding]::ASCII.GetBytes('RERL') + [BitConverter]::GetBytes(8) + [BitConverter]::GetBytes($text.Length)
    return [byte[]]($head + $text)
}
foreach ($f in Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.ps1') {
    $err = $null; $null = [Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$err)
    Check "$($f.Name) parses" (!$err.Count) "$err"
}

# ---- Engine
$saved = $env:FACEPUNCH_ENGINE
try {
    $steam = 'C:/Program Files (x86)/Steam/steamapps/common/sbox'
    $env:FACEPUNCH_ENGINE = $steam
    Check 'Steam in FACEPUNCH_ENGINE is ignored' ((Resolve-ReleaseEngine '') -notmatch 'steamapps')
    Rejects 'explicit Steam engine' { Resolve-ReleaseEngine $steam } '^Refusing the Steam engine'
    Rejects 'explicit Steam engine, backslashes' { Resolve-ReleaseEngine $steam.Replace('/', '\') } '^Refusing the Steam engine'
    Rejects 'missing engine' { Resolve-ReleaseEngine "$work/none" } 'engine not found'
} finally { $env:FACEPUNCH_ENGINE = $saved }
foreach ($name in 'Invoke-PackageDryRun', 'Test-ClientArtifact', 'Test-DedicatedBundle', 'Start-LocalServer', 'Start-LocalClient') {
    $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$name.ps1"))
    Check "$name resolves the engine through ReleaseRules" ($text.Contains('$SboxDir = Resolve-ReleaseEngine $SboxDir') -and $text -notmatch 'steamapps')
}

# ---- Leaks
$private = 'Assets/shaders/drn_glass.shader', 'shaders/x.SHADER', 'Assets/x.shader.meta', 'Assets/a/b.slang', 'Assets/a/b.slangh', 'Assets/a/b.hlsl', 'Assets/a/b.fxc',
    'Assets/drn/Server/DrnBuildkit.server.csx', 'drn/server/drnbuildkit.server.csx.meta', '.bin/package.x.server.cll', 'Code/A.cs', 'code/Roleplay/X.Server.cs',
    'Assets/Foo.razor', 'Tools/a.ps1', 'Docs/a.md', '.drn-data/x.json', '\Code\A.cs'
foreach ($p in $private) { Check "leak $p" (@(Get-PackageLeaks $p).Count -eq 1) }
foreach ($p in '.bin/darkrp_next.cll', 'Assets/shaders/drn_glass.shader_c', 'Assets/drn/Shared/DrnBuildkitTags.csx', 'Localization/en/a.json', 'Assets/materials/a.vmat_c') { Check "allowed $p" (!@(Get-PackageLeaks $p).Count) }

# ---- Public copy
$src = "$work/src"
Put $src 'drn/Server/DrnBuildkit.server.csx' 'host'
foreach ($s in 'shaders/one', 'shaders/vertex_tint', 'weapons/two') { Put $src "$s.shader" 'src'; Put $src "$s.shader.meta" '{}'; Put $src "$s.shader_c" 'SLGCx' }
Put $src 'a.vmat' 'm'
$null = Copy-PublicGameAssets $src "$work/public"
$rel = @(Get-Files "$work/public" | ForEach-Object { $_.Rel })
# Our own compiled shaders must ship: the publisher would ship their sources, so those stay out, and players get no other copy.
Check 'public copy has no leak and keeps compiled shaders' (!@(Get-PackageLeaks $rel).Count -and $rel.Count -eq 4 -and $rel -ccontains 'shaders/vertex_tint.shader_c') ($rel -join ', ')
Put $src 'drn/Server/Other.server.csx' 'host'
Rejects 'unreviewed host script' { Copy-PublicGameAssets $src "$work/public2" } '^Expected only'

# ---- Sandbox's own files
$eng = "$work/engine"; $lockFile = "$work/sandbox.lock"; $pack = "$work/pack/Assets"
$long = 'x' * 300
Put $eng 'addons/sandbox/Assets/clothing/vest.vmdl_c' "vest$long"; Put $eng 'core/materials/same.vmat_c' "same$long"; Put $eng 'addons/sandbox/Assets/materials/same.vmat_c' "same$long"
Put "$work/hash" 'horn.wav' "horn$long"
[IO.File]::WriteAllText($lockFile, "# commit test`n$(Get-SandboxHash "$work/hash/horn.wav")  Assets/sounds/horn.wav`n$('0' * 64)  Assets/weapons/gun.vmat`n$('1' * 64)  Assets/weapons/gun_color.png`n$('2' * 64)  Code/GameLoop/A.cs`n")
$sb = Get-SandboxAssets $eng $lockFile "$work/none.txt"
Put $pack 'models/drn/atm.vmdl_c' "atm$long"; Put $pack 'sounds/drn/click.vsnd_c' "click$long"; Put $pack 'models/drn/atm_png_0123abcd.generated.vtex_c' "tex$long"
Check 'clean package has no Sandbox file' (!@(Get-SandboxLeaks "$work/pack" $sb $eng).Count) (@(Get-SandboxLeaks "$work/pack" $sb $eng) -join ', ')
Put $pack 'materials/same.vmat_c' "same$long"
Check 'a file the engine base also has is fine' (!@(Get-SandboxLeaks "$work/pack" $sb $eng).Count)
[IO.File]::Delete("$pack/materials/same.vmat_c")
foreach ($x in 'sounds/horn.wav', 'sounds/horn.vsnd_c', 'Sounds/Horn.wav.meta', 'weapons/gun.vmat_c', 'weapons/gun_color_png_0123abcd.generated.vtex_c', 'weapons/gun_vmat_g_tcolor_0123abcd.generated.vtex_c',
    'clothing/vest.vmdl_c', 'sounds/damage_taken_fall.wav') {
    Put $pack $x "changed$long"; $hit = @(Get-SandboxLeaks "$work/pack" $sb $eng); Check "refuses $x by name" ($hit.Count -eq 1 -and $hit[0] -match '\(name\)$') ($hit -join ', '); [IO.File]::Delete("$pack/$x")
}
Put $pack 'sounds/drn/ours.wav' "horn$long"; Put $pack 'models/drn/ours.vmdl_c' "vest$long"
$hit = @(Get-SandboxLeaks "$work/pack" $sb $eng); Check 'refuses renamed copies by content' ($hit.Count -eq 2 -and !($hit -notmatch 'same content as')) ($hit -join ', ')
[IO.File]::Delete("$pack/sounds/drn/ours.wav"); [IO.File]::Delete("$pack/models/drn/ours.vmdl_c")
Put $pack 'models/drn/ours_vmat_g_tambientocclusion_75fa4148.generated.vtex_c' "vest$long"
Check 'the compiler default texture is fine' (!@(Get-SandboxLeaks "$work/pack" $sb $eng).Count)
Rejects 'a lock without assets' { [IO.File]::WriteAllText("$work/empty.lock", "# commit x`n"); Get-SandboxAssets $eng "$work/empty.lock" "$work/none.txt" } '^No Sandbox assets'
Rejects 'removal outside a stage' { Remove-SandboxAssets $env:SystemRoot $sb } '^Refusing to remove'
$srcSb = "$work/srcsb"; Put $srcSb 'drn/Server/DrnBuildkit.server.csx' 'host'; Put $srcSb 'sounds/horn.vsnd_c' 'h'; Put $srcSb 'a.vmat_c' 'm'
$null = Copy-PublicGameAssets $srcSb "$work/publicsb" $sb
Check 'public copy leaves Sandbox files out' ((@(Get-Files "$work/publicsb" | ForEach-Object { $_.Rel }) -join ',') -eq 'a.vmat_c')
$p2 = '{"Resources":"clothing/*.vmdl\nmodels/none/*.vmdl"}' | ConvertFrom-Json; $null = [IO.Directory]::CreateDirectory("$work/nocode")
Check 'a rule naming only Sandbox files is no gap' ((@(Get-RequiredAssets "$work/pack/Assets" "$work/nocode" $p2 $sb) -match 'none|clothing') -join ',' -eq 'models/none/*.vmdl')

# The reviewed list: exactly these files pass, everything else of Sandbox is still refused.
$allowFile = "$work/allowed.txt"; $some = "$work/some/Assets"
[IO.File]::WriteAllText($allowFile, "# reviewed`nsounds/horn.vsnd_c`nclothing/Vest.vmdl_c`n")
$few = Get-SandboxAssets $eng $lockFile $allowFile
Put $some 'sounds/horn.vsnd_c' "horn$long"; Put $some 'clothing/vest.vmdl_c' "vest$long"
Check 'reviewed files pass' (!@(Get-SandboxLeaks "$work/some" $few $eng).Count -and !@(Get-SandboxMissing $some $few).Count) (@(Get-SandboxLeaks "$work/some" $few $eng) -join ', ')
Check 'the same files are refused without the list' (@(Get-SandboxLeaks "$work/some" $sb $eng).Count -eq 2)
Put $some 'sounds/horn.wav' "horn$long"; Put $some 'weapons/gun.vmat_c' "gun$long"; Put $some 'models/drn/copy.vmdl_c' "vest$long"
$hit = @(Get-SandboxLeaks "$work/some" $few $eng); Check 'a source, another file and a renamed copy are still refused' ($hit.Count -eq 3) ($hit -join ', ')
Check 'stage keeps the reviewed files' ((Remove-SandboxAssets $some $few) -eq 2 -and (Test-Path "$some/sounds/horn.vsnd_c") -and (Test-Path "$some/clothing/vest.vmdl_c"))
Put "$work/fetch/Assets" 'sounds/horn.wav' "horn$long"; Put "$work/fetch/Assets" 'sounds/horn.vsnd_c' "horn$long"; Put "$work/fetch/Assets" 'models/drn/atm.vmdl_c' "atm$long"
$null = Remove-SandboxAssets "$work/fetch/Assets" $sb "$work/fetch/SANDBOX-FILES.txt"
Check 'the bundle list names what a server fetches' ((@([IO.File]::ReadAllLines("$work/fetch/SANDBOX-FILES.txt") | Where-Object { $_[0] -ne '#' }) -join ',') -ceq 'sounds/horn.vsnd_c' -and (Test-Path "$work/fetch/Assets/models/drn/atm.vmdl_c"))
[IO.File]::Delete("$some/sounds/horn.vsnd_c"); Check 'an absent reviewed file is reported' (@(Get-SandboxMissing $some $few).Count -eq 1)
foreach ($x in 'sounds/*', 'models/drn/atm.vmdl_c') { [IO.File]::WriteAllText($allowFile, $x); Rejects "reviewed list with $x" { Get-SandboxAssets $eng $lockFile $allowFile } 'may only name single Sandbox files' }

# A compiled Sandbox shader comes with s&box: left out of the public copy, refused by name, and on a server's fetch list.
$shLock = "$work/shader.lock"; [IO.File]::WriteAllText($shLock, "# commit test`n$('3' * 64)  Assets/shaders/theirs.shader`n")
$shSb = Get-SandboxAssets $eng $shLock "$work/none.txt"
$shSrc = "$work/shsrc"; Put $shSrc 'drn/Server/DrnBuildkit.server.csx' 'host'
foreach ($s in 'shaders/theirs', 'shaders/drn_ours') { Put $shSrc "$s.shader" 'src'; Put $shSrc "$s.shader_c" 'SLGCx' }
$null = Copy-PublicGameAssets $shSrc "$work/shpublic" $shSb
Check 'public copy leaves a Sandbox shader out and keeps ours' ((@(Get-Files "$work/shpublic" | ForEach-Object { $_.Rel }) -join ',') -eq 'shaders/drn_ours.shader_c')
Put "$work/shpack/Assets" 'shaders/theirs.shader_c' 'SLGCx'
Check 'refuses a compiled Sandbox shader' (@(Get-SandboxLeaks "$work/shpack" $shSb $eng).Count -eq 1)
Put "$work/shfetch/Assets" 'shaders/theirs.shader' 'src'
$null = Remove-SandboxAssets "$work/shfetch/Assets" $shSb "$work/shfetch/SANDBOX-FILES.txt"
Check 'the bundle list names a shader that was not compiled' (@([IO.File]::ReadAllLines("$work/shfetch/SANDBOX-FILES.txt")) -ccontains 'shaders/theirs.shader_c')

[IO.File]::WriteAllText("$work/shfetch/list.txt", "# x`nshaders/theirs.shader_c`nshaders/absent.shader_c`n")
Put "$work/built" 'shaders/theirs.shader_c' 'SLGCx'
Write-SandboxHashes "$work/shfetch/list.txt" "$work/built" "$work/shfetch/hashes.txt"
Check 'the bundle holds the hash of each listed file it was built with' ((@([IO.File]::ReadAllLines("$work/shfetch/hashes.txt") | Where-Object { $_[0] -ne '#' }) -join ',') -ceq "$(Get-SandboxHash "$work/built/shaders/theirs.shader_c")  shaders/theirs.shader_c")
# Sandbox's pictures are named for sending in the bundle's project file only (Test-DedicatedBundle.ps1).
$packageRules = ([IO.File]::ReadAllText((Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'darkrp_next.sbproj')) | ConvertFrom-Json).Resources -split '\r?\n'
Check 'the package project file names no Sandbox pictures' (!@($packageRules | Where-Object { $_ -match '^ui/(hud/|weapons/(melee/)?)?\*\.png$' }).Count)

$repoProject = [IO.File]::ReadAllText((Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'darkrp_next.sbproj')) | ConvertFrom-Json
Check 'darkrp_next.sbproj does not reference Sandbox' (!(Test-SandboxReference $repoProject))
$copy = '{"PackageReferences":["danduw.simplecars","facepunch.sandbox"]}' | ConvertFrom-Json; Add-SandboxReference $copy
Check 'the published copy references Sandbox once and keeps the others' ((@($copy.PackageReferences) -join ',') -ceq 'danduw.simplecars,facepunch.sandbox')

# The last check before an upload (Test-PublishProject.ps1): it passes the right project and refuses each wrong one.
$up = "$work/upload"; Put "$up/Assets" 'models/drn/atm.vmdl_c' ('atm' + $long)
foreach ($case in @(@('passes', 'zsg', (@($repoProject.PackageReferences) + 'facepunch.sandbox'), 0), @('refuses no reference', 'zsg', @($repoProject.PackageReferences), 1), @('refuses the local project', 'local', (@($repoProject.PackageReferences) + 'facepunch.sandbox'), 1))) {
    $o = [pscustomobject]@{ Org = $case[1]; Ident = 'darkrp_next_dev'; IncludeSourceFiles = $false; PackageReferences = @($case[2]); Metadata = @{ WorkshopId = 3860518432L } }
    [IO.File]::WriteAllText("$up/darkrp_next_dev.sbproj", ($o | ConvertTo-Json -Depth 8))
    $said = @(powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Test-PublishProject.ps1') -Project "$up/darkrp_next_dev.sbproj" -Channel DEV)
    Check "publish project check $($case[0])" ($LASTEXITCODE -eq $case[3]) ($said -join '; ')
}

# Git itself: nothing compiled from a Sandbox source may be committed.
$real = Get-SandboxAssets
$repoRoot = Split-Path (Split-Path $PSScriptRoot)
$in = @(git -C $repoRoot -c core.quotePath=false ls-files -- '*_c' '*_d' | Where-Object { Test-SandboxPath $real $_ })
if ($LASTEXITCODE) { throw 'git ls-files failed' }
Check 'no compiled Sandbox file is tracked' (!$in.Count) ($in -join ', ')

# ---- Required compiled assets
$a = "$work/game/Assets"; $code = "$work/game/Code"
$project = '{"Metadata":{"StartupScene":"scenes/minimal.scene"},"Resources":"sounds/drn/downtown/glass_*.sound\nentities/button/basic.prefab\n!**/*.server.csx"}' | ConvertFrom-Json
Put $code 'X.cs' 'Material.Load( "materials/drn/sky/downtown_sky.vmat" ); Load( "materials/dev/engine_only.vmat" );'
Put $a 'spawnlists/drn/decor.spawn' '{}'
Put $a 'spawnlists/sandbox/steel_structures.spawn' '{"Items":[{"Ident":"prop:models/construction/steel-structures/beam.vmdl"}]}'
Put $a 'sounds/drn/downtown/glass_heavy.sound' '{"Sounds":["sounds/drn/downtown/glass_heavy.vsnd"]}'
$texture = 'materials/drn/door/steel_normal_png_c9641d53.generated.vtex'
$required = Get-RequiredAssets $a $code $project
foreach ($x in $ReleaseSpawnLists + $ReleaseDoorMaterials + @('models/construction/steel-structures/beam.vmdl', 'materials/drn/sky/downtown_sky.vmat', 'scenes/minimal.scene', 'entities/button/basic.prefab', 'sounds/drn/downtown/glass_heavy.sound')) { Check "requires $x" ($required -ccontains $x) }
Check 'engine materials are not required' ($required -cnotcontains 'materials/dev/engine_only.vmat')
$required += 'shaders/vertex_tint.shader'
foreach ($r in $required) { Put $a "${r}_c" $(if ($r -like '*.vmat') { , (New-Resource 'shaders/standard.shader', $texture) } elseif ($r -like '*.shader') { 'SLGCx' } else { 'x' }) }
Put $a "${texture}_c" 'x'; Put $a 'sounds/drn/downtown/glass_heavy.vsnd_c' 'x'
Check 'complete tree has no gap' (!@(Get-CompiledGaps $a $required).Count) (@(Get-CompiledGaps $a $required) -join ', ')
foreach ($r in $required) {
    $f = Join-Path $a "${r}_c"; $keep = [IO.File]::ReadAllBytes($f)
    Remove-Item -LiteralPath $f; Check "absent ${r}_c is a gap" (@(Get-CompiledGaps $a $required) -ccontains "${r}_c")
    [IO.File]::WriteAllBytes($f, [byte[]]@()); Check "empty ${r}_c is a gap" (@(Get-CompiledGaps $a $required) -ccontains "${r}_c")
    [IO.File]::WriteAllBytes($f, $keep)
}
foreach ($child in "${texture}_c", 'sounds/drn/downtown/glass_heavy.vsnd_c') {
    Remove-Item -LiteralPath (Join-Path $a $child); Check "absent $child is a gap" (@(Get-CompiledGaps $a $required | Where-Object { $_.StartsWith($child) }).Count -gt 0); Put $a $child 'x'
}
Put $a 'shaders/vertex_tint.shader_c' 'old!!'; Check 'non-master shader compile is a gap' (@(Get-CompiledGaps $a $required) -match 'not a master').Count
$project.Resources = "sounds/drn/*.sound`n!sounds/drn/off/"; Put $a 'sounds/drn/off/x.sound' '{"Sounds":[]}'; $r = Get-RequiredAssets $a $code $project
Check 'a rule crosses folders and a later exclude counts' ($r -ccontains 'sounds/drn/downtown/glass_heavy.sound' -and $r -cnotcontains 'sounds/drn/off/x.sound' -and !($r -match '\*'))
$project.Resources = 'models/none/*.vmdl'; Check 'Resources rule matching nothing is a gap' (@(Get-CompiledGaps $a (Get-RequiredAssets $a $code $project)) -match 'matches nothing').Count

# ---- Code-named assets the publisher would leave out
$p = "$work/publish"
Put "$p/Code" 'X.cs' 'Load( "models/drn/a.vmdl" ); Load( "materials/drn/walled.vmat" ); Load( "prefabs/drn/used.prefab" ); Load( "materials/engine_only.vmat" );'
Put "$p/Assets" 'scenes/minimal.scene' '{"Prefab":"prefabs/drn/used.prefab"}'
foreach ($n in 'models/drn/a.vmdl', 'materials/drn/walled.vmat', 'prefabs/drn/used.prefab') { Put "$p/Assets" $n '{}' }
$publish = '{"PublishUsedAssetsOnly":true,"Metadata":{"StartupScene":"scenes/minimal.scene"},"Resources":""}' | ConvertFrom-Json
$g = @(Get-PublishGaps $p $publish)
Check 'code-named assets with no rule are gaps' ($g.Count -eq 2 -and $g[0] -like 'materials/drn/walled.vmat <- Code/X.cs' -and $g[1] -like 'models/drn/a.vmdl *') ($g -join ', ')
$publish.Resources = "models/*.vmdl`nmaterials/drn/"
Check 'rules crossing folders close the gaps' (!@(Get-PublishGaps $p $publish).Count)
$publish.Resources = "models/*.vmdl`nmaterials/drn/`n!materials/drn/walled.vmat"
Check 'a later exclude reopens the gap' (@(Get-PublishGaps $p $publish).Count -eq 1)

# ---- Copying compiled resources
$from = "$work/from"; $to = "$work/to"
foreach ($n in 'ok.vmat', 'stale.vmat', 'zero.sound', 'list.spawn') { Put $from $n 'one'; Put $to $n 'one' }
Put $to 'stale.vmat' 'two'; Put $from 'ok.vmat_c' 'x'; Put $from 'stale.vmat_c' 'x'; Put $from 'zero.sound_c' ''
Put $from 'child.generated.vtex_c' 'x'; Put $from 'new.sound' 'n'; Put $from 'new.sound_c' 'x'; Put $from 'new.wav' 'n'; Put $from 'new.vsnd_c' 'x'
$r = Copy-CompiledResources $from $to
Check 'matching and child compiles copied, no other' ((@(Get-Files $to | Where-Object { $_.Rel -like '*_c' } | ForEach-Object { $_.Rel } | Sort-Object) -join ',') -ceq 'child.generated.vtex_c,ok.vmat_c')
Check 'stale, empty and unseen types reported' ((@($r.Missing | Sort-Object) -join ',') -ceq 'list.spawn,stale.vmat,zero.sound' -and $r.Stale.Count -eq 1) ($r.Missing -join ',')
$r = Copy-CompiledResources "$work/none" "$work/to"
Check 'missing compile folder reports the spawn list' ($r.Missing -contains 'list.spawn')
# Every asset type the game declares must be named in CompiledResources.ps1: with nothing of that type compiled yet, its
# missing _c would otherwise not be reported.
$repoRoot = Split-Path (Split-Path $PSScriptRoot)
$declared = @(Get-ChildItem "$repoRoot/Code" -Recurse -File -Filter '*.cs' | Select-String -Pattern 'AssetType\([^\]]*Extension = "([a-z0-9]+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Sort-Object -Unique)
$bare = "$work/bare"; foreach ($x in $declared) { Put $bare "one.$x" 'one' }
$r = Copy-CompiledResources "$work/none" $bare
Check "all $($declared.Count) declared asset types are known as compiled" ($declared.Count -gt 0 -and $r.Missing.Count -eq $declared.Count) (@($declared | Where-Object { $r.Missing -notcontains "one.$_" }) -join ',')

# A published build compiles *.Server.cs on the server only, so client code in one (#if !SERVER) exists on neither side
# (DrnObjective.Server.cs, 2026-12-23).
$clientInServer = @(Get-ChildItem "$repoRoot/Code" -Recurse -File -Filter '*.Server.cs' | Select-String -Pattern '^\s*#(el)?if\b.*!\s*SERVER\b' | ForEach-Object { $_.Path } | Sort-Object -Unique)
Check 'no client-only block in a *.Server.cs file' (!$clientInServer.Count) ($clientInServer -join ', ')

# ---- Overlay on a real compiled project copy
if ($CompiledRoot) {
    $overlay = Join-Path $PSScriptRoot 'New-ReleaseOverlay.ps1'
    $assets = (Resolve-Path -LiteralPath "$CompiledRoot/Assets").Path
    $theirs = Get-SandboxAssets
    $required = Get-RequiredAssets $assets "$CompiledRoot/Code" ([IO.File]::ReadAllText("$CompiledRoot/darkrp_next.sbproj") | ConvertFrom-Json) $theirs
    $gaps = @(Get-CompiledGaps $assets $required $theirs)
    Check "compiled project covers all $($required.Count) required assets" (!$gaps.Count) ($gaps -join ', ')
    foreach ($channel in 'Release', 'DEV') {
        $p = [IO.File]::ReadAllText($LeanProject) | ConvertFrom-Json
        if ($channel -eq 'DEV') { $p.Ident = 'darkrp_next_dev'; $p.Metadata.WorkshopId = 3860518432L } else { $p.Ident = 'darkrp_next'; $p.Metadata.WorkshopId = 3860524690L }
        $leanFile = "$work/$channel.sbproj"; [IO.File]::WriteAllText($leanFile, ($p | ConvertTo-Json -Depth 64))
        $common = @{ FrozenRoot = $CompiledRoot; CompiledAssets = $assets; LeanProject = $leanFile; Channel = $channel }
        $line = & $overlay @common -Output "$work/overlay-$channel" -WarningAction SilentlyContinue | Select-Object -Last 1
        Write-Output "[release-checks] $line"
        $files = @(Get-Files "$work/overlay-$channel/Assets" | ForEach-Object { $_.Rel })
        Check "$channel overlay holds no leak" (!@(Get-PackageLeaks $files).Count)
        foreach ($x in $ReleaseSpawnLists + $ReleaseDoorMaterials | Where-Object { !(Test-SandboxPath $theirs $_) }) { Check "$channel overlay holds ${x}_c" ($files -ccontains "${x}_c") }
        Check "$channel overlay holds no Sandbox file" (!@($files | Where-Object { Test-SandboxPath $theirs $_ }).Count)
        $mock = @($files | ForEach-Object { $_.ToLowerInvariant() })
        $preview = "$work/preview-$channel.txt"
        $mock | Set-Content $preview
        $null = & $overlay @common -Output "$work/verified-$channel" -PreviewFiles $preview
        Check "$channel complete preview accepted" (Test-Path "$work/verified-$channel")
        if ($channel -eq 'DEV') { continue }   # the preview rules are the same code for both channels
        foreach ($x in 'spawnlists/drn/decor.spawn_c', 'materials/drn/door/roller_steel.vmat_c', 'materials/drn/door/jamb_steel.vmat_c', 'sounds/drn/downtown/glass_mesh.sound_c') {
            $mock -cne $x | Set-Content $preview
            Rejects "$channel preview without $x" { & $overlay @common -Output "$work/no" -PreviewFiles $preview } "^Preview missing $([regex]::Escape($x))"
        }
        $mock + 'shaders/vertex_tint.shader_c' | Set-Content $preview
        Rejects "$channel preview with a Sandbox file" { & $overlay @common -Output "$work/no" -PreviewFiles $preview } 'contains Sandbox files'
        foreach ($x in 'shaders/drn_glass.shader', '.bin/package.zsg.darkrp_next.server.cll', 'drn/server/drnbuildkit.server.csx') {
            $mock + $x | Set-Content $preview
            Rejects "$channel preview with $x" { & $overlay @common -Output "$work/no" -PreviewFiles $preview } 'server code or shader source'
        }
    }
}
Write-Output "[release-checks] $passed passed, $failures failed (fixtures: $work)"
if ($failures) { Write-Output 'RELEASE CHECKS FAILED'; exit 1 }
Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
Write-Output 'RELEASE CHECKS PASSED'
exit 0
