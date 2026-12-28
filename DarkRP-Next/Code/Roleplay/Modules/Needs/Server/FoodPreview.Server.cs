namespace DarkRPNext;

/// <summary>One approved unit. OfferedGain is the configured amount before the fullness cap.</summary>
internal readonly record struct FoodPreviewResult( string ProductId, int CurrentFullness, int OfferedGain, int ResultingFullness )
{
	internal int Gain => ResultingFullness - CurrentFullness;
}

/// <summary>Preview one unit using the caller's current definitions and held count.</summary>
internal static class FoodPreview
{
	internal static int Gain( NeedsController needs, FoodApprovals approvals, ProductCatalog current,
		string productId, int heldCount ) =>
		TryPreview( needs, approvals, current, productId, heldCount, out var result ) ? result.Gain : 0;

	internal static bool TryPreview( NeedsController needs, FoodApprovals approvals, ProductCatalog current,
		string productId, int heldCount, out FoodPreviewResult result )
	{
		result = default;
		if ( needs is null || approvals is null || current is null || heldCount <= 0
			|| !approvals.TryGetPoints( productId, out var points )
			|| current.Resolve( productId ).Definition is null ) return false;

		var gain = needs.PreviewRestore( points );
		if ( gain <= 0 ) return false;

		var fullness = needs.Fullness;
		result = new FoodPreviewResult( productId, fullness, points, fullness + gain );
		return true;
	}
}
