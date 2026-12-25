# Checks the two-player scripts without starting any s&box program:
#   1. every script parses in Windows PowerShell;
#   2. Probe.cs and the Scenarios/*.cs steps compile against the master engine and a built game assembly, and its expression reader
#      answers correctly on test types (nothing that needs a running game);
#   3. the input driver (Input/Drive.cs) compiles too, and every step the scripts give it has a verb it knows and selector
#      names that exist in the game's UI sources. That a selector finds something on screen needs a run.
# Needs ~/.dotnet. Pass -GameDll (a darkrp_next.dll from a PreReport run). Takes the shared build lock.
param([string]$GameDll)
$ErrorActionPreference = 'Stop'
$failures = 0
foreach ($f in Get-ChildItem $PSScriptRoot -Recurse -Filter *.ps1) {
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$errors)
    if ($errors) { $failures++; "FAIL parse $($f.Name): $($errors[0].Message)" }
}
# Scenarios are dot-sourced into Run.ps1's scope, so none may assign one of its run* variables.
foreach ($f in Get-ChildItem "$PSScriptRoot\Scenarios\*.ps1", "$PSScriptRoot\Open\*.ps1") {
    $ast = [Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$null)
    $set = $ast.FindAll({ param($n) $n -is [Management.Automation.Language.AssignmentStatementAst] -or $n -is [Management.Automation.Language.ForEachStatementAst] }, $true) |
        ForEach-Object { if ($_.Left) { $_.Left.Extent.Text } else { $_.Variable.Extent.Text } }
    $clash = @($set | Where-Object { $_ -match '^\$(run[A-Z]\w*|Mp)$' })
    if ($clash) { $failures++; "FAIL $($f.Name) assigns $($clash -join ', ')" }
}
"Scripts parsed."

# Every literal step passed to Drive.
$repoRoot = (Resolve-Path "$PSScriptRoot\..\..").Path
$verbs = @([regex]::Matches((Get-Content -LiteralPath "$PSScriptRoot\Input\Drive.cs" -Raw), 'case "([a-z]+)"(?: or "([a-z]+)")?') |
    ForEach-Object { $_.Groups[1].Value; $_.Groups[2].Value } | Where-Object { $_ })
# Assets too: the Safeguard page is compiled from .csx files there.
$ui = @(Get-ChildItem "$repoRoot\Code", "$repoRoot\Assets\safeguard", "$repoRoot\Assets\circuit" -Recurse -Include *.razor, *.scss, *.cs, *.csx -File)
$uiText = ($ui | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
# Label and TextEntry are engine panels, so no file of ours declares them.
$types = @('Label', 'TextEntry') + @($ui | Where-Object Extension -eq '.razor' | ForEach-Object BaseName) +
    @([regex]::Matches($uiText, '\bclass\s+([A-Z]\w+)') | ForEach-Object { $_.Groups[1].Value })
function Test-Class([string]$name) {
    $n = [regex]::Escape($name)
    $uiText -cmatch "class=[^\r\n>]*(?<![\w-])$n(?![\w-])|\.$n(?![\w(-])\s*[,{:.>&\[ ]|(AddClass|SetClass)\(\s*`"$n`""
}
function Test-Selector([string]$selector) {
    $at = $selector.IndexOf('text=')
    if ($at -ge 0) { $selector = $selector.Substring(0, $at) }
    foreach ($part in $selector.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        if ($part.Contains([string][char]36)) { continue }   # built from a variable: only a run can check it
        if ($part -cmatch '^type=(.+)$') { if ($types -cnotcontains $Matches[1]) { "no panel type $($Matches[1])" } }
        elseif ($part -cmatch '^(class|in)=(.+)$') { $class = $Matches[2]; if (!(Test-Class $class)) { "no class $class" } }
        elseif ($part -cnotmatch '^nth=\d+$') { "unknown selector part $part" }
    }
}
$checked = 0
foreach ($f in Get-ChildItem "$PSScriptRoot\Input\*.ps1", "$PSScriptRoot\Scenarios\*.ps1", "$PSScriptRoot\Open\*.ps1" | Where-Object Name -ne 'Drive.ps1') {
    foreach ($line in Get-Content -LiteralPath $f.FullName -Encoding UTF8) {
        if ($line -match '^\s*#') { continue }
        $given = @()
        $call = [regex]::Match($line, '\bDrive (\$who|A|B) ((?:(?:''(?:[^'']|'''')*''|"[^"]*")(?:\s*,\s*)?)+)')
        if ($call.Success) { $given = @([regex]::Matches($call.Groups[2].Value, "'((?:[^']|'')*)'|`"([^`"]*)`"") | ForEach-Object { $_.Groups[1].Value + $_.Groups[2].Value }) }
        # Selectors handed to a helper that calls Drive.
        $helper = [regex]::Match($line, '\bCount-Panels (?:\$who|A|B) (?:''([^'']*)''|"([^"]*)")')
        if ($helper.Success) { $given = @("find:$($helper.Groups[1].Value)$($helper.Groups[2].Value)") }
        foreach ($step in $given) {
            $checked++
            $verb, $arg = $step -split ':', 2
            $wrong = @()
            if ($verbs -cnotcontains $verb) { $wrong = @("unknown verb $verb") }
            elseif ($verb -in 'click', 'rclick', 'hover', 'find') { $wrong = @(Test-Selector $arg) }
            elseif ($verb -eq 'drag') { $wrong = @($arg -split '>' | ForEach-Object { Test-Selector $_ }) }
            foreach ($why in $wrong) { $failures++; "FAIL $($f.Name): '$step': $why" }
        }
    }
}
"Input steps: $checked checked."

$engine = "$HOME\Documents\Codex\2026-12-21\gr\outputs\sbox\game\bin\managed"
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
if (!$GameDll) {
    $GameDll = @(Get-ChildItem "$repo\.data_drn" -Recurse -Filter darkrp_next.dll -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match 'analyzer-client\\bin\\' } | Sort-Object LastWriteTime -Descending)[0].FullName
    if (!$GameDll) { throw 'No client darkrp_next.dll under .data_drn. Pass -GameDll (from a PreReport run).' }
    "Game assembly: $GameDll"
}
$work = "$repo\.data_drn\runs\multiplayer\offline"
$temp = "$repo\.data_drn\tmp\multiplayer-offline"
$realTemp = $env:TEMP
# Not $env:TEMP: a shell can be left pointing it into .data_drn, and a held lock would be missed.
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
try { $null = New-Item -ItemType File -Path $lock -Value "Multiplayer" } catch { throw "Another build or test run holds $lock" }
try {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
    $null = New-Item -ItemType Directory -Force $work, $temp
    $env:TEMP = $env:TMP = $temp
    $cases = @(
        @("'ab'.Length", '2'), @('Fixture.Number', '7'), @('Fixture.Current.Name', 'box'), @('Fixture.Name', 'box'),
        @('Fixture.Add(2, 3)', '5'), @('Fixture.Echo(A)', '90071996842377217'), @('Fixture.Echo(Bs)', '90071996842377218'), @('Fixture.Out(3, false)', 'True'), @('Fixture.Ref(4)', '5'),
        @('Fixture.Opt(1)', '11'), @('Fixture.Kind(1)', 'Second'), @('Fixture.Items.count', '3'), @('Fixture.Items.last', 'c'),
        @('Fixture.Items.at(1)', 'b'), @('Fixture.Map.at(A)', 'first'), @('Fixture.Map.Values.first', 'first'),
        @("Fixture.Rows.pick('Id')", '[1, 2]'), @("Fixture.Rows.where('Title', 'two').first.Id", '2'),
        @('Fixture.Later()', 'done'), @('Fixture.Nothing.Length', 'null'), @('Fixture.Id(new).Length', '36'),
        @('Fixture.Missing', 'ERR: no member Fixture.Missing'), @('Nowhere.X', 'ERR: no type Nowhere'))
    $quoted = ($cases | ForEach-Object { '@"' + $_[0].Replace('"', '""') + '"' }) -join ', '
    $body = (Get-Content -LiteralPath "$PSScriptRoot\Probe.cs" -Raw -Encoding UTF8).Replace('__LINES__', $quoted)
    $source = @"
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sandbox;

public sealed record Row( int Id, string Title );
public enum Kinds { First, Second }
public sealed class Fixture
{
	public static Fixture Current { get; } = new();
	public string Name = "box";
	public static int Number => 7;
	static int Add( int a, int b ) => a + b;
	public static bool Out( int a, out bool done ) => done = a > 0;
	public static int Ref( ref int a ) => ++a;
	public static long Echo( long value ) => value;
	public static string Echo( string value ) => value;
	public static int Opt( int a, int b = 10 ) => a + b;
	public static Kinds Kind( Kinds kind ) => kind;
	public static List<string> Items = new() { "a", "b", "c" };
	public static Dictionary<long, string> Map = new() { [90071996842377217L] = "first" };
	public static Row[] Rows = { new( 1, "one" ), new( 2, "two" ) };
	public static async Task<string> Later() { await Task.Delay( 10 ); return "done"; }
	public static string Nothing => null;
	public static string Id( Guid id ) => id.ToString();
}
public static class Program
{
	public static async Task<object> Run()
	{
$body
	}
	public static void Main() => Console.WriteLine( Run().GetAwaiter().GetResult() );
}
"@
    $steps = (Get-ChildItem "$PSScriptRoot\Scenarios\*.cs" | ForEach-Object {
        "public static class Step_$($_.BaseName -replace '\W', '_')`n{`n public static async Task<object> Run()`n {`n$((Get-Content -LiteralPath $_.FullName -Raw) -creplace '\.@[A-Z]+@', '.White')`n }`n}" }) -join "`n"
    $drive = (Get-Content -LiteralPath "$PSScriptRoot\Input\Drive.cs" -Raw -Encoding UTF8).Replace('__LINES__', '@"find:x"')
    $driver = "public static class Step_Drive`n{`n public static async Task<object> Run()`n {`n$drive`n }`n}"
    [IO.File]::WriteAllText("$work\Program.cs", "$source`n$steps`n$driver")
    $refs = @("$engine\Sandbox.Engine.dll", "$engine\Sandbox.System.dll", "$engine\Sandbox.Reflection.dll", "$engine\Sandbox.Graphics.dll", "$engine\Sandbox.UI.dll", "$engine\Sandbox.Filesystem.dll", (Resolve-Path $GameDll).Path) |
        ForEach-Object { "<Reference Include=`"$([IO.Path]::GetFileNameWithoutExtension($_))`"><HintPath>$([Security.SecurityElement]::Escape($_))</HintPath></Reference>" }
    [IO.File]::WriteAllText("$work\probe.csproj", "<Project Sdk=`"Microsoft.NET.Sdk`"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup><ItemGroup>$($refs -join '')</ItemGroup></Project>")
    $env:DOTNET_ROOT = "$HOME\.dotnet"; $env:PATH = "$HOME\.dotnet;$env:PATH"
    $env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
    $build = & "$HOME\.dotnet\dotnet.exe" build "$work\probe.csproj" -nologo -v q -o "$work\out" 2>&1
    if ($LASTEXITCODE) { $build | Select-String 'error' | Select-Object -First 15; throw 'Probe.cs does not compile.' }
    "Probe.cs and the step files compiled against the engine and game assemblies."
    $got = @(& "$HOME\.dotnet\dotnet.exe" "$work\out\probe.dll")
    for ($i = 0; $i -lt $cases.Count; $i++) {
        if ($got[$i] -cne $cases[$i][1]) { $failures++; "FAIL $($cases[$i][0]): expected '$($cases[$i][1])', got '$($got[$i])'" }
    }
    "Expression reader: $($cases.Count) cases."
} finally {
    $env:TEMP = $env:TMP = $realTemp
    Remove-Item -LiteralPath $work, $temp -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $lock -Force -ErrorAction SilentlyContinue
}
if ($failures) { "FAILED: $failures"; exit 1 } else { 'PASS' }
