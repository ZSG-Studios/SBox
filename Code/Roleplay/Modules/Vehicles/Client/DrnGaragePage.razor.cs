using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DarkRPNext.Api;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Garage page. Reads the caller's own fleet with <see cref="GameManager.RequestGarage(string, string, Guid)"/>
/// and sends park, take-out, locate and guest-pass requests; the host decides every one of them.
/// </summary>
public partial class DrnGaragePage
{
	private const string Fleet = "fleet", Find = "find", Guests = "guests", Borrowed = "borrowed";
	private const float ReplyTimeout = 6f;

	private static readonly IReadOnlyList<DrnTabs.Tab> Tabs = new DrnTabs.Tab[]
	{
		new( Fleet, "My fleet", "garage" ),
		new( Find, "Find", "search" ),
		new( Guests, "Guest drivers", "key" ),
		new( Borrowed, "Borrowed passes", "swap_horiz" ),
	};

	private sealed record Length( int Minutes, string Label );
	private static readonly Length[] Lengths = { new( 2, "2 min" ), new( 10, "10 min" ), new( 0, "Session" ) };

	/// <summary>One row of the host's private fleet reply (instanceId:modelId:active|parked).</summary>
	private sealed record Vehicle( string Id, string ModelId, bool Parked );
	private sealed record Player( string Account, string Name );

	private enum Load { Loading, Ready, Failed }

	private string tab = Fleet;
	private string query = "";
	private List<Vehicle> vehicles = new();
	private Load load = Load.Loading;
	private string selectedId;
	private string note;
	private bool noteBad;

	// One host request at a time; the reply must carry this ID.
	private Guid pending;
	private string pendingAction;
	private RealTimeSince sincePending;
	private IDisposable locateRequest;
	// Editor dev session: Screen Check forces the list into loading or error with rp_dev_page_state garage ... (R-24).
	private int devRevision = DrnDevPageState.Revision;

	private string lendId;
	private string lendAccount;
	private int lendMinutes = 10;
	private Guid lendReview;
	private string guestNote;
	private bool guestNoteBad;

	private Guid issuedToken, borrowedToken;
	private int issuedCount, borrowedCount;
	private string issuedNote, borrowedNote;

#if !SERVER
	private bool subscribed;
#endif

	public DrnGaragePage()
	{
		AddClass( "drn-garage-page" );
		TakePrefill();
	}

	protected override void OnAfterTreeRender( bool firstTime )
	{
		base.OnAfterTreeRender( firstTime );
		if ( !firstTime ) return;
		Subscribe();
		RequestList();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		locateRequest?.Dispose();
		if ( issuedToken != Guid.Empty ) GameManager.AbandonIssuedRevocation( issuedToken );
		if ( borrowedToken != Guid.Empty ) GameManager.AbandonBorrowedReturn( borrowedToken );
		base.OnDeleted();
	}

	public override void Tick()
	{
		base.Tick();
		if ( devRevision != DrnDevPageState.Revision )
		{
			// A force changed: drop what is shown and reload, so the forced state (or Retry after "off") is seen.
			devRevision = DrnDevPageState.Revision;
			pending = Guid.Empty;
			pendingAction = null;
			vehicles.Clear();
			selectedId = null;
			RequestList();
		}
		if ( pending == Guid.Empty || sincePending < ReplyTimeout ) return;
		var action = pendingAction;
		pending = Guid.Empty;
		pendingAction = null;
		if ( action == "list" && vehicles.Count == 0 ) load = Load.Failed;
		else if ( action is "lend" or "lend_review" ) Guest( "No reply from the server. Try again.", bad: true );
		else if ( action is "issued_count" or "borrowed_count" ) { }
		else if ( action is "issued" or "issued_review" ) issuedNote = "No reply from the server. Try again.";
		else if ( action is "borrowed" or "borrowed_review" ) borrowedNote = "No reply from the server. Try again.";
		else Note( "No reply from the server. Try again.", bad: true );
	}

	private bool Busy => pending != Guid.Empty;

	private Vehicle Selected => selectedId == null ? null : vehicles.FirstOrDefault( row => row.Id == selectedId );

	// ── Page state ──────────────────────────────────────────────────────────────

	private DrnPage.Status PageState()
	{
		if ( tab is Guests or Borrowed ) return DrnPage.Status.Ready;
		return load switch
		{
			Load.Loading => DrnPage.Status.Loading,
			Load.Failed => DrnPage.Status.Error,
			_ => vehicles.Count == 0 ? DrnPage.Status.Empty : DrnPage.Status.Ready,
		};
	}

	private string StateIcon() => load == Load.Failed ? "cloud_off" : "garage";
	private string StateTitle() => load == Load.Failed ? "Your garage couldn't load" : load == Load.Ready ? "No vehicles yet" : null;
	private string StateDetail() => load == Load.Ready && vehicles.Count == 0 ? "Vehicles you buy appear here." : null;
	private Action RetryAction() => load == Load.Failed ? RequestList : null;

	private void SelectTab( string id )
	{
		if ( id == tab ) return;
		tab = id;
		note = null;
		if ( id is Fleet or Find && load != Load.Loading ) RequestList();
		CountForTab();
	}

	private List<Vehicle> Shown()
	{
		IEnumerable<Vehicle> rows = vehicles;
		var text = query.Trim();
		if ( tab == Find && text.Length > 0 )
			rows = rows.Where( row => NameOf( row ).Contains( text, StringComparison.OrdinalIgnoreCase )
				|| (text.Equals( "parked", StringComparison.OrdinalIgnoreCase ) && row.Parked)
				|| (text.Equals( "active", StringComparison.OrdinalIgnoreCase ) && !row.Parked) );
		return Ordered( rows );
	}

	// Pinned first, then active, then by name, so every tab lists vehicles in the same order.
	private List<Vehicle> Ordered( IEnumerable<Vehicle> rows )
	{
		var pins = DrnPlayerSettings.GaragePins();
		return rows.OrderBy( row => !pins.Contains( row.Id ) ).ThenBy( row => row.Parked ).ThenBy( row => NameOf( row ), StringComparer.OrdinalIgnoreCase ).ToList();
	}

	private static bool Pinned( Vehicle row ) => DrnPlayerSettings.GaragePins().Contains( row.Id );

	private void TogglePin( Vehicle row )
	{
		var pin = !Pinned( row );
		if ( !DrnPlayerSettings.SetGaragePinned( row.Id, pin ) )
			Note( pin ? $"You can pin up to {DrnPlayerSettings.MaxGaragePins} vehicles." : "Couldn't save that. Try again.", bad: true );
	}

	private void Select( Vehicle row )
	{
		selectedId = row.Id == selectedId ? null : row.Id;
		note = null;
		locateRequest?.Dispose();
		locateRequest = null;
	}

	private string NoteClass => noteBad ? "drn-garage-note drn-danger-text" : "drn-garage-note drn-muted";
	private string GuestNoteClass => guestNoteBad ? "drn-garage-note drn-danger-text" : "drn-garage-note drn-muted";

	private void Note( string text, bool bad = false ) { note = text; noteBad = bad; }
	private void Guest( string text, bool bad = false ) { guestNote = text; guestNoteBad = bad; }

	// ── Names and pictures ──────────────────────────────────────────────────────

	/// <summary>The catalog name, or a readable form of the model ID (pack.city_sedan → City sedan).</summary>
	private static string NameOf( Vehicle row )
		=> GarageVehicleArt.NameOf( row.ModelId );

	/// <summary>The muted state line. Two vehicles with the same name get a short number to tell them apart.</summary>
	private string DetailOf( Vehicle row )
	{
		var state = row.Parked ? "Parked" : "Active";
		var name = NameOf( row );
		var twins = vehicles.Where( other => NameOf( other ) == name ).ToList();
		return twins.Count < 2 ? state : $"{state} · No. {twins.FindIndex( other => other.Id == row.Id ) + 1}";
	}

	private static List<Player> Players()
	{
		var local = Connection.Local;
		return Connection.All
			.Where( c => c != null && c != local && c.SteamId.Value != 0 )
			.Select( c => new Player( c.SteamId.Value.ToString( CultureInfo.InvariantCulture ), c.DisplayName ) )
			.GroupBy( p => p.Account ).Select( g => g.First() )
			.OrderBy( p => p.Name, StringComparer.OrdinalIgnoreCase )
			.ToList();
	}

	// ── Fleet requests ──────────────────────────────────────────────────────────

	private Guid Send( string action )
	{
		pending = Guid.NewGuid();
		pendingAction = action;
		sincePending = 0;
		return pending;
	}

	private void RequestList()
	{
		if ( Busy ) return;
		if ( vehicles.Count == 0 ) load = Load.Loading;
		switch ( DrnDevPageState.For( "garage" ) )
		{
			case DrnDevPageState.Forced.Loading: vehicles.Clear(); load = Load.Loading; return; // sends nothing, never times out
			case DrnDevPageState.Forced.Error: vehicles.Clear(); load = Load.Failed; return; // fails at once, with Retry
		}
		// Record the request before sending: the editor dev session can answer inside the call.
		var request = Send( "list" );
		GameManager.RequestGarage( "list", "", request );
	}

	private void ParkOrTakeOut( Vehicle row )
	{
		if ( Busy ) return;
		var action = row.Parked ? "retrieve" : "park";
		Note( row.Parked ? "Taking it out…" : "Parking…" );
		var request = Send( action );
		GameManager.RequestGarage( action, row.Id, request );
	}

	private void Locate( Vehicle row )
	{
		locateRequest?.Dispose();
		locateRequest = null;
		Action<string, int> receive = ( direction, distance ) =>
		{
			locateRequest = null;
			if ( selectedId != row.Id ) return;
			if ( string.IsNullOrEmpty( direction ) ) { Note( "Its location isn't available right now.", bad: true ); return; }
			var meters = (int)MathF.Round( distance * 0.0254f );
			Note( direction == "near" ? "It's right next to you." : $"About {meters} m {DirectionText( direction )}." );
		};
#if SERVER
		var sent = false;
#else
		var sent = row.Parked
			? VehicleActions.TryRequestOwnedParkedLocation( row.Id, receive, out locateRequest )
			: VehicleActions.TryRequestOwnedLocation( row.Id, receive, out locateRequest );
#endif
		Note( sent ? "Finding it…" : "Its location isn't available right now.", bad: !sent );
	}

	private static string DirectionText( string direction ) => direction switch
	{
		"above" => "above you",
		"below" => "below you",
		_ => direction,
	};

	private void LendFrom( Vehicle row )
	{
		lendId = row.Id;
		guestNote = null;
		SelectTab( Guests );
	}

	private void ReceiveGarage( Guid request, string status, string rows )
	{
		if ( request != pending ) return;
		var action = pendingAction;
		pending = Guid.Empty;
		pendingAction = null;

		var parsed = Parse( rows );
		if ( parsed != null && (parsed.Count > 0 || status is "list" or "list_more" or "parked" or "retrieved") )
		{
			vehicles = parsed;
			load = Load.Ready;
			if ( selectedId != null && vehicles.All( row => row.Id != selectedId ) )
			{
				// Stale selection: the vehicle was sold, removed or moved out of this garage since it was picked.
				selectedId = null;
				Note( "That vehicle is no longer in your garage.", bad: false );
			}
			// A full list drops pins for vehicles that are gone, so they never fill the 16 pin slots.
			if ( status == "list" )
				foreach ( var pin in DrnPlayerSettings.GaragePins() )
					if ( vehicles.All( row => row.Id != pin ) ) DrnPlayerSettings.SetGaragePinned( pin, false );
			PickWanted();
		}
		else if ( action == "list" )
		{
			load = vehicles.Count > 0 ? Load.Ready : Load.Failed;
		}

		if ( action is "park" or "retrieve" ) Note( ResultText( status ), bad: status is not ("parked" or "retrieved") );
		CountForTab();
	}

	private static string ResultText( string status ) => status switch
	{
		"parked" => "Parked.",
		"retrieved" => "It's out and ready.",
		"occupied" => "Everyone needs to get out first.",
		"too_far" => "Get closer to the vehicle.",
		"moving" => "Stop the vehicle first.",
		"obstructed" => "Something is in the way.",
		"no_floor" or "steep_ground" => "It needs flat ground.",
		"limit" => "Your garage is full.",
		"one_out" => "Put your other car away first.",
		"unavailable" => "The garage isn't available right now.",
		_ => "The server didn't allow that.",
	};

	/// <summary>Rows are newline-separated instanceId:modelId:active|parked. Null when any row is malformed.</summary>
	private static List<Vehicle> Parse( string rows )
	{
		var list = new List<Vehicle>();
		if ( string.IsNullOrEmpty( rows ) ) return list;
		foreach ( var line in rows.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var parts = line.Split( ':' );
			if ( parts.Length != 3 || parts[0].Length != 32 || parts[2] is not ("active" or "parked") ) return null;
			list.Add( new Vehicle( parts[0], parts[1], parts[2] == "parked" ) );
		}
		return list;
	}

	// ── Guest passes ────────────────────────────────────────────────────────────

	private bool CanLend => !Busy && lendId != null && lendAccount != null
		&& vehicles.Any( row => row.Id == lendId && !row.Parked ) && Players().Any( p => p.Account == lendAccount );

	private void Lend()
	{
		if ( !CanLend ) return;
		Guest( "Giving pass…" );
		lendReview = Send( "lend_review" );
		GameManager.ReviewGuestGrant( lendId, lendAccount, lendMinutes, lendReview );
	}

	private void ReceiveGrantReview( Guid request, Guid token )
	{
		if ( request != pending || pendingAction != "lend_review" ) return;
		pending = Guid.Empty;
		pendingAction = null;
		if ( token == Guid.Empty ) { Guest( "That player can't get a pass for this vehicle.", bad: true ); return; }
		var confirm = Send( "lend" );
		GameManager.ConfirmGuestGrant( lendId, lendAccount, lendMinutes, token, confirm );
	}

	private void ReceiveGuest( Guid request, string status )
	{
		if ( request != pending ) return;
		var action = pendingAction;
		pending = Guid.Empty;
		pendingAction = null;
		var ok = status is "granted" or "short_granted" or "timed_granted" or "returned" or "cleared" or "revoked" or "unshared";
		switch ( action )
		{
			case "lend":
				Guest( ok ? "Pass given." : "The server didn't allow that pass.", bad: !ok );
				if ( ok ) issuedHeld = null;
				break;
			case "issued":
				issuedNote = ok ? null : "The server didn't take the passes back.";
				if ( ok ) issuedHeld = 0;
				break;
			case "borrowed":
				borrowedNote = ok ? null : "The server didn't take the vehicles back.";
				if ( ok ) borrowedHeld = 0;
				break;
		}
		CountForTab();
	}

	// How many passes each side holds, read quietly when its tab opens; null until known.
	private int? issuedHeld, borrowedHeld;

	private void CountForTab()
	{
		if ( Busy ) return;
		if ( tab == Guests && issuedHeld == null ) GameManager.ReadIssuedRevocation( Send( "issued_count" ) );
		else if ( tab == Borrowed && borrowedHeld == null ) GameManager.ReadBorrowedReturn( Send( "borrowed_count" ) );
	}

	private void ReviewIssued()
	{
		if ( Busy ) return;
		issuedNote = null;
		GameManager.ReadIssuedRevocation( Send( "issued_review" ) );
	}

	private void ReceiveIssuedReview( Guid request, Guid token, int count )
	{
		if ( request != pending || pendingAction is not ("issued_review" or "issued_count") ) return;
		var counting = pendingAction == "issued_count";
		pending = Guid.Empty;
		pendingAction = null;
		issuedHeld = token == Guid.Empty ? 0 : count;
		if ( counting )
		{
			// Only the count was wanted: close the review at once.
			if ( token != Guid.Empty ) GameManager.AbandonIssuedRevocation( token );
			return;
		}
		issuedToken = token;
		issuedCount = count;
	}

	private void ConfirmIssued()
	{
		if ( Busy || issuedToken == Guid.Empty ) return;
		var token = issuedToken;
		issuedToken = Guid.Empty;
		GameManager.ConfirmIssuedRevocation( token, Send( "issued" ) );
	}

	private void AbandonIssued()
	{
		if ( issuedToken != Guid.Empty ) GameManager.AbandonIssuedRevocation( issuedToken );
		issuedToken = Guid.Empty;
	}

	private void ReviewBorrowed()
	{
		if ( Busy ) return;
		borrowedNote = null;
		GameManager.ReadBorrowedReturn( Send( "borrowed_review" ) );
	}

	private void ReceiveBorrowedReview( Guid request, Guid token, int count )
	{
		if ( request != pending || pendingAction is not ("borrowed_review" or "borrowed_count") ) return;
		var counting = pendingAction == "borrowed_count";
		pending = Guid.Empty;
		pendingAction = null;
		borrowedHeld = token == Guid.Empty ? 0 : count;
		if ( counting )
		{
			if ( token != Guid.Empty ) GameManager.AbandonBorrowedReturn( token );
			return;
		}
		borrowedToken = token;
		borrowedCount = count;
	}

	private void ConfirmBorrowed()
	{
		if ( Busy || borrowedToken == Guid.Empty ) return;
		var token = borrowedToken;
		borrowedToken = Guid.Empty;
		GameManager.ConfirmBorrowedReturn( token, Send( "borrowed" ) );
	}

	private void AbandonBorrowed()
	{
		if ( borrowedToken != Guid.Empty ) GameManager.AbandonBorrowedReturn( borrowedToken );
		borrowedToken = Guid.Empty;
	}

	// ── Events ──────────────────────────────────────────────────────────────────

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.GarageReply += ReceiveGarage;
		GameManager.GarageGuestReply += ReceiveGuest;
		GameManager.GuestGrantReviewReply += ReceiveGrantReview;
		GameManager.IssuedRevocationReply += ReceiveIssuedReview;
		GameManager.BorrowedReturnReply += ReceiveBorrowedReview;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.GarageReply -= ReceiveGarage;
		GameManager.GarageGuestReply -= ReceiveGuest;
		GameManager.GuestGrantReviewReply -= ReceiveGrantReview;
		GameManager.IssuedRevocationReply -= ReceiveIssuedReview;
		GameManager.BorrowedReturnReply -= ReceiveBorrowedReview;
#endif
	}

	protected override int BuildHash() => HashCode.Combine(
		HashCode.Combine( tab, query, load, selectedId, note, noteBad, pending, DrnPlayerSettings.Revision ),
		HashCode.Combine( vehicles.Count, vehicles.Count( row => row.Parked ), lendId, lendAccount, lendMinutes, guestNote ),
		HashCode.Combine( issuedToken, issuedNote, borrowedToken, borrowedNote, Connection.All.Count, issuedHeld, borrowedHeld ) );
}
