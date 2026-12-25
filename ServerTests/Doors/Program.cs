// Downtown garage buttons, the gun dealer hatch and door keypads. The real sources run on the doubles in Doubles.cs.
// Not covered: the engine's networking, physics and Buildkit's own keypad script. Those need the in-game run.
using System.Reflection;
using DarkRPNext;

var count = 0;
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }

return GuardedRunner.Run( () =>
{
	Garages();
	Hatch();
	Keypads();
	Console.WriteLine( $"Doors passed {count} checks" );
} );

// ---- Garage buttons ----

void Garages()
{
	var w = new Garage();
	Check( w.Overlay.Warned.Count == 0 && w.Buttons.Count == 9, "nine garage buttons are fitted" );
	Check( w.Buttons.All( b => b.Mode == ButtonMode.Hold && b.Pressed.Connections.Single().Input == "GarageButton" ), "each button is a hold button wired to its receiver" );
	Check( w.Buttons.All( b => b.GameObject.Flags.HasFlag( GameObjectFlags.NotSaved ) && !b.GetComponent<Rigidbody>().MotionEnabled ), "buttons are fixed in place and never saved" );
	Check( w.Doors.All( d => w.Overlay.TryGetGarageButton( d, out var b, out _ ) && b.Pressed.Connections[0].Target == d.GetComponent<DowntownGarageSignals>() ), "every garage finds its own button" );
	var moved = w.Button.GameObject.WorldPosition;
	w.Button.GameObject.WorldPosition += new Vector3( 1, 0, 0 );
	Check( !w.Overlay.TryGetGarageButton( w.Door, out _, out _ ), "a moved button is no longer the garage's" );
	w.Button.GameObject.WorldPosition = moved;
	w.Button.Pressed.Connections.Add( new() );
	Check( !w.Overlay.TryGetGarageButton( w.Door, out _, out _ ), "a rewired button is no longer the garage's" );
	w.Overlay.Remove();
	Check( w.Buttons.All( b => !b.GameObject.IsValid() ), "removing the overlay removes every button" );

	GameObject.SpawnFails = true;
	var broken = new Garage();
	GameObject.SpawnFails = false;
	Check( broken.Overlay.Warned.Count == 1 && broken.Scene.Objects.Where( o => o.GetComponent<ButtonEntity>() != null ).Count() == 0, "a failed spawn leaves no half set and warns once" );
	broken.Overlay.Install();
	Check( broken.Scene.Objects.All( o => o.GetComponent<ButtonEntity>() == null ), "a failed map is not retried every frame" );

	Press( "one press moves once", g => { g.Press( g.A ); g.Confirm( g.A ); g.Step(); g.Step(); return g.Door.Moves == 1; } );
	Press( "the press may arrive before the confirmation", g => { g.Press( g.A ); g.Step(); g.Confirm( g.A ); return g.Door.Moves == 1; } );
	Press( "somebody else's confirmation does not count", g => { g.Press( g.A ); g.Step(); g.Confirm( g.B ); g.Step(); return g.Door.Moves == 0; } );
	Press( "two people in one tick move it once", g => { g.Press( g.A ); g.Press( g.B ); g.Confirm( g.A ); g.Confirm( g.B ); g.Step(); return g.Door.Moves == 1; } );
	Press( "a holder who leaves does not jam it", g => { g.Use( g.A ); g.Door.Finish(); g.Leave( g.A ); g.Later(); g.Use( g.B ); return g.Door.Moves == 2; } );
	Press( "another person can press while it is held", g => { g.Use( g.A ); g.Door.Finish(); g.Later(); g.Use( g.B ); return g.Door.Moves == 2; } );
	Press( "holding alone never repeats", g => { g.Use( g.A ); g.Door.Finish(); for ( var i = 0; i < 50; i++ ) g.Step(); return g.Door.Moves == 1; } );
	Press( "a press while moving is ignored", g => { g.Use( g.A ); g.Use( g.B ); return g.Door.Moves == 1; } );
	Press( "release and press again works", g => { g.Use( g.A ); g.Let( g.A ); g.Door.Finish(); g.Later(); g.Use( g.A ); return g.Door.Moves == 2; } );
	Press( "outside the garage is refused", g => { g.A.GameObject.WorldPosition = g.Button.WorldPosition - g.Inward; g.Use( g.A ); return g.Door.Moves == 0; } );
	Press( "eyes outside the garage are refused", g => { g.A.EyeAt = g.Button.WorldPosition - g.Inward; g.Use( g.A ); return g.Door.Moves == 0; } );
	Press( "a body outside the garage is refused", g => { g.A.EyeAt = g.Button.WorldPosition + g.Inward; g.A.GameObject.WorldPosition = g.Button.WorldPosition - g.Inward; g.Use( g.A ); return g.Door.Moves == 0; } );
	Press( "not aiming at the button is refused", g => { g.A.Aim = null; g.Use( g.A ); return g.Door.Moves == 0; } );
	Press( "a locked garage refuses a stranger with a reason and opens for the owner", g =>
	{
		g.Door.Owner = g.A.Network.Owner; g.Door.IsLocked = true;
		g.Use( g.B );
		var refused = g.Door.Moves == 0 && g.Door.Revision == 2 && GameManager.Refusals.SequenceEqual( [(g.B.Network.Owner, DrnDoorRefusal.Locked)] );
		g.Let( g.B ); g.Later();
		g.Use( g.A ); return refused && g.Door.Moves == 1 && GameManager.Refusals.Count == 1;
	} );
	Press( "a job door refusal says so", g =>
	{
		DrnJobDoors.Allow = false; g.Use( g.A ); DrnJobDoors.Allow = true;
		return g.Door.Moves == 0 && GameManager.Refusals.SequenceEqual( [(g.A.Network.Owner, DrnDoorRefusal.JobOnly)] );
	} );
	Press( "an unverified press gets no reason", g =>
	{
		g.Door.IsLocked = true; g.A.Aim = null; g.Use( g.A );
		return g.Door.Moves == 0 && GameManager.Refusals.Count == 0;
	} );
	Press( "a fitted keypad leaves the inside button working", g => { g.Door.GameObject.AddComponent<CircuitDevice>(); g.Use( g.B ); return g.Door.Moves == 1; } );

	void Press( string label, Func<Garage, bool> run ) { GameManager.Refusals.Clear(); Check( run( new Garage() ), label ); }
}

// ---- Gun dealer hatch ----

void Hatch()
{
	var w = new HatchWorld();
	var hatch = w.Hatch;
	Check( hatch != null && w.System.Owns( hatch.GameObject ), "the hatch is fitted and owned by its system" );
	var barrier = hatch.GameObject.GetComponent<BoxCollider>();
	var side = barrier.Center;
	w.Use();
	Check( hatch.Revision == 2 && barrier.Center != side, "a press moves the barrier to the other side" );
	var interlock = w.Scene.Objects.Single( o => o.Name == "Transfer interlock" );
	Check( interlock.Enabled && interlock.GetComponent<BoxCollider>().Center == side, "the old side stays blocked while the new one closes" );
	w.Use();
	Check( hatch.Revision == 2, "a press during a transfer is refused" );
	w.Finish();
	Check( !interlock.Enabled, "the old side opens when the transfer ends" );
	w.Use();
	Check( hatch.Revision == 3, "it transfers back" );
	w.Finish();

	w.Scene.Trace.Solid = _ => true;
	w.Use();
	Check( hatch.Revision == 3, "a blocked destination refuses the transfer" );
	w.Scene.Trace.Solid = _ => false;
	w.Later();
	w.Pawn.Aim = null;
	w.Use();
	Check( hatch.Revision == 3, "a press from someone not aiming at it is refused" );
	w.Pawn.Aim = hatch.GameObject;
	w.Request( 2 );
	Check( hatch.Revision == 3, "a stale request is refused" );
	w.Request( 3 );
	Check( hatch.Revision == 4, "the current request is accepted" );

	var map = w.Overlay.bound;
	w.Overlay.bound = null;
	w.System.Tick();
	Check( !hatch.GameObject.IsValid(), "leaving the map removes the hatch" );
	w.Scene.Trace.Solid = _ => true;
	w.Overlay.bound = map;
	w.System.Tick();
	Check( w.Hatch == null, "no hatch is fitted into an occupied mouth" );
	w.Scene.Trace.Solid = _ => false;
	RealTime.NowDouble += 3;
	w.System.Tick();
	Check( w.Hatch != null, "the hatch is fitted once the mouth is clear" );
	var again = w.Hatch;
	map.Unload();
	Check( !again.GameObject.IsValid(), "unloading the map removes the hatch" );
}

// ---- Door keypads ----

void Keypads()
{
	var w = new Keypad();
	Check( !w.Ask( w.Guest, "install", false ), "only the owner may fit a keypad" );
	Check( !w.Ask( w.CoOwner, "install", false ), "a co-owner may not fit a keypad" );
	Check( !w.Ask( w.Owner, "install", true ), "a commit cannot adopt a title" );
	Check( w.Ask( w.Owner, "install", false ), "the owner's first install check adopts the current title" );
	Check( w.Ask( w.Owner, "install", false ), "the owner may fit on a closed unlocked door" );
	Check( !w.Ask( w.Owner, "install", true ), "a second install is not committed by the door" );
	w.Door.IsLocked = true;
	Check( !w.Ask( w.Owner, "install", false ), "no fitting on a locked door" );
	w.Door.IsLocked = false;
	Check( !w.Ask( w.Owner, "lock", true ), "no lock without hardware" );

	w.Fit();
	Check( !w.Ask( w.Guest, "lock", true ) && !w.Door.IsLocked, "a guest cannot lock it" );
	Check( w.Ask( w.CoOwner, "lock", true ) && w.Door.IsLocked, "a co-owner can lock it" );
	Check( !w.Ask( w.Guest, "use", false ) && !w.Ask( w.Guest, "open", true ) && w.Door.Moves == 0, "a locked door does not open for a guest" );
	Check( !w.Ask( w.Guest, "unlock", true ) && w.Door.IsLocked, "a guest cannot unlock it directly" );
	Check( w.Ask( w.Guest, "pin", true ) && !w.Door.IsLocked, "a correct PIN unlocks it for anyone" );
	Check( !w.Ask( w.Guest, "pin", true ), "a PIN does nothing on an unlocked door" );
	Check( w.Ask( w.Guest, "use", false ) && w.Ask( w.Guest, "open", true ) && w.Door.Moves == 1, "once unlocked anyone may open it" );
	Check( !w.Ask( w.Guest, "close", true ), "nothing moves while the door is moving" );
	w.Door.Finish();
	Check( !w.Ask( w.Owner, "lock", true ), "an open door cannot be locked" );
	Check( !w.Ask( w.Guest, "open", true ) && w.Ask( w.Guest, "close", true ), "an open door only closes" );
	w.Door.Finish();
	Check( w.Ask( w.Guest, "pull", true ) && w.Door.Pulls == 1, "a pull is passed on to the door" );
	w.Door.Finish(); w.Door.Finish();
	DrnJobDoors.Allow = false;
	Check( !w.Ask( w.Owner, "lock", true ), "a job door refusal applies to the keypad" );
	DrnJobDoors.Allow = true;
	w.Door.cityDoor = true;
	Check( !w.Ask( w.Owner, "lock", true ), "city doors take no keypad action" );
	w.Door.cityDoor = false;
	w.Owner.IsActive = false;
	Check( !w.Ask( w.Owner, "lock", true ), "a disconnected caller is refused" );
	w.Owner.IsActive = true;

	// A new owner retires the old owner's PIN: the hardware goes, the door stays.
	var device = w.Door.GetComponent<CircuitDevice>();
	w.Title( owner: 2, revision: 3 );
	Check( !w.Ask( w.Guest, "use", false ) && device.Destroyed && w.Door.IsValid(), "a sold door drops the old keypad" );
	w = new Keypad(); w.Ask( w.Owner, "install", false ); w.Fit();
	device = w.Door.GetComponent<CircuitDevice>();
	w.Title( owner: 1, revision: 2 );
	Check( w.Ask( w.Owner, "use", false ) && !device.Destroyed, "a new grant on the same owner keeps the keypad" );

	// Press: the city record stands aside for Circuit's own owner check and always comes back.
	var city = new Keypad();
	var host = new Connection();
	var record = city.Door.GameObject.AddComponent<Ownable>();
	record.Owner = host;
	DrnCityLock.City.Add( city.Door.GameObject );
	Connection during = host;
	DrnCircuitHost.Press( city.Door.GameObject, () => during = record.Owner );
	Check( during == null && record.Owner == host, "a press on a city door lifts the city owner only for that call" );
	try { DrnCircuitHost.Press( city.Door.GameObject, () => throw new InvalidOperationException() ); } catch ( InvalidOperationException ) { }
	Check( record.Owner == host, "a failing press still restores the city owner" );
	var other = new Connection();
	DrnCircuitHost.Press( city.Door.GameObject, () => record.Owner = other );
	Check( record.Owner == other, "an owner set during the press is not overwritten" );

	city.Door.GameObject.Flags = GameObjectFlags.NotSaved;
	var flags = GameObjectFlags.NotSaved;
	DrnCircuitHost.Fit( city.Door.GameObject, () => flags = city.Door.GameObject.Flags );
	Check( flags == GameObjectFlags.None && city.Door.GameObject.Flags == GameObjectFlags.NotSaved, "fitting lifts NotSaved only for that call" );
	try { DrnCircuitHost.Fit( city.Door.GameObject, () => throw new InvalidOperationException() ); } catch ( InvalidOperationException ) { }
	Check( city.Door.GameObject.Flags == GameObjectFlags.NotSaved, "a failing fit still restores NotSaved" );

	// A let room: the tenant's Lock works the keypad, but never fits or removes a fitting on the landlord's door.
	var t = new Keypad(); t.Door.Tenant = t.Guest;
	Check( !t.Ask( t.Guest, "install", false ), "a tenant may not fit a keypad" );
	t = new Keypad(); t.Ask( t.Owner, "install", false ); t.Fit(); t.Door.Tenant = t.Guest;
	Check( !DrnDoorHardware.MayEdit( t.Door.GameObject, t.Guest ), "a tenant may not edit the landlord's keypad" );
	t.Remove( t.Guest );
	Check( t.Hardware, "a tenant cannot remove the landlord's keypad" );
	Check( t.Ask( t.Guest, "lock", true ) && t.Door.IsLocked, "a tenant with Lock still works the keypad" );

	// Removal by the Remover tool.
	var r = new Keypad(); r.Ask( r.Owner, "install", false ); r.Fit();
	var root = r.Door.GameObject;
	Check( DrnDoorHardware.MayEdit( root, r.Owner ) && !DrnDoorHardware.MayEdit( root, r.Guest ) && !DrnDoorHardware.MayEdit( root, r.CoOwner ), "only the owner may edit a door fitting" );
	Check( DrnDoorHardware.MayEdit( new GameObject( r.Scene ), r.Guest ), "other objects keep their own checks" );
	r.Remove( r.Guest );
	Check( r.Hardware && DrnBuildRefusals.Sent.Last() == DrnBuildRefusal.NotYours, "a guest's removal is refused with a reason" );
	r.Remove( r.Owner, holding: false );
	Check( r.Hardware, "removal needs an active Remover" );
	r.Remove( r.Owner, aiming: false );
	Check( r.Hardware, "removal needs aim" );
	var veto = new Veto(); r.Scene.Listeners.Add( veto );
	r.Remove( r.Owner );
	Check( r.Hardware, "a tool action veto stops removal" );
	r.Scene.Listeners.Remove( veto );
	r.Remove( r.Owner );
	Check( !r.Hardware && r.Door.IsValid() && r.Effects == 1, "the owner removes the keypad and the door stays" );
}

sealed class Veto : IToolActionEvents { void IToolActionEvents.OnToolAction( IToolActionEvents.ActionData data ) => data.Cancelled = true; }

abstract class World
{
	public readonly Scene Scene = new();
	public readonly DowntownOverlay Overlay;

	protected World()
	{
		RealTime.NowDouble += 100; Time.NowDouble += 100;
		Connection.All.Clear(); Player.All.Clear();
		Game.ActiveScene = Scene;
		Overlay = new DowntownOverlay( Scene );
		GameManager.Current = new GameManager { Scene = Scene };
		PropertyTitleLookup.Current = new();
	}

	public Player Join( Vector3 at )
	{
		var c = new Connection(); Connection.All.Add( c );
		var go = new GameObject( Scene ) { WorldPosition = at };
		var p = go.AddComponent<Player>(); p.Controller = go.AddComponent<PlayerController>();
		go.Network.Owner = c; Player.All.Add( p ); GameManager.Current.Pawns[c] = p;
		return p;
	}
}

sealed class Garage : World
{
	public static readonly string[] Ids = ["001", "002", "003", "008", "009", "010", "011", "012", "013"];
	public readonly List<DowntownDoor> Doors = new();
	public readonly List<ButtonEntity> Buttons = new();
	public readonly DowntownDoor Door;
	public readonly ButtonEntity Button;
	public readonly Vector3 Inward;
	public readonly Player A, B;

	public Garage()
	{
		foreach ( var id in Ids )
		{
			var go = new GameObject( Scene );
			var door = go.AddComponent<DowntownDoor>(); door.JobDoorKey = $"downtown-roller{id}";
			go.AddComponent<DowntownGarageSignals>();
			Overlay.verifiedLeaves[Overlay.roots.Count] = (door, go);
			Overlay.roots.Add( go ); Overlay.activeOpenings.Add( new( $"downtown.roller{id}" ) ); Doors.Add( door );
		}
		GameObject.CloneFactory = () =>
		{
			var go = new GameObject( Scene );
			Buttons.Add( go.AddComponent<ButtonEntity>() ); go.AddComponent<Rigidbody>(); go.AddComponent<BoxCollider>();
			return go;
		};
		Overlay.Install();
		Door = Doors[0];
		if ( !Overlay.TryGetGarageButton( Door, out Button, out Inward ) ) return;
		A = Join( Button.WorldPosition + Inward ); B = Join( Button.WorldPosition + Inward );
		A.Aim = B.Aim = Button.GameObject;
	}

	public void Press( Player p ) => Button.Press( p );
	public void Step() { Button.Tick(); RealTime.NowDouble += .02; }
	public void Later() => RealTime.NowDouble += 5;
	public void Let( Player p ) { Button.Release( p ); Step(); }
	public void Confirm( Player p )
	{
		Rpc.Caller = p.Network.Owner;
		typeof( DowntownGarageSignals ).GetMethod( "ConfirmGarageUse", BindingFlags.NonPublic | BindingFlags.Instance )
			.Invoke( Door.GetComponent<DowntownGarageSignals>(), [Button.GameObject.Id, Door.Revision] );
	}
	public void Use( Player p ) { Press( p ); Confirm( p ); Step(); }
	public void Leave( Player p ) { p.Destroyed = true; p.Network.Owner.IsActive = false; Connection.All.Remove( p.Network.Owner ); }
}

sealed class HatchWorld : World
{
	public readonly DowntownGunAirlockSystem System;
	public readonly Player Pawn;
	public DowntownGunAirlock Hatch => Scene.Objects.Where( o => o.IsValid() ).Select( o => o.GetComponent<DowntownGunAirlock>() ).FirstOrDefault( x => x != null );

	public HatchWorld()
	{
		System = new DowntownGunAirlockSystem( Scene );
		System.Tick();
		Pawn = Join( default );
		Pawn.Aim = Hatch?.GameObject;
	}

	public void Use() { Rpc.Caller = Pawn.Network.Owner; ((Component.IPressable)Hatch).Press( new( Pawn.Controller ) ); }
	public void Request( int revision )
	{
		Later();
		Rpc.Caller = Pawn.Network.Owner;
		typeof( DowntownGunAirlock ).GetMethod( "RequestTransfer", BindingFlags.NonPublic | BindingFlags.Instance ).Invoke( Hatch, [revision] );
	}
	public void Later() { Time.NowDouble += 5; RealTime.NowDouble += 5; }
	public void Finish() { Later(); typeof( DowntownGunAirlock ).GetMethod( "OnUpdate", BindingFlags.NonPublic | BindingFlags.Instance ).Invoke( Hatch, null ); }
}

sealed class Keypad : World
{
	public readonly DowntownDoor Door;
	public readonly Connection Owner, CoOwner, Guest;
	private RemoverTool tool;
	public bool Hardware => Door.GetComponent<CircuitDevice>() != null;
	public int Effects => tool.Effects;

	public Keypad()
	{
		var go = new GameObject( Scene );
		Door = go.AddComponent<DowntownDoor>(); Door.JobDoorKey = "door1";
		var owner = Join( default ); var co = Join( default ); var guest = Join( default );
		(Owner, CoOwner, Guest) = (owner.Network.Owner, co.Network.Owner, guest.Network.Owner);
		owner.Aim = co.Aim = guest.Aim = go;
		PropertyTitleLookup.Current.Decisions[Owner] = PropertyDecision.Owner;
		PropertyTitleLookup.Current.Decisions[CoOwner] = PropertyDecision.CoOwner;
		Title( owner: 1, revision: 1 );
		DrnBuildRefusals.Sent.Clear();
	}

	public void Title( long owner, int revision ) => PropertyTitleLookup.Current.Title = new( Door.GameObject,
		new( "door1", new( "g" ) ), new PropertySnapshot { Owner = owner, Revision = revision } );
	public void Fit() => Door.GameObject.AddComponent<CircuitDevice>();
	public bool Ask( Connection caller, string action, bool commit ) => DrnCircuitHost.Request( Door.GameObject, caller, action, commit, null );

	public void Remove( Connection caller, bool holding = true, bool aiming = true )
	{
		var p = GameManager.Current.Pawns[caller];
		var inventory = p.GetComponent<PlayerInventory>() ?? p.GameObject.AddComponent<PlayerInventory>();
		tool ??= new GameObject( Scene ).AddComponent<RemoverTool>();
		tool.Point = Door.GameObject;
		var gun = new GameObject( Scene ).AddComponent<Toolgun>(); gun.Owner = p; gun.Mode = tool;
		inventory.ActiveWeapon = holding ? gun : null;
		p.Aim = aiming ? Door.GameObject : null;
		Rpc.Caller = caller;
		typeof( DrnDoorHardware ).GetMethod( "RequestRemove", BindingFlags.NonPublic | BindingFlags.Static ).Invoke( null, [Door.GameObject] );
		p.Aim = Door.GameObject;
	}
}
