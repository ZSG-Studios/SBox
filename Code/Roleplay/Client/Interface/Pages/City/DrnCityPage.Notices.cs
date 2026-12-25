using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The City page's Notices tab. Replaces the old CityNotices window. Local notices are read from
/// the mounted packs. Every city request goes through the same host-checked call the old window used, and its
/// answer arrives as a private reply.</summary>
public partial class DrnCityPage
{
	private const string Overview = "overview", NoticesTab = "notices";
	private const string EventCard = "event", BoardCard = "board";

	private enum NoticeLoad { NotRead, Ready, Invalid, ReadFailed }

	private string tab = Overview;
	private static string pendingTab;
	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void ForgetScene() => livePage = null;

	private static DrnCityPage livePage;

	private NoticeLoad noticeLoad = NoticeLoad.NotRead;
	private IReadOnlyList<NoticeboardDefinition> mountedNotices = Array.Empty<NoticeboardDefinition>();
	private IReadOnlyList<NoticeboardDefinition> shownNotices = Array.Empty<NoticeboardDefinition>();
	private string noticeQuery = "";
	private string chosenNotice;
	private bool confirmVolunteer;

	/// <summary>Opens the M menu on City's Notices tab, from idle only. Used by rp_notices and the API.</summary>
	internal static bool OpenNotices()
	{
		pendingTab = NoticesTab;
		// Already on City: the page picks the tab up on its next tick.
		if ( livePage.IsValid() && !livePage.IsDeleting ) return true;
		if ( DrnMenu.ShowPage( "city" ) ) return true;
		pendingTab = null;
		return false;
	}

	private void TakePendingTab()
	{
		if ( pendingTab is not { } want ) return;
		pendingTab = null;
		SelectTab( want );
	}

	private IReadOnlyList<DrnTabs.Tab> Tabs() =>
	[
		new( Overview, "Overview", "account_balance" ),
		new( GovernmentTab, "Government", "gavel" ),
		new( PlacesTab, "Places", "place" ),
		new( MapTab, "Map", "map" ),
		new( BudgetTab, "Budget", "savings" ),
		new( PermitsTab, "Permits", "badge" ),
		new( NoticesTab, "Notices", "push_pin" ),
	];

	private void SelectTab( string id )
	{
		if ( id is not (Overview or GovernmentTab or PlacesTab or MapTab or BudgetTab or PermitsTab or NoticesTab) ) return;
		if ( id == tab ) return;
		tab = id;
		confirmVolunteer = false;
		// Read again while there are none: packs may still have been mounting.
		if ( tab == NoticesTab && (noticeLoad == NoticeLoad.NotRead || mountedNotices.Count == 0) ) ReadNotices();
		if ( tab is PlacesTab or MapTab ) OpenPlaces();
		if ( tab == BudgetTab ) OpenBudget();
		if ( tab is GovernmentTab or PermitsTab ) OpenGovernment();
		confirmRepeal = null;
		page?.ScrollToTop();
		Changed();
	}

	// ---- Local notices (mounted packs; works offline) ----

	private void ReadNotices()
	{
		mountedNotices = Array.Empty<NoticeboardDefinition>();
		try
		{
			if ( NoticeboardCatalog.TryDiscover( Array.Empty<NoticeboardDefinition>(), out var found, out var error ) )
			{
				mountedNotices = found;
				noticeLoad = NoticeLoad.Ready;
			}
			else
				noticeLoad = error is "Noticeboard discovery failed." or "Missing noticeboard definitions."
					? NoticeLoad.ReadFailed : NoticeLoad.Invalid;
		}
		catch ( Exception )
		{
			noticeLoad = NoticeLoad.ReadFailed;
		}
		FilterNotices( noticeQuery );
	}

	private void RetryNotices()
	{
		ReadNotices();
		Changed();
	}

	private void FilterNotices( string query )
	{
		noticeQuery = query ?? "";
		var text = noticeQuery.Trim();
		shownNotices = text.Length == 0 ? mountedNotices : mountedNotices.Where( notice =>
			(notice.Heading ?? "").Contains( text, StringComparison.OrdinalIgnoreCase ) ||
			(notice.Id ?? "").Contains( text, StringComparison.OrdinalIgnoreCase ) ).ToArray();
		Changed();
	}

	private void ChooseNotice( string id )
	{
		chosenNotice = chosenNotice == id ? null : id;
		Changed();
	}

	private NoticeboardDefinition? ChosenNotice()
	{
		foreach ( var notice in shownNotices )
			if ( notice.Id == chosenNotice ) return notice;
		return null;
	}

	private bool ShowNoticeSearch => tab == NoticesTab && noticeLoad == NoticeLoad.Ready && mountedNotices.Count > 1;

	private string NoticesStateTitle() => noticeLoad switch
	{
		NoticeLoad.Invalid => "Local notices are broken",
		NoticeLoad.ReadFailed => "Local notices didn't load",
		_ when mountedNotices.Count == 0 => "No local notices",
		_ => "Nothing matches",
	};

	private string NoticesStateDetail() => noticeLoad switch
	{
		NoticeLoad.Invalid => "A notice pack has an invalid or duplicate notice.",
		NoticeLoad.ReadFailed => "The notice packs may still be loading.",
		_ when mountedNotices.Count == 0 => "This server has no notice packs.",
		_ => "Try another title.",
	};

	private bool NoticesCanRetry => noticeLoad is NoticeLoad.Invalid or NoticeLoad.ReadFailed || mountedNotices.Count == 0;

	// A server without notice packs gets no empty card.
	private bool ShowLocalNotices => !(noticeLoad == NoticeLoad.Ready && mountedNotices.Count == 0);

	// ---- City event and boards (host requests; answers arrive as private replies) ----

	private enum EventAsk { Venue, Attendance, Join, Wait, Leave, MyResult, Withdraw }

	private void AskVolunteer()
	{
		if ( !Connected() ) { Note( EventCard, false ); return; }
		confirmVolunteer = true;
		Changed();
	}

	private void CancelVolunteer()
	{
		confirmVolunteer = false;
		Changed();
	}

	private void ConfirmVolunteer()
	{
		confirmVolunteer = false;
		var connected = Connected();
		if ( connected ) GameManager.ScreenRoleplayCommand( "volunteer" );
		Note( EventCard, connected );
	}

	private void WithdrawVolunteer()
	{
		confirmVolunteer = false;
		var connected = Connected();
		if ( connected ) GameManager.ScreenRoleplayCommand( "unvolunteer" );
		Note( EventCard, connected );
	}

	private void Ask( EventAsk ask )
	{
		confirmVolunteer = false;
		Note( EventCard, SendEventAsk( ask ) );
	}

	// One picker and one button instead of a button per request.
	private static readonly (string Id, string Label, string Icon)[] EventActions =
	{
		("read", "Read the current event", "event"),
		("venue", "Ask where to meet", "place"),
		("check", "Check my seat", "event_seat"),
		("join", "Join", "how_to_reg"),
		("wait", "Join the waiting list", "hourglass_empty"),
		("leave", "Leave the event", "logout"),
		("volunteer", "Volunteer for the draw", "volunteer_activism"),
		("result", "My volunteer result", "fact_check"),
		("withdraw", "Withdraw from the draw", "undo"),
	};

	private string eventAction = "read";

	private void ChooseEventAction( string id )
	{
		if ( !EventActions.Any( x => x.Id == id ) ) return;
		eventAction = id;
		Changed();
	}

	private void SendEventAction( CivicViewer viewer )
	{
		switch ( eventAction )
		{
			case "read": ReadEvent(); break;
			case "venue": Ask( EventAsk.Venue ); break;
			case "check": Ask( EventAsk.Attendance ); break;
			case "join": Ask( EventAsk.Join ); break;
			case "wait": Ask( EventAsk.Wait ); break;
			case "leave": Ask( EventAsk.Leave ); break;
			case "volunteer": ReviewVolunteer( viewer ); break;
			case "result": Ask( EventAsk.MyResult ); break;
			case "withdraw": if ( !confirmVolunteer && VolunteerCurrent( viewer ) ) WithdrawVolunteer(); break;
		}
		Changed();
	}

#if SERVER
	private static bool SendEventAsk( EventAsk ask ) => false;
	private void ReadNearbyBoard() { }
#else
	private static bool SendEventAsk( EventAsk ask ) => ask switch
	{
		EventAsk.Venue => DarkRPNext.Api.CityGuide.TryRequestEventVenue( false ),
		EventAsk.Attendance => DarkRPNext.Api.CityGuide.TryRequestEventAttendance( false ),
		EventAsk.Join => DarkRPNext.Api.CityGuide.TryJoinCityEvent( false ),
		EventAsk.Wait => DarkRPNext.Api.CityGuide.TryRequestEventWaitlist( false ),
		EventAsk.Leave => DarkRPNext.Api.CityGuide.TryLeaveCityEvent( false ),
		EventAsk.MyResult => DarkRPNext.Api.CityGuide.TryRequestVolunteerStatus(),
		_ => false,
	};

	private void ReadNearbyBoard() => Note( BoardCard, DarkRPNext.Api.CityGuide.TryRequestNearbyNotice() );
#endif
}
