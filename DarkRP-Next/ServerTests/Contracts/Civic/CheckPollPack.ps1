param([string]$Root)
. (Join-Path $PSScriptRoot '..\..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
$scratch = [IO.Directory]::CreateTempSubdirectory('qa-polls-').FullName
try {
    $generate = "$Root/Docs/Addons/New-CivicProposalPack.ps1"
    $compare = "$Root/Docs/Configuration/Compare-ProposalApprovals.ps1"
    $fields = @{ Workspace=$scratch; ProposalId='maplepark.garden'; Question='Where?'; Labels=@('Zinnia','Été','Apple') }
    $folder = & $generate @fields
    & "$Root/ServerTests/AssertPackDestination.ps1" $generate $fields
    $manifest = Get-Content "$folder/maplepark_poll.sbproj" -Raw | ConvertFrom-Json
    if ($folder -cne [IO.Path]::Combine($scratch,'maplepark_poll') -or $manifest.Resources -cne 'maplepark/polls/garden.drnpoll' -or
        $manifest.Type -cne 'addon' -or $manifest.Ident -cne 'maplepark_poll' -or $manifest.IncludeSourceFiles -isnot [bool] -or
        $manifest.IncludeSourceFiles -or $manifest.Metadata.ParentPackage -cne 'local.darkrp_next') { throw 'Invalid proposal manifest' }
    $asset = "$folder/Assets/$($manifest.Resources)"
    $other = "$Root/Examples/Addons/WillowQuay/Assets/willowquay/polls/riverside.drnpoll"
    $before = "$scratch/before.json"
    $next = "$scratch/next.json"
    $rules = Get-Content "$Root/Docs/Configuration/proposal-approvals.example.json" -Raw | ConvertFrom-Json -AsHashtable
    $rules[$fields.ProposalId] = @{ Question=$fields.Question; Labels=$fields.Labels }
    $rules | ConvertTo-Json -Depth 4 | Set-Content $before
    $rules[$fields.ProposalId].Labels = $fields.Labels[1,0,2]
    $rules | ConvertTo-Json -Depth 4 | Set-Content $next
    $rows = @(& $compare -Before $before -Candidate $next -Proposals $asset,$other)
    $maple = $rows | Where-Object ProposalId -CEQ $fields.ProposalId
    $willow = $rows | Where-Object ProposalId -CEQ 'willowquay.riverside'
    if ($rows.Count -ne 2 -or !$maple.ReviewChanged -or $maple.Result -cne 'LabelsMismatch' -or
        $willow.ReviewChanged -or $willow.Result -cne 'ExactMatch' -or $willow.CandidateValid -or $maple.CandidateValid) {
        throw 'Expected one reordered review to invalidate both proposal rows'
    }
    [GameManager]::CheckGeneratedPoll((Get-Content $asset -Raw),(Get-Content $other -Raw),
        (Get-Content $before -Raw),(Get-Content $next -Raw))
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).Path
    if ($resolved -ne $scratch -or (Split-Path $resolved -Parent) -ne [IO.Path]::GetTempPath().TrimEnd('\') -or
        (Get-Item -LiteralPath $resolved).LinkType) { throw 'Unexpected poll cleanup path' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
} finally { Restore-DrnTemp $drnTempOld }
