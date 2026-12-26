//
// Host only. The paste options that change what comes out of a blueprint: stripping constraints,
// freezing bodies, and holding constraints back until every body of a queued paste is in.
//

using System.Text.Json.Nodes;

/// <summary>
/// Constraint and body handling for pasted objects.
/// </summary>
public static class BlueprintConstraints
{
	/// <summary>
	/// True for an object that only exists to hold a constraint: a joint, a no-collide filter, or the
	/// far end of a weld or rope (tagged "constraint").
	/// </summary>
	public static bool IsConstraintObject( GameObject go )
	{
		return go.Tags.Has( "constraint" ) || go.GetComponent<Joint>( true ).IsValid() || go.GetComponent<PhysicsFilter>( true ).IsValid();
	}

	/// <summary>
	/// Removes every constraint under <paramref name="root"/>: constraint objects below it are destroyed,
	/// joints and no-collide filters on the root itself are removed. Wires (ManualLink) stay.
	/// </summary>
	public static void Strip( GameObject root )
	{
		if ( !root.IsValid() ) return;

		var doomed = root.GetAllObjects( false ).Where( x => x != root && IsConstraintObject( x ) ).ToList();
		foreach ( var go in doomed )
		{
			if ( go.IsValid() ) go.DestroyImmediate();
		}

		foreach ( var joint in root.GetComponents<Joint>( true ).ToList() ) joint.Destroy();
		foreach ( var filter in root.GetComponents<PhysicsFilter>( true ).ToList() ) filter.Destroy();
	}

	/// <summary>
	/// Stops every body under <paramref name="root"/> from moving.
	/// </summary>
	public static void Freeze( GameObject root )
	{
		if ( !root.IsValid() ) return;

		foreach ( var body in root.GetComponentsInChildren<Rigidbody>( true, true ) )
			body.MotionEnabled = false;
		foreach ( var ragdoll in root.GetComponentsInChildren<ModelPhysics>( true, true ) )
			ragdoll.MotionEnabled = false;
	}

	/// <summary>
	/// Holds every loose body under <paramref name="root"/> still until the whole paste is in and joined, and
	/// adds it to <paramref name="held"/> for <see cref="LetGo"/>. Bodies that were frozen stay frozen.
	/// </summary>
	public static void Hold( GameObject root, List<Rigidbody> held )
	{
		if ( !root.IsValid() ) return;

		foreach ( var body in root.GetComponentsInChildren<Rigidbody>( true, true ) )
		{
			if ( !body.MotionEnabled ) continue;
			body.MotionEnabled = false;
			held.Add( body );
		}
	}

	/// <summary>
	/// Lets the held bodies move again, and adds their roots to <paramref name="targets"/> to be re-sent.
	/// </summary>
	public static void LetGo( List<Rigidbody> held, List<GameObject> targets )
	{
		var seen = new HashSet<GameObject>( targets );
		foreach ( var body in held )
		{
			if ( !body.IsValid() ) continue;
			body.MotionEnabled = true;
			var root = body.GameObject.Root;
			if ( root.Network.Active && seen.Add( root ) ) targets.Add( root );
		}

		held.Clear();
	}

	// A joint on the object itself or on a constraint object below it. One with no other end holds that
	// object to the world once it is on, and no unfreeze frees it. A joint inside a prefab is left alone.
	static bool Holds( Joint joint, GameObject root ) => joint.GameObject == root || joint.GameObject.Tags.Has( "constraint" );

	/// <summary>
	/// Takes the joints that have no other end out of a copy of <paramref name="root"/>, such as the weld a part
	/// keeps after its prop is deleted. With no other joint on it the copy is frozen: a paste can't tell it had one.
	/// </summary>
	public static void DropDead( JsonNode entry, GameObject root )
	{
		var dead = root.GetComponentsInChildren<Joint>( true, true ).Where( x => Holds( x, root ) && !x.Body.IsValid() ).Select( x => x.Id ).ToHashSet();
		if ( dead.Count == 0 ) return;
		Remove( entry, dead );
		// A body's joints include those other objects made to it.
		if ( !root.GetComponentsInChildren<Rigidbody>( true, true ).SelectMany( x => x.Joints ).Any( x => x.IsValid() && x.Body.IsValid() ) )
			FreezeEntry( entry );
	}

	static void FreezeEntry( JsonNode entry )
	{
		if ( entry is not JsonObject obj ) return;
		if ( obj["Children"] is JsonArray children )
			foreach ( var child in children ) FreezeEntry( child );
		if ( obj["Components"] is not JsonArray components ) return;
		foreach ( var component in components.OfType<JsonObject>() )
		{
			var type = component["__type"]?.ToString() ?? "";
			if ( type.EndsWith( "Rigidbody" ) || type.EndsWith( "ModelPhysics" ) ) component["MotionEnabled"] = false;
		}
	}

	static void Remove( JsonNode entry, HashSet<Guid> dead )
	{
		if ( entry is not JsonObject obj ) return;
		if ( obj["Children"] is JsonArray children )
			foreach ( var child in children ) Remove( child, dead );
		if ( obj["Components"] is not JsonArray components ) return;
		for ( var i = components.Count - 1; i >= 0; i-- )
			if ( components[i] is JsonObject component && Guid.TryParse( BlueprintSanitizer.ReadGuid( component[BlueprintSanitizer.IdKey] ), out var id ) && dead.Contains( id ) )
				components.RemoveAt( i );
	}

	/// <summary>
	/// Adds <paramref name="root"/> to <paramref name="mounted"/> when it came with a joint of its own. Asked before
	/// anything can remove one: Sign drops a dead weld itself when its screen arrives.
	/// </summary>
	public static void Mounts( GameObject root, List<GameObject> mounted )
	{
		if ( root.IsValid() && root.GetComponentsInChildren<Joint>( true, true ).Any( x => Holds( x, root ) ) ) mounted.Add( root );
	}

	/// <summary>
	/// Removes every joint whose other end isn't there, before the joints are switched on. A root of
	/// <paramref name="mounted"/> that is left joined to nothing stays frozen where it is: its bodies leave
	/// <paramref name="held"/>. Changed roots are added to <paramref name="targets"/> to be re-sent.
	/// </summary>
	public static void DropLoose( List<GameObject> objects, List<Component> components, List<GameObject> mounted, List<Rigidbody> held, List<GameObject> targets )
	{
		for ( var i = objects.Count - 1; i >= 0; i-- )
		{
			var go = objects[i];
			if ( !go.IsValid() || !go.Tags.Has( "constraint" ) ) continue;
			var joint = go.GetComponent<Joint>( true );
			if ( !joint.IsValid() || joint.Body.IsValid() ) continue;
			objects.RemoveAt( i );
			go.Destroy();
		}

		for ( var i = components.Count - 1; i >= 0; i-- )
		{
			if ( components[i] is not Joint joint || !joint.IsValid() || joint.Body.IsValid() ) continue;
			components.RemoveAt( i );
			var root = joint.GameObject.Root;
			joint.Destroy();
			if ( root.Network.Active && !targets.Contains( root ) ) targets.Add( root );
		}

		// What another object is welded or roped to is still joined.
		var reached = objects.Where( x => x.IsValid() ).SelectMany( x => x.GetComponents<Joint>( true ) )
			.Concat( components.OfType<Joint>() ).Where( x => x.IsValid() && x.Body.IsValid() ).Select( x => x.Body.Root ).ToHashSet();
		var lost = mounted.Where( x => x.IsValid() && !reached.Contains( x ) &&
			!x.GetComponentsInChildren<Joint>( true, true ).Any( j => j.Body.IsValid() ) ).ToHashSet();
		if ( lost.Count > 0 ) held.RemoveAll( x => x.IsValid() && lost.Contains( x.GameObject.Root ) );
		mounted.Clear();
	}

	/// <summary>
	/// Switches off every enabled joint under <paramref name="root"/> and records it, so it only joins
	/// bodies once they all exist. A joint on its own object switches off with that object.
	/// </summary>
	public static void Defer( GameObject root, List<GameObject> objects, List<Component> components )
	{
		if ( !root.IsValid() ) return;

		// No-collide filters wait too: one that switches on before its other body is in never takes.
		// Added one kind at a time: the script engine refuses the Concat of the two as one list.
		var held = new List<Component>();
		foreach ( var joint in root.GetComponentsInChildren<Joint>( true, true ) ) held.Add( joint );
		foreach ( var filter in root.GetComponentsInChildren<PhysicsFilter>( true, true ) ) held.Add( filter );
		foreach ( var joint in held )
		{
			var go = joint.GameObject;
			if ( go != root )
			{
				// Switched off below, so a second joint on the same object is passed over here: no list search.
				if ( !go.Enabled ) continue;
				go.Enabled = false;
				objects.Add( go );
			}
			else if ( joint.Enabled )
			{
				joint.Enabled = false;
				components.Add( joint );
			}
		}
	}

	/// <summary>
	/// Switches the joints <see cref="Defer"/> recorded back on and sends the change to clients, all at once.
	/// </summary>
	public static void Release( List<GameObject> objects, List<Component> components )
	{
		var targets = new List<GameObject>();
		Enable( objects, components, targets );
		foreach ( var target in targets ) Refresh( target );
	}

	/// <summary>
	/// Switches the joints <see cref="Defer"/> recorded back on, together, and fills
	/// <paramref name="targets"/> with the networked objects that must be re-sent for clients to see it:
	/// each once, however many joints it holds (usually the root). Send them with <see cref="Refresh"/>,
	/// a few per tick. <paramref name="networked"/> says which objects are on the network (null: their own
	/// network state).
	/// </summary>
	public static void Enable( List<GameObject> objects, List<Component> components, List<GameObject> targets, System.Func<GameObject, bool> networked = null )
	{
		networked ??= ( GameObject go ) => go.Network.Active;
		var seen = new HashSet<GameObject>( targets );
		foreach ( var go in objects )
		{
			if ( !go.IsValid() || go.IsDestroyed ) continue;
			go.Enabled = true;
			AddTarget( go, seen, targets, networked );
		}

		foreach ( var component in components )
		{
			if ( !component.IsValid() ) continue;
			component.Enabled = true;
			AddTarget( component.GameObject, seen, targets, networked );
		}

		objects.Clear();
		components.Clear();
	}

	static void AddTarget( GameObject go, HashSet<GameObject> seen, List<GameObject> targets, System.Func<GameObject, bool> networked )
	{
		var target = networked( go ) ? go : go.Root;
		if ( !target.IsValid() || !networked( target ) ) return;
		if ( seen.Add( target ) ) targets.Add( target );
	}

	/// <summary>
	/// Re-sends <paramref name="target"/>, a networked object, to clients.
	/// </summary>
	public static void Refresh( GameObject target )
	{
		if ( target.IsValid() && !target.IsDestroyed && target.Network.Active ) target.Network.Refresh();
	}
}
