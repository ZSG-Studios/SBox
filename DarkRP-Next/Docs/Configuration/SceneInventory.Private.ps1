#Requires -Version 7.0
. (Join-Path $PSScriptRoot 'PolicyReaders.Private.ps1')

function Read-SceneFields([System.Text.Json.JsonElement] $Element) {
    if ($Element.ValueKind -ne 'Object') { throw 'Expected a scene object or component.' }
    $fields = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($field in $Element.EnumerateObject()) {
        if (!$fields.TryAdd($field.Name, $field.Value)) { throw 'Repeated scene field.' }
    }
    return $fields
}

function Get-SceneFlag($Fields, [string] $Key, [bool] $Default) {
    if (!$Fields.ContainsKey($Key)) { return $Default }
    if ($Fields[$Key].ValueKind.ToString() -notin 'True','False') { throw "Expected a boolean $Key." }
    return $Fields[$Key].GetBoolean()
}

function Get-SceneString($Fields, [string] $Key) {
    if ($Fields[$Key].ValueKind -eq 'String') { return $Fields[$Key].GetString() }
    return ''
}

function Read-SceneBranch($Objects, [string] $Parent, [string] $DisabledAncestor, $Inventory) {
    if ($Objects.ValueKind -ne 'Array') { throw 'Expected a GameObjects or Children array.' }
    $index = 0
    foreach ($object in $Objects.EnumerateArray()) {
        $node = Read-SceneFields $object
        $name = (Get-SceneString $node 'Name').Replace('%','%25').Replace('/','%2F')
        $path = "$Parent/[$index]$name"
        $index++
        $objectEnabled = Get-SceneFlag $node 'Enabled' $true
        $disabled = $DisabledAncestor
        if (!$disabled -and !$objectEnabled) { $disabled = $path }
        if ($node.ContainsKey('Components')) {
            if ($node['Components'].ValueKind -ne 'Array') { throw "Expected Components array at $path." }
            $components = $node['Components'].EnumerateArray()
            foreach ($component in $components) {
                $fields = Read-SceneFields $component
                $type = Get-SceneString $fields '__type'
                if ($type -cne 'Sandbox.MapInstance' -and $type -cnotin $Inventory.Types) { continue }
                $componentEnabled = Get-SceneFlag $fields '__enabled' $true
                $active = !$disabled -and $componentEnabled
                if ($type -ceq 'Sandbox.MapInstance') {
                    if (Get-SceneFlag $fields 'UseMapFromLaunch' $false) {
                        $Inventory.Roots.Add([pscustomobject]@{
                            Path = $path
                            MapName = Get-SceneString $fields 'MapName'
                            Enabled = $active
                        })
                    }
                } else {
                    $Inventory.Points.Add([pscustomobject]@{
                        Path = $path
                        Type = $type
                        Fields = $fields
                        Enabled = $active
                        DisabledAncestor = $DisabledAncestor
                        ObjectEnabled = $objectEnabled
                        ComponentEnabled = $componentEnabled
                    })
                }
            }
        }
        if ($node.ContainsKey('Children')) {
            Read-SceneBranch $node['Children'] $path $disabled $Inventory
        }
    }
}

function Read-LaunchScene([string] $File, [string[]] $Types) {
    if (!$File -or $File -match '^[\\/]{2}|::' -or [IO.Path]::GetExtension($File) -ine '.scene') {
        throw 'Supply an explicit local .scene file.'
    }
    $provider = $drive = $null
    $resolved = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($File, [ref]$provider, [ref]$drive)
    if ($provider.Name -ne 'FileSystem' -or $resolved -match '^[\\/]{2}' -or $drive.DisplayRoot -match '^[\\/]{2}') {
        throw 'Expected a local filesystem path.'
    }
    # Check from the volume down so a linked directory cannot redirect a local input.
    $volume = [IO.Path]::GetPathRoot($resolved)
    if ([IO.DriveInfo]::new($volume).DriveType -eq 'Network') { throw 'Use a local drive.' }
    $part = $volume
    foreach ($segment in $resolved.Substring($volume.Length).Split([IO.Path]::DirectorySeparatorChar)) {
        $part = [IO.Path]::Combine($part, $segment)
        if ([IO.File]::GetAttributes($part) -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Supply a local scene copy without links.'
        }
    }
    $source = Get-Item -LiteralPath $File -Force
    if ($source -isnot [IO.FileInfo]) {
        throw 'Expected a local scene file.'
    }
    $doc = Read-DrnPolicyObject $source.FullName 'Scene'
    $inventory = @{
        Scene = $source.FullName
        Types = $Types
        Roots = [Collections.Generic.List[object]]::new()
        Points = [Collections.Generic.List[object]]::new()
    }
    Read-SceneBranch $doc['GameObjects'] '' '' $inventory
    return $inventory
}