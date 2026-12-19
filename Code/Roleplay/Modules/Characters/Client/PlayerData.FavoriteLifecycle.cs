#if !SERVER
using DarkRPNext;
using DarkRPNext.Client;

// Client lifecycle for the favourite tints in Shared/Appearance.cs. What remains of the retired
// AppearanceRecall: the per-job looks and the restore recall went with the appearance editor.
public sealed partial class PlayerData
{
	protected override void OnUpdate()
	{
		// Reading the favourites retires them when the owner changed (owner turnover, same-ID reconnect),
		// even if nothing else reads them in between.
		if ( favoriteOwner != null ) FavoriteTint();
	}

	protected override void OnDisabled()
	{
		ClearFavoriteTints();
		base.OnDisabled();
	}
}
#endif
