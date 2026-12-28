# Activities suite: each mutant breaks one rule in a copy of Modules/Activities, and the suite must fail on it.
# Windows PowerShell 5.1. Usage: powershell -File ServerTests/Activities/Mutants.ps1 [-Out <folder>]
param([string]$Out = (Join-Path $PSScriptRoot '..\..\.data_drn\test\mutants'))
. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$module = Join-Path $root 'Code/Roleplay/Modules/Activities'
$dotnet = Join-Path $env:USERPROFILE '.dotnet/dotnet.exe'
if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
$env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

$mutants = @(
    @{ Name = 'cancel after the start'; File = 'Shared/DrnActivitiesHost.Schedule.cs'
       From = 'if ( run.Started || Unix >= run.Start )'; To = 'if ( false )' },
    @{ Name = 'away players earn attendance'; File = 'Shared/DrnActivitiesHost.Schedule.cs'
       From = 'Find( account ) is not { Away: false } visitor'; To = 'Find( account ) is not { } visitor' },
    @{ Name = 'unregistered players earn a registration event'; File = 'Shared/DrnActivitiesHost.Schedule.cs'
       From = 'if ( run.Def.Registration || run.Entries.Count >= MaxEventEntries ) continue;'; To = 'if ( run.Entries.Count >= MaxEventEntries ) continue;' },
    @{ Name = 'over the cap retried at once'; File = 'Shared/DrnActivitiesHost.Challenges.cs'
       From = 'pending.NextTry = now + Math.Clamp( untilReset + 5, 15, 86400 );'; To = 'pending.NextTry = now + 15;' },
    @{ Name = 'AFK warning releases the job'; File = 'Shared/DrnActivitiesHost.cs'
       From = '		if ( !visitor.Warned && !visitor.Away && idle >= rules.Afk.WarnSeconds )
		{
			visitor.Warned = true;'; To = '		if ( !visitor.Warned && !visitor.Away && idle >= rules.Afk.WarnSeconds )
		{
			ReleaseJob( visitor );
			visitor.Warned = true;' },
    @{ Name = 'KeepJobs ignored'; File = 'Shared/DrnActivitiesHost.cs'
       From = ' || afk.KeepJobs?.Contains( job ) == true'; To = '' },
    @{ Name = 'state written to the old file'; File = 'Server/DrnActivitiesHost.Server.cs'
       From = 'FileSystem.Data.WriteAllText( StatePath, json );'; To = 'FileSystem.Data.WriteAllText( LegacyStatePath, json );' },
    @{ Name = 'AFK release not wired on the dedicated host'; File = 'Server/DrnActivitiesHost.Server.cs'
       From = 'done = GameManager.ActivitiesReturnToCitizen( owner );'; To = 'done = false;' },
    @{ Name = 'city rewards skip the cap'; File = 'Server/GameManager.Activities.Server.cs'
       From = 'city ? CityReward( owner, amount, receipt ) : ServerReward( manager, account, amount, receipt )'; To = 'ServerReward( manager, account, amount, receipt )' }
)

$survived = @()
$i = 0
foreach ($m in $mutants) {
    $i++
    $copy = Join-Path $Out "m$i/Roleplay"
    $target = Join-Path $copy 'Modules/Activities'
    if (Test-Path $copy) { Remove-Item -Recurse -Force $copy }
    New-Item -ItemType Directory -Force $target | Out-Null
    Copy-Item -Recurse -Force (Join-Path $module '*') $target
    $path = Join-Path $target $m.File
    $text = [IO.File]::ReadAllText($path).Replace("`r`n", "`n")
    $from = $m.From.Replace("`r`n", "`n")
    $at = $text.IndexOf($from)
    if ($at -lt 0 -or $text.IndexOf($from, $at + 1) -ge 0) { throw "Mutant '$($m.Name)': text not found exactly once in $($m.File)" }
    [IO.File]::WriteAllText($path, $text.Remove($at, $from.Length).Insert($at, $m.To.Replace("`r`n", "`n")))
    # A killed mutant writes to stderr; Windows PowerShell 5.1 would turn that into a terminating error under Stop.
    $ErrorActionPreference = 'Continue'
    & $dotnet run --project (Join-Path $PSScriptRoot 'Activities.csproj') --artifacts-path (Join-Path $Out "m$i/build") "-p:Rp=$copy" *> (Join-Path $Out "m$i.log")
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($code -eq 0) { $survived += $m.Name; Write-Output "SURVIVED  $($m.Name)" }
    else { Write-Output "killed    $($m.Name)" }
}
if ($survived.Count) { throw "$($survived.Count) mutant(s) survived: $($survived -join '; ')" }
Write-Output "All $($mutants.Count) mutants killed."
} finally { Restore-DrnTemp $drnTempOld }
