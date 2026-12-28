<#
.SYNOPSIS
  Runs a headless 64-player load harness against production Code/Roleplay, offline: -Lane Economy (default) or Building.

.DESCRIPTION
  Builds Tools/Ops/Load/Economy (production sources compiled with engine stand-ins, SERVER define) into
  .data_drn\build\ops\load-<lane>, then simulates -Players accounts paying, buying, picking up items, delivering,
  reconnecting and being paid salary for -Minutes simulated minutes, with one server restart halfway.
  Everything is written under .data_drn (runs\ops\load): never .drn-data, never the editor's data. The exported tree and
  the Economy data folder are deleted when the run ends; -KeepData keeps the data (Test-CrashCuts.ps1 needs it).

  -Lane Building builds Tools/Ops/Load/Building (Protection and BuildAccess sources with QA's Protection doubles) and
  simulates -Players builders spawning, pasting, physgun access checks, undo and reconnects; it writes no data folder.

  Both lanes measure DarkRP Next's own server code only. They are not a substitute for the real 64-client run.

  -Commit measures a committed tree instead of the working tree (git archive to .data_drn\tmp\ops\load-src).
  -TraceTicks (Economy) adds tickTrace to the JSON: the worst tick and each over-budget one, with its GC pause.
  -Record copies the JSON into Docs/Team/evidence/ops.

  Exit code: 0 = ran with no errors, every account reopened, every budget measured and met; otherwise not 0.
  -NoRestart leaves the restart time unmeasured, so such a run fails that row.
#>
param(
	[ValidateSet('Economy', 'Building')][string]$Lane = 'Economy',
	[int]$Players = 64,
	[double]$Minutes = 20,
	[int]$TickRate = 50,
	[int]$Seed = 1,
	[string]$Commit,
	[switch]$NoRestart,
	[switch]$TraceTicks,
	[switch]$Record,
	[switch]$KeepData
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out_ = Join-Path $repo '.data_drn\runs\ops\load'
$src = Join-Path $repo '.data_drn\tmp\ops\load-src'
New-Item -ItemType Directory -Force $out_ | Out-Null
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
$env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

$tree = $repo
if ($Commit) {
	$sha = (git -C $repo rev-parse --short $Commit).Trim()
	# The harnesses only need the code and QA's doubles. -m stamps the files now, so a reused build folder rebuilds them.
	$tree = $src
	if (Test-Path $tree) { Remove-Item -Recurse -Force $tree }
	New-Item -ItemType Directory -Force $tree | Out-Null
	$tar = "$tree.tar"
	git -C $repo archive -o $tar $sha Code ServerTests
	& "$env:SystemRoot\System32\tar.exe" -xmf $tar -C $tree
	if ($LASTEXITCODE -ne 0) { Remove-Item -Recurse -Force $tree; throw 'extracting the commit failed' }
	& (Join-Path $PSScriptRoot '../../Sandbox/Copy-Module.ps1') -Target $tree -Commit $sha
	Remove-Item $tar
} else { $sha = (git -C $repo rev-parse --short HEAD).Trim() + '-wt' }

$proj = Join-Path $repo "Tools\Ops\Load\$Lane\Load.$Lane.csproj"
$build = Join-Path $repo ".data_drn\build\ops\load-$($Lane.ToLowerInvariant())"   # one per lane: a running harness keeps its DLL locked
$rp = Join-Path $tree 'Code\Roleplay'
& $dotnet build $proj -c Release -nologo -v q "-p:Rp=$rp" --artifacts-path "$build" | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Load.$Lane build failed" }
$dll = Get-ChildItem (Join-Path $build 'bin') -Recurse -Filter "Load.$Lane.dll" | Select-Object -First 1 -ExpandProperty FullName

$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')
$name = "load-$($Lane.ToLowerInvariant())-$sha-${Players}x$Minutes-$stamp"
$data = Join-Path $out_ "data-$($Lane.ToLowerInvariant())"
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
$out = Join-Path $out_ "$name.json"
if ($Lane -eq 'Building') {
	& $dotnet $dll --out $out --players $Players --minutes $Minutes --tickrate $TickRate --seed $Seed
	$code = $LASTEXITCODE
} else {
	$args2 = @('--data', $data, '--out', $out, '--players', $Players, '--minutes', $Minutes, '--tickrate', $TickRate, '--seed', $Seed)
	if ($NoRestart) { $args2 += '--no-restart' }
	if ($TraceTicks) { $args2 += '--trace-ticks' }
	& $dotnet $dll @args2
	$code = $LASTEXITCODE
	& $dotnet $dll --verify --data $data
	if ($LASTEXITCODE -ne 0) { $code = 1; Write-Warning "cold reopen of the generated data failed" }
}
if (Test-Path $out) {
	& (Join-Path $PSScriptRoot '..\Perf\Show-DrnPerf.ps1') -Result $out
	if ($LASTEXITCODE -ne 0 -and $code -eq 0) { $code = 1 }
} else {
	Write-Warning 'the harness wrote no result, so nothing was measured'
	if ($code -eq 0) { $code = 1 }
}

if ($Record -and (Test-Path $out)) {
	$dest = Join-Path $repo 'Docs\Team\evidence\ops'
	Copy-Item $out (Join-Path $dest "$name.json")
	Write-Host "recorded Docs/Team/evidence/ops/$name.json"
}
# The exported tree is large; the data is only wanted by a later crash-cut or backup test.
if (Test-Path $src) { Remove-Item -Recurse -Force $src }
if ($Lane -eq 'Economy') {
	if ($KeepData) { Write-Host "data: $data" }
	elseif (Test-Path $data) { Remove-Item -Recurse -Force $data }
}
exit $code
