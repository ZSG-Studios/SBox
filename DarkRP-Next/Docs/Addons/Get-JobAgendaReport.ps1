#Requires -Version 7.4
# Report ID relationships in public inventory rows. No operator files or approvals.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateNotNullOrEmpty()][string[]] $Project)
$ErrorActionPreference = 'Stop'

$inventory = & "$PSScriptRoot/Get-PackInventory.ps1" -Project $Project
$pairs = [Collections.Generic.SortedDictionary[string,object]]::new([StringComparer]::Ordinal)
foreach ($row in $inventory) {
    if ($row.ResourceType -cnotin 'Job','JobAgenda') { continue }
    $id = $row.ContentId
    if (!$pairs.ContainsKey($id)) {
        $pairs.Add($id, @{
            Job = [Collections.Generic.List[string]]::new()
            JobAgenda = [Collections.Generic.List[string]]::new()
        })
    }
    $pairs[$id][$row.ResourceType].Add($row.Project)
}

foreach ($entry in $pairs.GetEnumerator()) {
    $definitions = $entry.Value.Job
    $briefs = $entry.Value.JobAgenda
    # Both built-in IDs are known to the agenda catalog even when selection is disabled.
    $builtIn = $entry.Key -cin 'drn.citizen','drn.courier'
    $target = if ($builtIn -and $definitions.Count) { 'ReservedId' }
              elseif ($builtIn) { 'BuiltIn' }
              elseif (!$definitions.Count) { 'MissingProvider' }
              elseif ($definitions.Count -gt 1) { 'DuplicateProvider' }
              else { 'Defined' }
    $agenda = if (!$briefs.Count) { 'NoBrief' }
              elseif ($briefs.Count -gt 1) { 'DuplicateBrief' }
              else { 'OneBrief' }
    [pscustomobject]@{
        JobId = $entry.Key
        Target = $target
        Agenda = $agenda
        DefinitionProjects = $definitions.ToArray()
        BriefProjects = $briefs.ToArray()
    }
}
