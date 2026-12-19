<#
.SYNOPSIS
  Runs a headless 64-player load harness against production Code/Roleplay, offline: -Lane Economy (default) or Building.

.DESCRIPTION
  Builds Tools/Ops/Load/Economy (production sources compiled with engine stand-ins, SERVER define) into
  %TEMP%\drn-ops\load-build-<commit>, then simulates -Players accounts paying, buying, picking up items, delivering,
  reconnecting and being paid salary for -Minutes simulated minutes, with one server restart halfway.
  Everything is written to a fresh folder under %TEMP%\drn-ops: never .drn-data, never the editor's data.

  -Lane Building builds Tools/Ops/Load/Building (Protection and BuildAccess sources with QA's Protection doubles) and
  simulates -Players builders spawning, pasting, physgun access checks, undo and reconnects; it writes no data folder.

  Both lanes measure DarkRP Next's own server code only. They are not a substitute for the real 64-client run.

  -Commit measures a committed tree instead of the working tree (git archive to %TEMP%\drn-ops\head-<commit>).
  -Record copies the JSON into Docs/Team/evidence/ops.

  Exit code: the harness's (0 = ran with no errors and every account reopened; 1 = errors).
#>
param(
	[ValidateSet('Economy', 'Building')][string]$Lane = 'Economy',
	[int]$Players = 64,
	[double]$Minutes = 20,
	[int]$TickRate = 50,
	[int]$Seed = 1,
	[string]$Commit,
	[switch]$NoRestart,
	[switch]$Record
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$ops = Join-Path $env:TEMP 'drn-ops'
New-Item -ItemType Directory -Force $ops | Out-Null
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
$env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

$tree = $repo
if ($Commit) {
	$sha = (git -C $repo rev-parse --short $Commit).Trim()
	# A full archive is ~850 MB; the harnesses only need the code and QA's doubles. Reuse a full export if one exists.
	$tree = Join-Path $ops "head-$sha"
	if (-not (Test-Path $tree)) { $tree = Join-Path $ops "code-$sha" }
	if (-not (Test-Path $tree)) {
		New-Item -ItemType Directory $tree | Out-Null
		$tar = Join-Path $ops "code-$sha.tar"
		git -C $repo archive -o $tar $sha Code ServerTests
		tar -xf $tar -C $tree
		Remove-Item $tar
	}
} else { $sha = (git -C $repo rev-parse --short HEAD).Trim() + '-wt' }

$proj = Join-Path $repo "Tools\Ops\Load\$Lane\Load.$Lane.csproj"
$build = Join-Path $ops "load-build-$($Lane.ToLowerInvariant())-$sha"   # one per lane and tree: a running harness keeps its DLL locked
$rp = Join-Path $tree 'Code\Roleplay'
& $dotnet build $proj -c Release -nologo -v q "-p:Rp=$rp" --artifacts-path "$build" | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Load.$Lane build failed" }
$dll = Get-ChildItem (Join-Path $build 'bin') -Recurse -Filter "Load.$Lane.dll" | Select-Object -First 1 -ExpandProperty FullName

$stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')
$name = "load-$($Lane.ToLowerInvariant())-$sha-${Players}x$Minutes-$stamp"
$data = Join-Path $ops $name
$out = "$data.json"
if ($Lane -eq 'Building') {
	& $dotnet $dll --out $out --players $Players --minutes $Minutes --tickrate $TickRate --seed $Seed
	$code = $LASTEXITCODE
} else {
	$args2 = @('--data', $data, '--out', $out, '--players', $Players, '--minutes', $Minutes, '--tickrate', $TickRate, '--seed', $Seed)
	if ($NoRestart) { $args2 += '--no-restart' }
	& $dotnet $dll @args2
	$code = $LASTEXITCODE
	& $dotnet $dll --verify --data $data
	if ($LASTEXITCODE -ne 0) { $code = 1; Write-Warning "cold reopen of the generated data failed" }
}
if (Test-Path $out) { & (Join-Path $PSScriptRoot '..\Perf\Show-DrnPerf.ps1') -Result $out }

if ($Record -and (Test-Path $out)) {
	$dest = Join-Path $repo 'Docs\Team\evidence\ops'
	Copy-Item $out (Join-Path $dest "$name.json")
	Write-Host "recorded Docs/Team/evidence/ops/$name.json"
}
if ($Lane -eq 'Economy') { Write-Host "data: $data" }
exit $code
