# Static integration checks. The isolated C# harness exercises the predicates separately.
$ErrorActionPreference = 'Stop'
function Assert-CallOrder([string]$File, [string[]]$Steps) {
    $source = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot "../../Code/$File")
    $offset = 0
    foreach ($step in $Steps) {
        $index = $source.IndexOf($step, $offset, [StringComparison]::Ordinal)
        if ($index -lt 0) { throw "Missing or misplaced $step in $File" }
        $offset = $index + $step.Length
    }
}
# Since the Sandbox restore, Sandbox is unedited: DarkRP Next's building policy (DrnSpawnAudit, DrnPlacementAudit,
# DrnBuildAccess) runs only from the upstream spawn and tool events. These pins fail an upstream update that stops
# raising them, or raises them after the effect, so the policy is never silently bypassed.
Assert-CallOrder 'GameLoop/GameManager.Spawn.cs' @(
    'x.OnSpawn( spawnData )', 'if ( spawnData.Cancelled', 'await spawner.Spawn( transform, player )',
    'x.OnPostSpawn(', 'Objects = objects'
)
Assert-CallOrder 'Weapons/ToolGun/Modes/SpawnerTool.cs' @(
    'x.OnSpawn( spawnData )', 'if ( spawnData.Cancelled )', 'x.OnPostSpawn('
)
Assert-CallOrder 'Weapons/ToolGun/Modes/Duplicator/DuplicatorTool.cs' @(
    'x.OnSpawn( spawnData )', 'if ( spawnData.Cancelled', 'x.OnPostSpawn('
)
Assert-CallOrder 'Weapons/ToolGun/ToolMode.cs' @(
    'protected void Track(', 'protected bool FireToolAction(', '_createdObjects.Clear()', 'x.OnToolAction( data )',
    'return !data.Cancelled', 'protected void FirePostToolAction(', 'x.OnPostToolAction(', 'CreatedObjects = objects'
)
Assert-CallOrder 'Weapons/ToolGun/EntityPlacementTool.cs' @(
    'return FireToolAction( input )', 'FireToolAction( input, updatingExisting: true )', 'FirePostToolAction( input )'
)
Assert-CallOrder 'Weapons/ToolGun/Modes/Builder/BuilderTool.cs' @(
    'if ( !FireToolAction( ToolInput.Primary ) ) return', 'var go = BuilderProp.Create(', 'Track( go )',
    'undo.Add( go )', 'FirePostToolAction( ToolInput.Primary )'
)
Assert-CallOrder 'Weapons/ToolGun/Modes/Balloon/BalloonTool.cs' @( 'Track( go )' )
Write-Output '7 static caller checks passed'
