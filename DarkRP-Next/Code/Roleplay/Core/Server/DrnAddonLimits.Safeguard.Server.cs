using DarkRPNext;

public static partial class DrnAddonLimits
{
	/// <summary>True once Safeguard has the server's own settings and <c>darkrp/safeguard.json</c>. A saved limit goes over those.</summary>
	public static bool SafeguardReady( Scene scene ) => RpConfig.EnsureLoaded() && DrnSafeguardBridge.Ready( scene );

	public static bool SafeguardDue( GameObject ledger ) => Due( ledger, RpConfig.Current );
}
