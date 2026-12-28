namespace DarkRPNext;

/// <summary>
/// Host-only marker and physgun guard on one city-owned root: a map prop, a store counter or shelf, an ATM, an NPC or
/// any other object the city placed (never saved, cloned or networked). <c>DrnCityLocks</c> (host) adds it together
/// with an <see cref="Ownable"/> owned by the host connection, so Sandbox's own ownership check
/// (<c>sandbox.ownership.checks</c>) refuses every tool, remover and inspector action by a non-admin. Sandbox's physgun
/// does not know city objects, so this refuses a grab, freeze or unfreeze by a non-admin here and tells them why.
/// It stands down once the root's owner is no longer the host (a player's spawn path claimed it).
/// </summary>
[Hide]
public sealed class DrnCityLock : Component, IPhysgunEvent, ICleanupEvents
{
	protected override void OnAwake()
	{
		Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned | ComponentFlags.Hidden;
	}

	/// <summary>Synced tag the city lock puts on a locked root, so clients can tell a city object from the host player's own props.</summary>
	public const string CityTag = "drn_city";

	/// <summary>
	/// True when <paramref name="go"/>'s root is city-owned: the city lock tagged it (<see cref="CityTag"/>) and its owner
	/// record is still the host connection. Exact on the host and on clients (for networked roots once tags and owner have
	/// synced), including a listen-server or editor host, whose own props are never tagged. Systems that treat any
	/// <see cref="Ownable"/> root as player-made (prop safety, object cards, limits) should skip these.
	/// </summary>
	public static bool IsCity( GameObject go )
	{
		if ( !go.IsValid() || Unit( go ) is not { } root || !root.IsValid() || !root.Tags.Has( CityTag ) ) return false;
		var owner = root.Components.Get<Ownable>( FindMode.EverythingInSelf );
		// A property door's city record stays on the host (DrnCityLocks); its synced tag is all a client has.
		if ( !owner.IsValid() && !Networking.IsHost ) return root.Components.Get<PropertyDoorMarker>( FindMode.EverythingInSelf ).IsValid();
		return owner.IsValid() && Connection.Host is { } host && owner.OwnedBy( host.Id );
	}

	/// <summary>What the city claims as one thing: a scene root, or one piece inside the map's object.</summary>
	internal static GameObject Unit( GameObject go )
	{
		while ( go.IsValid() && go.Parent is { } parent && parent is not Sandbox.Scene
			&& !parent.Components.Get<MapInstance>( FindMode.EverythingInSelf ).IsValid() ) go = parent;
		return go;
	}

	/// <summary>Host: true while the root's owner record is the city's (the host connection).</summary>
	internal bool Locked =>
		Networking.IsHost && GameObject.Components.Get<Ownable>( FindMode.EverythingInSelf ) is { } owner
		&& owner.IsValid() && owner.Owner is { } holder && holder == Connection.Host;

	/// <summary>
	/// A player's "clean up my props" lists every object owned by their connection. On a listen server or in the editor
	/// that is the host, which also owns the city: keep this root and its children out of it. A map cleanup (no client)
	/// is the admin's and Sandbox restores map objects itself.
	/// </summary>
	void ICleanupEvents.OnCleaningUp( CleanupEvent e )
	{
		if ( e.Client is null || e.Objects is null || !Networking.IsHost || !Locked ) return;
		var root = GameObject;
		e.Objects.RemoveAll( go => go.IsValid() && Unit( go ) == root );
	}

	void IPhysgunEvent.OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
	{
#if SERVER
		if ( e.Cancelled || !Networking.IsHost || e.Grabber is null || e.Grabber.IsHost || !Locked ) return;
		if ( Permissions.Has( e.Grabber, Permissions.Admin ) ) return;
		e.Cancelled = true;
		DrnBuildRefusals.Send( e.Grabber, DrnBuildRefusal.CityProperty );
#endif
	}
}
