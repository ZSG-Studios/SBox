#if !SERVER
using DarkRPNext;

// Editor dev session only: the editor's own player shows the vest its test profile wears, or a level set by hand.
public sealed partial class GameManager
{
	private int devArmorLook = -1;

	[ConCmd( "rp_dev_armor", Help = "Editor dev session: show worn armor level 0-5 on yourself (0 none), or -1 to follow the equipped test vest." )]
	public static void DevArmorCommand( int level = -1 )
	{
		if ( DrnDevSession.Active && Current is { } manager ) manager.devArmorLook = Math.Clamp( level, -1, DrnWornArmor.Looks );
	}

	internal void DevWornArmor()
	{
		if ( !DrnDevSession.Active || Player.FindLocalPlayer() is not { } pawn || !pawn.IsValid() || !pawn.PlayerData.IsValid() ) return;
		var item = devProfile is { } dev && dev.Equipped.TryGetValue( DrnEquipmentSlotDefinition.Armor, out var id ) ? DevItem( id ) : null;
		if ( devArmorLook == 0 ) item = null;
		else if ( devArmorLook > 0 )
			item = new DrnItemDefinition { Id = "dev.armor", Slot = DrnEquipmentSlotDefinition.Armor, ArmorPoints = devArmorLook * 20,
				ArmorTier = new[] { "HG1", "HG2", "RF1", "RF2", "RF3" }[devArmorLook - 1] };
		var packed = DrnWornArmor.Pack( item );
		if ( pawn.PlayerData.WornArmor != packed ) pawn.PlayerData.WornArmor = packed;
	}
}
#endif
