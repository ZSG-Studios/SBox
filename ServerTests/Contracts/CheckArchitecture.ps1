# Parse both conditional views in process. No game outputs or editor required.
# Windows PowerShell 5.1 (ruling R-52): compiled as a net11.0 project against the installed SDK's own Roslyn.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Invoke-Contract.ps1"
$sdk = Get-ChildItem (Join-Path $env:USERPROFILE '.dotnet/sdk'), "$env:ProgramFiles/dotnet/sdk" -Directory -ErrorAction SilentlyContinue |
    Where-Object { Test-Path "$($_.FullName)/Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll" } | Sort-Object Name -Descending | Select-Object -First 1
if (!$sdk) { throw 'No .NET SDK with Roslyn/bincore found' }
$roslyn = "$($sdk.FullName)/Roslyn/bincore"
Invoke-DrnContract -Name Architecture -Sources "$PSScriptRoot/Architecture.cs" `
    -References "$roslyn/Microsoft.CodeAnalysis.dll", "$roslyn/Microsoft.CodeAnalysis.CSharp.dll" `
    -Main "Architecture.Check( @`"$((Resolve-Path "$PSScriptRoot/../../Code/Roleplay").Path)`" );"
