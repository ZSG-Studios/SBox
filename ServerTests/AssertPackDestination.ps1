# Repeat a successful generator call in its disposable workspace.
param([string]$Generator, [hashtable]$Fields)
$ErrorActionPreference = 'Stop'
function Read-PackTree {
    foreach ($item in Get-ChildItem -LiteralPath $Fields.Workspace -Force -Recurse) {
        if ($item.PSIsContainer) { $item.FullName }
        else { $item.FullName + '=' + (Get-FileHash -LiteralPath $item.FullName).Hash }
    }
}
$before = @(Read-PackTree)
$refused = $false
try { & $Generator @Fields | Out-Null }
catch { $refused = $_.Exception.Message -like 'Destination already exists*' }
if (!$refused -or (Compare-Object $before @(Read-PackTree) -CaseSensitive)) {
    throw "Expected unchanged destination and no staging residue from $Generator"
}
