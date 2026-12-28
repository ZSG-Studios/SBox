using DarkRPNext;

// Editor dev session for P-07 door refusals (see DrnDevSession): the fixed text per reason, since dev doors have no job
// lists. rp_dev_door_refusal job|locked|lockdown|sealed sends one sample through the same reply RPC.
// Never compiled with SERVER and inert unless DrnDevSession.Active.
public sealed partial class GameManager
{
#if !SERVER
	partial void DevDoorRefusalText( Connection caller, GameObject door, DrnDoorRefusal reason, ref string text )
	{
		if ( DrnDevSession.Active ) text = DoorRefusalDefault( reason );
	}

	[ConCmd( "rp_dev_door_refusal", Help = "Editor dev session: send a sample door refusal (job, locked, lockdown or sealed)." )]
	public static void DevDoorRefusalSample( string kind = "job" )
	{
		if ( !DrnDevSession.Active || Current is not { } manager || Connection.Local is not { } local ) return;
		var reason = kind switch
		{
			"locked" => DrnDoorRefusal.Locked,
			"lockdown" => DrnDoorRefusal.Lockdown,
			"sealed" => DrnDoorRefusal.Sealed,
			_ => DrnDoorRefusal.JobOnly,
		};
		manager.doorRefusalNext.Remove( local.Id );
		manager.DeliverDoorRefusal( local, reason, reason == DrnDoorRefusal.JobOnly ? "Police only." : DoorRefusalDefault( reason ) );
	}
#endif
}
