# A builds a prop and a running chip and leaves; the stranger B gets nothing; A returns and has both again; A stays away
# past DisconnectGraceSeconds and they are cleaned up. Props do not survive a server restart by design. Dot-sourced by
# 30-property. The chip is uploaded through Circuit's tool (chip-upload.cs); chip.cs only reads it.
function Get-Chip([string]$mode = 'read') { Invoke-Script Server "$PSScriptRoot\Scenarios\chip.cs" @{ MODE = $mode; A = "$($Mp.A)" } }
$null = Ask B 'GameManager.RequestPartyLeave(new)'
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$id = Ask Server "find(Ownable).where('Owner.SteamId', As).last.GameObject.Id"
# Uploaded with the real tool, so the chip is on the ledger like a hand-placed one.
$placed = Invoke-Script A "$PSScriptRoot\Scenarios\chip-upload.cs" @{}
Start-Sleep 5
$chip = Get-Chip
$chipId = [regex]::Match($chip, 'id=([0-9a-f-]{36})').Groups[1].Value
$built = $id -match '^[0-9a-f-]{36}$' -and $placed -match 'uploaded' -and $chipId -and $chip -match "owner=$($Mp.A) " -and $chip -match 'changes=True'
Check 'H2-04' 'away: A has a prop and a running chip' $built "prop $id; $placed; $chip"
if ($built) {
    $prop = "find(Ownable).where('GameObject.Id', '$id').first.GameObject"
    $board = "find(Ownable).where('GameObject.Id', '$chipId').first.GameObject"
    function Get-Rights([string]$who, [string]$target) { (1, 2, 64 | ForEach-Object { Ask Server "DrnPropGrants.HasAccess($target, conn($who), $_)" }) -join ' ' }
    function Get-There([string]$what) { Ask Server "find(Ownable).where('GameObject.Id', '$what').count" }
    # With -Open only the cleanup is run: the rest is the addon's own rights, for the addon run after Buildkit's last commit.
    if (!$OpenSteps) {
        $null = Ask B 'stand(player(A))'
        $null = Send-Console A 'disconnect'
        Start-Sleep 5
        $all = @(@('prop', $prop, $id), @('chip', $board, $chipId))
        foreach ($thing in $all) {
            $rights = Get-Rights B $thing[1]
            $remove = Ask Server "DrnPropGrants.HasAccess($($thing[1]), conn(B), 32)"
            Check 'H2-04,U6-29' "away: B is refused A's $($thing[0]) (physgun, tool, copy, remover)" ($rights -eq 'False False False' -and $remove -eq 'False') "physgun tool copy $rights; remover $remove"
            # The real remover, not only the answer.
            $sent = Invoke-Script B "$PSScriptRoot\Scenarios\remove.cs" @{ ID = $thing[2] }
            Check 'U6-29' "away: B's Remover leaves A's $($thing[0])" ($sent -match 'remover sent' -and (Get-There $thing[2]) -eq '1') "$sent; left $(Get-There $thing[2])"
        }
        $away = Get-Chip
        Check 'H2-04' 'away: the chip runs on' ($away -match 'changes=True') $away

        $joined = Restart-Client A
        Start-Sleep 8
        foreach ($thing in $all) {
            $rights = Get-Rights A $thing[1]
            $remove = Ask Server "DrnPropGrants.HasAccess($($thing[1]), conn(A), 32)"
            Check 'H2-04' "back: A can edit the $($thing[0]) again" ($joined -and $rights -eq 'True True True' -and $remove -eq 'True') "joined $joined; physgun tool copy $rights; remover $remove"
        }

    }
    $grace = [int](Ask Server 'RpConfig.Current.DisconnectGraceSeconds')
    if ($grace -le 0 -or $grace -gt 600) { See 'H2-04' "away: cleanup not waited for, DisconnectGraceSeconds is $grace." }
    else {
        $null = Send-Console A 'disconnect'
        Start-Sleep ($grace + 20)
        Check 'H2-04' "away past $grace s: the prop and the chip are cleaned up" ((Get-There $id) -eq '0' -and (Get-There $chipId) -eq '0') "prop $(Get-There $id), chip $(Get-There $chipId)"
        $null = Restart-Client A
        Start-Sleep 5
    }
}
