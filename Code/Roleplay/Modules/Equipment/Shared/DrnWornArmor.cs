namespace DarkRPNext
{
	using System;

	/// <summary>
	/// The body armor a player visibly wears. The host packs it into one replicated number on PlayerData (WornArmor) from the
	/// armor slot; every client draws it (DrnWornArmorView). It only describes what is worn: Player.Armour is what protects.
	/// </summary>
	public static class DrnWornArmor
	{
		/// <summary>Looks 1–5, lightest to heaviest, in the order of the tiers HG1, HG2, RF1, RF2, RF3.</summary>
		public const int Looks = 5;
		private static readonly string[] tiers = { "HG1", "HG2", "RF1", "RF2", "RF3" };

		/// <summary>Tier code of the worn armor (HG1, HG2, RF1, RF2 or RF3), or "" when none is worn or it has no tier.</summary>
		public static string LevelOf( Player pawn ) => Tier( Worn( pawn ) );

		/// <summary>Full armor points of the worn piece, or 0 when none is worn.</summary>
		public static float MaxOf( Player pawn ) => Points( Worn( pawn ) );

		private static int Worn( Player pawn ) => pawn.IsValid() && pawn.PlayerData.IsValid() ? pawn.PlayerData.WornArmor : 0;

		/// <summary>Host: the number to replicate for one worn item. Zero when it grants no armor. An item without a known
		/// tier gets the look its points suggest, so vests from addons show up too.</summary>
		internal static int Pack( DrnItemDefinition item )
		{
			if ( item is null || item.Slot != DrnEquipmentSlotDefinition.Armor || item.ArmorPoints <= 0 ) return 0;
			var points = Math.Min( item.ArmorPoints, DrnItemDefinition.MaxArmorPoints );
			var tier = Array.IndexOf( tiers, item.ArmorTier );
			var look = tier >= 0 ? tier + 1 : Math.Clamp( (points + 19) / 20, 1, Looks );
			return look | (tier >= 0 ? 8 : 0) | points << 4;
		}

		/// <summary>1–5, or 0 for nothing (or a number this build does not know).</summary>
		internal static int Look( int packed ) => packed > 0 && (packed & 7) <= Looks ? packed & 7 : 0;
		internal static string Tier( int packed ) => Look( packed ) is > 0 and var look && (packed & 8) != 0 ? tiers[look - 1] : "";
		internal static int Points( int packed ) => Look( packed ) > 0 ? packed >> 4 : 0;

		/// <summary>How roomy a vest is cut: over shirts, over jackets, coats and thick outfits, or over a padded costume.
		/// The numbers rise with the room, so the thickest garment worn decides.</summary>
		internal const int ShirtCut = 0, WideCut = 1, CostumeCut = 2;
		private static readonly string[] cuts = { "", "_over", "_big" };
		private static readonly string[] thick = { "/jacket/", "/jumper/", "/full_outfit/", "jacket", "coat", "cardigan", "hoodie", "gown", "bear_jumper" };

		/// <summary>The vest for a look in one of the three cuts.</summary>
		internal static string ModelPath( int look, int cut ) =>
			look is < 1 or > Looks ? "" : $"models/drn/armor/armor_{look}{cuts[Math.Clamp( cut, ShirtCut, CostumeCut )]}.vmdl";

		/// <summary>The cut a garment needs. The same split is used to measure the vests: Assets/models/drn/armor/fit_armor.py.</summary>
		internal static int Cut( string model )
		{
			if ( string.IsNullOrEmpty( model ) || Replaced( model ) || Has( model, "loose_jumper" ) ) return ShirtCut;
			if ( Has( model, "santa_jacket" ) ) return CostumeCut;
			foreach ( var part in thick ) if ( Has( model, part ) ) return WideCut;
			return ShirtCut;
		}

		/// <summary>True for an avatar's own vest or apron, hidden while real armor is worn so the two never overlap.</summary>
		internal static bool Replaced( string model ) => !string.IsNullOrEmpty( model ) && Has( model, "/vest/" );

		private static bool Has( string text, string part ) => text.Contains( part, StringComparison.OrdinalIgnoreCase );
	}
}

/// <summary>The worn armor, replicated to everyone. Set only by the host.</summary>
public sealed partial class PlayerData
{
	/// <summary>Packed by <see cref="DarkRPNext.DrnWornArmor"/>: read it through LevelOf and MaxOf. Zero when no armor is worn.</summary>
	[Sync( SyncFlags.FromHost )] public int WornArmor { get; internal set; }
}
