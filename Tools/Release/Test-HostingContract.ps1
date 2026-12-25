<#
.SYNOPSIS
    Hosting contract (Docs/Plan.md "Boundaries and hosting"; ruling 81c65c9): our own startup lobby ahead of Sandbox's,
    no player hosting, no host migration. Offline, read-only.
    Windows PowerShell 5.1 and PowerShell 7.

.DESCRIPTION
    Checks, on the sources (comments and string literals ignored):
      1. Code/GameLoop/GameManager.cs, fetched with Sandbox, has Sandbox's own OnHostInitialize: it creates its public
         lobby only when none is active. Tools/Sandbox/Check.ps1 keeps that file as fetched.
      2. The only other Networking.CreateLobby calls in Code/ are in Modules/Hosting/DrnHostLobby.cs and
         DrnPackageServerStop.cs, whose one lobby is private and hidden and only made on a server that is closing.
      3. DrnHostLobby's ISceneStartup.OnHostPreInitialize, exactly: nothing when a lobby is active; in SERVER builds a
         lobby on a dedicated server only; in client builds the private, hidden, one-player lobby in editor play only.
         Its lobby exists before Sandbox looks, every one is destroyed when the host leaves, none is public.
      4. No DarkRP Next code builds a LobbyConfig that survives the host (DestroyWhenHostLeaves = false).
      5. darkrp_next.sbproj LaunchMode is DedicatedServerOnly (this is what keeps a published client from hosting);
         ProjectSettings/Networking.config has DestroyLobbyWhenHostLeaves true and AutoSwitchToBestHost false.
    -SelfTest also runs mutants of those sources in memory; each must be rejected.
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
$stopPath = 'Code/Roleplay/Modules/Hosting/DrnPackageServerStop.cs'
$devPath = 'Code/Roleplay/Core/Shared/GameManager.DevSession.cs'

# Comments, then verbatim/raw/regular strings, blanked, so text in either can't satisfy a check.
function Remove-Noise([string]$Source) {
    [regex]::Replace($Source, '/\*[\s\S]*?\*/|//[^\r\n]*|"""+[\s\S]*?"""+|@"(?:""|[^"])*"|"(?:\\.|[^"\\\r\n])*"', ' ')
}
function Squash([string]$Text) { [regex]::Replace($Text, '\s+', '') }

function Test-Contract([hashtable]$Files) {
    $errors = New-Object System.Collections.Generic.List[string]
    $warnings = New-Object System.Collections.Generic.List[string]
    $code = @{}
    foreach ($k in $Files.Keys) {
        if ($k -like '*.cs') { $code[$k] = Remove-Noise $Files[$k] }
        # Razor is read as it is: its attributes are quoted C#, and no page has a reason to name a lobby call.
        elseif ($k -like '*.razor') { $code[$k] = $Files[$k] }
    }

    # 1. Sandbox's own lobby site, unchanged.
    $manager = $code[$managerPath]
    if (!$manager) { $errors.Add("$managerPath missing (run Tools/Sandbox/Setup.ps1)") }
    else {
        $m = [regex]::Match($manager, 'void\s+ISceneStartup\s*\.\s*OnHostInitialize\s*\(\s*\)\s*\{([\s\S]*?)\r?\n\t\}')
        $body = if ($m.Success) { Squash $m.Groups[1].Value } else { '' }
        $expected = 'if(!Networking.IsActive){Networking.CreateLobby(newSandbox.Network.LobbyConfig(){' +
            'Privacy=Sandbox.Network.LobbyPrivacy.Public,MaxPlayers=32,Name=,DestroyWhenHostLeaves=false});}'
        if ($body -cne $expected) { $errors.Add("$managerPath OnHostInitialize is not Sandbox's own (public lobby only when none is active)") }
    }

    # 2. CreateLobby calls.
    foreach ($k in $code.Keys) {
        $n = [regex]::Matches($code[$k], '\bCreateLobby\s*\(').Count
        if ($n -eq 0 -or $k -ceq $handlerPath -or ($k -ceq $stopPath -and $n -eq 1) -or ($k -ceq $managerPath -and $n -eq 1)) { continue }
        $errors.Add("$k calls CreateLobby $n time(s); only Sandbox's site, $handlerPath and $stopPath may create a lobby")
    }

    # 3. Ours, ahead of Sandbox's.
    $handler = $Files[$handlerPath]
    if ($handler) {
        # Directives matter here, so only comments and strings are removed, line structure kept.
        $clean = Remove-Noise $handler
        $m = [regex]::Match($clean, 'void\s+ISceneStartup\s*\.\s*OnHostPreInitialize\s*\(\s*SceneFile\s+\w+\s*\)\s*\{([\s\S]*?)\r?\n\t\}')
        $body = if ($m.Success) { Squash $m.Groups[1].Value } else { '' }
        $expected = 'if(Networking.IsActive)return;' +
            '#ifSERVER' + 'if(Application.IsDedicatedServer)Networking.CreateLobby(newSandbox.Network.LobbyConfig{DestroyWhenHostLeaves=true});' +
            '#else' + 'if(Application.IsEditor&&!Scene.IsEditor)Networking.CreateLobby(DevSessionLobby());' + '#endif'
        if ($body -cne $expected) { $errors.Add("$handlerPath OnHostPreInitialize is not the pinned lobby policy (dedicated server, or editor play)") }
        $n = [regex]::Matches($clean, '\bCreateLobby\s*\(').Count
        if ($n -ne 2) { $errors.Add("$handlerPath calls CreateLobby $n time(s), not the two pinned ones") }
        $dev = [regex]::Match($clean, '#if !SERVER\s+internal static Sandbox\.Network\.LobbyConfig DevSessionLobby\s*\(\s*\)\s*=>\s*new\s*\(\s*\)\s*\{([^}]*)\}\s*;\s*#endif')
        $fields = if ($dev.Success) { @((Squash $dev.Groups[1].Value).TrimEnd(',') -split ',' | Sort-Object) -join ',' } else { '' }
        if ($fields -cne 'DestroyWhenHostLeaves=true,Hidden=true,MaxPlayers=1,Name=,Privacy=Sandbox.Network.LobbyPrivacy.Private') {
            $errors.Add("$handlerPath DevSessionLobby must be client-only, private, hidden, one player and destroyed when the host leaves")
        }
    } else { $errors.Add("$handlerPath missing") }

    # 3b. A server with Sandbox's own code beside ours never gets a public lobby: ours takes the slot first, then it closes.
    if ($code[$stopPath]) {
        $m = [regex]::Match($code[$stopPath], 'void\s+ISceneStartup\s*\.\s*OnHostPreInitialize\s*\(\s*SceneFile\s+\w+\s*\)\s*\{([\s\S]*?)\r?\n\t\}')
        $body = if ($m.Success) { Squash $m.Groups[1].Value } else { '' }
        $expected = 'if(stopped||!Application.IsDedicatedServer||Fault()isnot{}fault)return;stopped=true;Log.Error($);' +
            'if(!Networking.IsActive)Networking.CreateLobby(newSandbox.Network.LobbyConfig{Name=,Privacy=Sandbox.Network.LobbyPrivacy.Private,' +
            'Hidden=true,MaxPlayers=1,DestroyWhenHostLeaves=true});Game.Close();'
        if ($body -cne $expected) { $errors.Add("$stopPath OnHostPreInitialize is not the pinned stop (private, hidden lobby, then close)") }
    } else { $errors.Add("$stopPath missing: a server on the published package would open Sandbox's public lobby") }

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

# Inputs: every .cs and .razor under Code (relative, forward slashes) plus the two settings files.
$files = @{}
$full = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\') + '\'
foreach ($f in Get-ChildItem -LiteralPath (Join-Path $Root 'Code') -Recurse -File | Where-Object { $_.Extension -in '.cs', '.razor' }) {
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
if (!$failed) { Write-Output '[hosting] contract holds: Sandbox''s lobby site unchanged, our lobby ahead of it with the Plan.md lobby policy, dedicated-only launch, no migration' }

if ($SelfTest) {
    function Set-Mutant([string]$Path, [string]$From, [string]$To) {
        $copy = @{} + $files
        if (!$copy[$Path].Contains($From)) { return $null }
        $copy[$Path] = $copy[$Path].Replace($From, $To)
        $copy
    }
    function Add-File([string]$Path, [string]$Text) { $copy = @{} + $files; $copy[$Path] = $Text; $copy }
    $mutants = [ordered]@{
        'Sandbox lobby without its guard'        = Set-Mutant $managerPath 'if ( !Networking.IsActive )' 'if ( true )'
        'Sandbox lobby changed'                  = Set-Mutant $managerPath 'MaxPlayers = 32' 'MaxPlayers = 64'
        'second lobby in another file'           = Add-File 'Code/Roleplay/Extra.cs' 'class X { void Y() { Networking.CreateLobby( new Sandbox.Network.LobbyConfig() ); } }'
        'lobby from a Razor page'                = Add-File 'Code/Roleplay/Extra.razor' '<button onclick="@(() => Networking.CreateLobby( new() ))">x</button>'
        'dev session lobby again'                = Add-File $devPath 'class X { void Y() { Networking.CreateLobby( new Sandbox.Network.LobbyConfig() ); } }'
        'lobby made too late'                    = Set-Mutant $handlerPath 'ISceneStartup.OnHostPreInitialize' 'ISceneStartup.OnHostInitialize'
        'active lobby not respected'             = Set-Mutant $handlerPath 'if ( Networking.IsActive ) return;' ''
        'dedicated guard removed'                = Set-Mutant $handlerPath 'Application.IsDedicatedServer' 'true'
        'migration allowed'                      = Set-Mutant $handlerPath 'DestroyWhenHostLeaves = true' 'DestroyWhenHostLeaves = false'
        'server lobby in client builds'          = Set-Mutant $handlerPath '#if SERVER' '#if SERVER || CLIENT'
        'lobby for a player outside the editor'  = Set-Mutant $handlerPath 'Application.IsEditor && ' ''
        'lobby in the editor scene'              = Set-Mutant $handlerPath ' && !Scene.IsEditor' ''
        'dev lobby public'                       = Set-Mutant $handlerPath 'Sandbox.Network.LobbyPrivacy.Private' 'Sandbox.Network.LobbyPrivacy.Public'
        'dev lobby for more players'             = Set-Mutant $handlerPath 'MaxPlayers = 1,' 'MaxPlayers = 8,'
        'surviving lobby elsewhere'              = Add-File 'Code/Roleplay/Extra.cs' 'class X { object Y = new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = false }; }'
        'package server not stopped'             = Set-Mutant $stopPath 'Game.Close();' ''
        'stop lobby public'                      = Set-Mutant $stopPath 'LobbyPrivacy.Private' 'LobbyPrivacy.Public'
        'stop too late'                          = Set-Mutant $stopPath 'ISceneStartup.OnHostPreInitialize' 'ISceneStartup.OnHostInitialize'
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
