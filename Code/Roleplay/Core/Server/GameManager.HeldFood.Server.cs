using DarkRPNext;

public sealed partial class GameManager
{
	partial void SuggestHeldFood( Connection owner, ref string message ) =>
		ReadFoodSuggestion( owner, false, ref message );

	partial void SuggestHeldFoodFrench( Connection owner, ref string message ) =>
		ReadFoodSuggestion( owner, true, ref message );

	private void ReadSuggestedMeal( Connection owner, bool french, Guid request )
	{
		if ( request == Guid.Empty || !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( owner ) ) return;
		var session = sessions[owner.Id];
		var profile = Accounts.Get( owner.Id );
		var handle = session.Needs;
		bool CurrentReader() => ProfileReady( owner ) && owner.IsActive && Connection.All.Contains( owner )
			&& ReferenceEquals( Connection.Find( owner.Id ), owner ) && sessions[owner.Id] == session
			&& session.Needs == handle && ReferenceEquals( profile, Accounts.Get( owner.Id ) );

		var now = Time.NowDouble;
		if ( profile is null || !CurrentReader() || !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() || !RpConfig.Current.Enabled( "Characters" ) ) return;
		var settings = RpConfig.Current;
		var policy = needsSetup.Policy;
		var food = needsSetup.Food;
		var shop = ShopStartup.Get( Scene );
		string message = null;
		var choice = ReadFoodSuggestion( owner, french, ref message );
		if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current )
			|| !ReferenceEquals( policy, needsSetup.Policy ) || !ReferenceEquals( food, needsSetup.Food )
			|| !ReferenceEquals( shop, ShopStartup.Get( Scene ) ) ) return;
		if ( choice.ProductId is { } id && (!CurrentNeedsSession( owner, session )
			|| profile.Inventory.GetValueOrDefault( id ) <= 0 || shop?.ApprovalIdentity( id ) is null
			|| choice.Gain <= 0) ) return;

		using ( Rpc.FilterInclude( owner ) )
			ReceiveSuggestedMeal( owner.Id, request, choice.ProductId ?? "", choice.Gain );
	}

	private FoodPreviewResult ReadFoodSuggestion( Connection owner, bool french, ref string message )
	{
		if ( !needsSetup.ShowFoodSuggestion || !RpConfig.Current.Enabled( "Inventory" )
			|| !sessions.TryGetValue( owner.Id, out var session ) || !CurrentNeedsSession( owner, session )
			|| Accounts.Get( owner.Id ) is not { } before ) return default;

		var handle = session.Needs;
		if ( ShopStartup.Get( Scene ) is not { } shop || !shop.TryGetApprovedProducts( out var products )
			|| !CurrentNeedsSession( owner, session ) || session.Needs != handle
			|| !ReferenceEquals( Accounts.Get( owner.Id ), before ) || !needsSetup.ShowFoodSuggestion
			|| !RpConfig.Current.Enabled( "Inventory" ) ) return default;

		// This read never creates, replaces or consumes a meal offer.
		SampleNeeds( session, Time.NowDouble );
		var avoidWaste = needsSetup.AvoidFoodWaste;
		if ( !needs.TrySuggestFood( owner.Id, handle, needsSetup.Food, products, before.Inventory, out var choice, avoidWaste ) )
		{
			if ( avoidWaste )
			{
				message = french ? "Aucun aliment de votre inventaire ne peut apporter tous ses points de satiété pour le moment."
					: "No held food can restore its full amount right now.";
				return default;
			}
			message = french ? "Aucun aliment de votre inventaire ne peut augmenter votre satiété pour le moment."
				: "No held food can restore fullness right now.";
			return default;
		}

		message = french
			? $"Aliment suggéré : {choice.ProductId} (+{choice.Gain} de satiété). Consultez l’aperçu dans votre inventaire avant de le consommer."
			: $"Suggested food: {choice.ProductId} (+{choice.Gain} fullness). Preview it in Inventory before use.";
		return choice;
	}

	partial void SendHeldFood( Connection owner, int page, Guid requestId )
	{
		const int size = 4;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || page < 1 || page > int.MaxValue / size
			|| requestId == Guid.Empty || !ProfileReady( owner ) || !Connection.All.Contains( owner ) ) return;

		var session = sessions[owner.Id];
		var before = Accounts.Get( owner.Id );
		var handle = session.Needs;
		bool CurrentRequest() => ProfileReady( owner ) && Connection.All.Contains( owner )
			&& sessions[owner.Id] == session && ReferenceEquals( Accounts.Get( owner.Id ), before );

		bool Available() => RpConfig.Current.Enabled( "Inventory" ) && needsSetup.ShowFoodPicker
			&& handle is not null && session.Needs == handle;

		var rows = "";
		if ( Available() && ShopStartup.Get( Scene ) is { } shop
			&& shop.TryGetApprovedProducts( out var products ) && CurrentRequest() && Available() )
		{
			// Discovery can run addon callbacks. Only sample the original session after rechecking its identity.
			SampleNeeds( session, Time.NowDouble );
			var foods = before.Inventory.Where( item => needs.TryPreviewFood( owner.Id, handle,
				needsSetup.Food, products, item.Key, item.Value, out _ ) );
			rows = string.Join( "\n", foods.OrderBy( item => item.Key, StringComparer.Ordinal )
				.Skip( (page - 1) * size ).Take( size ).Select( item => $"{item.Key}:{item.Value}" ) );
		}

		if ( !CurrentRequest() ) return;
		using ( Rpc.FilterInclude( owner ) )
			ReceiveHeldItems( owner.Id, page, requestId, rows );
	}
}
