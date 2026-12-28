#if SERVER
using System.Collections.Generic;
using DarkRPNext;

// Police equipment (R-49). Handcuffs send the ordinary Arrest action; the baton sends Stun, checked here: police on
// duty, the target in reach and not detained, at most one strike per officer every StunCooldown seconds. The stun
// itself is applied by the target's own client (movement is simulated there), see Shared/GameManager.Police.cs.
public sealed partial class GameManager
{
	private const double StunCooldown = 1.5;
	private readonly Dictionary<long, double> lastStunBy = new();

	private DrnGovernmentRefusal StunPlayer( Connection caller, Connection target, double now, out string message )
	{
		message = null;
		var seconds = governmentConfig.Current.BatonStunSeconds;
		if ( seconds <= 0 ) return DrnGovernmentRefusal.Disabled;
		if ( !IsPoliceOnDuty( caller ) ) return DrnGovernmentRefusal.NotAuthorized;
		if ( target is null ) return DrnGovernmentRefusal.NotOnline;
		if ( target == caller ) return DrnGovernmentRefusal.Self;
		if ( !WithinActionRange( caller, target ) ) return DrnGovernmentRefusal.TooFar;
		if ( CustodySecondsLeft( target.SteamId.Value ) > 0 ) return DrnGovernmentRefusal.InCustody;
		if ( lastStunBy.TryGetValue( caller.SteamId.Value, out var last ) && now - last < StunCooldown ) return DrnGovernmentRefusal.Cooldown;
		lastStunBy[caller.SteamId.Value] = now;
		using ( Rpc.FilterInclude( target ) ) ReceiveStun( target.Id, seconds );
		Reply( target, $"{caller.DisplayName} stunned you with a baton." );
		message = $"{target.DisplayName} is stunned for {seconds}s.";
		return DrnGovernmentRefusal.None;
	}
}
#endif
