#if SERVER
using DarkRPNext;

// Shows each player's worn armor to everyone. It follows the armor the equipment service has actually applied to the live
// pawn, so unequipping, dropping, losing the item, losing the right to wear it, death and a failed save all take it off.
public sealed partial class GameManager
{
	private sealed partial class Session
	{
		/// <summary>Where the armor was last shown, so it can be taken off after the pawn is gone.</summary>
		internal PlayerData WornArmorData;
	}

	/// <summary>Per frame on the host, after AdvanceEquipment.</summary>
	internal void AdvanceWornArmor()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() ) return;
		foreach ( var session in sessions.Values )
		{
			var pawn = session.EquipmentPawn;
			var live = pawn.IsValid() && pawn.Health > 0 && pawn.PlayerData.IsValid() ? pawn.PlayerData : null;
			if ( live is not null ) session.WornArmorData = live;
			if ( !session.WornArmorData.IsValid() ) continue;
			var worn = live is not null && session.ArmorApplied && session.Equipment?.InSlot( DrnEquipmentSlotDefinition.Armor ) is { } unit
				? DrnWornArmor.Pack( DrnItems.Resolve( unit.Product, false ) ) : 0;
			if ( session.WornArmorData.WornArmor != worn ) session.WornArmorData.WornArmor = worn;
		}
	}
}

namespace DarkRPNext
{
	/// <summary>Registers the built-in vests and keeps the replicated worn armor current on the dedicated host.</summary>
	internal sealed class DrnWornArmorHost : GameObjectSystem
	{
		public DrnWornArmorHost( Scene scene ) : base( scene )
		{
			if ( !Application.IsDedicatedServer ) return;
			DrnBuiltInArmor.Register();
			Listen( Stage.StartUpdate, 2, Advance, "Worn armor" );
		}

		private void Advance()
		{
			DrnBuiltInArmor.Register();
			if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceWornArmor();
		}
	}
}
#endif
