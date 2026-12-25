namespace DarkRPNext.Client;

public partial class DrnStoreScreen
{
	internal static void CheckOffer( Action<bool, string> check )
	{
		Sent.All.Clear();
		var row = new DrnStoreRow( "pistol", "Pistol", 100, 1, 0, 3 );
		var screen = new DrnStoreScreen { Snapshot = new( Guid.NewGuid(), "Guns", DrnStoreKind.Gun, DrnStoreMode.Staffed, 25, new[] { row } ) };
		DrnStoreSite.Found = new() { TradeDistance = 100 };
		var duty = new DrnMyBusiness( "gun.one", "Guns", "clerk", "Clerk", false, true, DrnBusinessPermission.Sell );
		GameManager.LocalBusinesses = new List<DrnMyBusiness> { duty with { OnDuty = false } };
		check( !screen.CanOffer( row ), "off duty: no Offer button" );
		GameManager.LocalBusinesses = new List<DrnMyBusiness> { duty with { Permissions = DrnBusinessPermission.None } };
		check( !screen.CanOffer( row ), "without Sell: no Offer button" );
		GameManager.LocalBusinesses = new List<DrnMyBusiness> { duty };
		check( screen.CanOffer( row ) && !screen.CanOffer( row with { Stock = 0 } ), "on duty with Sell and stock" );

		Connection.Local = new() { SteamId = new( 7 ) };
		var near = new Connection { SteamId = new( 8 ), DisplayName = "Ana" };
		var far = new Connection { SteamId = new( 9 ), DisplayName = "Bo" };
		var down = new Connection { SteamId = new( 10 ), DisplayName = "Cy" };
		Connection.All.Clear();
		Connection.All.AddRange( new[] { Connection.Local, near, far, down } );
		Player.Local = new();
		Player.Pawns.Clear();
		Player.Pawns[near] = new() { WorldPosition = new( 90 ) };
		Player.Pawns[far] = new() { WorldPosition = new( 101 ) };
		Player.Pawns[down] = new() { Health = 0 };
		screen.ToggleOffer( row );
		check( screen.Offering( row ) && screen.nearby.Count == 1 && screen.nearby[0].Name == "Ana", "only living players within the site's trade distance" );
		screen.SendOffer( row, screen.nearby[0] );
		screen.SendOffer( row, screen.nearby[0] );
		check( Sent.Count( "trade" ) == 1 && (string)Sent.Last( "trade" )[0] == "8" && (string)Sent.Last( "trade" )[1] == "pistol", "one offer, by SteamID" );
		screen.ReceiveTrade( screen.offerRequest, DrnStoreRefusal.None, "pistol", "Ana" );
		check( DrnNotify.Shown[^1].Kind == DrnNotifyKind.Success && DrnNotify.Shown[^1].Title.StartsWith( "Offered Pistol to Ana." ) && !screen.Offering( row ), "offered" );
		screen.ToggleOffer( row );
		screen.SendOffer( row, screen.nearby[0] );
		screen.ReceiveTrade( screen.offerRequest, DrnStoreRefusal.TooFar, "pistol", "Ana" );
		check( DrnNotify.Shown[^1].Kind == DrnNotifyKind.Warning && DrnNotify.Shown[^1].Title == DrnStoreRules.Reason( DrnStoreRefusal.TooFar ), "the host's refusal is shown" );
		screen.SendOffer( row, screen.nearby[0] );
		screen.TickOffer( RealTime.NowDouble + 7 );
		check( !screen.OfferWaiting && DrnNotify.Shown[^1].Title.Contains( "didn't answer" ), "a silent host releases the button" );
	}
}
