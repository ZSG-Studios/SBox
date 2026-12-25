#if !SERVER
using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

// GameManager's party state exists only on the client (Modules/Parties/Shared/GameManager.Parties.cs).
public partial class DrnPartyCard
{
	private Action onChanged;

	partial void Listen( bool on )
	{
		onChanged ??= Answered;
		GameManager.LocalPartyChanged -= onChanged;
		if ( on ) GameManager.LocalPartyChanged += onChanged;
	}

	partial void Read( ref DrnPartyView current, ref bool known )
	{
		known = GameManager.LocalPartyState is not null;
		current = GameManager.LocalParty;
	}

	partial void Ask() => GameManager.RequestPartyState();

	partial void Look( DrnPartyView current ) => Gather( current, info );

	/// <summary>What this client can see of each online member, for the HUD card and the Party page: the roster's public job,
	/// the networked pawns, and the cash the host sends to members of the same party.</summary>
	internal static void Gather( DrnPartyView current, System.Collections.Generic.Dictionary<long, MemberInfo> info )
	{
		info.Clear();
		if ( GameManager.Current?.Scene is not { } scene || !scene.IsValid() ) return;
		var me = Player.FindLocalPlayer();
		var mine = Connection.Local is { } local ? (long)local.SteamId : 0;
		var pawns = scene.GetAllComponents<Player>().ToList();
		foreach ( var member in current.Members.Where( m => m is { Online: true } ) )
		{
			var connection = Connection.All.FirstOrDefault( c => (long)c.SteamId == member.Account );
			if ( connection is null )
			{
				if ( GameManager.DevPartyCrewInfo( member.Account, out var role, out var spawned, out var life, out var vest, out var tier, out var far ) )
				{
					info[member.Account] = new MemberInfo( role, spawned, (int)life, (int)vest, spawned ? far : null, Level: tier, Down: spawned && life <= 0,
						Wanted: DrnWanted.IsWanted( member.Account ), Cash: GameManager.PartyCash( member.Account ) );
					continue;
				}
				// The editor dev session has no connection for its stand-in member.
				if ( GameManager.DevPartyMemberInfo( member.Account, out var job, out var health, out var armour ) )
					info[member.Account] = new MemberInfo( job, true, (int)MathF.Ceiling( health ), (int)MathF.Ceiling( armour ), null,
						Level: armour > 0 ? "RF1" : "", Wanted: DrnWanted.IsWanted( member.Account ), // a stand-in's rating, dev only
						Cash: GameManager.PartyCash( member.Account ) );
				continue;
			}
			var self = member.Account == mine;
			var pawn = self ? me : pawns.FirstOrDefault( p => p.IsValid() && p.Network.Owner is { } owner && (long)owner.SteamId == member.Account );
			var there = pawn.IsValid();
			int? metres = !self && there && me.IsValid() ? (int)MathF.Round( me.WorldPosition.Distance( pawn.WorldPosition ) * MetresPerUnit ) : null;
			info[member.Account] = new MemberInfo( DrnRosterJobs.For( connection ).Title, there,
				there ? (int)MathF.Ceiling( pawn.Health ) : 0, there ? (int)MathF.Ceiling( pawn.Armour ) : 0, metres,
				there ? (int)pawn.MaxHealth : 100, there ? (int)pawn.MaxArmour : 100,
				// The rating every client already has from the worn vest; your own comes from your equipment, as on the card.
				!there ? "" : (self ? GameManager.LocalArmorTier : null) is { } mineTier && DrnArmorLevels.Of( mineTier ) > 0 ? mineTier : DrnWornArmor.LevelOf( pawn ),
				DrnWanted.IsWanted( member.Account ), !self && DrnCommsVoice.IsTalking( connection ), there && pawn.Health <= 0,
				// Your own is the figure on your HUD, so the two never differ.
				self ? DrnMoneySnapshot.Read( GameManager.LocalHudEconomy.Wallet ).Hud.Cash : GameManager.PartyCash( member.Account ) );
		}
	}
}
#endif
