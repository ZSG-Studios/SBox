# Source checks for the M menu pages (Performance). No build and no engine: these read the files.
# They guard structure and player text only; they do not show that a page renders or behaves.
param([string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path)
$ErrorActionPreference = 'Stop'
$client = Join-Path $Root 'Code\Roleplay\Client'
$pages = @(Get-ChildItem (Join-Path $client 'Interface\Pages'), (Join-Path $client 'Interface\Help') -Recurse -File -Include *.razor, *.cs)
$script:failed = 0
$script:checks = 0

function Assert-Page([bool]$ok, [string]$what) {
    $script:checks++
    if (-not $ok) { $script:failed++; Write-Host "FAIL: $what" }
}

# D-46: every rail page is a Drn<Name>Page on Theme's DrnPage with no required parameter.
$rail = @($pages | Where-Object { $_.Name -match '^Drn[A-Za-z]+Page\.razor$' })
Assert-Page ($rail.Count -ge 10) "expected at least 10 page components, found $($rail.Count)"
foreach ($file in $rail) {
    $text = Get-Content -Raw -Encoding utf8 $file.FullName
    Assert-Page ($text -match '<DrnPage\b') "$($file.Name) does not render DrnPage"
    Assert-Page ($text -notmatch 'EditorRequired') "$($file.Name) has a required parameter"
}

# D-47 / U5-16: no CityHelp body is left for the shell to mount.
$old = @(Get-ChildItem $client -Recurse -File | Where-Object { $_.Name -like 'CityHelp*' })
Assert-Page ($old.Count -eq 0) "old CityHelp files remain: $($old.Name -join ', ')"
foreach ($file in Get-ChildItem $client -Recurse -File -Include *.razor, *.cs) {
    Assert-Page ((Get-Content -Raw -Encoding utf8 $file.FullName) -notmatch '\bclass\s+CityHelp\b') "$($file.Name) declares CityHelp"
}

# U6-18 / D-01: page and Help text has no console command or function key. The one exception is the optional F4 bind hint.
foreach ($file in $pages) {
    $n = 0
    $comment = $false
    foreach ($line in Get-Content -Encoding utf8 $file.FullName) {
        $n++
        # Comments, console command registrations and log lines are not player text.
        if ($line -match '@\*') { $comment = $line -notmatch '\*@'; continue }
        if ($comment) { if ($line -match '\*@') { $comment = $false }; continue }
        if ($line -match '^\s*(//|\[\s*ConCmd|Log\.)' -or $line -match '\bLog\.(Info|Warning|Error)\(') { continue }
        if ($line -match 'bind f4 rp_help') { continue }
        # The reply-key helper swaps the old F6 wording for the player's own keys.
        if ($line -match 'WithReplyKeys\(') { continue }
        foreach ($text in [regex]::Matches($line, '"(?:[^"\\]|\\.)*"')) {
            $value = $text.Value
            Assert-Page ($value -cnotmatch '\brp_[a-z0-9_]+ ' -and $value -notmatch '\bconsole\b' -and $value -cnotmatch '\bF([1-9]|1[0-2])\b') "$($file.Name):$n player text names a command or function key: $value"
        }
    }
}

# R-24: every listed forced-state key is read by a page.
$stateFile = Join-Path $client 'Interface\Pages\Business\DrnDevPageState.cs'
$list = [regex]::Match((Get-Content -Raw $stateFile), 'Keys\s*=\s*\{([^}]*)\}').Groups[1].Value
$keys = @([regex]::Matches($list, '"([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
Assert-Page ($keys.Count -gt 0) 'no forced-state keys found'
$code = (Get-ChildItem (Join-Path $Root 'Code\Roleplay') -Recurse -File -Include *.razor, *.cs |
    Where-Object { $_.FullName -ne $stateFile } | ForEach-Object { Get-Content -Raw -Encoding utf8 $_.FullName }) -join "`n"
foreach ($key in $keys) {
    $k = [regex]::Escape($key)
    # Read directly, or through a key constant such as ForceKeyPage.
    Assert-Page ($code -cmatch "DrnDevPageState\.For\(\s*`"$k`"\s*\)|\bForceKey\w*\s*=\s*`"$k`"") "forced-state key '$key' is read by no page"
}

# U1-08: every dev command in the page folders refuses outside the editor dev session.
foreach ($file in $pages) {
    $lines = @(Get-Content -Encoding utf8 $file.FullName)
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -notmatch '\[\s*ConCmd\(\s*"(rp_dev_[a-z0-9_]+)"') { continue }
        $name = $Matches[1]
        $body = $lines[($i + 1)..([Math]::Min($i + 6, $lines.Count - 1))] -join "`n"
        Assert-Page ($body -match 'DrnDevSession\.Active') "$($file.Name): $name does not check the dev session"
    }
}

# U1-26 / U1-27: the shell and ATM stylesheets use named values and the one UI font. Token definitions ($name: value;)
# are where a raw value belongs. The four literals below are read by ServerTests/Client/FinderChecks.cs.
$pinned = @('max-width:\s*1160px', 'max-height:\s*760px', '0 0 0 2px currentColor inset')
$sheets = @(Get-ChildItem (Join-Path $client 'DrnMenu*.scss'), (Join-Path $client 'Interface\Pages\Payments\*.scss'))
Assert-Page ($sheets.Count -ge 5) "expected the shell and Payments stylesheets, found $($sheets.Count)"
$allowed = 0
foreach ($sheet in $sheets) {
    $n = 0
    foreach ($line in Get-Content -Encoding utf8 $sheet.FullName) {
        $n++
        $code = $line -replace '(?<!:)//.*$', ''
        if ($code.TrimStart().StartsWith('$')) { continue }
        if ($sheet.Name -eq 'DrnMenuShell.razor.scss') {
            foreach ($literal in $pinned) {
                $left = [regex]::Replace($code, $literal, '')
                if ($left -ne $code) { $allowed++; $code = $left }
            }
        }
        Assert-Page ($code -notmatch '(?<![\w$-])\d*\.?\d+px\b|#[0-9a-fA-F]{3,8}\b|rgba?\(\s*\d') "$($sheet.Name):$n raw size or colour: $($line.Trim())"
        if ($code -match 'font-family\s*:\s*([^;}]+)') {
            Assert-Page ($Matches[1].Trim() -eq '$drn-font') "$($sheet.Name):$n font is not `$drn-font: $($line.Trim())"
        }
    }
}
Assert-Page ($allowed -le 4) "more pinned literals than the client tests read: $allowed"

if ($script:failed) { Write-Host "Page source checks: $($script:failed) of $($script:checks) failed."; exit 1 }
Write-Host "Page source checks passed: $($script:checks) checks."
