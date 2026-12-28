namespace DarkRPNext;

/// <summary>
/// Host: writes staff changes to city objects made outside the C card into the staff log. The Material tool is seen
/// here. Sandbox's inspector (material and breakable toggles) reports nothing, so when DrnSandboxHooks lets such a change
/// through, the object is looked at again until the new value shows.
/// </summary>
internal sealed class DrnCityChanges : GameObjectSystem<DrnCityChanges>, IToolActionEvents
{
	private readonly Dictionary<Guid, (GameObject Root, string Before)> aims = new();

	// A material may still have to load after the change was allowed.
	private const float Patience = 10;
	private readonly List<(Connection Actor, GameObject Target, string What, string Before, RealTimeSince Since)> watched = new();

	public DrnCityChanges( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 0, Look, "DarkRP city change log" );
	}

	/// <summary>An inspector change is about to happen: the caller, the object, and "material" or "breakable".</summary>
	internal static void Watch( Connection actor, GameObject target, string what )
	{
		if ( !Permissions.Has( actor, Permissions.Admin ) || !DrnCityLock.IsCity( target ) || Get( target.Scene ) is not { } log ) return;
		if ( log.watched.Count < 64 ) log.watched.Add( (actor, target, what, ValueOf( target, what ), 0) );
	}

	private static string ValueOf( GameObject target, string what ) => what == "material"
		? DrnCardActions.MaterialOf( DrnCityLock.Unit( target ) ) : target.GetComponent<Prop>() is { Health: > 0 } ? "breakable" : "unbreakable";

	private void Look()
	{
		if ( watched.Count == 0 ) return;
		watched.RemoveAll( x =>
		{
			if ( !x.Target.IsValid() || x.Since > Patience ) return true;
			var now = ValueOf( x.Target, x.What );
			if ( now == x.Before ) return false;
			DrnCardActions.CityChange( x.Actor, DrnCityLock.Unit( x.Target ), x.What, x.Before, now );
			return true;
		} );
	}

	void IToolActionEvents.OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( !Networking.IsHost || e.Player is null || e.Tool is not MaterialTool ) return;
		aims.Remove( e.Player.Id );
		var player = Player.FindForConnection( e.Player );
		if ( !player.IsValid() ) return;
		var eye = player.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 5000 ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !hit.Hit || !hit.GameObject.IsValid() || !DrnCityLock.IsCity( hit.GameObject ) ) return;
		var unit = DrnCityLock.Unit( hit.GameObject );
		aims[e.Player.Id] = (unit, DrnCardActions.MaterialOf( unit ));
	}

	void IToolActionEvents.OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		if ( !Networking.IsHost || e.Player is null || !aims.Remove( e.Player.Id, out var aim ) || !aim.Root.IsValid() ) return;
		DrnCardActions.CityChange( e.Player, aim.Root, "material", aim.Before, DrnCardActions.MaterialOf( aim.Root ) );
	}
}
