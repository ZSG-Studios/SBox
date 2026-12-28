using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>The Property page's Rooms tab: owners split buildings into rooms and let them, players accept offers, tenants
/// see their rent and share the room. Everything shown comes from the host's view, and the host checks every action.</summary>
public partial class DrnPropertyPage
{
	private const string RoomsTab = "rooms";
	private const int MaxRoomName = 32;

	private enum RoomForm { None, New, Offer, Rights }
	private enum RoomConfirm { None, Delete, End, Leave, Accept, Remove }

	private RoomForm roomForm;
	private string formTarget;
	private string roomName = "", rentText = "";
	private long rentEvery = 86400, roomPlayer, confirmPlayer;
	private DrnRoomRight roomGive = DrnRoomRight.Open;
	private readonly HashSet<string> roomDoors = new();
	private RoomConfirm roomConfirm;
	private string confirmTarget;
	private string roomNote;
	private bool roomNoteFailed;
	private int roomRevision;
	private bool roomsRead;

	private void RoomsChanged()
	{
		roomRevision++;
		StateHasChanged();
	}

	private void OpenRooms() => DrnTenancyClient.Refresh( 2 );

	private void TickRooms()
	{
		TickReveal();
		if ( !IsVisible ) return;
		DrnTenancyClient.Tick();
		if ( !roomsRead )
		{
			// Once on opening, so the tab can show waiting offers.
			roomsRead = true;
			DrnTenancyClient.Refresh( 2 );
		}
		else if ( tab == RoomsTab && !DrnTenancyClient.Failed ) DrnTenancyClient.Refresh( 30 );
	}

	// Due times and the online players change without a reply.
	private int RoomsHash() => HashCode.Combine( roomRevision, DrnTenancyClient.Revision,
		tab == RoomsTab ? (int)(Sandbox.RealTime.NowDouble / 20) : 0,
		roomForm is RoomForm.Offer or RoomForm.Rights ? DrnTenancyClient.Players().Count : 0 );

	private string OfferBadge()
	{
		var offers = DrnTenancyClient.View?.Rooms.Count( r => r.Offered ) ?? 0;
		return offers > 0 ? DrnFormat.Number( offers ) : null;
	}

	private static bool Leased( DrnTenancyRoom room ) => room.PaidUntil > 0;
	private static bool Rented( DrnTenancyRoom room ) => Leased( room ) && room.Tenant == DrnTenancyClient.Me;

	private static IEnumerable<DrnTenancyRoom> OfferedRooms( DrnTenancyView view ) => view.Rooms.Where( r => r.Offered );
	private static IEnumerable<DrnTenancyRoom> MyRentals( DrnTenancyView view ) => view.Rooms.Where( Rented );
	private static IEnumerable<DrnTenancyRoom> SharedRooms( DrnTenancyView view ) =>
		view.Rooms.Where( r => !r.Mine && !r.Offered && !Rented( r ) && r.Rights != 0 );

	private static string OwnedDetail( DrnTenancyRoom room )
	{
		var doors = DrnFormat.Count( room.Doors.Length, "door" );
		if ( Leased( room ) )
			return $"{doors} · Rented by {room.TenantName} · {DrnTenancyClient.Terms( room.Rent, room.IntervalSeconds )} · {DrnTenancyClient.Due( room )}";
		if ( room.Tenant != 0 )
			return $"{doors} · Offered to {room.TenantName} for {DrnTenancyClient.Terms( room.Rent, room.IntervalSeconds )}";
		return $"{doors} · Not rented";
	}

	private static string RightsText( byte value )
	{
		var rights = (DrnRoomRight)value;
		var parts = new List<string>();
		if ( rights.HasFlag( DrnRoomRight.Open ) ) parts.Add( "open" );
		if ( rights.HasFlag( DrnRoomRight.Lock ) ) parts.Add( "lock" );
		if ( rights.HasFlag( DrnRoomRight.Invite ) ) parts.Add( "invite" );
		return parts.Count == 0 ? "No rights" : "Can " + string.Join( ", ", parts );
	}

	private static bool Holds( DrnTenancyRoom room, DrnRoomRight right ) => ((DrnRoomRight)room.Rights).HasFlag( right );
	private static bool MayInvite( DrnTenancyRoom room ) => Holds( room, DrnRoomRight.Invite );

	// ---- forms ----

	private void OpenForm( RoomForm form, string target )
	{
		roomForm = form;
		formTarget = target;
		roomName = rentText = "";
		rentEvery = 86400;
		roomPlayer = 0;
		roomGive = DrnRoomRight.Open;
		roomDoors.Clear();
		roomConfirm = RoomConfirm.None;
		roomNote = null;
		// A form opens under the button that asked, often at the bottom of the page: bring its buttons into view.
		revealForm = form == RoomForm.None ? 0 : 3;
		RoomsChanged();
	}

	// Counted down in ticks, so the new form has been built and laid out.
	private int revealForm;

	private void TickReveal()
	{
		if ( revealForm <= 0 || --revealForm > 0 ) return;
		var end = Descendants.FirstOrDefault( p => p.HasClass( "drn-room-form-end" ) && p.IsVisible );
		end?.AncestorsAndSelf.FirstOrDefault( p => p.HasScrollY )?.ScrollIntoView( end.Box.Rect );
	}

	private void CloseForm() => OpenForm( RoomForm.None, null );

	private bool FormFor( RoomForm form, string target ) => roomForm == form && formTarget == target;

	private void NameRoom( string text )
	{
		roomName = (text ?? "").Replace( "|", "" );
		RoomsChanged();
	}

	private void ToggleDoor( string door )
	{
		if ( !roomDoors.Remove( door ) ) roomDoors.Add( door );
		RoomsChanged();
	}

	private Action DoorPressed( string door, DrnTenancyRoom taken ) => taken == null ? () => ToggleDoor( door ) : null;

	private string DoorDetail( string door, DrnTenancyRoom taken )
	{
		var text = Pretty( door );
		if ( facing?.Door.DoorKey == door ) text += " · In front of you";
		return taken == null ? text : $"{text} · In {taken.Name}";
	}

	private void CreateRoom( string building )
	{
		if ( string.IsNullOrWhiteSpace( roomName ) || roomDoors.Count == 0 ) return;
		Ask( DrnTenancyAction.CreateRoom, building, 0, 0, 0, $"{roomName.Trim()}|{string.Join( ",", roomDoors )}" );
	}

	private void ChoosePlayer( string id )
	{
		roomPlayer = long.TryParse( id, out var player ) ? player : 0;
		RoomsChanged();
	}

	private void ChooseGuest( DrnTenancyRoom room, string id )
	{
		ChoosePlayer( id );
		// Start from what they have, so Give changes only what was touched.
		var guest = room.Guests.FirstOrDefault( g => g.Player == roomPlayer );
		roomGive = guest != null ? (DrnRoomRight)guest.Rights : DrnRoomRight.Open;
	}

	private void TypeRent( string text )
	{
		rentText = text ?? "";
		RoomsChanged();
	}

	private void ChooseEvery( string id )
	{
		if ( long.TryParse( id, out var seconds ) ) rentEvery = seconds;
		RoomsChanged();
	}

	private static readonly (long Seconds, string Label)[] Intervals =
	{
		(3600, "Every hour"), (6 * 3600, "Every 6 hours"), (12 * 3600, "Every 12 hours"),
		(86400, "Every day"), (2 * 86400, "Every 2 days"), (7 * 86400, "Every 7 days"),
	};

	private bool RentValid( out int rent )
	{
		return int.TryParse( rentText, out rent ) && rent >= 0 && rent <= DrnTenancy.MaxRent
			&& rent * 86400L <= DrnTenancy.MaxDailyRent * rentEvery;
	}

	private string RentError() => rentText.Length == 0 || RentValid( out _ ) ? null
		: $"Rent can't be more than {DrnFormat.Money( DrnTenancy.MaxDailyRent )} a day.";

	// The cost per day is shown before anything is sent.
	private string CostText()
	{
		if ( !RentValid( out var rent ) ) return "Enter the rent to see the cost per day.";
		if ( rent == 0 ) return "Free: the tenant pays nothing.";
		var daily = (rent * 86400L + rentEvery - 1) / rentEvery;
		return $"{DrnTenancyClient.Terms( rent, rentEvery )}, which is {DrnFormat.Money( daily )} a day. First payment when they accept.";
	}

	private void SendOffer( string room )
	{
		if ( roomPlayer == 0 || !RentValid( out var rent ) ) return;
		Ask( DrnTenancyAction.Offer, room, roomPlayer, rent, rentEvery );
	}

	private void ToggleRight( DrnRoomRight right, bool on )
	{
		roomGive = on ? roomGive | right : roomGive & ~right;
		RoomsChanged();
	}

	private void Give( string room )
	{
		if ( roomPlayer == 0 || roomGive == DrnRoomRight.None ) return;
		Ask( DrnTenancyAction.Grant, room, roomPlayer, (int)roomGive );
	}

	// ---- confirms and requests ----

	private bool Confirming( RoomConfirm kind, string room, long player = 0 ) =>
		roomConfirm == kind && confirmTarget == room && confirmPlayer == player;

	private void AskRoom( RoomConfirm kind, string room, long player = 0 )
	{
		roomConfirm = kind;
		confirmTarget = room;
		confirmPlayer = player;
		roomNote = null;
		RoomsChanged();
	}

	private void CancelRoom()
	{
		roomConfirm = RoomConfirm.None;
		RoomsChanged();
	}

	private void Ask( DrnTenancyAction action, string target, long player = 0, int amount = 0, long every = 0, string text = "" )
	{
		roomNote = null;
		var sent = DrnTenancyClient.Request( action, target, player, amount, every, text, result => RoomReply( action, target, result ) );
		if ( !sent )
		{
			roomNote = "Still waiting for the last request. Try again in a moment.";
			roomNoteFailed = true;
		}
		RoomsChanged();
	}

	private void RoomReply( DrnTenancyAction action, string target, DrnTenancyResult result )
	{
		if ( !IsValid || IsDeleting ) return;
		roomConfirm = RoomConfirm.None;
		var done = result == DrnTenancyResult.Ok;
		// A rights form stays open for the next person; the others are finished.
		if ( done && action is DrnTenancyAction.CreateRoom or DrnTenancyAction.Offer && formTarget == target )
		{
			roomForm = RoomForm.None;
			formTarget = null;
		}
		roomNoteFailed = !done;
		roomNote = result switch
		{
			DrnTenancyResult.Ok => action switch
			{
				DrnTenancyAction.CreateRoom => "Room created.",
				DrnTenancyAction.DeleteRoom => "Room deleted.",
				DrnTenancyAction.Offer => "Offer sent.",
				DrnTenancyAction.Accept => "The room is yours to use.",
				DrnTenancyAction.EndLease => "Done.",
				_ => "Rights updated.",
			},
			DrnTenancyResult.NotAllowed => "You're not allowed to do that.",
			DrnTenancyResult.NotFound => action switch
			{
				DrnTenancyAction.Accept => "The offer changed. Check the terms again.",
				DrnTenancyAction.Offer or DrnTenancyAction.Grant => "That player or room isn't available.",
				_ => "That room is no longer there.",
			},
			DrnTenancyResult.DoorTaken => "One of those doors is already in a room.",
			DrnTenancyResult.Occupied => "That room is rented.",
			DrnTenancyResult.CannotPay => "Your bank balance is too low.",
			DrnTenancyResult.Invalid => "Check the values and try again.",
			_ => action == DrnTenancyAction.Offer
				? "Not sent. Wait 30 seconds between offers to the same player."
				: "Rooms aren't available right now. Try again in a moment.",
		};
		RoomsChanged();
	}

	private void RetryRooms()
	{
		DrnTenancyClient.Refresh( 0 );
		RoomsChanged();
	}
}
