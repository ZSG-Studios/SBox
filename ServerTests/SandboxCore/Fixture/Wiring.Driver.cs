// Patch 0004 (ISignalWiringEvents.OnWiring) scenarios. Compiled at test time with Stubs.cs, the real patched
// SignalSystem.ClearPort, UnlinkOnHost, CreateLinkRpc, SetConnectionRpc and WiringRefused bodies (wrapped in a
// stand-in SignalSystem) and the patch's event types. Wires are a plain list; ports are "out" and "in".
public static class Rpc { public static Connection Caller { get; set; } }

public sealed class Gate : Component { }

/// <summary>Stand-in: Sandbox's access rule. Locked roots refuse everyone but the host; every call is logged.</summary>
public static class Access
{
	public static readonly HashSet<GameObject> Locked = new();
	public static int Calls;
	public static bool HasAccess( this GameObject go, Connection caller ) { Calls++; return caller.IsHost || !Locked.Contains( go.Root ); }
}

public static class GameObjectExtras
{
	public static readonly HashSet<GameObject> Destroyed = new();
	public static T GetComponent<T>( this GameObject go ) where T : Component => go.Own.OfType<T>().FirstOrDefault();
	public static IEnumerable<T> GetComponentsInChildren<T>( this GameObject go, bool includeDisabled = false ) where T : Component
		=> go.Scene.Components.OfType<T>().Where( c => c.GameObject.Root == go.Root && !Destroyed.Contains( c.GameObject ) ).ToList();
	public static void Destroy( this GameObject go )
	{
		// ManualLink.OnDestroy disconnects the wire the pair was carrying.
		if ( Destroyed.Add( go ) && go.GetComponent<ManualLink>() is { HasWire: true } link )
			SignalSystem.Wires.Remove( new( link.SignalSource, link.SignalOutputId, link.SignalTarget, link.SignalInputId ) );
	}
}

public sealed class ManualLink : Component
{
	public bool HasWire { get; private set; }
	public Component SignalSource { get; private set; }
	public Component SignalTarget { get; private set; }
	public string SignalOutputId { get; private set; }
	public string SignalInputId { get; private set; }
	public static GameObject[] CreatePair( GameObject source, GameObject target )
	{
		var carrier = new GameObject( source.Scene, source );
		carrier.AddComponent<ManualLink>();
		return [carrier];
	}
	public void SetWire( Component source, string outputId, Component target, string inputId )
		=> (HasWire, SignalSource, SignalOutputId, SignalTarget, SignalInputId) = (true, source, outputId, target, inputId);
}

/// <summary>Stand-in: the pointed-at root and every root in its <see cref="GameObject.Linked"/> list.</summary>
public sealed class LinkedGameObjectBuilder
{
	public List<GameObject> Objects { get; } = new();
	public void AddConnected( GameObject source )
	{
		foreach ( var root in source.Root.Linked.Prepend( source.Root ) )
			if ( !Objects.Contains( root ) ) Objects.Add( root );
	}
}

public sealed partial class Player
{
	public static Player FindForConnection( Connection c ) => null;
	public UndoStack Undo { get; } = new();
}
public sealed class UndoStack { public UndoEntry Create() => new(); }
public sealed class UndoEntry { public string Name { get; set; } public void Add( GameObject go ) { } }

internal sealed partial class SignalSystem
{
	internal readonly record struct WireInfo( Component Source, string OutputId, Component Target, string InputId );
	internal sealed class SignalPort { public string Id; public Type ComponentType; }
	internal sealed class SignalOutputDescription { public string Id; public Component Component; }

	internal static readonly List<WireInfo> Wires = new();
	internal static readonly List<(Connection Caller, bool Connected)> Notices = new();

	static IEnumerable<SignalOutputDescription> GetOutputs( Component c ) => [new() { Id = "out", Component = c }];
	static void GetOutgoingWires( SignalOutputDescription output, List<WireInfo> wires )
	{
		wires.Clear();
		wires.AddRange( Wires.Where( w => w.Source == output.Component && w.OutputId == output.Id ) );
	}
	static IEnumerable<WireInfo> GetWires( GameObject go ) => Wires.Where( w => w.Source.GameObject.Root == go.Root || w.Target.GameObject.Root == go.Root ).ToList();
	static bool TryFindOutput( Component c, string id, out SignalPort port ) { port = id == "out" ? new() { Id = id } : null; return port is not null; }
	static bool TryFindInput( Component c, string id, out SignalPort port ) { port = id == "in" ? new() { Id = id } : null; return port is not null; }
	static bool IsConnectedInternal( Component source, SignalPort output, Component target, SignalPort input ) => Wires.Contains( new( source, output.Id, target, input.Id ) );
	static bool SetConnectedInternal( Component source, SignalPort output, Component target, SignalPort input, bool connected, Player instigator = null, ManualLink dying = null )
	{
		var wire = new WireInfo( source, output.Id, target, input.Id );
		if ( !connected ) return Wires.Remove( wire );
		if ( !Wires.Contains( wire ) ) Wires.Add( wire );
		return true;
	}
	static void DestroyStampedWires( Component target, string inputId ) { }
	static void StampWire( Component source, string outputId, Component target, string inputId ) { }
	static void SendConnectionNotice( Connection caller, Component source, SignalPort output, Component target, SignalPort input, bool connected ) => Notices.Add( (caller, connected) );

	public static void Link( Component source, Component target ) => CreateLinkRpc( source, "out", target, "in" );
	public static void Set( Component source, Component target, bool connected ) => SetConnectionRpc( source, "out", target, "in", connected );
	public static void Clear( Component component, bool isOutput ) => ClearPort( component, isOutput ? "out" : "in", isOutput );
	public static bool Wired( Component source, Component target ) => Wires.Contains( new( source, "out", target, "in" ) );
}

public sealed class WiringListener : ISignalWiringEvents
{
	public Func<SignalWiringEvent, bool> Refuse = _ => false;
	public readonly List<SignalWiringEvent> Seen = new();
	public void OnWiring( SignalWiringEvent e ) { Seen.Add( e ); if ( Refuse( e ) ) e.Cancel(); }
}

public static class Fixture
{
	public static List<(bool Pass, string Label)> Run()
	{
		var rows = new List<(bool, string)>();
		void Check( bool pass, string label ) => rows.Add( (pass, label) );

		var scene = new Scene();
		var host = new Connection( host: true );
		var owner = new Connection();
		var a = new GameObject( scene ) { Name = "A" };
		var b = new GameObject( scene ) { Name = "B" };
		var c = new GameObject( scene ) { Name = "C" };
		a.Linked.Add( b );
		var ga = a.AddComponent<Gate>();
		var gb = new GameObject( scene, b ).AddComponent<Gate>();
		var gc = c.AddComponent<Gate>();

		WiringListener Listen( WiringListener listener = null )
		{
			scene.Listeners.Clear();
			if ( listener is not null ) scene.Listeners.Add( listener );
			return listener;
		}
		void Reset()
		{
			SignalSystem.Wires.Clear();
			SignalSystem.Notices.Clear();
			Access.Locked.Clear();
			Access.Calls = 0;
			Listen();
		}

		Networking.IsHost = true;
		Rpc.Caller = owner;

		// No listener: exactly upstream, and Sandbox's access rule still refuses on its own.
		Reset();
		SignalSystem.Link( ga, gb );
		Check( SignalSystem.Wired( ga, gb ) && SignalSystem.Notices.SequenceEqual( [(owner, true)] ), "no listener: a link is made as upstream" );
		Reset();
		Access.Locked.Add( b );
		SignalSystem.Link( ga, gb );
		Check( !SignalSystem.Wired( ga, gb ) && SignalSystem.Notices.Count == 0, "no listener: HasAccess still refuses a locked end" );

		// A silent listener is asked once per link with the caller, both ends and the direction.
		Reset();
		var silent = Listen( new WiringListener() );
		SignalSystem.Link( ga, gb );
		Check( silent.Seen.Count == 1 && SignalSystem.Wired( ga, gb ), "a silent listener: asked once, the link is made" );
		var seen = silent.Seen.FirstOrDefault();
		Check( seen?.Caller == owner && seen.Source == ga && seen.Target == gb && seen.Connecting, "the link event names the caller, the source, the target and Connecting" );

		// A refusal comes before Sandbox's access checks and changes nothing.
		Reset();
		var no = Listen( new WiringListener { Refuse = _ => true } );
		SignalSystem.Link( ga, gb );
		Check( no.Seen.Count == 1 && !SignalSystem.Wired( ga, gb ) && SignalSystem.Notices.Count == 0, "Cancel() refuses a link: no wire, no notice" );
		Check( Access.Calls == 0, "a refused link returns before HasAccess" );

		// The listener is asked even when Sandbox would refuse, so it can give its own reason.
		Reset();
		Access.Locked.Add( b );
		var early = Listen( new WiringListener() );
		SignalSystem.Link( ga, gb );
		SignalSystem.Set( ga, gb, true );
		Check( early.Seen.Count == 2 && !SignalSystem.Wired( ga, gb ), "link and set: the listener is asked before HasAccess refuses" );

		// SetConnection: one event per call, Connecting follows the request, a refusal leaves the wire as it was.
		Reset();
		var set = Listen( new WiringListener() );
		SignalSystem.Set( ga, gb, true );
		SignalSystem.Set( ga, gb, false );
		Check( set.Seen.Select( e => e.Connecting ).SequenceEqual( [true, false] ) && !SignalSystem.Wired( ga, gb ) && SignalSystem.Notices.Count == 2,
			"set: connect then disconnect, one event each with Connecting true then false" );
		set.Refuse = _ => true;
		SignalSystem.Set( ga, gb, true );
		Check( !SignalSystem.Wired( ga, gb ), "a refused connect leaves the ports unwired" );
		set.Refuse = _ => false;
		SignalSystem.Set( ga, gb, true );
		set.Refuse = _ => true;
		SignalSystem.Set( ga, gb, false );
		Check( SignalSystem.Wired( ga, gb ) && SignalSystem.Notices.Count == 3, "a refused disconnect leaves the wire in place" );
		set.Refuse = _ => false;
		SignalSystem.Set( ga, gc, true );
		Check( set.Seen.LastOrDefault()?.Target == gc && !SignalSystem.Wired( ga, gc ), "set: upstream's own contraption rule still refuses after the event" );

		// ClearPort: one Connecting=false event per wire; a refused wire stays, the others go.
		Reset();
		SignalSystem.Link( ga, gb );
		SignalSystem.Link( ga, gc );
		var clear = Listen( new WiringListener { Refuse = e => e.Target == gc } );
		SignalSystem.Clear( ga, isOutput: true );
		Check( clear.Seen.Count == 2 && clear.Seen.All( e => !e.Connecting && e.Source == ga && e.Caller == owner ), "clear: one Connecting=false event per wire" );
		Check( !SignalSystem.Wired( ga, gb ) && SignalSystem.Wired( ga, gc ), "clear: the refused wire stays, the other is unlinked" );
		clear.Refuse = _ => false;
		clear.Seen.Clear();
		SignalSystem.Clear( gc, isOutput: false );
		Check( clear.Seen.Count == 1 && clear.Seen[0].Target == gc && !SignalSystem.Wired( ga, gc ), "clear an input: the event names the wire's source and target" );

		// An unlink is asked before HasAccess too.
		Reset();
		SignalSystem.Link( ga, gc );
		Access.Locked.Add( c );
		var unlink = Listen( new WiringListener() );
		SignalSystem.Clear( ga, isOutput: true );
		Check( unlink.Seen.Count == 1 && SignalSystem.Wired( ga, gc ), "clear: each wire is asked before HasAccess refuses it" );
		unlink.Refuse = _ => true;
		unlink.Seen.Clear();
		Access.Calls = 0;
		SignalSystem.Clear( ga, isOutput: true );
		Check( unlink.Seen.Count == 1 && Access.Calls == 1, "a refused unlink returns before the per-wire HasAccess (only the port's own check ran)" );

		// Two listeners: one refusal is final.
		Reset();
		var first = new WiringListener { Refuse = _ => true };
		var second = new WiringListener();
		Listen( first );
		scene.Listeners.Add( second );
		SignalSystem.Link( ga, gb );
		Check( second.Seen.Count == 1 && second.Seen[0].Cancelled && !SignalSystem.Wired( ga, gb ), "a later listener sees the refusal and the link stays refused" );
		var cancelled = typeof( SignalWiringEvent ).GetProperty( nameof( SignalWiringEvent.Cancelled ) );
		Check( cancelled.SetMethod is null || !cancelled.SetMethod.IsPublic, "Cancelled has no public setter: a refusal can't be undone by another listener" );

		// An invalid end: upstream returns first, no event.
		Reset();
		var none = Listen( new WiringListener { Refuse = _ => true } );
		SignalSystem.Link( ga, null );
		SignalSystem.Set( null, gb, true );
		Check( none.Seen.Count == 0, "an invalid end: no event" );

		// On a client nothing is raised.
		Reset();
		Networking.IsHost = false;
		var client = Listen( new WiringListener { Refuse = _ => true } );
		SignalSystem.Link( ga, gb );
		Check( client.Seen.Count == 0 && SignalSystem.Wired( ga, gb ), "not the host: no event, behaves as upstream" );
		Networking.IsHost = true;

		// The host is asked like anyone.
		Reset();
		Rpc.Caller = host;
		var asked = Listen( new WiringListener() );
		SignalSystem.Link( ga, gb );
		Check( asked.Seen.Count == 1 && asked.Seen[0].Caller == host, "the host is asked like anyone" );
		Rpc.Caller = owner;

		return rows;
	}
}
