# SCSS arithmetic lint (QA, 2026-12-18, asked by Theme for Scoreboard's finding).
# s&box's stylesheet parser substitutes $variables but never evaluates arithmetic outside calc(): `width: $drn-tile-size * 5`
# arrives as "64px * 5" and the property is silently dropped, while `calc( $drn-tile-size * 5 )` works.
# Flags, in Code/Roleplay/**/*.scss outside comments and calc( ... ) (mixin bodies and $variable definitions included):
#   - a $token next to *, /, + or - with a number or another $token   ($a * 5, $a / 2, $a + $b, $a - 4px)
#   - a number with * or / before a $token                             (5 * $a, 2/$a)
#   - a negated token                                                    (-$a)
# A hyphen inside a name ($drn-space-sm) is part of the token: a minus counts only with whitespace on both sides, or,
# for a negation, at a value start or after whitespace, '(' , ',' or ':'.
# Usage: Tools/ScssArithmeticLint.ps1 [-Root <dir>]   exit 1 and one line per hit when anything is found.
param([string]$Root = (Join-Path (Split-Path $PSScriptRoot) 'Code/Roleplay'))
$ErrorActionPreference = 'Stop'

# Blank out calc( ... ) bodies (nested parentheses included), keeping every other character and the line breaks.
function Remove-Calc([string]$text) {
    $out = New-Object System.Text.StringBuilder $text.Length
    $i = 0
    while ($i -lt $text.Length) {
        $m = [regex]::Match($text.Substring($i), '^calc\s*\(', 'IgnoreCase')
        if (($i -eq 0 -or $text[$i - 1] -notmatch '[\w-]') -and $m.Success) {
            $depth = 0
            $j = $i + $m.Length - 1
            for (; $j -lt $text.Length; $j++) {
                if ($text[$j] -eq '(') { $depth++ } elseif ($text[$j] -eq ')') { $depth--; if ($depth -eq 0) { break } }
            }
            for ($k = $i; $k -le [Math]::Min($j, $text.Length - 1); $k++) { [void]$out.Append($(if ($text[$k] -eq "`n") { "`n" } else { ' ' })) }
            $i = $j + 1
            continue
        }
        [void]$out.Append($text[$i])
        $i++
    }
    $out.ToString()
}

$token = '\$[A-Za-z_][\w-]*'
$operand = "(?:$token|\.?\d)"
$rules = @(
    @{ Name = 'token * / + with a number or token'; Pattern = "$token\s*[*/+]\s*$operand" },
    @{ Name = 'token - number or token'; Pattern = "$token\s+-\s+$operand" },
    @{ Name = 'number * or / before a token'; Pattern = "(?:\d[\w%]*|\))\s*[*/]\s*$token" },
    @{ Name = 'number + or - before a token'; Pattern = "\d[\w%]*\s+[+-]\s+$token" },
    @{ Name = 'negated token'; Pattern = "(?:^|[\s(,:])-$token" }
)

$hits = 0
foreach ($file in Get-ChildItem -LiteralPath $Root -Recurse -Filter *.scss -File) {
    $text = [IO.File]::ReadAllText($file.FullName)
    # Block comments and url(...) keep their line breaks only; then // line comments go.
    $text = [regex]::Replace($text, '(?s)/\*.*?\*/', { param($m) [regex]::Replace($m.Value, '[^\n]', ' ') })
    $text = [regex]::Replace($text, '(?i)url\([^)]*\)', { param($m) ' ' * $m.Length })
    $text = [regex]::Replace($text, '//[^\n]*', '')
    $text = Remove-Calc $text
    $lines = $text -split "`n"
    $raw = [IO.File]::ReadAllLines($file.FullName)
    for ($n = 0; $n -lt $lines.Count; $n++) {
        foreach ($rule in $rules) {
            if ($lines[$n] -match $rule.Pattern) {
                $rel = $file.FullName.Substring((Split-Path $Root).Length + 1) -replace '\\', '/'
                $source = if ($n -lt $raw.Count) { $raw[$n].Trim() } else { '' }
                Write-Output "[scss] $rel($($n + 1)): $($rule.Name) outside calc(): $source"
                $hits++
                break
            }
        }
    }
}
if ($hits) { Write-Output "[scss] $hits SCSS arithmetic hit(s) outside calc(): s&box drops these properties silently; wrap them in calc( ... )."; exit 1 }
Write-Output '[scss] no SCSS arithmetic outside calc()'
exit 0
