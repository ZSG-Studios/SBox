# Compiled resources for a staged copy of HEAD (dot-source it). sbox-server compiles code, not resources, and *_c files
# are gitignored, so a stage takes them from an editor's compile output. Only output that matches HEAD is used:
#   - a resource's <file>_c is taken only if the compile folder's own <file> is byte-identical to HEAD's (otherwise it
#     was compiled from another version). File times are no guide: snapshots rewrite sources without recompiling, and
#     the REDI input CRC in a _c is not a plain CRC32 of the source, so it is not used either;
#   - every committed resource of a compiled type that has no such _c is reported, so callers fail loudly instead of
#     shipping whatever an interrupted editor left behind (Release Audit, 2026-12-19: bldg_p373.drnprop and two outfit
#     prefabs had no _c after an editor was stopped mid-compile).
# Compiled types: every extension that has a _c anywhere in the compile folder or the stage.

function Copy-CompiledResources([string]$From, [string]$StageAssets) {
    $result = [pscustomobject]@{ Copied = 0; Missing = New-Object System.Collections.Generic.List[string]; Stale = New-Object System.Collections.Generic.List[string] }
    $fromFull = if ($From -and (Test-Path -LiteralPath $From)) { (Resolve-Path -LiteralPath $From).Path.TrimEnd('\') + '\' } else { $null }
    $stageFull = (Resolve-Path -LiteralPath $StageAssets).Path.TrimEnd('\') + '\'
    $stageFiles = @(Get-ChildItem -LiteralPath $StageAssets -Recurse -File -Force)
    $fromC = @()
    if ($fromFull) { $fromC = @(Get-ChildItem -LiteralPath $From -Recurse -File -Force -Filter '*_c') }
    $types = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($f in @($fromC) + @($stageFiles | Where-Object { $_.Name -like '*_c' })) { [void]$types.Add([IO.Path]::GetExtension($f.FullName.Substring(0, $f.FullName.Length - 2))) }
    $md5 = [Security.Cryptography.MD5]::Create()
    try {
        foreach ($src in $stageFiles) {
            if ($src.Name -like '*_c' -or -not $types.Contains($src.Extension)) { continue }
            $rel = $src.FullName.Substring($stageFull.Length)
            if (Test-Path -LiteralPath "$($src.FullName)_c") { continue }   # committed _c (Sandbox's compiled-only assets)
            $ok = $false
            if ($fromFull) {
                $theirSrc = Join-Path $fromFull $rel
                $theirC = "$theirSrc`_c"
                if ((Test-Path -LiteralPath $theirC) -and (Test-Path -LiteralPath $theirSrc)) {
                    $same = [BitConverter]::ToString($md5.ComputeHash([IO.File]::ReadAllBytes($theirSrc))) -eq [BitConverter]::ToString($md5.ComputeHash([IO.File]::ReadAllBytes($src.FullName)))
                    if ($same) { Copy-Item -LiteralPath $theirC -Destination "$($src.FullName)_c"; $result.Copied++; $ok = $true }
                    else { $result.Stale.Add($rel.Replace('\', '/') + ' (compiled from another version)') }
                }
            }
            if (-not $ok) { $result.Missing.Add($rel.Replace('\', '/')) }
        }
    } finally { $md5.Dispose() }
    # Generated or child resources with no source of their own (textures, sub-resources) come along when present.
    if ($fromFull) {
        foreach ($c in $fromC) {
            $rel = $c.FullName.Substring($fromFull.Length)
            $dest = Join-Path $stageFull $rel
            $srcRel = $rel.Substring(0, $rel.Length - 2)
            if ((Test-Path -LiteralPath $dest) -or (Test-Path -LiteralPath (Join-Path $stageFull $srcRel))) { continue }
            $null = New-Item -ItemType Directory -Force (Split-Path $dest)
            Copy-Item -LiteralPath $c.FullName -Destination $dest
            $result.Copied++
        }
    }
    $result
}
