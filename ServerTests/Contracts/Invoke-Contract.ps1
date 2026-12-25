# Runs a contract on Windows PowerShell 5.1 (ruling R-52): instead of Add-Type (C# 5 on 5.1), the sources are compiled
# as a throwaway net11.0 console project with the given defines, and $Main (C# statements) runs as its entry point.
# The build goes to .data_drn/tmp/qa/drn-qa/contracts/<Name> with node reuse and shared compilation off (CLAUDE.md "Builds").
# Exit code: 0 when Main returns; the runner throws with the program's output otherwise.
function Invoke-DrnContract {
    param(
        [Parameter(Mandatory)] [string] $Name,
        [Parameter(Mandatory)] [string[]] $Sources,
        [string[]] $Defines = @(),
        [Parameter(Mandatory)] [string] $Main,
        [string[]] $Usings = @(),
        # Extra assemblies by path (for example the SDK's own Roslyn for the architecture contract).
        [string[]] $References = @(),
        # Arguments passed to the program (Main reads them as args).
        [string[]] $Arguments = @()
    )
    $ErrorActionPreference = 'Stop'
    . (Join-Path $PSScriptRoot '..\DataFolder.ps1')
    try {
    $work = Join-Path ([IO.Path]::GetTempPath()) "drn-qa/contracts/$Name"
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    $compile = ($Sources | ForEach-Object {
        $full = (Resolve-Path -LiteralPath $_).Path
        "    <Compile Include=`"$([Security.SecurityElement]::Escape($full))`" />"
    }) -join "`n"
    $defineText = (@('TRACE') + $Defines) -join ';'
    $referenceText = ($References | ForEach-Object {
        $full = (Resolve-Path -LiteralPath $_).Path
        "    <Reference Include=`"$([IO.Path]::GetFileNameWithoutExtension($full))`"><HintPath>$([Security.SecurityElement]::Escape($full))</HintPath></Reference>"
    }) -join "`n"
    $project = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>disable</ImplicitUsings>
    <Nullable>disable</Nullable>
    <LangVersion>latest</LangVersion>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <DefineConstants>$defineText</DefineConstants>
    <NoWarn>`$(NoWarn);CS1701;CS1702;CS0162;CS0168;CS0219;CS0414;CS0649;CS0169;CS8321;CS0067</NoWarn>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
$compile
    <Compile Include="ContractMain.cs" />
$referenceText
  </ItemGroup>
</Project>
"@
    $usingText = ($Usings | ForEach-Object { "using $_;" }) -join "`n"
    $entry = @"
$usingText
public static class DrnContractMain
{
    public static int Main( string[] args )
    {
        try
        {
$Main
            return 0;
        }
        catch ( System.Exception e )
        {
            System.Console.Error.WriteLine( e );
            return 1;
        }
    }
}
"@
    [IO.File]::WriteAllText((Join-Path $work "$Name.csproj"), $project)
    [IO.File]::WriteAllText((Join-Path $work 'ContractMain.cs'), $entry)
    $env:MSBUILDDISABLENODEREUSE = '1'
    $env:UseSharedCompilation = 'false'
    $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $dotnet = Join-Path $env:USERPROFILE '.dotnet/dotnet.exe'
    if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
    & $dotnet run --project (Join-Path $work "$Name.csproj") -c Debug -nologo -- @Arguments
    if ($LASTEXITCODE) { throw "Contract $Name failed ($LASTEXITCODE)" }
    } finally { Restore-DrnTemp $drnTempOld }
}
