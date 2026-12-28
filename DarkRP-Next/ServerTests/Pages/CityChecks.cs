// B-40 (directory), R-37 and R-74 (map tab). The real DrnCityPage.Places/Map/Calls files.
namespace DarkRPNext.Client;

public partial class DrnCityPage
{
	private const float Metre = 1f / 0.0254f;

	private static DrnBusinessDirectoryRow Place( string id, string name, DrnBusinessGroup group, float north, float west,
		long owner = 0, string ownerName = "City", bool located = true ) =>
		new( id, name, group.ToString(), group, owner, ownerName, owner == 0, DrnBusinessStaffing.Npc, 0, true, 0, located, north * Metre, west * Metre, 0 );

	public static void CheckPlaces( Action<bool, string> check )
	{
		Connection.Local = new() { SteamId = new( 7 ) };
		Player.Current = new();
		Game.ActiveScene = null;
		var page = new DrnCityPage();
		page.OpenPlaces();
		check( page.placesLoad == PlacesLoad.Loading && DirectoryAsks.Count == 1 && page.PlacesState() == DrnPage.Status.Loading, "opening Places asks once" );
		var rows = new[]
		{
			Place( "gun", "Gun Store", DrnBusinessGroup.Store, 0, 50, 9, "Robin" ),
			Place( "hosp", "Hospital", DrnBusinessGroup.Medical, 20, 0 ),
			Place( "new", "Founding", DrnBusinessGroup.Service, 0, 0, located: false ),
		};
		page.ReceivePlaces( Guid.NewGuid(), rows );
		check( page.placesLoad == PlacesLoad.Loading, "another request's answer is ignored" );
		page.ReceivePlaces( DirectoryAsks[^1], rows );
		var shown = page.ShownPlaces();
		check( shown.Select( v => v.Row.Id ).SequenceEqual( new[] { "hosp", "gun", "new" } ), "nearest first, places without a position last" );
		check( shown[0].Metres == 20 && shown[0].Direction == "Ahead" && shown[1].Metres == 50 && shown[1].Direction == "Left"
			&& PlaceDistance( shown[2] ) == "No location yet", "distance and direction are from where the player faces" );
		check( PlaceDetail( shown[1].Row ) == "Store · Robin" && PlaceStaffing( shown[1].Row ).Text == "NPC on duty"
			&& PlaceStaffing( rows[0] with { Staffing = DrnBusinessStaffing.Staff, OnDuty = 2 } ).Text == "2 on duty"
			&& PlaceStaffing( rows[0] with { Open = false } ).Text == "Closed", "each row says type, owner and who serves" );
		page.ChoosePlaceGroup( "medical" );
		check( page.ShownPlaces().Single().Row.Id == "hosp", "the group filter keeps that group" );
		page.ChoosePlaceGroup( "government" );
		check( page.placesGroup == "medical", "a group with no places cannot be chosen" );
		page.ChoosePlaceGroup( "all" );
		page.FilterPlaces( "robin" );
		check( page.ShownPlaces().Single().Row.Id == "gun", "search matches the owner's name" );
		page.FilterPlaces( "" );

		// Store sites, NPC posts and ATMs with no business row still appear.
		Game.ActiveScene = new();
		Game.ActiveScene.Components.Add( new DrnStoreSite { SiteId = "food", DisplayTitle = "Food Store", WorldPosition = new( Metre, 0, 0 ) } );
		Game.ActiveScene.Components.Add( new DrnPlacePost( "greeter", "Greeter", "Arrivals desk", "", new( 2 * Metre, 0, 0 ) ) );
		Game.ActiveScene.Components.Add( new DrnPlaceAtm( "1", "", new( 3 * Metre, 0, 0 ) ) );
		page.RequestPlaces( false );
		page.ReceivePlaces( DirectoryAsks[^1], rows );
		var all = page.ShownPlaces().Select( v => v.Row ).ToList();
		var atm = all.Single( r => r.Id == "atm:1" );
		check( all.Count == 6 && atm.Name == "ATM" && PlaceIcon( atm ) == "atm" && PlaceStaffing( atm ).Text == "Self-service",
			"store sites, NPC posts and ATMs join the list: " + string.Join( ",", all.Select( r => r.Id ) ) );

		page.sincePlaces = 0;
		page.RequestPlaces( false );
		RealTime.NowDouble += ReplyTimeout + 1;
		page.TickPlaces();
		check( page.PlacesState() == DrnPage.Status.Error, "no answer shows the error state" );
		var asks = DirectoryAsks.Count;
		page.OpenPlaces();
		check( DirectoryAsks.Count == asks + 1, "opening the tab again retries" );
		page.ReceivePlaces( DirectoryAsks[^1], rows );
		page.placesViewer.Current = false;
		page.tab = "overview";
		page.TickPlaces();
		check( page.places.Count == 0 && page.placesLoad == PlacesLoad.NotRead, "a new session drops the old directory" );
		Game.ActiveScene = null;
	}

	public static void CheckMap( Action<bool, string> check )
	{
		RealTime.NowDouble = 1000;
		Connection.Local = new() { SteamId = new( 7 ) };
		Player.Current = null;
		var page = new DrnCityPage { tab = "map" };
		page.mapArea.Box.Rect = new( 1600, 1000 );
		List<MapPin> Pins( params DrnBusinessDirectoryRow[] rows ) { page.places = rows; return page.MapPins( page.CourierMapDestination() ); }

		check( Pins().Count == 0, "nothing to show, no pins" );
		var one = Pins( Place( "a", "A", DrnBusinessGroup.Store, 10, 10 ) ).Single();
		check( one.Left == 50 && one.Top == 50, "a single pin sits in the middle" );
		var pins = Pins( Place( "south", "S", DrnBusinessGroup.Store, 0, 0 ), Place( "north", "N", DrnBusinessGroup.Store, 100, 0 ),
			Place( "west", "W", DrnBusinessGroup.Store, 0, 100 ), Place( "none", "?", DrnBusinessGroup.Store, 0, 0, located: false ) );
		MapPin P( string id ) => pins.Single( p => p.Id == id );
		check( pins.Count == 3, "a place with no position has no pin" );
		check( P( "north" ).Top < P( "south" ).Top && MathF.Abs( P( "north" ).Left - P( "south" ).Left ) < 0.01f
			&& P( "west" ).Left < P( "south" ).Left, "north is up and west is left" );
		var tallPx = (P( "south" ).Top - P( "north" ).Top) * 10f;
		var widePx = (P( "south" ).Left - P( "west" ).Left) * 16f;
		check( MathF.Abs( tallPx - widePx ) < 0.5f, $"100 m north and 100 m west are the same length on screen: {tallPx} {widePx}" );
		check( pins.All( p => p.Left is >= 0 and <= 100 && p.Top is >= 0 and <= 100 ), "every pin is inside the map" );
		var close = Pins( Place( "a", "A", DrnBusinessGroup.Store, 0, 0 ), Place( "b", "B", DrnBusinessGroup.Store, 2, 0 ) );
		check( MathF.Abs( close[0].Top - close[1].Top ) < 5, "two near places are not spread across the whole map" );

		GameManager.LocalEmsCalls = new() { new( Guid.NewGuid(), "Sam", DrnEmsCallState.Waiting, 0, null, 25, 30 * Metre, 0, 0 ) };
		GameManager.Pins.Add( new( 42, "Jo", true, new( 0, 30 * Metre, 0 ) ) );
		Player.Current = new() { WorldPosition = new( 5 * Metre, 5 * Metre, 0 ) };
		Player.Current.EyeTransform.Rotation.Value = 90;
		pins = Pins( Place( "a", "A", DrnBusinessGroup.Store, 0, 0 ) );
		check( pins.Select( p => p.Kind ).SequenceEqual( new[] { PinKind.Place, PinKind.Call, PinKind.Party, PinKind.You } ),
			"places, emergency calls, party members and you, with you drawn last" );
		check( pins[^1].Turn == -90 && PinTurn( pins[^1] ) == "transform: rotate(-90deg);" && pins[1].Title == "Sam" && pins[2].Icon == "star",
			"your pin turns with you, a call names the patient and the leader has a star" );
		GameManager.LocalEmsCalls = new();
		GameManager.Pins.Clear();

		page.ChooseMapPin( "a", new() );
		check( page.mapChosen == "a", "clicking a pin chooses it" );
		page.ChooseMapPin( "a", new() );
		check( page.mapChosen == null, "clicking it again lets it go" );

		// A parcel cached before this visit is not shown until the host sends a fresh one.
		page = new DrnCityPage { tab = "map" };
		page.mapArea.Box.Rect = new( 1600, 1000 );
		var parcel = new Parcel( Guid.NewGuid(), new( 10 * Metre, 0, 0 ) );
		GameManager.LocalServices = new() { Parcel = parcel };
		GameManager.ServiceRequests = 0;
		page.BindMapServices();
		check( page.CourierMapDestination() == null && GameManager.ServiceRequests == 1, "a cached parcel is withheld and asked for again" );
		foreach ( var wait in new[] { 6.1, 12.1, 24.1, 60.0 } ) { RealTime.NowDouble += wait; page.BindMapServices(); }
		check( GameManager.ServiceRequests == 4, "the map asks four times at most" );
		GameManager.LocalServices = new() { Parcel = parcel };
		page.BindMapServices();
		pins = Pins();
		check( pins.Any( p => p.Kind == PinKind.Courier && p.Title == "Parcel drop" ), "the fresh parcel gets a pin" );
		// B-36: the pin follows the parcel: a new drop moves it, and a delivered or cancelled one takes it away.
		var first = pins.Single( p => p.Kind == PinKind.Courier );
		GameManager.LocalServices = new() { Parcel = new Parcel( Guid.NewGuid(), new( 25 * Metre, 0, 0 ) ) };
		check( page.CourierMapDestination() == new Vector3( 25 * Metre, 0, 0 ) && Pins().Single( p => p.Kind == PinKind.Courier ).Title == first.Title, "a new parcel moves the pin" );
		GameManager.LocalServices = new();
		check( page.CourierMapDestination() == null && Pins().All( p => p.Kind != PinKind.Courier ), "no parcel, no pin" );
		GameManager.LocalServices = new() { Parcel = parcel };


		// The overview picture uses the same fit as the pins.
		page.courierSelection = null;
		GameManager.LocalServices = new();
		Game.ActiveScene = new();
		Game.ActiveScene.Components.Add( new MapInstance { MapName = OverviewMap } );
		FileSystem.Mounted.Content[OverviewImage] = "";
		FileSystem.Mounted.Content[OverviewFrameFile] = $"{{\"centerX\":0,\"centerY\":0,\"worldSize\":{(400 * Metre).ToString( System.Globalization.CultureInfo.InvariantCulture )}}}";
		pins = Pins( Place( "a", "A", DrnBusinessGroup.Store, 100, 100 ), Place( "b", "B", DrnBusinessGroup.Store, -50, -20 ) );
		var numbers = System.Text.RegularExpressions.Regex.Matches( page.OverviewStyle().Split( ';', 2 )[1], @"-?\d+(\.\d+)?%" )
			.Select( m => float.Parse( m.Value.TrimEnd( '%' ), System.Globalization.CultureInfo.InvariantCulture ) ).ToArray();
		// The picture's top edge is world +X and its left edge world +Y: 100 m north, 100 m west is a quarter in from both.
		var a = pins.Single( p => p.Id == "a" );
		check( MathF.Abs( numbers[0] + numbers[2] * 0.25f - a.Left ) < 0.1f && MathF.Abs( numbers[1] + numbers[3] * 0.25f - a.Top ) < 0.1f,
			$"a pin lies on its own spot in the overview picture: {string.Join( " ", numbers )} vs {a.Left} {a.Top}" );
		Game.ActiveScene = null;
		check( page.OverviewStyle() == null, "other maps keep the plain backdrop" );
	}
}
