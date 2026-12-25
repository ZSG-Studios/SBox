<#
.SYNOPSIS
    Compiles DrnPerfProbe.cs against the master engine without starting it, and parses the two drivers.
    Takes the shared build lock. Needs ~/.dotnet.
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path (Split-Path $PSScriptRoot))
. (Join-Path $repo 'Tools\Release\ReleaseRules.ps1')
$engine = Join-Path (Resolve-ReleaseEngine $null) 'bin\managed'
foreach ($f in 'Invoke-DrnPerf.ps1', 'Invoke-DrnPerfClient.ps1') {
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $f), [ref]$null, [ref]$errors)
    if ($errors) { "FAIL parse ${f}: $($errors[0].Message)"; exit 1 }
}
$work = [IO.Path]::GetFullPath("$PSScriptRoot\..\..\..\.data_drn\build\ops\probe-compile")
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
try { $null = New-Item -ItemType File -Path $lock -Value 'platform-release' } catch { throw "Another build or test run holds $lock" }
try {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
    $null = New-Item -ItemType Directory -Force $work
    $usings = 'System', 'System.Collections.Generic', 'System.Linq', 'System.Threading', 'System.Threading.Tasks', 'Sandbox', 'Sandbox.UI' |
        ForEach-Object { "using $_;" }
    $body = Get-Content -LiteralPath "$PSScriptRoot\DrnPerfProbe.cs" -Raw -Encoding UTF8
    [IO.File]::WriteAllText("$work\Program.cs", ($usings -join "`n") + "`npublic static class Probe`n{`npublic static object Run()`n{`n$body`n}`npublic static void Main() { }`n}`n")
    $refs = 'Sandbox.Engine', 'Sandbox.System', 'Sandbox.Reflection', 'Sandbox.UI' |
        ForEach-Object { "<Reference Include=`"$_`"><HintPath>$engine\$_.dll</HintPath></Reference>" }
    [IO.File]::WriteAllText("$work\probe.csproj", "<Project Sdk=`"Microsoft.NET.Sdk`"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup><ItemGroup>$($refs -join '')</ItemGroup></Project>")
    $env:DOTNET_ROOT = "$HOME\.dotnet"; $env:PATH = "$HOME\.dotnet;$env:PATH"
    $env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
    $build = & "$HOME\.dotnet\dotnet.exe" build "$work\probe.csproj" -nologo -v q -o "$work\out" 2>&1
    if ($LASTEXITCODE) { $build | Select-String 'error' | Select-Object -First 10; 'FAIL: DrnPerfProbe.cs does not compile.'; exit 1 }
    'PASS: DrnPerfProbe.cs compiles against the master engine; both drivers parse.'
} finally {
    Remove-Item -LiteralPath $lock -Force -ErrorAction SilentlyContinue
}
