# Rows: SB-5. A player pastes a blueprint from the old build with Circuit parts that are gone: three Microphones, a Voice Command gate and
# a Voice Speaker, wired with a Constant and a Lamp. All five have to stand as unlit Indicators named "Removed" with their wires, with
# no red ERROR model in the ghost or after the paste. The file is Buildkit's, with the old model
# names on the parts and in the preview list. The engine logs one line for each model that is gone: expected. A guest may also log one
# "Unknown GameObject <id>" during the paste (seen by Buildkit, cause not proven).
# Needs Buildkit's fixed commit: on 6160ac8 this fails.
$needs = 'B'
. "$PSScriptRoot\..\Input\Drive.ps1"
$scripts = "$PSScriptRoot\..\Scenarios"
function Old([string]$who, [string]$mode) { "$(Invoke-Script $who "$scripts\old-microphone.cs" @{ MODE = $mode; WHO = "$($Mp.B)" })" }
function Get-Counts([string]$line) { $n = @{}; foreach ($m in [regex]::Matches($line, '(\w+)=(\d+)')) { $n[$m.Groups[1].Value] = [int]$m.Groups[2].Value }; $n }
function Get-Added([string]$before, [string]$after) { $a = Get-Counts $before; $b = Get-Counts $after; $n = @{}; foreach ($k in $b.Keys) { $n[$k] = $b[$k] - [int]$a[$k] }; $n }
Enter-Focus B
$null = Ask B 'stand(find(DrnAtm))'
$null = Ask A 'stand(player(B))'
$was = Old Server 'parts'
$first = @{ A = (Old A 'drawn'); B = (Old B 'drawn') }
$clean = @{ A = (Old A 'errors'); B = (Old B 'errors') }
$held = "$(Invoke-Script B "$scripts\dupe.cs" @{ MODE = 'load'; PATH = "$scripts\old-microphone.json" })"
Check 'SB-5' 'the old blueprint is accepted with all its objects' ($held -match '^\W*held objects=7\b') $held
$ghost = Old B 'ghost'; $g = Get-Counts $ghost
# The Microphones' models are gone, so Blueprint draws a box for each; the gate and the speaker still have their old bodies.
Check 'SB-5' 'the ghost has all seven parts, boxes only for the three Microphones, no ERROR model' ($g.models -eq 7 -and $g.boxes -eq 3 -and $g.red -eq 0) $ghost
See 'SB-5' 'picture: the ghost of the old blueprint in front of B: thin boxes for the three Microphones, old bodies for the gate and the speaker, no red ERROR model.'
$paste = "$(Invoke-Script B "$scripts\build-act.cs" @{ ACT = 'paste'; ID = ''; ID2 = '' })"
Start-Sleep 3
$now = Old Server 'parts'; $new = Get-Added $was $now
Check 'SB-5' 'all seven parts stand, five of them gone parts' ($new.parts -eq 7 -and $new.removed -eq 5 -and $new.constants -eq 1 -and $new.lamps -eq 1) "$was to $now; $paste"
Check 'SB-5' 'the five are Indicators, named Removed, and a typed name is kept' ($new.indicators -eq 5 -and $new.named -eq 5 -and $new.typed -eq 1) $now
$wires = 'CircuitConstant.Text>CircuitVoiceCommandGate.Phrase', 'CircuitMicrophone.Source>CircuitVoiceCommandGate.Mic',
    'CircuitMicrophone.Source>CircuitVoiceSpeaker.Source', 'CircuitVoiceCommandGate.Matched>CircuitLamp.On'
Check 'SB-5' 'all four wires are still there' ($new.wires -eq 4 -and !@($wires | Where-Object { !$now.Contains($_) })) $now
foreach ($who in 'A', 'B') {
    $line = Old $who 'drawn'; $seen = Get-Added $first[$who] $line
    Check 'SB-5' "$who sees the five as Indicators named Removed" ($seen.removed -eq 5 -and $seen.indicators -eq 5 -and $seen.named -eq 5) $line
    $errors = Old $who 'errors'
    Check 'SB-5' "$who sees no missing model that was not there before" ($errors -match '^\W*errors=\d+' -and (Get-Counts $errors).errors -le (Get-Counts $clean[$who]).errors) "$($clean[$who]) to $errors"
}
See 'SB-5' 'picture: the pasted build: five unlit Indicators, four reading Removed and one Front door, wires visible, Lamp off, no red ERROR model.'
Exit-Focus B
