<#
.SYNOPSIS
    Copies Code/ into a shadow folder for the analyzer build and, in the inherited Sandbox .razor files only
    (Code/ outside Code/Roleplay), rewrites the one construct Microsoft's Razor SDK rejects but the editor's Sandbox.Razor accepts.

.DESCRIPTION
    Sandbox.Razor allows component attributes that mix text and C#, e.g.
        <MixedVirtualGrid class="@IconSize.CssClass() @( _editMode ? "editing" : "" )">
    Microsoft's Razor SDK reports RZ9986 (or CS1003) for those. The shadow copy turns each such value into one
    interpolated string, which both compilers read the same way:
        <MixedVirtualGrid class=@($"{IconSize.CssClass()} {( _editMode ? "editing" : "" )}")>
    Only tags whose name starts with a capital (components) are touched; plain HTML-like tags already work.
    The whole tree is copied (not just the razor files) because Sandbox.Generator names components from their path
    under the project folder. Sandbox stays unedited: only the shadow copy changes, and the editor compile still checks the originals.
    Roleplay razor is never rewritten, so its own mistakes still fail the analyzer build.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/AnalyzerBuild/ShadowRazor.ps1 -Code Code -Out .data_drn/build/platform/shadow
    Then build Tools/AnalyzerBuild with -p:DrnCode=<Out>.
#>
param(
    [Parameter(Mandatory)] [string]$Code,
    [Parameter(Mandatory)] [string]$Out
)
$ErrorActionPreference = 'Stop'
$codeRoot = (Resolve-Path $Code).Path.TrimEnd('\') + '\'
if (Test-Path $Out) { Remove-Item -Recurse -Force $Out }
New-Item -ItemType Directory -Force $Out | Out-Null

# Reads one C# expression after '@' starting at $i: @( balanced ) or an identifier chain with calls and indexers.
function Read-Expression([string]$s, [int]$i) {
    $start = $i
    if ($s[$i] -eq '(') {
        $depth = 0; $quote = $null
        for (; $i -lt $s.Length; $i++) {
            $c = $s[$i]
            if ($quote) { if ($c -eq '\') { $i++ } elseif ($c -eq $quote) { $quote = $null }; continue }
            if ($c -eq '"' -or $c -eq "'") { $quote = $c; continue }
            if ($c -eq '(') { $depth++ } elseif ($c -eq ')') { $depth--; if ($depth -eq 0) { return @($s.Substring($start, $i - $start + 1), ($i + 1)) } }
        }
        throw "unbalanced @( in attribute value: $s"
    }
    while ($i -lt $s.Length) {
        if ($s[$i] -match '[\w.]') { $i++; continue }
        if ($s[$i] -eq '(' -or $s[$i] -eq '[') {
            $open = $s[$i]; $close = if ($open -eq '(') { ')' } else { ']' }; $depth = 0
            for (; $i -lt $s.Length; $i++) {
                if ($s[$i] -eq $open) { $depth++ } elseif ($s[$i] -eq $close) { $depth--; if ($depth -eq 0) { $i++; break } }
            }
            continue
        }
        break
    }
    return @($s.Substring($start, $i - $start).TrimEnd('.'), ($start + $s.Substring($start, $i - $start).TrimEnd('.').Length))
}

# Turns a mixed attribute value into @($"...{expr}...").
function Convert-Value([string]$v) {
    $sb = New-Object System.Text.StringBuilder
    $i = 0
    while ($i -lt $v.Length) {
        $c = $v[$i]
        if ($c -eq '@' -and $i + 1 -lt $v.Length -and $v[$i + 1] -ne '@') {
            $r = Read-Expression $v ($i + 1)
            [void]$sb.Append('{').Append($r[0]).Append('}')
            $i = $r[1]; continue
        }
        if ($c -eq '@') { [void]$sb.Append('@'); $i += 2; continue }
        if ($c -eq '{') { [void]$sb.Append('{{') } elseif ($c -eq '}') { [void]$sb.Append('}}') }
        elseif ($c -eq '"') { [void]$sb.Append('\"') } elseif ($c -eq '\') { [void]$sb.Append('\\') }
        else { [void]$sb.Append($c) }
        $i++
    }
    return '@($"' + $sb.ToString() + '")'
}

# Scans one component tag's attribute list and rewrites quoted values that mix text and an @expression.
function Convert-Tag([string]$tag) {
    $sb = New-Object System.Text.StringBuilder
    $i = 0
    while ($i -lt $tag.Length) {
        if ($tag[$i] -eq '=' -and $i + 1 -lt $tag.Length -and $tag[$i + 1] -eq '"') {
            # Find the closing quote, skipping quotes inside @( ... ).
            $j = $i + 2; $depth = 0; $inner = $null
            for (; $j -lt $tag.Length; $j++) {
                $c = $tag[$j]
                if ($inner) { if ($c -eq '\') { $j++ } elseif ($c -eq $inner) { $inner = $null }; continue }
                if ($depth -gt 0 -and ($c -eq '"' -or $c -eq "'")) { $inner = $c; continue }
                if ($c -eq '(' -and $depth -eq 0 -and $j -gt 0 -and $tag[$j - 1] -eq '@') { $depth = 1; continue }
                if ($depth -gt 0) { if ($c -eq '(') { $depth++ } elseif ($c -eq ')') { $depth-- }; continue }
                if ($c -eq '"') { break }
            }
            $value = $tag.Substring($i + 2, $j - $i - 2)
            $single = $value -match '^@(\([\s\S]*\)|[\w.]+(\([^()]*\))?)$'
            if ($value.Contains('@') -and -not $single -and -not $value.StartsWith('@@')) {
                [void]$sb.Append('=').Append((Convert-Value $value))
                $script:changed++
            } else {
                [void]$sb.Append($tag.Substring($i, $j - $i + 1))
            }
            $i = $j + 1; continue
        }
        [void]$sb.Append($tag[$i]); $i++
    }
    return $sb.ToString()
}

robocopy $codeRoot.TrimEnd('\') $Out /E /XD obj bin /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "copying Code to $Out failed (robocopy $LASTEXITCODE)" }
$global:LASTEXITCODE = 0
$files = Get-ChildItem -Recurse -File -Filter *.razor $codeRoot |
    Where-Object { $_.FullName.Substring($codeRoot.Length) -notmatch '^(Roleplay|obj|bin)\\' }
$total = 0
foreach ($file in $files) {
    $rel = $file.FullName.Substring($codeRoot.Length)
    $text = [IO.File]::ReadAllText($file.FullName)
    $script:changed = 0
    # A component tag: '<' + capitalised name, up to the '>' that is not inside a quoted value or @( ).
    $result = [regex]::Replace($text, '<[A-Z][\w.]*(?:[^<>"]|"[^"]*"|@\((?:[^()]|\([^()]*\))*\))*>', { param($m) Convert-Tag $m.Value })
    $total += $script:changed
    $dest = Join-Path $Out $rel
    [IO.File]::WriteAllText($dest, $result, (New-Object System.Text.UTF8Encoding $false))
    if ($script:changed) { Write-Output "[shadow razor] $rel : $($script:changed) mixed component attribute(s) rewritten" }
}
Write-Output "[shadow razor] $($files.Count) inherited .razor files checked, $total attribute(s) rewritten"
