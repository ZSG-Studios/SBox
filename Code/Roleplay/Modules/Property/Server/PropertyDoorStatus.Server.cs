#if SERVER
using System;
using System.Linq;

namespace DarkRPNext;

/// <summary>
/// Publishes each property door's read-only owner summary (<see cref="PropertyDoorInteraction.Ownership"/> and
/// friends) once a second on the dedicated host, from the same title journal that authorizes use and lock.
/// It only reads titles and door state; it never changes ownership, grants or locks.
/// </summary>
internal sealed class PropertyDoorStatus : GameObjectSystem<PropertyDoorStatus>
{
	private const double Interval = 1.0;
	private double next;

	public PropertyDoorStatus( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 2, Publish, "Property door status" );
	}

	private void Publish()
	{
		var now = Time.NowDouble;
		if ( !Networking.IsHost || Game.IsOnMenu || Scene.IsEditor || Scene != Game.ActiveScene
			|| !double.IsFinite( now ) || now < next ) return;
		next = now + Interval;

		var lookup = PropertyTitleLookup.Get( Scene );
		var bindings = PropertyBindings.Get( Scene );
		var enabled = RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" ) && RpConfig.Current.Enabled( "Property" );
		try { GameManager.Current?.TickPropertyMarket(); }
		catch ( Exception error ) { Log.Warning( $"Property market check: {error.Message}" ); }
		try { GameManager.Current?.TickPropertyUpkeep(); }
		catch ( Exception error ) { Log.Warning( $"Property upkeep: {error.Message}" ); }
		foreach ( var interaction in Scene.GetAllComponents<PropertyDoorInteraction>().ToArray() )
		{
			if ( !interaction.IsValid() || interaction.GameObject.IsDestroyed ) continue;
			try { Publish( interaction, enabled ? lookup : null, enabled ? bindings : null ); }
			catch ( Exception error )
			{
				Log.Warning( $"Property door status: {error.Message}" );
				interaction.PublishStatus( PropertyDoorOwnership.Unknown, "", "", 0, false );
			}
		}
	}

	private static void Publish( PropertyDoorInteraction interaction, PropertyTitleLookup lookup, PropertyBindings bindings )
	{
		var target = interaction.GameObject;
		var locked = interaction.TryResolveHostLockDoor( out var door, out _ ) && door.IsLocked;
		if ( lookup is null || bindings is null || !bindings.TryResolve( target, out _, out var price, false, out var title ) )
		{
			interaction.PublishStatus( PropertyDoorOwnership.Unknown, "", "", 0, locked );
			return;
		}

		var listed = price is int amount && amount > 0 ? amount : 0;
		switch ( lookup.Lookup( target, out var observation ) )
		{
			case PropertyLookupStatus.Found when observation.Title.IsWorld:
				interaction.PublishStatus( PropertyDoorOwnership.City, "", title, 0, locked );
				return;
			case PropertyLookupStatus.Found when observation.Title.Owner is long owner:
				// Only an online owner's display name is published. Offline owners show as owned, unnamed.
				var online = Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == owner );
				interaction.PublishStatus( PropertyDoorOwnership.Owned, online?.DisplayName ?? "", title, 0, locked,
					online is null ? 0 : owner );
				return;
			case PropertyLookupStatus.Found:
				interaction.PublishStatus( PropertyDoorOwnership.ForSale, "", title, listed, locked );
				return;
			default:
				// No title record yet (or titles unavailable): never claim it is for sale.
				interaction.PublishStatus( PropertyDoorOwnership.Unknown, "", title, 0, locked );
				return;
		}
	}
}
#endif
