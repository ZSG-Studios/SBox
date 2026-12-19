#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Client;

// GameManager.GovernmentStatusReply exists only on the client (Modules/Law/Shared/GameManager.Government.cs).
public partial class DrnEmergencyBanner
{
	private Action<Guid, DrnGovernmentStatus> onStatus;

	partial void Listen( bool on )
	{
		onStatus ??= ( _, status ) => Accept( status.Emergency, status.EmergencySecondsLeft, status.EmergencyReason, RealTime.NowDouble );
		GameManager.GovernmentStatusReply -= onStatus;
		if ( on ) GameManager.GovernmentStatusReply += onStatus;
	}

	partial void Ask() => GameManager.RequestGovernmentStatus( Guid.NewGuid() );
}
#endif
