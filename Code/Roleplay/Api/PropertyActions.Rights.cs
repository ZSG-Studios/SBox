#if !SERVER
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class PropertyActions
{
	/// <summary>Ask for the local player's Use and Lock rights on the aimed door.
	/// True means the client attempted the request. Read the private reply for the result.</summary>
	public static bool TryRequestMyRights()
	{
		if ( Connection.Local is not { } local || !CityOverlay.HasLiveRecipient( GameManager.Current, local.Id ) )
			return false;

		GameManager.InspectMyPropertyRights();
		return true;
	}
}
#endif
