#if !SERVER
namespace DarkRPNext.Api;

public static partial class JobActions
{
	/// <summary>Request an optional job after explicit confirmation. True validates the exact
	/// ID locally. Only the private host reply establishes the outcome.</summary>
	public static bool TryApply( string id, bool french )
	{
		if ( !ValidOptionalId( id ) ) return false;
		GameManager.ApplyJobLocalized( id, french );
		return true;
	}
}
#endif
