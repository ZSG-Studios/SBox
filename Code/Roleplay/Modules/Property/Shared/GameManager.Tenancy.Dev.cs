using DarkRPNext;
using System;
using System.Linq;

// Editor dev session stand-in for room rentals (see DrnDevSession): the real rules (DrnTenancy) in memory with a fake
// bank and made-up players. Buildings the dev player bought are listed with their real doors, plus one test house.
// Never compiled with SERVER, and inert unless DrnDevSession.Active.
public sealed partial class GameManager
{
#if !SERVER
	private const long DevAlex = 76561198000000001, DevJamie = 76561198000000003, DevMorgan = 76561198000000004;
	private const string DevHouse = "dev.house", DevLodge = "dev.lodge";

	private DrnTenancy devTenancy;
	private long devTenancyAccount;
	private readonly Dictionary<long, long> devRentBank = new();
	private readonly HashSet<string> devRentPaid = new();

	internal IReadOnlyList<(long Id, string Name)> TenancyDevPlayers() => DevSessionFor( Connection.Local ) is null
		? Array.Empty<(long, string)>()
		: new[] { (DevAlex, "Alex Mercer"), (DevJamie, "Jamie Ortiz") };

	/// <summary>True when the dev session answered (through ReceiveTenancy, like a host).</summary>
	internal bool TryDevTenancy( Guid request, DrnTenancyAction action, string target, long player, int amount,
		long intervalSeconds, string text )
	{
		if ( DevSessionFor( Connection.Local ) is null || request == Guid.Empty ) return false;
		var me = (long)Connection.Local.SteamId.Value;
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var rooms = DevTenancy( me, now );
		rooms.Tick( now );
		var known = player == DevAlex || player == DevJamie;
		var result = DrnTenancyResult.Ok;
		switch ( action )
		{
			case DrnTenancyAction.CreateRoom:
				var parts = (text ?? "").Split( '|', 2 );
				result = parts.Length == 2
					? rooms.CreateRoom( me, target, parts[0], parts[1].Split( ',', StringSplitOptions.RemoveEmptyEntries ), out _ )
					: DrnTenancyResult.Invalid;
				break;
			case DrnTenancyAction.DeleteRoom: result = rooms.DeleteRoom( me, target ); break;
			case DrnTenancyAction.Offer:
				result = known ? rooms.Offer( me, target, player, amount, intervalSeconds ) : DrnTenancyResult.NotFound;
				break;
			case DrnTenancyAction.Accept: result = rooms.Accept( me, target, amount, intervalSeconds, now ); break;
			case DrnTenancyAction.EndLease: result = rooms.EndLease( me, target, now ); break;
			case DrnTenancyAction.Grant:
				result = amount < 0 || (amount & ~(int)DrnRoomRight.All) != 0 ? DrnTenancyResult.Invalid
					: amount != 0 && !known ? DrnTenancyResult.NotFound
					: rooms.Grant( me, target, player, (DrnRoomRight)amount );
				break;
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveTenancy( Connection.Local.Id, request, (byte)result, System.Text.Json.JsonSerializer.Serialize( DevTenancyView( rooms, me ) ) );
		return true;
	}

	private Dictionary<string, (string Title, string[] Doors, long Owner)> DevBuildings( long me )
	{
		var all = new Dictionary<string, (string Title, string[] Doors, long Owner)>
		{
			[DevHouse] = ("Dev test house", new[] { "dev.house.front", "dev.house.kitchen", "dev.house.bedroom", "dev.house.office" }, me),
			[DevLodge] = ("Dev test lodge", new[] { "dev.lodge.1", "dev.lodge.2" }, DevMorgan),
		};
		foreach ( var group in DrnPropertyDoors.Summaries( Scene ).Where( d => !string.IsNullOrEmpty( d.GroupId ) ).GroupBy( d => d.GroupId ) )
		{
			var door = group.First();
			all[group.Key] = (string.IsNullOrWhiteSpace( door.PropertyTitle ) ? group.Key : door.PropertyTitle,
				group.Select( d => d.DoorKey ).ToArray(), door.Ownership == PropertyDoorOwnership.Owned ? door.OwnerSteamId : 0);
		}
		return all;
	}

	private DrnTenancy DevTenancy( long me, long now )
	{
		if ( devTenancy is not null && devTenancyAccount == me ) return devTenancy;
		devTenancyAccount = me;
		devRentBank.Clear();
		devRentPaid.Clear();
		devRentBank[me] = 5000;

		// One of each state: a free room, an overdue tenant, a room you rent and an offer to you.
		var state = new DrnTenancyState { NextId = 10 };
		state.Rooms.Add( new() { Id = $"{DevHouse}#1", BuildingId = DevHouse, Name = "Kitchen", Owner = me, Doors = new() { "dev.house.kitchen" } } );
		state.Rooms.Add( new() { Id = $"{DevHouse}#2", BuildingId = DevHouse, Name = "Bedroom", Owner = me, Doors = new() { "dev.house.bedroom" } } );
		state.Rooms.Add( new() { Id = $"{DevLodge}#3", BuildingId = DevLodge, Name = "Room 1", Owner = DevMorgan, Doors = new() { "dev.lodge.1" } } );
		state.Rooms.Add( new() { Id = $"{DevLodge}#4", BuildingId = DevLodge, Name = "Room 2", Owner = DevMorgan, Doors = new() { "dev.lodge.2" } } );
		state.Leases.Add( new() { Id = "lease5", RoomId = $"{DevHouse}#2", TenantId = DevAlex, Rent = 250, IntervalSeconds = 86400,
			PaidUntil = now - 600, OverdueSince = now - 600, LastTried = now } );
		state.Leases.Add( new() { Id = "lease6", RoomId = $"{DevLodge}#3", TenantId = me, Rent = 100, IntervalSeconds = 86400, PaidUntil = now + 7200 } );
		state.Offers.Add( new() { Id = 7, RoomId = $"{DevLodge}#4", TenantId = me, Rent = 500, IntervalSeconds = 86400 } );

		return devTenancy = new DrnTenancy( state,
			id => DevBuildings( me ).TryGetValue( id, out var b ) ? b.Owner : -1,
			id => DevBuildings( me ).TryGetValue( id, out var b ) ? b.Doors : null,
			DevChargeRent );
	}

	private DrnCharge DevChargeRent( long payer, long payee, int amount, string key )
	{
		if ( devRentPaid.Contains( key ) ) return DrnCharge.Paid;
		devRentBank.TryGetValue( payer, out var have );
		if ( have < amount ) return DrnCharge.Insufficient;
		devRentBank.TryGetValue( payee, out var theirs );
		devRentBank[payer] = have - amount;
		devRentBank[payee] = theirs + amount;
		devRentPaid.Add( key );
		return DrnCharge.Paid;
	}

	private DrnTenancyView DevTenancyView( DrnTenancy rooms, long me )
	{
		var all = DevBuildings( me );
		string Name( long id ) => id == me ? Connection.Local.DisplayName : id == DevAlex ? "Alex Mercer"
			: id == DevJamie ? "Jamie Ortiz" : id == DevMorgan ? "Morgan Lee" : id.ToString();
		var list = new List<DrnTenancyRoom>();
		foreach ( var room in rooms.State.Rooms )
		{
			var lease = rooms.LeaseOf( room.Id );
			var offer = rooms.State.Offers.FirstOrDefault( o => o.RoomId == room.Id );
			var mine = all.TryGetValue( room.BuildingId, out var building ) && building.Owner == me;
			var rights = rooms.Rights( me, room.Id );
			var offered = lease is null && offer?.TenantId == me;
			if ( !mine && !offered && lease?.TenantId != me && rights == DrnRoomRight.None ) continue;
			var holder = lease is null ? mine : lease.TenantId == me;
			var tenant = lease?.TenantId ?? (mine || offered ? offer?.TenantId ?? 0 : 0);
			list.Add( new( room.Id, room.BuildingId, building.Title ?? room.BuildingId, room.Name, room.Doors.ToArray(), mine,
				tenant, tenant == 0 ? "" : Name( tenant ), lease?.Rent ?? offer?.Rent ?? 0,
				lease?.IntervalSeconds ?? offer?.IntervalSeconds ?? 0, lease?.PaidUntil ?? 0, lease is { OverdueSince: > 0 },
				lease?.Ending == true, offered, (byte)rights,
				holder ? rooms.State.Guests.Where( g => g.RoomId == room.Id )
					.Select( g => new DrnTenancyGuest( g.PlayerId, Name( g.PlayerId ), (byte)g.Rights ) ).ToArray()
					: Array.Empty<DrnTenancyGuest>() ) );
		}
		return new( all.Where( b => b.Value.Owner == me ).Select( b => new DrnTenancyBuilding( b.Key, b.Value.Title, b.Value.Doors ) ).ToArray(),
			list.ToArray() );
	}
#endif
}
