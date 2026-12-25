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
	private CityOverlay.Audience fleetOwner;
	private long fleetAccount;
	private bool needsFleet;

	private bool CurrentFleet() => fleetOwner?.IsBound == true && fleetOwner.Local.SteamId.Value == fleetAccount;

	private void SyncFleet()
	{
		if ( CurrentFleet() ) return;
		if ( fleetOwner != null )
		{
			fleetOwner = null;
			countQueued = false;
			nextCount = reviewDeadline = 0;
			pending = issuedToken = borrowedToken = grantToken = Guid.Empty;
			lendReview = null;
			pendingAction = selectedId = wantedId = lendId = lendAccount = note = guestNote = null;
			issuedHeld = borrowedHeld = null;
			issuedCount = borrowedCount = 0;
			query = "";
			tab = Fleet;
			load = Load.Loading;
			vehicles = new();
			autoPicked = false;
			locateRequest?.Dispose();
			locateRequest = null;
		}
		if ( Connection.Local is not { } local || !CityOverlay.HasSession( GameManager.Current, local.Id ) ) return;
		fleetOwner = new( GameManager.Current, local, local.Id );
		fleetAccount = local.SteamId.Value;
		needsFleet = true;
	}

	private bool Listed( Vehicle row ) => CurrentFleet() && vehicles.Any( item => ReferenceEquals( item, row ) );
	private bool CurrentSelection( Vehicle row ) => Listed( row ) && selectedId == row.Id;
	// A request under way ("Parking…"); its result goes to DrnNotify.
	private string note;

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
	private sealed record Grant( Guid Request, Vehicle Car, Connection Guest, Guid Recipient, string Account, int Minutes );
	private Grant lendReview;
	private Guid grantToken;
	private string guestNote;

	private Guid issuedToken, borrowedToken;
	private double reviewDeadline, nextCount;
	private bool countQueued;

	private void RefreshPasses()
	{
		if ( !CurrentFleet() ) return;
		// Leaving the tab retires an in-flight confirmation even if we return before its reply.
		if ( pendingAction == "issued_review" ) pendingAction = "issued_count";
		if ( pendingAction == "borrowed_review" ) pendingAction = "borrowed_count";
		AbandonIssued();
		AbandonBorrowed();
		issuedHeld = borrowedHeld = null;
		countQueued = false;
	}

	private void ReloadGarage()
	{
		if ( Busy || !CurrentFleet() ) return;
		RefreshPasses();
		RequestList();
	}

	private void ExpireReview()
	{
		if ( (issuedToken == Guid.Empty && borrowedToken == Guid.Empty) || RealTime.NowDouble < reviewDeadline ) return;
		RefreshPasses();
		CountForTab();
	}
	private int issuedCount, borrowedCount;

#if !SERVER
	private bool subscribed;
#endif

	public DrnGaragePage()
	{
		AddClass( "drn-garage-page" );
		SyncFleet();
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
		CancelLendReview();
		Unsubscribe();
		SyncFleet();
		locateRequest?.Dispose();
		if ( issuedToken != Guid.Empty ) GameManager.AbandonIssuedRevocation( issuedToken );
		if ( borrowedToken != Guid.Empty ) GameManager.AbandonBorrowedReturn( borrowedToken );
		base.OnDeleted();
	}

	public override void Tick()
	{
		base.Tick();
		SyncFleet();
		if ( !CurrentFleet() ) return;
		if ( needsFleet ) RequestList();
		// Open on a vehicle, not an empty panel. Once per fleet, so clicking the chosen row still clears it.
		if ( !autoPicked && selectedId == null && vehicles.Count > 0 )
		{
			autoPicked = true;
			selectedId = Ordered( vehicles )[0].Id;
		}
		if ( lendReview != null ) AdvanceGrant();
		ExpireReview();
		if ( countQueued && !Busy && RealTime.NowDouble >= nextCount ) CountForTab();
		if ( devRevision != DrnDevPageState.Revision )
		{
			// A force changed: drop what is shown and reload, so the forced state (or Retry after "off") is seen.
			devRevision = DrnDevPageState.Revision;
			pending = Guid.Empty;
			pendingAction = null;
			vehicles.Clear();
			selectedId = null;
			autoPicked = false;
			RequestList();
		}
		if ( pending == Guid.Empty || sincePending < ReplyTimeout ) return;
		var action = pendingAction;
		pending = Guid.Empty;
		pendingAction = null;
		if ( action == "list" && vehicles.Count == 0 ) load = Load.Failed;
		else if ( action is not ("issued_count" or "borrowed_count") )
		{
			if ( action is "lend" or "lend_review" ) guestNote = null;
			else note = null;
			DrnNotify.Show( DrnNotifyKind.Error, "The server didn't answer. Try again.", key: "garage" );
		}
	}

	private bool Busy => pending != Guid.Empty;

	private bool autoPicked;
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
	private string StateTitle() => load == Load.Failed ? "Your garage didn't load" : load == Load.Ready ? "No vehicles yet" : null;
	private string StateDetail() => load == Load.Failed ? "No vehicle list came back from the server."
		: load == Load.Ready && vehicles.Count == 0 ? "Vehicles you buy appear here." : null;
	private Action RetryAction() => load == Load.Failed ? RequestList : null;

	private void SelectTab( string id )
	{
		if ( !CurrentFleet() || id == tab ) return;
		CancelLendReview();
		RefreshPasses();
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
		if ( !CurrentSelection( row ) ) return;
		var pin = !Pinned( row );
		if ( !DrnPlayerSettings.SetGaragePinned( row.Id, pin ) )
			Warn( pin ? $"You can pin up to {DrnPlayerSettings.MaxGaragePins} vehicles." : "Couldn't save that. Try again." );
	}

	private void Select( Vehicle row )
	{
		if ( !Listed( row ) ) return;
		selectedId = row.Id == selectedId ? null : row.Id;
		note = null;
		locateRequest?.Dispose();
		locateRequest = null;
	}

	private static void Warn( string text ) => DrnNotify.Show( DrnNotifyKind.Warning, text, key: "garage" );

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
		nextCount = RealTime.NowDouble + 0.3;
		sincePending = 0;
		return pending;
	}

	private void RequestList()
	{
		if ( Busy || !CurrentFleet() ) return;
		needsFleet = false;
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
		if ( !CurrentSelection( row ) ) return;
		if ( Busy ) return;
		var action = row.Parked ? "retrieve" : "park";
		note = row.Parked ? "Taking it out…" : "Parking…";
		var request = Send( action );
		GameManager.RequestGarage( action, row.Id, request );
	}

	private void Locate( Vehicle row )
	{
		if ( !CurrentSelection( row ) ) return;
		locateRequest?.Dispose();
		locateRequest = null;
		Action<string, int> receive = ( direction, distance ) =>
		{
			locateRequest = null;
			if ( !CurrentSelection( row ) ) return;
			note = null;
			if ( string.IsNullOrEmpty( direction ) ) { Warn( "Its location isn't available right now." ); return; }
			var meters = (int)MathF.Round( distance * 0.0254f );
			DrnNotify.Show( DrnNotifyKind.Info, direction == "near" ? "It's right next to you." : $"About {meters} m {DirectionText( direction )}.", key: "garage" );
		};
		// Set before asking: the answer can arrive inside the call.
		note = "Finding it…";
#if SERVER
		var sent = false;
#else
		var sent = row.Parked
			? VehicleActions.TryRequestOwnedParkedLocation( row.Id, receive, out locateRequest )
			: VehicleActions.TryRequestOwnedLocation( row.Id, receive, out locateRequest );
#endif
		if ( sent ) return;
		note = null;
		Warn( "Its location isn't available right now." );
	}

	private static string DirectionText( string direction ) => direction switch
	{
		"above" => "above you",
		"below" => "below you",
		_ => direction,
	};

	private void LendFrom( Vehicle row )
	{
		if ( !CurrentSelection( row ) ) return;
		lendId = row.Id;
		guestNote = null;
		SelectTab( Guests );
	}

	private void ReceiveGarage( Guid request, string status, string rows )
	{
		if ( !CurrentFleet() || request == Guid.Empty || request != pending ) return;
		var action = pendingAction;
		pending = Guid.Empty;
		pendingAction = null;

		var parsed = Parse( rows );
		if ( parsed != null && (parsed.Count > 0 || status is "list" or "list_more" or "parked" or "retrieved") )
		{
			vehicles = parsed;
			if ( lendId != null && !vehicles.Any( row => row.Id == lendId && !row.Parked ) ) lendId = null;
			load = Load.Ready;
			if ( selectedId != null && vehicles.All( row => row.Id != selectedId ) )
			{
				// Stale selection: the vehicle was sold, removed or moved out of this garage since it was picked.
				selectedId = null;
				note = null;
				DrnNotify.Show( DrnNotifyKind.Info, "That vehicle is no longer in your garage.", key: "garage" );
			}
			// A full list drops pins for vehicles that are gone, so they never fill the 16 pin slots. Not in the editor
			// dev session: its fleet is made up, and pruning against it would delete this PC's real saved pins.
			if ( status == "list" && !DrnDevSession.Active )
				foreach ( var pin in DrnPlayerSettings.GaragePins() )
					if ( vehicles.All( row => row.Id != pin ) ) DrnPlayerSettings.SetGaragePinned( pin, false );
			PickWanted();
		}
		else if ( action == "list" )
		{
			load = vehicles.Count > 0 ? Load.Ready : Load.Failed;
		}

		if ( action is "park" or "retrieve" )
		{
			note = null;
			DrnNotify.Show( status is "parked" or "retrieved" ? DrnNotifyKind.Success : DrnNotifyKind.Warning, ResultText( status ), key: "garage" );
		}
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

	private bool CanLend => CurrentFleet() && !Busy && lendId != null && lendAccount != null
		&& vehicles.Any( row => row.Id == lendId && !row.Parked ) && Players().Any( p => p.Account == lendAccount );

	private void Lend()
	{
		if ( !CanLend || tab != Guests || !IsVisible || IsDeleting ) return;
		var car = vehicles.First( row => row.Id == lendId );
		var guest = GuestConnection( lendAccount );
		if ( guest == null ) return;
		guestNote = "Giving pass…";
		var review = new Grant( Send( "lend_review" ), car, guest, guest.Id, lendAccount, lendMinutes );
		lendReview = review;
		grantToken = Guid.Empty;
		GameManager.ReviewGuestGrant( car.Id, review.Account, review.Minutes, review.Request );
	}

	private static Connection GuestConnection( string account )
	{
		var matches = Connection.All.Where( c => c is { IsActive: true } && !ReferenceEquals( c, Connection.Local )
			&& c.SteamId.Value.ToString( CultureInfo.InvariantCulture ) == account ).Take( 2 ).ToArray();
		return matches.Length == 1 ? matches[0] : null;
	}

	private void CancelLendReview()
	{
		if ( lendReview == null ) return;
		if ( pending == lendReview.Request && pendingAction == "lend_review" )
		{
			pending = Guid.Empty;
			pendingAction = null;
			guestNote = null;
		}
		lendReview = null;
		grantToken = Guid.Empty;
	}

	private void ReceiveGrantReview( Guid request, Guid token )
	{
		if ( lendReview == null || request != lendReview.Request || request != pending ||
			pendingAction != "lend_review" || grantToken != Guid.Empty ) return;
		grantToken = token;
		AdvanceGrant();
		if ( token == Guid.Empty && lendReview != null )
		{
			CancelLendReview();
			Warn( "That player can't get a pass for this vehicle." );
		}
	}

	private void AdvanceGrant()
	{
		var review = lendReview;
		if ( review == null ) return;
		if ( IsDeleting || !IsVisible || tab != Guests || pending != review.Request || pendingAction != "lend_review"
			|| !Listed( review.Car ) || review.Car.Parked || review.Car.Id != lendId
			|| review.Account != lendAccount || review.Minutes != lendMinutes
			|| !ReferenceEquals( GuestConnection( review.Account ), review.Guest ) || review.Guest.Id != review.Recipient )
		{
			CancelLendReview();
			return;
		}
		if ( sincePending >= ReplyTimeout )
		{
			CancelLendReview();
			DrnNotify.Show( DrnNotifyKind.Error, "The server didn't answer. Try again.", key: "garage" );
			return;
		}
		// The review and confirmation share the host's 250 ms request interval.
		if ( grantToken == Guid.Empty || RealTime.NowDouble < nextCount ) return;
		var token = grantToken;
		grantToken = Guid.Empty;
		lendReview = null;
		var confirm = Send( "lend" );
		GameManager.ConfirmGuestGrant( review.Car.Id, review.Account, review.Minutes, token, confirm );
	}

	private void ReceiveGuest( Guid request, string status )
	{
		if ( !CurrentFleet() || request == Guid.Empty || request != pending ) return;
		var action = pendingAction;
		pending = Guid.Empty;
		pendingAction = null;
		var ok = status is "granted" or "short_granted" or "timed_granted" or "returned" or "cleared" or "revoked" or "unshared";
		switch ( action )
		{
			case "lend":
				guestNote = null;
				DrnNotify.Show( ok ? DrnNotifyKind.Success : DrnNotifyKind.Warning, ok ? "Pass given." : "The server didn't allow that pass.", key: "garage" );
				if ( ok ) issuedHeld = null;
				break;
			case "issued":
				if ( !ok ) Warn( "The server didn't take the passes back." );
				issuedHeld = null;
				break;
			case "borrowed":
				if ( !ok ) Warn( "The server didn't take the vehicles back." );
				borrowedHeld = null;
				break;
		}
		CountForTab();
	}

	// How many passes each side holds, read quietly when its tab opens; null until known.
	private int? issuedHeld, borrowedHeld;

	private void CountForTab()
	{
		countQueued = false;
		if ( !CurrentFleet() || tab is not (Guests or Borrowed) ) return;
		if ( Busy || RealTime.NowDouble < nextCount ) { countQueued = true; return; }
		if ( tab == Guests && issuedHeld == null ) GameManager.ReadIssuedRevocation( Send( "issued_count" ) );
		else if ( tab == Borrowed && borrowedHeld == null ) GameManager.ReadBorrowedReturn( Send( "borrowed_count" ) );
	}

	private void ReviewIssued()
	{
		if ( !CurrentFleet() || tab != Guests || Busy || issuedToken != Guid.Empty ) return;
		reviewDeadline = RealTime.NowDouble + 10;
		GameManager.ReadIssuedRevocation( Send( "issued_review" ) );
	}

	private void ReceiveIssuedReview( Guid request, Guid token, int count )
	{
		if ( !CurrentFleet() || request == Guid.Empty || request != pending || pendingAction is not ("issued_review" or "issued_count") ) return;
		var counting = pendingAction == "issued_count";
		pending = Guid.Empty;
		pendingAction = null;
		if ( tab != Guests || sincePending >= ReplyTimeout )
		{
			if ( token != Guid.Empty ) GameManager.AbandonIssuedRevocation( token );
			CountForTab();
			return;
		}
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

	private void ConfirmIssued( Guid shown )
	{
		if ( !CurrentFleet() || tab != Guests || Busy || shown == Guid.Empty || shown != issuedToken ) return;
		if ( RealTime.NowDouble >= reviewDeadline ) { ExpireReview(); return; }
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
		if ( !CurrentFleet() || tab != Borrowed || Busy || borrowedToken != Guid.Empty ) return;
		reviewDeadline = RealTime.NowDouble + 10;
		GameManager.ReadBorrowedReturn( Send( "borrowed_review" ) );
	}

	private void ReceiveBorrowedReview( Guid request, Guid token, int count )
	{
		if ( !CurrentFleet() || request == Guid.Empty || request != pending || pendingAction is not ("borrowed_review" or "borrowed_count") ) return;
		var counting = pendingAction == "borrowed_count";
		pending = Guid.Empty;
		pendingAction = null;
		if ( tab != Borrowed || sincePending >= ReplyTimeout )
		{
			if ( token != Guid.Empty ) GameManager.AbandonBorrowedReturn( token );
			CountForTab();
			return;
		}
		borrowedHeld = token == Guid.Empty ? 0 : count;
		if ( counting )
		{
			if ( token != Guid.Empty ) GameManager.AbandonBorrowedReturn( token );
			return;
		}
		borrowedToken = token;
		borrowedCount = count;
	}

	private void ConfirmBorrowed( Guid shown )
	{
		if ( !CurrentFleet() || tab != Borrowed || Busy || shown == Guid.Empty || shown != borrowedToken ) return;
		if ( RealTime.NowDouble >= reviewDeadline ) { ExpireReview(); return; }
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

	protected override int BuildHash()
	{
		SyncFleet();
		return HashCode.Combine(
			HashCode.Combine( tab, query, load, selectedId, note, pending, DrnPlayerSettings.Revision ),
			HashCode.Combine( fleetOwner, vehicles, lendId, lendAccount, lendMinutes, guestNote ),
			HashCode.Combine( issuedToken, borrowedToken, Connection.All.Count, issuedHeld, borrowedHeld ) );
	}
}
