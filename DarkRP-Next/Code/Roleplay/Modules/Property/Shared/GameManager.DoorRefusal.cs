using DarkRPNext;

namespace DarkRPNext
{
	/// <summary>Why a door refused a player (P-07, Server APIs). The door module picks the check that failed.</summary>
	public enum DrnDoorRefusal : byte
	{
		/// <summary>A job-gated door (DrnJobDoors) and the player holds none of its jobs.</summary>
		JobOnly,
		/// <summary>Locked, and the player has no key or access right.</summary>
		Locked,
		/// <summary>A city door during a lockdown.</summary>
		Lockdown,
		/// <summary>Sealed shut (custody, staff or map rules).</summary>
		Sealed,
	}
}

// P-07 door refusal text (Server APIs): doors have no text channel, so a refused player only heard the rattle. The door
// module (Downtown) calls SendDoorRefusal where it refuses; the player's client raises DoorRefusalReply with a reason code
// and short English text ("Police only.", "This door is locked."), and HUD shows it as a short notice. Host only, at most
// one per player each DoorRefusalInterval seconds. Host text: GameManager.DoorRefusal.Server.cs; editor dev session:
// GameManager.DoorRefusal.Dev.cs.
public sealed partial class GameManager
{
	/// <summary>Seconds between two door refusal notices to one player (repeated Use on a refused door stays quiet).</summary>
	internal const double DoorRefusalInterval = 1.5;

	internal const int DoorRefusalTextMax = 96;

#if !SERVER
	/// <summary>A door refused the local player: reason code and short English text.</summary>
	internal static event Action<DrnDoorRefusal, string> DoorRefusalReply;
#endif

	/// <summary>
	/// Tell <paramref name="caller"/> why <paramref name="door"/> refused them. Host only (call it from the host's door handler,
	/// right where it refuses); does nothing elsewhere. Never decides anything: the door module has already refused.
	/// </summary>
	internal static void SendDoorRefusal( Connection caller, GameObject door, DrnDoorRefusal reason )
	{
		if ( !Networking.IsHost || caller is null || Current is not { } manager || !Enum.IsDefined( typeof( DrnDoorRefusal ), reason ) ) return;
		var text = "";
#if SERVER
		text = manager.DoorRefusalText( caller, door, reason );
#else
		manager.DevDoorRefusalText( caller, door, reason, ref text );
#endif
		manager.DeliverDoorRefusal( caller, reason, text );
	}

	private readonly Dictionary<Guid, double> doorRefusalNext = new();

	private void DeliverDoorRefusal( Connection caller, DrnDoorRefusal reason, string text )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return;
		var now = RealTime.NowDouble;
		if ( doorRefusalNext.TryGetValue( caller.Id, out var next ) && now < next ) return;
		if ( doorRefusalNext.Count > 256 )
			foreach ( var stale in doorRefusalNext.Where( pair => pair.Value <= now ).Select( pair => pair.Key ).ToArray() )
				doorRefusalNext.Remove( stale );
		doorRefusalNext[caller.Id] = now + DoorRefusalInterval;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveDoorRefusal( caller.Id, (byte)reason, ListingField( text, DoorRefusalTextMax ) );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveDoorRefusal( Guid recipient, byte reason, string text )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) ) return;
		if ( !Enum.IsDefined( typeof( DrnDoorRefusal ), reason ) ) return;
		var clean = ListingField( text, DoorRefusalTextMax );
		if ( clean.Length > 0 ) DoorRefusalReply?.Invoke( (DrnDoorRefusal)reason, clean );
#endif
	}

	/// <summary>Fixed English text for a reason (also the fallback when a job-gated door's jobs cannot be named).</summary>
	internal static string DoorRefusalDefault( DrnDoorRefusal reason ) => reason switch
	{
		DrnDoorRefusal.JobOnly => "Staff only.",
		DrnDoorRefusal.Locked => "This door is locked.",
		DrnDoorRefusal.Lockdown => "Lockdown: police and the Mayor only.",
		_ => "This door is sealed.",
	};

#if !SERVER
	partial void DevDoorRefusalText( Connection caller, GameObject door, DrnDoorRefusal reason, ref string text );
#endif
}
