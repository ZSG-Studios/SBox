# Dot-source, after Common.ps1. Compiled files (*_c) of Buildkit's tools that a fetch made outdated.
# An editor compiles them, git and the lock don't know them, and a fetch gives every source a new time. So the fetch
# writes down each compiled file whose source it changes, with its checksum. Such a file counts as outdated until an
# editor has written it again: other content, or a write time after the fetch. Deleting it settles it too, because the
# release checks refuse a compiled file that is absent.
# The list lies in .sbox, beside the editor's own cache, and not in .data_drn: Tools/Clean-Data.ps1 would forget it.

$AddonRawSource = '\.(fbx|obj|dmx|png|tga|jpe?g|psd|tif|exr|hdr|wav|mp3|ogg|flac)$'
function Get-OutdatedList([string]$Project) { Join-Path $Project '.sbox/drn_outdated_compiled.txt' }

# Every compiled file a fetch ever outdated, as objects with Path (Assets/...), Hash, Time (of the fetch, UTC ticks), Source.
function Read-OutdatedList([string]$Project) {
    $list = Get-OutdatedList $Project
    if (!(Test-Path -LiteralPath $list)) { return }
    foreach ($line in [IO.File]::ReadAllLines($list)) {
        if (!$line -or $line.StartsWith('#')) { continue }
        $hash, $time, $path, $source = $line -split '  ', 4
        if (!$source) { throw "$list has a line that can't be read: $line" }
        [pscustomobject]@{ Path = $path; Hash = $hash; Time = $time; Source = $source }
    }
}

# What is still outdated in the project itself.
function Get-OutdatedCompiled([string]$Project) {
    foreach ($row in Read-OutdatedList $Project) {
        $at = Join-Path $Project $row.Path
        if ((Test-Path -LiteralPath $at) -and [IO.File]::GetLastWriteTimeUtc($at).Ticks -le [long]$row.Time -and (Get-SandboxHash $at) -eq $row.Hash) { $row }
    }
}

# What is outdated in a copy of the project's Assets somewhere else, such as an upload folder. File times say nothing
# there, so content decides. Content the project's editor has made again since the fetch is fine.
function Get-OutdatedCopies([string]$Project, [string]$Assets) {
    foreach ($row in Read-OutdatedList $Project) {
        $copy = Join-Path $Assets $row.Path.Substring(7)
        if (!(Test-Path -LiteralPath $copy) -or (Get-SandboxHash $copy) -ne $row.Hash) { continue }
        $own = Join-Path $Project $row.Path
        if ((Test-Path -LiteralPath $own) -and [IO.File]::GetLastWriteTimeUtc($own).Ticks -gt [long]$row.Time -and (Get-SandboxHash $own) -eq $row.Hash) { continue }
        $row
    }
}

# Call it before the sources are written. $Changed: sources that get other content or go away, as Assets/... paths.
# A model, material or other compiled source outdates its own compiled file. A picture, mesh or sound outdates every
# compiled file of the tools that names it, which is how the compiler records what it read.
function Add-OutdatedCompiled([string]$Project, [string[]]$Changed, [string[]]$Folders, [DateTime]$When = [DateTime]::UtcNow) {
    $rows = [ordered]@{}
    # Earlier ones stay, rebuilt or not: an upload folder may still hold the old copy.
    foreach ($row in Read-OutdatedList $Project) { $rows["$($row.Path) $($row.Hash)"] = $row }
    $hit = [ordered]@{}
    foreach ($source in $Changed) { if (Test-Path -LiteralPath (Join-Path $Project "${source}_c")) { $hit["${source}_c"] = $source } }
    $raw = @($Changed | Where-Object { $_ -match $AddonRawSource })
    if ($raw.Count) {
        $names = @($raw | ForEach-Object { $_.Substring(7).ToLowerInvariant() })
        $latin = [Text.Encoding]::GetEncoding(28591)
        $base = (Resolve-Path -LiteralPath $Project).Path.TrimEnd('\') + '\'
        foreach ($folder in $Folders) {
            $at = Join-Path $base "Assets\$($folder.Replace('/', '\'))"
            if (!(Test-Path -LiteralPath $at)) { continue }
            foreach ($file in [IO.Directory]::EnumerateFiles($at, '*_c', 'AllDirectories')) {
                $path = $file.Substring($base.Length).Replace('\', '/')
                if ($hit.Contains($path)) { continue }
                $text = $latin.GetString([IO.File]::ReadAllBytes($file)).ToLowerInvariant()
                for ($i = 0; $i -lt $names.Count; $i++) {
                    if ($text.IndexOf($names[$i], [StringComparison]::Ordinal) -ge 0) { $hit[$path] = $raw[$i]; break }
                }
            }
        }
    }
    foreach ($path in $hit.Keys) {
        # A file still outdated from an earlier fetch only gets the newer time.
        $hash = Get-SandboxHash (Join-Path $Project $path)
        $rows["$path $hash"] = [pscustomobject]@{ Path = $path; Hash = $hash; Time = $When.Ticks; Source = $hit[$path] }
    }
    $list = Get-OutdatedList $Project
    if (!$rows.Count) { return }
    $null = [IO.Directory]::CreateDirectory((Split-Path $list))
    $lines = @('# Compiled files a fetch made older than their source. Written by Tools/Sandbox/Get-Addons.ps1; never edit by hand.', '# <sha256>  <time of the fetch>  <compiled file>  <changed source>')
    $lines += @($rows.Values | ForEach-Object { "$($_.Hash)  $($_.Time)  $($_.Path)  $($_.Source)" })
    [IO.File]::WriteAllText($list, ($lines -join "`n") + "`n", (New-Object Text.UTF8Encoding $false))
}
