<#
.SYNOPSIS
  Runs every ServerTests project, check script and Node suite, and names the ones this PC cannot run.

.DESCRIPTION
  Works in Windows PowerShell 5.1. Projects are every ServerTests/*/*.csproj; scripts are ServerTests/*/Check*.ps1 and
  Mutants.ps1; Node suites are ServerTests/Contracts/run.mjs and Tools/Dispatch.test.mjs.
  All projects are restored and built by one parallel MSBuild call (unchanged ones are not compiled again), then their
  DLLs, the scripts and the Node suites run side by side, the slowest of the last run first. Scripts start at once,
  while the projects build. A project that does not build is a FAIL with the errors in its log.
  A script that needs PowerShell 7 runs in pwsh when there is one; a Node suite runs with DRN_NODE or node on PATH.
  Otherwise it is listed as CANNOT RUN, never as passed. Each item gets its own temp folder under .data_drn\tmp\<role>.
  It takes no build lock: hold %TEMP%\drn-build.lock yourself for a full run.
  Exit 0 = nothing that ran failed (read the CANNOT RUN lines); 1 = a failure, or nothing matched -Only.

.PARAMETER Role
  Builds go to .data_drn\build\<role>\test-all and logs to .data_drn\test\<role>\test-all.

.PARAMETER Only
  A regular expression on the name, such as 'Business|CheckCivic'.

.PARAMETER Affected
  Runs only what reads a changed file. Changed = git's uncommitted and untracked files (-Since adds what was committed
  after that ref). A suite reads a file when MSBuild lists it (Compile, None, Content, ...) or its own sources name it
  or a folder it is in; a suite that walks a folder is chosen for any change under that folder. It errs towards running
  more. Changed code that nothing reads is listed. The full run stays the check before a commit.

.PARAMETER Changed
  Like -Affected for these repository paths instead of git's (comma separated).

.PARAMETER Since
  A git ref, such as HEAD~3. Implies -Affected.

.PARAMETER Jobs
  How many builds and how many tests run at once. Default: half the logical processors, at most 8.

.PARAMETER List
  Says what would run and what cannot, and runs nothing.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Test-All.ps1 -Role main

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Test-All.ps1 -Role main -Changed Code/Roleplay/Modules/Parties/Shared/DrnParty.cs
#>
param([ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Role = 'testall', [string]$Only, [switch]$List,
    [switch]$Affected, [string[]]$Changed, [string]$Since, [ValidateRange(1, 64)][int]$Jobs)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Sandbox/Warn-Lock.ps1')
$clock = [Diagnostics.Stopwatch]::StartNew()
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
. (Join-Path $PSScriptRoot 'DataRoot.ps1')
$out = Get-DrnData build "$Role\test-all"
$logs = Get-DrnData test "$Role\test-all"
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet; $env:PATH = "$env:DOTNET_ROOT;$env:PATH" } else { $dotnet = 'dotnet' }
$env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$pwsh = (Get-Command pwsh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
$node = if ($env:DRN_NODE) { $env:DRN_NODE } else { (Get-Command node -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source }
if ($node -and -not (Test-Path -LiteralPath $node -PathType Leaf)) { throw "DRN_NODE is not a file: $node" }
if (-not $Jobs) { $Jobs = [Math]::Max(2, [Math]::Min(8, [Environment]::ProcessorCount -shr 1)) }

# Found on Windows PowerShell 5.1.26100 by running each one (2026-12-23). Remove a line when its script is ported.
$needsPwsh = @{
    'Addons/Check'                    = 'uses [IO.Path]::GetRelativePath and calls pwsh'
    'Addons/CheckPacks'               = 'uses Add-Type -CompilerOptions'
    'Addons/CheckStage'               = 'requires PowerShell 7.4'
    'Configuration/Check'             = 'reads parameters of scripts that require PowerShell 7'
    'Configuration/CheckCustodyScene' = 'runs a script that requires PowerShell 7'
}
# Helpers other scripts call, and one check that needs files only the caller has.
$helpers = 'Addons/CheckPackOrder', 'Addons/CheckReaderParent'

$items = @(
    foreach ($p in Get-ChildItem (Join-Path $root 'ServerTests\*\*.csproj')) {
        @{ Name = $p.BaseName; Project = $p.FullName; Exe = $dotnet; Args = $null; Cannot = $null }
    }
    foreach ($s in Get-ChildItem (Join-Path $root 'ServerTests\*\*.ps1') | Where-Object { $_.Name -like 'Check*.ps1' -or $_.Name -eq 'Mutants.ps1' }) {
        $name = "$($s.Directory.Name)/$($s.BaseName)"
        if ($helpers -contains $name) { continue }
        $why = $needsPwsh[$name]
        @{ Name = $name; Script = $s.FullName; Exe = $(if ($why) { $pwsh } else { 'powershell.exe' }); Args = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $s.FullName)
            Cannot = $(if ($why -and -not $pwsh) { "needs PowerShell 7: $why" }) }
    }
    foreach ($n in @(@{ Name = 'node/contracts'; File = 'ServerTests/Contracts/run.mjs'; Args = @('ServerTests/Contracts/run.mjs') }, @{ Name = 'node/dispatch'; File = 'Tools/Dispatch.test.mjs'; Args = @('--test', 'Tools/Dispatch.test.mjs') })) {
        @{ Name = $n.Name; Script = (Join-Path $root $n.File); Exe = $node; Args = $n.Args; Cannot = $(if (-not $node) { 'needs Node: not on PATH and DRN_NODE is not set' }) }
    }
)
if ($Only) { $items = @($items | Where-Object { $_.Name -match $Only }) }
if (-not $items) { "Nothing matches -Only '$Only'"; exit 1 }

# A traversal project: every given project built by one MSBuild call, one AdditionalProperties set each.
function Write-Traversal([string]$Path, $Projects, [string]$Target) {
    $rows = foreach ($item in $Projects) {
        $artifacts = [Security.SecurityElement]::Escape("$out\build\$($item.Name)")
        "    <P Include=`"$([Security.SecurityElement]::Escape($item.Project))`" AdditionalProperties=`"ArtifactsPath=$artifacts`" />"
    }
    Set-Content -LiteralPath $Path -Encoding UTF8 -Value (@('<Project>', '  <ItemGroup>') + $rows + @('  </ItemGroup>', $Target, '</Project>'))
}

# ---- Which items read the changed files -------------------------------------------------------------------------------
function Get-Affected($All, [string[]]$Paths) {
    $slash = { param($p) $p.Replace('\', '/') }
    $repo = (& $slash $root).TrimEnd('/') + '/'
    $Paths = @($Paths | ForEach-Object { (& $slash $_).Trim() -replace '^\./', '' -replace ('^' + [regex]::Escape($repo)), '' } | Where-Object { $_ } | Sort-Object -Unique)

    # Every suffix of every file and folder of the repository, so "Modules/X/Y.cs" or "Y.cs" finds its file. Changed
    # paths are added, so a deleted file is still found by the text that names it.
    $known = @(git -C $root -c core.quotepath=off ls-files --cached --others --exclude-standard) + $Paths | Sort-Object -Unique
    $files = @{}; $dirs = @{}
    foreach ($f in $known) {
        $parts = $f.Split('/')
        for ($i = 0; $i -lt $parts.Count; $i++) {
            $key = [string]::Join('/', $parts, $i, $parts.Count - $i)
            if (-not $files[$key]) { $files[$key] = New-Object Collections.Generic.List[string] }
            $files[$key].Add($f)
        }
        for ($end = 1; $end -lt $parts.Count; $end++) {
            $full = [string]::Join('/', $parts, 0, $end)
            for ($i = 0; $i -lt $end; $i++) {
                $key = [string]::Join('/', $parts, $i, $end - $i)
                if (-not $dirs[$key]) { $dirs[$key] = @{} }
                $dirs[$key][$full] = $true
            }
        }
    }

    # What MSBuild lists for each project, wildcards expanded. Evaluation only: nothing is restored or built.
    $inputs = @{}
    foreach ($item in $All) { $inputs[$item.Name] = @{ Files = @{}; Dirs = @{}; Items = @{} } }
    $projects = @($All | Where-Object { $_.Project })
    if ($projects) {
        New-Item -ItemType Directory -Force $out | Out-Null
        $list = "$out\inputs.txt"
        Set-Content -LiteralPath "$out\inputs.targets" -Encoding UTF8 -Value @'
<Project>
  <Target Name="DrnInputs" Returns="@(DrnIn)">
    <ItemGroup>
      <DrnIn Include="@(Compile->'%(FullPath)');@(None->'%(FullPath)');@(Content->'%(FullPath)');@(EmbeddedResource->'%(FullPath)');@(AdditionalFiles->'%(FullPath)')" />
    </ItemGroup>
  </Target>
</Project>
'@
        $target = @"
  <Target Name="Inputs">
    <MSBuild Projects="@(P)" Targets="DrnInputs" BuildInParallel="true" Properties="CustomAfterMicrosoftCommonTargets=$([Security.SecurityElement]::Escape("$out\inputs.targets"))">
      <Output TaskParameter="TargetOutputs" ItemName="In" />
    </MSBuild>
    <WriteLinesToFile File="$([Security.SecurityElement]::Escape($list))" Overwrite="true" Lines="@(In->'%(MSBuildSourceProjectFile)|%(Identity)')" />
  </Target>
"@
        Write-Traversal "$out\inputs.proj" $projects $target
        $said = & $dotnet msbuild "$out\inputs.proj" -t:Inputs "-m:$Jobs" -nr:false -v:q -nologo
        if ($LASTEXITCODE) { $said | Out-Host; throw 'MSBuild could not evaluate the test projects' }
        $byProject = @{}
        foreach ($item in $projects) { $byProject[$item.Project] = $item.Name }
        foreach ($line in Get-Content -LiteralPath $list -Encoding UTF8) {
            $project, $path = $line.Split('|')
            $path = & $slash $path
            if ($path.StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)) {
                $rel = $path.Substring($repo.Length)
                if ($rel -notlike '.data_drn/*') { $inputs[$byProject[$project]].Items[$rel] = $true }
            }
        }
    }

    # What each suite's own sources name. Suites that share a folder read it once.
    $scanned = @{}
    function Read-Names([string]$File) {
        if (-not $scanned.ContainsKey($File)) {
            $names = @{ Tokens = @{}; Walks = $false }
            if (Test-Path -LiteralPath $File -PathType Leaf) {
                $text = [IO.File]::ReadAllText($File)
                # In project files a property only names a root, and a comment names nothing that is read.
                if ($File -match '\.(csproj|props|targets)$') { $text = $text -replace '(?s)<!--.*?-->', '' -replace '<(\w+)>(\$\(\w+\)|[\w.\\/ -])*</\1>', '' }
                $names.Walks = $text -match '(Get|Enumerate)(Files|Directories|FileSystemEntries)\(|Get-ChildItem'
                # Path.Combine(root, "a", "b") and Join-Path $x 'a' name a/b.
                foreach ($m in [regex]::Matches($text, 'Path\.(?:Combine|Join)\(((?:[^()]|\([^()]*\))*)\)')) {
                    $joined = @([regex]::Matches($m.Groups[1].Value, '"([^"\r\n]*)"') | ForEach-Object { $_.Groups[1].Value }) -join '/'
                    if ($joined) { $names.Tokens[$joined] = $true }
                }
                $quotes = if ($File -match '\.(ps1|mjs)$') { '"([^"\r\n]{2,})"', '''([^''\r\n]{2,})''' } else { , '"([^"\r\n]{2,})"' }
                foreach ($q in $quotes) { foreach ($m in [regex]::Matches($text, $q)) { $names.Tokens[$m.Groups[1].Value] = $true } }
                # MSBuild property paths inside project files: $(Ui)/Theme/X.razor, also inside $([...]::ReadAllText('..')).
                if ($File -match '\.(csproj|props|targets)$') { foreach ($m in [regex]::Matches($text, '[\w$().\\/*-]+[\\/][\w.*-]+')) { $names.Tokens[$m.Value] = $true } }
            }
            $scanned[$File] = $names
        }
        $scanned[$File]
    }
    foreach ($item in $All) {
        $in = $inputs[$item.Name]
        $own = if ($item.Project) { Split-Path $item.Project } else { Split-Path $item.Script }
        $sources = @{}
        if ($item.Script -and (Split-Path $own -Leaf) -eq 'Tools') { $sources[$item.Script] = $true }
        else { foreach ($f in Get-ChildItem -LiteralPath $own -Recurse -File -Include *.cs, *.ps1, *.mjs, *.csproj, *.props, *.targets) { $sources[$f.FullName] = $true } }
        foreach ($rel in @($in.Items.PSBase.Keys)) { if ($rel -like 'ServerTests/*' -and $rel -match '\.(cs|ps1)$') { $sources[(Join-Path $root $rel)] = $true } }
        $ownRel = (& $slash $own).Substring($repo.Length)
        $in.Dirs[$ownRel] = $true
        $walks = $false; $walked = $false
        $scans = @(foreach ($source in $sources.PSBase.Keys) { if ((Split-Path $source -Leaf) -notin 'GuardedRunner.cs', 'DataFolder.cs') { Read-Names $source } })
        foreach ($names in $scans) { if ($names.Walks) { $walks = $true } }
        foreach ($names in $scans) {
            foreach ($token in $names.Tokens.PSBase.Keys) {
                $t = (& $slash $token) -replace '/{2,}', '/' -replace '^((\.\.?|\$\([^()]*\)|\$\{[^}]*\}|\$\w+|\{[^}]*\})?/)+', ''
                # A wildcard or an interpolated part ends the name: everything in the folder before it counts.
                $cut = $t -match '[*?{$<>|]'
                if ($cut) {
                    $keep = @(); foreach ($part in $t.Split('/')) { if ($part -match '[*?{$<>|]') { break }; $keep += $part }
                    $t = $keep -join '/'
                }
                $t = $t.TrimEnd('/')
                if (-not $t -or $t -in 'ServerTests', '.', '..') { continue }
                if (-not $cut -and $files.ContainsKey($t)) { foreach ($f in $files[$t]) { $in.Files[$f] = $true } }
                elseif ($dirs.ContainsKey($t)) {
                    # A folder counts for a suite that walks folders. One that does not only counts a folder deep enough
                    # to be more than the way to its files (Code/Roleplay/Modules/X), since it may build names onto it.
                    foreach ($d in $dirs[$t].PSBase.Keys) {
                        if ($walks -or $cut -or $d.Split('/').Count -ge 4) { $in.Dirs[$d] = $true; if ($d -notlike 'ServerTests*') { $walked = $true } }
                    }
                }
            }
        }
        # A suite that walks folders but names none that could be found: assume it walks all the game's code and data.
        $copies = @($in.Items.PSBase.Keys | Where-Object { $_ -notlike 'ServerTests/*' }).Count
        if ($walks -and -not $walked -and -not $copies) { foreach ($d in 'Code/Roleplay', 'Assets', 'Localization', 'Docs') { $in.Dirs[$d] = $true } }
    }

    $everything = '^(ServerTests/(Directory\.Build\.(props|targets)|DataFolder\.cs)|Tools/(Test-All|DataRoot)\.ps1)$'
    $picked = @{}; $unread = @()
    foreach ($path in $Paths) {
        if ($path -match $everything) { foreach ($item in $All) { $picked[$item.Name] = "$path (every item)" }; continue }
        $gone = -not (Test-Path -LiteralPath (Join-Path $root $path))
        $new = $gone -or -not (git -C $root ls-files -- $path)
        $folder = $path -replace '/[^/]*$', ''
        $read = $false
        foreach ($item in $All) {
            $in = $inputs[$item.Name]
            $hit = $in.Items.ContainsKey($path) -or $in.Files.ContainsKey($path)
            for ($d = $folder; -not $hit -and $d -and $d -ne $path; $d = if ($d.Contains('/')) { $d -replace '/[^/]*$', '' } else { '' }) { $hit = $in.Dirs.ContainsKey($d) }
            # A file added or removed beside files a wildcard of this project lists.
            if (-not $hit -and $new) { $hit = [bool](@($in.Items.PSBase.Keys) -like "$folder/*") }
            if ($hit) {
                $read = $true
                if (-not $picked[$item.Name]) {
                    $how = if ($in.Items.ContainsKey($path)) { 'compiled or copied' } elseif ($in.Files.ContainsKey($path)) { 'named' }
                    else { 'walks ' + (@($in.Dirs.PSBase.Keys | Where-Object { $path.StartsWith("$_/") } | Sort-Object Length)[0]) }
                    $picked[$item.Name] = "$path ($how)"
                }
            }
        }
        if (-not $read) { $unread += $path }
    }
    @{ Picked = $picked; Unread = $unread; Paths = $Paths }
}

if ($Affected -or $Changed -or $Since) {
    $paths = if ($Changed) { @($Changed | ForEach-Object { $_.Split(',') }) } else {
        @(git -C $root -c core.quotepath=off diff --name-only HEAD) +
        @(git -C $root -c core.quotepath=off ls-files --others --exclude-standard) +
        @(if ($Since) { git -C $root -c core.quotepath=off diff --name-only $Since HEAD; if ($LASTEXITCODE) { throw "git cannot diff from '$Since'" } })
    }
    if (-not $paths) { 'Nothing changed: nothing to run'; exit 0 }
    $found = Get-Affected $items $paths
    $code = @($found.Unread | Where-Object { $_ -match '^(Code|Assets|Localization|Tools)/' })
    "$($found.Paths.Count) changed files; $($found.Picked.Count) of $($items.Count) items read them"
    if ($code) { "NO TEST READS $($code.Count) changed code or asset files:"; $code | Select-Object -First 30 | ForEach-Object { "  $_" }; if ($code.Count -gt 30) { "  ... and $($code.Count - 30) more" } }
    $items = @($items | Where-Object { $found.Picked[$_.Name] })
    if ($List) { $items | ForEach-Object { "BECAUSE     $($_.Name): $($found.Picked[$_.Name])" } }
    if (-not $items) { exit 0 }
}

$cannot = @($items | Where-Object { $_.Cannot })
$run = @($items | Where-Object { -not $_.Cannot })
if ($List) {
    $run | ForEach-Object { "RUNS        $($_.Name)" }
    $cannot | ForEach-Object { "CANNOT RUN  $($_.Name): $($_.Cannot)" }
    "$($run.Count) would run, $($cannot.Count) cannot"
    exit 0
}

# ---- Build and run ----------------------------------------------------------------------------------------------------
New-Item -ItemType Directory -Force $out, $logs | Out-Null
$failed = @()
$took = @{}
$timesFile = "$logs\times.json"
$last = @{}
if (Test-Path -LiteralPath $timesFile) { (Get-Content -LiteralPath $timesFile -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $last[$_.Name] = [double]$_.Value } }

function Get-Safe($item) { $item.Name -replace '[\\/]', '-' }
function Start-Logged([string]$Exe, [string[]]$Arguments, [string]$Log) {
    $quoted = ($Arguments | ForEach-Object { if ($_ -match '[\s&()]') { "`"$_`"" } else { $_ } }) -join ' '
    $p = Start-Process -FilePath $Exe -ArgumentList $quoted -NoNewWindow -PassThru -RedirectStandardOutput $Log -RedirectStandardError "$Log.err"
    $null = $p.Handle
    $p
}

$drnTemp = Use-DrnTemp "$Role\test-all"
$tempRoot = $env:TEMP
$running = New-Object Collections.ArrayList
$queue = New-Object Collections.ArrayList
Push-Location $root
try {
    # The slowest first, so that no long one starts last; one never timed counts as slow.
    $order = { param($list) @($list | Sort-Object @{ Expression = { if ($last.ContainsKey($_.Name)) { $last[$_.Name] } else { 1e6 } }; Descending = $true }, @{ Expression = { $_.Name } }) }
    $projects = @($run | Where-Object { $_.Project })
    $scripts = @(& $order @($run | Where-Object { -not $_.Project }))
    if ($scripts) { $queue.AddRange($scripts) }

    $build = $null
    if ($projects) {
        # Each project notes its own DLL once it has built (MSBuild returns no outputs at all when one project fails).
        foreach ($item in $projects) { Remove-Item -LiteralPath "$out\build\$($item.Name)\drn-built.txt" -ErrorAction SilentlyContinue }
        Set-Content -LiteralPath "$out\built.targets" -Encoding UTF8 -Value @"
<Project>
  <Target Name="DrnBuilt" AfterTargets="Build">
    <WriteLinesToFile File="`$(ArtifactsPath)\drn-built.txt" Overwrite="true" Lines="`$(TargetPath)" />
  </Target>
</Project>
"@
        $target = @"
  <Target Name="Restore">
    <MSBuild Projects="@(P)" Targets="Restore" BuildInParallel="true" ContinueOnError="ErrorAndContinue" Properties="MSBuildRestoreSessionId=drn" />
  </Target>
  <Target Name="Build">
    <MSBuild Projects="@(P)" Targets="Build" BuildInParallel="true" ContinueOnError="ErrorAndContinue" Properties="CustomAfterMicrosoftCommonTargets=$([Security.SecurityElement]::Escape("$out\built.targets"))" />
  </Target>
"@
        Write-Traversal "$out\build.proj" $projects $target
        $common = @("$out\build.proj", "-m:$Jobs", '-nr:false', '-v:m', '-nologo')
        $restore = Start-Logged $dotnet (@('msbuild', '-t:Restore') + $common) "$logs\_restore.log"
        $restore.WaitForExit()
        $build = Start-Logged $dotnet (@('msbuild', '-t:Build') + $common) "$logs\_build.log"
    }

    while ($build -or $queue.Count -or $running.Count) {
        if ($build -and $build.HasExited) {
            $said = @(Get-Content -LiteralPath "$logs\_restore.log", "$logs\_build.log")
            $ready = @()
            foreach ($item in $projects) {
                $built = "$out\build\$($item.Name)\drn-built.txt"
                if (Test-Path -LiteralPath $built) { $item.Args = @((Get-Content -LiteralPath $built -Encoding UTF8 | Select-Object -First 1)); $ready += $item; continue }
                $log = "$logs\$(Get-Safe $item).log"
                Set-Content -LiteralPath $log -Value (@("Did not build. From $logs\_build.log:") + @($said | Where-Object { $_.Contains($item.Project) -and $_ -match ': error ' } | Sort-Object -Unique))
                $failed += $item.Name; "FAIL        $($item.Name) did not build (log: $log)"
            }
            # Projects go ahead of the scripts still waiting when they took longer last time.
            $queue.AddRange($ready)
            $sorted = @(& $order $queue)
            $queue.Clear(); if ($sorted) { $queue.AddRange($sorted) }
            $build = $null
            "BUILT       $($ready.Count) of $($projects.Count) projects after $([int]$clock.Elapsed.TotalSeconds) s"
        }
        while ($queue.Count -and $running.Count -lt $Jobs) {
            $item = $queue[0]; $queue.RemoveAt(0)
            $safe = Get-Safe $item
            $env:TEMP = $env:TMP = (New-Item -ItemType Directory -Force "$tempRoot\$safe").FullName
            $log = "$logs\$safe.log"
            $null = $running.Add(@{ Item = $item; Log = $log; Clock = [Diagnostics.Stopwatch]::StartNew(); Process = (Start-Logged $item.Exe $item.Args $log) })
        }
        Start-Sleep -Milliseconds 100
        foreach ($r in @($running)) {
            if (-not $r.Process.HasExited) { continue }
            $running.Remove($r)
            $name = $r.Item.Name
            $took[$name] = [Math]::Round($r.Clock.Elapsed.TotalSeconds, 1)
            if ($r.Process.ExitCode) { $failed += $name; "FAIL        $name (log: $($r.Log))" } else { "PASS        $name  $($took[$name]) s" }
        }
    }
} finally {
    # Stopped part way: end what this run started.
    foreach ($r in $running) { if (-not $r.Process.HasExited) { & taskkill.exe /PID $r.Process.Id /T /F | Out-Null } }
    if ($build -and -not $build.HasExited) { & taskkill.exe /PID $build.Id /T /F | Out-Null }
    Undo-DrnTemp $drnTemp
    # Fixtures are copies of the project or its data: not kept once the run ends.
    Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    Pop-Location
}
foreach ($name in $took.PSBase.Keys) { $last[$name] = $took[$name] }
ConvertTo-Json $last | Set-Content -LiteralPath $timesFile -Encoding UTF8
$cannot | ForEach-Object { "CANNOT RUN  $($_.Name): $($_.Cannot)" }
"$($run.Count - $failed.Count) passed, $($failed.Count) failed, $($cannot.Count) cannot run, in $([int]$clock.Elapsed.TotalSeconds) s"
exit [int]($failed.Count -gt 0)
