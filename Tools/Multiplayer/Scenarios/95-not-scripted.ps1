# Rows asked of Multiplayer that these scripts do not prove, with the reason. Listed in every run so none is taken as passed.
# A row already reported by an earlier scenario in this run is left out.
$reasons = [ordered]@{
    'KEYS'    = @('needs a person with real keys, mouse, voice or eyes on a client',
 'D-01 D-09 R-30 R-35 R-49 R-63 U1-07 U1-12 U1-29 U1-31 U1-32 U1-36 U1-39 U2-19 U3-21 U3-22 U3-27 U3-39 U3-50 U4-16 U4-29 U4-30 U5-08 U5-11 U5-12 U5-13 U5-24 U5-26 U5-28 U5-29 U5-39 U5-43 U5-44 U5-51 U5-52 U5-53 U6-11 U6-18 U6-24 U6-31 U6-34 U6-40 U6-44 U1-09 U5-18 U6-32')
    'STAFF'   = @('needs a real staff account; test accounts are refused',
 'H1-19 P-30 R-40 R-54 U1-42 U3-38 U3-40 U4-31 U4-32 U5-19 U5-31 U5-50 U6-41 P-29 P-33 R-43 U3-17 U3-52 U5-15')
    'RELEASE' = @('release, load, performance or rehearsal work, not two players on one PC',
 'D-79 D-80 H1-16 H1-17 U4-43 U5-17 U5-58 U5-62 U5-64 U6-06 U6-45 U3-35')
    'SETUP'   = @('no script yet: needs a role, a map site or steps nobody has written',
 'B-05 B-24 B-50 D-41 P-28 R-06 U1-06 U1-20 U2-11 U3-15 U5-22 U5-23 U6-21 U6-36 U2-36')
}
$done = @($Mp.Results | ForEach-Object { $_.Rows -split ',' })
foreach ($status in $reasons.Keys) {
    $why, $rows = $reasons[$status]
    $left = @($rows -split ' ' | Where-Object { $done -notcontains $_ })
    if ($left) { Add-Result $status ($left -join ',') $why '' }
}
