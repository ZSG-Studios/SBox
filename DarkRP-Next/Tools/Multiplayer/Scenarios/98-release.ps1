# Rows: H1-01, U1-05, U6-06, U5-17, U6-45. Release checks around the run: the dedicated server's start log, the client's
# system scene, the client artifact check on the copy this run uses, and a controlled install checked file by file.
# Nothing is published.
$lines = @(Get-ServerLog)
$fatal = @($lines | Where-Object { $_ -match 'error CS\d|Failed to load startup scene|game\.load fail|[Mm]issing prefab' })
Check 'H1-01' 'the dedicated server started its staged project without compile, load or prefab errors' ((Get-ServerLog 0 'stores placed on') -and $fatal.Count -eq 0) (($fatal | Select-Object -First 5) -join ' / ')
$errors = @($lines | Where-Object { $_ -match 'Exception|\berror\b' })
if ($errors.Count) { See 'H1-01' "$($errors.Count) error or exception lines in the server log, first: $(($errors | Select-Object -First 3) -join ' / ')" }

Check 'U1-05' 'A is joined' (Restart-Client A) ''
Start-Sleep 8
foreach ($type in 'CameraComponent', 'HudLayer', 'SpawnMenuHost', 'DrnPlayerHud') {
    Expect 'U1-05' "the running client has a $type" (Ask A "find($type).count") '^[1-9]'
}
See 'U1-05' 'Camera, post-processing and gameplay services look right on screen: needs a person.'

$out = & "$($Mp.Repo)\Tools\Release\Test-ClientArtifact.ps1" -Code "$($Mp.Stage)\Code" -OutputRoot "$($Mp.Stage)\artifact" -SboxDir $Mp.Engine
Check 'U6-06' 'the client artifact carries no server code' ($LASTEXITCODE -eq 0) (($out | Select-Object -Last 4) -join ' / ')

$work = "$($Mp.Stage)\install"
$out = & "$($Mp.Repo)\Tools\Ops\Backup-DrnData.ps1" -Source $Mp.Repo -Kind Install -OutDir "$work\release"
$made = $LASTEXITCODE -eq 0
Check 'U5-17' 'the release files are copied with a hash manifest' $made (($out | Select-Object -Last 3) -join ' / ')
if ($made) {
    $release = @(Get-ChildItem "$work\release" -Directory)[0].FullName
    $out = & "$($Mp.Repo)\Tools\Ops\Restore-DrnData.ps1" -Backup $release -Target "$work\server" -Force
    Check 'U5-17,U6-45' 'a clean install from those files' ($LASTEXITCODE -eq 0) (($out | Select-Object -Last 3) -join ' / ')
    $out = & "$($Mp.Repo)\Tools\Ops\Test-DrnInstall.ps1" -InstallRoot "$work\server" -Manifest "$release\manifest.json"
    Check 'U5-17,U6-45' 'the install matches the release hashes and passes the install check' ($LASTEXITCODE -eq 0) (($out | Select-String 'ERROR|errors') -join ' / ')
}
See 'U6-06' 'The 31 live checks are Docs/QA/LocalRun-Checklist.md rows; this covers only the packaged client artifact check.'
