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

	/// <summary>One property: the doors that share a title (or one untitled door), as last published by the host.</summary>
	private sealed record Row( string Key, string Name, PropertyDoorOwnership Ownership, string Owner, int Price,
		int Doors, int LockedDoors, bool Mine );

	private sealed record Facing( PropertyDoorInteraction Door, string Name, Row Row, bool Locked );

	private string tab;
	private List<Row> rows = new();
	private List<Row> shown = new();
	private string query = "";
	private int doorCount;
	private Facing facing;
	private string lockNote;
	private PropertyDoorInteraction lockAsked;
	private bool lockWanted;
	private RealTimeSince sinceRead = 10f;
	private RealTimeSince sinceLock;
	private RealTimeSince sinceWait;
	private const float WaitSeconds = 3f;
	private int signature;
	private bool tabChosen, sawStatus;
	private PropertyDoorInteraction notedDoor;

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
		TickDevState();
		TickAccess();
		if ( sinceRead < 0.25f ) return;
		sinceRead = 0;
		Read();
	}

	private void Read()
	{
		var scene = Game.ActiveScene;
		var doors = scene.IsValid()
			? scene.GetAllComponents<PropertyDoorInteraction>().Where( door => door.IsValid() && door.Active ).ToArray()
			: Array.Empty<PropertyDoorInteraction>();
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

		if ( lockAsked != null && (aimed != lockAsked || aimed.Locked == lockWanted) )
		{
			// The synced lock state is the confirmation. Looking away drops the pending note.
			lockNote = null;
			lockAsked = null;
		}
		else if ( lockAsked != null && sinceLock > 3f )
		{
			lockNote = "The door didn't change. You may not have the key to it.";
			lockAsked = null;
		}
		// Notes belong to the door they were about: looking at another door (or none) clears them.
		if ( aimed != notedDoor )
		{
			notedDoor = aimed;
			lockNote = null;
			if ( !Dealing && dealNote != null ) { dealNote = null; DealChanged(); }
		}

		var hash = new HashCode();
		foreach ( var row in next ) hash.Add( row );
		hash.Add( nextFacing?.Door );
		hash.Add( nextFacing?.Locked );
		hash.Add( nextFacing?.Row );
		hash.Add( lockNote );
		var now = hash.ToHashCode();
		doorCount = doors.Length;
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

	private static string GroupKey( PropertyDoorInteraction door ) =>
		!string.IsNullOrWhiteSpace( door.PropertyTitle ) ? "t:" + door.PropertyTitle
			: "d:" + (door.Components.Get<PropertyDoorMarker>()?.DoorKey ?? door.GameObject.Id.ToString());

	private static string DoorName( PropertyDoorInteraction door )
	{
		if ( !string.IsNullOrWhiteSpace( door.PropertyTitle ) ) return door.PropertyTitle;
		var key = door.Components.Get<PropertyDoorMarker>()?.DoorKey;
		return string.IsNullOrWhiteSpace( key ) ? "Property door" : Pretty( key );
	}

	private static Row ToRow( string key, PropertyDoorInteraction[] doors, long me )
	{
		// A title shared by several doors normally has one owner; prefer the most specific published state.
		var owned = doors.FirstOrDefault( door => door.Ownership == PropertyDoorOwnership.Owned );
		var lead = owned ?? doors.FirstOrDefault( door => door.Ownership != PropertyDoorOwnership.Unknown ) ?? doors[0];
		var owner = lead.Ownership == PropertyDoorOwnership.Owned ? lead.OwnerName ?? "" : "";
		var price = lead.Ownership == PropertyDoorOwnership.ForSale ? doors.Max( door => door.Price ) : 0;
		var mine = owned != null && me != 0 && doors.Any( door => door.OwnerSteamId == me );
		return new Row( key, DoorName( lead ), lead.Ownership, owner, price, doors.Length,
			doors.Count( door => door.Locked ), mine );
	}

	/// <summary>The closed property door the local player is aiming at, within the same reach the host checks.</summary>
	private static PropertyDoorInteraction AimedDoor( Scene scene )
	{
		var player = Player.FindLocalPlayer();
		if ( !scene.IsValid() || !player.IsValid() || !player.Active || !(player.Health > 0) ) return null;
		var eye = player.EyeTransform;
		var hit = scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * LookRange )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || !hit.GameObject.IsValid() ) return null;
		var door = hit.GameObject.Components.Get<PropertyDoorInteraction>();
		return door.IsValid() && door.Active ? door : null;
	}

	private void RequestLock( bool locked )
	{
		var door = facing?.Door;
		if ( !door.IsValid() || door != AimedDoor( Game.ActiveScene ) )
		{
			lockNote = "Look at the door again, then retry.";
			StateHasChanged();
			return;
		}
		door.RequestLockState( locked );
		lockAsked = door;
		lockWanted = locked;
		sinceLock = 0;
		lockNote = null;
		if ( dealNote != null ) { dealNote = null; DealChanged(); }
		StateHasChanged();
	}

	private void SelectTab( string id )
	{
		if ( id == tab ) return;
		tabChosen = true;
		tab = id;
		if ( tab == AccessTab ) OpenAccess();
		Filter();
		StateHasChanged();
	}

	private void Filter()
	{
		var text = query.Trim();
		shown = (tab switch
		{
			Mine => rows.Where( row => row.Mine ).ToList(),
			ForSale => rows.Where( row => row.Ownership == PropertyDoorOwnership.ForSale ).ToList(),
			_ => rows.ToList(),
		} )
		.Where( row => text.Length == 0 || Has( row.Name, text ) || Has( row.Owner, text ) )
		.ToList();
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

	protected override int BuildHash() => HashCode.Combine( signature, tab, dealRevision, Waiting, query, accessRevision, devRevision );
}
