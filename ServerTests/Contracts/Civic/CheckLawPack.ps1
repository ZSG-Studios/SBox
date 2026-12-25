param([string]$Root, [string]$Charter)
. (Join-Path $PSScriptRoot '..\..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
$scratch = [IO.Directory]::CreateTempSubdirectory('qa-laws-').FullName
try {
    $generate = "$Root/Docs/Addons/New-LawTemplatePack.ps1"
    $compare = "$Root/Docs/Configuration/Compare-LawTemplateApprovals.ps1"
    $id = 'rosequay.arcade'
    $before = "$scratch/before.json"
    $next = "$scratch/next.json"
    '{}' | Set-Content $before
    $other = "$Charter/ferry.drnlaw"
    $ferry = Get-Content $other -Raw | ConvertFrom-Json
    foreach ($units in 256,257,512) {
        $workspace = (New-Item -ItemType Directory -Path "$scratch/$units").FullName
        $text = 'Été "A" 🌿'.PadRight($units,'x')
        $fields = @{ Workspace=$workspace; TemplateId=$id; SuggestedText=$text }
        $folder = & $generate @fields
        & "$Root/ServerTests/AssertPackDestination.ps1" $generate $fields
        $project = Get-Content "$folder/rosequay_charter.sbproj" -Raw | ConvertFrom-Json
        if ($folder -cne [IO.Path]::Combine($workspace,'rosequay_charter') -or $project.Ident -cne 'rosequay_charter' -or
            $project.Resources -cne 'rosequay/charter/arcade.drnlaw' -or $project.Metadata.ParentPackage -cne 'local.darkrp_next' -or
            $project.Type -cne 'addon' -or $project.IncludeSourceFiles -isnot [bool] -or $project.IncludeSourceFiles) { throw 'Invalid charter manifest' }
        $asset = "$folder/Assets/$($project.Resources)"
        $raw = Get-Content $asset -Raw
        if (((($raw | ConvertFrom-Json).PSObject.Properties.Name | Sort-Object) -join ',') -cne 'SuggestedText,TemplateId') { throw 'Unexpected law fields' }
        $rules = @{ $id = @{ SuggestedText=$text } }
        $rules | ConvertTo-Json | Set-Content $next
        $rows = @(& $compare -Before $before -Candidate $next -Suggestions $asset,$other)
        $match = $rows | Where-Object TemplateId -CEQ $id
        if ($rows.Count -ne 2 -or $match.Result -cne 'ExactMatch' -or $match.ReviewedUnits -ne $units -or
            $match.ExceedsDefaultLimit -ne ($units -gt 256) -or $rows.CandidateValid -contains $false -or
            $rows.Result -cnotcontains 'Unreviewed') { throw "Incorrect review boundary at $units" }
        $valid = Get-Content $next -Raw
        $rules[$ferry.TemplateId] = @{ SuggestedText=$ferry.SuggestedText + '!' }
        $rules | ConvertTo-Json | Set-Content $next
        $rows = @(& $compare -Before $before -Candidate $next -Suggestions $asset,$other)
        if ($rows.Count -ne 2 -or $rows.CandidateValid -contains $true -or $rows.Result -cnotcontains 'ExactMatch' -or
            $rows.Result -cnotcontains 'TextMismatch') { throw 'Mixed review must reject both rows' }
        [GameManager]::CheckCharter($raw,$id,$text,(Get-Content $other -Raw),$valid,(Get-Content $next -Raw))
    }
    $rules[$id].SuggestedText += '!'
    $rules | ConvertTo-Json | Set-Content $next
    $rejected = $false
    try { & $compare -Before $before -Candidate $next -Suggestions $asset | Out-Null }
    catch { $rejected = $_.Exception.Message -like 'Candidate *1-512*' }
    if (!$rejected) { throw 'Expected oversized law review rejection' }
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).Path
    if ($resolved -ne $scratch -or (Split-Path $resolved -Parent) -ne [IO.Path]::GetTempPath().TrimEnd('\') -or
        (Get-Item -LiteralPath $resolved).LinkType) { throw 'Unexpected charter cleanup path' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
} finally { Restore-DrnTemp $drnTempOld }
