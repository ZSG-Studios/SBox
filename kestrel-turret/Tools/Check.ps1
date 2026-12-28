# Offline check. No editor, game, code generators or script VM involved.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
# Steam's engine, as the buildkit beside this folder finds it.
$picker=Join-Path (Split-Path $root) 'buildkit/tools/Engine.ps1'
if(!(Test-Path -LiteralPath $picker)){throw "This check needs the buildkit folder beside $root (missing $picker). It does not guess an engine."}
. $picker
$engine=Get-SteamEngine
$code="$engine/addons/sandbox/Code"
$sent=Get-Content "$root/Assets/turret/kestrel.sent" -Raw | ConvertFrom-Json
$prefab=Get-Content "$root/Assets/$($sent.Prefab)" -Raw | ConvertFrom-Json
$ids=@{}
function Test-KestrelObject($node){
 foreach($item in @($node)+$node.Components){
  $ids.Add([guid]$item.__guid, $true)
  if ($item.Model -and !(Test-Path "$root/Assets/$($item.Model)")){ throw "Missing $($item.Model)" }
 }
 foreach($child in $node.Children){Test-KestrelObject $child}
}
Test-KestrelObject $prefab.RootObject
if($ids.Count -ne 12 -or $prefab.RootObject.Components.__type -notcontains 'KestrelTurret'){throw "Unexpected graph $($ids.Count)"}
$housing=@($prefab.RootObject.Components | Where-Object __type -eq 'Sandbox.Prop')
if ($housing.Count -ne 1 -or $housing[0].Health -ne 250 -or !$housing[0].__enabled) {throw 'Missing 250 HP damage receiver'}
"Prefab graph OK"
# Placed from Circuit's parts list only: hidden from the Entities tab, registered without a turret, checked like a spawn.
if (!$sent.Developer) { throw 'The mount would show in the Entities tab' }
$startup = Get-Content "$root/Assets/turret/KestrelStartup.server.csx" -Raw
if ($startup -notmatch 'class KestrelStartup : GameObjectSystem' -or $startup -notmatch 'KestrelCircuitLoader\.Load\(\)') { throw 'Nothing registers the Circuit part before the first turret' }
$part = Get-Content "$root/Assets/turret/circuit/KestrelCircuit.txt" -Raw
if ($part -notmatch 'Allowed\( root \)' -or $part -notmatch 'x\.OnSpawn\( asked \)') { throw 'Placing from Circuit no longer asks Sandbox first' }
if ($part -notmatch '(?s)IsReady.*x\.OnSpawn\( asked \).*asked\.Cancelled \) return false;\s+KestrelPlaced\.Watch') { throw 'An unready or refused spawn must stop before anything is counted' }
if ($part -notmatch 'x\.OnPostSpawn\( done \)' -or $part -notmatch 'Player = player,\s+Objects') { throw 'A placed mount is no longer reported as spawned' }
# The preview builds the body too, so building it must ask nothing.
if ($part -notmatch 'Body\(\) =>\s+GameObject\.Clone' -or $part -notmatch '"circuit_refused"') { throw 'Preview or refusal message would break' }
if ($part -match 'ResourceLibrary') { throw 'Steam scripts cannot use ResourceLibrary' }
if ($part -notmatch 'new EntitySpawner\( "turret/kestrel\.sent" \)' -or $part -notmatch 'IsReady') { throw 'The kept spawner is not made or checked' }
if ($part -match '\.Result\b|GetAwaiter|\.Wait\(') { throw 'Scripts may not block on a task' }
# A spawner that keeps failing is tried less often, then only when asked, and says so once.
if ($part -notmatch 'if \( !told \) Log\.Warning' -or $part -notmatch 'Spawner\( true \)') { throw 'A failed spawner must report once and retry when asked' }
$retry = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($part).GetRoot().DescendantNodes() |
    Where-Object { ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.Text -in 'Delay','Retry') -or ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and "$_" -match 'const int Tries') } | ForEach-Object ToString
$back = Add-Type -TypeDefinition ("using System; public static class KestrelRetry {" + ($retry -join [Environment]::NewLine) + "}") -PassThru
if (((1..9 | ForEach-Object { $back::Delay($_) }) -join ',') -ne '1,2,4,8,16,32,32,32,32') { throw 'The wait does not grow' }
if ($back::Retry(1, 9, 10, $false) -or !$back::Retry(1, 10, 10, $false) -or $back::Retry(6, 100, 10, $false) -or !$back::Retry(6, 100, 10, $true) -or $back::Retry(6, 9, 10, $true)) { throw 'Retry rule' }
"Spawner back-off passed"
"Circuit-only placement OK"
$refs=[System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($file in Get-ChildItem "$PSHOME/ref/*.dll"){ $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName)) }
foreach($file in ([xml](Get-Content "$code/sandbox.csproj" -Raw)).Project.ItemGroup.Reference.Include){
 if($file){$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([IO.Path]::GetFullPath("$code/$file")))}
}
$trees=[System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('global using static Sandbox.Internal.GlobalGameNamespace;'))
foreach($file in Get-ChildItem "$code/*" -Filter *.cs -Recurse){
 $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName)))
}
$scripts=Get-ChildItem "$root/Assets/turret/*.csx"
foreach($file in $scripts){
 $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName),$null,$file.Name))
}
$build=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('KestrelCheck',$trees,$refs)
foreach($tree in $trees){
 if(!$tree.FilePath){continue}
 $problems=$build.GetSemanticModel($tree).GetDiagnostics() | Where-Object Severity -eq Error
 if ($problems){$problems | ForEach-Object ToString; throw "Invalid $($tree.FilePath)" }
 "C# source binding OK $($tree.FilePath)"
}
# The Circuit part ships as text, so bind it against the Circuit sources beside this folder.
$circuit = Join-Path (Split-Path $root) 'buildkit/circuit/Assets'
if (Test-Path -LiteralPath $circuit) {
 $with = $build
 foreach($file in Get-ChildItem $circuit -Recurse -Filter *.csx){
  $with = $with.AddSyntaxTrees([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName),$null,$file.FullName))
 }
 foreach($file in Get-ChildItem "$root/Assets/turret/circuit/*.txt"){
  $text = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName),[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithKind('Script'),$file.Name)
  # Top-level statements are the script system's; bind the declarations.
  $source = $text.ToString()
  foreach($member in @($text.GetRoot().Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.GlobalStatementSyntax] }) | Sort-Object { $_.SpanStart } -Descending){
   $source = $source.Remove($member.SpanStart, $member.Span.Length)
  }
  $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$null,$file.Name)
  $with = $with.AddSyntaxTrees($tree)
 }
 foreach($tree in $with.SyntaxTrees | Where-Object { $_.FilePath -like 'KestrelCircuit*.txt' }){
  $problems=$with.GetSemanticModel($tree).GetDiagnostics() | Where-Object Severity -eq Error
  if ($problems){$problems | ForEach-Object ToString; throw "Invalid $($tree.FilePath)" }
  "C# source binding OK $($tree.FilePath)"
 }
}
# Execute the exact engine-independent control methods from this version.
$logic = ($trees | Where-Object FilePath -eq KestrelTurret.csx).GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.Text -in @('Turn','Permit','PlayersAllowed','EasyMode','WiresArm','Released','Why','Ease','Track','Expired') } |
    ForEach-Object ToString
$test = Add-Type -TypeDefinition ("using System; public static class KestrelLogic { const double Patience = 0.5; static class MathF { public static float Abs(float a) => System.MathF.Abs(a); public static float Min(float a, float b) => System.MathF.Min(a, b); public static float Sqrt(float a) => System.MathF.Sqrt(a); }" + ($logic -join [Environment]::NewLine) + "}") -PassThru | Where-Object Name -eq KestrelLogic

# Turning: starts and stops gently, never passes the goal, stays on a moving one.
foreach ($goal in 120.0, -75.0, 3.0, 0.05) {
    $angle = 0.0; $speed = 0.0; $ticks = 0
    while ([math]::Abs($goal - $angle) -gt 0.001 -and $ticks -lt 200) {
        $next = $test::Ease($goal - $angle, $speed, 160, 720, 0.02)
        if ([math]::Abs($next) -gt 160.01) { throw "Ease too fast $goal" }
        if ($ticks -eq 0 -and [math]::Abs($next) -gt 14.41) { throw "Ease starts with a jump $goal" }
        $angle += $next * 0.02; $speed = $next; $ticks++
        if (($goal - $angle) * $goal -lt -0.001) { throw "Ease passed $goal" }
    }
    if ($ticks -ge 70) { throw "Ease too slow $goal ($ticks)" }
}
$angle = 0.0; $speed = 0.0
foreach ($tick in 1..200) {
    $goal = 40.0 * $tick * 0.02
    $speed = $test::Ease($goal - $angle, $speed, 160, 720, 0.02); $angle += $speed * 0.02
    if ($tick -gt 100 -and [math]::Abs($goal - $angle) -gt 0.5) { throw "Ease lags a moving target $($goal - $angle)" }
}
# Following a goal that moves: the mount must stay inside the fire check, a dot of 0.9998 or 1.146 degrees.
foreach ($axis in @(@{ Name = 'pan'; Max = 160; Accel = 720; Rates = 40, 80, 120, 155 }, @{ Name = 'tilt'; Max = 105; Accel = 480; Rates = 40, 80, 100 })) {
    foreach ($rate in $axis.Rates) { foreach ($start in 0.0, 60.0, -60.0) {
        # Steady following, from on the goal or from a swing onto it; then it stops dead.
        $angle = -$start; $speed = 0.0; $goal = 0.0; $last = 0.0; $worst = 0.0
        foreach ($tick in 1..250) {
            $goal = $rate * [math]::Min($tick, 200) * 0.02
            $speed = $test::Track($goal - $angle, $goal - $last, $speed, $axis.Max, $axis.Accel, 0.02); $last = $goal
            if ([math]::Abs($speed) -gt $axis.Max + 0.01) { throw "$($axis.Name) too fast at $rate" }
            $angle += $speed * 0.02
            $gap = [math]::Abs($goal - $angle)
            # A swing has time to arrive before it counts; the closing speed left over is small at the top rates.
            if ($tick -ge 150 -or ($start -eq 0 -and $tick -ge 1)) { if ($gap -gt $worst) { $worst = $gap } }
            if ($tick -gt 200 -and $start -eq 0 -and $angle - $goal -gt 0.001) { throw "$($axis.Name) passed a goal that stopped from $rate" }
        }
        if ($axis.Max - $rate -ge 30 -or $start -eq 0) {
            if ($worst -ge 1.1) { throw "$($axis.Name) lags $worst at $rate from $start" }
            "{0} follows {1} deg/s from {2}: worst lag {3:n3} deg" -f $axis.Name, $rate, $start, $worst
        }
        if ([math]::Abs($goal - $angle) -gt 0.01) { throw "$($axis.Name) did not settle on the stopped goal at $rate" }
    } }
}
if ($test::Expired(0, 100) -or $test::Expired(10, 10.4) -or !$test::Expired(10, 10.6)) { throw 'Sight patience' }
foreach ($mask in 0..31) {
    $actual = $test::Permit(($mask -band 1) -gt 0,($mask -band 2) -gt 0,($mask -band 4) -gt 0,($mask -band 8) -gt 0,($mask -band 16) -gt 0)
    if ($actual -ne ($mask -in 3,11,19,27,31)) { throw "Safety state $mask" }
}
if($test::Turn(179,-179,1) -ne 180 -or $test::Turn(-179,179,1) -ne -180 -or $test::Turn(179,-179,4) -ne -179 -or $test::Turn(0,70,8) -ne 8){throw 'Slew or yaw wrap failed'}
$turretText = [IO.File]::ReadAllText("$root/Assets/turret/KestrelTurret.csx")
if ([regex]::Matches($turretText, 'Trace\.Ray\( (origin|mount\.WorldPosition|muzzle\.Position)[^;]*?WithoutTags\( "projectile" \)').Count -ne 4) { throw 'A turret sight line no longer ignores shots in flight' }
$traces = [regex]::Matches($turretText, 'Trace\.Ray\( (origin|mount\.WorldPosition|muzzle\.Position)[^;]*;')
if ($traces.Count -ne 4 -or @($traces | Where-Object Value -NotMatch 'IgnoreGameObjectHierarchy\( Gun\.GameObject \)').Count) { throw 'The mounted gun counts as cover' }
if ([IO.File]::ReadAllText("$root/Assets/turret/TurretGun.csx") -notmatch '(?s)void Pose\(.*?shape\.Enabled = false;.*?MotionEnabled = false;.*?static bool Fire') { throw 'Posing no longer keeps a mounted gun inert' }
if ($turretText -notmatch 'MathF\.Max\( Gun\.UsesPrimaryClip \? Gun\.Clip1 : Gun\.Ammo1, 1f \)') { throw 'A mounted gun must not report empty' }
$coast = [regex]::Match($turretText, '(?s)if \( seen \).*?\r?\n        else\r?\n(.*?)var point = desiredPoint;').Groups[1].Value
if ($coast -notmatch 'desiredPoint \+= targetPace \* Time\.Delta' -or $coast -match 'AimPoint|WorldPosition|EyePosition') { throw 'A hidden target must be followed by its last seen pace only' }
# Head first, else the middle of the body, never more than two looks, and the body kept for a moment.
$looking = (($trees | Where-Object FilePath -eq KestrelTurret.csx).GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.Text -in 'Look','Sighted' } | ForEach-Object ToString) -join "`n"
Add-Type -TypeDefinition @"
using System;
public static class KestrelSight {
    public record struct Vector3(int At);
    public class Box { public Vector3 Center = new(2); }
    public class GameObject { public Box GetBounds() => new(); }
    static class Time { public static double NowDouble; }
    public class Turret {
        public int Open, Looks;
        GameObject middleOf;
        double middleUntil;
        Vector3 AimPoint( GameObject subject ) => new(1);
        static Vector3 Middle( GameObject subject ) => subject.GetBounds().Center;
        bool Clear( GameObject subject, Vector3 point ) { Looks++; return (Open & point.At) != 0; }
        public $looking
    }
    static void Expect( Turret turret, GameObject target, double now, int open, int at, int looks, string what ) {
        Time.NowDouble = now; turret.Open = open; turret.Looks = 0;
        var seen = turret.Look( target, out var point );
        if ( seen != (at != 0) || (seen && point.At != at) || turret.Looks != looks ) throw new Exception( what );
    }
    public static void Run() {
        var target = new GameObject(); var turret = new Turret();
        Expect( turret, target, 10.0, 3, 1, 1, "Head in sight" );
        Expect( turret, target, 10.1, 2, 2, 2, "Head hidden" );
        // The head flickers back at an edge: the aim stays on the body, at one look.
        Expect( turret, target, 10.12, 3, 2, 1, "Body kept" );
        Expect( turret, target, 10.59, 3, 2, 1, "Body kept for half a second" );
        Expect( turret, target, 10.61, 3, 1, 1, "Head again" );
        Expect( turret, target, 11.0, 2, 2, 2, "Head hidden again" );
        Expect( turret, target, 11.1, 1, 1, 2, "Body lost while kept" );
        Expect( turret, target, 11.2, 0, 0, 2, "Nothing in sight" );
        Expect( turret, new GameObject(), 11.3, 3, 1, 1, "Another target starts at its head" );
    }
}
"@
[KestrelSight]::Run()
# The pace kept behind cover is the target's own, not the aim point's, which jumps between head and body.
if ($turretText -notmatch 'var stands = target\.WorldPosition;' -or $turretText -notmatch '\(stands - stoodAt\) / Time\.Delta') { throw 'The pace must come from where the target stands' }
"Head or body sight passed"
# A change of aim point is not movement: with no feed-forward the follow keeps within its acceleration.
if ($turretText -notmatch 'if \( fresh \) \{ lastYawGoal = yaw; lastTiltGoal = pitch; \}' -or $turretText -notmatch 'RequiredTilt\( point \), fresh \)') { throw 'A change of aim point must not be fed forward' }
"Turning, patience and sight rules passed"
"Control checks passed, 32 firing states and 4 aim steps"
# Who counts as a player target, and what a wired input asks for under easy wiring.
foreach ($mask in 0..7) {
    foreach ($mode in 0..3) {
        $wired=($mask -band 1) -gt 0; $value=($mask -band 2) -gt 0; $filtered=($mask -band 4) -gt 0
        $expected = if ($wired) { $value } else { $filtered -or $mode -ge 2 }
        if ($test::PlayersAllowed($wired,$value,$filtered,$mode) -ne $expected) { throw "Player targets $mask $mode" }
    }
}
if ($test::EasyMode($true,$true,$true) -ne 1 -or $test::EasyMode($false,$true,$true) -ne 2 -or $test::EasyMode($false,$false,$true) -ne 3 -or $test::EasyMode($false,$false,$false) -ne 0) { throw 'Easy wiring order' }
"Player filter and easy wiring rules passed"
# Wires arm only while on, not switched off by hand and with a living owner; a load alone lifts no switch-off.
foreach ($mask in 0..15) {
    $actual = $test::WiresArm(($mask -band 1) -gt 0, ($mask -band 2) -gt 0, ($mask -band 4) -gt 0, ($mask -band 8) -gt 0)
    if ($actual -ne ($mask -eq 9)) { throw "Wire arming $mask" }
}
if ($test::Released($null, $true) -or $test::Released($true, $true) -or $test::Released($false, $false) -or !$test::Released($false, $true)) { throw 'Switch-off release' }
if ($test::Why($false,$true,$false,$false,$false,$false,$false) -ne 'Switched off by hand' -or $test::Why($false,$false,$false,$false,$false,$false,$false) -ne 'Not armed' -or
    $test::Why($true,$false,$false,$true,$false,$false,$false) -ne 'Held' -or
    $test::Why($true,$false,$false,$false,$true,$false,$false) -ne 'No target the filter lets through' -or $test::Why($true,$false,$false,$false,$false,$true,$false) -ne '') { throw 'Status reasons' }
"Wire arming and status reasons passed"
foreach($name in 'usp','colt1911','revolver','mp5','m4a1','sniper','shotgun','rpg'){
    $entry=Get-ChildItem "$engine/addons/sandbox/Assets/weapons" -Recurse -Filter "$name.sent"
    $reference=(Get-Content $entry.FullName -Raw | ConvertFrom-Json).Prefab
    $parts=(Get-Content "$engine/addons/sandbox/Assets/$reference" -Raw | ConvertFrom-Json).RootObject.Components.__type
    $weapon=$parts | Where-Object {$_ -match 'Weapon$'}
    $kind=$build.GetTypeByMetadataName($weapon)
    while($kind -and $kind.Name -notin 'BaseBulletWeapon','RpgWeapon'){$kind=$kind.BaseType}
    if(!$kind -or $parts -notcontains 'Sandbox.ModelCollider' -or $parts -notcontains 'Sandbox.Rigidbody'){throw "Unsupported $name"}
}
"Eight stock firearm component graphs and class hierarchies verified"
# Execute production methods with offline doubles for time, authority and model identities.
$turret = ($trees | Where-Object FilePath -eq KestrelTurret.csx).GetRoot()
$grip = ($trees | Where-Object FilePath -eq KestrelGrip.csx).GetRoot().Members[0]
$geometry = ($grip.Members | Where-Object { $_.ToString().StartsWith('void Piece(') })
if (!$geometry) { throw 'Grip geometry boundary changed' }
$fit = $grip.ToString().Split('void Piece(')[0] + '}'
$methods = $turret.Members[0].Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] }
$drive = ($methods | Where-Object Identifier -Match '^Drive$').ToString()
$update = ($methods | Where-Object Identifier -Match '^OnFixedUpdate$').Body.Statements
# Extract the contiguous power/mode decision before any engine side effects.
$inputGate = @()
foreach ($stmt in $update) {
    if ($stmt.ToString().StartsWith('if ( remote && rising')) { break }
    if ($inputGate.Count -or $stmt.ToString().StartsWith('var wired =')) { $inputGate += $stmt.ToString() }
}
if ($inputGate.Count -lt 8) { throw 'Control gate boundary changed' }
$edges = @"
using System;
using System.Collections.Generic;
namespace KestrelOffline {
public class BaseSandboxWeapon {}
public class UspWeapon : BaseSandboxWeapon {}
public class RevolverWeapon : BaseSandboxWeapon {}
public class Colt1911Weapon : BaseSandboxWeapon {}
public class Mp5Weapon : BaseSandboxWeapon {}
public class M4a1Weapon : BaseSandboxWeapon {}
public class SniperWeapon : BaseSandboxWeapon {}
public class ShotgunWeapon : BaseSandboxWeapon {}
public class RpgWeapon : BaseSandboxWeapon {}
public class GameObject {}
public record struct Vector3(float x, float y, float z) {
    public static Vector3 Left => new(0,1,0);
    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator *(Vector3 a, float k) => new(a.x*k,a.y*k,a.z*k);
}
$fit
$($turret.Members[1].ToString())
public class Checks {
    static class Time { public static double NowDouble; }
    static class Networking { public static bool IsHost; }
    const double Patience = 0.5;
    bool Armed = true, Enable = true, Fire = true, reloadHeld;
    int Mode = 1, lastMode;
    float range;
    double deadline;
    KestrelDrive command;
    bool allowed;
    void Forget() { allowed = false; }
    $drive
    $($logic -join [Environment]::NewLine)
    void Evaluate() {
        allowed = false;
        $($inputGate -join [Environment]::NewLine)
        allowed = Permit(Armed,true,wired,power,trigger);
    }
    void Expect(bool expected) {
        Evaluate();
        if (allowed != expected) throw new Exception("Gate mismatch at " + Time.NowDouble);
    }
    public static void Run() {
        var t = new Checks();
        var c = new KestrelDrive { Enable=true, Fire=true, TargetRange=5000 };
        Networking.IsHost = false;
        t.Drive(c);
        if (t.command != null) throw new Exception("Client changed command");
        Networking.IsHost = true;
        t.Drive(c);
        Time.NowDouble = .35;
        t.Expect(true);
        if(t.range != 1800) throw new Exception("Range cap");
        Time.NowDouble = .350001;
        t.Expect(false);
        t.Drive(c);
        t.Expect(true);
        foreach (int mode in new[]{int.MinValue,-1,0,1,2,3,4,int.MaxValue}) {
            c.TargetingMode=mode;
            t.Expect(mode >= 0 && mode <= 3);
        }
        c.TargetingMode=0;
        c.Fire=false; t.Expect(false);
        c.Fire=true; c.Enable=false; t.Expect(false);
        // Easy wiring drives an Auto turret like a Signal one: Fire is still needed, and a filter alone is not wiring.
        c.Enable=true; c.Easy=true; t.Mode=0; t.Drive(c); t.Enable=false; t.Expect(true);
        c.Fire=false; t.Expect(false);
        c.Easy=false; t.Expect(true); c.Fire=true; t.Mode=1; t.Enable=true; c.Enable=false; t.Drive(c);
        Networking.IsHost=false; t.Drive(null); t.Expect(false);
        Networking.IsHost=true; t.reloadHeld=true; t.Drive(null); t.Expect(true);
        if(t.reloadHeld) throw new Exception("Disconnect retained reload");
        t.Armed=false; t.Expect(false);
        var guns = new BaseSandboxWeapon[]{new UspWeapon(),new Colt1911Weapon(),new RevolverWeapon(),new Mp5Weapon(),new M4a1Weapon(),new SniperWeapon(),new ShotgunWeapon(),new RpgWeapon()};
        int[] min={-90,-90,-90,-82,-79,-61,-65,-69}, max={90,90,90,90,88,77,79,90};
        if (KestrelGrip.ForGun(null)!=null || KestrelGrip.ForGun(new BaseSandboxWeapon())!=null) throw new Exception("Unsupported profile");
        for(int i=0;i<guns.Length;i++) {
            var g=KestrelGrip.ForGun(guns[i]);
            if(g==null || !(g.Width>0 && g.Length>0 && g.Lift>0) || !float.IsFinite(g.Offset.x+g.Offset.y+g.Offset.z)) throw new Exception("Invalid fit " + i);
            for(int quarter=-720;quarter<=720;quarter++) {
                float a=quarter/4f;
                if(KestrelGrip.Travel(guns[i],a)!=Math.Clamp(a,min[i],max[i])) throw new Exception("Travel " + i + " " + a);
            }
        }
        for(int a=-180;a<=180;a+=5) for(int b=-180;b<=180;b+=5) foreach(float step in new[]{0f,.5f,5f,180f}) {
            float v=Turn(a,b,step);
            float d=Math.Abs((float)Math.IEEERemainder(b-a,360));
            if(!(v>=-180 && v<=180) || Math.Abs(Math.IEEERemainder(v-a,360))!=Math.Min(d,step) ||
               Math.Abs(Math.IEEERemainder(b-v,360))!=Math.Max(0,d-step)) throw new Exception("Turn " + a + " " + b);
        }
    }
}
}
"@
Add-Type -TypeDefinition $edges
[KestrelOffline.Checks]::Run()
"Offline host gate, timeout, mode, 11,528 pitch and 21,316 yaw cases passed"
