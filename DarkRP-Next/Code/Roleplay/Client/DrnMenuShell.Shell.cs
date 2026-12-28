using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// The M-menu shell: every rail destination renders inside the Home frame, next to the rail.
// A destination mounts its Drn<Name>Page or a short placeholder.
// The old topic bodies are never shown for these destinations, in any language.
public partial class DrnMenuShell
{
	/// <summary>Rail ids, in rail order. Pages receive the same ids through their Navigate parameter.</summary>
	internal static readonly string[] ShellIds =
		["inventory", "jobs", "shop", "property", "garage", "city", "payments", "reports", "character", "messages", "party", "business", "services", "help", "settings"];

	// The open destination belongs to one visit: a new visit (reopening the menu) starts on Home.
	private (TopicVisit Visit, string Id)? shell;

	private string ShellPage => shell is { } open && open.Visit != null && open.Visit == visit && atHome ? open.Id : null;

	private static string ShellId( int route ) => route switch
	{
		1 => "inventory",
		0 => "jobs",
		2 => "shop",
		3 => "property",
		4 => "garage",
		6 => "city",
		8 => "payments",
		7 => "reports",
		5 => "character",
		9 => "help",
		PadColors => "settings",
		_ => null
	};

	// Old topics that are now rail destinations.
	private static string RailTopic( int index ) => index switch
	{
		Jobs => "jobs",
		Inventory => "inventory",
		Shop => "shop",
		Property => "property",
		Payments => "payments",
		Voting => "city",
		Reports => "reports",
		// No old DrnMenuShell body is reachable: the courier status lives on Jobs; builder sharing in Help · Building guide.
		Courier => "jobs",
		2 => "help",
		_ => null
	};

	// Business: for every player once UI Commerce's DrnBusinessPage is compiled in. The page handles each case itself
	// (staff, invites, founding a custom business, "No business yet"). The list is asked for once per menu opening; the host also pushes changes.
#if SERVER
	private static bool BusinessRailShown => false;
	private bool BusinessRail( TopicVisit source ) => false;
	private static bool ServicesRailShown => false;
	private static bool PartyRailShown => false;
	private static bool MessagesRailShown => false;
#else
	// Hidden until the server has answered, so a page it switched off never flashes up as the menu opens.
	private static bool RailSystemOn( string id ) => !GameManager.MenuSystemPending( id ) && !GameManager.MenuSystemOff( id );

	// Party: for every player once the Parties role's DrnPartyPage is compiled in.
	private static bool PartyRailShown => DrnMenuPageHost.Exists( "party" ) && RailSystemOn( "party" );
	// Messages (mail, bulletin boards): for every player once Communication's DrnMessagesPage is compiled in.
	private static bool MessagesRailShown => DrnMenuPageHost.Exists( "messages" );
	// Services (taxi, garage, courier): for every player once the Services role's DrnServicesPage is compiled in.
	private static bool ServicesRailShown => DrnMenuPageHost.Exists( "services" ) && RailSystemOn( "services" );
	private TopicVisit businessAsked;
	private static bool BusinessRailShown => DrnMenuPageHost.Exists( "business" ) && RailSystemOn( "business" );

	private bool BusinessRail( TopicVisit source )
	{
		if ( source != null && businessAsked != source )
		{
			businessAsked = source;
			GameManager.RequestMyBusinesses();
			GameManager.RequestMenuSystems();
		}
		return BusinessRailShown;
	}
#endif

	// Addon pages (H2-21, Rp.Ui.TryRegisterTab): rail id is the tab's Key, "pack.id", which always has a dot and so never
	// meets a ShellIds entry. They sit after the built-in entries, before Help and Settings, in registration order.
	// The registry lives in the Api (client build only); DrnMenuShell.Addons.cs fills these in. Without it they compile away.
	static partial void AddonKnown( string id, ref bool shown );
	static partial void AddonEntries( ref IEnumerable<(string Key, string Title, string Icon)> tabs );
	static partial void AddonStamp( ref int revision );

	private static bool AddonShown( string id )
	{
		var shown = false;
		if ( id != null && id.Contains( '.' ) ) AddonKnown( id, ref shown );
		return shown;
	}

	private static IEnumerable<(string Key, string Title, string Icon)> AddonRail()
	{
		IEnumerable<(string Key, string Title, string Icon)> tabs = [];
		AddonEntries( ref tabs );
		return tabs;
	}

	/// <summary>Bumped whenever an addon tab is added or removed; part of the shell's render hash.</summary>
	internal static int AddonRevision
	{
		get
		{
			var revision = 0;
			AddonStamp( ref revision );
			return revision;
		}
	}

	/// <summary>A built-in rail id, or a registered addon tab's key.</summary>
	private static bool IsShellId( string id ) => ShellIds.Contains( id ) || AddonShown( id );

	// Rail order, Home first: built-in entries, then addon tabs, then Help and Settings.
	private static IEnumerable<string> RailOrderIds() =>
		ShellIds.Where( id => id is not ("help" or "settings") ).Prepend( "home" )
			.Concat( AddonRail().Select( tab => tab.Key ) ).Concat( ["help", "settings"] );

	private bool ShellActive( string id ) => id == "settings" ? editingColors != null : ShellPage == id && editingColors == null;

	// Equipment is part of the Inventory page (UI Inventory 109023d): older callers asking for it land there.
	private static string PageId( string id ) => id == "equipment" ? "inventory" : id;

	/// <summary>Switch the shell to a rail id, or "home". Ignored unless this menu is showing Home's frame.</summary>
	private void Navigate( TopicVisit source, string id )
	{
		id = PageId( id );
		if ( !atHome || source == null || source != visit || !CanNavigate( source ) || Input.EscapePressed ||
			InputFocus.Current is TextEntry || InputFocus.Next is TextEntry || !ReferenceEquals( ActiveOverlay( Scene ), this ) ) return;
		if ( id != "home" && !IsShellId( id ) ) return;
		if ( id == "business" && !BusinessRailShown ) return;
		if ( id == "services" && !ServicesRailShown ) return;
		if ( id == "party" && !PartyRailShown ) return;
		if ( id == "messages" && !MessagesRailShown ) return;
		if ( workspaceVisit != null ) return;
		// A repeated route has no work unless it must retire a breadcrumb or leave Settings.
		if ( homeTrail == null && (editingColors != null ? "settings" : ShellPage ?? "home") == id ) return;
		if ( id == "settings" )
		{
			shell = null;
			if ( editingColors == null ) editingColors = new ColorSession();
		}
		else
		{
			RetireColors();
			shell = id == "home" ? null : (source, id);
		}
		homeTrail = null;
		StateHasChanged();
	}

	// Bookmarks, shortcuts and older callers can still choose a rail topic. Show it in the shell instead.
	private static string pageRequest;
	private static int pageRequestFrames;

	/// <summary>Opens the M menu from idle on a rail page (ShellIds) or "home". Never toggles a menu closed.</summary>
	internal static bool TryOpenPage( string id )
	{
		id = PageId( id );
		if ( (id != "home" && !IsShellId( id )) ) return false;
#if SERVER
		return false;
#else
		// A system the server switched off has no page: no key, command or NPC opens the menu for it.
		if ( GameManager.MenuSystemOff( id ) ) return false;
		pageRequest = null;
		if ( !OpenFromIdle<DrnMenuShell>( Toggle ) ) return false;
		pageRequest = id;
		pageRequestFrames = 0;
		return true;
#endif
	}

	/// <summary>Shows a rail page whether the M menu is idle (opens it, as TryOpenPage) or already open (switches it).
	/// False when the id is unknown, another screen is open, or the open menu cannot take input now.</summary>
	internal static bool ShowPage( string id )
	{
		id = PageId( id );
		if ( (id != "home" && !IsShellId( id )) ) return false;
#if SERVER
		return false;
#else
		if ( GameManager.MenuSystemOff( id ) ) return false;
		if ( ActiveOverlay( Game.ActiveScene ) is DrnMenuShell open )
		{
			if ( open.workspaceVisit != null || !open.CanInteract() ) return false;
			open.SwitchToPage( id );
			return true;
		}
		return TryOpenPage( id );
#endif
	}

	// From inside the menu (an old topic body): switch this open menu to a rail page. Idle routes use TryOpenPage,
	// which never replaces another screen.
	private void SwitchToPage( string id )
	{
		id = PageId( id );
		if ( (id != "home" && !IsShellId( id )) || workspaceVisit != null ) return;
		pageRequest = id;
		pageRequestFrames = 0;
	}

	private void RouteRailTopic()
	{
		// An addon tab that was removed while open: back to Home.
		if ( shell is { } addonOpen && addonOpen.Id.Contains( '.' ) && !AddonShown( addonOpen.Id ) )
		{
			shell = null;
			StateHasChanged();
		}
		// The server's answer can arrive after the page opened (a key before the first menu opening): back to Home.
		if ( shell is { } switchedOff && GameManager.MenuSystemOff( switchedOff.Id ) )
		{
			shell = null;
			StateHasChanged();
		}
		if ( pageRequest is { } want )
		{
			if ( ++pageRequestFrames > 90 ) pageRequest = null;
			else if ( !atHome && visit != null && CanInteract() ) ShowHome();
			// Its key can come before the server's first answer: wait on Home for it.
			else if ( atHome && visit != null && CanInteract() && !GameManager.MenuSystemPending( want ) )
			{
				pageRequest = null;
				Navigate( visit, want );
			}
		}
		if ( atHome || RailTopic( topic ) is not { } id || GameManager.MenuSystemOff( id ) || visit == null || !CanInteract() ) return;
		ShowHome();
		if ( visit == null ) return;
		shell = (visit, id);
		StateHasChanged();
	}

	private static bool RailShown( string id ) => id switch
	{
		"business" => BusinessRailShown,
		"services" => ServicesRailShown,
		"party" => PartyRailShown,
		"messages" => MessagesRailShown,
		_ => !id.Contains( '.' ) || AddonShown( id ),
	};

	// Left and Right (or the pad's slot keys) step through the rail in its order, Home first, wrapping around.
	private protected override void ChangePage( int step )
	{
		if ( !atHome || visit == null ) return;
		var order = RailOrderIds().Where( RailShown ).ToArray();
		var at = Array.IndexOf( order, editingColors != null ? "settings" : ShellPage ?? "home" );
		Navigate( visit, order[((at < 0 ? 0 : at) + step + order.Length) % order.Length] );
	}

	private Func<bool> shellGate;
	private TopicVisit shellGateVisit;
	private string shellGateId;

	// Requests from a mounted page are allowed only while that page is the open destination of this visit.
	private Func<bool> ShellGate( TopicVisit source, string id )
	{
		if ( shellGate != null && shellGateVisit == source && shellGateId == id ) return shellGate;
		shellGateVisit = source;
		shellGateId = id;
		shellGate = () => source != null && source == visit && ShellPage == id && source.IsCurrent( Scene ) &&
			Panel.IsValid() && !Panel.IsDeleting && ReferenceEquals( ActiveOverlay( Scene ), this ) && CanInteract();
		return shellGate;
	}

	// Pages that are not built yet: a title, one line, and the actions that already work elsewhere.
	private DrnMenuPlaceholder.Spec ShellFallback( TopicVisit source, string id )
	{
		var language = Game.Language?.SelectedCode;
		DrnMenuPlaceholder.Entry Act( string label, string icon, Action run ) =>
			new( label, icon, () => { if ( source == visit && ShellPage == id && atHome && CanNavigate( source ) ) run(); } );
		return id switch
		{
			"jobs" => new( "Jobs", "Choose a job and see its pay and rules.", "work",
				[Act( "Open job list", "list", OpenJobs )] ),
			"shop" => new( "Shop", "Buy items from city vendors.", "storefront", [] ),
			"property" => new( "Property", "Find properties for sale and manage the ones you own.", "home", [] ),
			"garage" => new( "Garage", "Your saved vehicles.", "directions_car",
				[Act( "Open garage", "garage", () => ShellPersonal( source, true ) )] ),
			"city" => new( "City", "Notices, laws and votes.", "account_balance",
				[Act( "Read notices", "campaign", OpenNotices )] ),
			"payments" => new( "Payments", "Send money to another player.", "payments",
				[Act( "Send a payment", "send", () => ShowPayment( source, true ) )] ),
			"character" => new( "Character", "Your name, look and job uniform.", "person",
				[Act( "Edit appearance", "checkroom", () => ShellPersonal( source, false ) )] ),
			_ => new( "Coming soon", "", "hourglass_empty", [] ),
		};
	}

	private void ShellPersonal( TopicVisit source, bool garage )
	{
#if !SERVER
		OpenPersonalDestination( source, garage, true );
#endif
	}
}
