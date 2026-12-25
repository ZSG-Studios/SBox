#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Client;

// The host sends the armor tier and answers the first hotbar read once, around the spawn. If that single message is
// missed, or a later request times out, nothing else asks again: the tier stays unknown and the hotbar keys stay dead
// until the Inventory page is opened. These are plain reads through the existing owner-only requests.
internal sealed partial class DrnHudMount
{
	private const int ArmorReads = 3;
	private Player recoveryPawn;
	private double barRetryAt, barRetryWait, armorRetryAt;
	private int armorReads;

	private void RecoverOwnerState()
	{
		if ( !ReferenceEquals( recoveryPawn, pawn ) )
		{
			recoveryPawn = pawn;
			barRetryAt = armorRetryAt = 0;
			armorReads = 0;
		}
		// An open menu page runs its own reads, and the host drops requests that arrive too close together.
		if ( CityOverlay.ActiveOverlay( Scene ) != null ) return;
		var now = RealTime.NowDouble;
		RecoverHotbar( now );
		RecoverArmor( now );
	}

	private void RecoverHotbar( double now )
	{
		if ( inventory is null || !ReferenceEquals( DrnLoadout.Inventory, inventory ) || DrnLoadout.Ready )
		{
			barRetryAt = 0;
			return;
		}
		if ( DrnLoadout.Busy ) return;
		if ( barRetryAt <= 0 )
		{
			// The first request went unanswered: ask again at once, then wait longer each time.
			barRetryWait = 1;
			barRetryAt = now;
		}
		if ( now >= barRetryAt )
		{
			DrnLoadout.QueueRefresh();
			barRetryWait = Math.Min( barRetryWait * 2, 60 );
			barRetryAt = now + barRetryWait;
		}
	}

	// A worn item registered without a tier also reads as null, so stop after a few answers.
	private void RecoverArmor( double now )
	{
		if ( GameManager.LocalArmorTier is not null )
		{
			armorRetryAt = 0;
			armorReads = 0;
			return;
		}
		if ( armorReads >= ArmorReads || pawn.Health <= 0 ) return;
		if ( now >= armorRetryAt )
		{
			armorReads++;
			armorRetryAt = now + 5 * armorReads;
			GameManager.ReadEquipment( Guid.NewGuid() );
		}
	}
}
#endif
