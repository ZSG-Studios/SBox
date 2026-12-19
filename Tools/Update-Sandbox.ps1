<#
.SYNOPSIS
    Keeps the inherited Sandbox gamemode an unedited, quickly updatable core layer. Works in Windows PowerShell 5.1
    and PowerShell 7.

.DESCRIPTION
    DarkRP Next compiles Facepunch's Sandbox gamemode into the same assembly as Code/Roleplay (Roleplay extends
    Sandbox's partial types such as GameManager), so Sandbox is vendored in place: the upstream Code/, Editor/,
    Assets/ and Localization/ files sit at the same paths in this repository. Everything DarkRP Next adds lives
    elsewhere (Code/Roleplay, our own scenes, assets, drn_* localization files) and never edits an upstream file.

    The upstream copy is the Sandbox addon shipped with the released Steam s&box (addons/sandbox), which always
    matches the installed engine. Tools/SandboxCore/upstream.manifest records every upstream file this repository
    mirrors, with a hash of its content (text files compared with CRLF normalised to LF, as git stores them).

    Modes:
      Check     (default) fails if any mirrored file was edited or deleted, or a file was added inside the
                Sandbox code area (Code/ outside Code/Roleplay, Editor/). Needs only the repository.
      Drift     read-only: lists how this repository differs from the live upstream copy (-Source).
      Probe     read-only: compiles our Code/Roleplay on top of the pristine upstream Code/ in
                %TEMP%/drn-<Role>/sandbox-probe with the engine's own compiler (Tools/EditorCompile), so a role
                can see whether its code still works once the Sandbox edits are gone.
      Manifest  rewrites the manifest from -Source without touching any other file.
      Update    replaces every mirrored file from -Source, deletes files the previous manifest listed that
                upstream removed, and rewrites the manifest. Files DarkRP Next owns are never touched; files
                added inside the Sandbox code area are reported, not deleted.
      Apply     the whole update in one command (Sandbox Core only; Docs/Team/SandboxUpdate.md): stops if the
                installed package is the one the manifest records (-Force to redo), then Probe, Update, stops on
                files added in the Sandbox code area, Tools/PreReport.ps1 -Role <Role> -Tests, and commits exactly
                the mirrored paths and the manifest by path (never anything else in the shared index). On any
                failure after Update it puts exactly those paths back to HEAD. -NoCommit leaves the result
                uncommitted for review.

    Excluded from the mirror: anything the repository's .gitignore ignores (asked from git itself, so its
    exceptions for compiled upstream files, such as weapon animations and the buggy model, are mirrored), *.shader_c
    (Shaders role, rewritten by the editor), *.meta (the editor generates them, even inside the Steam addon) and the upstream project files (.sbproj, csproj, docs). To mirror
    another compiled-only upstream file, add a "!path" exception to .gitignore and run -Mode Update.
    Update never deletes a file upstream still ships; it only deletes what upstream itself removed.

    Patch hooks (CLAUDE.md "Sandbox patch hooks"): Tools/SandboxCore/patches/*.patch are applied in name order on top
    of upstream. Update and Probe apply them to the new upstream first and stop with the tree untouched if one no
    longer applies. Check and Drift accept a patched file only if removing exactly the listed patches gives back
    the upstream bytes, so any other edit (outside or inside a patch) still fails. The manifest stays upstream.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Update-Sandbox.ps1
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Update-Sandbox.ps1 -Mode Apply
#>
param(
    [ValidateSet('Check', 'Drift', 'Probe', 'Manifest', 'Update', 'Apply')]
    [string]$Mode = 'Check',
    [string]$Role = 'sandboxcore',
    [string]$Source = 'C:/Program Files (x86)/Steam/steamapps/common/sbox/addons/sandbox',
    [string]$Manifest,
    [switch]$Force,
    [switch]$NoCommit
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (!$Manifest) { $Manifest = Join-Path $PSScriptRoot 'SandboxCore/upstream.manifest' }
$folders = 'Code', 'Editor', 'Assets', 'Localization'

# Paths in the Sandbox code area that belong to DarkRP Next (project files the editor generates, our code).
function Test-OwnArea([string]$Path) {
    return $Path -match '^Code/Roleplay/' -or $Path -match '^(Code|Editor)/[^/]+\.csproj$' -or
        $Path -match '^(Code|Editor)/Properties/' -or $Path -match '^(Code|Editor)/(obj|bin)/'
}
function Test-CodeArea([string]$Path) { return $Path -match '^(Code|Editor)/' -and !(Test-OwnArea $Path) }

$sha = [Security.Cryptography.SHA256]::Create()
# Same view of text as git with "* text=auto": a file with no NUL byte in its first 8000 bytes is text, stored with LF.
function Get-NormalBytes([string]$File) {
    $bytes = [IO.File]::ReadAllBytes($File)
    $probe = [Math]::Min($bytes.Length, 8000)
    for ($i = 0; $i -lt $probe; $i++) { if ($bytes[$i] -eq 0) { return $bytes } }
    $out = New-Object IO.MemoryStream
    for ($i = 0; $i -lt $bytes.Length; $i++) {
        if ($bytes[$i] -eq 13 -and $i + 1 -lt $bytes.Length -and $bytes[$i + 1] -eq 10) { continue }
        $out.WriteByte($bytes[$i])
    }
    return $out.ToArray()
}
function Get-ContentHash([string]$File) {
    return ([BitConverter]::ToString($sha.ComputeHash((Get-NormalBytes $File))) -replace '-', '').ToLowerInvariant()
}

# The upstream file set: every file under the mirrored folders that this repository would track.
function Get-UpstreamFiles {
    if (!(Test-Path (Join-Path $Source 'sandbox.sbproj'))) { throw "Sandbox upstream not found at $Source" }
    $all = New-Object Collections.Generic.List[string]
    foreach ($folder in $folders) {
        $base = Join-Path $Source $folder
        if (!(Test-Path $base)) { continue }
        $prefix = (Resolve-Path $base).Path.TrimEnd('\', '/').Length + 1
        foreach ($f in Get-ChildItem -LiteralPath $base -Recurse -File -Force) {
            $rel = "$folder/" + ($f.FullName.Substring($prefix) -replace '\\', '/')
            # *.meta: the editor writes them next to assets, even inside the Steam addon (649 appeared there on
            # 2026-12-18 with the package unchanged), so they are never upstream content.
            if ($rel -match '\.shader_c$' -or $rel -match '/(obj|bin)/' -or $rel -match '\.csproj$' -or $rel -match '\.meta$') { continue }
            $all.Add($rel)
        }
    }
    # The repository's own .gitignore decides what is mirrored (compiled *_c files are ignored except the exceptions
    # listed there: weapon animations, the buggy model...). Asking git keeps this in step with every new exception.
    $ignored = Get-IgnoredPaths $all
    return @($all | Where-Object { !$ignored.Contains($_) } | Sort-Object)
}

# Which of these repository-relative paths the repository's .gitignore ignores (paths need not exist locally).
function Get-IgnoredPaths([string[]]$Paths) {
    $set = New-Object 'Collections.Generic.HashSet[string]'
    if (!$Paths.Count) { return , $set }
    $list = Join-Path ([IO.Path]::GetTempPath()) ("drn-sandbox-ignore-{0}.txt" -f [Guid]::NewGuid().ToString('N'))
    try {
        # LF only: git reads a CRLF line as a path ending in "\r", which no ignore rule matches.
        [IO.File]::WriteAllText($list, (($Paths -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
        Push-Location $root
        # check-ignore refuses literal pathspecs, which -Mode Apply sets for its own git calls.
        $literal = $env:GIT_LITERAL_PATHSPECS
        Remove-Item Env:GIT_LITERAL_PATHSPECS -ErrorAction SilentlyContinue
        try {
            # --no-index: judge by the rules alone, also for files that are tracked or absent here.
            $out = @(cmd /c "git -c core.quotePath=false check-ignore --no-index --stdin < `"$list`"")
            if ($LASTEXITCODE -gt 1) { throw "git check-ignore failed ($LASTEXITCODE)" }
        } finally {
            Pop-Location
            if ($literal) { $env:GIT_LITERAL_PATHSPECS = $literal }
        }
        foreach ($p in $out) { if ($p) { $null = $set.Add(($p -replace '\\', '/')) } }
    } finally { Remove-Item -LiteralPath $list -ErrorAction SilentlyContinue }
    return , $set
}

function Read-Manifest {
    if (!(Test-Path $Manifest)) { throw "No manifest at $Manifest (run -Mode Manifest or -Mode Update first)" }
    $map = [ordered]@{}
    foreach ($line in [IO.File]::ReadAllLines($Manifest)) {
        if ($line -match '^#' -or !$line.Trim()) { continue }
        $hash, $path = $line -split '  ', 2
        $map[$path] = $hash
    }
    return $map
}

function Write-Manifest([string[]]$Files) {
    $stamp = Join-Path $Source '.bin/package.facepunch.sandbox.sha256'
    $version = if (Test-Path $stamp) { ([BitConverter]::ToString([IO.File]::ReadAllBytes($stamp)) -replace '-', '').ToLowerInvariant() } else { 'unknown' }
    $lines = New-Object Collections.Generic.List[string]
    $lines.Add('# Sandbox upstream mirror. Generated by Tools/Update-Sandbox.ps1; never edit by hand.')
    $lines.Add("# source: Steam s&box addons/sandbox, package sha256 $version, taken $((Get-Date).ToString('yyyy-MM-dd'))")
    foreach ($f in $Files) { $lines.Add((Get-ContentHash (Join-Path $Source $f)) + '  ' + $f) }
    $null = New-Item -ItemType Directory -Force (Split-Path $Manifest)
    [IO.File]::WriteAllLines($Manifest, [string[]]$lines, (New-Object Text.UTF8Encoding $false))
    Write-Output "Manifest: $($Files.Count) upstream files, package $version"
}

# Files present in the Sandbox code area of this repository (tracked or not, but not git-ignored).
function Get-LocalCodeArea {
    Push-Location $root
    try {
        $files = @(git ls-files --cached --others --exclude-standard -- Code Editor) | ForEach-Object { $_ -replace '\\', '/' }
    } finally { Pop-Location }
    return @($files | Where-Object { (Test-CodeArea $_) -and (Test-Path -LiteralPath (Join-Path $root $_)) })
}

# Sandbox patch hooks (CLAUDE.md, "Sandbox patch hooks"): Tools/SandboxCore/patches/*.patch, applied in name order
# on top of upstream. The manifest keeps describing upstream; a patched file counts as unedited only if removing
# exactly the listed patches gives back the upstream bytes.
$patchDir = Join-Path $PSScriptRoot 'SandboxCore/patches'
function Get-Patches {
    if (!(Test-Path $patchDir)) { return @() }
    return @(Get-ChildItem -LiteralPath $patchDir -Filter '*.patch' -File | Sort-Object Name | ForEach-Object FullName)
}
function Get-PatchedPaths {
    $paths = New-Object 'Collections.Generic.List[string]'
    foreach ($p in Get-Patches) {
        foreach ($line in [IO.File]::ReadAllLines($p)) {
            if ($line -match '^\+\+\+ b/(.+?)\s*$' -and !$paths.Contains($Matches[1])) { $paths.Add($Matches[1]) }
        }
    }
    return , $paths
}
# Applies (or with -Reverse removes, last patch first) every patch inside $Dir, which holds the files at their
# repository paths. Returns the name of the first patch that doesn't apply, or $null.
function Invoke-Patches([string]$Dir, [switch]$Reverse) {
    $patches = @(Get-Patches)
    if ($Reverse) { [array]::Reverse($patches) }
    foreach ($p in $patches) {
        $name = Split-Path $p -Leaf
        Copy-Item -LiteralPath $p -Destination (Join-Path $Dir $name) -Force   # relative name: no '&' through cmd
        $mode = if ($Reverse) { '-R ' } else { '' }
        Push-Location $Dir
        try { $out = @(cmd /c "git apply $mode--whitespace=nowarn `"$name`" 2>&1"); $code = $LASTEXITCODE }
        finally { Pop-Location; Remove-Item -LiteralPath (Join-Path $Dir $name) -ErrorAction SilentlyContinue }
        if ($code) { $out | ForEach-Object { Write-Host "  $_" }; return $name }
    }
    return $null
}
function New-PatchWorkspace([string]$From) {
    # Copies the patched paths from $From into a fresh temp folder.
    $dir = Join-Path ([IO.Path]::GetTempPath()) ("drn-sandbox-patch-{0}" -f [Guid]::NewGuid().ToString('N'))
    $paths = Get-PatchedPaths
    $null = New-Item -ItemType Directory -Force $dir
    foreach ($path in $paths) {
        $to = Join-Path $dir $path
        $null = New-Item -ItemType Directory -Force (Split-Path $to)
        $src = Join-Path $From $path
        if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination $to }
    }
    return $dir
}
# Hash of each patched tree file with the patches removed ($null where they can't be removed: edited elsewhere).
function Get-UnpatchedHashes {
    $map = @{}
    $paths = Get-PatchedPaths
    if (!$paths.Count) { return $map }
    $dir = New-PatchWorkspace $root
    try {
        $failed = Invoke-Patches $dir -Reverse
        foreach ($path in $paths) {
            $file = Join-Path $dir $path
            $map[$path] = if (!$failed -and (Test-Path -LiteralPath $file)) { Get-ContentHash $file } else { $null }
        }
        if ($failed) { Write-Host "[patches] $failed does not come off the tree cleanly: a patched file was edited outside its patch." }
    } finally { Remove-Item -Recurse -Force -LiteralPath $dir -ErrorAction SilentlyContinue }
    return $map
}

function Compare-Tree($Expected) {
    # $Expected: ordered map path -> hash (or $null to hash from -Source on demand)
    $edited = @(); $missing = @(); $added = @()
    $unpatched = Get-UnpatchedHashes
    foreach ($path in $Expected.Keys) {
        $local = Join-Path $root $path
        if (!(Test-Path -LiteralPath $local)) { $missing += $path; continue }
        $want = $Expected[$path]
        if (!$want) { $want = Get-ContentHash (Join-Path $Source $path) }
        $have = if ($unpatched.ContainsKey($path)) { $unpatched[$path] } else { Get-ContentHash $local }
        if ($have -ne $want) { $edited += $path }
    }
    foreach ($path in Get-LocalCodeArea) { if (!$Expected.Contains($path)) { $added += $path } }
    return @{ Edited = $edited; Missing = $missing; Added = $added }
}

function Write-Result($Result, [string]$Label, [string]$Suffix = '') {
    foreach ($p in $Result.Edited) { Write-Output "[$Label] edited:  $p" }
    foreach ($p in $Result.Missing) { Write-Output "[$Label] missing: $p" }
    foreach ($p in $Result.Added) { Write-Output "[$Label] added:   $p" }
    Write-Output ("[$Label] {0} edited, {1} missing, {2} added inside the Sandbox code area{3}" -f $Result.Edited.Count, $Result.Missing.Count, $Result.Added.Count, $Suffix)
}

# Sandbox upstream package hashes: what Steam has installed, and what the manifest was taken from.
function Get-InstalledPackage {
    $stamp = Join-Path $Source '.bin/package.facepunch.sandbox.sha256'
    if (!(Test-Path $stamp)) { return $null }
    return ([BitConverter]::ToString([IO.File]::ReadAllBytes($stamp)) -replace '-', '').ToLowerInvariant()
}
function Get-RecordedPackage {
    if (!(Test-Path $Manifest)) { return '' }
    $line = [IO.File]::ReadAllLines($Manifest) | Where-Object { $_ -match 'package sha256 [^,\s]+' } | Select-Object -First 1
    return ($line -replace '.*package sha256 ([^,\s]+).*', '$1')
}

switch ($Mode) {
    'Check' {
        $result = Compare-Tree (Read-Manifest)
        # Warning only (PreReport shows this line): Steam updated Sandbox since the manifest was taken.
        $installed = Get-InstalledPackage
        $recorded = Get-RecordedPackage
        $suffix = ''
        if ($installed -and $installed -ne $recorded) {
            $suffix = "; WARNING: Steam has a newer Sandbox upstream (package $($installed.Substring(0, 12)), manifest $($recorded.Substring(0, [Math]::Min(12, $recorded.Length)))): Sandbox Core runs Update-Sandbox -Mode Apply"
        }
        Write-Result $result 'sandbox' $suffix
        if ($result.Edited.Count + $result.Missing.Count + $result.Added.Count) {
            Write-Output 'SANDBOX CHECK FAILED: Sandbox files must stay unedited (only the patches in Tools/SandboxCore/patches are allowed). Move the change into Code/Roleplay (see Docs/Team/SandboxUpdate.md).'
            exit 1
        }
        $count = @(Get-Patches).Count
        Write-Output "Sandbox check passed: the core layer matches upstream plus $count listed patch(es)."
    }
    'Drift' {
        $expected = [ordered]@{}
        foreach ($f in Get-UpstreamFiles) { $expected[$f] = $null }
        Write-Result (Compare-Tree $expected) 'drift'
    }
    'Probe' {
        $out = Join-Path ([IO.Path]::GetTempPath()) "drn-$Role\sandbox-probe"
        if (Test-Path $out) { Remove-Item -Recurse -Force $out }
        $code = Join-Path $out 'Code'
        Copy-Item -Recurse (Join-Path $Source 'Code') $code
        if ($failed = Invoke-Patches $out) { Write-Output "PROBE: patch $failed no longer applies to this upstream. Rework it (Docs/Team/SandboxUpdate.md, Patches)."; exit 1 }
        Copy-Item -Recurse (Join-Path $root 'Code/Roleplay') (Join-Path $code 'Roleplay')
        foreach ($pair in @{ MSBUILDDISABLENODEREUSE = '1'; UseSharedCompilation = 'false'; DOTNET_CLI_USE_MSBUILD_SERVER = '0' }.GetEnumerator()) {
            [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process')
        }
        $dotnet = Join-Path $env:USERPROFILE '.dotnet/dotnet.exe'
        if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
        $sbox = Split-Path (Split-Path $Source)
        $log = Join-Path $out 'probe.log'
        $arguments = 'run --project Tools/EditorCompile --artifacts-path "{0}" "-p:SboxGame={1}" -- --side both --code "{2}"' -f (Join-Path $out 'build'), $sbox, $code
        $p = Start-Process -FilePath $dotnet -ArgumentList $arguments -NoNewWindow -PassThru -WorkingDirectory $root `
            -RedirectStandardOutput $log -RedirectStandardError "$log.err"
        $null = $p.Handle   # keeps ExitCode readable in Windows PowerShell 5.1
        $p.WaitForExit()
        Get-Content $log, "$log.err" | Where-Object { $_ -match '^\[(client|server)\] ' } | ForEach-Object { Write-Output $_ }
        Write-Output "Probe log: $log"
        if ($p.ExitCode) { Write-Output 'PROBE: Code/Roleplay does not compile on pristine Sandbox yet.'; exit 1 }
        Write-Output 'PROBE: Code/Roleplay compiles on pristine Sandbox.'
    }
    'Manifest' { Write-Manifest (Get-UpstreamFiles) }
    'Update' {
        $upstream = Get-UpstreamFiles
        $previous = if (Test-Path $Manifest) { Read-Manifest } else { [ordered]@{} }
        $set = New-Object 'Collections.Generic.HashSet[string]'
        foreach ($f in $upstream) { $null = $set.Add($f) }
        # Patches first, on a copy of the new upstream: if one no longer applies, stop before touching the tree.
        $patched = New-PatchWorkspace $Source
        try {
            if ($failed = Invoke-Patches $patched) {
                Write-Output "UPDATE STOPPED, tree untouched: patch $failed no longer applies to this upstream. Rework it (Docs/Team/SandboxUpdate.md, Patches)."
                exit 1
            }
        } catch { Remove-Item -Recurse -Force -LiteralPath $patched -ErrorAction SilentlyContinue; throw }
        foreach ($f in $upstream) {
            $to = Join-Path $root $f
            $null = New-Item -ItemType Directory -Force (Split-Path $to)
            # Upstream bytes verbatim (line endings and BOM included): the repository has no .gitattributes, so this
            # keeps unchanged files byte-identical and diffs against upstream minimal.
            Copy-Item -LiteralPath (Join-Path $Source $f) -Destination $to -Force
        }
        $patchedPaths = Get-PatchedPaths
        foreach ($path in $patchedPaths) { Copy-Item -LiteralPath (Join-Path $patched $path) -Destination (Join-Path $root $path) -Force }
        Remove-Item -Recurse -Force -LiteralPath $patched -ErrorAction SilentlyContinue
        if ($patchedPaths.Count) { Write-Output "Re-applied $(@(Get-Patches).Count) patch(es) to: $($patchedPaths -join ', ')" }
        $removed = 0
        foreach ($f in $previous.Keys) {
            if ($set.Contains($f)) { continue }
            if (Test-Path -LiteralPath (Join-Path $Source $f)) {
                # Still shipped upstream but no longer mirrored (a .gitignore exception was removed): never delete it here.
                Write-Output "kept (upstream still ships it, now outside the mirror; check .gitignore): $f"
                continue
            }
            $gone = Join-Path $root $f
            if (Test-Path -LiteralPath $gone) { Remove-Item -LiteralPath $gone; $removed++; Write-Output "removed (gone upstream): $f" }
        }
        Write-Output "Copied $($upstream.Count) upstream files, removed $removed."
        Write-Manifest $upstream
        $added = @(Get-LocalCodeArea | Where-Object { !$set.Contains($_) })
        foreach ($p in $added) { Write-Output "not upstream, inside the Sandbox code area (move it to Code/Roleplay): $p" }
        Write-Output 'Next: Tools/PreReport.ps1 -Role <role> -Tests, then commit the Sandbox paths and the manifest by path.'
    }
    'Apply' {
        $ErrorActionPreference = 'Continue'   # native tools may write to stderr; exit codes decide
        $env:GIT_LITERAL_PATHSPECS = '1'
        $self = $PSCommandPath
        $manifestRel = ($Manifest.Substring($root.Length + 1)) -replace '\\', '/'
        function Invoke-Step([string]$Title, [string]$File, [string[]]$Arguments) {
            # Child output goes to the host so only the exit code is returned.
            Write-Host "== $Title"
            & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $File @Arguments | Out-Host
            return $LASTEXITCODE
        }
        function Invoke-Git([string[]]$Arguments) {
            for ($try = 0; $try -lt 20; $try++) {
                Push-Location $root
                try { & git @Arguments | Out-Host; $code = $LASTEXITCODE } finally { Pop-Location }
                if ($code -eq 0 -or !(Test-Path (Join-Path $root '.git/index.lock'))) { return $code }
                Start-Sleep -Seconds 3   # another role holds the index; never delete its lock
            }
            return $code
        }
        # Paths this update may touch: everything the old and the new manifest list, and the manifest.
        function Get-ChangedMirror($Paths) {
            Push-Location $root
            try { $raw = (& git -c core.quotePath=false status --porcelain=v1 -z --untracked-files=all --no-renames -- Code Editor Assets Localization $manifestRel) -join "`n" }
            finally { Pop-Location }
            $changed = @()
            foreach ($entry in ($raw -split "`0")) {
                if ($entry.Length -lt 4) { continue }
                $path = $entry.Substring(3)
                if ($Paths.Contains($path)) { $changed += [pscustomobject]@{ Path = $path; Untracked = $entry.StartsWith('??') } }
            }
            return , $changed
        }
        function Write-PathList([string[]]$Paths) {
            $file = Join-Path ([IO.Path]::GetTempPath()) ("drn-sandbox-paths-{0}.txt" -f [Guid]::NewGuid().ToString('N'))
            [IO.File]::WriteAllText($file, (($Paths -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
            return $file
        }
        function Restore-Mirror($Paths) {
            $changed = Get-ChangedMirror $Paths
            foreach ($c in $changed | Where-Object Untracked) { Remove-Item -LiteralPath (Join-Path $root $c.Path) -Force }
            $tracked = @($changed | Where-Object { !$_.Untracked } | ForEach-Object Path)
            if ($tracked.Count) {
                $list = Write-PathList $tracked
                $null = Invoke-Git @('restore', '--source=HEAD', '--worktree', "--pathspec-from-file=$list")
                Remove-Item -LiteralPath $list
            }
            Write-Output "Put $($changed.Count) Sandbox paths back to HEAD; nothing else was touched."
        }

        $version = Get-InstalledPackage
        if (!$version) { $version = 'unknown' }
        $recorded = Get-RecordedPackage
        if ($version -eq $recorded -and !$Force) {
            Write-Output "Sandbox is already at upstream package $version. Nothing to apply (use -Force to re-run)."
            exit 0
        }
        Write-Output "Applying Sandbox upstream package $version (manifest has $recorded)."

        $before = Read-Manifest
        $paths = New-Object 'Collections.Generic.HashSet[string]'
        foreach ($p in $before.Keys) { $null = $paths.Add($p) }
        $null = $paths.Add($manifestRel)
        if ((Invoke-Step 'Check (Sandbox must be unedited before an update)' $self @('-Mode', 'Check')) -ne 0) { Write-Output 'APPLY STOPPED: fix the Check failures first.'; exit 1 }
        $dirty = Get-ChangedMirror $paths
        if ($dirty.Count) {
            $dirty | Select-Object -First 20 | ForEach-Object { Write-Output "uncommitted: $($_.Path)" }
            Write-Output 'APPLY STOPPED: Sandbox paths have uncommitted changes (line endings or the manifest). Commit or restore them first.'
            exit 1
        }
        if ((Invoke-Step 'Probe (Code/Roleplay on the new upstream, outside the repository)' $self @('-Mode', 'Probe', '-Role', $Role, '-Source', $Source)) -ne 0) {
            Write-Output 'APPLY STOPPED before touching the tree: route each Probe error to the role that owns its Roleplay file.'
            exit 1
        }
        $updateLog = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $self -Mode Update -Source $Source -Manifest $Manifest)
        $updateLog | ForEach-Object { Write-Output $_ }
        if ($LASTEXITCODE) { Restore-Mirror $paths; Write-Output 'APPLY FAILED in Update.'; exit 1 }
        foreach ($p in (Read-Manifest).Keys) { $null = $paths.Add($p) }
        $strays = @($updateLog | Where-Object { $_ -like 'not upstream, inside the Sandbox code area*' })
        if ($strays.Count) {
            Restore-Mirror $paths
            Write-Output 'APPLY STOPPED: the files above sit in the Sandbox code area but are not upstream. Their owners move them into Code/Roleplay first.'
            exit 1
        }
        $changed = Get-ChangedMirror $paths
        if (!$changed.Count) { Write-Output 'Upstream files are byte-identical to ours; nothing to commit.'; exit 0 }
        Write-Output "$($changed.Count) Sandbox paths changed."
        if ((Invoke-Step 'PreReport -Tests (both compiles, Check, every suite)' (Join-Path $PSScriptRoot 'PreReport.ps1') @('-Role', $Role, '-Tests')) -ne 0) {
            Restore-Mirror $paths
            Write-Output 'APPLY FAILED in PreReport: see its log, fix in Code/Roleplay (by owner), then run -Mode Apply again.'
            exit 1
        }
        if ($NoCommit) { Write-Output 'PreReport passed. -NoCommit: the update is in the working tree, uncommitted.'; exit 0 }
        $list = Write-PathList @($changed | ForEach-Object Path)
        try {
            if ((Invoke-Git @('add', "--pathspec-from-file=$list")) -ne 0) { Write-Output 'APPLY FAILED: git add.'; exit 1 }
            $message = "Sandbox Core: Sandbox updated to Steam upstream package $($version.Substring(0, [Math]::Min(12, $version.Length))) ($($changed.Count) paths, Update-Sandbox -Mode Apply)"
            if ((Invoke-Git @('commit', '-m', $message, "--pathspec-from-file=$list")) -ne 0) { Write-Output 'APPLY FAILED: git commit (the paths are staged; commit them by path).'; exit 1 }
        } finally { Remove-Item -LiteralPath $list -ErrorAction SilentlyContinue }
        Write-Output "Committed: $message. Tell every role that Sandbox is updated."
    }
}
