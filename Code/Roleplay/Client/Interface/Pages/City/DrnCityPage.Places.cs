using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The City page's Places tab: the directory of every business in the city (Business's public
/// RequestBusinessDirectory). Replaces floating world markers: each row says what the place is, who serves there
/// (staff or a clerk NPC), who owns it, and how far and which way it is from where the player is looking.</summary>
public partial class DrnCityPage
{
	private const string PlacesTab = "places";
	private const string AllGroups = "all";
	private const float PlacesRefresh = 15f;
	/// <summary>Within this many metres a place counts as "here".</summary>
	private const int HereMetres = 6;
	/// <summary>Row id prefix for city ATMs, which have no business behind them.</summary>
	private const string AtmPrefix = "atm:";

	private enum PlacesLoad { NotRead, Loading, Ready, Error }

	private PlacesLoad placesLoad = PlacesLoad.NotRead;
	private IReadOnlyList<DrnBusinessDirectoryRow> places = Array.Empty<DrnBusinessDirectoryRow>();
	private Guid placesToken;
	private CivicViewer placesViewer;
	private RealTimeSince sincePlaces, sincePlacesReply, sinceWhere;
	private string placesQuery = "";
	private string placesGroup = AllGroups;
	// Where the player stood and looked when distances were last worked out; redrawn only when this changes.
	private (int X, int Y, int Yaw) where;

	/// <summary>A row with its distance (metres, -1 when the place has no position yet) and direction.</summary>
	private readonly record struct PlaceView( DrnBusinessDirectoryRow Row, int Metres, string DirectionIcon, string Direction );

	private bool RetireStalePlaces()
	{
		if ( placesViewer is null || placesViewer.Current ) return false;
		placesViewer = null;
		placesToken = Guid.Empty;
		places = Array.Empty<DrnBusinessDirectoryRow>();
		placesGroup = AllGroups;
		placesLoad = PlacesLoad.NotRead;
		Changed();
		return true;
	}

	private void OpenPlaces()
	{
		RetireStalePlaces();
		if ( placesLoad is PlacesLoad.NotRead or PlacesLoad.Error ) RequestPlaces( false );
	}

	private void RequestPlaces( bool quiet )
	{
		if ( RetireStalePlaces() ) quiet = false;
		var viewer = placesViewer ?? Viewer();
		if ( !Connected() || viewer?.Current != true )
		{
			if ( !quiet ) placesLoad = PlacesLoad.Error;
			Changed();
			return;
		}
		if ( !quiet ) placesLoad = PlacesLoad.Loading;
		placesViewer = viewer;
		placesToken = Guid.NewGuid();
		sincePlaces = 0;
		AskDirectory( placesToken );
		Changed();
	}

	private void ReceivePlaces( Guid token, IReadOnlyList<DrnBusinessDirectoryRow> rows )
	{
#if !SERVER
		if ( DevHeld ) return;
#endif
		if ( token == Guid.Empty ) return;
		if ( token == budgetDirectoryToken ) { ReceiveBudgetTargets( rows ); return; }
		if ( token != placesToken || placesViewer?.Current != true ) return;
		placesToken = Guid.Empty;
		places = WithStoreSites( rows ?? Array.Empty<DrnBusinessDirectoryRow>() );
		if ( !HasPlaceGroup( placesGroup ) ) placesGroup = AllGroups;
		placesLoad = PlacesLoad.Ready;
		sincePlacesReply = 0;
		Changed();
	}

	/// <summary>Store sites with no business row yet (Business not bound, or registration still retrying) still show:
	/// every site is a host-synced DrnStoreSite on its counter. A bound site's business id equals its SiteId.</summary>
	private IReadOnlyList<DrnBusinessDirectoryRow> WithStoreSites( IReadOnlyList<DrnBusinessDirectoryRow> rows )
	{
		if ( Game.ActiveScene is not { } scene ) return rows;
		var known = rows.Select( r => r.Id ).ToHashSet();
		var extra = DrnStoreSite.In( scene )
			.Where( s => s.IsValid() && !string.IsNullOrEmpty( s.SiteId ) && !known.Contains( s.SiteId ) )
			.Select( s =>
			{
				var at = s.WorldPosition;
				var staffing = s.Mode switch
				{
					DrnStoreMode.Staffed => DrnBusinessStaffing.Staff,
					DrnStoreMode.Grace => DrnBusinessStaffing.Grace,
					DrnStoreMode.Closed => DrnBusinessStaffing.Closed,
					_ => DrnBusinessStaffing.Npc,
				};
				return new DrnBusinessDirectoryRow( s.SiteId, s.DisplayTitle, DrnStoreRules.KindName( s.Kind ), DrnBusinessGroup.Store,
					0, s.Mode == DrnStoreMode.City ? "City" : "", s.Mode == DrnStoreMode.City, staffing, 0, s.Mode != DrnStoreMode.Closed, 0,
					true, at.x, at.y, at.z );
			} )
			.ToList();
		// The city's own NPC posts (greeter, bank teller, job center, garage) are places too. They are read from
		// the networked NPCs, so they appear on the next refresh once the host has placed them.
		var owners = rows.GroupBy( r => r.Id ).ToDictionary( g => g.Key, g => g.First() );
		foreach ( var post in DrnPlaces.Posts( scene ) )
		{
			if ( known.Contains( post.PostId ) ) continue;
			known.Add( post.PostId );
			owners.TryGetValue( post.Business ?? "", out var owner );
			var city = string.IsNullOrEmpty( post.Business ) || owner.Id is null || owner.CityOwned;
			extra.Add( new DrnBusinessDirectoryRow( post.PostId, post.Type, post.Name, DrnBusinessGroup.Government,
				city ? 0 : owner.Owner, city ? "City" : owner.OwnerName, city, DrnBusinessStaffing.Npc, 0, true, 0,
				true, post.Position.x, post.Position.y, post.Position.z ) );
		}
		// City ATMs: self-service city objects (the bank teller's desk ATM is left out; the Bank row covers it).
		foreach ( var atm in DrnPlaces.Atms( scene ) )
		{
			var id = AtmPrefix + atm.Id;
			if ( !known.Add( id ) ) continue;
			extra.Add( new DrnBusinessDirectoryRow( id, string.IsNullOrWhiteSpace( atm.Name ) ? "ATM" : atm.Name, "ATM", DrnBusinessGroup.Government,
				0, "City", true, DrnBusinessStaffing.Npc, 0, true, 0, true, atm.Position.x, atm.Position.y, atm.Position.z ) );
		}
		return extra.Count == 0 ? rows : rows.Concat( extra ).ToList();
	}

	private void TickPlaces()
	{
		if ( RetireStalePlaces() && tab is (PlacesTab or MapTab) ) RequestPlaces( false );
		if ( placesToken != Guid.Empty && sincePlaces > ReplyTimeout )
		{
			placesToken = Guid.Empty;
			// A quiet refresh that times out keeps the list it has.
			if ( placesLoad == PlacesLoad.Loading ) placesLoad = PlacesLoad.Error;
			Changed();
		}
		if ( tab is not (PlacesTab or MapTab) || placesLoad != PlacesLoad.Ready ) return;
		// Staffing changes as people go on and off duty: refresh quietly while the tab is open.
		if ( placesToken == Guid.Empty && sincePlacesReply > PlacesRefresh ) RequestPlaces( true );
		if ( sinceWhere > 0.5f )
		{
			sinceWhere = 0;
			var now = Where();
			if ( now != where ) { where = now; Changed(); }
		}
	}

	private static (int X, int Y, int Yaw) Where()
	{
		var player = Player.FindLocalPlayer();
		if ( !player.IsValid() ) return default;
		var at = player.WorldPosition;
		// Rounded so small sway doesn't redraw the list: 1 m steps, 15° steps.
		return ((int)MathF.Round( at.x * 0.0254f ), (int)MathF.Round( at.y * 0.0254f ),
			(int)MathF.Round( player.EyeTransform.Rotation.Yaw() / 15f ) * 15);
	}

	private IReadOnlyList<DrnTabs.Tab> PlaceGroups()
	{
		var tabs = new List<DrnTabs.Tab> { new( AllGroups, "All", Count: places.Count ) };
		foreach ( var group in new[] { DrnBusinessGroup.Store, DrnBusinessGroup.Medical, DrnBusinessGroup.Service, DrnBusinessGroup.Government } )
		{
			var count = places.Count( p => p.Group == group );
			if ( count > 0 ) tabs.Add( new( GroupId( group ), GroupLabel( group ), Count: count ) );
		}
		return tabs;
	}

	private static string GroupId( DrnBusinessGroup group ) => group.ToString().ToLowerInvariant();

	private static string GroupLabel( DrnBusinessGroup group ) => group switch
	{
		DrnBusinessGroup.Store => "Stores",
		DrnBusinessGroup.Medical => "Medical",
		DrnBusinessGroup.Service => "Services",
		DrnBusinessGroup.Government => "Government",
		_ => "Other",
	};

	private static string GroupIcon( DrnBusinessGroup group ) => group switch
	{
		DrnBusinessGroup.Store => "storefront",
		DrnBusinessGroup.Medical => "local_hospital",
		DrnBusinessGroup.Service => "handyman",
		DrnBusinessGroup.Government => "account_balance",
		_ => "place",
	};

	private bool HasPlaceGroup( string id ) => id == AllGroups || places.Any( p => GroupId( p.Group ) == id );

	private bool CanFilterPlaces => this.IsValid() && !IsDeleting && IsVisible &&
		tab is (PlacesTab or MapTab) && placesLoad == PlacesLoad.Ready && placesViewer?.Current == true;

	private void ChoosePlaceGroup( string id )
	{
		if ( !CanFilterPlaces || id == placesGroup || !HasPlaceGroup( id ) ) return;
		placesGroup = id;
		Changed();
	}

	private void FilterPlaces( string query )
	{
		if ( !CanFilterPlaces ) return;
		placesQuery = query ?? "";
		Changed();
	}

	/// <summary>The rows to show: filtered by group and search, nearest first, places without a position last.</summary>
	private List<PlaceView> ShownPlaces()
	{
		var player = Player.FindLocalPlayer();
		var have = player.IsValid();
		var at = have ? player.WorldPosition : Vector3.Zero;
		var yaw = have ? player.EyeTransform.Rotation.Yaw() : 0f;
		var query = placesQuery.Trim();
		return places
			.Where( p => placesGroup == AllGroups || GroupId( p.Group ) == placesGroup )
			.Where( p => query.Length == 0 || Matches( p.Name, query ) || Matches( p.Type, query ) || Matches( p.OwnerName, query ) )
			.Select( p => View( p, have, at, yaw ) )
			.OrderBy( v => v.Metres < 0 ? int.MaxValue : v.Metres )
			.ThenBy( v => v.Row.Name, StringComparer.OrdinalIgnoreCase )
			.ToList();
	}

	private static bool Matches( string text, string query ) =>
		!string.IsNullOrEmpty( text ) && text.Contains( query, StringComparison.OrdinalIgnoreCase );

	private static PlaceView View( DrnBusinessDirectoryRow row, bool have, Vector3 at, float yaw )
	{
		if ( !row.HasPosition || !have ) return new PlaceView( row, -1, null, null );
		var dx = row.X - at.x;
		var dy = row.Y - at.y;
		var metres = (int)MathF.Round( MathF.Sqrt( dx * dx + dy * dy + (row.Z - at.z) * (row.Z - at.z) ) * 0.0254f );
		if ( metres <= HereMetres ) return new PlaceView( row, metres, "my_location", "Here" );
		// Bearing in the same frame as yaw (0 = +X, counter-clockwise towards +Y); positive relative = to the left.
		var relative = MathF.Atan2( dy, dx ) * 180f / MathF.PI - yaw;
		relative = ((relative % 360f) + 540f) % 360f - 180f;
		var sector = (int)MathF.Round( relative / 45f );
		var (icon, text) = sector switch
		{
			0 => ("north", "Ahead"),
			1 => ("north_west", "Ahead left"),
			2 => ("west", "Left"),
			3 => ("south_west", "Behind left"),
			-1 => ("north_east", "Ahead right"),
			-2 => ("east", "Right"),
			-3 => ("south_east", "Behind right"),
			_ => ("south", "Behind"),
		};
		return new PlaceView( row, metres, icon, text );
	}

	private static string PlaceDetail( DrnBusinessDirectoryRow row )
	{
		var owner = row.CityOwned ? "City" : string.IsNullOrWhiteSpace( row.OwnerName ) ? "Private owner" : row.OwnerName;
		return $"{row.Type} · {owner}";
	}

	/// <summary>Who serves there now, as a badge: staff count, the clerk NPC, a shift change, or closed.</summary>
	private static (string Text, DrnBadge.Tone Tone) PlaceStaffing( DrnBusinessDirectoryRow row )
	{
		if ( row.Id?.StartsWith( AtmPrefix, StringComparison.Ordinal ) == true ) return ("Self-service", DrnBadge.Tone.Neutral);
		if ( !row.Open || row.Staffing == DrnBusinessStaffing.Closed ) return ("Closed", DrnBadge.Tone.Neutral);
		return row.Staffing switch
		{
			DrnBusinessStaffing.Staff => (row.OnDuty > 0 ? DrnFormat.Count( row.OnDuty, "on duty", "on duty" ) : "Staffed", DrnBadge.Tone.Success),
			DrnBusinessStaffing.Grace => ("Changing shift", DrnBadge.Tone.Warning),
			_ => ("NPC on duty", DrnBadge.Tone.Accent),
		};
	}

	private static string PlaceDistance( PlaceView view ) =>
		view.Metres < 0 ? "No location yet" : view.Metres <= HereMetres ? "Here" : $"{DrnFormat.Number( view.Metres )} m · {view.Direction}";

	private DrnPage.Status PlacesState() => placesLoad switch
	{
		PlacesLoad.Ready => places.Count == 0 ? DrnPage.Status.Empty : DrnPage.Status.Ready,
		PlacesLoad.Error => DrnPage.Status.Error,
		_ => DrnPage.Status.Loading,
	};

	private string PlacesStateTitle() => placesLoad switch
	{
		PlacesLoad.Error => "Places couldn't load",
		PlacesLoad.Ready => "No places yet",
		_ => "Loading places…",
	};

	private string PlacesStateDetail() => placesLoad switch
	{
		PlacesLoad.Error => Connected() ? "The server didn't answer." : "You're not connected to the city right now.",
		PlacesLoad.Ready => "Businesses appear here once the city has them.",
		_ => null,
	};
}

public partial class DrnCityPage
{
	private static string PlaceIcon( DrnBusinessDirectoryRow row ) =>
		row.Id?.StartsWith( AtmPrefix, StringComparison.Ordinal ) == true ? "atm" : GroupIcon( row.Group );
}
