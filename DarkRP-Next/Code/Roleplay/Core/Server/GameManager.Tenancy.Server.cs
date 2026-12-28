using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DarkRPNext;

// Room rentals on the host: the saved state for this map, the rent clock and every request. Rules: DrnTenancy.
public sealed partial class GameManager
{
	private DrnTenancy tenancy;
	private TenancyStore tenancyStore;
	private string tenancyMap;
	private double tenancyNext;
	private readonly Dictionary<Guid, double> tenancyPace = new();
	private readonly Dictionary<long, double> offerPace = new();
	private double tenancyRetry;
	// Saved rooms exist and cannot be read: property doors stay shut to rights and nothing is released until they can.
	private bool tenancyUnreadable;

	private const double TenancyTickSeconds = 30;

	// Implemented by Logging: who did what to which room.
	partial void LogRoom( string action, long actor, long target, string detail );

	// Null when the map has no property, or saved rooms cannot be read (they are then left untouched).
	private DrnTenancy OpenTenancy()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || PropertyBindings.Get( Scene ) is not { } bindings
			|| bindings.MapId is not { Length: > 0 } map ) return null;
		if ( tenancy is not null && tenancyMap == map ) return tenancy;
		if ( tenancyUnreadable && RealTime.NowDouble < tenancyRetry ) return null;
		var store = new TenancyStore( map );
		if ( store.Load() is not { } state )
		{
			tenancyUnreadable = true;
			tenancyRetry = RealTime.NowDouble + TenancyTickSeconds;
			return null;
		}
		tenancyUnreadable = false;
		tenancyStore = store;
		tenancyMap = map;
		return tenancy = NewTenancy( state );
	}

	private long TenancyOwner( string building ) =>
		PropertyTitleLookup.Get( Scene ) is { } lookup && lookup.TryGetOwner( tenancyMap, building, out var owner ) ? owner : -1;

	private IReadOnlyCollection<string> TenancyDoors( string building ) => PropertyBindings.Get( Scene )?.DoorKeysOf( building );

	private DrnCharge ChargeRent( long payer, long payee, int amount, string key )
	{
		// Offer ids are per map, so the map is part of the receipt.
		var receipt = new Guid( SHA256.HashData( Encoding.UTF8.GetBytes( $"drn-rent:{tenancyMap}:{key}" ) ).AsSpan( 0, 16 ) );
		return profiles.PayRent( payer, payee, amount, receipt, DateTimeOffset.UtcNow.ToUnixTimeSeconds() );
	}

	private DrnTenancy NewTenancy( DrnTenancyState state )
	{
		DrnTenancy rooms = null;
		return rooms = new DrnTenancy( state, TenancyOwner, TenancyDoors, ChargeRent )
		{
			Persist = () => tenancyStore?.Save( rooms.State ) == true,
			EntranceOf = building => DowntownBuildings.TryGet( building, out var found ) ? DowntownBuildings.DoorKey( found.Entrance ) : null
		};
	}

	// A change that could not be saved is dropped: go back to the last saved state, never to no state at all.
	private bool SaveTenancy()
	{
		if ( tenancyStore?.Save( tenancy.State ) == true ) return true;
		tenancy = tenancyStore?.Load() is { } saved ? NewTenancy( saved ) : null;
		return false;
	}

	[ConCmd( "rp_tenancy_reset", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "When saved rooms cannot be read: put the files aside and start with no rooms or leases." )]
	public static void ResetTenancyCommand( Connection caller )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { tenancyUnreadable: true } manager
			|| PropertyBindings.Get( manager.Scene )?.MapId is not { Length: > 0 } map ) return;
		new TenancyStore( map ).SetAside();
		manager.tenancyUnreadable = false;
		manager.tenancy = null;
		Log.Warning( $"Saved rooms for {map} put aside as drn_tenancy/{map}.*.bad." );
	}

	internal void TickTenancy()
	{
		var now = RealTime.NowDouble;
		if ( now < tenancyNext ) return;
		tenancyNext = now + TenancyTickSeconds;
		if ( OpenTenancy() is not { } rooms ) return;

		var rooms0 = rooms.State.Rooms.Count;
		var overdue = rooms.State.Leases.Sum( l => l.OverdueSeconds );
		var events = rooms.Tick( DateTimeOffset.UtcNow.ToUnixTimeSeconds() );
		if ( events.Count == 0 && rooms.State.Rooms.Count == rooms0 && rooms.State.Leases.Sum( l => l.OverdueSeconds ) == overdue ) return;
		if ( !SaveTenancy() ) return;

		foreach ( var e in events )
		{
			LogRoom( e.Kind == "evicted" ? "evicted" : $"room rent {e.Kind}", 0, e.TenantId, $"{e.RoomId} ${e.Amount}" );
			var message = e.Kind switch
			{
				"paid" => $"Rent paid: {DrnMoney.Text( e.Amount )}.",
				"refused" => "The first rent could not be paid. The room was not rented.",
				"overdue" => $"Rent of {DrnMoney.Text( e.Amount )} could not be paid. Put money in the bank or you will be evicted.",
				"evicted" => "You were evicted for unpaid rent.",
				_ => "Your room rental has ended."
			};
			if ( Connection.All.FirstOrDefault( c => (long)c.SteamId == e.TenantId ) is { } tenant ) Reply( tenant, message );
		}
	}

	/// <summary>True when a building cannot be released yet. Unreadable rooms count as let.</summary>
	private bool BuildingLet( string building ) => OpenTenancy() is not { } rooms || rooms.HasTenants( building );

	/// <summary>Room rights over one door. A let room is the tenant's: it replaces the owner's, party's and staff's rights.</summary>
	internal void RoomDoorRights( Connection caller, string building, string door, ref bool canUse, ref bool canLock )
	{
		if ( caller is null ) return;
		if ( OpenTenancy() is not { } rooms )
		{
			if ( tenancyUnreadable ) canUse = canLock = false;
			return;
		}
		// A door since moved to another building takes no rights from an old room.
		if ( rooms.RoomOfDoor( door ) is not { } room )
		{
			// A door in no room is the way through: whoever rents here may pass it, also when it is locked.
			canUse |= rooms.LetTo( (long)caller.SteamId, building );
			return;
		}
		if ( room.BuildingId != building ) return;
		var mine = rooms.Rights( (long)caller.SteamId, room.Id );
		var use = mine.HasFlag( DrnRoomRight.Open );
		var secure = mine.HasFlag( DrnRoomRight.Lock );
		if ( rooms.LeaseOf( room.Id ) is null ) { canUse |= use; canLock |= secure; }
		else { canUse = use; canLock = secure; }
	}

	partial void MyRoomRights( Connection actor, string building, string door, ref bool canUse, ref bool canLock ) =>
		RoomDoorRights( actor, building, door, ref canUse, ref canLock );

	private void TenancyRequestOnHost( Connection caller, Guid request, byte action, string target, long player, int amount,
		long intervalSeconds, string text )
	{
		if ( request == Guid.Empty || caller is null || target is null || target.Length > 128 || text is null || text.Length > 1024 ) return;
		void Send( DrnTenancyResult result, string json = "" )
		{
			using ( Rpc.FilterInclude( caller ) ) ReceiveTenancy( caller.Id, request, (byte)result, json );
		}
		var now = RealTime.NowDouble;
		if ( tenancyPace.TryGetValue( caller.Id, out var next ) && now < next ) { Send( DrnTenancyResult.Unavailable ); return; }
		if ( tenancyPace.Count > 256 )
			foreach ( var stale in tenancyPace.Where( x => x.Value <= now ).Select( x => x.Key ).ToArray() ) tenancyPace.Remove( stale );
		tenancyPace[caller.Id] = now + 0.5;
		if ( !PropertyAccessActor( caller ) || !Enum.IsDefined( typeof( DrnTenancyAction ), action )
			|| OpenTenancy() is not { } rooms ) { Send( DrnTenancyResult.Unavailable ); return; }

		var actor = (long)caller.SteamId;
		var unix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		bool Online() => Connection.All.Any( c => (long)c.SteamId == player );
		var result = DrnTenancyResult.Ok;
		switch ( (DrnTenancyAction)action )
		{
			case DrnTenancyAction.CreateRoom:
				var parts = (text ?? "").Split( '|', 2 );
				result = parts.Length == 2
					? rooms.CreateRoom( actor, target, parts[0], parts[1].Split( ',', StringSplitOptions.RemoveEmptyEntries ), out _ )
					: DrnTenancyResult.Invalid;
				break;
			case DrnTenancyAction.DeleteRoom: result = rooms.DeleteRoom( actor, target ); break;
			case DrnTenancyAction.Offer:
				// One offer message to a player in 30 seconds. A refused offer does not count, or anyone could block them.
				if ( offerPace.TryGetValue( player, out var again ) && now < again ) { result = DrnTenancyResult.Unavailable; break; }
				result = Online() ? rooms.Offer( actor, target, player, amount, intervalSeconds ) : DrnTenancyResult.NotFound;
				if ( result == DrnTenancyResult.Ok )
				{
					if ( offerPace.Count > 256 ) offerPace.Clear();
					offerPace[player] = now + 30;
				}
				if ( result == DrnTenancyResult.Ok && Connection.All.FirstOrDefault( c => (long)c.SteamId == player ) is { } invited )
					Reply( invited, $"{caller.DisplayName} offers you a room for {DrnMoney.Text( amount )}. See the Property page." );
				break;
			case DrnTenancyAction.Accept: result = rooms.Accept( actor, target, amount, intervalSeconds, unix ); break;
			case DrnTenancyAction.EndLease: result = rooms.EndLease( actor, target, unix ); break;
			case DrnTenancyAction.Grant:
				result = amount < 0 || (amount & ~(int)DrnRoomRight.All) != 0 ? DrnTenancyResult.Invalid
					: amount != 0 && !Online() ? DrnTenancyResult.NotFound
					: rooms.Grant( actor, target, player, (DrnRoomRight)amount );
				break;
		}
		if ( action != (byte)DrnTenancyAction.List && result == DrnTenancyResult.Ok )
		{
			if ( !SaveTenancy() ) { Send( DrnTenancyResult.Unavailable ); return; }
			// A new room has no id in the request: the target is its building.
			LogRoom( $"room {(DrnTenancyAction)action}".ToLowerInvariant(), actor, player, $"{target} ${amount}" );
		}
		Send( result, JsonSerializer.Serialize( TenancyView( rooms, actor ) ) );
	}

	private DrnTenancyView TenancyView( DrnTenancy rooms, long actor )
	{
		var bindings = PropertyBindings.Get( Scene );
		var titles = bindings.BoundGroups().ToDictionary( g => g.Key.GroupId,
			g => bindings.TryResolve( g.Target, out var door, out _, false, out var label ) && label is { Length: > 0 }
				? label : g.Key.GroupId );
		string Name( long id ) => Connection.All.FirstOrDefault( c => (long)c.SteamId == id )?.DisplayName ?? id.ToString();

		var buildings = titles.Where( t => TenancyOwner( t.Key ) == actor )
			.Select( t => new DrnTenancyBuilding( t.Key, t.Value, TenancyDoors( t.Key )?.ToArray() ?? Array.Empty<string>() ) ).ToArray();
		var list = new List<DrnTenancyRoom>();
		foreach ( var room in rooms.State.Rooms )
		{
			var lease = rooms.LeaseOf( room.Id );
			var offer = rooms.State.Offers.FirstOrDefault( o => o.RoomId == room.Id );
			var mine = TenancyOwner( room.BuildingId ) == actor;
			var rights = rooms.Rights( actor, room.Id );
			var offered = lease is null && offer?.TenantId == actor;
			if ( !mine && !offered && lease?.TenantId != actor && rights == DrnRoomRight.None ) continue;
			// The guest list belongs to whoever holds the room: the tenant while it is let.
			var holder = lease is null ? mine : lease.TenantId == actor;
			var tenant = lease?.TenantId ?? (mine || offered ? offer?.TenantId ?? 0 : 0);
			list.Add( new( room.Id, room.BuildingId, titles.GetValueOrDefault( room.BuildingId, room.BuildingId ), room.Name,
				room.Doors.ToArray(), mine, tenant, tenant == 0 ? "" : Name( tenant ),
				lease?.Rent ?? offer?.Rent ?? 0, lease?.IntervalSeconds ?? offer?.IntervalSeconds ?? 0, lease?.PaidUntil ?? 0,
				lease is { OverdueSince: > 0 }, lease?.Ending == true, offered, (byte)rights,
				holder ? rooms.State.Guests.Where( g => g.RoomId == room.Id )
					.Select( g => new DrnTenancyGuest( g.PlayerId, Name( g.PlayerId ), (byte)g.Rights ) ).ToArray()
					: Array.Empty<DrnTenancyGuest>() ) );
		}
		return new( buildings, list.ToArray() );
	}
}

namespace DarkRPNext
{
	internal sealed partial class DowntownDoor
	{
		// A keypad fitting obeys the same room rights as the door itself (DowntownCircuit.Server.cs).
		partial void RoomRights( Connection caller, ref bool canUse, ref bool canLock ) =>
			GameManager.Current?.RoomDoorRights( caller, groupId, JobDoorKey, ref canUse, ref canLock );
	}
}
