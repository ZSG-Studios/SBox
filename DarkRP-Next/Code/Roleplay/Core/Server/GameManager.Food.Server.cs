using DarkRPNext;

public sealed partial class GameManager
{
	private bool TryGetMeal( Connection owner, Session session, Profile before, string productId,
		out ProductCatalog products, out int held, out object approval )
	{
		products = null;
		approval = null;
		held = before.Inventory.GetValueOrDefault( productId );
		if ( held <= 0 || !needsSetup.Food.TryGetPoints( productId, out _ ) ) return false;

		var shop = ShopStartup.Get( Scene );
		if ( shop is null || !shop.TryGetApprovedProducts( out products )
			|| !ProfileReady( owner ) || !sessions.TryGetValue( owner.Id, out var current ) || current != session
			|| !ReferenceEquals( Accounts.Get( owner.Id ), before ) ) return false;

		approval = shop.ApprovalIdentity( productId );
		SampleNeeds( session, Time.NowDouble );
		return true;
	}

	partial void PreviewMeal( Connection owner, string argument, ref string message )
	{
		if ( !sessions.TryGetValue( owner.Id, out var session ) ) return;
		var split = argument.IndexOf( ' ' );
		var productId = split < 0 ? argument : argument[..split];
		var requestId = Guid.Empty;
		if ( !AddonMetadata.ValidId( productId ) || (split >= 0 &&
			(argument.Length - split != 33 || !Guid.TryParseExact( argument[(split + 1)..], "N", out requestId )
			|| requestId == Guid.Empty)) ) return;
		if ( session.Needs is null )
		{
			message = "Needs are disabled.";
			return;
		}

		var before = Accounts.Get( owner.Id );
		if ( !TryGetMeal( owner, session, before, productId, out var products, out var held, out var approval )
			|| !needs.TryPreviewFood( owner.Id, session.Needs, needsSetup.Food, products, productId, held, out var preview ) )
			return;

		// Preview only: eating goes through the Inventory (Survival's RequestConsume). A trailing request id is still accepted
		// so old callers parse, and ignored.
		message = $"{productId} (held: {held}) | Fullness: {preview.CurrentFullness} → {preview.ResultingFullness}/100. Preview only.";
	}
}
