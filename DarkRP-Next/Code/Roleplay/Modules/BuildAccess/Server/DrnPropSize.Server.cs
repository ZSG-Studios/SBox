namespace DarkRPNext;

/// <summary>
/// Host: the operator's size budget (<c>MaxPropSize</c>, metres, 0 = no limit). A newly spawned, pasted or tool-built root
/// whose world bounds have any edge longer than the budget is destroyed before the burst is charged, and the player
/// gets <see cref="DrnBuildRefusal.TooLarge"/>. Checked by DrnSpawnAudit and DrnPlacementAudit through BuildingTools.
/// </summary>
internal static class DrnPropSize
{
	private const float UnitsPerMetre = 39.37f;

	internal static bool TooLarge( GameObject root )
	{
		if ( !Networking.IsHost || !root.IsValid() || root.IsDestroyed || !RpConfig.EnsureLoaded() ) return false;
		var budget = RpConfig.Current.MaxPropSize;
		if ( budget <= 0 ) return false;
		var size = root.GetBounds().Size;
		var longest = MathF.Max( size.x, MathF.Max( size.y, size.z ) );
		return float.IsFinite( longest ) && longest > budget * UnitsPerMetre;
	}
}
