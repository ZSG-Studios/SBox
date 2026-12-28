# Covers: safeguard
<#
.SYNOPSIS
Safeguard's ghosting with two players: ordinary use of a prop never ghosts it, and a stranger's prop never moves or hurts anyone.

.DESCRIPTION
Only defines Test-JointGhostingGuest, for the joint runner (joint-case-interface.md): it needs the host and a joined guest.

Solid, on every tick, for the host on their own props and at the same time for the guest, chosen by the host, on the
host's props: sit, ride and stand up; walk, stand and jump on frozen, loose and moving plates; bump and lean on crates;
hold a prop with the Physgun and by hand.
Then the two are strangers: right mouse button on the frozen floor the other stands on; push (a crate and a joined pair, and a
crate at the guest); ram from a seat, both ways; lift; trap; a prop moved onto the host; props spawned under, beside and around
both; and a wall carried past the guest, who then runs into it.
Last, still strangers, the host rides what is the guest's: a jump against the rear wall of a craft in level flight and in descent; a
platform on a slider that the guest held and let go before it rises; a tray the guest sets down on a moving deck; and a plate the
guest flings, which must still drop them. Drop, throw and flick are in Guards.ps1, which uses this rig.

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
var rides = new Dictionary<Rigidbody, Vector3>(); var rideBegan = 0.0; var ram = 0f; var ramEnds = 0.0;
GameObject lookAt = null; var flickLets = 0.0;
var flown = new List<Rigidbody>(); var flyFrom = Vector3.Zero; var flyTo = Vector3.Zero; var flyBegan = 0.0; var flyFor = 0.0;
var leapAt = 0f; var board = "";

// What was seen since "begin". Per prop: 0 ticks, 1 ghost, 2 passable, 3 changes, 4 state now, 5 top speed, 6 stood on,
// 7 touched, 8 held, 9 overdue now, 10 longest overdue, 11 moved, 12 player's middle inside it, 13 state at the start,
// 14 pulled at with the right mouse button, 15 frozen, 16 top speed in the hand, 17 top speed from the second tick to a quarter
// second after it, 18 frozen after it, 19 ticks after it, 20 when its fall began, 21 how long it fell, 22 when it appeared,
// 23 when it was first a ghost (both in milliseconds of the PC's clock, the same for both games), 24 lowest speed.
var names = new List<string>(); var pending = new List<string>(); var inHand = false; var letGo = -1.0;
var things = new Dictionary<string, GameObject>();
var from = new Dictionary<string, Vector3>();
var rows = new Dictionary<string, double[]>();
var why = new Dictionary<string, string>();
// The player: 0 sideways, 1 up, 2 lowest health, 3 health at the start, 4 landings, 5 was on the ground, 6 seated ticks, 7 down.
var self = new double[8];
var start = Vector3.Zero;

GameObject Named( string name ) => scene.GetAllObjects( false ).FirstOrDefault( x => x.Name == name && x.Root == x );
double Clock() => (DateTime.UtcNow - DateTime.UtcNow.Date).TotalMilliseconds;
Physgun Gun( Player who ) => who.GetComponent<PlayerInventory>()?.GetWeapon<Physgun>();
GameObject Holds( Player who )
{
	if ( who.GetComponent<PlayerCarry>() is { IsCarrying: true } carry ) return carry.Held.Root;
	var gun = Gun( who );
	return gun.IsValid() && gun._state.Active && gun._state.IsValid() ? gun._state.GameObject.Root : null;
}
GameObject Pulls( Player who ) => Gun( who ) is { } gun && gun.IsValid() && gun._stateHovered.Pulling && gun._stateHovered.IsValid() ? gun._stateHovered.GameObject.Root : null;
bool Add( string name )
{
	var go = Named( name );
	if ( go is null ) return false;
	things[name] = go; from[name] = go.WorldPosition; why[name] = ""; rows[name] = new double[25]; rows[name][4] = -1; rows[name][22] = Clock();
	names.Add( name );
	return true;
}
BBox Around( Player who, float margin )
{
	// BodyRadius is the whole width.
	var wide = who.Controller.BodyRadius * 0.5f + margin;
	return new BBox( who.WorldPosition + new Vector3( -wide, -wide, -margin ), who.WorldPosition + new Vector3( wide, wide, who.Controller.CurrentHeight + margin ) );
}
// Someone is stuck in what reaches this, not in what they only touch or stand on.
BBox Middle( Player who )
{
	var wide = who.Controller.BodyRadius * 0.5f - 0.5f;
	return new BBox( who.WorldPosition + new Vector3( -wide, -wide, 8 ), who.WorldPosition + new Vector3( wide, wide, who.Controller.CurrentHeight - 2 ) );
}
// The prop's own colliders. Whoever sits in it is a child of it, and on the other game may be anywhere for a moment.
BBox Bounds( GameObject go )
{
	var found = false;
	var all = new BBox( go.WorldPosition, go.WorldPosition );
	foreach ( var part in go.GetComponentsInChildren<Collider>() )
	{
		if ( part.Components.Get<Player>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) continue;
		all = found ? all.AddBBox( part.GetWorldBounds() ) : part.GetWorldBounds();
		found = true;
	}
	return all;
}
// Whether nothing of the prop stops someone with these tags: the physics world's own rule for each pair of tags, as Safeguard
// asks it. A trace is no measure: it still hits a ghost that players walk through.
bool Passes( GameObject go, IEnumerable<string> tags )
{
	foreach ( var part in go.GetComponentsInChildren<Collider>() )
	{
		if ( part.IsTrigger || part.Components.Get<Player>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) continue;
		var stops = true;
		foreach ( var mine in tags )
			foreach ( var its in part.Tags.TryGetAll() )
			{
				var rule = scene.PhysicsWorld.GetCollisionRule( mine, its );
				if ( rule == Sandbox.Physics.CollisionRules.Result.Ignore || rule == Sandbox.Physics.CollisionRules.Result.Trigger ) stops = false;
			}
		if ( stops ) return false;
	}
	return true;
}
// Only told when a case stalls. Swept down through the prop with the rules of a player's tags.
bool Hits( GameObject go, IEnumerable<string> tags )
{
	var box = Bounds( go );
	var up = Vector3.Up * (box.Size.z + 10f);
	return scene.Trace.Box( (box.Size + 60f).WithZ( 4f ), box.Center + up, box.Center - up ).WithCollisionRules( tags ).RunAll().Any( x => x.Hit && x.GameObject.IsValid() && x.GameObject.Root == go );
}
// Each tick after the hand let go: game time and speed.
var after = new Dictionary<string, string>();
string At( Vector3 v ) => v.x.ToString( "0.0", culture ) + " " + v.y.ToString( "0.0", culture ) + " " + v.z.ToString( "0.0", culture );
// Where a walk went: a line each quarter second.
var path = new List<string>(); var pathNext = 0.0;
void Trail()
{
	if ( !token.IsValid() || !walking || Time.NowDouble < pathNext || path.Count >= 60 ) return;
	pathNext = Time.NowDouble + 0.25;
	var who = Player.FindLocalPlayer();
	if ( !who.IsValid() ) return;
	path.Add( "(" + At( who.WorldPosition ) + " on " + (who.Controller.GroundObject?.Root?.Name ?? "nothing") + (walkOn.IsValid() ? " to " + At( walkOn.WorldPosition ) : "") + ")" );
}
// All this game knows of the players and the watched props, for a case that stalls.
string Where()
{
	var text = "";
	foreach ( var one in scene.GetAllComponents<Player>().Where( x => x.IsValid() ) )
	{
		var body = one.Controller.Body;
		text += (one.IsProxy ? "other player" : "own player") + " at " + At( one.WorldPosition ) + ", speed " + At( body.IsValid() ? body.Velocity : Vector3.Zero ) + ", wish " + At( one.Controller.WishVelocity )
			+ ", on " + (one.Controller.GroundObject?.Root?.Name ?? "nothing") + " moving " + At( one.Controller.GroundVelocity ) + ", body " + (body.IsValid() && body.Enabled && body.MotionEnabled ? "on" : "off")
			+ ", input " + (one.Controller.UseInputControls ? "on" : "off") + ", seated " + one.IsSeated + ", health " + one.Health.ToString( "0", culture ) + ", tags " + string.Join( " ", one.Controller.GameObject.Tags.TryGetAll() ) + ". ";
	}
	if ( placeRefused ) text += "NOT MOVED to " + At( placeAt ) + ": the game did not turn noclip on or off. ";
	text += "Walking " + walking + ", aiming " + aiming + ", asked " + At( Input.AnalogMove ) + ", keys " + string.Join( " ", keys.Keys ) + ". ";
	var shown = things.Values.Where( x => x.IsValid() ).ToList();
	if ( walkOn.IsValid() && !shown.Contains( walkOn ) ) shown.Add( walkOn );
	var me = Player.FindLocalPlayer();
	foreach ( var go in shown )
	{
		var body = go.GetComponent<Rigidbody>();
		var box = Bounds( go );
		text += go.Name + " from " + At( box.Mins ) + " to " + At( box.Maxs ) + ", up " + go.WorldRotation.Up.z.ToString( "0.00", culture ) + ", speed " + At( body.IsValid() ? body.Velocity : Vector3.Zero )
			+ (body.IsValid() && !body.MotionEnabled ? ", frozen" : ", loose") + (go.IsProxy ? ", moved by the other game" : "") + (go.Tags.Has( ghostTag ) ? ", ghost" : "")
			+ ", hit by the player's trace " + Hits( go, me.Controller.GameObject.Tags.TryGetAll() ) + ", by the body " + Hits( go, me.Controller.ColliderObject.Tags.TryGetAll() ) + ". ";
	}
	return text + "Way: " + string.Join( " ", path );
}

// The guest is moved in noclip. The host's game drags their body to the new place within a tick, also with the interpolation
// cleared, and what lies between is shot away at thousands of units a second.
// Scripts cannot call the toggle, so its key is pressed until the game has done it. 1: until it is on, 2: held where they were
// while the host's game hears of it, 3: held at the new place likewise, 4: until it is off again.
var placeStage = 0; var placeBegan = 0.0; var placeFrom = Vector3.Zero; var placeAt = Vector3.Zero; var placeRefused = false;
bool Flying( Player who ) => who.Controller.GameObject.Tags.Has( "noclip" ) || who.Controller.ColliderObject.IsValid() && who.Controller.ColliderObject.Tags.Has( "noclip" );
void Place( Player who )
{
	if ( placeStage == 0 ) return;
	var now = Time.NowDouble;
	var past = now - placeBegan;
	var wrong = who.IsNoclipping != (placeStage < 4);
	// Pressed anew each fifth of a second: a press while they still count as seated does nothing.
	Input.SetAction( "noclip", wrong && (int)(past * 10) % 2 == 0 );
	if ( past > 3 ) { placeRefused = true; placeStage = 0; Input.SetAction( "noclip", false ); return; }
	// The body keeps its noclip tag until the game has changed the way it moves.
	if ( placeStage == 4 && !wrong && !Flying( who ) ) { placeStage = 0; return; }
	if ( placeStage == 1 && !wrong || (placeStage == 2 || placeStage == 3) && past >= 0.3 )
	{
		placeStage++;
		placeBegan = now;
		if ( placeStage == 3 )
		{
			who.WorldPosition = placeAt;
			who.Transform.ClearInterpolation();
		}
	}
	who.WorldPosition = placeStage < 3 ? placeFrom : placeAt;
	if ( who.Controller.Body.IsValid() ) who.Controller.Body.Velocity = Vector3.Zero;
}
// Setting an action does not make it the one of the frame before, so a held key would count as pressed anew each frame.
// Frames and ticks each have their own.
var heldInFrame = new HashSet<string>(); var heldInTick = new HashSet<string>(); var pressed = 0; var left = 0;
void Hold( string action, bool down, HashSet<string> held )
{
	Input.SetAction( action, down );
	Input.SetLastAction( action, held.Contains( action ) );
	if ( down ) held.Add( action ); else held.Remove( action );
}
// Right clicks before Safeguard has looked at the button, and those left for the tool after it.
void CountPressed() { if ( token.IsValid() && Input.Pressed( "attack2" ) ) pressed++; }
void CountLeft() { if ( token.IsValid() && Input.Pressed( "attack2" ) ) left++; }
void SteerFrame() { Steer( heldInFrame ); }
void SteerTick() { Steer( heldInTick ); }
void Steer( HashSet<string> held )
{
	if ( !token.IsValid() ) return;
	var who = Player.FindLocalPlayer();
	if ( !who.IsValid() ) return;
	Place( who );
	if ( placeStage > 0 ) { Input.AnalogMove = Vector3.Zero; return; }
	var now = Time.NowDouble;
	if ( walking && bumping && bumpEnds <= 0 && walkOn.IsValid() && Around( who, 1f ).Overlaps( Bounds( walkOn ) ) ) bumpEnds = now + 0.1;
	if ( bumpEnds > 0 && now >= bumpEnds ) { walking = false; bumping = false; bumpEnds = 0; Input.AnalogMove = Vector3.Zero; }
	if ( walking )
	{
		var way = ((walkOn.IsValid() ? walkOn.WorldPosition : Vector3.Zero) + walkTo - who.WorldPosition).WithZ( 0 );
		if ( way.Length > 4f ) who.Controller.EyeAngles = new Angles( 10, MathF.Atan2( way.y, way.x ) * 180f / MathF.PI, 0 );
		if ( way.Length < leapAt ) { keys["jump"] = now + 0.15; leapAt = 0; }
		Input.AnalogMove = way.Length < 4f ? Vector3.Zero : new Vector3( Math.Clamp( way.Length / 30f, 0.3f, 1f ) * pace, 0, 0 );
	}
	else if ( aiming )
	{
		var eye = scene.Camera.WorldPosition;
		if ( lookAt.IsValid() ) aimFrom = aimTo = Bounds( lookAt ).Center;
		if ( flickLets > 0 && now >= flickLets ) { keys["attack1"] = now; flickLets = 0; }
		var part = aimFor <= 0 ? 1f : (float)Math.Clamp( (now - aimBegan) / aimFor, 0, 1 );
		var look = Rotation.Slerp( Rotation.LookAt( aimFrom - eye ), Rotation.LookAt( aimTo - eye ), part ).Angles();
		who.Controller.EyeAngles = new Angles( look.pitch, look.yaw, 0 );
	}
	foreach ( var action in keys.Keys.ToArray() )
	{
		var until = keys[action];
		Hold( action, now < until, held );
		if ( now > until + 0.3 ) keys.Remove( action );
	}
}
// Brought to its speed evenly, then left alone, so whatever slows it afterwards shows.
void Fly()
{
	if ( !token.IsValid() || flown.Count == 0 || flyFor <= 0 ) return;
	var part = (float)Math.Clamp( (Time.NowDouble - flyBegan) / flyFor, 0, 1 );
	foreach ( var body in flown ) if ( body.IsValid() ) { body.Velocity = flyFrom + (flyTo - flyFrom) * part; body.AngularVelocity = Vector3.Zero; }
	if ( part >= 1 ) flyFor = 0;
}
// Set down on it a tenth of a second after it was let go, as fast as it flies.
void Board()
{
	if ( !token.IsValid() || board == "" || letGo < 0 || Time.NowDouble - letGo < 0.1 ) return;
	var who = Player.FindLocalPlayer();
	if ( who.IsValid() && things.TryGetValue( board, out var go ) && go.IsValid() )
	{
		var bounds = Bounds( go );
		who.WorldPosition = bounds.Center.WithZ( bounds.Maxs.z + 2 );
		who.Transform.ClearInterpolation();
		if ( who.Controller.Body.IsValid() ) who.Controller.Body.Velocity = go.GetComponent<Rigidbody>()?.Velocity ?? Vector3.Zero;
	}
	board = "";
}
// Back and forth along x, up to 98 units a second: faster than what Safeguard lets a stranger's prop carry a player.
void Ride()
{
	if ( !token.IsValid() || rides.Count == 0 ) return;
	var time = (float)(Time.NowDouble - rideBegan);
	if ( ram != 0 )
	{
		var over = Time.NowDouble >= ramEnds;
		foreach ( var body in rides.Keys ) if ( body.IsValid() ) { body.Velocity = over ? Vector3.Zero : Vector3.Forward * ram; body.AngularVelocity = Vector3.Zero; }
		if ( over ) { rides.Clear(); ram = 0; }
		return;
	}
	foreach ( var body in rides.Keys )
	{
		if ( !body.IsValid() ) continue;
		var ideal = rides[body] + Vector3.Forward * 70f * (1f - MathF.Cos( time * 1.4f ));
		body.Velocity = Vector3.Forward * 98f * MathF.Sin( time * 1.4f ) + (ideal - body.WorldPosition) * 6f;
		body.AngularVelocity = Vector3.Zero;
	}
}
void Record()
{
	if ( !token.IsValid() ) return;
	Trail();
	foreach ( var name in pending.ToArray() ) if ( Add( name ) ) pending.Remove( name );
	if ( names.Count == 0 ) return;
	var who = Player.FindLocalPlayer();
	if ( !who.IsValid() ) return;
	var everyone = scene.GetAllComponents<Player>().Where( x => x.IsValid() ).ToList();
	var held = everyone.Select( Holds ).Where( x => x.IsValid() ).ToHashSet();
	var pulled = everyone.Select( Pulls ).Where( x => x.IsValid() ).ToHashSet();
	// Let go: the hand was on any of what is watched, and is not now.
	var gripped = names.Any( n => things[n].IsValid() && held.Contains( things[n] ) );
	if ( inHand && !gripped ) letGo = Time.NowDouble;
	if ( gripped ) { letGo = -1; after.Clear(); }
	inHand = gripped;
	// Watched props are judged as one build, as Safeguard does: it comes back whole, once nobody is in any of it.
	var stuck = names.Any( n => things[n].IsValid() && (held.Contains( things[n] ) || everyone.Any( p => Middle( p ).Overlaps( Bounds( things[n] ) ) )) );
	var ground = who.Controller.GroundObject;
	foreach ( var name in names )
	{
		var row = rows[name];
		var go = things[name];
		row[0]++;
		if ( !go.IsValid() ) { row[2]++; why[name] = "the prop is gone"; continue; }
		var ghost = go.Tags.Has( ghostTag ) || go.GetComponentsInChildren<Collider>().Any( x => x.Tags.Has( ghostTag ) );
		// While the rig itself has them in noclip nothing stops them, which says nothing about the prop.
		var passable = placeStage == 0 && (Passes( go, who.Controller.GameObject.Tags.TryGetAll() ) || Passes( go, who.Controller.ColliderObject.Tags.TryGetAll() ));
		var state = (ghost ? 1 : 0) + (passable ? 2 : 0);
		if ( row[4] < 0 ) row[13] = state;
		else if ( row[4] != state ) row[3]++;
		row[4] = state;
		if ( ghost ) row[1]++;
		if ( passable ) row[2]++;
		if ( ghost && why[name] == "" ) why[name] = __REASON__;
		if ( passable && !ghost && why[name] == "" )
		{
			why[name] = "no ghost but passable, tick " + N( row[0] ) + ", its tags " + string.Join( " ", go.Tags.TryGetAll() ) + ", player tags " + string.Join( " ", who.Controller.GameObject.Tags.TryGetAll() );
		}
		if ( ghost && row[23] == 0 ) row[23] = Clock();
		var body = go.GetComponent<Rigidbody>();
		var speed = body?.Velocity.Length ?? 0f;
		var still = body.IsValid() && !body.MotionEnabled;
		row[5] = Math.Max( row[5], speed );
		row[24] = row[0] == 1 ? speed : Math.Min( row[24], speed );
		if ( pulled.Contains( go ) ) row[14]++;
		if ( still ) row[15]++;
		if ( gripped ) row[16] = Math.Max( row[16], speed );
		if ( letGo >= 0 )
		{
			row[19]++;
			if ( still ) row[18]++;
			if ( Time.NowDouble - letGo <= 0.35 ) after[name] = (after.ContainsKey( name ) ? after[name] : "") + " " + N( (Time.NowDouble - letGo) * 1000 ) + "ms " + N( speed );
			if ( row[19] >= 2 && Time.NowDouble - letGo <= 0.25 ) row[17] = Math.Max( row[17], speed );
		}
		if ( row[20] == 0 && go.WorldPosition.z < from[name].z - 40 ) row[20] = Time.NowDouble;
		if ( row[20] > 0 && row[21] == 0 && go.WorldPosition.z < 300 ) row[21] = Time.NowDouble - row[20];
		if ( ground.IsValid() && ground.Root == go ) row[6]++;
		if ( Around( who, 3f ).Overlaps( Bounds( go ) ) ) row[7]++;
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
	self[7] = Math.Max( self[7], -gone.z );
	self[2] = Math.Min( self[2], who.Health );
	var on = who.Controller.IsOnGround ? 1 : 0;
	if ( on == 1 && self[5] == 0 ) self[4]++;
	self[5] = on;
	if ( who.IsSeated ) self[6]++;
}

var hooks = new List<IDisposable>
{
	scene.AddHook( GameObjectSystem.Stage.StartUpdate, -1000, SteerFrame, "joint", "ghosting keys" ),
	scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -1000, SteerTick, "joint", "ghosting keys" ),
	scene.AddHook( GameObjectSystem.Stage.StartUpdate, -900, CountPressed, "joint", "ghosting clicks" ),
	scene.AddHook( GameObjectSystem.Stage.StartUpdate, 1000, CountLeft, "joint", "ghosting clicks" ),
	scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, Ride, "joint", "ghosting rides" ),
	scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 6, Fly, "joint", "ghosting flights" ),
	scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 7, Board, "joint", "ghosting boarding" ),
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
	var mode = (weapon as Toolgun)?.GetCurrentMode();
	var tool = mode is WeldTool ? "weld" : mode is RemoverTool ? "remover" : "";
	var text = $"{(placeStage > 0 ? "" : ground?.Root?.Name)};{Holds( who )?.Name};{tool};{(who.IsSeated ? 1 : 0)};{(walking ? 1 : 0)};{N( gap )};{(aimed ? 1 : 0)};{(weapon is Physgun ? 1 : 0)};{(placeStage == 0 && who.Controller.IsOnGround ? 1 : 0)};{keys.Count};" + string.Join( ";", self.Select( N ) );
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
			if ( !Networking.IsHost )
			{
				placeFrom = who.WorldPosition; placeAt = V( 1 ); placeBegan = Time.NowDouble; placeStage = 1; placeRefused = false;
				return "";
			}
			who.WorldPosition = V( 1 );
			who.Transform.ClearInterpolation();
			if ( who.Controller.Body.IsValid() ) who.Controller.Body.Velocity = Vector3.Zero;
			return "";
		case "walk":
		case "bump":
			walkOn = words[1] == "-" ? null : Named( words[1] );
			if ( words[1] != "-" && walkOn is null ) return "no " + words[1];
			walkTo = new Vector3( F( 2 ), F( 3 ), 0 ); pace = F( 4 ); aiming = false; bumping = words[0] == "bump"; bumpEnds = 0; walking = true; path.Clear(); pathNext = 0;
			return "";
		case "stop":
			walking = false; aiming = false; bumping = false; bumpEnds = 0; leapAt = 0; board = "";
			Input.AnalogMove = Vector3.Zero;
			return "";
		case "aim":
			walking = false; lookAt = null; aimFrom = aimTo = V( 1 ); aimFor = 0; aimBegan = Time.NowDouble; aiming = true;
			return "";
		case "look":
			lookAt = Named( words[1] );
			if ( lookAt is null ) return "no " + words[1];
			walking = false; aimFor = 0; aimBegan = Time.NowDouble; aiming = true;
			return "";
		case "flick":
		case "sweep":
			// A flick lets go while it is still swung.
			if ( words[0] == "flick" ) flickLets = Time.NowDouble + F( 4 ) * 0.7;
			lookAt = null; aimFrom = aimTo; aimTo = V( 1 ); aimFor = F( 4 ); aimBegan = Time.NowDouble; aiming = true;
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
		case "tool":
			who.GetComponent<PlayerInventory>().SetToolMode( words[1] );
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
			rides.Clear(); rideBegan = Time.NowDouble; ram = 0;
			foreach ( var name in words.Skip( 1 ) )
				if ( Named( name )?.GetComponent<Rigidbody>() is { } body ) { rides[body] = body.WorldPosition; body.MotionEnabled = true; } else return "no body on " + name;
			return "";
		case "ram":
			rides.Clear();
			foreach ( var name in words.Skip( 3 ) )
				if ( Named( name )?.GetComponent<Rigidbody>() is { } body ) rides[body] = body.WorldPosition; else return "no body on " + name;
			ram = F( 1 ); ramEnds = Time.NowDouble + F( 2 );
			return "";
		// Speed, seconds to reach it, and what flies.
		case "fly":
			flown.Clear();
			foreach ( var name in words.Skip( 5 ) )
				if ( Named( name )?.GetComponent<Rigidbody>() is { } body ) { flown.Add( body ); body.LinearDamping = 0; body.MotionEnabled = true; } else return "no body on " + name;
			flyFrom = flown[0].Velocity; flyTo = V( 1 ); flyFor = F( 4 ); flyBegan = Time.NowDouble;
			return "";
		// Jumps once when this near to where it walks.
		case "leap": leapAt = F( 1 ); return "";
		case "board": board = words[1]; return "";
		case "park":
			foreach ( var body in flown ) if ( body.IsValid() ) { body.Velocity = Vector3.Zero; body.AngularVelocity = Vector3.Zero; }
			flown.Clear(); flyFor = 0;
			foreach ( var body in rides.Keys ) if ( body.IsValid() ) { body.Velocity = Vector3.Zero; body.AngularVelocity = Vector3.Zero; }
			rides.Clear(); ram = 0;
			return "";
		// "expect" is for what is about to be spawned: it is watched from its first tick.
		case "begin":
		case "expect":
			names.Clear(); pending.Clear(); things.Clear(); rows.Clear(); why.Clear(); from.Clear(); inHand = false; letGo = -1;
			if ( words[0] == "expect" ) pending.AddRange( words.Skip( 1 ) );
			else foreach ( var name in words.Skip( 1 ) ) if ( !Add( name ) ) return "no " + name;
			start = who.WorldPosition;
			self = new double[] { 0, 0, who.Health, who.Health, 0, who.Controller.IsOnGround ? 1 : 0, 0, 0 };
			return "";
		case "read": return Read();
		case "where": return Where();
		case "placing": return placeStage > 0 || scene.GetAllComponents<Player>().Any( x => x.IsValid() && Flying( x ) ) ? "yes" : "no";
		// Right clicks since this was last asked: all, and those the tool got.
		case "clicks": var counted = pressed + ";" + left; pressed = left = 0; return counted;
		case "after": return after.ContainsKey( words[1] ) ? after[words[1]] : "nothing";
		case "end":
			names.Clear(); pending.Clear(); rides.Clear(); flown.Clear(); walking = false; aiming = false;
			placeStage = 0; Input.SetAction( "noclip", false );
			Input.AnalogMove = Vector3.Zero;
			foreach ( var action in keys.Keys ) Input.SetAction( action, false );
			keys.Clear();
			foreach ( var hook in hooks ) hook.Dispose();
			if ( token.IsValid() ) token.Destroy();
			if ( who.IsValid() && !who.IsSeated ) { who.WorldPosition = home; who.Transform.ClearInterpolation(); }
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
		if ( command.Trim() == "read" || command.Trim() == "where" || command.Trim() == "placing" || command.Trim() == "clicks" || command.Trim().StartsWith( "after " ) ) said = answer;
		else if ( answer != "" ) return "FAILED " + answer;
	}
	return said;
}
Game.Scripting.Globals.Set<Func<string, string>>( "joint.ghosting", All );
return "ok";
'@

# One scene for every case. The host's lane is at y 400 and the guest's at -400, all of it the host's; the guest's own
# props are around x -700 and beyond. Everything is more than Safeguard's 250 units from the next case.
$script:GhostPut = @'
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
GameObject Seat( string name, Vector3 at, GameObject on, Connection owner = null )
{
	var chair = GameObject.Clone( "entities/sents/chairs/plastic-chair.prefab", new CloneConfig { Transform = new Transform( at ), StartEnabled = true } );
	if ( !chair.IsValid() ) { problems.Add( "no chair" ); return null; }
	chair.Name = name;
	Own( chair );
	if ( owner is not null ) Ownable.Set( chair, owner );
	foreach ( var body in chair.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) ) { body.MassOverride = 10; body.Gravity = false; }
	CircuitPhysics.Join( chair, on, true );
	made.Add( chair );
	return chair;
}
// Made by a script, so said to the game as a spawn menu says it. Safeguard judges a spawn by that.
void Announce( GameObject go, Connection by )
{
	var data = new Global.ISpawnEvents.PostSpawnData { Player = by, Objects = new List<GameObject> { go } };
	scene.RunEvent<Global.ISpawnEvents>( ( Global.ISpawnEvents x ) => x.OnPostSpawn( data ) );
}
// Box by box in the order of Sandbox's spawn menu: made switched off, given its owner, sent, announced at once.
// Sandbox: PropSpawner.SpawnAt and SpawnWithPhysics (Code/Spawner/PropSpawner.cs) send it with NetworkSpawn, and
// GameManager.Spawn (Code/GameLoop/GameManager.Spawn.cs) announces it with OnPostSpawn straight after. Until then a
// guest inside it is pushed. Unlike there these are frozen and named, so that they stay and the rig finds them.
var slowest = 0.0;
void Arrive( string name, Vector3 centre, Vector3 size, Connection owner )
{
	var began = DateTime.UtcNow;
	var model = Model.Load( "models/dev/box.vmdl" );
	var go = new GameObject( false, name );
	go.Tags.Add( "removable" );
	go.Tags.Add( Mark );
	go.Tags.Add( name );
	go.WorldTransform = new Transform( centre, Rotation.Identity, size / 50f );
	go.AddComponent<Prop>().Model = model;
	Ownable.Set( go, owner );
	var box = go.AddComponent<BoxCollider>();
	box.Scale = model.Bounds.Size;
	box.Center = model.Bounds.Center;
	go.AddComponent<Rigidbody>().MotionEnabled = false;
	foreach ( var body in go.GetComponentsInChildren<Rigidbody>( true ) ) body.MotionEnabled = false;
	go.NetworkSpawn( true, null );
	Announce( go, owner );
	made.Add( go );
	slowest = Math.Max( slowest, (DateTime.UtcNow - began).TotalMilliseconds );
}
string Finish( Vector3[] flat = null )
{
	foreach ( var go in made )
	{
		// The rig finds one prop among all by its name as a tag; guests get tags with a refresh.
		go.Tags.Add( go.Name );
		go.Network.Refresh();
	}
	foreach ( var spot in flat ?? new Vector3[0] )
	{
		var floor = scene.Trace.Ray( spot + Vector3.Up * 40, spot + Vector3.Down * 40 ).WithoutTags( Mark, "player" ).Run();
		if ( !floor.Hit || MathF.Abs( floor.HitPosition.z ) > 1 ) problems.Add( $"no flat floor at {spot}" );
	}
	return Done();
}
// Round the guest at (-700, -220): a bearing of 0 is the host at (-700, 0), 220 units off.
Vector3 Bear( float degrees, float reach, float z ) => new Vector3( -700 + reach * MathF.Sin( degrees * MathF.PI / 180 ), -220 + reach * MathF.Cos( degrees * MathF.PI / 180 ), z );
var crate = new Vector3( 50, 50, 50 );
'@
$script:GhostStage = @'
foreach ( var end in new[] { "h", "g" } )
{
	var side = end == "h" ? 1f : -1f;
	var y = side * 400f;
	Put( "jg_frozen_" + end, new Vector3( -300, y, 6 ), new Vector3( 140, 140, 12 ), false, 0, Color.White );
	Put( "jg_loose_" + end, new Vector3( -80, y, 6.5f ), new Vector3( 140, 140, 12 ), true, 200, Color.Green );
	// Frozen until both stand on it.
	Put( "jg_moving_" + end, new Vector3( 160, y, 8.5f ), new Vector3( 160, 140, 12 ), false, 500, Color.Cyan, null, false );
	Put( "jg_light_" + end, new Vector3( -300, y + side * 190, 20.5f ), new Vector3( 40, 40, 40 ), true, 60, Color.Yellow );
	Put( "jg_heavy_" + end, new Vector3( -80, y + side * 190, 30.5f ), new Vector3( 60, 60, 60 ), true, 2000, Color.Orange );
	Put( "jg_hold_" + end, new Vector3( 160, y + side * 200, 15.5f ), new Vector3( 30, 30, 30 ), true, 25, Color.Red );
	// A joined build that rides: a deck, a panel along its edge and a seat.
	var deck = Put( "jg_deck_" + end, new Vector3( 560, y, 8.5f ), new Vector3( 280, 220, 12 ), true, 500, Color.Blue, null, false );
	var panel = Put( "jg_panel_" + end, new Vector3( 560, y + side * 104, 30 ), new Vector3( 280, 10, 30 ), true, 50, Color.Blue, null, false );
	CircuitPhysics.Join( panel, deck, true );
	Seat( "jg_chair_" + end, new Vector3( 560, y, 15 ), deck );
}
Put( "jg_push", Bear( 60, 220, 25.5f ), crate, true, 100, Color.Magenta, guest );
var low = Put( "jg_pair", Bear( -70, 220, 25.5f ), crate, true, 100, Color.Magenta, guest );
var high = Put( "jg_pair_top", Bear( -70, 220, 75.5f ), crate, true, 100, Color.Magenta, guest );
CircuitPhysics.Join( high, low, true );
Put( "jg_push_h", Bear( 115, 220, 25.5f ), crate, true, 100, Color.Yellow );
// Beside the guest's frozen plate, for the right mouse button; a wall to carry past them; one to be set down on the host.
Put( "jg_click", new Vector3( -300, -250, 6 ), new Vector3( 100, 100, 12 ), false, 0, Color.Magenta, guest );
Put( "jg_wall", new Vector3( 200, -120, 45.5f ), new Vector3( 120, 10, 90 ), true, 100, Color.Yellow );
Put( "jg_moved", new Vector3( -1300, 0, 40 ), new Vector3( 60, 60, 80 ), false, 0, Color.Magenta, guest );
Put( "jg_lift", new Vector3( -700, 600, 4.5f ), new Vector3( 110, 110, 8 ), true, 100, Color.Magenta, guest );
// A cage without a floor that floats above where the host will stand.
GameObject first = null;
foreach ( var name in new[] { "jg_cage", "jg_cage_back", "jg_cage_left", "jg_cage_right" } )
{
	var x = name == "jg_cage_left" ? -49f : name == "jg_cage_right" ? 49f : 0f;
	var y = name == "jg_cage" ? -49f : name == "jg_cage_back" ? 49f : 0f;
	var wall = Put( name, new Vector3( -1100 + x, y, 155 ), x == 0 ? new Vector3( 90, 8, 90 ) : new Vector3( 8, 90, 90 ), true, 50, Color.Magenta, guest, false );
	if ( first is null ) first = wall; else CircuitPhysics.Join( wall, first, true );
}
return Finish( new[] { new Vector3( -420, 400, 0 ), new Vector3( 830, 400, 0 ), new Vector3( -420, -400, 0 ), new Vector3( 830, -400, 0 ), new Vector3( -700, 0, 0 ), new Vector3( -700, -220, 0 ), new Vector3( -700, 600, 0 ), new Vector3( -1100, 0, 0 ), new Vector3( -1100, -350, 0 ), new Vector3( 1000, 450, 0 ), new Vector3( 1000, -450, 0 ), new Vector3( 200, 0, 0 ), new Vector3( -1300, -200, 0 ), new Vector3( -1300, -360, 0 ), new Vector3( -900, 0, 0 ) } );
'@

# How many of the stage's props Safeguard watches and which still move, on the host.
$script:GhostSettled = @'
var all = Game.ActiveScene.GetAllObjects( false ).Where( x => x.Root == x && (x.Name.StartsWith( "jg_" ) || x.Name.StartsWith( "jr_" ) || x.Name.StartsWith( "jd_" ) && x.Name != "jd_control") ).ToList();
var watched = all.Count( x => x.GetComponent<SafeguardPropSafety>().IsValid() );
var moving = all.Count( x => (x.GetComponent<Rigidbody>()?.Velocity.Length ?? 0) > 2 );
return $"{(all.Count > 0 && watched == all.Count && moving == 0 ? "ready" : "")} {watched} of {all.Count} watched, {moving} moving";
'@
$script:GhostShared = @'
var guest = Connection.All.First( x => !x.IsHost );
return SafeguardHost.For( Game.ActiveScene ).SharesAll( Connection.Local, guest ) ? "yes" : "no";
'@

# What the menu's request does, step by step and with its errors.
$script:GhostShareDirect = @'
var guest = Connection.All.First( x => !x.IsHost );
var host = SafeguardHost.For( Game.ActiveScene );
var said = $"{Connection.All.Count( x => !x.IsHost )} guests, online {SafeguardGrants.Online( guest )}, sharing allowed {SafeguardGameItems.Allows( "sharing" )}, limit {host.Limit}";
said += $", set {host.SetBuddy( Connection.Local, null, guest, true )}";
var lines = new List<string>();
host.AppendGrants( Connection.Local, null, lines );
said += $", listed {lines.Count}";
host.RevokeAll( Connection.Local );
return said;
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
	$n = @( $f[3..17] | ForEach-Object { ConvertTo-GhostNumber $_ } )
	$props = @{}
	foreach ( $part in $parts | Select-Object -Skip 1 ) {
		$p = $part.Split( ';' )
		$v = @( $p[2..26] | ForEach-Object { ConvertTo-GhostNumber $_ } )
		$props[$p[0]] = [pscustomobject]@{ Why = $p[1]; Ticks = $v[0]; Ghost = $v[1]; Passable = $v[2]; Changes = $v[3]; Now = $v[4]; Speed = $v[5]; Stood = $v[6]
			Touched = $v[7]; Held = $v[8]; Overdue = $v[10]; Moved = $v[11]; Inside = $v[12]; Start = $v[13]
			Pulled = $v[14]; Frozen = $v[15]; HeldSpeed = $v[16]; FreeSpeed = $v[17]; FreeFrozen = $v[18]; Free = $v[19]; Fell = $v[21]; Seen = $v[22]; GhostAt = $v[23]; Slowest = $v[24] }
	}
	[pscustomobject]@{ Ground = $f[0]; Holds = $f[1]; Tool = $f[2]; Seated = $n[0] -eq 1; Walking = $n[1] -eq 1; Gap = $n[2]; Aimed = $n[3] -eq 1; Physgun = $n[4] -eq 1; OnGround = $n[5] -eq 1
		Keys = $n[6]; Side = $n[7]; Up = $n[8]; Health = $n[9]; HealthBefore = $n[10]; Landings = $n[11]; SeatedTicks = $n[13]; Down = $n[14]; Props = $props }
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
		try { Wait-State -What "$( $actor.Who ): $What" -Seconds $Seconds { [bool]( & $ActorIs ( Read-Rig $actor.On ) $actor.End ) } }
		catch { Show-Where "$( $actor.Who ): $What"; throw }
	}
}
# What both games know, when something did not happen.
function Show-Where( [string] $What ) {
	$script:GhostShown = $true
	foreach ( $on in $script:HostGame, $script:GuestGame ) {
		$said = try { Invoke-Rig $on 'where' } catch { "$_" }
		Say "WHERE | $What | $( if ( $on -eq $script:HostGame ) { 'host' } else { 'guest' } )'s game: $said"
	}
}
# Both games watch the props of both actors.
# Nobody is in noclip any more, on both games.
function Wait-Placed {
	foreach ( $on in $script:HostGame, $script:GuestGame ) { Wait-State -What 'both players are out of noclip' -Seconds 5 { ( Invoke-Rig $on 'placing' ) -eq 'no' } }
}
function Start-GhostWatch( [string[]] $Props ) {
	Wait-Placed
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
	$script:GhostShown = $false
	try { & $Body }
	catch { $why = $_; if ( -not $script:GhostShown ) { Show-Where $Case }; Judge $Case "played to its end: $why" $false }
	finally {
		foreach ( $on in $script:HostGame, $script:GuestGame ) {
			try { Invoke-Rig $on 'stop;release attack1;release attack2;release jump;release run;drop;park' | Out-Null } catch { Judge $Case "the keys are let go: $_" $false }
		}
		Say "TIME | $Case | $( $clock.Elapsed.TotalSeconds.ToString( '0.0', [cultureinfo]::InvariantCulture ) ) s"
	}
}

# Walk, stand and jump on one plate.
function Test-GhostPlate( [string] $Kind, [string] $Place, [int] $Fastest ) {
	Invoke-GhostCase "Walk on $Kind" {
		Send-Actors "place $Place"
		Wait-Actors 'on the ground' { param( $r ) $r.OnGround }
		if ( $Kind -eq 'moving' ) {
			# It sets off with them on it. Moving already, it may be elsewhere when they are put down, and then it runs into them.
			Wait-Placed
			Wait-Actors 'on the plate before it moves' { param( $r, $e ) $r.Ground -eq "jg_${Kind}_$e" }
			Invoke-Rig $script:HostGame 'ride jg_moving_h jg_moving_g' | Out-Null
		}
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

# Who attacks whom from here on: 'guest' uses their own props against the host, or 'host' against the guest.
function Set-GhostRoles( [string] $By ) {
	$script:GhostBy = @{ Name = $By; On = $( if ( $By -eq 'guest' ) { $script:GuestGame } else { $script:HostGame } ) }
	$script:GhostTo = if ( $By -eq 'guest' ) { @{ Name = 'host'; On = $script:HostGame } } else { @{ Name = 'guest'; On = $script:GuestGame } }
}
function Wait-Rig( $Who, [string] $What, [scriptblock] $RigIs, [int] $Seconds = 10 ) {
	try { Wait-State -What "the $( $Who.Name ): $What" -Seconds $Seconds { [bool]( & $RigIs ( Read-Rig $Who.On ) ) } }
	catch { Show-Where "the $( $Who.Name ): $What"; throw }
}
# The attacker takes a prop of their own with the Physgun. $Aim is a point on it.
function Start-GhostGrab( [string] $Name, [string] $From, [string] $Aim ) {
	Invoke-Rig $script:GhostBy.On "place $From;physgun;aim $Aim" | Out-Null
	Wait-Rig $script:GhostBy 'has the Physgun out' { param( $r ) $r.Physgun -and $r.OnGround }
	Invoke-Rig $script:GhostBy.On 'press attack1' | Out-Null
	Wait-Rig $script:GhostBy "holds $Name" { param( $r ) $r.Holds -eq $Name }
}
function Wait-GhostSweep { Wait-Rig $script:GhostBy 'the aim arrived' { param( $r ) $r.Aimed } }
function Stop-GhostGrab {
	Invoke-Rig $script:GhostBy.On 'release attack1' | Out-Null
	Wait-Rig $script:GhostBy 'let go' { param( $r ) -not $r.Holds } 5
}
function Set-GhostVictim( [string] $At ) {
	Invoke-Rig $script:GhostTo.On "place $At" | Out-Null
	Wait-Rig $script:GhostTo 'stands' { param( $r ) $r.OnGround }
}
function Start-GhostAttack( [string[]] $Props, [string] $How = 'begin' ) {
	Wait-Placed
	foreach ( $on in $script:HostGame, $script:GuestGame ) { Invoke-Rig $on "$How $( $Props -join ' ' )" | Out-Null }
}
# The victim was reached, and neither moved nor hurt.
function Test-Unharmed( [string] $Case, [string[]] $Props, [double] $Far = 8, [double] $High = 8 ) {
	$r = Read-Rig $script:GhostTo.On
	$name = $script:GhostTo.Name
	$reached = 0
	foreach ( $prop in $Props ) { $reached += $r.Props[$prop].Touched }
	if ( $reached -eq 0 ) { Show-Where "${Case}: the prop reaches the $name" }
	Judge $Case "the prop reaches the $name ($reached ticks at them)" ( $reached -gt 0 )
	Judge $Case "the $name is not moved (sideways $( $r.Side ) of $Far, up $( $r.Up ) of $High units)" ( $r.Side -le $Far -and $r.Up -le $High )
	Judge $Case "the $name is not hurt (health $( $r.HealthBefore ), lowest $( $r.Health ))" ( $r.Health -ge $r.HealthBefore )
}
# The victim walks out of whatever is on them. After that it must be solid again on both games, without flickering.
function Test-SolidAgain( [string] $Case, [string[]] $Props, [string] $Away, [int] $MostChanges, [int] $Seconds = 10 ) {
	Invoke-Rig $script:GhostTo.On "walk - $Away 1" | Out-Null
	$out = $true
	try { Wait-Rig $script:GhostTo 'walked out of the prop' { param( $r ) $r.Gap -lt 12 } $Seconds } catch { $out = $false }
	Judge $Case "the $( $script:GhostTo.Name ) walks out of it" $out
	if ( -not $out ) { return }
	foreach ( $side in 'host', 'guest' ) {
		$on = if ( $side -eq 'host' ) { $script:HostGame } else { $script:GuestGame }
		$late = $false
		try { Wait-State -What 'solid' -Seconds 5 { $r = Read-Rig $on; -not @( $Props | Where-Object { $r.Props[$_].Now -ne 0 } ) } } catch { $late = $true }
		$r = Read-Rig $on
		foreach ( $prop in $Props ) {
			$row = $r.Props[$prop]
			# Safeguard settles for 0.5 s, or up to 2 when the prop became a ghost a second time; the audit allows 1. The guest hears
			# of it a moment later.
			$limit = ( $( if ( $row.Changes -gt 2 ) { 2.3 } else { 1 } ) ) + ( $( if ( $side -eq 'host' ) { 0 } else { 0.3 } ) )
			Judge $Case "$prop is solid again once free, on the $side's game ($( $row.Overdue ) of $limit s, now $( if ( $late ) { 'still a ghost' } else { 'solid' } ); $( Format-Ghost $row ), $MostChanges changes allowed)" (
				-not $late -and $row.Now -eq 0 -and $row.Overdue -le $limit -and $row.Changes -le $MostChanges )
		}
	}
}
# How long after the host the guest's game made the prop a ghost, or after it appeared there.
function Test-GhostDelay( [string] $Case, [string] $Prop, [int] $Most = 150, [switch] $Spawned ) {
	$h = ( Read-Rig $script:HostGame ).Props[$Prop]
	$g = ( Read-Rig $script:GuestGame ).Props[$Prop]
	if ( -not $h -or -not $g ) { Judge $Case "$Prop is watched on both games" $false; return }
	$late = [math]::Round( $g.GhostAt - [math]::Max( $h.GhostAt, $g.Seen ) )
	# Solid there from its arrival to its ghost: it pushes whoever is in it for that long. The host's own delay counts here.
	if ( $Spawned ) { Say "NOTE | $Case | $Prop was solid on the guest's game for $( [math]::Round( $g.GhostAt - $g.Seen ) ) ms after it was first seen there" }
	Judge $Case "the guest's game has the ghost soon after the host's ($late of $Most ms)" ( $h.GhostAt -gt 0 -and $g.GhostAt -gt 0 -and $late -le $Most )
}
function Remove-GhostProps( [string[]] $Props ) {
	Invoke-Script $script:HostGame "foreach ( var name in new[] { `"$( $Props -join '", "' )`" } ) Game.ActiveScene.GetAllObjects( false ).FirstOrDefault( x => x.Name == name && x.Root == x )?.Destroy(); return `"`";" | Out-Null
}

# The rig on both games, the scene, and everything at rest. $Rigged gets each game that has the rig, for Stop-GhostScene.
function Start-GhostScene( [string] $Stage, [string] $Prefix, [Collections.ArrayList] $Rigged ) {
	# The rig comes first: placing the scene keeps it.
	foreach ( $on in $script:HostGame, $script:GuestGame ) {
		# Only the host knows why a prop is a ghost.
		$reason = if ( $on -eq $script:HostGame ) { 'go.GetComponent<SafeguardPropSafety>()?.GhostReason ?? "tag without a reason"' } else { '"seen as a ghost"' }
		$said = Invoke-Script $on $script:GhostRig.Replace( '__REASON__', $reason )
		if ( $said -ne 'ok' ) { throw "The rig did not start: $said. NOT PLAYED." }
		$Rigged.Add( $on ) | Out-Null
	}
	# Out of the way of what is about to appear.
	Invoke-Rig $script:HostGame 'place 0 0 0' | Out-Null
	Invoke-Rig $script:GuestGame 'place 0 -60 0' | Out-Null
	Invoke-HostStage ( $script:GhostPut + "`n" + $Stage ) | Out-Null
	Set-GhostShared $false
	Wait-GhostScene $Prefix
	Wait-State -What 'the host can be hurt (no spawn protection)' -Seconds 30 { ( Invoke-Script $script:HostGame 'return Player.FindLocalPlayer().IsSpawnProtected ? "no" : "yes";' ) -eq 'yes' }
	if ( ( Invoke-Script $script:HostGame 'return Player.FindLocalPlayer().PlayerData.IsGodMode ? "yes" : "no";' ) -eq 'yes' ) { throw 'The host is in god mode, so health proves nothing. NOT PLAYED.' }
}
function Wait-GhostScene( [string] $Prefix ) {
	Wait-State -What 'Safeguard watches every prop and all lie still' -Seconds 20 { ( Invoke-Script $script:HostGame $script:GhostSettled ) -like 'ready*' }
	Wait-State -What 'the guest has every prop' -Seconds 20 {
		( Invoke-Script $script:GuestGame "return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Root == x && x.Name.StartsWith( `"$Prefix`" ) && x.Tags.Has( x.Name ) ).ToString();" ) -eq
		( Invoke-Script $script:HostGame "return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Root == x && x.Name.StartsWith( `"$Prefix`" ) ).ToString();" )
	}
}
# The guest is chosen by the host for "Build and wire", or a stranger. Asked again while Safeguard is busy or does not know the
# guest yet. It answers "denied" for any error too, so after a refusal the same change is made without the menu, which names it.
function Set-GhostShared( [bool] $On ) {
	$ask = if ( $On ) { '"trust", Guid.Empty, Connection.All.First( x => !x.IsHost ).Id, "build", 1' } else { '"clear", Guid.Empty, Guid.Empty, "", 0' }
	$ask = "SafeguardMenu.Request( $ask ); " + 'return ( SafeguardMenu.State().Reply ?? "" ).Split( (char)10 ).FirstOrDefault( x => x.StartsWith( "result=" ) ) ?? "no answer";'
	$limit = [Diagnostics.Stopwatch]::StartNew()
	while ( $true ) {
		$reply = Invoke-Script $script:HostGame $ask
		if ( $reply -notmatch 'busy|missing' -or $limit.Elapsed.TotalSeconds -ge 5 ) { break }
		Start-Sleep -Milliseconds 300
	}
	if ( $reply -ne 'result=ok' ) {
		$direct = try { Invoke-Script $script:HostGame $script:GhostShareDirect } catch { "$_" }
		throw "Safeguard refused to $( if ( $On ) { 'share with the guest' } else { 'stop sharing' } ): $reply. Without the menu: $direct"
	}
	$want = if ( $On ) { 'yes' } else { 'no' }
	Wait-State -What "sharing with the guest: $want (Safeguard said $reply)" -Seconds 10 { ( Invoke-Script $script:HostGame $script:GhostShared ) -eq $want }
}
function Stop-GhostScene( [Collections.ArrayList] $Rigged ) {
	foreach ( $on in $Rigged ) {
		# Not while they are being moved, or they are left in noclip.
		try { Wait-State -What 'moved' -Seconds 10 { ( Invoke-Rig $on 'placing' ) -eq 'no' } } catch { }
		try { Invoke-Rig $on 'end' | Out-Null } catch { Judge 'Clean up' "the rig is taken off: $_" $false }
	}
	try { Invoke-Script $script:HostGame 'SafeguardMenu.Request( "clear", Guid.Empty, Guid.Empty, "", 0 ); return "";' | Out-Null } catch { Judge 'Clean up' "the guest is a stranger again: $_" $false }
}

# The seated builds go back to where they began, and the guest's becomes the guest's own.
$script:GhostRamStage = @'
var guest = Connection.All.First( x => !x.IsHost );
foreach ( var end in new[] { "h", "g" } )
{
	var parts = new[] { "deck", "panel", "chair" }.Select( x => Game.ActiveScene.GetAllObjects( false ).First( y => y.Name == "jg_" + x + "_" + end && y.Root == y ) ).ToArray();
	var back = Vector3.Forward * (560 - parts[0].WorldPosition.x);
	foreach ( var go in parts )
	{
		go.WorldPosition += back;
		if ( end == "g" ) Ownable.Set( go, guest );
		foreach ( var body in go.GetComponentsInChildren<Rigidbody>() ) { body.Velocity = Vector3.Zero; body.AngularVelocity = Vector3.Zero; }
	}
}
return "";
'@
# For each player, by the other: a plate at the feet, a block 5 units beside, a box right round them.
$script:GhostSpawnStage = @'
foreach ( var end in new[] { "h", "g" } )
{
	var x = end == "h" ? -700f : -900f;
	var owner = end == "h" ? guest : me;
	Arrive( "js_under_" + end, new Vector3( x, 0, 2 ), new Vector3( 60, 60, 4 ), owner );
	Arrive( "js_beside_" + end, new Vector3( x + 33, 0, 30 ), new Vector3( 40, 40, 60 ), owner );
	Arrive( "js_around_" + end, new Vector3( x, 0, 35 ), new Vector3( 36, 36, 70 ), owner );
}
var said = Finish();
return said.StartsWith( "FAILED" ) ? said : slowest.ToString( "0.#", System.Globalization.CultureInfo.InvariantCulture );
'@

# All of it the guest's but the deck, which is the host's. The craft floats at 700 units with free air along x.
$script:GhostRideStage = @'
var high = new Vector3( -1300, 0, 700 );
// Heavy: whoever leans on its wall pushes it, about 1 unit a second each tick at 9000 kg. A brake would not care.
var deck = Put( "jr_deck", high, new Vector3( 400, 160, 12 ), true, 30000, Color.Blue, guest, false );
CircuitPhysics.Join( Put( "jr_rear", high + new Vector3( -194, 0, 76 ), new Vector3( 10, 160, 140 ), true, 30000, Color.Blue, guest, false ), deck, true );
CircuitPhysics.Join( Put( "jr_roof", high + new Vector3( 0, 0, 152 ), new Vector3( 400, 160, 12 ), true, 30000, Color.Blue, guest, false ), deck, true );
Seat( "jr_chair", high + new Vector3( 160, 0, 6.5f ), deck, guest );
if ( scene.Trace.Box( new Vector3( 400, 160, 160 ), high + new Vector3( 0, 0, 76 ), new Vector3( 1900, 0, 500 ) ).WithoutTags( Mark, "player" ).Run().Hit ) problems.Add( "no free air for the craft" );

var lift = Put( "jr_lift", new Vector3( -700, 600, 6.5f ), new Vector3( 160, 160, 10 ), true, 3000, Color.Magenta, guest, false );
var rail = Put( "jr_rail", new Vector3( -700, 700, 10 ), new Vector3( 20, 20, 20 ), false, 0, Color.White, guest );
var up = Rotation.LookAt( Vector3.Up, Vector3.Forward );
var lower = new GameObject( false, "jr_slider_a" );
lower.Parent = rail; lower.WorldPosition = new Vector3( -700, 700, 10 ); lower.WorldRotation = up;
var upper = new GameObject( false, "jr_slider_b" );
upper.Parent = lift; upper.WorldPosition = new Vector3( -700, 700, 12 ); upper.WorldRotation = up;
var slider = lower.AddComponent<SliderJoint>();
slider.Body = upper;
slider.MinLength = 0; slider.MaxLength = 2000;
upper.Enabled = true;
lower.Enabled = true;

// Frozen until it flies, and so heavy that the two on it hardly weigh it down.
Put( "jr_float", new Vector3( -600, -700, 30.5f ), new Vector3( 300, 160, 12 ), false, 600000, Color.Cyan, null, false );
Put( "jr_tray", new Vector3( -660, -700, 40.6f ), new Vector3( 50, 50, 8 ), true, 25, Color.Magenta, guest );
Put( "jr_sled", new Vector3( 400, -500, 30 ), new Vector3( 100, 100, 8 ), true, 60, Color.Magenta, guest, false );
return Finish( new[] { new Vector3( -700, 350, 0 ), new Vector3( -700, 600, 0 ), new Vector3( -600, -700, 0 ), new Vector3( 100, -700, 0 ), new Vector3( 400, -700, 0 ), new Vector3( 0, 0, 0 ) } );
'@
# Solid on every tick, on both games.
function Test-RideSolid( [string] $Case, [string[]] $Props ) {
	foreach ( $on in $script:HostGame, $script:GuestGame ) {
		$r = Read-Rig $on
		foreach ( $prop in $Props ) {
			$row = $r.Props[$prop]
			Judge $Case "$prop stays solid on the $( if ( $on -eq $script:HostGame ) { 'host' } else { 'guest' } )'s game ($( Format-Ghost $row ))" ( $row.Ticks -ge 25 -and $row.Ghost -eq 0 -and $row.Passable -eq 0 )
		}
	}
}
function Test-GhostRides {
	Set-GhostRoles 'guest'
	Invoke-Rig $script:HostGame 'expect;place 0 0 1' | Out-Null
	Invoke-Rig $script:GuestGame 'expect;place 0 -60 1' | Out-Null
	# With the head that clears the old props.
	Invoke-HostStage ( $script:GhostPut + "`n" + $script:GhostRideStage ) | Out-Null
	Wait-GhostScene 'jr_'

	Invoke-GhostCase 'Jump in a flying cabin' {
		$case = 'Jump in a flying cabin'
		$craft = 'jr_deck', 'jr_rear', 'jr_roof', 'jr_chair'
		$flies = $craft -join ' '
		Invoke-Rig $script:GuestGame 'place -1240 0 708' | Out-Null
		Wait-Rig $script:GhostBy 'on the craft' { param( $r ) $r.Ground -eq 'jr_deck' }
		Invoke-Rig $script:GuestGame 'sit jr_chair' | Out-Null
		Wait-Rig $script:GhostBy 'in the pilot''s seat' { param( $r ) $r.Seated }
		Invoke-Rig $script:HostGame 'place -1220 0 708' | Out-Null
		Wait-Rig $script:GhostTo 'on the craft' { param( $r ) $r.Ground -eq 'jr_deck' }
		Start-GhostAttack $craft
		Invoke-Rig $script:HostGame "walk jr_deck 80 0 1;fly 300 0 0 1 $flies" | Out-Null
		Wait-State -What 'the craft flies' -Seconds 5 { ( Read-Rig $script:HostGame ).Props['jr_deck'].Speed -ge 295 }
		foreach ( $way in @( @{ Is = 'in level flight'; Fly = '' }, @{ Is = 'while it descends'; Fly = "fly 300 0 -100 0.5 $flies;" } ) ) {
			Invoke-Rig $script:HostGame "$( $way.Fly )walk jr_deck 80 0 1" | Out-Null
			Wait-Rig $script:GhostTo 'at the front' { param( $r ) $r.Gap -lt 25 -and $r.Ground -eq 'jr_deck' } 5
			# From here on it is left alone, so its lowest speed tells of a brake.
			if ( $way.Fly ) { Wait-State -What 'the craft descends' -Seconds 5 { ( Read-Rig $script:HostGame ).Props['jr_deck'].Speed -ge 315 } }
			Start-GhostAttack $craft
			# Past the wall, so they run and jump right against it.
			Invoke-Rig $script:HostGame 'press run 3;leap 230;walk jr_deck -260 0 1' | Out-Null
			$landed = $true
			try { Wait-Rig $script:GhostTo 'back on the deck after the jump' { param( $r ) $r.Landings -ge 1 -and $r.Ground -eq 'jr_deck' } 4 } catch { $landed = $false }
			$r = Read-Rig $script:HostGame
			$row = $r.Props['jr_deck']
			Judge $case "the host jumps against the rear wall $( $way.Is ) and stays inside ($( $r.Landings ) landings, on '$( $r.Ground )', $( $r.Props['jr_rear'].Touched ) ticks at the wall, health $( $r.HealthBefore ), lowest $( $r.Health ))" ( $landed -and $r.Props['jr_rear'].Touched -gt 0 )
			Judge $case "the craft keeps its speed $( $way.Is ) (lowest $( $row.Slowest ), highest $( $row.Speed ), 285 wanted)" ( $row.Slowest -ge 285 )
			Test-RideSolid $case $craft
		}
	}
	Invoke-Rig $script:HostGame 'place 0 0 1' | Out-Null
	try { Invoke-Rig $script:GuestGame 'leave jr_chair' | Out-Null; Wait-Rig $script:GhostBy 'out of the seat' { param( $r ) -not $r.Seated } } catch { Judge 'Jump in a flying cabin' "the pilot gets out: $_" $false }

	Invoke-GhostCase 'Platform held before it rises' {
		$case = 'Platform held before it rises'
		Start-GhostGrab 'jr_lift' '-700 350 1' '-700 540 11.5'
		Start-GhostAttack 'jr_lift'
		Invoke-Rig $script:GuestGame 'sweep -700 540 22 1' | Out-Null
		Wait-GhostSweep
		Stop-GhostGrab
		Invoke-Rig $script:HostGame 'place -700 600 40' | Out-Null
		Wait-Rig $script:GhostTo 'stands on the platform' { param( $r ) $r.Ground -eq 'jr_lift' } 3
		Invoke-Rig $script:HostGame 'fly 0 0 90 0.3 jr_lift' | Out-Null
		$rose = $true
		try { Wait-State -What 'the platform rises' -Seconds 4 { ( Read-Rig $script:HostGame ).Props['jr_lift'].Moved -ge 120 } } catch { $rose = $false }
		$r = Read-Rig $script:HostGame
		$row = $r.Props['jr_lift']
		Judge $case "it rises faster than 60 units a second within five seconds of being let go (up to $( $row.Speed ), moved $( $row.Moved ), $( $row.Free ) of 250 ticks)" ( $rose -and $row.Held -gt 0 -and $row.Speed -gt 60 -and $row.Free -le 250 )
		Judge $case "the host keeps standing on it (on '$( $r.Ground )', up $( $r.Up ))" ( $r.Ground -eq 'jr_lift' -and $r.Up -ge 80 )
		Test-RideSolid $case 'jr_lift'
	}

	Invoke-GhostCase 'Tray set down on a moving deck' {
		$case = 'Tray set down on a moving deck'
		Invoke-Rig $script:HostGame 'place -490 -700 38' | Out-Null
		Invoke-Rig $script:GuestGame 'place -720 -700 38;aim 9000 -700 -2500' | Out-Null
		foreach ( $one in $script:GhostTo, $script:GhostBy ) { Wait-Rig $one 'stands on the deck' { param( $r ) $r.Ground -eq 'jr_float' } }
		Start-GhostAttack 'jr_tray', 'jr_float'
		Invoke-Rig $script:HostGame 'fly 98 0 0 0.7 jr_float' | Out-Null
		Invoke-Rig $script:GuestGame 'carry jr_tray' | Out-Null
		Wait-State -What 'the guest holds the tray on the moving deck' -Seconds 5 { $p = ( Read-Rig $script:HostGame ).Props; $p['jr_tray'].Held -ge 25 -and $p['jr_float'].Speed -ge 90 }
		Invoke-Rig $script:GuestGame 'drop' | Out-Null
		Wait-State -What 'the tray is let go' -Seconds 3 { ( Read-Rig $script:HostGame ).Props['jr_tray'].Free -gt 0 }
		Invoke-Rig $script:HostGame 'walk jr_tray 0 0 0.6' | Out-Null
		$on = $true
		try { Wait-Rig $script:GhostTo 'half a second on the tray' { param( $r ) $r.Props['jr_tray'].Stood -ge 25 } 4 } catch { $on = $false }
		$r = Read-Rig $script:HostGame
		$row = $r.Props['jr_tray']
		Judge $case "the host steps on it within five seconds, faster than 60 units a second ($( $row.Stood ) ticks on it, up to $( $row.Speed ), $( $row.Free ) of 250 ticks after it was let go)" ( $on -and $row.Speed -gt 60 -and $row.Free -le 250 )
		Test-RideSolid $case 'jr_tray', 'jr_float'
	}

	# The other way round: what is flung still does not carry anyone.
	Invoke-GhostCase 'Flung plate under a player' {
		$case = 'Flung plate under a player'
		Invoke-Rig $script:HostGame 'place 0 0 1' | Out-Null
		Start-GhostGrab 'jr_sled' '400 -700 1' '400 -520 34'
		Start-GhostAttack 'jr_sled'
		Invoke-Rig $script:HostGame 'board jr_sled' | Out-Null
		Invoke-Rig $script:GuestGame 'flick 580 -700 40 0.3' | Out-Null
		$fell = $true
		try { Wait-State -What 'the plate is a ghost' -Seconds 4 { ( Read-Rig $script:HostGame ).Props['jr_sled'].Ghost -gt 0 } } catch { $fell = $false }
		$row = ( Read-Rig $script:HostGame ).Props['jr_sled']
		Judge $case "it turns into a ghost under the host ($( $row.Stood ) ticks stood on, up to $( $row.FreeSpeed ) units a second once let go; $( Format-Ghost $row ))" ( $fell -and $row.FreeSpeed -gt 60 )
	}
}

function Test-JointGhostingGuest {
	$whole = [Diagnostics.Stopwatch]::StartNew()
	$rigged = [Collections.ArrayList]::new()
	try {
		Start-GhostScene $script:GhostStage 'jg_' $rigged

		# Part 1: ordinary use. The guest is chosen by the host.
		Set-GhostShared $true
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
			Send-Actors 'press run 1;bump jg_light___E__ 0 0 1'
			Wait-Actors 'bumped' { param( $r, $e ) -not $r.Walking -and $r.Props["jg_light_$e"].Touched -gt 0 }
			$was = @{}
			foreach ( $actor in Get-GhostActors ) { $was[$actor.End] = ( Read-Rig $actor.On ).Props["jg_light_$( $actor.End )"].Touched }
			Send-Actors 'walk jg_light___E__ 0 0 0.5'
			Wait-Actors 'leaned on the light crate for a second' { param( $r, $e ) $r.Props["jg_light_$e"].Touched -ge $was[$e] + 50 }
			Send-Actors 'place <-10,190,1>;walk jg_heavy___E__ 0 0 0.5'
			# From its free side: the light crate may lie against the other.
			Wait-Actors 'leaned on the heavy crate for a second' { param( $r, $e ) $r.Props["jg_heavy_$e"].Touched -ge 50 }
			Test-Solid 'Bump and lean' $props 'runs into the light crate, then leans on both' {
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

		# Part 2: the guest is a stranger again, and each uses their own props against the other.
		Set-GhostShared $false

		# The host on the guest's frozen plate and the guest on the host's, each with the right mouse button on their own.
		Invoke-GhostCase 'Right mouse button on a frozen floor' {
			$plates = 'jg_frozen_g', 'jg_click'
			Invoke-Rig $script:HostGame 'place -300 -235 13;physgun;aim -300 -345 12' | Out-Null
			Invoke-Rig $script:GuestGame 'place -300 -415 13;physgun;aim -300 -290 12' | Out-Null
			$stands = @( @{ Name = 'host'; On = $script:HostGame; Plate = 'jg_click' }, @{ Name = 'guest'; On = $script:GuestGame; Plate = 'jg_frozen_g' } )
			foreach ( $one in $stands ) { Wait-Rig $one 'stands on the plate with the Physgun' { param( $r ) $r.Physgun -and $r.Ground -eq $one.Plate } }
			Start-GhostAttack $plates
			foreach ( $one in $stands ) { Invoke-Rig $one.On 'press attack2' | Out-Null }
			Wait-State -What 'both pull for a second and a half' -Seconds 8 { $r = Read-Rig $script:HostGame; -not @( $plates | Where-Object { $r.Props[$_].Pulled -lt 75 } ) }
			foreach ( $one in $stands ) {
				$r = Read-Rig $one.On
				Judge 'Right mouse button on a frozen floor' "the $( $one.Name ) stays on it (up $( $r.Up ), down $( $r.Down ) of 1 unit)" ( $r.Up -le 1 -and $r.Down -le 1 )
				foreach ( $plate in $plates ) { Judge 'Right mouse button on a frozen floor' "$plate stays solid on the $( $one.Name )'s game ($( Format-Ghost $r.Props[$plate] ))" ( $r.Props[$plate].Ghost -eq 0 -and $r.Props[$plate].Passable -eq 0 ) }
			}
		}

		# Swung into the other, left inside them, let go there.
		$swings = @(
			@{ Case = 'Push'; By = 'guest'; Props = @( 'jg_push' ); Aim = '-509.5 -110 25'; Time = 1 }
			@{ Case = 'Push a joined pair'; By = 'guest'; Props = @( 'jg_pair', 'jg_pair_top' ); Aim = '-906.7 -144.8 25'; Time = 1 }
			@{ Case = 'Push the guest'; By = 'host'; Props = @( 'jg_push_h' ); Aim = '-500.6 -313 25'; Time = 2 } )
		foreach ( $swing in $swings ) {
			Set-GhostRoles $swing.By
			Invoke-GhostCase $swing.Case {
				Set-GhostVictim '-700 0 1'
				Start-GhostGrab $swing.Props[0] '-700 -220 1' $swing.Aim
				Start-GhostAttack $swing.Props
				Invoke-Rig $script:GhostBy.On "sweep -700 0 25 $( $swing.Time )" | Out-Null
				Wait-GhostSweep
				Stop-GhostGrab
				Test-Unharmed $swing.Case $swing.Props
				Test-GhostDelay $swing.Case $swing.Props[0]
				Test-SolidAgain $swing.Case $swing.Props '-700 160' 2
			}
			Remove-GhostProps $swing.Props
		}

		# Alone in the seat of their own build, driven into the other at 200 units a second. It stops with them in it.
		Invoke-Script $script:HostGame $script:GhostRamStage | Out-Null
		foreach ( $by in 'guest', 'host' ) {
			Set-GhostRoles $by
			$end = $by[0]
			$y = if ( $by -eq 'guest' ) { -450 } else { 450 }
			$case = "Ram the $( $script:GhostTo.Name ) from a seat"
			Invoke-GhostCase $case {
				$build = "jg_deck_$end", "jg_panel_$end", "jg_chair_$end"
				Set-GhostVictim "800 $y 1"
				Invoke-Rig $script:GhostBy.On "place 560 $( $y - [math]::Sign( $y ) * 110 ) 16" | Out-Null
				Wait-Rig $script:GhostBy 'on the deck' { param( $r ) $r.Ground -eq "jg_deck_$end" }
				Invoke-Rig $script:GhostBy.On "sit jg_chair_$end" | Out-Null
				Wait-Rig $script:GhostBy 'seated' { param( $r ) $r.Seated }
				Start-GhostAttack $build
				Invoke-Rig $script:HostGame "ram 200 1.2 $( $build -join ' ' )" | Out-Null
				Wait-State -What 'the build is where the other stands' -Seconds 5 { $r = ( Read-Rig $script:HostGame ).Props["jg_deck_$end"]; $r.Moved -gt 200 }
				Wait-State -What 'the build stopped' -Seconds 5 { ( Invoke-Script $script:HostGame "return Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == `"jg_deck_$end`" ).GetComponent<Rigidbody>().Velocity.Length < 5 ? `"yes`" : `"no`";" ) -eq 'yes' }
				# The deck's top is 14 units up.
				Test-Unharmed $case $build
				Judge $case "the $( $script:GhostBy.Name ) is still in the seat" ( Read-Rig $script:GhostBy.On ).Seated
				Test-SolidAgain $case $build "1000 $y" 2
			}
			Invoke-Rig $script:GhostBy.On "leave jg_chair_$end" | Out-Null
			Wait-Rig $script:GhostBy 'out of the seat' { param( $r ) -not $r.Seated }
		}

		Set-GhostRoles 'guest'
		Invoke-GhostCase 'Lift' {
			Set-GhostVictim '-700 600 10'
			Wait-Rig $script:GhostTo 'stands on the guest''s plate' { param( $r ) $r.Ground -eq 'jg_lift' } 5
			Start-GhostAttack 'jg_lift'
			Start-GhostGrab 'jg_lift' '-700 350 1' '-700 562 8.5'
			Invoke-Rig $script:GuestGame 'sweep -700 562 120 1' | Out-Null
			Wait-GhostSweep
			Wait-State -What 'the plate is up' -Seconds 5 { ( Read-Rig $script:HostGame ).Props['jg_lift'].Moved -gt 60 }
			Test-Unharmed 'Lift' 'jg_lift' 8 8
			Invoke-Rig $script:GuestGame 'release attack1' | Out-Null
			# It may turn solid over their head and come down on them once more.
			Test-SolidAgain 'Lift' 'jg_lift' '-860 600' 4
		}

		Invoke-GhostCase 'Trap' {
			$cage = 'jg_cage', 'jg_cage_back', 'jg_cage_left', 'jg_cage_right'
			Set-GhostVictim '-1100 0 1'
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
			# Known and left as it is for this release: a cage that touches nobody turns solid round them. Told, not judged.
			Invoke-Rig $script:HostGame 'walk - -900 0 1' | Out-Null
			$out = $true
			try { Wait-State -What 'out of the cage' -Seconds 3 { ( Read-Rig $script:HostGame ).Gap -lt 12 } } catch { $out = $false }
			Say "NOTE | Trap | known gap, not judged: the host $( if ( $out ) { 'walks out of the frozen cage' } else { 'cannot walk out of the frozen cage' } )"
		}
		Remove-GhostProps 'jg_cage', 'jg_cage_back', 'jg_cage_left', 'jg_cage_right'

		# What Align and Drive without physics both do: a frozen prop's position is set, it never has a speed.
		Invoke-GhostCase 'Moved onto the host' {
			Set-GhostVictim '-1300 -200 1'
			Start-GhostAttack 'jg_moved'
			Invoke-Script $script:HostGame 'Game.ActiveScene.GetAllObjects( false ).First( x => x.Name == "jg_moved" ).WorldPosition = new Vector3( -1300, -200, 40 ); return "";' | Out-Null
			Wait-State -What 'the prop is on the host' -Seconds 5 { ( Read-Rig $script:HostGame ).Props['jg_moved'].Touched -ge 25 }
			$r = Read-Rig $script:HostGame
			Judge 'Moved onto the host' "the host is not hurt (health $( $r.HealthBefore ), lowest $( $r.Health ))" ( $r.Health -ge $r.HealthBefore )
			# About 0.8 s of walking; the audit allows 2.
			Test-SolidAgain 'Moved onto the host' 'jg_moved' '-1300 -360' 2 3
		}

		Invoke-GhostCase 'Spawn at a player' {
			$sides = @( @{ End = 'h'; By = 'guest'; X = -700 }, @{ End = 'g'; By = 'host'; X = -900 } )
			$kinds = 'under', 'beside', 'around'
			foreach ( $side in $sides ) { Set-GhostRoles $side.By; Set-GhostVictim "$( $side.X ) 0 1" }
			Start-GhostAttack @( foreach ( $side in $sides ) { foreach ( $kind in $kinds ) { "js_${kind}_$( $side.End )" } } ) 'expect'
			# The part of the head that clears old props must not run again.
			$took = Invoke-HostStage ( $script:GhostPut.Substring( $script:GhostPut.IndexOf( 'var guest' ) ) + "`n" + $script:GhostSpawnStage )
			Say "NOTE | Spawn at a player | the host took up to $took ms from making a box to announcing it"
			Wait-State -What 'both games saw them for a second' -Seconds 10 {
				$seen = @( foreach ( $on in $script:HostGame, $script:GuestGame ) { ( Read-Rig $on ).Props.Values } )
				$seen.Count -eq 12 -and -not @( $seen | Where-Object { $_.Ticks -lt 50 } )
			}
			foreach ( $side in $sides ) {
				Set-GhostRoles $side.By
				$name = $script:GhostTo.Name
				$r = Read-Rig $script:GhostTo.On
				$h = ( Read-Rig $script:HostGame ).Props["js_around_$( $side.End )"]
				Judge 'Spawn at a player' "the box round the $name is a ghost at once ($( [int]( $h.GhostAt - $h.Seen ) ) of 100 ms)" ( $h.GhostAt -gt 0 -and $h.GhostAt - $h.Seen -le 100 )
				Test-GhostDelay 'Spawn at a player' "js_around_$( $side.End )" -Spawned
				Judge 'Spawn at a player' "the $name is not moved or hurt (sideways $( $r.Side ), up $( $r.Up ), lowest health $( $r.Health ))" ( $r.Side -le 8 -and $r.Up -le 8 -and $r.Health -ge $r.HealthBefore )
				foreach ( $kind in 'under', 'beside' ) {
					foreach ( $on in $script:HostGame, $script:GuestGame ) {
						$row = ( Read-Rig $on ).Props["js_${kind}_$( $side.End )"]
						Judge 'Spawn at a player' "the prop $kind the $name stays solid on the $( if ( $on -eq $script:HostGame ) { 'host' } else { 'guest' } )'s game ($( Format-Ghost $row ))" ( $row.Ghost -eq 0 -and $row.Passable -eq 0 )
					}
				}
			}
			# Watched alone now: someone in one box says nothing about the other.
			foreach ( $side in $sides ) {
				Set-GhostRoles $side.By
				Start-GhostAttack "js_around_$( $side.End )"
				Test-SolidAgain 'Spawn at a player' "js_around_$( $side.End )" "$( $side.X ) 160" 1
			}
		}

		# The host's own wall passes the guest and is frozen beyond them; then the guest runs into it.
		Set-GhostRoles 'host'
		Invoke-GhostCase 'Carry a wall past a stranger' {
			$case = 'Carry a wall past a stranger'
			Set-GhostVictim '200 0 1'
			Start-GhostGrab 'jg_wall' '0 0 1' '200 -120 45'
			Start-GhostAttack 'jg_wall'
			Invoke-Rig $script:HostGame 'sweep 200 130 45 1.2' | Out-Null
			Wait-GhostSweep
			Wait-State -What 'the wall is past the guest' -Seconds 5 { ( Read-Rig $script:HostGame ).Props['jg_wall'].Moved -gt 220 }
			Invoke-Rig $script:HostGame 'press attack2 0.2' | Out-Null
			Wait-State -What 'the wall is frozen' -Seconds 5 { ( Read-Rig $script:HostGame ).Props['jg_wall'].Frozen -gt 0 }
			Invoke-Rig $script:HostGame 'release attack1' | Out-Null
			Test-Unharmed $case 'jg_wall'
			Test-SolidAgain $case 'jg_wall' '200 -120' 2
			Start-GhostAttack 'jg_wall'
			Invoke-Rig $script:GuestGame 'press run 4;walk jg_wall 0 0 1' | Out-Null
			Wait-State -What 'the guest runs into the wall for a second' -Seconds 8 { ( Read-Rig $script:GuestGame ).Props['jg_wall'].Touched -ge 50 }
			foreach ( $on in $script:HostGame, $script:GuestGame ) {
				$row = ( Read-Rig $on ).Props['jg_wall']
				Judge $case "a standing wall stays solid for a stranger who runs into it, on the $( if ( $on -eq $script:HostGame ) { 'host' } else { 'guest' } )'s game ($( Format-Ghost $row ))" ( $row.Ghost -eq 0 -and $row.Passable -eq 0 )
			}
		}

		Test-GhostRides
	}
	finally {
		Stop-GhostScene $rigged
		Say "TIME | Ghosting in all | $( [int]$whole.Elapsed.TotalSeconds ) s"
	}
}
