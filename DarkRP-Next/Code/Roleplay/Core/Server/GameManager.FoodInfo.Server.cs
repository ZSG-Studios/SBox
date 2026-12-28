using DarkRPNext;

public sealed partial class GameManager
{
	partial void ReadFoodInfo( Connection owner, string productId, ref string message ) =>
		ReadFoodInfo( owner, productId, false, ref message );

	partial void ReadFoodInfoFrench( Connection owner, string productId, ref string message ) =>
		ReadFoodInfo( owner, productId, true, ref message );

	private void ReadFoodInfo( Connection owner, string productId, bool french, ref string message )
	{
		if ( !AddonMetadata.ValidId( productId ) || !ProfileReady( owner ) || !needsSetup.ShowFoodInfo
			|| RpConfig.Current is not { } settings || !settings.Enabled( "Inventory" ) || !settings.Enabled( "Commerce" ) ) return;

		var session = sessions[owner.Id];
		var handle = session.Needs;
		var policy = needsSetup.Policy;
		var food = needsSetup.Food;
		NeedsStatus status = default;
		bool CurrentRequest() => Application.IsDedicatedServer && Networking.IsHost && owner.IsActive
			&& Connection.All.Contains( owner ) && ProfileReady( owner ) && sessions[owner.Id] == session
			&& session.Needs == handle && needs.TryGetStatus( owner.Id, handle, out status ) && status.Enabled
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, needsSetup.Policy )
			&& ReferenceEquals( food, needsSetup.Food );

		// Discovery may run provider callbacks. Use only the original session and approval snapshots.
		if ( !CurrentRequest() || ShopStartup.Get( Scene ) is not { } shop
			|| !shop.TryGetApprovedProducts( out var products ) || !CurrentRequest()
			|| !ReferenceEquals( shop, ShopStartup.Get( Scene ) )
			|| products.Resolve( productId ).Definition is null || shop.ApprovalIdentity( productId ) is null
			|| !food.TryGetPoints( productId, out var points ) ) return;

		message = french ? $"{productId} | Satiété de base : +{points} avant plafonnement."
			: $"{productId} | Base fullness: +{points} before cap.";
		if ( !needsSetup.ShowFoodCapacity ) return;

		var room = 100 - status.Fullness;
		var gain = Math.Min( room, points );
		message += french ? $" Capacité restante : {room}. Gain actuel : +{gain}."
			: $" Remaining room: {room}. Effective gain: +{gain}.";
	}

	private void ReadHeldFoodComparison( Connection owner, string first, string second, bool french )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( owner ) ) return;
		var session = sessions[owner.Id];
		var profile = Accounts.Get( owner.Id );
		bool CurrentOwner() => ProfileReady( owner ) && sessions[owner.Id] == session && owner.IsActive
			&& ReferenceEquals( Connection.Find( owner.Id ), owner ) && Connection.All.Contains( owner )
			&& ReferenceEquals( Accounts.Get( owner.Id ), profile );

		var now = Time.NowDouble;
		if ( !CurrentOwner() || !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;

		var message = french ? "Comparaison des aliments indisponible." : "Food comparison unavailable.";
		var handle = session.Needs;
		var policy = needsSetup.Policy;
		var food = needsSetup.Food;
		if ( first != second && AddonMetadata.ValidId( first ) && AddonMetadata.ValidId( second )
			&& needsSetup.ShowFoodCapacity && RpConfig.Current is { } settings
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" ) && settings.Enabled( "Commerce" )
			&& profile.Inventory.GetValueOrDefault( first ) > 0 && profile.Inventory.GetValueOrDefault( second ) > 0
			&& food.TryGetPoints( first, out var firstPoints ) && food.TryGetPoints( second, out var secondPoints )
			&& ShopStartup.Get( Scene ) is { } shop && shop.ApprovalIdentity( first ) is { } firstApproval
			&& shop.ApprovalIdentity( second ) is { } secondApproval && shop.TryGetApprovedProducts( out var products )
			&& CurrentOwner() && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( policy, needsSetup.Policy ) && ReferenceEquals( food, needsSetup.Food )
			&& ReferenceEquals( shop, ShopStartup.Get( Scene ) )
			&& ReferenceEquals( firstApproval, shop.ApprovalIdentity( first ) )
			&& ReferenceEquals( secondApproval, shop.ApprovalIdentity( second ) )
			&& products.Resolve( first ).Definition is not null && products.Resolve( second ).Definition is not null
			&& session.Needs == handle && needs.TryGetStatus( owner.Id, handle, out var status ) && status.Enabled )
		{
			var room = 100 - status.Fullness;
			string Row( string id, int points )
			{
				var gain = Math.Min( points, room );
				return french ? $"{id} | Gain de satiété +{gain}, excédent {points - gain}"
					: $"{id} | Fullness gain +{gain}, excess {points - gain}";
			}
			message = Row( first, firstPoints ) + "\n" + Row( second, secondPoints );
		}
		if ( CurrentOwner() ) Reply( owner, message );
	}
}
