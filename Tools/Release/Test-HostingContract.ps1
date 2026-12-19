<#
.SYNOPSIS
    Hosting contract (Docs/Plan.md "Boundaries and hosting"; ruling 81c65c9): one guarded startup lobby, no player
    hosting, no host migration. PowerShell port of ServerTests/Contracts/hosting.mjs, re-pointed at Sandbox Core's
    patch 0002 and DarkRP Next's handler. Offline, read-only. Windows PowerShell 5.1 and PowerShell 7.

.DESCRIPTION
    Checks, on the sources (comments and string literals ignored):
      1. Code/GameLoop/GameManager.cs keeps patch 0002's shape: Sandbox's lobby is created only after
         Scene.RunEvent<IHostLobbyEvents>, only if no listener cancelled it and networking is still inactive, and with
         the listener's e.Config.
      2. That is the only Networking.CreateLobby call in Code/, the editor dev session included (Server removed its own
         call in 434f6cb; DrnHostLobby opens the dev-session lobby).
      3. Code/Roleplay has exactly one IHostLobbyEvents listener, Modules/Hosting/DrnHostLobby.cs, with exactly this
         policy: SERVER builds on a dedicated server get a lobby destroyed when the host leaves; client builds get the
         private, hidden, one-player dev-session lobby only while DrnDevSession.Active in play mode; everything else
         is cancelled (no player-hosted lobby).
      4. No DarkRP Next code builds a LobbyConfig that survives the host (DestroyWhenHostLeaves = false).
      5. darkrp_next.sbproj LaunchMode is DedicatedServerOnly; ProjectSettings/Networking.config has
         DestroyLobbyWhenHostLeaves true and AutoSwitchToBestHost false.
    -SelfTest also runs 16 mutants of those sources in memory; each must be rejected.
    Exit code 0 when the contract holds (and every mutant was rejected), 1 otherwise.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-HostingContract.ps1 -SelfTest
#>
param(
    [string]$Root,
    [switch]$SelfTest
)
$ErrorActionPreference = 'Stop'
if (!$Root) { $Root = Split-Path (Split-Path $PSScriptRoot) }

$managerPath = 'Code/GameLoop/GameManager.cs'
$handlerPath = 'Code/Roleplay/Modules/Hosting/DrnHostLobby.cs'
$devPath = 'Code/Roleplay/Core/Shared/GameManager.DevSession.cs'

# Comments, then verbatim/raw/regular strings, blanked (as hosting.mjs does), so text in either can't satisfy a check.
function Remove-Noise([string]$Source) {
    [regex]::Replace($Source, '/\*[\s\S]*?\*/|//[^\r\n]*|"""+[\s\S]*?"""+|@"(?:""|[^"])*"|"(?:\\.|[^"\\\r\n])*"', ' ')
}
function Squash([string]$Text) { [regex]::Replace($Text, '\s+', '') }

function Test-Contract([hashtable]$Files) {
    $errors = New-Object System.Collections.Generic.List[string]
    $warnings = New-Object System.Collections.Generic.List[string]
    $code = @{}
    foreach ($k in $Files.Keys) { if ($k -like '*.cs') { $code[$k] = Remove-Noise $Files[$k] } }

    # 1. Patch 0002 site.
    $manager = $code[$managerPath]
    if (!$manager) { $errors.Add("$managerPath missing") }
    else {
        $m = [regex]::Match($manager, 'void\s+ISceneStartup\s*\.\s*OnHostInitialize\s*\(\s*\)\s*\{([\s\S]*?)\r?\n\t\}')
        $body = if ($m.Success) { Squash $m.Groups[1].Value } else { '' }
        $expected = 'if(!Networking.IsActive){vare=newHostLobbyEvent{Config=newSandbox.Network.LobbyConfig(){' +
            'Privacy=Sandbox.Network.LobbyPrivacy.Public,MaxPlayers=32,Name=,DestroyWhenHostLeaves=false}};' +
            'Scene.RunEvent<IHostLobbyEvents>(x=>x.OnCreatingLobby(e));if(!e.Cancelled&&!Networking.IsActive)Networking.CreateLobby(e.Config);}'
        if ($body -cne $expected) { $errors.Add("$managerPath OnHostInitialize is not patch 0002's guarded form (lobby hook, cancel check, listener config)") }
    }

    # 2. CreateLobby calls.
    foreach ($k in $code.Keys) {
        $n = [regex]::Matches($code[$k], '\bCreateLobby\s*\(').Count
        if ($n -eq 0) { continue }
        if ($k -ceq $managerPath -and $n -eq 1) { continue }
        $errors.Add("$k calls CreateLobby $n time(s); only patch 0002's site may create a lobby")
    }

    # 3. The one listener and its policy.
    $listeners = @($code.Keys | Where-Object { $_ -like 'Code/Roleplay/*' -and $code[$_] -match '\bIHostLobbyEvents\b' } | Sort-Object)
    if ($listeners.Count -ne 1 -or $listeners[0] -cne $handlerPath) { $errors.Add("expected exactly one IHostLobbyEvents listener ($handlerPath), found: $($listeners -join ', ')") }
    $handler = $Files[$handlerPath]
    if ($handler) {
        # Directives matter here, so only comments and strings are removed, line structure kept.
        $clean = Remove-Noise $handler
        $m = [regex]::Match($clean, 'void\s+IHostLobbyEvents\s*\.\s*OnCreatingLobby\s*\(\s*HostLobbyEvent\s+e\s*\)\s*\{([\s\S]*?)\r?\n\t\}')
        $lines = if ($m.Success) { @($m.Groups[1].Value -split '\r?\n' | ForEach-Object { $_.Trim() } | Where-Object { $_ }) } else { @() }
        $joined = ($lines | ForEach-Object { if ($_ -like '#*') { "`n$(($_ -replace '\s+', ' '))`n" } else { Squash $_ } }) -join ''
        $policy = "`n#if SERVER`nif(Application.IsDedicatedServer){e.Config=newSandbox.Network.LobbyConfig{DestroyWhenHostLeaves=true};return;}" +
            "`n#else`nif(DrnDevSession.Active&&!Scene.IsEditor){e.Config=DevSessionLobby();return;}`n#endif`ne.Cancel();"
        if ($joined -cne $policy) { $errors.Add("$handlerPath OnCreatingLobby is not the Plan.md policy (dedicated-only SERVER lobby destroyed on host exit, dev-session lobby in play mode, otherwise Cancel)") }
        $dev = [regex]::Match($clean, 'DevSessionLobby\s*\(\s*\)\s*=>\s*new\s*\(\s*\)\s*\{([^}]*)\}')
        $fields = if ($dev.Success) { @((Squash $dev.Groups[1].Value).TrimEnd(',') -split ',' | Sort-Object) -join ',' } else { '' }
        if ($fields -cne 'DestroyWhenHostLeaves=true,Hidden=true,MaxPlayers=1,Name=,Privacy=Sandbox.Network.LobbyPrivacy.Private') {
            $errors.Add("$handlerPath DevSessionLobby must be private, hidden, one player and destroyed when the host leaves")
        }
    } else { $errors.Add("$handlerPath missing") }

    # 4. No surviving lobby in our code.
    foreach ($k in $code.Keys | Where-Object { $_ -like 'Code/Roleplay/*' }) {
        if ((Squash $code[$k]) -match 'DestroyWhenHostLeaves=false') { $errors.Add("$k builds a lobby that survives the host leaving") }
    }

    # 5. Project settings. A copy without them (some snapshots leave ProjectSettings out) says so plainly.
    foreach ($rel in 'darkrp_next.sbproj', 'ProjectSettings/Networking.config') { if (!$Files[$rel]) { $errors.Add("$rel is missing from this copy") } }
    try {
        $p = $Files['darkrp_next.sbproj'] | ConvertFrom-Json
        if ($p.Metadata.LaunchMode -cne 'DedicatedServerOnly') { $errors.Add("darkrp_next.sbproj LaunchMode is '$($p.Metadata.LaunchMode)', not DedicatedServerOnly") }
    } catch { $errors.Add('darkrp_next.sbproj is not valid JSON') }
    try {
        $n = $Files['ProjectSettings/Networking.config'] | ConvertFrom-Json
        if ($n.DestroyLobbyWhenHostLeaves -ne $true) { $errors.Add('Networking.config DestroyLobbyWhenHostLeaves is not true') }
        if ($n.AutoSwitchToBestHost -ne $false) { $errors.Add('Networking.config AutoSwitchToBestHost is not false (host migration)') }
    } catch { $errors.Add('ProjectSettings/Networking.config is not valid JSON') }

    [pscustomobject]@{ Errors = $errors; Warnings = $warnings }
}

# Inputs: every .cs under Code (relative, forward slashes) plus the two settings files.
$files = @{}
$full = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\') + '\'
foreach ($f in Get-ChildItem -LiteralPath (Join-Path $Root 'Code') -Recurse -Filter '*.cs' -File) {
    $rel = $f.FullName.Substring($full.Length).Replace('\', '/')
    if ($rel -match '/(obj|bin)/') { continue }
    $files[$rel] = [IO.File]::ReadAllText($f.FullName)
}
foreach ($rel in 'darkrp_next.sbproj', 'ProjectSettings/Networking.config') {
    $path = Join-Path $Root $rel
    $files[$rel] = if (Test-Path -LiteralPath $path) { [IO.File]::ReadAllText($path) } else { '' }
}

$result = Test-Contract $files
foreach ($w in $result.Warnings) { Write-Output "[hosting] WARN $w" }
foreach ($e in $result.Errors) { Write-Output "[hosting] FAIL $e" }
$failed = $result.Errors.Count -gt 0
if (!$failed) { Write-Output '[hosting] contract holds: patch 0002 site, one listener with the Plan.md lobby policy, dedicated-only launch, no migration' }

if ($SelfTest) {
    function Set-Mutant([string]$Path, [string]$From, [string]$To) {
        $copy = @{} + $files
        if (!$copy[$Path].Contains($From)) { return $null }
        $copy[$Path] = $copy[$Path].Replace($From, $To)
        $copy
    }
    function Add-File([string]$Path, [string]$Text) { $copy = @{} + $files; $copy[$Path] = $Text; $copy }
    $mutants = [ordered]@{
        'upstream lobby without the hook'       = Set-Mutant $managerPath 'Scene.RunEvent<IHostLobbyEvents>( x => x.OnCreatingLobby( e ) );' ''
        'cancel ignored'                         = Set-Mutant $managerPath '!e.Cancelled && ' ''
        'listener config ignored'                = Set-Mutant $managerPath 'Networking.CreateLobby( e.Config );' 'Networking.CreateLobby( new Sandbox.Network.LobbyConfig() );'
        'second lobby in another file'           = Add-File 'Code/Roleplay/Extra.cs' 'class X { void Y() { Networking.CreateLobby( new Sandbox.Network.LobbyConfig() ); } }'
        'dev session lobby again'                = Add-File $devPath 'class X { void Y() { Networking.CreateLobby( new Sandbox.Network.LobbyConfig() ); } }'
        'second listener'                        = Add-File 'Code/Roleplay/Extra.cs' 'class X : IHostLobbyEvents { }'
        'dedicated guard removed'                = Set-Mutant $handlerPath 'if ( Application.IsDedicatedServer )' 'if ( true )'
        'migration allowed on the server'        = Set-Mutant $handlerPath 'new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = true }' 'new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = false }'
        'server lobby in client builds'          = Set-Mutant $handlerPath '#if SERVER' '#if SERVER || CLIENT'
        'player hosting allowed'                 = Set-Mutant $handlerPath "`t`te.Cancel();" ''
        'dev lobby outside the dev session'      = Set-Mutant $handlerPath 'DrnDevSession.Active && ' ''
        'dev lobby public'                       = Set-Mutant $handlerPath 'Sandbox.Network.LobbyPrivacy.Private' 'Sandbox.Network.LobbyPrivacy.Public'
        'dev lobby for more players'             = Set-Mutant $handlerPath 'MaxPlayers = 1,' 'MaxPlayers = 8,'
        'surviving lobby elsewhere'              = Add-File 'Code/Roleplay/Extra.cs' 'class X { object Y = new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = false }; }'
        'menu hosting enabled'                   = Set-Mutant 'darkrp_next.sbproj' '"DedicatedServerOnly"' '"Normal"'
        'lobby kept when host leaves'            = Set-Mutant 'ProjectSettings/Networking.config' '"DestroyLobbyWhenHostLeaves": true' '"DestroyLobbyWhenHostLeaves": false'
        'host migration'                         = Set-Mutant 'ProjectSettings/Networking.config' '"AutoSwitchToBestHost": false' '"AutoSwitchToBestHost": true'
    }
    $caught = 0
    # Report a crash here as a [hosting] line: PreReport shows only those, and a silent stop (seen once at 0.6 GB free
    # memory) otherwise looks like a failure with no reason.
    try {
    foreach ($name in $mutants.Keys) {
        $m = $mutants[$name]
        if ($null -eq $m) { Write-Output "[hosting] self-test: mutant '$name' could not be applied (source changed?)"; $failed = $true; continue }
        if ((Test-Contract $m).Errors.Count -gt 0) { $caught++ } else { Write-Output "[hosting] self-test: mutant '$name' was NOT rejected"; $failed = $true }
    }
    } catch { Write-Output "[hosting] self-test: stopped by an error: $($_.Exception.Message)"; $failed = $true }
    Write-Output "[hosting] self-test: $caught of $($mutants.Count) mutants rejected"
}
if ($failed) { Write-Output 'HOSTING CONTRACT FAILED'; exit 1 }
Write-Output 'HOSTING CONTRACT PASSED'
exit 0
