# Use the same live addon asset roots as Buildkit Play. No Workshop copies or tests.
[CmdletBinding()]
param([string] $Buildkit, [switch] $Check)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$Buildkit) { $Buildkit = Join-Path (Split-Path -Parent $root) 'buildkit' }
$Buildkit = (Resolve-Path -LiteralPath $Buildkit).Path
$assets = Join-Path $root 'Assets'
$links = [ordered]@{}
foreach ($id in 'access','align','blueprint','circuit','safeguard','stack') {
    $project = Get-Content -LiteralPath "$Buildkit/$id/$id.sbproj" -Raw | ConvertFrom-Json
    if ($project.Type -ne 'addon' -or $project.Ident -ne $id -or $project.Metadata.ParentPackage -ne 'facepunch.sandbox') {
        throw "Unexpected Buildkit project $id"
    }
    $links[$id] = "$id/Assets/$id"
}
$links['entity/circuit'] = 'circuit/Assets/entity/circuit'
foreach ($name in $links.Keys) {
    $target = (Resolve-Path -LiteralPath (Join-Path $Buildkit $links[$name])).Path
    $path = Join-Path $assets $name
    $item = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    if ($item) {
        if ($item.LinkType -ne 'Junction' -or [IO.Path]::GetFullPath([string]@($item.Target)[0]) -ne $target) {
            throw "Refusing to replace $path. Expected a junction to $target"
        }
    } elseif ($Check) { throw "Missing link $path" }
}
foreach ($name in $links.Keys) {
    $path = Join-Path $assets $name
    if (!(Test-Path -LiteralPath $path)) {
        if ($Check) { throw "Missing link $path" }
        New-Item -ItemType Directory -Force (Split-Path -Parent $path) | Out-Null
        New-Item -ItemType Junction -Path $path -Target (Join-Path $Buildkit $links[$name]) | Out-Null
    }
    if ($name -eq 'entity/circuit') {
        $count = @(Get-ChildItem -LiteralPath $path -File -Recurse -Filter '*.prefab').Count
        if (!$count) { throw 'Missing Circuit entity prefabs' }
        Write-Output "$name - $count prefabs"
    } else {
        $count = @(Get-ChildItem -LiteralPath $path -File -Recurse -Filter '*.csx').Count
        if (!$count) { throw "Missing scripts for $name" }
        Write-Output "$name - $count development scripts"
    }
}
