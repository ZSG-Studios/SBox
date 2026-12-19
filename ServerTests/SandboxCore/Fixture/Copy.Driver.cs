// Patch 0003 (IDuplicatorCopyEvents.OnCopying) scenarios. Compiled at test time with Stubs.cs, the real patched
// DuplicatorTool.MakeCopy body (wrapped in a stand-in DuplicatorTool) and the patch's event types.
public static class Rpc { public static Connection Caller { get; set; } }

public struct Transform { }

/// <summary>Stand-in: takes the pointed-at root and every root in its <see cref="GameObject.Linked"/> list.</summary>
public sealed class LinkedGameObjectBuilder
{
	public List<GameObject> Objects { get; } = new();
	public bool RejectPlayers { get; set; }
	public void Clear() => Objects.Clear();
	public void RemoveDeletedObjects() { }
	public void AddConnected( GameObject source )
	{
		if ( !source.IsValid() ) return;
		foreach ( var root in source.Root.Linked.Prepend( source.Root ) )
			if ( !Objects.Contains( root ) ) Objects.Add( root );
	}
}

public sealed class DuplicationData
{
	public List<GameObject> Objects { get; init; }
	public static DuplicationData CreateFromObjects( List<GameObject> objects, Transform angle ) => new() { Objects = objects.ToList() };
}

public static class Json { public static string Serialize( DuplicationData d ) => string.Join( ",", d.Objects.Select( o => o.Name ) ); }

public sealed class CopyListener : IDuplicatorCopyEvents
{
	public Func<DuplicatorCopyEvent, bool> Refuse = _ => false;
	public int Calls;
	public DuplicatorCopyEvent Last;
	public void OnCopying( DuplicatorCopyEvent e ) { Calls++; Last = e; if ( Refuse( e ) ) e.Cancel(); }
}

public static class Fixture
{
	public static List<(bool Pass, string Label)> Run()
	{
		var rows = new List<(bool, string)>();
		void Check( bool pass, string label ) => rows.Add( (pass, label) );

		var scene = new Scene();
		var host = new Connection( host: true );
		var holder = new Connection();
		var stranger = new Connection();
		var a = new GameObject( scene ) { Name = "A" };
		var aChild = new GameObject( scene, a ) { Name = "A.child" };
		var b = new GameObject( scene ) { Name = "B" };
		a.Linked.Add( b );
		var c = new GameObject( scene ) { Name = "C" };

		DuplicatorTool Tool( CopyListener listener = null )
		{
			scene.Listeners.Clear();
			if ( listener is not null ) scene.Listeners.Add( listener );
			var tool = new DuplicatorTool { Scene = scene };
			tool.Network.Owner = holder;
			return tool;
		}

		Networking.IsHost = true;
		Rpc.Caller = holder;

		// No listener: exactly upstream.
		var plain = Tool();
		plain.Copy( aChild, additive: false );
		Check( plain.Held.SequenceEqual( ["A,B"] ) && plain.Sent.SequenceEqual( ["A,B"] ), "no listener: the copy takes the root and what is joined to it, as upstream" );

		// A silent listener is asked once, with the caller, the root and every root the copy would take.
		var silent = new CopyListener();
		var heard = Tool( silent );
		heard.Copy( aChild, additive: false );
		Check( silent.Calls == 1 && heard.Held.SequenceEqual( ["A,B"] ), "a silent listener: asked once, the copy goes ahead" );
		Check( silent.Last?.Caller == holder && silent.Last.Target == a, "the event names the caller and the target's root" );
		Check( silent.Last?.Objects is { } objects && objects.SequenceEqual( [a, b] ), "the event lists every root the copy would take" );

		// A refusal: nothing copied, nothing sent, the copy already held (and the additive builder) untouched.
		var refuseA = new CopyListener { Refuse = e => e.Target == a };
		var refused = Tool( refuseA );
		refused.Copy( c, additive: false );
		refused.Copy( a, additive: true );
		Check( refuseA.Calls == 2 && refused.Held.SequenceEqual( ["C"] ) && refused.Sent.SequenceEqual( ["C"] ), "Cancel() refuses the copy: nothing new is held or sent" );
		Check( refused.builder.Objects.SequenceEqual( [c] ), "a refused additive copy leaves the held selection untouched" );
		refused.Copy( a, additive: false );
		Check( refused.builder.Objects.SequenceEqual( [c] ) && refused.Held.Count == 1, "a refused fresh copy doesn't clear the held selection" );

		// Two listeners: one refusal is final.
		var second = new CopyListener();
		var both = Tool( refuseA );
		scene.Listeners.Add( second );
		both.Copy( a, additive: false );
		Check( second.Calls == 1 && second.Last.Cancelled && both.Held.Count == 0, "a later listener sees the refusal and the copy stays refused" );
		var cancelled = typeof( DuplicatorCopyEvent ).GetProperty( nameof( DuplicatorCopyEvent.Cancelled ) );
		Check( cancelled.SetMethod is null || !cancelled.SetMethod.IsPublic, "Cancelled has no public setter: a refusal can't be undone by another listener" );

		// Upstream's own refusal comes first: a caller who isn't the holder or the host raises nothing.
		var guard = new CopyListener();
		var other = Tool( guard );
		Rpc.Caller = stranger;
		other.Copy( a, additive: false );
		Check( guard.Calls == 0 && other.Held.Count == 0, "a caller who doesn't hold the tool: refused by upstream, no event" );
		Rpc.Caller = host;
		other.Copy( a, additive: false );
		Check( guard.Calls == 1 && other.Held.SequenceEqual( ["A,B"] ), "the host may copy with the holder's tool, and is asked like anyone" );
		Rpc.Caller = holder;

		// Nothing pointed at: no event, upstream path.
		var empty = new CopyListener { Refuse = _ => true };
		var nothing = Tool( empty );
		nothing.Copy( null, additive: false );
		Check( empty.Calls == 0 && nothing.Held.SequenceEqual( [""] ), "no target: no event, upstream's empty copy" );

		// On a client nothing is raised.
		Networking.IsHost = false;
		var client = new CopyListener { Refuse = _ => true };
		var remote = Tool( client );
		remote.Copy( a, additive: false );
		Check( client.Calls == 0 && remote.Held.SequenceEqual( ["A,B"] ), "not the host: no event, behaves as upstream" );
		Networking.IsHost = true;

		return rows;
	}
}
