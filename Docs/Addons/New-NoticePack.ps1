#Requires -Version 7.4
# Private authoring only. Use an exclusive disposable workspace on a local drive.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $BoardId,
    [Parameter(Mandatory)][string] $Prompt,
    [Parameter(Mandatory)][string] $Heading,
    [Parameter(Mandatory)][string] $Message
)
$ErrorActionPreference = 'Stop'
if ($BoardId -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
    throw 'Expected a lowercase pack.board ID.'
}

# Match NoticeboardCatalog.Plain and reject malformed UTF-16 before JSON encoding.
function Assert-NoticeText([string] $Field, [string] $Text, [int] $Limit) {
    if ([string]::IsNullOrWhiteSpace($Text) -or $Text.Length -gt $Limit -or
        $Text.Length -ne $Text.Trim().Length -or $Text -match '[\p{Cc}<>\u2028\u2029]') {
        throw "Expected plain $Field text up to $Limit UTF-16 units without surrounding whitespace."
    }
    [void][Text.UTF8Encoding]::new($false, $true).GetByteCount($Text)
}
Assert-NoticeText Prompt $Prompt 48
Assert-NoticeText Heading $Heading 80
Assert-NoticeText Message $Message 512

$pack, $board = $BoardId.Split('.')
$ident = "${pack}_notices"
$asset = "$ident/boards/notice_$board.drnboard"
$definition = [ordered]@{
    SchemaVersion = 1; BoardId = $BoardId; Prompt = $Prompt; Heading = $Heading; Message = $Message
}

& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack Notices" -Asset $asset -Definition $definition
