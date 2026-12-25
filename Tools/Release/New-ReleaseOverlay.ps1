# Build a private overlay for a lean release stage. Use a frozen source tree
# and its clean editor compile tree. Never point Output at a live project.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$FrozenRoot,
    [Parameter(Mandatory)][string]$CompiledAssets,
    [Parameter(Mandatory)][string]$LeanProject,
    [Parameter(Mandatory)][string]$Output,
    [string]$PreviewFiles,
    [ValidateSet('Release','DEV')][string]$Channel = 'Release'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseRules.ps1')
. (Join-Path $PSScriptRoot 'SandboxAssets.ps1')
# Sandbox's files ship with s&box: the overlay neither asks for them nor carries them. The package and bundle checks
# (no Sandbox assets, clean client) decide whether anything is missing.
$sandbox = Get-SandboxAssets
if (Test-Path -LiteralPath $Output) { throw 'Use a fresh overlay path.' }
$project = Get-Content -Raw -LiteralPath $LeanProject | ConvertFrom-Json
$ident = if ($Channel -eq 'DEV') { 'darkrp_next_dev' } else { 'darkrp_next' }
$item = if ($Channel -eq 'DEV') { 3860518432L } else { 3860524690L }
if ($project.Org -cne 'zsg' -or $project.Ident -cne $ident -or
    $project.Metadata.WorkshopId -ne $item -or $project.IncludeSourceFiles -ne $false) {
    throw "Expected the source-disabled DarkRP Next $Channel project."
}
function Get-VerifiedOverviewFiles([string]$Assets) {
    $overview = [ordered]@{
        'textures/drn/map/downtown_overview.png'  = 'A1A7D2C9099F09461EE5125819253A90280FA6B4FB5846A1A8A75734D91EAD73'
        'textures/drn/map/downtown_overview.json' = '83BE5C18C164A72F31BC52B99FB5ED17E147F01355B3A5A51E920FE9E04E56AD'
    }
    foreach ($name in $overview.Keys) {
        $path = Join-Path $Assets $name
        if (!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $overview[$name]) {
            throw "Missing or incorrect downtown overview: $path"
        }
    }
    return $overview.Keys
}
$mapFiles = @(Get-VerifiedOverviewFiles "$FrozenRoot/Assets")
$arrival = 'UI/drn/downtown-arrival.png'
$arrivalHash = '39A72DFA51EFE082C95F635F32BCC4BFA4D815E344114C65C86203D5A56B06BD'
$spawnRoots = @('spawnlists/drn/decor.spawn', 'spawnlists/drn/kitchen_bath.spawn', 'spawnlists/drn/lights_tech.spawn', 'spawnlists/drn/doors_fences.spawn', 'spawnlists/drn/ornaments.spawn', 'spawnlists/drn/signs_street.spawn', 'spawnlists/drn/structure.spawn', 'spawnlists/drn/shop.spawn', 'spawnlists/drn/industrial.spawn', 'spawnlists/drn/pipes.spawn', 'spawnlists/drn/toys.spawn')
$spawnFiles = foreach ($root in $spawnRoots) {
    foreach ($name in $root, "${root}_c") {
        $path = Join-Path $CompiledAssets $name
        if (!(Test-Path -LiteralPath $path -PathType Leaf) -or !(Get-Item -LiteralPath $path).Length) {
            throw "Missing or empty $Channel spawnlist resource: $name"
        }
        $name
    }
}
$inputs = $spawnRoots + $mapFiles + @($arrival)
$required = $spawnFiles + $mapFiles + @($arrival)
$code = Get-Content -Raw -LiteralPath "$FrozenRoot/Code/Roleplay/Modules/Downtown/DowntownDoors.cs"
$cues = @([regex]::Matches($code,'sounds/drn/door/[a-z0-9_]+\.sound') | ForEach-Object Value | Sort-Object -Unique)
if ($cues.Count -ne 15) { throw 'Review the frozen door cue set.' }
foreach ($name in 'roller_long','wood_open','wood_close','wood_close_end') {
    if ($cues -cnotcontains "sounds/drn/door/$name.sound") { throw "Missing cue $name" }
}
foreach ($cue in $cues) {
    $base = $cue.Substring(0,$cue.Length-6)
    $sounds = (Get-Content -Raw -LiteralPath "$FrozenRoot/Assets/$cue" | ConvertFrom-Json).Sounds
    if (@($sounds).Count -ne 1 -or @($sounds)[0] -cne "$base.vsnd") { throw "Bad mapping for $cue" }
    $inputs += @($cue,"$base.wav")
    $required += @($cue,"${cue}_c","$base.vsnd_c")
}
# Hinges use constant material channels. Resolve their exact generated textures from each compiled material.
$hingeRoots = @('materials/drn/door/hinge_dark.vmat', 'materials/drn/door/hinge_satin.vmat')
$inputs += $hingeRoots
$hingeDefault = 'materials/default/default_color_tga_a57ae866.generated.vtex'
if (!(Get-Item -LiteralPath "$CompiledAssets/${hingeDefault}_c" -ErrorAction Stop).Length) { throw "Empty texture $hingeDefault" }
if ($required -cnotcontains "${hingeDefault}_c") { $required += "${hingeDefault}_c" }
foreach ($material in $hingeRoots) {
    $compiledMaterial = "${material}_c"
    $hingeRefs = Get-ExternalReferences "$CompiledAssets/$compiledMaterial"
    if (!$hingeRefs.Contains('shaders/standard.shader') -or !$hingeRefs.Contains($hingeDefault) -or
        [regex]::Matches($hingeRefs, 'materials/[a-z0-9_./]+\.vtex').Count -ne 4) {
        throw "Review changed dependencies for $material"
    }
    $prefix = [regex]::Escape($material.Substring(0, $material.Length - 5))
    $required += @($material, $compiledMaterial)
    foreach ($channelName in 'color','normal','ambientocclusion') {
        $pattern = "${prefix}_vmat_g_t${channelName}_[0-9a-f]{8}\.generated\.vtex"
        $matchesForChannel = [regex]::Matches($hingeRefs, $pattern)
        if ($matchesForChannel.Count -ne 1) { throw "Review $material dependency for $channelName" }
        $texture = $matchesForChannel[0].Value + '_c'
        if (!(Get-Item -LiteralPath "$CompiledAssets/$texture" -ErrorAction Stop).Length) { throw "Empty texture $texture" }
        $required += $texture
    }
}
# Asphalt shares the iron normal/roughness input pair and the hinges' default texture.
$asphalt = 'materials/drn/door/manhole_asphalt.vmat'
$inputs += @($asphalt, 'materials/drn/door/iron_normal.png', 'materials/drn/door/iron_rough.png')
$asphaltRefs = Get-ExternalReferences "$CompiledAssets/${asphalt}_c"
if (!$asphaltRefs.Contains("shaders/standard.shader`0") -or !$asphaltRefs.Contains("$hingeDefault`0") -or
    [regex]::Matches($asphaltRefs, 'materials/[a-z0-9_./]+\.vtex').Count -ne 4) {
    throw "Review changed dependencies for $asphalt"
}
$required += @($asphalt, "${asphalt}_c")
foreach ($stem in 'manhole_asphalt_vmat_g_tcolor','manhole_asphalt_vmat_g_tambientocclusion','iron_normal_png') {
    $refs = [regex]::Matches($asphaltRefs, "materials/drn/door/${stem}_[0-9a-f]{8}\.generated\.vtex\x00")
    if ($refs.Count -ne 1) { throw "Review $asphalt dependency for $stem" }
    $texture = $refs[0].Value.TrimEnd([char]0) + '_c'
    if (!(Get-Item -LiteralPath "$CompiledAssets/$texture" -ErrorAction Stop).Length) { throw "Empty texture $texture" }
    $required += $texture
}
# The project sky material selects the shader. Keep source private. Master collects project shader sources independently of IncludeSourceFiles.
$skyMaterial = 'materials/drn/sky/downtown_sky.vmat'
$skyShader = 'materials/drn/sky/downtown_sky.shader'
$inputs += @($skyMaterial, $skyShader)
$skyRefs = Get-ExternalReferences "$CompiledAssets/${skyMaterial}_c"
$skyBytes = [IO.File]::ReadAllBytes("$CompiledAssets/${skyShader}_c")
if (!$skyRefs.Contains("$skyShader`0") -or $skyBytes.Length -le 4 -or [Text.Encoding]::ASCII.GetString($skyBytes,0,4) -cne 'SLGC') {
    throw "Missing $Channel sky shader or changed material dependency."
}
$required += @($skyMaterial, "${skyMaterial}_c", "${skyShader}_c")
# Each jamb uses shared wood or steel maps plus its own generated occlusion texture.
$jambs = [ordered]@{ jamb_wood = 'oak'; jamb_steel = 'steel' }
foreach ($jamb in $jambs.Keys) {
    $surface = $jambs[$jamb]
    $jambRoot = "materials/drn/door/$jamb.vmat"
    $inputs += $jambRoot
    foreach ($map in 'color','normal','rough') { $inputs += "materials/drn/door/${surface}_$map.png" }
    $jambRefs = Get-ExternalReferences "$CompiledAssets/${jambRoot}_c"
    if (!$jambRefs.Contains("shaders/standard.shader`0") -or !$jambRefs.Contains("$hingeDefault`0") -or
        [regex]::Matches($jambRefs, 'materials/[a-z0-9_./]+\.vtex').Count -ne 4) {
        throw "Review changed dependencies for $jambRoot"
    }
    $required += @($jambRoot, "${jambRoot}_c")
    foreach ($stem in "${surface}_color_png","${surface}_normal_png","${jamb}_vmat_g_tambientocclusion") {
        $matchesForMap = [regex]::Matches($jambRefs, "materials/drn/door/${stem}_[0-9a-f]{8}\.generated\.vtex\x00")
        if ($matchesForMap.Count -ne 1) { throw "Review $jambRoot dependency for $stem" }
        $texture = $matchesForMap[0].Value.TrimEnd([char]0) + '_c'
        if (!(Get-Item -LiteralPath "$CompiledAssets/$texture" -ErrorAction Stop).Length) { throw "Empty texture $texture" }
        $required += $texture
    }
}
# Steel roller doors load this material by name: flat colour and occlusion plus the shared steel normal and roughness.
$rollerSteel = 'materials/drn/door/roller_steel.vmat'
$inputs += @($rollerSteel, 'materials/drn/door/steel_normal.png', 'materials/drn/door/steel_rough.png')
$rollerRefs = Get-ExternalReferences "$CompiledAssets/${rollerSteel}_c"
if (!$rollerRefs.Contains("shaders/standard.shader`0") -or !$rollerRefs.Contains("$hingeDefault`0") -or
    [regex]::Matches($rollerRefs, 'materials/[a-z0-9_./]+\.vtex').Count -ne 4) {
    throw "Review changed dependencies for $rollerSteel"
}
$required += @($rollerSteel, "${rollerSteel}_c")
foreach ($stem in 'roller_steel_vmat_g_tcolor','roller_steel_vmat_g_tambientocclusion','steel_normal_png') {
    $refs = [regex]::Matches($rollerRefs, "materials/drn/door/${stem}_[0-9a-f]{8}\.generated\.vtex\x00")
    if ($refs.Count -ne 1) { throw "Review $rollerSteel dependency for $stem" }
    $texture = $refs[0].Value.TrimEnd([char]0) + '_c'
    if (!(Get-Item -LiteralPath "$CompiledAssets/$texture" -ErrorAction Stop).Length) { throw "Empty texture $texture" }
    if ($required -cnotcontains $texture) { $required += $texture }
}
# Window break cues are chosen by glass type in code.
foreach ($name in 'shatter','heavy','laminate','light','mesh') {
    $cue = "sounds/drn/downtown/glass_$name.sound"
    foreach ($sound in (Get-Content -Raw -LiteralPath "$FrozenRoot/Assets/$cue" | ConvertFrom-Json).Sounds) {
        if ($sound -cnotmatch '^sounds/drn/downtown/[a-z0-9_]+\.vsnd$') { throw "Bad mapping for $cue" }
        $inputs += $sound.Replace('.vsnd', '.wav')
        if ($required -cnotcontains "${sound}_c") { $required += "${sound}_c" }
    }
    $inputs += $cue
    $required += @($cue, "${cue}_c")
}
$theirs = @($inputs + $required | Where-Object { Test-SandboxPath $sandbox $_ })
if ($theirs.Count) { throw "The overlay would ask for Sandbox files: $($theirs -join ', ')" }
$empty = @($required | Where-Object { !(Get-Item -LiteralPath "$CompiledAssets/$_" -ErrorAction Stop).Length })
if ($empty.Count) { throw "Empty $Channel resource $($empty[0])" }
foreach ($file in $inputs) {
    if ((Get-FileHash -LiteralPath "$FrozenRoot/Assets/$file").Hash -ne (Get-FileHash -LiteralPath "$CompiledAssets/$file").Hash) {
        throw "Frozen source mismatch for $file"
    }
}
if ($PreviewFiles) {
    $preview = Get-Content -LiteralPath $PreviewFiles
    $leaks = @(Get-PackageLeaks $preview)
    if ($leaks.Count) { throw "Release preview contains server code or shader source: $($leaks -join ', ')" }
    $theirs = @($preview | Where-Object { Test-SandboxPath $sandbox $_ })
    if ($theirs.Count) { throw "Release preview contains Sandbox files: $(($theirs | Select-Object -First 8) -join ', ')" }
    foreach ($file in $required) {
        if ($required -ccontains "${file}_c") { continue }
        if ($preview -cnotcontains $file.ToLowerInvariant()) { throw "Preview missing $file" }
    }
}
$hashes = @{}
foreach ($file in $required) { $hashes[$file] = (Get-FileHash -LiteralPath "$CompiledAssets/$file").Hash }
if ($hashes[$arrival] -cne $arrivalHash) { throw 'Unreviewed loading artwork.' }
$dest = (New-Item -ItemType Directory -Path $Output).FullName
foreach ($file in $required) {
    $target = "$dest/Assets/$file"
    $null = New-Item -ItemType Directory -Force -Path (Split-Path $target)
    Copy-Item -LiteralPath "$CompiledAssets/$file" -Destination $target
    if ((Get-FileHash -LiteralPath $target).Hash -ne $hashes[$file]) { throw "Changed during copy $file" }
}
if ((Get-FileHash -LiteralPath "$dest/Assets/$arrival" -Algorithm SHA256).Hash -cne $arrivalHash) {
    throw "Invalid staged $Channel loading artwork."
}
$required = @($required | ForEach-Object { $_.ToLowerInvariant() })
$null = Get-VerifiedOverviewFiles "$dest/Assets"
# Resource rules are last-match-wins. Keep the host exclusion last.
$excludeHost = '!**/*.server.csx'
# Keep the shader source local and require the compiled result in a real preview.
$rules = @($required | Where-Object { $_ -ne "${skyShader}_c" })
$sandboxNames = @($sandbox.Names)
$old = @($project.Resources -split '\r?\n' | Where-Object {
    $rules -notcontains $_ -and $_ -ne $excludeHost -and $_ -notmatch '^!?materials/drn/sky/downtown_sky\.shader(?:_c)?$' -and
    ($_.StartsWith('!') -or (!(Test-SandboxPath $sandbox $_) -and !($_.Contains('*') -and ($sandboxNames -like $_))))
})
$project.Resources = ($old + $rules + $excludeHost) -join "`n"
Add-SandboxReference $project
[IO.File]::WriteAllText("$dest/$ident.sbproj", ($project | ConvertTo-Json -Depth 64), (New-Object Text.UTF8Encoding $false))
if (!$PreviewFiles) { Write-Warning "Unverified $Channel overlay. Check the actual master publisher preview before release." }
"Prepared $Channel loading artwork SHA256 $arrivalHash and $($required.Count) exact resources from $($inputs.Count) checked sources."
