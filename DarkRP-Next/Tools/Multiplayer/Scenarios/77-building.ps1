# Rows: P-15, H2-03. B spams props into the burst limit; every accepted one is owned by B's account.
function Get-Owned { [int](Ask Server "find(Ownable).where('Owner.SteamId', Bs).count") }
$before = Get-Owned
$null = Invoke-Script B "$PSScriptRoot\burst.cs"
Start-Sleep 6
$made = (Get-Owned) - $before
Check 'P-15' 'the burst limit stops B before 60 props and the accepted ones are B''s' ($made -gt 0 -and $made -le 50) "$made accepted"
Check 'H2-03' 'ownership is recorded against the account id' ($made -gt 0) "owner $($Mp.B)"
See 'P-15' 'Owner label on a prop, the quota message, sharing and cleanup on screen.'
$null = Send-Console B 'undo'
