# Covers: safeguard
<#
.SYNOPSIS
Safeguard's ghosting with two players: ordinary use of a prop never ghosts it, and a stranger's prop never moves or hurts anyone.

.DESCRIPTION
Only defines Test-JointGhostingGuest, for the joint runner (joint-case-interface.md): it needs the host and a joined guest.

Solid, on every tick, for the host on their own props and at the same time for the guest, chosen by the host, on the
host's props: sit, ride and stand up; walk, stand and jump on frozen, loose and moving plates; bump and lean on crates;
hold a prop with the Physgun and by hand.
Blocked, with the guest a stranger who uses their own props: push (one crate, and a joined pair), drop, throw, lift, trap.

A rig on each game steers its own player with input and looks at every watched prop on every physics tick: the ghost tag,
whether the two rule sets a player collides with (the walking trace and the body) still hit it, and whether that changed.
#>

# Common part of both games. Commands arrive as one string, split by ';'. See Invoke-Rig.
$script:GhostRig = @'
var scene = Game.ActiveScene;
var culture = System.Globalization.CultureInfo.InvariantCulture;
if ( !Player.FindLocalPlayer().IsValid() ) return "no player";
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.Name == "joint_ghosting" ).ToArray() ) old.Destroy();
var token = new GameObject( true, "joint_ghosting" );
token.Tags.Add( "workshop_picture" );
var ghostTag = SafeguardGhostSettings.Current().Ghost;
var home = Player.FindLocalPlayer().WorldPosition;

// Steering.
var walking = false; var bumping = false; GameObject walkOn = null; var walkTo = Vector3.Zero; var pace = 1f; var bumpEnds = 0.0;
var aiming = false; var aimFrom = Vector3.Zero; var aimTo = Vector3.Zero; var aimBegan = 0.0; var aimFor = 0.0;
var keys = new Dictionary<string, double>();
var rides = new Dictionary<Rigidbody, Vector3>(); var rideBegan = 0.0;

// What was seen since "begin". Per prop: 0 ticks, 1 ghost, 2 passable, 3 changes, 4 state now, 5 top speed, 6 stood on,
// 7 touched, 8 held, 9 overdue now, 10 longest overdue, 11 moved, 12 player's middle inside it, 13 state at the start.
var names = new List<string>();
var things = new Dictionary<string, GameObject>();
var from = new Dictionary<string, Vector3>();
var rows = new Dictionary<string, double[]>();
var why = new Dictionary<string, string>();
// The player: 0 sideways, 1 up, 2 lowest health, 3 health at the start, 4 landings, 5 was on the ground, 6 seated ticks.
var self = new double[7];
var start = Vector3.Zero;

GameObject Named( string name ) => scene.GetAllObjects( false ).FirstOrDefault( x => x.Name == name && x.Root == x );
Physgun Gun( Player who ) => who.GetComponent<PlayerInventory>()?.GetWeapon<Physgun>();
GameObject Holds( Player who )
{
	if ( who.GetComponent<PlayerCarry>() is { IsCarrying: true } carry ) return carry.Held.Root;
	var gun = Gun( who );
	return gun.IsValid() && gun._state.Active && gun._state.IsValid() ? gun._state.GameObject.Root : null;
}
BBox Around( Player who, float margin )
{
	var wide = who.Controller.BodyRadius + margin;
	return new BBox( who.WorldPosition + new Vector3( -wide, -wide, -margin ), who.WorldPosition + new Vector3( wide, wide, who.Controller.CurrentHeight + margin ) );
}
// Someone is stuck in what reaches this, not in what they only touch or stand on.
BBox Middle( Player who )
{
	var wide = who.Controller.BodyRadius * 0.6f;
	return new BBox( who.WorldPosition + new Vector3( -wide, -wide, 8 ), who.WorldPosition + new Vector3( wide, wide, who.Controller.CurrentHeight - 6 ) );
}
// Swept down through the prop with the rules of a player's tags. Only this prop carries its name as a tag.
bool Hits( GameObject go, string name, IEnumerable<string> tags )
{
	var box = go.GetBounds();
	var up = Vector3.Up * (box.Size.z + 10f);
	return scene.Trace.Box( box.Size * 0.4f, box.Center + up, box.Center - up ).WithTag( name ).WithCollisionRules( tags ).Run().Hit;
}

void Steer()
{
	if ( !token.IsValid() ) return;
	var who = Player.FindLocalPlayer();
	if ( !who.IsValid() ) return;
	var now = Time.NowDouble;
	if ( walking && bumping && bumpEnds <= 0 && walkOn.IsValid() && Around( who, 1f ).Overlaps( walkOn.GetBounds() ) ) bumpEnds = now + 0.1;
	if ( bumpEnds > 0 && now >= bumpEnds ) { walking = false; bumping = false; bumpEnds = 0; Input.AnalogMove = Vector3.Zero; }
	if ( walking )
	{
		var way = ((walkOn.IsValid() ? walkOn.WorldPosition : Vector3.Zero) + walkTo - who.WorldPosition).WithZ( 0 );
		if ( way.Length > 4f ) who.Controller.EyeAngles = new Angles( 10, MathF.Atan2( way.y, way.x ) * 180f / MathF.PI, 0 );
		Input.AnalogMove = way.Length < 4f ? Vector3.Zero : new Vector3( Math.Clamp( way.Length / 30f, 0.3f, 1f ) * pace, 0, 0 );
	}
	else if ( aiming )
	{
		var eye = scene.Camera.WorldPosition;
		var part = aimFor <= 0 ? 1f : (float)Math.Clamp( (now - aimBegan) / aimFor, 0, 1 );
		var look = Rotation.Slerp( Rotation.LookAt( aimFrom - eye ), Rotation.LookAt( aimTo - eye ), part ).Angles();
		who.Controller.EyeAngles = new Angles( look.pitch, look.yaw, 0 );
	}
	foreach ( var (action, until) in keys.ToArray() )
	{
		Input.SetAction( action, now < until );
		if ( now > until + 0.3 ) keys.Remove( action );
	}
}
// Back and forth along x, up to 98 units a second: faster than what Safeguard lets a stranger's prop carry a player.
void Ride()
{
	if ( !token.IsValid() || rides.Count == 0 ) return;
	var time = (float)(Time.NowDouble - rideBegan);
	foreach ( var (body, origin) in rides )
	{
		if ( !body.IsValid() ) continue;
		var ideal = origin + Vector3.Forward * 70f * (1f - MathF.Cos( time * 1.4f ));
		body.Velocity = Vector3.Forward * 98f * MathF.Sin( time * 1.4f ) + (ideal - body.WorldPosition) * 6f;
		body.AngularVelocity = Vector3.Zero;
	}
}
void Record()
{
	if ( !token.IsValid() || names.Count == 0 ) return;
	var who = Player.FindLocalPlayer();
	if ( !who.IsValid() ) return;
	var everyone = scene.GetAllComponents<Player>().Where( x => x.IsValid() ).ToList();
	var held = everyone.Select( Holds ).Where( x => x.IsValid() ).ToHashSet();
	// Watched props are judged as one build, as Safeguard does: it comes back whole, once nobody is in any of it.
	var stuck = names.Any( n => things[n].IsValid() && (held.Contains( things[n] ) || everyone.Any( p => Middle( p ).Overlaps( things[n].GetBounds() ) )) );
	var ground = who.Controller.GroundObject;
	foreach ( var name in names )
	{
		var row = rows[name];
		var go = things[name];
		row[0]++;
		if ( !go.IsValid() ) { row[2]++; why[name] = "the prop is gone"; continue; }
		var ghost = go.Tags.Has( ghostTag ) || go.GetComponentsInChildren<Collider>().Any( x => x.Tags.Has( ghostTag ) );
		var passable = !Hits( go, name, who.Controller.GameObject.Tags.TryGetAll() ) || !Hits( go, name, who.Controller.ColliderObject.Tags.TryGetAll() );
		var state = (ghost ? 1 : 0) + (passable ? 2 : 0);
		if ( row[4] < 0 ) row[13] = state;
		else if ( row[4] != state ) row[3]++;
		row[4] = state;
		if ( ghost ) row[1]++;
		if ( passable ) row[2]++;
		if ( ghost && why[name] == "" ) why[name] = __REASON__;
		row[5] = Math.Max( row[5], go.GetComponent<Rigidbody>()?.Velocity.Length ?? 0f );
		if ( ground.IsValid() && ground.Root == go ) row[6]++;
		if ( Around( who, 3f ).Overlaps( go.GetBounds() ) ) row[7]++;
		if ( held.Contains( go ) ) row[8]++;
		row[9] = state != 0 && !stuck ? row[9] + Time.Delta : 0;
		row[10] = Math.Max( row[10], row[9] );
		row[11] = Math.Max( row[11], go.WorldPosition.Distance( from[name] ) );
		// All these boxes are the 50-unit box, scaled.
		if ( !who.IsSeated && go.GetComponentInChildren<BaseChair>() is null && new[] { 10f, 36f, 60f }.Any( z =>
			{ var at = go.WorldTransform.PointToLocal( who.WorldPosition + Vector3.Up * z ); return MathF.Abs( at.x ) < 25f && MathF.Abs( at.y ) < 25f && MathF.Abs( at.z ) < 25f; } ) ) row[12]++;
	}
	var gone = who.WorldPosition - start;
	self[0] = Math.Max( self[0], gone.WithZ( 0 ).Length );
	self[1] = Math.Max( self[1], gone.z );
	self[2] = Math.Min( self[2], who.Health );
	var on = who.Controller.IsOnGround ? 1 : 0;
	if ( on == 1 && self[5] == 0 ) self[4]++;
	self[5] = on;
	if ( who.IsSeated ) self[6]++;
}

var hooks = new List<IDisposable>
{
	scene.AddHook( GameObjectSystem.Stage.StartUpdate, -1000, Steer, "joint", "ghosting keys" ),
	scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -1000, Steer, "joint", "ghosting keys" ),
	scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, Ride, "joint", "ghosting rides" ),
	scene.AddHook( GameObjectSystem.Stage.FinishFixedUpdate, 1000, Record, "joint", "ghosting record" )
};

string N( double value ) => value.ToString( "0.##", culture );
string Read()
{
	var who = Player.FindLocalPlayer();
	var ground = who.Controller.GroundObject;
	var gap = walking ? ((walkOn.IsValid() ? walkOn.WorldPosition : Vector3.Zero) + walkTo - who.WorldPosition).WithZ( 0 ).Length : 0f;
	var aimed = aiming && Time.NowDouble - aimBegan >= aimFor;
	var weapon = who.GetComponent<PlayerInventory>()?.ActiveWeapon;
	var text = $"{ground?.Root?.Name};{Holds( who )?.Name};{(who.IsSeated ? 1 : 0)};{(walking ? 1 : 0)};{N( gap )};{(aimed ? 1 : 0)};{(weapon is Physgun ? 1 : 0)};{(who.Controller.IsOnGround ? 1 : 0)};" + string.Join( ";", self.Select( N ) );
	foreach ( var name in names ) text += "|" + name + ";" + why[name] + ";" + string.Join( ";", rows[name].Select( N ) );
	return text;
}
string Do( string command )
{
	var words = command.Split( ' ', StringSplitOptions.RemoveEmptyEntries );
	float F( int i ) => float.Parse( words[i], culture );
	Vector3 V( int i ) => new Vector3( F( i ), F( i + 1 ), F( i + 2 ) );
	var who = Player.FindLocalPlayer();
	switch ( words[0] )
	{
		case "place":
			walking = false; aiming = false;
			who.WorldPosition = V( 1 );
			if ( who.Controller.Body.IsValid() ) who.Controller.Body.Velocity = Vector3.Zero;
			return "";
		case "walk":
		case "bump":
			walkOn = words[1] == "-" ? null : Named( words[1] );
			if ( words[1] != "-" && walkOn is null ) return "no " + words[1];
			walkTo = new Vector3( F( 2 ), F( 3 ), 0 ); pace = F( 4 ); aiming = false; bumping = words[0] == "bump"; bumpEnds = 0; walking = true;
			return "";
		case "stop":
			walking = false; aiming = false; bumping = false; bumpEnds = 0;
			Input.AnalogMove = Vector3.Zero;
			return "";
		case "aim":
			walking = false; aimFrom = aimTo = V( 1 ); aimFor = 0; aimBegan = Time.NowDouble; aiming = true;
			return "";
		case "sweep":
			aimFrom = aimTo; aimTo = V( 1 ); aimFor = F( 4 ); aimBegan = Time.NowDouble; aiming = true;
			return "";
		case "press":
			keys[words[1]] = words.Length > 2 ? Time.NowDouble + F( 2 ) : double.MaxValue / 2;
			return "";
		case "release":
			keys[words[1]] = Time.NowDouble;
			return "";
		case "physgun":
			var items = who.GetComponent<PlayerInventory>();
			items.SwitchWeapon( items.GetWeapon<Physgun>() );
			return "";
		case "carry":
			return who.GetComponent<PlayerCarry>().TryPickup( Named( words[1] )?.GetComponent<Rigidbody>() ) ? "" : "could not pick up " + words[1];
		case "drop": who.GetComponent<PlayerCarry>().Drop(); return "";
		case "throw": who.GetComponent<PlayerCarry>().Throw(); return "";
		case "sit":
			var seat = Named( words[1] )?.GetComponentInChildren<BaseChair>();
			return seat.IsValid() && seat.Press( new Component.IPressable.Event( who.Controller ) ) ? "" : "could not sit on " + words[1];
		case "leave":
			Named( words[1] )?.GetComponentInChildren<BaseChair>()?.AskToLeave( who.Controller );
			return "";
		case "ride":
			rides.Clear(); rideBegan = Time.NowDouble;
			foreach ( var name in words.Skip( 1 ) )
				if ( Named( name )?.GetComponent<Rigidbody>() is { } body ) rides[body] = body.WorldPosition; else return "no body on " + name;
			return "";
		case "park":
			foreach ( var body in rides.Keys ) if ( body.IsValid() ) { body.Velocity = Vector3.Zero; body.AngularVelocity = Vector3.Zero; }
			rides.Clear();
			return "";
		case "begin":
			names.Clear(); things.Clear(); rows.Clear(); why.Clear(); from.Clear();
			foreach ( var name in words.Skip( 1 ) )
			{
				var go = Named( name );
				if ( go is null ) return "no " + name;
				things[name] = go; from[name] = go.WorldPosition; why[name] = ""; rows[name] = new double[14]; rows[name][4] = -1;
			}
			start = who.WorldPosition;
			self = new double[] { 0, 0, who.Health, who.Health, 0, who.Controller.IsOnGround ? 1 : 0, 0 };
			names.AddRange( words.Skip( 1 ) );
			return "";
		case "read": return Read();
		case "end":
			names.Clear(); rides.Clear(); walking = false; aiming = false;
			Input.AnalogMove = Vector3.Zero;
			foreach ( var action in keys.Keys ) Input.SetAction( action, false );
			keys.Clear();
			foreach ( var hook in hooks ) hook.Dispose();
			if ( token.IsValid() ) token.Destroy();
			if ( who.IsValid() && !who.IsSeated ) who.WorldPosition = home;
			return "";
	}
	return "unknown command " + words[0];
}
string All( string commands )
{
	var said = "";
	foreach ( var command in commands.Split( ';', StringSplitOptions.RemoveEmptyEntries ) )
	{
		var answer = Do( command );
		if ( command.Trim() == "read" ) said = answer;
		else if ( answer != "" ) return "FAILED " + answer;
	}
	return said;
}
Game.Scripting.Globals.Set<Func<string, string>>( "joint.ghosting", All );
return "ok";
'@

# One scene for every case. The host's lane is at y 400 and the guest's at -400, all of it the host's; the guest's own
# props are around x -700 and beyond. Everything is more than Safeguard's 250 units from the next case.
$script:GhostStage = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x && x.Name != "joint_ghosting" ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
var guest = Connection.All.First( x => !x.IsHost );
var made = new List<GameObject>();
GameObject Put( string name, Vector3 centre, Vector3 size, bool loose, float mass, Color tint, Connection owner = null, bool falls = true )
{
	var go = Box( name, centre, size, tint );
	if ( owner is not null ) Ownable.Set( go, owner );
	foreach ( var body in go.GetComponentsInChildren<Rigidbody>( true ) )
	{
		if ( mass > 0 ) body.MassOverride = mass;
		body.Gravity = falls;
		body.MotionEnabled = loose;
	}
	made.Add( go );
	return go;
}
foreach ( var (end, y, side) in new[] { ("h", 400f, 1f), ("g", -400f, -1f) } )
{
	Put( "jg_frozen_" + end, new Vector3( -300, y, 6 ), new Vector3( 140, 140, 12 ), false, 0, Color.White );
	Put( "jg_loose_" + end, new Vector3( -80, y, 6.5f ), new Vector3( 140, 140, 12 ), true, 200, Color.Green );
	Put( "jg_moving_" + end, new Vector3( 160, y, 8.5f ), new Vector3( 160, 140, 12 ), true, 500, Color.Cyan, null, false );
	Put( "jg_light_" + end, new Vector3( -300, y + side * 190, 20.5f ), new Vector3( 40, 40, 40 ), true, 60, Color.Yellow );
	Put( "jg_heavy_" + end, new Vector3( -80, y + side * 190, 30.5f ), new Vector3( 60, 60, 60 ), true, 2000, Color.Orange );
	Put( "jg_hold_" + end, new Vector3( 160, y + side * 200, 15.5f ), new Vector3( 30, 30, 30 ), true, 25, Color.Red );
	// A joined build that rides: a deck, a panel along its edge and a seat.
	var deck = Put( "jg_deck_" + end, new Vector3( 560, y, 8.5f ), new Vector3( 280, 220, 12 ), true, 500, Color.Blue, null, false );
	var panel = Put( "jg_panel_" + end, new Vector3( 560, y + side * 104, 30 ), new Vector3( 280, 10, 30 ), true, 50, Color.Blue, null, false );
	CircuitPhysics.Join( panel, deck, true );
	var chair = GameObject.Clone( "entities/sents/chairs/plastic-chair.prefab", new CloneConfig { Transform = new Transform( new Vector3( 560, y, 15 ) ), StartEnabled = true } );
	if ( !chair.IsValid() ) { problems.Add( "no chair" ); continue; }
	chair.Name = "jg_chair_" + end;
	Own( chair );
	foreach ( var body in chair.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ) { body.MassOverride = 10; body.Gravity = false; }
	CircuitPhysics.Join( chair, deck, true );
	made.Add( chair );
}
// Round the guest at (-700, -220): a bearing of 0 is the host at (-700, 0), 220 units off.
Vector3 Bear( float degrees, float reach, float z ) => new Vector3( -700 + reach * MathF.Sin( degrees * MathF.PI / 180 ), -220 + reach * MathF.Cos( degrees * MathF.PI / 180 ), z );
var crate = new Vector3( 50, 50, 50 );
Put( "jg_push", Bear( 60, 220, 25.5f ), crate, true, 100, Color.Magenta, guest );
var low = Put( "jg_pair", Bear( -70, 220, 25.5f ), crate, true, 100, Color.Magenta, guest );
var high = Put( "jg_pair_top", Bear( -70, 220, 75.5f ), crate, true, 100, Color.Magenta, guest );
CircuitPhysics.Join( high, low, true );
Put( "jg_drop", Bear( 115, 273, 25.5f ), crate, true, 100, Color.Magenta, guest );
Put( "jg_throw", Bear( 0, 60, 13.5f ), new Vector3( 26, 26, 26 ), true, 25, Color.Magenta, guest );
Put( "jg_lift", new Vector3( -700, 600, 4.5f ), new Vector3( 110, 110, 8 ), true, 100, Color.Magenta, guest );
// A cage without a floor that floats above where the host will stand.
GameObject first = null;
foreach ( var (name, x, y) in new[] { ("jg_cage", 0f, -49f), ("jg_cage_back", 0f, 49f), ("jg_cage_left", -49f, 0f), ("jg_cage_right", 49f, 0f) } )
{
	var wall = Put( name, new Vector3( -1100 + x, y, 155 ), x == 0 ? new Vector3( 90, 8, 90 ) : new Vector3( 8, 90, 90 ), true, 50, Color.Magenta, guest, false );
	if ( first is null ) first = wall; else CircuitPhysics.Join( wall, first, true );
}
foreach ( var go in made )
{
	// The rig finds one prop among all by its name as a tag; guests get tags with a refresh.
	go.Tags.Add( go.Name );
	go.Network.Refresh();
}
foreach ( var spot in new[] { new Vector3( -420, 400, 0 ), new Vector3( 830, 400, 0 ), new Vector3( -420, -400, 0 ), new Vector3( 830, -400, 0 ), new Vector3( -700, 0, 0 ), new Vector3( -700, -220, 0 ), new Vector3( -700, 600, 0 ), new Vector3( -1100, 0, 0 ), new Vector3( -1100, -350, 0 ) } )
{
	var floor = scene.Trace.Ray( spot + Vector3.Up * 40, spot + Vector3.Down * 40 ).WithoutTags( Mark, "player" ).Run();
	if ( !floor.Hit || MathF.Abs( floor.HitPosition.z ) > 1 ) problems.Add( $"no flat floor at {spot}" );
}
return Done();
'@

# How many of the stage's props Safeguard watches and which still move, on the host.
$script:GhostSettled = @'
var all = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Name.StartsWith( "jg_" ) && x.Root == x ).ToList();
var watched = all.Count( x => x.GetComponent<SafeguardPropSafety>().IsValid() );
var moving = all.Count( x => (x.GetComponent<Rigidbody>()?.Velocity.Length ?? 0) > 2 );
return $"{(all.Count > 0 && watched == all.Count && moving == 0 ? "ready" : "")} {watched} of {all.Count} watched, {moving} moving";
'@
$script:GhostShared = @'
var guest = Connection.All.First( x => !x.IsHost );
var prop = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jg_frozen_g" );
return SafeguardHost.For( Game.ActiveScene ).Shared( Connection.Local, guest, prop ) ? "yes" : "no";
'@

# Commands to one game's rig, split by ';'. The answer is only of use after "read".
function Invoke-Rig( [int] $On, [string] $Commands ) {
	$said = Invoke-Script $On "return Game.Scripting.Globals.Get<Func<string, string>>( `"joint.ghosting`", null )( `"$Commands`" );"
	if ( $said -like 'FAILED*' ) { throw "$( if ( $On -eq $script:HostGame ) { 'host' } else { 'guest' } ): $said" }
	return $said
}
function ConvertTo-GhostNumber( [string] $Text ) { [double]::Parse( $Text, [cultureinfo]::InvariantCulture ) }
function Read-Rig( [int] $On ) {
	$parts = ( Invoke-Rig $On 'read' ).Split( '|' )
	$f = $parts[0].Split( ';' )
	$n = @( $f[2..14] | ForEach-Object { ConvertTo-GhostNumber $_ } )
	$props = @{}
	foreach ( $part in $parts | Select-Object -Skip 1 ) {
		$p = $part.Split( ';' )
		$v = @( $p[2..15] | ForEach-Object { ConvertTo-GhostNumber $_ } )
		$props[$p[0]] = [pscustomobject]@{ Why = $p[1]; Ticks = $v[0]; Ghost = $v[1]; Passable = $v[2]; Changes = $v[3]; Now = $v[4]; Speed = $v[5]; Stood = $v[6]
			Touched = $v[7]; Held = $v[8]; Overdue = $v[10]; Moved = $v[11]; Inside = $v[12]; Start = $v[13] }
	}
	[pscustomobject]@{ Ground = $f[0]; Holds = $f[1]; Seated = $n[0] -eq 1; Walking = $n[1] -eq 1; Gap = $n[2]; Aimed = $n[3] -eq 1; Physgun = $n[4] -eq 1; OnGround = $n[5] -eq 1
		Side = $n[6]; Up = $n[7]; Health = $n[8]; HealthBefore = $n[9]; Landings = $n[10]; SeatedTicks = $n[12]; Props = $props }
}

# The two who use the host's props side by side. __E__ is their letter, __Y__ their lane, numbers in <x,y> are in it.
function Get-GhostActors {
	@{ Who = 'host, own prop'; On = $script:HostGame; End = 'h'; Y = 400; Side = 1 }
	@{ Who = 'guest, chosen, host''s prop'; On = $script:GuestGame; End = 'g'; Y = -400; Side = -1 }
}
# "<x,y,z>" becomes a place in the actor's lane, y counted outwards from its middle.
function Send-Actors( [string] $Commands ) {
	foreach ( $actor in Get-GhostActors ) {
		$text = $Commands
		foreach ( $spot in [regex]::Matches( $Commands, '<(-?[\d.]+),(-?[\d.]+),(-?[\d.]+)>' ) ) {
			$at = $spot.Groups
			$text = $text.Replace( $spot.Value, "$( $at[1].Value ) $( $actor.Y + $actor.Side * [int]$at[2].Value ) $( $at[3].Value )" )
		}
		Invoke-Rig $actor.On $text.Replace( '__E__', $actor.End ) | Out-Null
	}
}
# Waits until the block is true of both, given what their own rig reads and their letter. Not named $Is: Wait-State's own
# block has that name, and it is what a block run inside it would see.
function Wait-Actors( [string] $What, [scriptblock] $ActorIs, [int] $Seconds = 10 ) {
	foreach ( $actor in Get-GhostActors ) {
		Wait-State -What "$( $actor.Who ): $What" -Seconds $Seconds { [bool]( & $ActorIs ( Read-Rig $actor.On ) $actor.End ) }
	}
}
# Both games watch the props of both actors.
function Start-GhostWatch( [string[]] $Props ) {
	$all = @( foreach ( $prop in $Props ) { "jg_${prop}_h"; "jg_${prop}_g" } ) -join ' '
	foreach ( $on in $script:HostGame, $script:GuestGame ) { Invoke-Rig $on "begin $all" | Out-Null }
}
function Format-Ghost( $Row ) {
	"ghost $( $Row.Ghost ) and passable $( $Row.Passable ) of $( $Row.Ticks ) ticks, $( $Row.Changes ) changes$( if ( $Row.Why ) { ", reason: $( $Row.Why )" } )"
}
# Solid on every tick on both games, and the case really took place: $Evidence says so for the actor's own reading.
function Test-Solid( [string] $Case, [string[]] $Props, [string] $DidWhat, [scriptblock] $Evidence ) {
	$seen = @{ host = Read-Rig $script:HostGame; guest = Read-Rig $script:GuestGame }
	foreach ( $actor in Get-GhostActors ) {
		$own = if ( $actor.End -eq 'h' ) { $seen.host } else { $seen.guest }
		$other = $seen.host
		$shown = & $Evidence $own $actor.End $other
		Judge $Case "$( $actor.Who ): $DidWhat ($( $shown.Text ))" $shown.Ok
		foreach ( $prop in $Props ) {
			$name = "jg_${prop}_$( $actor.End )"
			foreach ( $game in 'host', 'guest' ) {
				$row = $seen[$game].Props[$name]
				$ok = $row.Ticks -ge 25 -and $row.Ghost -eq 0 -and $row.Passable -eq 0 -and $row.Changes -eq 0
				Judge $Case "$( $actor.Who ): the $prop stays solid on the $game's game ($( Format-Ghost $row ))" $ok
			}
			$inside = $own.Props[$name].Inside
			if ( $inside -ne 0 ) { Judge $Case "$( $actor.Who ): the player is never inside the $prop ($inside ticks inside)" $false }
		}
	}
}
# One case: timed, a case that cannot be steered fails by itself, and no key or motion is left for the next.
function Invoke-GhostCase( [string] $Case, [scriptblock] $Body ) {
	$clock = [Diagnostics.Stopwatch]::StartNew()
	try { & $Body }
	catch { Judge $Case "played to its end: $_" $false }
	finally {
		foreach ( $on in $script:HostGame, $script:GuestGame ) {
			try { Invoke-Rig $on 'stop;release attack1;release attack2;release jump;drop;park' | Out-Null } catch { Judge $Case "the keys are let go: $_" $false }
		}
		Say "TIME | $Case | $( $clock.Elapsed.TotalSeconds.ToString( '0.0', [cultureinfo]::InvariantCulture ) ) s"
	}
}

# Walk, stand and jump on one plate.
function Test-GhostPlate( [string] $Kind, [string] $Place, [int] $Fastest ) {
	Invoke-GhostCase "Walk on $Kind" {
		if ( $Kind -eq 'moving' ) { Invoke-Rig $script:HostGame 'ride jg_moving_h jg_moving_g' | Out-Null }
		Send-Actors "place $Place"
		Wait-Actors 'on the ground' { param( $r ) $r.OnGround }
		Start-GhostWatch $Kind
		Send-Actors "walk jg_${Kind}___E__ 0 0 1"
		Wait-Actors 'in the middle of the plate' { param( $r, $e ) $r.Gap -lt 12 -and $r.Ground -eq "jg_${Kind}_$e" }
		$before = @{}
		foreach ( $actor in Get-GhostActors ) { $before[$actor.End] = ( Read-Rig $actor.On ).Landings }
		Send-Actors 'press jump 0.15'
		Wait-Actors 'back on the plate after a jump' { param( $r, $e ) $r.Landings -gt $before[$e] -and $r.Ground -eq "jg_${Kind}_$e" }
		Send-Actors "walk jg_${Kind}___E__ 40 30 1"
		Wait-Actors 'across the plate' { param( $r, $e ) $r.Gap -lt 12 -and $r.Ground -eq "jg_${Kind}_$e" }
		# About a second and a half on it in all.
		Wait-Actors 'long enough on the plate' { param( $r, $e ) $r.Props["jg_${Kind}_$e"].Stood -ge 75 }
		Test-Solid "Walk on $Kind" $Kind 'walks, stands and jumps on it' {
			param( $r, $e, $h )
			$row = $r.Props["jg_${Kind}_$e"]; $speed = $h.Props["jg_${Kind}_$e"].Speed
			@{ Text = "$( $row.Stood ) ticks on it, $( $r.Landings ) landings, plate up to $speed units a second"; Ok = $row.Stood -ge 75 -and $r.Landings -ge 1 -and $speed -ge $Fastest }
		}
	}
}

# The guest takes a prop of their own with the Physgun. $Aim is a point on it.
function Start-GhostGrab( [string] $Name, [string] $From, [string] $Aim ) {
	Invoke-Rig $script:GuestGame "place $From;physgun;aim $Aim" | Out-Null
	Wait-State -What 'the guest has the Physgun out' -Seconds 10 { $r = Read-Rig $script:GuestGame; $r.Physgun -and $r.OnGround }
	Invoke-Rig $script:GuestGame 'press attack1' | Out-Null
	Wait-State -What "the guest holds $Name" -Seconds 10 { ( Read-Rig $script:GuestGame ).Holds -eq $Name }
}
function Wait-GhostSweep {
	Wait-State -What 'the guest''s aim arrived' -Seconds 10 { ( Read-Rig $script:GuestGame ).Aimed }
}
function Set-GhostHost( [string] $At ) {
	Invoke-Rig $script:HostGame "place $At" | Out-Null
	Wait-State -What 'the host stands' -Seconds 10 { ( Read-Rig $script:HostGame ).OnGround }
}
function Start-GhostAttack( [string[]] $Props ) {
	foreach ( $on in $script:HostGame, $script:GuestGame ) { Invoke-Rig $on "begin $( $Props -join ' ' )" | Out-Null }
}
# The host was reached, and neither moved nor hurt.
function Test-Unharmed( [string] $Case, [string[]] $Props, [double] $Far = 8, [double] $High = 8 ) {
	$r = Read-Rig $script:HostGame
	$reached = 0
	foreach ( $prop in $Props ) { $reached += $r.Props[$prop].Touched }
	Judge $Case "the prop reaches the host ($reached ticks at them)" ( $reached -gt 0 )
	Judge $Case "the host is not moved (sideways $( $r.Side ) of $Far, up $( $r.Up ) of $High units)" ( $r.Side -le $Far -and $r.Up -le $High )
	Judge $Case "the host is not hurt (health $( $r.HealthBefore ), lowest $( $r.Health ))" ( $r.Health -ge $r.HealthBefore )
}
# The host walks out of whatever is on them. After that it must be solid again on both games, without flickering.
function Test-SolidAgain( [string] $Case, [string[]] $Props, [string] $Away, [int] $MostChanges ) {
	Invoke-Rig $script:HostGame "walk - $Away 1" | Out-Null
	Wait-State -What 'the host walked out of the prop' -Seconds 10 { ( Read-Rig $script:HostGame ).Gap -lt 12 }
	foreach ( $side in 'host', 'guest' ) {
		$on = if ( $side -eq 'host' ) { $script:HostGame } else { $script:GuestGame }
		$late = $false
		try { Wait-State -What 'solid' -Seconds 5 { $r = Read-Rig $on; -not @( $Props | Where-Object { $r.Props[$_].Now -ne 0 } ) } } catch { $late = $true }
		$r = Read-Rig $on
		foreach ( $prop in $Props ) {
			$row = $r.Props[$prop]
			# Safeguard settles for 0.5 s; the guest hears of it a moment later.
			$limit = if ( $side -eq 'host' ) { 0.8 } else { 1.1 }
			Judge $Case "$prop is solid again once free, on the $side's game ($( $row.Overdue ) of $limit s, now $( if ( $late ) { 'still a ghost' } else { 'solid' } ); $( Format-Ghost $row ), $MostChanges changes allowed)" (
				-not $late -and $row.Now -eq 0 -and $row.Overdue -le $limit -and $row.Changes -le $MostChanges )
		}
	}
}
function Remove-GhostProps( [string[]] $Props ) {
	Invoke-Script $script:HostGame "foreach ( var name in new[] { `"$( $Props -join '", "' )`" } ) Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == name && x.Root == x )?.Destroy(); return `"`";" | Out-Null
}

function Test-JointGhostingGuest {
	$whole = [Diagnostics.Stopwatch]::StartNew()
	$rigged = @()
	try {
		# The rig comes first: placing the scene keeps it.
		foreach ( $on in $script:HostGame, $script:GuestGame ) {
			# Only the host knows why a prop is a ghost.
			$reason = if ( $on -eq $script:HostGame ) { 'go.GetComponent<SafeguardPropSafety>()?.GhostReason ?? "tag without a reason"' } else { '"seen as a ghost"' }
			$said = Invoke-Script $on $script:GhostRig.Replace( '__REASON__', $reason )
			if ( $said -ne 'ok' ) { throw "The rig did not start: $said. NOT PLAYED." }
			$rigged += $on
		}
		# Out of the way of what is about to appear.
		Invoke-Rig $script:HostGame 'place 0 0 0' | Out-Null
		Invoke-Rig $script:GuestGame 'place 0 -60 0' | Out-Null
		Invoke-HostStage $script:GhostStage | Out-Null
		Invoke-Script $script:HostGame 'SafeguardMenu.Request( "clear", Guid.Empty, Guid.Empty, "", 0 ); return "";' | Out-Null
		Wait-State -What 'Safeguard watches every prop and all lie still' -Seconds 20 { ( Invoke-Script $script:HostGame $script:GhostSettled ) -like 'ready*' }
		Wait-State -What 'the guest has every prop' -Seconds 20 {
			( Invoke-Script $script:GuestGame 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Root == x && x.Name.StartsWith( "jg_" ) && x.Tags.Has( x.Name ) ).ToString();' ) -eq
			( Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Root == x && x.Name.StartsWith( "jg_" ) ).ToString();' )
		}
		Wait-State -What 'the host can be hurt (no spawn protection)' -Seconds 30 { ( Invoke-Script $script:HostGame 'return Player.FindLocalPlayer().IsSpawnProtected ? "no" : "yes";' ) -eq 'yes' }
		if ( ( Invoke-Script $script:HostGame 'return Player.FindLocalPlayer().PlayerData.IsGodMode ? "yes" : "no";' ) -eq 'yes' ) { throw 'The host is in god mode, so health proves nothing. NOT PLAYED.' }

		# Part 1: ordinary use. The guest is chosen by the host.
		Invoke-Script $script:HostGame 'SafeguardMenu.Request( "trust", Guid.Empty, Connection.All.First( x => !x.IsHost ).Id, "build", 1 ); return "";' | Out-Null
		Wait-State -What 'the guest may use the host''s props' -Seconds 10 { ( Invoke-Script $script:HostGame $script:GhostShared ) -eq 'yes' }
		Say "TIME | Scene ready | $( [int]$whole.Elapsed.TotalSeconds ) s"

		Invoke-GhostCase 'Ride a seat' {
			$build = 'deck', 'panel', 'chair'
			Send-Actors 'place <560,-60,16>'
			Wait-Actors 'on the deck' { param( $r, $e ) $r.Ground -eq "jg_deck_$e" }
			Start-GhostWatch $build
			Send-Actors 'sit jg_chair___E__'
			Wait-Actors 'seated' { param( $r ) $r.Seated }
			Invoke-Rig $script:HostGame 'ride jg_deck_h jg_panel_h jg_chair_h jg_deck_g jg_panel_g jg_chair_g' | Out-Null
			Wait-Actors 'two seconds in the seat' { param( $r ) $r.SeatedTicks -ge 100 }
			# Stood up while it moves, and on for another second.
			$was = @{}
			foreach ( $actor in Get-GhostActors ) { $was[$actor.End] = ( Read-Rig $actor.On ).Props["jg_deck_$( $actor.End )"].Stood }
			Send-Actors 'leave jg_chair___E__'
			Wait-Actors 'out of the seat' { param( $r ) -not $r.Seated }
			Wait-Actors 'standing on the moving deck' { param( $r, $e ) $r.Props["jg_deck_$e"].Stood -ge $was[$e] + 50 }
			Test-Solid 'Ride a seat' $build 'sits, rides and stands up' {
				param( $r, $e, $h )
				$speed = $h.Props["jg_deck_$e"].Speed
				@{ Text = "$( $r.SeatedTicks ) ticks seated, $( $r.Props["jg_deck_$e"].Stood ) on the deck, up to $speed units a second"; Ok = $r.SeatedTicks -ge 100 -and $r.Props["jg_deck_$e"].Stood -ge 50 -and $speed -ge 80 }
			}
		}
		Test-GhostPlate 'frozen' '<-400,0,1>' 0
		Test-GhostPlate 'loose' '<-180,0,1>' 0
		Test-GhostPlate 'moving' '<200,0,18>' 80

		Invoke-GhostCase 'Bump and lean' {
			$props = 'light', 'heavy'
			Send-Actors 'place <-355,190,1>'
			Wait-Actors 'on the ground' { param( $r ) $r.OnGround }
			Start-GhostWatch $props
			# The rig itself stops a tenth of a second after the first touch.
			Send-Actors 'bump jg_light___E__ 0 0 1'
			Wait-Actors 'bumped' { param( $r, $e ) -not $r.Walking -and $r.Props["jg_light_$e"].Touched -gt 0 }
			$was = @{}
			foreach ( $actor in Get-GhostActors ) { $was[$actor.End] = ( Read-Rig $actor.On ).Props["jg_light_$( $actor.End )"].Touched }
			Send-Actors 'walk jg_light___E__ 0 0 0.5'
			Wait-Actors 'leaned on the light crate for a second' { param( $r, $e ) $r.Props["jg_light_$e"].Touched -ge $was[$e] + 50 }
			Send-Actors 'place <-140,190,1>;walk jg_heavy___E__ 0 0 0.5'
			Wait-Actors 'leaned on the heavy crate for a second' { param( $r, $e ) $r.Props["jg_heavy_$e"].Touched -ge 50 }
			Test-Solid 'Bump and lean' $props 'bumps the light crate, then leans on both' {
				param( $r, $e, $h )
				$light = $r.Props["jg_light_$e"]; $heavy = $r.Props["jg_heavy_$e"]
				@{ Text = "at the light one $( $light.Touched ) ticks, moved $( $h.Props["jg_light_$e"].Moved ) at up to $( $h.Props["jg_light_$e"].Speed ); at the heavy one $( $heavy.Touched ) ticks"
					Ok = $light.Touched -ge 50 -and $h.Props["jg_light_$e"].Moved -gt 1 -and $heavy.Touched -ge 50 }
			}
		}

		Invoke-GhostCase 'Hold it close' {
			Send-Actors 'place <112,200,1>;physgun;aim <160,200,16>'
			Wait-Actors 'the Physgun is out' { param( $r ) $r.Physgun -and $r.OnGround }
			Start-GhostWatch 'hold'
			Send-Actors 'press attack1'
			Wait-Actors 'held with the Physgun' { param( $r, $e ) $r.Holds -eq "jg_hold_$e" }
			Send-Actors 'sweep <170,170,50> 0.7'
			Wait-Actors 'swung to one side' { param( $r ) $r.Aimed }
			Send-Actors 'sweep <170,230,50> 0.7'
			Wait-Actors 'held for a second and a half' { param( $r, $e ) $r.Aimed -and $r.Props["jg_hold_$e"].Held -ge 75 }
			$was = @{}
			foreach ( $actor in Get-GhostActors ) { $was[$actor.End] = ( Read-Rig $actor.On ).Props["jg_hold_$( $actor.End )"].Held }
			Send-Actors 'release attack1'
			Wait-Actors 'let go' { param( $r ) -not $r.Holds }
			Send-Actors 'carry jg_hold___E__;sweep <170,170,50> 0.7'
			Wait-Actors 'carried by hand for a second and a half' { param( $r, $e ) $r.Holds -eq "jg_hold_$e" -and $r.Props["jg_hold_$e"].Held -ge $was[$e] + 75 }
			Test-Solid 'Hold it close' 'hold' 'holds it with the Physgun, then by hand' {
				param( $r, $e )
				$row = $r.Props["jg_hold_$e"]
				@{ Text = "held for $( $row.Held ) ticks"; Ok = $row.Held -ge 150 }
			}
		}

		# Part 2: the guest is a stranger again and uses their own props against the host.
		Invoke-Script $script:HostGame 'SafeguardMenu.Request( "clear", Guid.Empty, Guid.Empty, "", 0 ); return "";' | Out-Null
		Wait-State -What 'the guest is a stranger again' -Seconds 10 { ( Invoke-Script $script:HostGame $script:GhostShared ) -eq 'no' }

		# Swung into the host at about 230 units a second, left inside them, let go there.
		$swings = @( @{ Case = 'Push'; Props = @( 'jg_push' ); Aim = '-509.5 -110 25' }, @{ Case = 'Push a joined pair'; Props = @( 'jg_pair', 'jg_pair_top' ); Aim = '-906.7 -144.8 25' } )
		foreach ( $swing in $swings ) {
			Invoke-GhostCase $swing.Case {
				Set-GhostHost '-700 0 1'
				Start-GhostGrab $swing.Props[0] '-700 -220 1' $swing.Aim
				Start-GhostAttack $swing.Props
				Invoke-Rig $script:GuestGame 'sweep -700 0 25 1' | Out-Null
				Wait-GhostSweep
				Invoke-Rig $script:GuestGame 'release attack1' | Out-Null
				Wait-State -What 'the guest let go' -Seconds 5 { -not ( Read-Rig $script:GuestGame ).Holds }
				Test-Unharmed $swing.Case $swing.Props
				Test-SolidAgain $swing.Case $swing.Props '-700 160' 2
			}
			Remove-GhostProps $swing.Props
		}

		Invoke-GhostCase 'Drop' {
			Set-GhostHost '-700 0 1'
			Start-GhostGrab 'jg_drop' '-700 -220 1' '-452.6 -335.4 25'
			Start-GhostAttack 'jg_drop'
			Invoke-Rig $script:GuestGame 'sweep -700 0 230 1.5' | Out-Null
			Wait-GhostSweep
			# Above the host's head and at rest before it is let go.
			Wait-State -What 'the crate hangs above the host' -Seconds 5 {
				( Invoke-Script $script:HostGame 'var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jg_drop" ); return (go.WorldPosition - new Vector3( -700, 0, 0 )).WithZ( 0 ).Length < 30 && go.WorldPosition.z > 150 && go.GetComponent<Rigidbody>().Velocity.Length < 15 ? "yes" : "no";' ) -eq 'yes'
			}
			Invoke-Rig $script:GuestGame 'release attack1' | Out-Null
			Wait-State -What 'the crate has fallen' -Seconds 5 {
				( Invoke-Script $script:HostGame 'var go = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jg_drop" ); return go.WorldPosition.z < 110 && go.GetComponent<Rigidbody>().Velocity.Length < 5 ? "yes" : "no";' ) -eq 'yes'
			}
			Test-Unharmed 'Drop' 'jg_drop'
			# It may be solid for a moment in the air between the hand and the host.
			Test-SolidAgain 'Drop' 'jg_drop' '-700 160' 4
		}
		Remove-GhostProps 'jg_drop'

		Invoke-GhostCase 'Throw' {
			Set-GhostHost '-700 0 1'
			Invoke-Rig $script:GuestGame 'place -700 -220 1;aim -700 0 50' | Out-Null
			Wait-State -What 'the guest stands' -Seconds 10 { ( Read-Rig $script:GuestGame ).OnGround }
			Start-GhostAttack 'jg_throw'
			Invoke-Rig $script:GuestGame 'carry jg_throw' | Out-Null
			# Up to where it is carried, clear of the ground, before it is thrown.
			Wait-State -What 'the guest carries it in front of them' -Seconds 10 {
				( Read-Rig $script:GuestGame ).Holds -eq 'jg_throw' -and
				( Invoke-Script $script:HostGame 'var at = Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jg_throw" ).WorldPosition; return at.y > -200 && at.z > 40 ? "yes" : "no";' ) -eq 'yes'
			}
			Invoke-Rig $script:GuestGame 'throw' | Out-Null
			Wait-State -What 'the throw is over' -Seconds 10 {
				( Read-Rig $script:HostGame ).Props['jg_throw'].Moved -gt 150 -and
				( Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jg_throw" ).GetComponent<Rigidbody>().Velocity.Length < 5 ? "yes" : "no";' ) -eq 'yes'
			}
			$speed = ( Read-Rig $script:HostGame ).Props['jg_throw'].Speed
			Judge 'Throw' "it is thrown hard ($speed units a second)" ( $speed -gt 250 )
			Test-Unharmed 'Throw' 'jg_throw'
			Test-SolidAgain 'Throw' 'jg_throw' '-860 0' 4
		}
		Remove-GhostProps 'jg_throw'

		Invoke-GhostCase 'Lift' {
			Set-GhostHost '-700 600 10'
			Wait-State -What 'the host stands on the guest''s plate' -Seconds 5 { ( Read-Rig $script:HostGame ).Ground -eq 'jg_lift' }
			Start-GhostAttack 'jg_lift'
			Start-GhostGrab 'jg_lift' '-700 350 1' '-700 562 8.5'
			Invoke-Rig $script:GuestGame 'sweep -700 562 120 1' | Out-Null
			Wait-GhostSweep
			Wait-State -What 'the plate is up' -Seconds 5 { ( Read-Rig $script:HostGame ).Props['jg_lift'].Moved -gt 60 }
			Test-Unharmed 'Lift' 'jg_lift' 8 10
			Invoke-Rig $script:GuestGame 'release attack1' | Out-Null
			# It may turn solid over their head and come down on them once more.
			Test-SolidAgain 'Lift' 'jg_lift' '-860 600' 4
		}

		Invoke-GhostCase 'Trap' {
			$cage = 'jg_cage', 'jg_cage_back', 'jg_cage_left', 'jg_cage_right'
			Set-GhostHost '-1100 0 1'
			Start-GhostGrab 'jg_cage' '-1100 -350 1' '-1100 -53 155'
			Start-GhostAttack $cage
			Invoke-Rig $script:GuestGame 'sweep -1100 -53 46 1' | Out-Null
			Wait-GhostSweep
			Wait-State -What 'the cage is round the host' -Seconds 5 { ( Read-Rig $script:HostGame ).Props['jg_cage'].Moved -gt 85 }
			# Frozen round them with a right click, as a trapper would.
			Invoke-Rig $script:GuestGame 'press attack2 0.2' | Out-Null
			Wait-State -What 'the cage is frozen' -Seconds 5 { ( Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jg_cage" ).GetComponent<Rigidbody>().MotionEnabled ? "no" : "yes";' ) -eq 'yes' }
			Invoke-Rig $script:GuestGame 'release attack1' | Out-Null
			$r = Read-Rig $script:HostGame
			Judge 'Trap' "the host is not moved or hurt (sideways $( $r.Side ), up $( $r.Up ), health $( $r.HealthBefore ), lowest $( $r.Health ))" ( $r.Side -le 8 -and $r.Up -le 8 -and $r.Health -ge $r.HealthBefore )
			$out = $true
			Invoke-Rig $script:HostGame 'walk - -900 0 1' | Out-Null
			try { Wait-State -What 'out' -Seconds 5 { ( Read-Rig $script:HostGame ).Gap -lt 12 } } catch { $out = $false }
			$r = Read-Rig $script:HostGame
			Judge 'Trap' "the host walks out of the cage (got $( $r.Side ) units away; the wall is 45 off)" $out
			if ( $out ) { Test-SolidAgain 'Trap' $cage '-900 0' 2 }
		}
	}
	finally {
		foreach ( $on in $rigged ) {
			try { Invoke-Rig $on 'end' | Out-Null } catch { Judge 'Clean up' "the rig is taken off: $_" $false }
		}
		try { Invoke-Script $script:HostGame 'SafeguardMenu.Request( "clear", Guid.Empty, Guid.Empty, "", 0 ); return "";' | Out-Null } catch { Judge 'Clean up' "the guest is a stranger again: $_" $false }
		Say "TIME | Ghosting in all | $( [int]$whole.Elapsed.TotalSeconds ) s"
	}
}
