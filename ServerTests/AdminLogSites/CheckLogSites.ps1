<#
  L-01 to L-05: runs the activity log's hook calls in the owners' files. The other ServerTests suites already compile
  and drive those files; each is built again with a generated recorder that implements its Log* hooks (nothing in
  those suites is edited), and every call that runs is noted with its file and line. A call site nobody runs fails.
  Usage: CheckLogSites.ps1 [-Only Business,Stores]
#>
param([string[]]$Only, [string]$SboxDir)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$code = Join-Path $root 'Code\Roleplay'
$work = Join-Path $root '.data_drn\test\adminlogging\sites'
New-Item -ItemType Directory -Force $work | Out-Null
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
$env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

# The hooks the log implements, and every line that calls one.
$impl = @(Get-ChildItem (Join-Path $code 'Modules\Logging') -Recurse -Filter *.cs) + @(Get-ChildItem (Join-Path $code 'Core\Server\ActivityLog') -Filter *.cs) + (Get-Item (Join-Path $code 'Core\Server\Accounts\ProfileJournal.Log.Server.cs'))
$hooks = $impl | ForEach-Object { [regex]::Matches((Get-Content $_.FullName -Raw), 'partial void (Log\w+|Mirror)\s*\(') } | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$call = '(?<![\w])(' + ($hooks -join '|') + ')\s*\('
$sites = @()
foreach ($f in Get-ChildItem $code -Recurse -Filter *.cs) {
    if ($f.FullName -like '*\Modules\Logging\*' -or $f.FullName -like '*\Core\Server\ActivityLog\*' -or $f.Name -eq 'ProfileJournal.Log.Server.cs') { continue }
    $n = 0
    foreach ($line in Get-Content $f.FullName) {
        $n++
        if ($line -match 'partial void' -or $line.TrimStart().StartsWith('//')) { continue }
        foreach ($m in [regex]::Matches($line, $call)) { $sites += [pscustomobject]@{ Hook = $m.Groups[1].Value; File = $f.Name; Line = $n } }
    }
}

# Which suites compile (or copy from) a file that holds a call.
$files = $sites.File | Sort-Object -Unique
$suites = Get-ChildItem (Join-Path $root 'ServerTests\*\*.csproj') | Where-Object {
    $_.Directory.Name -notin 'AdminLog', 'AdminLogHost'
}
if ($Only) { $pick = $Only -split ','; $suites = $suites | Where-Object { $_.Directory.Name -in $pick } }

$ran = @{}; $failed = @()
foreach ($suite in $suites) {
    $name = $suite.Directory.Name
    $out = Join-Path $work $name
    New-Item -ItemType Directory -Force $out | Out-Null
    # The files this build compiles, as MSBuild sees them.
    $items = (& $dotnet msbuild $suite.FullName -getItem:Compile | Out-String | ConvertFrom-Json).Items.Compile.FullPath
    $sources = @($items) | Where-Object { $_ -and (Test-Path $_) } | Sort-Object -Unique
    # Suites also name whole folders, so go by what is really compiled, and by what is copied from.
    $text = Get-Content $suite.FullName -Raw
    if ($name -ne 'AdminLogSites' -and -not ($files | Where-Object { $text.Contains($_) -or ($items -like "*\$_") })) { continue }
    # Without SERVER the hook declarations and calls are not compiled at all.
    if ($text -notmatch 'DefineConstants.*SERVER') { continue }
    $recorder = @(); $done = @{}
    # A suite that implements a hook itself keeps its own; other suites cover that call.
    $all = ($sources | ForEach-Object { Get-Content $_ -Raw }) -join "`n"
    $own = @([regex]::Matches($all, 'partial void (Log\w+|Mirror)\s*\([^)]*\)\s*(=>|\{)') | ForEach-Object { $_.Groups[1].Value })
    foreach ($path in $sources) {
        $text = Get-Content $path -Raw
        foreach ($m in [regex]::Matches($text, '(?m)^[ \t]*((?:static )?partial void (Log\w+|Mirror)\s*\([^;{)]*(?:\([^)]*\))?[^;{]*\))\s*;')) {
            $hook = $m.Groups[2].Value
            if ($hook -notin $hooks -or $hook -in $own) { continue }
            # The classes around the declaration, outermost first, and its namespace.
            $before = $text.Substring(0, $m.Index)
            $types = @()
            foreach ($t in [regex]::Matches($before, '(?m)^([\t ]*)((?:(?:public|internal|private|sealed|abstract|static) )*partial (?:class|record|struct) \w+)')) {
                $depth = $t.Groups[1].Value.Length
                $types = @($types | Where-Object { $_.Depth -lt $depth }) + [pscustomobject]@{ Depth = $depth; Head = $t.Groups[2].Value }
            }
            $inside = @($types | Where-Object { $_.Depth -lt ($m.Value.Length - $m.Value.TrimStart().Length) })
            if (-not $inside) { continue }
            $heads = @($inside | ForEach-Object Head)
            $key = "$($heads -join '/')/$hook"
            if ($done[$key]) { continue }; $done[$key] = $true
            $ns = [regex]::Match($before, '(?m)^namespace ([\w.]+)').Groups[1].Value
            $body = "$($m.Groups[1].Value) => DrnLogSeen.Hit( `"$hook`" );"
            for ($i = $heads.Count - 1; $i -ge 0; $i--) { $body = "$($heads[$i]) { $body }" }
            $recorder += if ($ns) { "namespace $ns { $body }" } else { $body }
        }
    }
    # AdminLogSites implements the hooks itself and writes the same file.
    if (-not $recorder -and $name -ne 'AdminLogSites') { continue }
    $usings = @($sources | ForEach-Object { Get-Content $_ } | Where-Object { $_ -match '^(global )?using [\w.]+;' } | ForEach-Object { $_ -replace '^global ', '' }) + 'using DarkRPNext;' + 'using System;' + 'using System.Collections.Generic;' | Sort-Object -Unique
    $seen = @'
internal static class DrnLogSeen
{
	internal static void Hit( string hook )
	{
		var frame = new System.Diagnostics.StackTrace( true ).GetFrame( 2 );
		System.IO.File.AppendAllText( System.Environment.GetEnvironmentVariable( "DRN_LOG_SEEN" ),
			$"{hook}|{System.IO.Path.GetFileName( frame?.GetFileName() ?? "" )}|{frame?.GetFileLineNumber() ?? 0}\n" );
	}
}
'@
    $recorderPath = Join-Path $out 'Recorder.g.cs'
    Set-Content $recorderPath (($usings + $recorder + $seen) -join "`n") -Encoding utf8
    $targets = Join-Path $out 'recorder.targets'
    Set-Content $targets "<Project><ItemGroup><Compile Include=`"$([Security.SecurityElement]::Escape($recorderPath))`" /></ItemGroup></Project>" -Encoding utf8
    $log = Join-Path $out 'seen.txt'
    Set-Content $log '' -NoNewline
    $env:DRN_LOG_SEEN = $log
    $env:CustomAfterMicrosoftCommonTargets = $targets
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    $output = & $dotnet run --project $suite.FullName --artifacts-path (Join-Path $out 'bin') -c Debug 2>&1 | Out-String
    $exit = $LASTEXITCODE
    # A suite may drop a listed file and compile a copy without the declaration: go again without those hooks.
    $gone = @([regex]::Matches($output, "CS0759[^']*'[\w.]+\.(\w+)\(") | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    if ($exit -ne 0 -and $gone) {
        $recorder = @($recorder | Where-Object { $line = $_; -not ($gone | Where-Object { $line -match "partial void $_\b" }) })
        Set-Content $recorderPath (($usings + $recorder + $seen) -join "`n") -Encoding utf8
        $output = & $dotnet run --project $suite.FullName --artifacts-path (Join-Path $out 'bin') -c Debug 2>&1 | Out-String
        $exit = $LASTEXITCODE
    }
    $ErrorActionPreference = $old
    Remove-Item Env:CustomAfterMicrosoftCommonTargets
    Set-Content (Join-Path $out 'output.txt') $output -Encoding utf8
    if ($exit -ne 0) { $failed += $name }
    foreach ($row in Get-Content $log) { if ($row) { $ran[$row] = $name } }
    Write-Host ("{0}: exit {1}, {2} call line(s)" -f $name, $exit, (@(Get-Content $log | Where-Object { $_ } | Sort-Object -Unique)).Count)
}

# A call may span lines, so the stack's line can be a few below the name. Copied methods carry a #line mark.
$missing = @($sites | Where-Object {
    $s = $_
    -not ($ran.Keys | Where-Object { $p = $_.Split('|'); $p[0] -eq $s.Hook -and ($p[1] -eq $s.File -and [math]::Abs([int]$p[2] - $s.Line) -le 3) })
})
Set-Content (Join-Path $work 'ran.txt') ($ran.GetEnumerator() | ForEach-Object { "$($_.Key)|$($_.Value)" } | Sort-Object)
$missing | ForEach-Object { Write-Host "not run: $($_.Hook)  $($_.File):$($_.Line)" }
Write-Host "AdminLogSites: $($sites.Count - $missing.Count) of $($sites.Count) hook calls run; suites failing with the recorder: $($failed -join ', ')"
if ($missing -or $failed) { exit 1 }
