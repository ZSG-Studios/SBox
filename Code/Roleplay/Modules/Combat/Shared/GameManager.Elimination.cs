using DarkRPNext;

// U6-10 kill feed route (Server APIs): one host broadcast per player death, for HUD's kill feed. Sandbox raises
// Global.IPlayerEvents.OnPlayerDied on every machine (Player.NotifyDeath); only the host turns it into an EliminationReply,
// so each death arrives exactly once. Player deaths only: NPC deaths (business clerks, doctors, crews) are never sent.
// Sandbox's own Feed panel is not mounted and stays untouched.
public sealed partial class GameManager
{
	/// <summary>Most eliminations sent in one second; a burst beyond it is dropped (logged once a second).</summary>
	internal const int EliminationsPerSecond = 20;

#if !SERVER
	/// <summary>One player death, as the host saw it. Raised once per death on every client.</summary>
	internal static event Action<DrnElimination> EliminationReply;
#endif

	private double eliminationWindow;
	private int eliminationCount;
	private long eliminationSerial;

	/// <summary>Host only: build and broadcast one player death.</summary>
	internal void BroadcastElimination( Player victim, PlayerDiedParams args )
	{
		if ( !Networking.IsHost || !victim.IsValid() || victim.Scene != Scene ) return;
		var allowed = false;
#if SERVER
		allowed = Application.IsDedicatedServer;
#else
		DevSessionActive( ref allowed );
#endif
		if ( !allowed ) return;
		var now = RealTime.NowDouble;
		if ( now >= eliminationWindow + 1 ) { eliminationWindow = now; eliminationCount = 0; }
		if ( ++eliminationCount > EliminationsPerSecond )
		{
			if ( eliminationCount == EliminationsPerSecond + 1 ) Log.Warning( "[drn.combat] Kill feed burst: further deaths this second were not broadcast." );
			return;
		}

		var owner = victim.Network.Owner;
		var victimId = (long)(owner?.SteamId ?? default);
		var victimName = EliminationName( owner ) ?? "Unknown";
		var source = args.Instigator?.GetComponentInParent<IKillSource>( true );
		var npc = source is null ? args.Instigator?.GetComponentInParent<Sandbox.Npcs.BaseNpc>( true ) : null;
		var suicide = args.Instigator == victim.GameObject || (source is Player p && p == victim);
		string attacker = null;
		long attackerId = 0;
		var byNpc = false;
		if ( !suicide )
		{
			if ( source is Player killer ) { attacker = EliminationName( killer.Network.Owner ) ?? source.DisplayName; attackerId = source.SteamId; }
			else if ( source is not null ) { attacker = source.DisplayName; attackerId = source.SteamId; byNpc = source.Tags?.Contains( "npc" ) == true; }
			else if ( npc is not null ) { attacker = npc.DisplayName; byNpc = true; }
		}
		var icon = KillIcon( args.Weapon )?.ResourcePath ?? "";
		var weapon = KillWeaponName( args.Weapon );
		var tags = args.Tags?.ToString() ?? "";
		ReceiveElimination( ++eliminationSerial, ListingField( victimName, 48 ), victimId, ListingField( attacker, 48 ), attackerId, byNpc,
			suicide, ListingField( weapon, 48 ), ListingField( icon, 160 ), ListingField( tags, 128 ) );
	}

	/// <summary>
	/// What the kill message and the admin log call the weapon. A blast is its own object ("explosion_med"), so a
	/// rocket's is named for the launcher: the blast ignores the rocket it came from.
	/// </summary>
	internal static string KillWeaponName( GameObject weapon )
	{
		if ( !weapon.IsValid() ) return "";
		var blast = weapon.GetComponent<RadiusDamage>();
		return blast.IsValid() && blast.Ignore.IsValid() && blast.Ignore.GetComponent<RpgProjectile>().IsValid() ? "rpg" : weapon.Name;
	}

	// The character name when one is set (host), else the Steam display name.
	private string EliminationName( Connection connection )
	{
		if ( connection is null ) return null;
		string name = null;
		ReadEliminationName( connection, ref name );
		return string.IsNullOrWhiteSpace( name ) ? connection.DisplayName : name;
	}

	partial void ReadEliminationName( Connection connection, ref string name );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	private void ReceiveElimination( long serial, string victim, long victimId, string attacker, long attackerId, bool byNpc,
		bool suicide, string weapon, string icon, string tags )
	{
#if !SERVER
		if ( Application.IsDedicatedServer || serial <= 0 ) return;
		EliminationReply?.Invoke( new DrnElimination( serial, victim ?? "", victimId, attacker ?? "", attackerId, byNpc, suicide,
			weapon ?? "", icon ?? "", tags ?? "" ) );
#endif
	}
}

namespace DarkRPNext
{
	/// <summary>
	/// One player death. <paramref name="Attacker"/> is empty for a world death or a suicide (<paramref name="Suicide"/>);
	/// <paramref name="AttackerSteamId"/> is 0 unless a player killed. <paramref name="Icon"/> is the kill icon texture path
	/// (Texture.Load), empty when none; <paramref name="Tags"/> are the damage tags (e.g. "bullet head").
	/// <paramref name="Serial"/> increases per host session, so a client can ignore repeats.
	/// </summary>
	public readonly record struct DrnElimination( long Serial, string Victim, long VictimSteamId, string Attacker, long AttackerSteamId,
		bool ByNpc, bool Suicide, string Weapon, string Icon, string Tags );

	/// <summary>Routes Sandbox's player death event to the host broadcast.</summary>
	internal sealed class DrnEliminationSystem : GameObjectSystem<DrnEliminationSystem>, Global.IPlayerEvents
	{
		public DrnEliminationSystem( Scene scene ) : base( scene ) { }

		void Global.IPlayerEvents.OnPlayerDied( Player player, PlayerDiedParams args )
		{
			if ( !Networking.IsHost || GameManager.Current is not { } manager || manager.Scene != Scene ) return;
			try { manager.BroadcastElimination( player, args ); }
			catch ( Exception e ) { Log.Warning( $"Kill feed broadcast skipped: {e.Message}" ); }
		}
	}
}
