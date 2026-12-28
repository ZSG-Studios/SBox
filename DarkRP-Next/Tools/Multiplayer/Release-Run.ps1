# The release test, in order: join (only B, a picture every second), main (both players), bundle (the server bundle).
# It stops after join so its pictures can be sent; go on with -From main. Each part's results are kept in
# .data_drn\runs\multiplayer\release\<part>.
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Release-Run.ps1
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Release-Run.ps1 -From main
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Release-Run.ps1 -From open
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Release-Run.ps1 -Plan
param([ValidateSet('join', 'main', 'bundle', 'open')][string]$From = 'join', [switch]$Plan)
$ErrorActionPreference = 'Stop'
# First what the user needs soonest (24 December), then the rest of the list.
$steps = 'Scenarios\10-join,Scenarios\20-money,Open\17-protection,Open\15-sharing,Open\71-prop-damage,Open\75-return,' +
    'Open\72-build-rules,Open\05-party,Open\25-spectate,Open\30-property,Open\35-vests,Open\45-mail,Open\55-vehicles,Open\60-passengers,Open\70-sign-surface,Open\90-old-save'
$parts = @(
    @{ Name = 'join'; File = 'Join-B.ps1'; Arguments = @() }
    @{ Name = 'main'; File = 'Run.ps1'; Arguments = @('-Files', $steps) }
    @{ Name = 'bundle'; File = 'Bundle.ps1'; Arguments = @() }
    # Only what 24 December's stopped run left open, on one server: B's first join in pictures, then these steps.
    @{ Name = 'open'; File = 'Run.ps1'; Arguments = @('-JoinPictures', '-Files', 'Open\21-death-cash,Open\17-protection,Open\15-sharing,Open\71-prop-damage,Open\75-return') }
)
$todo = @(if ($From -eq 'join') { $parts[0] } elseif ($From -eq 'main') { $parts[1, 2] } elseif ($From -eq 'open') { $parts[3] } else { $parts[2] })
$out = "$(Split-Path (Split-Path $PSScriptRoot))\.data_drn\runs\multiplayer"
if ($Plan) {
    foreach ($p in $parts) { "$($p.Name): $($p.File) $($p.Arguments -join ' ')" }
    & "$PSScriptRoot\Run.ps1" -Files $steps -Plan
    return
}
# Physical memory and page file together: MAIN's rule.
$free = (Get-CimInstance Win32_OperatingSystem).FreeVirtualMemory / 1MB
if ($free -lt 10) { "Not started: $([math]::Round($free, 1)) GB of commit memory free, 10 needed."; exit 2 }
$failed = @()
foreach ($p in $todo) {
    "=== $($p.Name)  $(Get-Date -Format HH:mm)"
    $arguments = $p.Arguments
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\$($p.File)" @arguments
    $code = $LASTEXITCODE
    if ($code -eq 3) { exit 3 }
    if ($code) { $failed += $p.Name }
    $kept = "$out\release\$($p.Name)"
    Remove-Item -LiteralPath $kept -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath "$out\results") {
        $null = New-Item -ItemType Directory -Force "$out\release"
        Copy-Item -LiteralPath "$out\results" $kept -Recurse
    }
}
"=== end $(Get-Date -Format HH:mm). $(if ($failed) { "With failed checks: $($failed -join ', ')" } else { 'No failed checks.' }) Results: $out\release"
if ($failed) { exit 1 }
