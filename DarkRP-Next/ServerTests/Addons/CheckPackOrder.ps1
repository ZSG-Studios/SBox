# Run in a fresh process because Get-PackOrder compiles its own production reader.
param([string]$Workspace, [string]$Job, [string]$Agenda)
$ErrorActionPreference = 'Stop'
$docs = "$PSScriptRoot/../../Docs/Addons"
$path = Join-Path $Workspace 'order.json'
$jobId = 'local.elmbridge_jobs'
$agendaId = 'local.elmbridgeagenda_briefs'
$records = @(
    @{ SchemaVersion=1; PackId=$agendaId; Dependencies=@($jobId) },
    @{ SchemaVersion=1; PackId=$jobId; Dependencies=@($agendaId) }
)
$records | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $path
$partial = @()
$cycle = $false
try { & "$docs/Get-PackOrder.ps1" -Manifest $path | ForEach-Object { $partial += $_ } }
catch { $cycle = $_.Exception.Message -like 'Dependency cycle blocks *' }
if (!$cycle -or $partial.Count) { throw 'Cycle must reject the entire batch' }
$records[1].Dependencies = @()
$records | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $path
$order = @(& "$docs/Get-PackOrder.ps1" -Manifest $path)
if (($order -join ',') -cne "$jobId,$agendaId") { throw 'Corrected order must place job first' }
function Assert-PackSetRejected([string[]]$Projects, [string]$Expected) {
    $partial = @()
    $rejected = $false
    try { & "$docs/Test-PackSet.ps1" -Manifest $path -Project $Projects | ForEach-Object { $partial += $_ } }
    catch {
        if ($_.Exception.Message -cne $Expected) { throw }
        $rejected = $true
    }
    if (!$rejected -or $partial.Count) { throw "Expected rejection without partial rows for $Expected" }
}
Assert-PackSetRejected @($Job) "Missing project for $agendaId."
# A different resource in a different folder still shares the original Org.Ident.
$alternate = (New-Item -ItemType Directory -Path "$Workspace/alternate").FullName
$duplicate = & "$docs/New-JobPack.ps1" -Workspace $alternate -JobId 'elmbridge.clerk' -DisplayName 'Town Clerk'
Assert-PackSetRejected @($Agenda,$Job,"$duplicate/elmbridge_jobs.sbproj") "Duplicate project identity $jobId."
# A valid dependency graph using a content ID still cannot identify the actual project.
$contentId = 'elmbridge.archivist'
$records[0].Dependencies = @($contentId)
$records[1].PackId = $contentId
$records | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $path
Assert-PackSetRejected @($Agenda,$Job) "No dependency record for $jobId."
$records[0].Dependencies = @($jobId)
$records[1].PackId = $jobId
$records | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $path
$rows = @(& "$docs/Test-PackSet.ps1" -Manifest $path -Project $Agenda,$Job)
if (($rows.ResourceType -join ',') -cne 'Job,JobAgenda' -or ($rows.PackId -join ',') -cne "$jobId,$agendaId" -or
    ($rows.ContentId -join ',') -cne "$contentId,$contentId") {
    throw 'Repaired projects must follow validated order'
}
'PASS offline pack cycle, ordered retry and complete project set'

# Reverse only the dependency edge, keeping both projects and their resources fixed.
$reversed = Join-Path $Workspace 'reversed.json'
$records[0].Dependencies = @()
$records[1].Dependencies = @($agendaId)
$records | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $reversed
$diff = & "$docs/Compare-PackInventory.ps1" -Before $Job,$Agenda -After $Job,$Agenda -BeforeManifest $path -AfterManifest $reversed
if (($diff.Packs.PackId -join ',') -cne "$jobId,$agendaId" -or
    ($diff.Packs.BeforePosition -join ',') -ne '1,2' -or ($diff.Packs.AfterPosition -join ',') -ne '2,1' -or
    ($diff.Packs.Change -join ',') -cne 'Reordered,Reordered' -or
    ($diff.Resources.Change -join ',') -cne 'Unchanged,Unchanged' -or
    ($diff.Resources.BeforePackId -join ',') -cne "$jobId,$agendaId" -or
    ($diff.Resources.AfterPackId -join ',') -cne "$jobId,$agendaId") {
    throw 'Dependency-only reversal should change positions without changing either resource'
}
'PASS dependency-only pack reversal preserves resource identity and bytes'
