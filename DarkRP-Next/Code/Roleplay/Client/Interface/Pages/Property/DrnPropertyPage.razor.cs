using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnPropertyPage
{
	private const string Mine = "mine", ForSale = "sale", All = "all";
	private const float LookRange = 110f;

	/// <summary>One property: the doors in one published group, as last published by the host.</summary>
	private sealed record Row( string Key, string Name, PropertyDoorOwnership Ownership, string Owner, int Price,
		int Doors, int LockedDoors, bool Mine );

	private sealed record Facing( DrnPropertySummary Door, string Name, Row Row, bool Locked );

	private string tab;
	private List<Row> rows = new();
	private List<Row> shown = new();
	private string query = "";
	// Area filter: a building with two or more properties in the tab ("Central Tower, Flat 2A"); the rest are Elsewhere.
	private const string AnyArea = "any", Elsewhere = "elsewhere";
	private string area = AnyArea;
	private List<string> areas = new();
	private bool elsewhere;
	private int doorCount;
	private Facing facing;
	private DrnPropertySummary lockAsked;
	private bool lockWanted;
	private RealTimeSince sinceRead = 10f;
	private RealTimeSince sinceLock;
	private RealTimeSince sinceWait;
	private const float WaitSeconds = 3f;
	private int signature;
	private bool tabChosen, sawStatus;

	public DrnPropertyPage()
	{
		AddClass( "drn-property-page" );
		sinceWait = 0;
		Read();
		tab = rows.Any( row => row.Mine ) ? Mine : ForSale;
		Filter();
	}

	public override void Tick()
	{
		base.Tick();
		// Cards pair only where there are several of one kind; otherwise one column, so a state or empty message is centred.
		SetClass( "drn-property-single", !(tab == AccessTab && accessLoad == AccessLoad.Ready && access.Count > 0
			|| tab == RoomsTab && DrnTenancyClient.View is { } paired && (paired.Buildings.Length > 0 || paired.Rooms.Length > 0)) );
		TickDevState();
		TickAccess();
		TickRooms();
		if ( sinceRead < 0.25f ) return;
		sinceRead = 0;
		Read();
	}

	private void Read()
	{
		var scene = Game.ActiveScene;
		var doors = DrnPropertyDoors.Summaries( scene );
		var me = (long)(Connection.Local?.SteamId.Value ?? 0);

		var next = doors
			.GroupBy( GroupKey )
			.Select( group => ToRow( group.Key, group.ToArray(), me ) )
			.OrderBy( row => row.Mine ? 0 : row.Ownership == PropertyDoorOwnership.ForSale ? 1 : 2 )
			.ThenBy( row => row.Ownership == PropertyDoorOwnership.ForSale ? row.Price : 0 )
			.ThenBy( row => row.Name, StringComparer.OrdinalIgnoreCase )
			.ToList();

		var aimed = AimedDoor( scene );
		TickDeal( aimed );
		var nextFacing = aimed == null ? null
			: new Facing( aimed, DoorName( aimed ), next.FirstOrDefault( row => row.Key == GroupKey( aimed ) ), aimed.Locked );

		if ( lockAsked != null && (!SameDoor( aimed, lockAsked ) || aimed.Locked == lockWanted) )
		{
			// The synced lock state is the confirmation. Looking away drops the wait.
			lockAsked = null;
		}
		else if ( lockAsked != null && sinceLock > 3f )
		{
			LockResult( "The door didn't change. You may not have the key to it." );
			lockAsked = null;
		}

		var hash = new HashCode();
		foreach ( var row in next ) hash.Add( row );
		hash.Add( nextFacing?.Door );
		hash.Add( nextFacing?.Locked );
		hash.Add( nextFacing?.Row );
		var now = hash.ToHashCode();
		doorCount = doors.Count;
		if ( accessAudience != null && !rows.Where( r => r.Mine ).Select( r => r.Key ).ToHashSet()
			.SetEquals( next.Where( r => r.Mine ).Select( r => r.Key ) ) )
			RetireAccess();
		rows = next;
		facing = nextFacing;
		// Opened before the server shared door status: pick the starting tab once it arrives, unless the player chose one.
		if ( !sawStatus && Published )
		{
			sawStatus = true;
			if ( !tabChosen ) tab = rows.Any( row => row.Mine ) ? Mine : ForSale;
			Filter();
			StateHasChanged();
		}
		if ( now == signature ) return;
		signature = now;
		Filter();
		StateHasChanged();
	}

	private static string GroupKey( DrnPropertySummary door ) =>
		!string.IsNullOrWhiteSpace( door.GroupId ) ? "g:" + door.GroupId
			: !string.IsNullOrWhiteSpace( door.PropertyTitle ) ? "t:" + door.PropertyTitle
			: "d:" + (string.IsNullOrWhiteSpace( door.DoorKey ) ? door.GameObject.Id.ToString() : door.DoorKey);

	private static string DoorName( DrnPropertySummary door )
	{
		if ( !string.IsNullOrWhiteSpace( door.PropertyTitle ) ) return door.PropertyTitle;
		return string.IsNullOrWhiteSpace( door.DoorKey ) ? "Property door" : Pretty( door.DoorKey );
	}

	private static Row ToRow( string key, DrnPropertySummary[] doors, long me )
	{
		// A title shared by several doors normally has one owner; prefer the most specific published state.
		var owned = doors.FirstOrDefault( door => door.Ownership == PropertyDoorOwnership.Owned );
		var lead = owned ?? doors.FirstOrDefault( door => door.Ownership != PropertyDoorOwnership.Unknown ) ?? doors[0];
		var owner = lead.Ownership == PropertyDoorOwnership.Owned ? lead.OwnerName ?? "" : "";
		var price = lead.Ownership == PropertyDoorOwnership.ForSale ? doors.Max( door => door.Price ) : 0;
		var mine = owned != null && me != 0 && doors.Any( door => door.Ownership == PropertyDoorOwnership.Owned && door.OwnerSteamId == me );
		return new Row( key, DoorName( lead ), lead.Ownership, owner, price, doors.Length,
			doors.Count( door => door.Locked ), mine );
	}

	/// <summary>The closed property door the local player is aiming at, within the same reach the host checks.</summary>
	private static DrnPropertySummary AimedDoor( Scene scene )
	{
		var player = Player.FindLocalPlayer();
		if ( !scene.IsValid() || !player.IsValid() || !player.Active || !(player.Health > 0) ) return null;
		var eye = player.EyeTransform;
		var hit = scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * LookRange )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || !hit.GameObject.IsValid() ) return null;
		return DrnPropertyDoors.TryGetSummary( hit.GameObject, out var door ) ? door : null;
	}

	private static bool SameDoor( DrnPropertySummary a, DrnPropertySummary b ) =>
		a != null && b != null && a.GameObject == b.GameObject && a.DoorKey == b.DoorKey && a.GroupId == b.GroupId;

	private static PropertyDoorInteraction NativeDoor( DrnPropertySummary door ) =>
		door != null && door.GameObject.IsValid() ? door.GameObject.Components.Get<PropertyDoorInteraction>() : null;

	private void RequestLock( DrnPropertySummary door, bool locked )
	{
		var native = NativeDoor( door );
		if ( !native.IsValid() || !native.Active || door != facing?.Door || door != AimedDoor( Game.ActiveScene ) )
		{
			LockResult( "Look at the door again, then retry." );
			return;
		}
		native.RequestLockState( locked );
		lockAsked = door;
		lockWanted = locked;
		sinceLock = 0;
		StateHasChanged();
	}

	private static void LockResult( string text ) => DrnNotify.Show( DrnNotifyKind.Warning, text, key: "property-lock" );

	private void SelectTab( string id )
	{
		if ( id == tab ) return;
		tabChosen = true;
		tab = id;
		if ( tab == AccessTab ) OpenAccess();
		if ( tab == RoomsTab ) OpenRooms();
		Filter();
		StateHasChanged();
	}

	private void Filter()
	{
		var text = query.Trim();
		var inTab = (tab switch
		{
			Mine => rows.Where( row => row.Mine ),
			ForSale => rows.Where( row => row.Ownership == PropertyDoorOwnership.ForSale ),
			_ => rows,
		} ).ToList();
		areas = inTab.Select( AreaOf ).Where( name => name.Length > 0 )
			.GroupBy( name => name, StringComparer.OrdinalIgnoreCase )
			.Where( group => group.Count() > 1 ).Select( group => group.Key )
			.OrderBy( name => name, StringComparer.OrdinalIgnoreCase ).ToList();
		elsewhere = areas.Count > 0 && !inTab.All( InBuilding );
		// A choice the tab no longer offers falls back to everything, so rows are never hidden by an unseen filter.
		if ( !(area == Elsewhere ? elsewhere : areas.Contains( area )) ) area = AnyArea;
		shown = inTab
			.Where( row => area == AnyArea || (area == Elsewhere ? !InBuilding( row ) : string.Equals( AreaOf( row ), area, StringComparison.OrdinalIgnoreCase )) )
			.Where( row => text.Length == 0 || Has( row.Name, text ) || Has( row.Owner, text ) )
			.ToList();
	}

	private static string AreaOf( Row row )
	{
		var comma = row.Name.IndexOf( ',' );
		return comma > 0 ? row.Name[..comma].Trim() : "";
	}

	private bool InBuilding( Row row ) => areas.Contains( AreaOf( row ), StringComparer.OrdinalIgnoreCase );

	/// <summary>The area choices for this tab; none when no building has two properties in it.</summary>
	private IReadOnlyList<(string Id, string Label)> Areas() => areas.Count == 0
		? Array.Empty<(string, string)>()
		: areas.Select( name => (name, name) ).Prepend( (AnyArea, "All areas") )
			.Concat( elsewhere ? new[] { (Elsewhere, "Elsewhere") } : Array.Empty<(string, string)>() ).ToList();

	private void SelectArea( string id )
	{
		area = id ?? AnyArea;
		Filter();
		StateHasChanged();
	}

	private static bool Has( string value, string text ) =>
		!string.IsNullOrEmpty( value ) && value.Contains( text, StringComparison.OrdinalIgnoreCase );

	private void Search( string text )
	{
		query = text ?? "";
		Filter();
		StateHasChanged();
	}

	private IReadOnlyList<DrnTabs.Tab> Tabs() => new DrnTabs.Tab[]
	{
		new( Mine, "Yours", "home", Count( row => row.Mine ) ),
		new( ForSale, "For sale", "sell", Count( row => row.Ownership == PropertyDoorOwnership.ForSale ) ),
		new( All, "All", "location_city", rows.Count > 0 ? DrnFormat.Number( rows.Count ) : null ),
		new( AccessTab, "Access", "key" ),
		new( RoomsTab, "Rooms", "meeting_room", OfferBadge() ),
	};

	private string Count( Func<Row, bool> match )
	{
		var count = rows.Count( match );
		return count > 0 ? DrnFormat.Number( count ) : null;
	}

	private bool Published => rows.Any( row => row.Ownership != PropertyDoorOwnership.Unknown );

	// Doors exist but the server has not shared their status yet: wait briefly, then offer Retry.
	private bool Waiting => doorCount > 0 && !Published && sinceWait < WaitSeconds;

	private DrnPage.Status PageState() =>
		ForcedPage == DrnDevPageState.Forced.Loading ? DrnPage.Status.Loading
		: ForcedPage == DrnDevPageState.Forced.Error ? DrnPage.Status.Error
		// Rooms have their own loading, empty and error states.
		: tab == RoomsTab ? DrnPage.Status.Ready
		: doorCount == 0 ? DrnPage.Status.Empty
		: Published ? DrnPage.Status.Ready
		: Waiting ? DrnPage.Status.Loading
		: DrnPage.Status.Error;

	private string Subtitle()
	{
		var mine = rows.Count( row => row.Mine );
		return mine == 0 ? "Doors you own and doors for sale." : $"You own {DrnFormat.Count( mine, "property", "properties" )}.";
	}

	private string StateIcon() => ForcedPage == DrnDevPageState.Forced.None && doorCount == 0 ? "location_city" : "cloud_off";

	private string StateTitle() => ForcedPage == DrnDevPageState.Forced.Loading ? "Checking who owns each door…"
		: ForcedPage == DrnDevPageState.Forced.Error ? "Property status isn't available"
		: doorCount == 0 ? "No properties in this city"
		: Waiting ? "Checking who owns each door…" : "Property status isn't available";

	private string StateDetail() => ForcedPage == DrnDevPageState.Forced.Loading ? null
		: ForcedPage == DrnDevPageState.Forced.Error ? "The server hasn't shared who owns each door yet."
		: Waiting ? null : doorCount == 0
		? "This map has no doors for sale."
		: "The server hasn't shared who owns each door yet.";

	private Action RetryAction() => doorCount == 0 && ForcedPage != DrnDevPageState.Forced.Error ? null : () => { sinceWait = 0; sinceRead = 10f; Read(); };

	private string EmptyTitle() => query.Trim().Length > 0 ? "No properties match" : tab switch
	{
		Mine => "You don't own a property",
		ForSale => "Nothing for sale right now",
		_ => "No properties",
	};

	private string EmptyDetail() => query.Trim().Length > 0 ? "Try another name or owner." : tab switch
	{
		Mine => "Doors for sale are listed under For sale.",
		ForSale => "Check back later; owners sell and leases end.",
		_ => null,
	};

	private static string RowIcon( Row row ) => row.Ownership switch
	{
		PropertyDoorOwnership.City => "account_balance",
		PropertyDoorOwnership.ForSale => "sell",
		_ => "home",
	};

	private static string RowDetail( Row row )
	{
		var doors = DrnFormat.Count( row.Doors, "door" );
		return row.Ownership switch
		{
			PropertyDoorOwnership.ForSale when row.Price > 0 => $"{DrnFormat.Money( row.Price )} · {doors}",
			PropertyDoorOwnership.Owned when row.Mine => doors,
			PropertyDoorOwnership.Owned when row.Owner.Length > 0 => $"{row.Owner} · {doors}",
			PropertyDoorOwnership.Owned => $"Owner offline · {doors}",
			_ => doors,
		};
	}

	private static string StatusText( Row row ) => row?.Ownership switch
	{
		PropertyDoorOwnership.Owned when row.Mine => "Yours",
		PropertyDoorOwnership.Owned => "Owned",
		PropertyDoorOwnership.ForSale => "For sale",
		PropertyDoorOwnership.City => "City",
		_ => "Unknown",
	};

	private static DrnBadge.Tone StatusTone( Row row ) => row?.Ownership switch
	{
		PropertyDoorOwnership.Owned when row.Mine => DrnBadge.Tone.Success,
				_ => DrnBadge.Tone.Neutral,
	};

	private static string Pretty( string key )
	{
		var text = key.Replace( '_', ' ' ).Replace( '-', ' ' ).Replace( '.', ' ' ).Trim();
		return text.Length == 0 ? key : char.ToUpperInvariant( text[0] ) + text[1..];
	}

	protected override int BuildHash() => HashCode.Combine( signature, tab, dealRevision, Waiting, query, accessRevision, devRevision, HashCode.Combine( area, RoomsHash() ) );
}
