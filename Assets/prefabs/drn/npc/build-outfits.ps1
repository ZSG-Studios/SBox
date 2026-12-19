# Builds the DarkRP Next business NPC outfit prefabs (Assets, 2026-12-18): outfit_<id>.prefab per BusinessPolicy NpcOutfit id
# (plus resident, nurse, taxi_driver and police_officer for Services, Medical and Government NPCs).
# Each is Sandbox's scientist NPC rig (Assets/entities/sents/npc/scientist.prefab, read only, never edited) with:
#   - the ScientistNpc behaviour swapped for Server's DarkRPNext.DrnBusinessNpc (Role = the id, Renderer wired), root tagged drn_fixture;
#   - NpcOutfits set to this role's outfits and faces (picked at random on the host at spawn);
#   - the Dresser preset to the first outfit and face (editor preview), its baked clothing children dropped (the Dresser rebuilds them);
#   - every object/component guid replaced by a stable one derived from the role id, so prefabs never share guids.
# Citizen clothing only (base content), referenced by Id + Path exactly as Sandbox's own NPC prefabs do.
# Windows PowerShell 5.1: ConvertFrom-Json drops "__type" keys, so they are renamed around the round trip.
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$source = Join-Path $dir '..\..\..\entities\sents\npc\scientist.prefab'

$C = @{
    polo           = @('636f884d-a553-44dd-9934-2c8c76e1908f', 'models/citizen_clothes/shirt/polo_shirt/polo_shirt.clothing')
    polo_white     = @('f5552543-9aad-4b56-9ae6-f77357c315ec', 'models/citizen_clothes/shirt/polo_shirt/polo_shirt_white.clothing')
    blue_shirt     = @('cb65e00c-3830-4cd8-a2a5-a2d52b19b2f9', 'models/citizen_clothes/shirt/flannel_shirt/variations/blue_shirt/blue_shirt.clothing')
    flannel        = @('46b57b4f-4ce5-41a5-82a5-62b30b838e14', 'models/citizen_clothes/shirt/flannel_shirt/flannel_shirt.clothing')
    waistcoat      = @('fe9a94e4-1e7d-4411-83d6-13632fbc003f', 'models/citizen_clothes/shirt/waistcoat_and_shirt/waistcoat_and_shirt.clothing')
    tanktop        = @('f57151f6-56bd-4987-b319-0f5078529c21', 'models/citizen_clothes/shirt/tanktop/tanktop.clothing')
    tshirt         = @('67b7e638-61d3-46c4-93e2-22eb089281f8', 'models/citizen_clothes/shirt/tshirt/tshirt.clothing')
    jumpsuit       = @('69db1588-e7fc-48a6-abe4-c1189c77c7c0', 'models/citizen_clothes/shirt/Jumpsuit/blue_jumpsuit.clothing')
    labcoat        = @('6728630a-cec6-43e7-bf40-8c3e94c97de1', 'models/citizen_clothes/jacket/labcoat/labcoat.clothing')
    bomber         = @('14dfeb4b-e877-40cd-bd72-f519e3e6e474', 'models/citizen_clothes/jacket/bomber_jacket/bomber_jacket.clothing')
    hoodie_black   = @('87e5bc4d-cfce-4003-9dee-83c51e9d40c7', 'models/citizen_clothes/jacket/hoodie/hoodie_black.clothing')
    leather_jacket = @('3eeb1e19-6a7d-4729-92d1-b3f01d978c27', 'models/citizen_clothes/jacket/brown_leather_jacket/brown_leather_jacket.clothing')
    loose_jeans    = @('847ac264-5019-48c6-96f3-423425ef9024', 'models/citizen_clothes/trousers/loosejeans/loose_jeans.clothing')
    beanie_green   = @('6781e7eb-7b3a-413e-9d66-4f1a2ede7b4a', 'models/citizen_clothes/hat/beanie/beanie_green.clothing')
    tactical_vest  = @('30395d14-f8af-4f86-a423-006927e7f0bb', 'models/citizen_clothes/vest/tactical_vest/models/tactical_vest.clothing')
    jumper         = @('c9084d49-7b3b-4e80-ae52-e620ef68658d', 'models/citizen_clothes/jumper/loose_jumper/loose_jumper_wooly.clothing')
    trousers       = @('a69dd926-ff63-4953-bcc3-811b918d7981', 'models/citizen_clothes/trousers/loosetrousers/loose_trousers.clothing')
    jeans          = @('d9a7cc5b-386e-4545-8b4c-99a688d0b989', 'models/citizen_clothes/trousers/jeans/jeans.clothing')
    jeans_black    = @('9831674c-50d4-4752-a032-9bce08b829c3', 'models/citizen_clothes/trousers/jeans/jeans_black.clothing')
    cargo_brown    = @('da391d9c-d6fc-4635-95e0-f7c979dc5fe2', 'models/citizen_clothes/trousers/cargopants/brown_cargo_pants.clothing')
    black_boots    = @('ac691bb6-27ca-4897-9363-1c707b16d34e', 'models/citizen_clothes/shoes/boots/black_boots.clothing')
    army_boots     = @('522c5b11-7284-4956-a26a-ec9980a6db0d', 'models/citizen_clothes/shoes/boots/army_boots.clothing')
    sneakers       = @('d63384f6-6eb6-4a3f-a193-c94f4d41559b', 'models/citizen_clothes/shoes/sneakers/sneakers.clothing')
    trainers       = @('d7d41c42-1b99-4d44-8658-0c684909cec3', 'models/citizen_clothes/shoes/trainers/trainers.clothing')
    cap_black      = @('e7ccaf56-352c-472b-a928-ea3d672da5fe', 'models/citizen_clothes/hat/baseball_cap/baseball_cap_black.clothing')
    beanie_red     = @('7cdc1c55-ef1e-4f66-bc37-3fbbf80d1ad6', 'models/citizen_clothes/hat/beanie/beanie_red.clothing')
    gloves         = @('ad245ae6-3e58-4fac-9775-c51704c46820', 'models/citizen_clothes/gloves/fingerless_gloves/fingerless_gloves.clothing')
    human01        = @('9573d45b-3b65-45f1-83d3-cee801aea261', 'models/citizen_clothes/body/human01.clothing')
    human03        = @('996e506d-fa15-4c30-8d05-ce21b818bd4d', 'models/citizen_clothes/body/human03.clothing')
    human05        = @('cbba9073-225b-4a84-9bbf-ce9436615597', 'models/citizen_clothes/body/human05.clothing')
    human06        = @('ee787b9d-b3f2-41da-9082-bdbfa59fbcbf', 'models/citizen_clothes/body/human06.clothing')
    human07        = @('9b7d1bd0-ec3a-479c-8b6c-70476dd7ba74', 'models/citizen_clothes/body/human07.clothing')
    hair_scruffy   = @('d4f5edd1-bcf6-4236-baa5-3eeae725454a', 'models/citizen_clothes/hair/hair_shortscruffy/hair_shortscruffy_brown.clothing')
    hair_slicked   = @('e6f19be9-8c98-4892-826c-4f43ee340ac0', 'models/citizen_clothes/hair/hair_slickedback/hair_slickedback.clothing')
    hair_thinning  = @('51103552-5505-493d-be9a-fdd8e750970a', 'models/citizen_clothes/hair/hair_thinning_short/thinning_short.clothing')
    hair_dreads    = @('095e844b-f53a-42dd-857b-b0f3508d85b6', 'models/citizen_clothes/hair/hair_short_dreadlocks/short_dreadlocks.clothing')
    hair_balding   = @('778ff773-2000-4cb5-8ab7-d8461d804115', 'models/citizen_clothes/hair/hair_balding/hair_baldingbrown.clothing')
    goatee         = @('f9d0ce0d-7082-4238-9bcd-6549d90bd337', 'models/citizen_clothes/hair/goatee/goatee.clothing')
    moustache      = @('06941b88-2575-43da-857d-5a8bd580fde5', 'models/citizen_clothes/hair/moustache/moustache.clothing')
    patchy_beard   = @('e0a1f52f-82fa-42cc-bd9c-8bb669c53388', 'models/citizen_clothes/hair/patchy_beard/patchy_beard.clothing')
}
function Get-Cloth([string]$k) { if (-not $C.ContainsKey($k)) { throw "unknown clothing '$k'" }; return [pscustomobject][ordered]@{ Id = $C[$k][0]; Path = $C[$k][1] } }
function Outfit([string]$name, [string[]]$items) { return [pscustomobject][ordered]@{ Name = $name; Clothing = @($items | ForEach-Object { Get-Cloth $_ }) } }
function Face([string]$name, $head, $hair, $beard, [double]$tint) {
    return [pscustomobject][ordered]@{ Name = $name; Head = (Get-Cloth $head); Hair = $(if ($hair) { Get-Cloth $hair } else { $null }); Beard = $(if ($beard) { Get-Cloth $beard } else { $null }); HairTint = $tint }
}

# Faces shared by every role: a mix of heads, hair and tints.
$faces = @(
    (Face 'Scruffy' 'human01' 'hair_scruffy' $null 0.45),
    (Face 'Slicked' 'human06' 'hair_slicked' $null 0.85),
    (Face 'Goatee' 'human07' 'hair_thinning' 'goatee' 0.8),
    (Face 'Dreads' 'human05' 'hair_dreads' $null 1.0),
    (Face 'Moustache' 'human03' 'hair_balding' 'moustache' 0.3)
)

# Role id (BusinessPolicy NpcOutfit) -> display name and outfits.
$roles = [ordered]@{
    clerk      = @('Store clerk', @(
        (Outfit 'Polo' @('polo', 'jeans_black', 'trainers')),
        (Outfit 'White polo' @('polo_white', 'trousers', 'sneakers')),
        (Outfit 'T-shirt' @('tshirt', 'jeans', 'trainers'))))
    doctor     = @('Doctor', @(
        (Outfit 'Lab coat, blue shirt' @('blue_shirt', 'labcoat', 'trousers', 'black_boots')),
        (Outfit 'Lab coat, white polo' @('polo_white', 'labcoat', 'trousers', 'sneakers'))))
    paramedic  = @('Paramedic', @(
        (Outfit 'Jumpsuit' @('jumpsuit', 'black_boots')),
        (Outfit 'Jumpsuit, gloves' @('jumpsuit', 'army_boots', 'gloves'))))
    mechanic   = @('Mechanic', @(
        (Outfit 'Tank top' @('tanktop', 'cargo_brown', 'army_boots', 'gloves')),
        (Outfit 'Flannel and cap' @('flannel', 'cargo_brown', 'black_boots', 'cap_black')),
        (Outfit 'Beanie' @('tshirt', 'cargo_brown', 'army_boots', 'beanie_red'))))
    teller     = @('Bank teller', @(
        (Outfit 'Waistcoat' @('waistcoat', 'trousers', 'black_boots')),
        (Outfit 'Shirt' @('blue_shirt', 'jeans_black', 'black_boots'))))
    greeter    = @('Greeter', @(
        (Outfit 'Waistcoat' @('waistcoat', 'jeans_black', 'black_boots')),
        (Outfit 'Jumper' @('jumper', 'trousers', 'black_boots'))))
    dispatcher = @('Dispatcher', @(
        (Outfit 'Polo' @('polo', 'cargo_brown', 'sneakers')),
        (Outfit 'Bomber' @('tshirt', 'bomber', 'jeans', 'trainers'))))
    resident   = @('Resident', @(
        (Outfit 'Hoodie' @('hoodie_black', 'loose_jeans', 'sneakers')),
        (Outfit 'Leather jacket' @('tshirt', 'leather_jacket', 'jeans_black', 'black_boots')),
        (Outfit 'Flannel' @('flannel', 'loose_jeans', 'trainers')),
        (Outfit 'Jumper and beanie' @('jumper', 'jeans', 'sneakers', 'beanie_green'))))
    nurse      = @('Nurse', @(
        (Outfit 'White polo' @('polo_white', 'trousers', 'sneakers')),
        (Outfit 'White polo, dark trousers' @('polo_white', 'jeans_black', 'trainers')),
        (Outfit 'T-shirt' @('tshirt', 'trousers', 'sneakers'))))
    taxi_driver = @('Taxi driver', @(
        (Outfit 'Flannel and cap' @('flannel', 'jeans', 'trainers', 'cap_black')),
        (Outfit 'Bomber' @('tshirt', 'bomber', 'jeans_black', 'sneakers')),
        (Outfit 'Polo' @('polo', 'loose_jeans', 'trainers'))))
    police_officer = @('Police officer', @(
        (Outfit 'Shirt and vest' @('blue_shirt', 'tactical_vest', 'jeans_black', 'black_boots', 'cap_black')),
        (Outfit 'Polo and vest' @('polo', 'tactical_vest', 'cargo_brown', 'army_boots')),
        (Outfit 'Shirt' @('blue_shirt', 'jeans_black', 'black_boots', 'cap_black'))))
}

function Get-StableGuid([string]$seed) {
    $md5 = [System.Security.Cryptography.MD5]::Create()
    $b = $md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($seed)); $md5.Dispose()
    $b[7] = ($b[7] -band 0x0F) -bor 0x30; $b[8] = ($b[8] -band 0x3F) -bor 0x80   # version 3 style, RFC variant
    return ([Guid]::new($b)).ToString()
}

# Re-indents JSON to 2 spaces with "key": value spacing (as the editor writes prefabs); empty [] and {} stay inline.
Add-Type -TypeDefinition @'
public static class DrnJsonFormat {
    public static string Format(string s) {
        var o = new System.Text.StringBuilder(s.Length);
        int depth = 0; bool inStr = false;
        for (int i = 0; i < s.Length; i++) {
            char c = s[i];
            if (inStr) { o.Append(c); if (c == '\\') { o.Append(s[++i]); } else if (c == '"') inStr = false; continue; }
            if (char.IsWhiteSpace(c)) continue;
            switch (c) {
                case '"': inStr = true; o.Append(c); break;
                case '{': case '[': {
                    int j = i + 1; while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
                    if (j < s.Length && (s[j] == '}' || s[j] == ']')) { o.Append(c).Append(s[j]); i = j; break; }
                    o.Append(c); depth++; NewLine(o, depth); break; }
                case '}': case ']': depth--; NewLine(o, depth); o.Append(c); break;
                case ',': o.Append(c); NewLine(o, depth); break;
                case ':': o.Append(": "); break;
                default: o.Append(c); break;
            }
        }
        return o.Append('\n').ToString();
    }
    static void NewLine(System.Text.StringBuilder o, int depth) { o.Append('\n').Append(' ', depth * 2); }
}
'@

$raw = [IO.File]::ReadAllText((Resolve-Path $source)).Replace('"__type":', '"drn__type":')
foreach ($id in $roles.Keys) {
    $display = $roles[$id][0]; $outfits = $roles[$id][1]
    $d = $raw | ConvertFrom-Json
    $root = $d.RootObject
    $root.Name = "drn_npc_$id"
    $root.Tags = 'npc,drn_fixture'

    # Swap the scientist's behaviour for Server's DrnBusinessNpc (Code/Roleplay/Modules/Npcs/Shared/DrnBusinessNpc.cs),
    # in the same slot, wired to the same renderer. Yaw is left out so it stays NaN (spawners set it).
    $root.Components = @($root.Components | ForEach-Object {
        if ($_.'drn__type' -ne 'Sandbox.Npcs.Scientist.ScientistNpc') { return $_ }
        [pscustomobject][ordered]@{
            'drn__type' = 'DarkRPNext.DrnBusinessNpc'; '__guid' = $_.'__guid'; '__enabled' = $true; Flags = 0
            OnComponentDestroy = $null; OnComponentDisabled = $null; OnComponentEnabled = $null
            OnComponentFixedUpdate = $null; OnComponentStart = $null; OnComponentUpdate = $null
            Renderer = $_.Renderer; Role = $id
        }
    })

    $outfitsComp = $root.Components | Where-Object { $_.'drn__type' -eq 'Sandbox.Npcs.NpcOutfits' }
    $outfitsComp.Outfits = @($outfits)
    $outfitsComp.FacialAppearances = @($faces)

    # Dresser preview: first outfit + first face; drop the baked clothing children so it rebuilds them.
    $first = $faces[0]
    foreach ($go in @($root.Children)) {
        $dresser = $go.Components | Where-Object { $_.'drn__type' -eq 'Sandbox.Dresser' }
        if ($dresser) {
            $entries = @($outfits[0].Clothing | ForEach-Object { [pscustomobject]@{ Clothing = $_ } })
            $entries += [pscustomobject]@{ Clothing = $first.Head }
            if ($first.Hair) { $entries += [pscustomobject][ordered]@{ Clothing = $first.Hair; Tint = $first.HairTint } }
            if ($first.Beard) { $entries += [pscustomobject]@{ Clothing = $first.Beard } }
            $dresser.Clothing = $entries
            $go.Children = @($go.Children | Where-Object { $_.Tags -ne 'clothing' })
        }
    }

    $json = ($d | ConvertTo-Json -Depth 100).Replace('"drn__type":', '"__type":')
    # Fresh, stable guids: every "__guid" value is remapped, and so is every reference to it.
    $map = @{}
    foreach ($m in [regex]::Matches($json, '"__guid":\s*"([0-9a-fA-F-]{36})"')) {
        $old = $m.Groups[1].Value
        if (-not $map.ContainsKey($old)) { $map[$old] = Get-StableGuid "drn_npc_${id}:$old" }
    }
    $json = [regex]::Replace($json, '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}', { param($m) if ($map.ContainsKey($m.Value)) { $map[$m.Value] } else { $m.Value } })
    # ConvertTo-Json (5.1) escapes these; s&box reads either form, this keeps the files readable.
    $json = $json.Replace('\u0027', "'").Replace('\u003c', '<').Replace('\u003e', '>').Replace('\u0026', '&')
    [IO.File]::WriteAllText((Join-Path $dir "outfit_$id.prefab"), [DrnJsonFormat]::Format($json))
    Write-Output ("outfit_{0}.prefab: {1}, {2} outfits, {3} faces, {4} guids" -f $id, $display, $outfits.Count, $faces.Count, $map.Count)
}
