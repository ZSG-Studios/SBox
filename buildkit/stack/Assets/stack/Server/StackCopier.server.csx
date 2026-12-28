/// <summary>
/// Makes one networked copy of a prop, the way Sandbox's own prop spawner builds a prop, then applies
/// the stack's copy and freeze options.
/// </summary>
public static class StackCopier
{
	/// <summary>
	/// Sandbox's tag for props that don't collide with other props.
	/// </summary>
	public const string NoPropCollisionsTag = "nocollide_props";

	/// <summary>
	/// Components of other addons that travel with "Copy material", matched by type name so Stack works
	/// without them. SurfaceState is Surface's saved look.
	/// </summary>
	public static readonly string[] LookComponents = { "SurfaceState" };

	/// <summary>
	/// Spawns a copy of <paramref name="source"/> (a prop, see <see cref="StackSource.Find"/>) at
	/// <paramref name="at"/>, owned by <paramref name="owner"/>. Model, skin and body groups are always
	/// copied; material (with any <see cref="LookComponents"/>), colour and physics surface only when
	/// <paramref name="request"/> asks. A copy that will be welded to a loose prop is left loose and given
	/// its motion, so it moves with it instead of holding it still. A copy that starts inside a player is
	/// frozen.
	/// </summary>
	public static GameObject Spawn( GameObject source, Transform at, StackRequest request, Connection owner )
	{
		var sourceProp = source.GetComponent<Prop>();

		var go = new GameObject( false, StackOwners.HierarchyName( owner, source.Name, sourceProp.Model?.Name ) );
		go.Tags.Add( "removable" );
		if ( source.Tags.Has( NoPropCollisionsTag ) ) go.Tags.Add( NoPropCollisionsTag );
		go.WorldTransform = at;

		var prop = go.AddComponent<Prop>();
		prop.Model = sourceProp.Model;
		prop.MaterialGroup = sourceProp.MaterialGroup;
		prop.BodyGroups = sourceProp.BodyGroups;
		prop.IsStatic = sourceProp.IsStatic;
		if ( request.CopyColour ) prop.Tint = sourceProp.Tint;

		if ( owner is not null ) Ownable.Set( go, owner );

		// A model without physics gets a box, like Sandbox's prop spawner gives it.
		if ( (prop.Model.Physics?.Parts?.Count ?? 0) == 0 )
		{
			var bounds = prop.Model.Bounds;
			var collider = go.AddComponent<BoxCollider>();
			collider.Scale = bounds.Size;
			collider.Center = bounds.Center;
			go.AddComponent<Rigidbody>();
		}

		// Before the network spawn, so other players get the look with the object.
		if ( request.CopyMaterial ) CopyLook( source, go );

		go.NetworkSpawn( true, null );

		if ( request.CopyMaterial ) CopyMaterial( source, go );
		if ( request.CopyPhysics ) CopySurface( source, go );
		var carrier = request.Weld == StackWeld.None ? null : Loose( source );
		if ( carrier is not null ) Carry( go, carrier );
		else if ( request.Freeze ) Freeze( go );
		// A loose copy inside a player would be thrown out of them, and them with it.
		if ( InPlayer( go ) ) Freeze( go );

		if ( go.Network.Active ) go.Network.Refresh();
		return go;
	}

	/// <summary>
	/// Adds a copy of each of the source's <see cref="LookComponents"/> to the copy, with its saved properties.
	/// </summary>
	static void CopyLook( GameObject source, GameObject copy )
	{
		foreach ( var component in source.Components.GetAll() )
		{
			// The parts every prop has are never a look, so they aren't worth serializing.
			if ( component is Prop or ModelRenderer or Collider or Rigidbody or Ownable ) continue;

			if ( component.Serialize() is not System.Text.Json.Nodes.JsonObject saved ) continue;
			var name = saved["__type"]?.ToString();
			if ( !LookComponents.Contains( name ) ) continue;

			var type = Game.TypeLibrary.GetType<Component>( name );
			if ( type is null ) continue;

			// The copy's component keeps its own id.
			saved.Remove( "__guid" );
			copy.Components.Create( type ).DeserializeImmediately( saved );
		}
	}

	/// <summary>
	/// The material override of the source's renderer goes on every renderer of the copy.
	/// </summary>
	static void CopyMaterial( GameObject source, GameObject copy )
	{
		var material = source.GetComponent<ModelRenderer>()?.MaterialOverride;
		if ( material is null ) return;

		foreach ( var renderer in copy.GetComponents<ModelRenderer>() )
			renderer.MaterialOverride = material;
	}

	/// <summary>
	/// The surface of the source's first collider goes on every collider of the copy.
	/// </summary>
	static void CopySurface( GameObject source, GameObject copy )
	{
		var surface = source.GetComponent<Collider>()?.Surface;
		if ( surface is null ) return;

		foreach ( var collider in copy.GetComponents<Collider>() )
			collider.Surface = surface;
	}

	// The original's body when it can move. Every weld of a stack leads back to it.
	static Rigidbody Loose( GameObject source )
	{
		var body = source.GetComponent<Rigidbody>();
		return body.IsValid() && body.MotionEnabled ? body : null;
	}

	// So a copy welded to a moving build does not drag it.
	static void Carry( GameObject copy, Rigidbody carrier )
	{
		var body = copy.GetComponent<Rigidbody>();
		if ( body.IsValid() ) body.Velocity = carrier.GetVelocityAtPoint( copy.WorldPosition );
	}

	static bool InPlayer( GameObject copy )
	{
		foreach ( var player in copy.Scene.GetAll<Player>() )
		{
			if ( !player.IsValid() || player.Health <= 0 || player.GameObject.Tags.Has( "noclip" ) ||
				player.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) continue;

			var controller = player.Controller;
			if ( Overlaps( copy, player.WorldPosition, (controller?.BodyRadius ?? 16f) * 0.5f, controller?.CurrentHeight ?? 72f ) ) return true;
		}

		return false;
	}

	/// <summary>
	/// Whether <paramref name="copy"/>'s solid colliders reach into an upright body of
	/// <paramref name="radius"/> and <paramref name="height"/> standing at <paramref name="feet"/>. What
	/// only lies under its feet does not count.
	/// </summary>
	public static bool Overlaps( GameObject copy, Vector3 feet, float radius, float height )
	{
		var colliders = copy.Components.GetAll<Collider>( FindMode.EnabledInSelfAndDescendants ).Where( x => !x.IsTrigger ).ToList();
		radius = MathF.Max( radius, 4 );
		var top = height - radius;
		for ( var z = radius + 2; ; z += radius )
		{
			var point = feet + Vector3.Up * MathF.Min( z, top );
			if ( colliders.Any( x => x.FindClosestPoint( point ).Distance( point ) < radius - 0.5f ) ) return true;
			if ( z >= top ) return false;
		}
	}

	/// <summary>
	/// Stops the copy's body moving.
	/// </summary>
	static void Freeze( GameObject copy )
	{
		var body = copy.GetComponent<Rigidbody>();
		if ( body.IsValid() ) body.MotionEnabled = false;
	}
}
