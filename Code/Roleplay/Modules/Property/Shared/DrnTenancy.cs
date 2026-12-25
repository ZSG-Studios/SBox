using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

/// <summary>What a player may do with a room's doors.</summary>
[Flags]
public enum DrnRoomRight : byte { None = 0, Open = 1, Lock = 2, Invite = 4, All = Open | Lock | Invite }

public enum DrnTenancyResult { Ok, NotAllowed, NotFound, DoorTaken, Occupied, Invalid, CannotPay, Unavailable }

public sealed class DrnRoom
{
	public string Id { get; set; }
	public string BuildingId { get; set; }
	public string Name { get; set; }
	/// <summary>Who owned the building when the room was made; the room goes when that changes.</summary>
	public long Owner { get; set; }
	public List<string> Doors { get; set; } = new();
}

/// <summary>An owner's offer. Nothing is charged until the invited player accepts these exact terms.</summary>
public sealed class DrnRentOffer
{
	/// <summary>Saved with the offer; the first charge is keyed on it, so a retry after a lost save pays once.</summary>
	public int Id { get; set; }
	/// <summary>Never repeats, also after the saved file is lost or restored old: rent receipts are keyed on it.</summary>
	public string Key { get; set; }
	/// <summary>The player accepted and the first charge may have gone through: the offer stands until that is settled.</summary>
	public bool Accepting { get; set; }
	public string RoomId { get; set; }
	public long TenantId { get; set; }
	public int Rent { get; set; }
	public long IntervalSeconds { get; set; }
}

public sealed class DrnLease
{
	public string Id { get; set; }
	public string RoomId { get; set; }
	public long TenantId { get; set; }
	public int Rent { get; set; }
	public long IntervalSeconds { get; set; }
	/// <summary>Rent is paid in advance: the room is paid for up to this time.</summary>
	public long PaidUntil { get; set; }
	/// <summary>When the first unpaid charge was refused; 0 while the rent is up to date.</summary>
	public long OverdueSince { get; set; }
	/// <summary>Grace used up: only time the server was up and the bank answering counts.</summary>
	public long OverdueSeconds { get; set; }
	public long LastTried { get; set; }
	/// <summary>The owner gave notice: the lease ends at PaidUntil and is not charged again.</summary>
	public bool Ending { get; set; }
}

public sealed class DrnGuest
{
	public string RoomId { get; set; }
	public long PlayerId { get; set; }
	public DrnRoomRight Rights { get; set; }
	/// <summary>Who added them: removing that player removes these too.</summary>
	public long GrantedBy { get; set; }
}

/// <summary>Everything that is saved. Plain data, so it round-trips through JSON.</summary>
public sealed class DrnTenancyState
{
	public List<DrnRoom> Rooms { get; set; } = new();
	public List<DrnRentOffer> Offers { get; set; } = new();
	public List<DrnLease> Leases { get; set; } = new();
	public List<DrnGuest> Guests { get; set; } = new();
	public int NextId { get; set; } = 1;
}

/// <summary>
/// Room rentals for whole buildings. Host-only rules with no engine types: the caller says who owns a building,
/// which doors it has, the time (UTC seconds) and how to move money. Save State after every call that returns Ok
/// and after every Tick that returns events.
/// </summary>
public sealed class DrnTenancy
{
	/// <summary>Moves money bank to bank once per key. The same key must never pay twice, also after a restart.</summary>
	public delegate DrnCharge Charge( long payer, long payee, int amount, string key );

	public readonly record struct Event( string Kind, string RoomId, long TenantId, int Amount );

	public const int MaxRent = 100_000, MaxRooms = 32, MaxGuests = 32;
	public const long MinInterval = 3600, MaxInterval = 7 * 24 * 3600;
	public const long MaxDailyRent = 100_000;
	/// <summary>The most one Tick adds to the grace period, so a restart costs a tenant no more than this.</summary>
	public long MaxGraceStep { get; set; } = 600;

	private readonly Func<string, long> ownerOf;
	private readonly Func<string, IReadOnlyCollection<string>> doorsOf;
	private readonly Charge charge;

	public DrnTenancyState State { get; }
	public long GraceSeconds { get; set; } = 24 * 3600;
	/// <summary>Saves State before money moves. False: nothing is charged.</summary>
	public Func<bool> Persist { get; set; } = () => true;
	/// <summary>The building's way in, which no room may take when there are other doors; null when not known.</summary>
	public Func<string, string> EntranceOf { get; set; } = _ => null;

	public DrnTenancy( DrnTenancyState state, Func<string, long> ownerOf, Func<string, IReadOnlyCollection<string>> doorsOf, Charge charge )
	{
		State = state ?? new();
		this.ownerOf = ownerOf;
		this.doorsOf = doorsOf;
		this.charge = charge;
	}

	// A room whose building has since changed hands is gone, even before the next Tick removes it.
	public DrnRoom Room( string roomId ) => State.Rooms.FirstOrDefault( r => r.Id == roomId && !Stale( r ) );
	public DrnRoom RoomOfDoor( string door ) => State.Rooms.FirstOrDefault( r => r.Doors.Contains( door ) && !Stale( r ) );
	public DrnLease LeaseOf( string roomId ) => State.Leases.FirstOrDefault( l => l.RoomId == roomId );
	public bool HasTenants( string buildingId ) => State.Leases.Any( l => Room( l.RoomId )?.BuildingId == buildingId )
		|| State.Offers.Any( o => o.Accepting && Room( o.RoomId )?.BuildingId == buildingId );

	// Accepted and not yet settled: the owner cannot change or withdraw it.
	private DrnRentOffer Settling( string roomId ) => State.Offers.FirstOrDefault( o => o.RoomId == roomId && o.Accepting );

	private bool Owns( long actor, string buildingId ) => actor > 0 && ownerOf( buildingId ) == actor;

	// ownerOf answers -1 when it cannot tell (titles unavailable, building not on this map): nothing is dropped then.
	private bool Stale( DrnRoom room ) => ownerOf( room.BuildingId ) is var owner && owner >= 0 && owner != room.Owner;

	public DrnTenancyResult CreateRoom( long actor, string buildingId, string name, IEnumerable<string> doors, out string roomId )
	{
		roomId = null;
		if ( !Owns( actor, buildingId ) ) return DrnTenancyResult.NotAllowed;
		name = name?.Trim() ?? "";
		var keys = doors?.Distinct( StringComparer.Ordinal ).ToList() ?? new();
		var building = doorsOf( buildingId );
		if ( name.Length is 0 or > 32 || name.Any( char.IsControl ) || keys.Count == 0 || building is null ||
			keys.Any( k => !building.Contains( k ) ) || (building.Count > 1 && keys.Contains( EntranceOf( buildingId ) )) || State.Rooms.Count( r => r.BuildingId == buildingId ) >= MaxRooms )
			return DrnTenancyResult.Invalid;
		if ( keys.Any( k => RoomOfDoor( k ) is not null ) ) return DrnTenancyResult.DoorTaken;
		roomId = $"{buildingId}#{State.NextId++}";
		State.Rooms.Add( new() { Id = roomId, BuildingId = buildingId, Name = name, Owner = actor, Doors = keys } );
		return DrnTenancyResult.Ok;
	}

	public DrnTenancyResult DeleteRoom( long actor, string roomId )
	{
		if ( Room( roomId ) is not { } room ) return DrnTenancyResult.NotFound;
		if ( !Owns( actor, room.BuildingId ) ) return DrnTenancyResult.NotAllowed;
		if ( LeaseOf( roomId ) is not null || Settling( roomId ) is not null ) return DrnTenancyResult.Occupied;
		Clear( roomId );
		State.Rooms.Remove( room );
		return DrnTenancyResult.Ok;
	}

	public DrnTenancyResult Offer( long actor, string roomId, long tenantId, int rent, long intervalSeconds )
	{
		if ( Room( roomId ) is not { } room ) return DrnTenancyResult.NotFound;
		if ( !Owns( actor, room.BuildingId ) ) return DrnTenancyResult.NotAllowed;
		if ( tenantId <= 0 || tenantId == actor || rent < 0 || rent > MaxRent || intervalSeconds < MinInterval || intervalSeconds > MaxInterval || rent * 86400L > MaxDailyRent * intervalSeconds )
			return DrnTenancyResult.Invalid;
		if ( LeaseOf( roomId ) is not null ) return DrnTenancyResult.Occupied;
		// The same offer again keeps its id: a first charge that was paid and not saved is not paid twice.
		if ( State.Offers.Any( o => o.RoomId == roomId && o.TenantId == tenantId && o.Rent == rent && o.IntervalSeconds == intervalSeconds ) )
			return DrnTenancyResult.Ok;
		if ( Settling( roomId ) is not null ) return DrnTenancyResult.Occupied;
		State.Offers.RemoveAll( o => o.RoomId == roomId );
		State.Offers.Add( new() { Id = State.NextId++, Key = Guid.NewGuid().ToString( "N" ), RoomId = roomId, TenantId = tenantId, Rent = rent, IntervalSeconds = intervalSeconds } );
		return DrnTenancyResult.Ok;
	}

	/// <summary>The invited player accepts the terms they saw; the first period is charged at once.</summary>
	public DrnTenancyResult Accept( long actor, string roomId, int rent, long intervalSeconds, long now )
	{
		var offer = State.Offers.FirstOrDefault( o => o.RoomId == roomId && o.TenantId == actor );
		if ( offer is null || offer.Rent != rent || offer.IntervalSeconds != intervalSeconds || Room( roomId ) is not { } room )
			return DrnTenancyResult.NotFound;
		var owner = ownerOf( room.BuildingId );
		if ( owner <= 0 ) return DrnTenancyResult.NotFound;
		if ( LeaseOf( roomId ) is not null ) return DrnTenancyResult.Occupied;
		if ( offer.Rent > 0 )
		{
			// Saved first, so a lease that is paid for is never lost with the save after it.
			if ( !offer.Accepting )
			{
				offer.Accepting = true;
				if ( !Persist() ) { offer.Accepting = false; return DrnTenancyResult.Unavailable; }
			}
			var paid = ChargeFirst( offer, owner );
			if ( paid == DrnCharge.Insufficient )
			{
				offer.Accepting = false;
				if ( Persist() ) return DrnTenancyResult.CannotPay;
				// The file still says accepted, so it stays accepted: "cannot pay" would not be the last word.
				offer.Accepting = true;
				return DrnTenancyResult.Unavailable;
			}
			// No answer: it may have gone through. The offer stays and Tick asks again.
			if ( paid != DrnCharge.Paid ) return DrnTenancyResult.Unavailable;
		}
		Start( offer, now );
		return DrnTenancyResult.Ok;
	}

	private DrnCharge ChargeFirst( DrnRentOffer offer, long owner ) =>
		charge( offer.TenantId, owner, offer.Rent, $"rent:lease{offer.Key}:first" );

	private void Start( DrnRentOffer offer, long now )
	{
		Clear( offer.RoomId );
		State.Leases.Add( new() { Id = $"lease{offer.Key}", RoomId = offer.RoomId, TenantId = offer.TenantId, Rent = offer.Rent,
			IntervalSeconds = offer.IntervalSeconds, PaidUntil = now + offer.IntervalSeconds } );
	}

	/// <summary>The tenant leaves at once. The owner gives notice: the tenant keeps the room until the paid time runs out.</summary>
	public DrnTenancyResult EndLease( long actor, string roomId, long now )
	{
		if ( Room( roomId ) is not { } room || LeaseOf( roomId ) is not { } lease ) return DrnTenancyResult.NotFound;
		if ( actor == lease.TenantId ) { Remove( lease ); return DrnTenancyResult.Ok; }
		if ( !Owns( actor, room.BuildingId ) ) return DrnTenancyResult.NotAllowed;
		// Notice never cuts the grace time short: an overdue tenant leaves when it is used up.
		if ( lease.PaidUntil <= now && lease.OverdueSince == 0 ) Remove( lease );
		else lease.Ending = true;
		return DrnTenancyResult.Ok;
	}

	/// <summary>Rents or may enter a let room here: such a player may pass the doors that belong to no room.</summary>
	public bool LetTo( long player, string buildingId ) => State.Leases.Any( l => Room( l.RoomId )?.BuildingId == buildingId
		&& Rights( player, l.RoomId ).HasFlag( DrnRoomRight.Open ) );

	public DrnRoomRight Rights( long player, string roomId )
	{
		if ( player <= 0 || Room( roomId ) is not { } room ) return DrnRoomRight.None;
		var lease = LeaseOf( roomId );
		// A rented room is the tenant's: the owner does not walk in.
		if ( lease is null ? Owns( player, room.BuildingId ) : lease.TenantId == player ) return DrnRoomRight.All;
		return State.Guests.FirstOrDefault( g => g.RoomId == roomId && g.PlayerId == player )?.Rights ?? DrnRoomRight.None;
	}

	/// <summary>Sets a guest's rights; None removes them. Nobody can give more than they hold, or change the holder.</summary>
	public DrnTenancyResult Grant( long actor, string roomId, long player, DrnRoomRight rights )
	{
		if ( Room( roomId ) is not { } room ) return DrnTenancyResult.NotFound;
		var mine = Rights( actor, roomId );
		var holder = LeaseOf( roomId )?.TenantId ?? ownerOf( room.BuildingId );
		var guest = State.Guests.FirstOrDefault( g => g.RoomId == roomId && g.PlayerId == player );
		if ( !mine.HasFlag( DrnRoomRight.Invite ) || player <= 0 || player == holder || player == actor ) return DrnTenancyResult.NotAllowed;
		if ( (rights & ~mine) != 0 ) return DrnTenancyResult.NotAllowed;
		// A guest who may invite manages only the people they added.
		if ( actor != holder && guest is not null && guest.GrantedBy != actor ) return DrnTenancyResult.NotAllowed;
		if ( rights == DrnRoomRight.None ) { Revoke( roomId, player ); return DrnTenancyResult.Ok; }
		if ( guest is null )
		{
			if ( State.Guests.Count( g => g.RoomId == roomId ) >= MaxGuests ) return DrnTenancyResult.Invalid;
			State.Guests.Add( guest = new() { RoomId = roomId, PlayerId = player } );
		}
		guest.Rights = rights;
		guest.GrantedBy = actor;
		return DrnTenancyResult.Ok;
	}

	/// <summary>The building changed hands or was released: its rooms, offers, leases and guests go.</summary>
	public void DropBuilding( string buildingId )
	{
		foreach ( var room in State.Rooms.Where( r => r.BuildingId == buildingId ).ToList() )
		{
			State.Leases.RemoveAll( l => l.RoomId == room.Id );
			Clear( room.Id );
			State.Rooms.Remove( room );
		}
	}

	/// <summary>
	/// Charges rent that has fallen due and evicts after the grace period. At most one period is charged per lease per
	/// call, and time the server was down is not charged again. A bank that cannot answer never counts against a tenant.
	/// </summary>
	public List<Event> Tick( long now )
	{
		var events = new List<Event>();
		foreach ( var building in State.Rooms.Where( Stale ).Select( r => r.BuildingId ).Distinct().ToList() )
		{
			foreach ( var lease in State.Leases.Where( l => State.Rooms.Any( r => r.Id == l.RoomId && r.BuildingId == building ) ) )
				events.Add( new( "ended", lease.RoomId, lease.TenantId, 0 ) );
			DropBuilding( building );
		}
		foreach ( var offer in State.Offers.Where( o => o.Accepting ).ToList() )
		{
			var owner = Room( offer.RoomId ) is { } room ? ownerOf( room.BuildingId ) : -1;
			if ( owner <= 0 ) continue;
			var paid = ChargeFirst( offer, owner );
			if ( paid == DrnCharge.Unavailable ) continue;
			if ( paid == DrnCharge.Paid ) Start( offer, now );
			else offer.Accepting = false;
			events.Add( new( paid == DrnCharge.Paid ? "paid" : "refused", offer.RoomId, offer.TenantId, offer.Rent ) );
		}
		foreach ( var lease in State.Leases.ToList() )
		{
			if ( now < lease.PaidUntil ) continue;
			var room = Room( lease.RoomId );
			var owner = room is null ? 0 : ownerOf( room.BuildingId );
			if ( owner < 0 && !lease.Ending ) continue;
			if ( owner == 0 || (lease.Ending && lease.OverdueSince == 0) )
			{
				Remove( lease );
				events.Add( new( "ended", lease.RoomId, lease.TenantId, 0 ) );
				continue;
			}
			// The same key until it is paid, so a restart between paying and saving cannot charge twice.
			// Notice given while overdue: nothing more is charged, the grace time runs out.
			var result = lease.Ending ? DrnCharge.Insufficient : lease.Rent == 0 ? DrnCharge.Paid : charge( lease.TenantId, owner, lease.Rent, $"rent:{lease.Id}:{lease.PaidUntil}" );
			if ( result == DrnCharge.Paid )
			{
				lease.PaidUntil = Math.Max( lease.PaidUntil, now - lease.IntervalSeconds ) + lease.IntervalSeconds;
				if ( lease.PaidUntil <= now ) lease.PaidUntil = now + lease.IntervalSeconds;
				// Grace used up is won back only by paying on time, so paying late once does not start it over.
				lease.OverdueSeconds = lease.OverdueSince == 0
					? Math.Max( 0, lease.OverdueSeconds - lease.IntervalSeconds )
					: Math.Min( lease.OverdueSeconds, Math.Max( 0, GraceSeconds - MaxGraceStep ) );
				lease.OverdueSince = lease.LastTried = 0;
				if ( lease.Rent > 0 ) events.Add( new( "paid", lease.RoomId, lease.TenantId, lease.Rent ) );
			}
			else if ( result == DrnCharge.Insufficient )
			{
				if ( lease.OverdueSince == 0 )
				{
					lease.OverdueSince = now;
					events.Add( new( "overdue", lease.RoomId, lease.TenantId, lease.Rent ) );
				}
				else lease.OverdueSeconds += Math.Clamp( now - lease.LastTried, 0, MaxGraceStep );
				lease.LastTried = now;
				if ( lease.OverdueSeconds >= GraceSeconds )
				{
					Remove( lease );
					events.Add( new( "evicted", lease.RoomId, lease.TenantId, lease.Rent ) );
				}
			}
			// No answer from the bank: this stretch is not counted.
			else if ( lease.OverdueSince != 0 ) lease.LastTried = now;
		}
		return events;
	}

	private void Revoke( string roomId, long player )
	{
		if ( State.Guests.RemoveAll( g => g.RoomId == roomId && g.PlayerId == player ) == 0 ) return;
		foreach ( var added in State.Guests.Where( g => g.RoomId == roomId && g.GrantedBy == player ).Select( g => g.PlayerId ).ToList() )
			Revoke( roomId, added );
	}

	private void Remove( DrnLease lease )
	{
		State.Leases.Remove( lease );
		Clear( lease.RoomId );
	}

	private void Clear( string roomId )
	{
		State.Offers.RemoveAll( o => o.RoomId == roomId );
		State.Guests.RemoveAll( g => g.RoomId == roomId );
	}
}
