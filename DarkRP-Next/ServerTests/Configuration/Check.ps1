[CmdletBinding()]
param(
    [switch] $Generate,
    [string] $DotNet
)
. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
try {

$ErrorActionPreference = 'Stop'
if (!$DotNet) {
    $localSdk = Join-Path $HOME '.dotnet/dotnet.exe'
    $DotNet = if (Test-Path $localSdk) { $localSdk } else { 'dotnet' }
}
$artifacts = Join-Path ([System.IO.Path]::GetTempPath()) 'drn-settings-check'
$fixture = $null
Push-Location (Join-Path $PSScriptRoot '../..')
try {
    $arguments = @('run', '--project', 'ServerTests/Configuration/Configuration.csproj', '--artifacts-path', $artifacts)
    if ($Generate) { $arguments += @('--', '--generate') }
    else {
        $docs = 'Docs/Configuration'
        & "$PSScriptRoot/../CheckCommandIndex.ps1" Configuration
        & "$PSScriptRoot/CheckCustodyScene.ps1"
        $reports = @{}
        foreach ($name in 'old-town','harbor','base') {
            $layers = @{ Base = "$docs/Presets/small-city.json" }
            if ($name -ne 'base') { $layers.Map = "$docs/Maps/$name.json" }
            $reports[$name] = @(& "$docs/Compare-Settings.ps1" @layers -All)
        }
        $fixture = [IO.Path]::GetTempFileName()
        $taxFile = [IO.Path]::GetTempFileName()
        try {
            $reports.Needs = @(
                foreach ($json in '{}','{"SecondsPerPoint":1}','{"Enabled":true,"SecondsPerPoint":3600}',
                    '{"SecondsPerPoint":0}','{"SecondsPerPoint":3601}','{"Enabled":true,"\u0045nabled":false}','{') {
                    foreach ($reverse in $false,$true) {
                        $left = if ($reverse) { $json } else { '{}' }
                        $right = if ($reverse) { '{}' } else { $json }
                        Set-Content -LiteralPath $fixture -Value $left
                        Set-Content -LiteralPath $taxFile -Value $right
                        $rows = @()
                        $failed = $false
                        try {
                            & "$docs/Compare-NeedsPolicy.ps1" -Before $fixture -Candidate $taxFile |
                                ForEach-Object { $rows += $_ }
                        } catch { $failed = $true }
                        if ($failed -and $rows.Count) { throw 'Invalid needs comparison leaked partial output' }
                        @{ Left = $left; Right = $right; Failed = $failed; Rows = $rows }
                    }
                }
            )
            $preview = "$docs/Preview-FirstInstall.ps1"
            $reports.Fresh = @(& $preview)
            '{"Modules":{"Jobs":false}}' | Set-Content $fixture
            $reports.NoJobs = @(& $preview -Map $fixture)
            '{"Modules":{"Jobs":false,"Unknown":true}}' | Set-Content $fixture
            $partial = @()
            $invalid = $false
            try { & $preview -Map $fixture | ForEach-Object { $partial += $_ } }
            catch { $invalid = $_.Exception.Message -like 'Check -Base, -Map*' }
            if (!$invalid -or $partial.Count) { throw 'Invalid map must reject first-install preview before output' }
            $setup = @{
                BuiltinJobs = "$docs/builtin-jobs.disabled.json"
                Approvals = "$docs/job-approvals.example.json"
                AgendaApprovals = "$docs/job-agenda-approvals.example.json"
                Salaries = $fixture
                Tax = "$docs/salary-tax.example.json"
                Definitions = @('Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob')
                Briefs = @('Examples/Addons/HarborAgenda/Assets/harboragenda/briefs/dock_clerk.drnbrief')
            }
            '{"IntervalSeconds":600,"Amounts":{"drn.courier":17,"harbor.dock_clerk":50}}' | Set-Content $fixture
            $rows = @(& "$docs/Test-JobSetup.ps1" @setup)
            $clerk = $rows | Where-Object JobId -CEQ 'harbor.dock_clerk'
            $courier = $rows | Where-Object JobId -CEQ 'drn.courier'
            if ($rows.Count -ne 3 -or $courier.Policy -cne 'Disabled' -or !$courier.InCatalog -or $courier.Gross -ne 17 -or
                $clerk.MaxOccupants -ne 2 -or $clerk.Agenda -cne 'ExactMatch' -or $clerk.Net -ne 44) {
                throw 'Unexpected job setup snapshot'
            }
            $ids = 'drn.citizen','drn.courier','harbor.dock_clerk'
            foreach ($row in $rows) {
                $quote = & "$docs/Preview-Salary.ps1" -JobId $row.JobId -Salaries $fixture -Tax $setup.Tax -ActiveJobIds $ids
                if ($row.InCatalog -ne $quote.JobActive -or $row.Gross -ne $quote.Gross -or $row.Tax -ne $quote.Tax -or
                    $row.Net -ne $quote.Net -or $row.IntervalSeconds -ne $quote.IntervalSeconds) {
                    throw "Setup and individual salary preview disagree for $($row.JobId)"
                }
            }
            $setup.Briefs = @()
            '{}' | Set-Content $taxFile
            foreach ($failure in '*harbor.dock_clerk*MissingBrief*','Salary job harbor.dock_clerk *ActiveJobIds*') {
                $partial = @()
                $rejected = $false
                try { & "$docs/Test-JobSetup.ps1" @setup | ForEach-Object { $partial += $_ } }
                catch { $rejected = $_.Exception.Message -like $failure }
                if (!$rejected -or $partial.Count) { throw "Expected buffered rejection for $failure" }
                $setup.Approvals = $setup.AgendaApprovals = $taxFile
            }
            'Verified job setup status, salary parity and buffered failures'
            $reports.Burst = @(
                foreach ($json in '{}','{"MaxRoots":1,"WindowSeconds":60}','{"MaxRoots":1000,"WindowSeconds":1}') {
                    Set-Content -LiteralPath $fixture -Value $json
                    $rows = @(& "$docs/Compare-BuildingBurst.ps1" -Before "$docs/building-burst.small.json" -Candidate $fixture)
                    @{ Policy=$json; Rows=$rows }
                }
            )
            $models = "$docs/Compare-BuildingModels.ps1"
            $paths = 'models/chair.vmdl','models/table.vmdl'
            $reports.Models = @(
                foreach ($json in '{"Allowed":[]}','{"Allowed":["models/chair.vmdl"]}',
                    '{"Allowed":["models/chair.vmdl"],"Blocked":["models/chair.vmdl"]}') {
                    Set-Content -LiteralPath $taxFile -Value '{}'
                    Set-Content -LiteralPath $fixture -Value $json
                    $rows = @(& $models -Before $taxFile -Candidate $fixture -ModelPaths $paths)
                    @{ Policy=$json; Rows=$rows }
                }
            )
            $partial = @()
            $invalid = $false
            try {
                & $models -Before $taxFile -Candidate $fixture -ModelPaths 'models/chair.vmdl','Invalid' |
                    ForEach-Object { $partial += $_ }
            } catch { $invalid = $_.Exception.Message -like 'ModelPaths requires*' }
            if (!$invalid -or $partial.Count) { throw 'Expected invalid trailing query to reject the entire model report' }

            $salary = "$docs/salaries.harbor.json"
            $reports.Salary = @(
                foreach ($case in @(
                    @('drn.citizen',1250), @('harbor.dock_clerk',1250), @('drn.courier',1250),
                    @('drn.citizen',1250,7), @('drn.citizen',9999,1),
                    @('drn.citizen',10000,1000000), @('drn.citizen',0,1000000)
                )) {
                    if ($case.Count -eq 3) {
                        $salary = $fixture
                        @{ Amounts = @{ 'drn.citizen' = $case[2] } } | ConvertTo-Json | Set-Content -LiteralPath $salary
                    }
                    @{ RateBasisPoints = $case[1] } | ConvertTo-Json | Set-Content -LiteralPath $taxFile
                    @{
                        Policy = Get-Content -LiteralPath $salary -Raw
                        Tax = Get-Content -LiteralPath $taxFile -Raw
                        Id = $case[0]
                        Preview = & "$docs/Preview-Salary.ps1" -Salaries $salary -Tax $taxFile -JobId $case[0]
                    }
                }
            )
        } finally { Remove-Item -LiteralPath $taxFile }
        $harborJobs = @('drn.citizen','harbor.dock_clerk')
        $reports.Salary += @(
            foreach ($case in @(
                @('harbor','drn.citizen',$harborJobs),
                @('harbor','drn.courier',($harborJobs + 'drn.courier')),
                @('harbor','drn.courier',$harborJobs),
                @('harbor','drn.citizen',@('drn.citizen')),
                @('empty','drn.citizen',@()),
                @('empty','drn.citizen',@('drn.citizen','drn.citizen'))
            )) {
                $inputFiles = @{
                    Salaries = "$docs/salaries.$($case[0]).json"
                    Tax = "$docs/salary-tax.example.json"
                    JobId = $case[1]
                    ActiveJobIds = $case[2]
                }
                $rejected = $false
                $rows = @(try { & "$docs/Preview-Salary.ps1" @inputFiles } catch { $rejected = $true })
                if ($rows.Count -ne [int](!$rejected)) { throw 'Unexpected salary preview row count' }
                @{
                    Policy = Get-Content -LiteralPath $inputFiles.Salaries -Raw
                    Tax = Get-Content -LiteralPath $inputFiles.Tax -Raw
                    Id = $case[1]
                    Active = $case[2]
                    Preview = if (!$rejected) { $rows[0] } else { $null }
                    Rejected = $rejected
                }
            }
        )
        $reports | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $fixture -Encoding utf8
        $arguments += @('--', '--map-reports', $fixture)
    }
    & $DotNet @arguments
    if ($LASTEXITCODE -ne 0) { throw "Configuration checks failed with exit code $LASTEXITCODE." }
}
finally {
    Pop-Location
    if ($fixture) { Remove-Item -LiteralPath $fixture }
}
} finally { Restore-DrnTemp $drnTempOld }
