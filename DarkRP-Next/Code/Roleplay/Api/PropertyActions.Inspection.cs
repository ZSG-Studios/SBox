#if !SERVER
namespace DarkRPNext.Api;

public static partial class PropertyActions
{
	/// <summary>Ask for an English or French inspection of the targeted door. The host resolves the property.</summary>
	public static void RequestInspection( bool french ) => GameManager.InspectLocalizedProperty( french );
}
#endif
