param([ValidateSet('Addons','Configuration')][string]$Area)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot "../Docs/$Area"
if ($Area -eq 'Addons') {
    $index = 'README.md'
    $helper = 'Write-LocalPack.ps1'
    $pattern = '^New-.*Pack\.ps1$'
} else {
    $index = 'OperatorCommands.md'
    $helper = 'PolicyReaders.Private.ps1'
    $pattern = '^(?:(?:Compare-|Preview-|Inspect-).+|Test-JobSetup)\.ps1$'
}
if (!(Test-Path -LiteralPath "$dir/$helper" -PathType Leaf) -or
    !(Get-Content "$dir/README.md" -Raw).Contains("]($helper)")) { throw "Missing sibling helper or link for $helper" }
$rows = Get-Content "$dir/$index" | Where-Object { $_ -match '^\s*\|' }
$commands = @(Get-ChildItem $dir -File | Where-Object Name -Match $pattern)
if (!$commands.Count) { throw "Missing commands in $dir" }
foreach ($file in $commands) {
    $row = @($rows | Where-Object { ($_ -split '\|')[1].Contains("]($($file.Name))") })
    if ($row.Count -ne 1) { throw "Expected one index row for $file" }
    $required = @((Get-Command $file.FullName).ParameterSets.Parameters | Where-Object IsMandatory |
        Select-Object -ExpandProperty Name -Unique)
    $listed = @([regex]::Matches(($row[0] -split '\|')[2], '(?<!\w)-([A-Za-z]\w*)') |
        ForEach-Object { $_.Groups[1].Value })
    if ($file.Name -eq 'Preview-FirstInstall.ps1') {
        $optional = @([regex]::Matches(($row[0] -split '\|')[3], '(?<!\w)-([A-Za-z]\w*)') |
            ForEach-Object { $_.Groups[1].Value })
        if ($required.Count -or (Compare-Object @('Base','Map') $optional)) { throw 'Expected optional first-install layers' }
    }
    if (Compare-Object $required $listed) { throw "Required parameters differ for $file" }
}
"Verified $($commands.Count) $Area command signatures and helper link"
