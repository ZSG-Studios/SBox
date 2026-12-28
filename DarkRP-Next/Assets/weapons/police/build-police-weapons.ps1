# Builds the police weapon prefabs (Assets, R-49) from Sandbox's crowbar prefabs (read only, never edited):
# handcuffs.prefab / _vm / _wm and baton.prefab / _vm / _wm, on Government's DrnHandcuffsWeapon and DrnBatonWeapon
# components with Assets' models/drn/police/{handcuffs,baton}.vmdl.
# - Main prefab: crowbar.prefab with the weapon type, name, models, Damage 0, Range 96 and SwingForce swapped; not in the
#   spawn menu; no NPC use; no display icon yet.
# - _vm: a ViewModel holding our static model in front of the camera (the crowbar's armed v_ model would show a crowbar);
#   no arms, no animation. _wm: crowbar_wm with our model at the hand's hold bone.
# Every GUID is remapped to a stable MD5-derived one per output file. Windows PowerShell 5.1 compatible; edits text only
# (no JSON round trip, which would drop "__type" keys).
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$src = Join-Path (Split-Path (Split-Path $dir -Parent) -Parent) 'weapons/Crowbar'
$md5 = [Security.Cryptography.MD5]::Create()
function New-Guid2([string]$seed) {
    $b = $md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($seed)); $b[6] = ($b[6] -band 0x0F) -bor 0x40; $b[8] = ($b[8] -band 0x3F) -bor 0x80
    return ([guid]::new([byte[]]$b)).ToString()
}
function Remap-Guids([string]$text, [string]$salt) {
    # Keep asset Ids (resource references) as they are; remap only object/component GUIDs.
    $keep = @{}
    foreach ($m in [regex]::Matches($text, '"Id": "([0-9a-f-]{36})"')) { $keep[$m.Groups[1].Value] = $true }
    return [regex]::Replace($text, '[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}', {
        param($m) if ($keep.ContainsKey($m.Value)) { $m.Value } else { New-Guid2 "$salt/$($m.Value)" } })
}
function Set-Prop([string]$text, [string]$name, [string]$value) {
    $rx = [regex]('("' + [regex]::Escape($name) + '": )[^,\r\n]+')
    if (-not $rx.IsMatch($text)) { throw "property $name not found" }
    return $rx.Replace($text, ('${1}' + $value), 1)
}
function Write-Text([string]$name, [string]$text) {
    [IO.File]::WriteAllText((Join-Path $dir $name), $text.Replace("`r`n", "`n"), (New-Object Text.UTF8Encoding $false))
    Write-Output "$name written"
}

$weapons = @(
    @{ id = 'handcuffs'; type = 'DrnHandcuffsWeapon'; title = 'Handcuffs'; swing = 0; sounds = $false
       vmPos = '14,-6,-7'; vmRot = '0,-0.5,0,0.8660254'; wmPos = '0,0,0'; wmRot = '0,0,0,1' },
    @{ id = 'baton'; type = 'DrnBatonWeapon'; title = 'Police baton'; swing = 300; sounds = $true
       vmPos = '10,-7,-9'; vmRot = '0,-0.3007058,0,0.9537170'; wmPos = '-3,0,-0.7'; wmRot = '0,0,0,1' }
)
$main = [IO.File]::ReadAllText((Join-Path $src 'crowbar.prefab'))
$wm = [IO.File]::ReadAllText((Join-Path $src 'crowbar_wm.prefab'))
foreach ($w in $weapons) {
    $model = "models/drn/police/$($w.id).vmdl"
    # Main prefab.
    $t = $main
    $t = $t.Replace('"__type": "CrowbarWeapon"', "`"__type`": `"$($w.type)`"")
    $t = $t.Replace('"Name": "crowbar"', "`"Name`": `"$($w.id)`"")
    $t = [regex]::Replace($t, '\{\s*"Id": "[0-9a-f-]+",\s*"Path": "weapons/crowbar/w_crowbar.vmdl"\s*\}', "`"$model`"")
    $t = [regex]::Replace($t, '"DisplayIcon": \{.*?"compiled": "[^"]*"\s*\}', '"DisplayIcon": null', 'Singleline')
    $t = $t.Replace('"DisplayName": "#weapon.name.crowbar"', "`"DisplayName`": `"$($w.title)`"")
    $t = $t.Replace('"prefab": "weapons/crowbar/crowbar_vm.prefab"', "`"prefab`": `"weapons/police/$($w.id)_vm.prefab`"")
    $t = $t.Replace('"prefab": "weapons/crowbar/crowbar_wm.prefab"', "`"prefab`": `"weapons/police/$($w.id)_wm.prefab`"")
    $t = Set-Prop $t 'Damage' '0'          # the first "Damage" is inside Ballistics
    $t = [regex]::Replace($t, '(\r?\n        "Damage": )12', '${1}0')
    $t = [regex]::Replace($t, '(\r?\n        "Range": )128', '${1}96')
    $t = Set-Prop $t 'SwingForce' "$($w.swing)"
    $t = Set-Prop $t 'UsableByNpcs' 'false'
    $t = Set-Prop $t 'CanBePickedUp' 'false'
    if (-not $w.sounds) {
        $t = [regex]::Replace($t, '"(AttackSound|HitSound)": \{[^}]*\}', '"$1": null')
    }
    $t = Set-Prop $t 'ShowInMenu' 'false'
    $t = $t.Replace('"MenuPath": "Deathmatch/Items/Crowbar"', "`"MenuPath`": `"DarkRP Next/Police/$($w.title)`"")
    Write-Text "$($w.id).prefab" (Remap-Guids $t "drn.police.$($w.id)")

    # World model: crowbar_wm with our model at the hold bone.
    $t = $wm.Replace('"Name": "crowbar_wm"', "`"Name`": `"$($w.id)_wm`"")
    $t = [regex]::Replace($t, '\{\s*"Id": "[0-9a-f-]+",\s*"Path": "weapons/crowbar/w_crowbar.vmdl"\s*\}', "`"$model`"")
    $t = $t.Replace('"Position": "1.88815475,1.01860487,-7.88101959"', "`"Position`": `"$($w.wmPos)`"")
    $t = $t.Replace('"Rotation": "-0.0615801364,-0.0129331984,0.96158129,-0.267211974"', "`"Rotation`": `"$($w.wmRot)`"")
    Write-Text "$($w.id)_wm.prefab" (Remap-Guids $t "drn.police.$($w.id)_wm")

    # View model: ViewModel component, our static model in front of the camera.
    $root = New-Guid2 "drn.police.$($w.id)_vm/root"; $vmc = New-Guid2 "drn.police.$($w.id)_vm/viewmodel"
    $obj = New-Guid2 "drn.police.$($w.id)_vm/object"; $rend = New-Guid2 "drn.police.$($w.id)_vm/renderer"
    $vm = @"
{
  "RootObject": {
    "__guid": "$root",
    "__version": 2,
    "Flags": 0,
    "Name": "$($w.id)_vm",
    "Position": "0,0,0",
    "Rotation": "0,0,0,1",
    "Scale": "1,1,1",
    "Tags": "",
    "Enabled": true,
    "NetworkMode": 0,
    "NetworkFlags": 0,
    "NetworkOrphaned": 0,
    "NetworkTransmit": true,
    "OwnerTransfer": 1,
    "Components": [
      {
        "__type": "ViewModel",
        "__guid": "$vmc",
        "__enabled": true,
        "Flags": 0,
        "EjectBrass": null,
        "ShellEjectGameObject": null,
        "IsIncremental": false,
        "MuzzleEffect": null,
        "MuzzleGameObject": null,
        "Renderer": {
          "_type": "component",
          "component_id": "$rend",
          "go": "$obj",
          "component_type": "SkinnedModelRenderer"
        },
        "TracerEffect": null,
        "LookInertia": true,
        "LookInertiaAmount": 1,
        "MovementBob": true
      }
    ],
    "Children": [
      {
        "__guid": "$obj",
        "__version": 2,
        "Flags": 0,
        "Name": "Viewmodel",
        "Position": "$($w.vmPos)",
        "Rotation": "$($w.vmRot)",
        "Scale": "1,1,1",
        "Tags": "",
        "Enabled": true,
        "NetworkMode": 2,
        "NetworkFlags": 0,
        "NetworkOrphaned": 0,
        "NetworkTransmit": true,
        "OwnerTransfer": 1,
        "Components": [
          {
            "__type": "Sandbox.SkinnedModelRenderer",
            "__guid": "$rend",
            "__enabled": true,
            "Flags": 0,
            "AnimationGraph": null,
            "BodyGroups": 18446744073709551615,
            "BoneMergeTarget": null,
            "CreateAttachments": false,
            "CreateBoneObjects": false,
            "LodOverride": null,
            "MaterialGroup": null,
            "MaterialOverride": null,
            "Materials": null,
            "Model": "$model",
            "Morphs": {},
            "Parameters": {},
            "PlaybackRate": 1,
            "RenderOptions": {
              "GameLayer": true,
              "OverlayLayer": false,
              "BloomLayer": false,
              "AfterUILayer": false
            },
            "RenderType": "On",
            "Sequence": {
              "Name": null,
              "Looping": true,
              "Blending": false
            },
            "Tint": "1,1,1,1",
            "UseAnimGraph": false
          }
        ],
        "Children": []
      }
    ],
    "__properties": {
      "NetworkInterpolation": true,
      "PhysicsMode": "Physics3D",
      "TimeScale": 1,
      "WantsSystemScene": true,
      "Metadata": {},
      "NavMesh": {
        "Enabled": false,
        "IncludeStaticBodies": true,
        "IncludeKeyframedBodies": true,
        "EditorAutoUpdate": false,
        "AgentHeight": 64,
        "AgentRadius": 16,
        "AgentStepSize": 18,
        "AgentMaxSlope": 40,
        "ExcludedBodies": "",
        "IncludedBodies": "",
        "DeferGeneration": false,
        "CustomBounds": false
      }
    },
    "__variables": []
  },
  "ResourceVersion": 2,
  "ShowInMenu": false,
  "MenuPath": null,
  "MenuIcon": null,
  "DontBreakAsTemplate": true,
  "__references": [],
  "__version": 2
}
"@
    Write-Text "$($w.id)_vm.prefab" $vm
}
