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
		try { GameManager.Current?.TickTenancy(); }
		catch ( Exception error ) { Log.Warning( $"Rent check: {error.Message}" ); }
		foreach ( var interaction in Scene.GetAllComponents<PropertyDoorInteraction>().ToArray() )
		{
			if ( !interaction.IsValid() || interaction.GameObject.IsDestroyed ) continue;
			try
			{
				var locked = interaction.TryResolveHostLockDoor( out var door, out _ ) && door.IsLocked;
				var row = Read( interaction.GameObject, enabled ? lookup : null, enabled ? bindings : null );
				interaction.PublishStatus( row.Ownership, row.Name, row.Title, row.Price, locked, row.Owner );
			}
			catch ( Exception error )
			{
				Log.Warning( $"Property door status: {error.Message}" );
				interaction.PublishStatus( PropertyDoorOwnership.Unknown, "", "", 0, false );
			}
		}
#if SANDBOX
		foreach ( var status in Scene.GetAllComponents<DrnPropertyDoorStatus>().ToArray() )
		{
			if ( !status.IsValid() || status.GameObject.IsDestroyed ) continue;
			try
			{
				var locked = PropertyBindings.FittedDoorLocked( status.GameObject );
				var row = Read( status.GameObject, enabled ? lookup : null, enabled ? bindings : null );
				status.PublishStatus( row.Group, row.Ownership, row.Name, row.Title, row.Price, locked, row.Owner );
			}
			catch ( Exception error )
			{
				Log.Warning( $"Fitted property door status: {error.Message}" );
				status.PublishStatus( "", PropertyDoorOwnership.Unknown, "", "", 0, false );
			}
		}
#endif
	}

	private readonly record struct Summary( string Group, PropertyDoorOwnership Ownership, string Name, string Title, int Price, long Owner = 0 );

	private static Summary Read( GameObject target, PropertyTitleLookup lookup, PropertyBindings bindings )
	{
		if ( lookup is null || bindings is null || !bindings.TryResolve( target, out var door, out var price, false, out var title ) )
			return new( "", PropertyDoorOwnership.Unknown, "", "", 0 );

		var group = door.Group.GroupId;
		switch ( lookup.Lookup( target, out var observation ) )
		{
			case PropertyLookupStatus.Found when observation.Title.IsWorld:
				return new( group, PropertyDoorOwnership.City, "", title, 0 );
			case PropertyLookupStatus.Found when observation.Title.Owner is long owner:
				// Only an online owner's display name and ID are published.
				var online = Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == owner );
				return new( group, PropertyDoorOwnership.Owned, online?.DisplayName ?? "", title, 0, online is null ? 0 : owner );
			case PropertyLookupStatus.Found:
				return new( group, PropertyDoorOwnership.ForSale, "", title, price is > 0 ? price.Value : 0 );
			default:
				// Missing or unavailable titles must never appear for sale.
				return new( group, PropertyDoorOwnership.Unknown, "", title, 0 );
		}
	}
}
#endif
