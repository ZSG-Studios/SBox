using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Mounted by DrnHudMount. The stock veto requires a measured local card.</summary>
public sealed partial class DrnPlayerHud : PanelComponent, IHudEvents
{

	private readonly record struct Readout( Player Pawn, Connection Recipient, GameManager Manager, Guid RecipientId, long Account, string Name, string JobTitle, int Health, int MaxHealth, int Armour, int MaxArmour, Economy Pay, bool Downed = false, bool OnDuty = false )
	{
		// Not an auto-property: the s&box generator copies auto-property initializers of
		// simple types into [DefaultValue(...)], which rejects a method call (CS0182).
		private readonly string armorTier = Downed ? null : ReadArmorTier();
		internal string ArmorTier { get => armorTier; init => armorTier = value; }
		private readonly bool hidePortrait = PortraitHidden();
		internal bool HidePortrait { get => hidePortrait; init => hidePortrait = value; }
	}

#if !SERVER
	// Editor dev session: rp_dev_hud job <name> shows a long job name on the card.
	internal static string DevJobName;
#endif

	// The equipped item determines the gameplay tier. Remaining points only drive the condition meter.
	private static string ReadArmorTier()
	{
#if !SERVER
		return GameManager.LocalArmorTier switch
		{
			"HG1" => "HG1",
			"HG2" => "HG2",
			"RF1" => "RF1",
			"RF2" => "RF2",
			"RF3" => "RF3",
			"Unarmored" => "Unarmored",
			_ => "Unknown",
		};
#else
		return "Unknown";
#endif
	}

	internal static string ArmorTint( string tier, DrnTheme.Palette colors )
	{
		var (light, dark) = tier switch
		{
			"HG1" or "HG2" or "RF1" or "RF2" or "RF3" => DrnHudColors.Armor,
			_ => (null, null),
		};
		if ( light == null ) return colors.Text;
		// The name and number sit on Background, the thin fill sits on Raised.
		bool Readable( string tint ) => DrnTheme.Ratio( tint, colors.Background ) >= 4.5 &&
			DrnTheme.Ratio( tint, colors.Raised ) >= 3;
		return Readable( light ) ? light : Readable( dark ) ? dark : colors.Text;
	}

	private static bool PortraitHidden()
	{
#if !SERVER
		// Read directly. A static partial call here is rejected by the editor compiler.
		var display = DrnHudChoices.Current?.Display ?? DrnHudChoices.Option.Reset;
		return (display & DrnHudChoices.Option.HidePortrait) != 0;
#else
		return false;
#endif
	}

	// Wallet is carried cash; Bank is the bank balance (null until the server sends it). The wallet setting hides both.
	private readonly record struct Economy( long? Wallet, long? Gross, int? Seconds, bool French, object Revision, long? Bank = null )
	{
		// Nullable numbers hash missing and zero alike. Either row can change while
		// the other row keeps the same job revision and language.
		// Hash both halves separately so matching high and low words do not cancel out.
		private static int MoneyHash( long? amount ) => HashCode.Combine( amount.HasValue,
			unchecked((int)amount.GetValueOrDefault()), (int)(amount.GetValueOrDefault() >> 32) );

		public override int GetHashCode() => HashCode.Combine( MoneyHash( Wallet ), MoneyHash( Gross ),
			Seconds, Seconds.HasValue, French, Revision, MoneyHash( Bank ) );

		// The rows carry a wallet and a schedule icon, so the English text is the amount alone, grouped like the menu.
		public string Balance => Wallet is long amount
			? French ? $"Solde {DrnMoney.Number( amount )} $" : SixSlots( amount )
			: null;

		// The bank row is the amount alone beside its own icon (no words, so no translation).
		public string Savings => Bank is long amount ? SixSlots( amount ) : null;

		public bool Empty => Wallet == null && Bank == null && Gross == null;

		public string Rate => Gross is long amount && Seconds is int seconds && seconds > 0
			? French ? $"{DrnMoney.Number( amount )} $ brut / {seconds} s" : SixSlots( amount )
			: null;
	}
	private Panel Card { get; set; }
#if SERVER
	private Readout? shown => null;
	private static float SettingBackground => 1f; // client only (DrnPlayerHud.Style.cs)
#else
	private Readout? shown;
	private Readout? rendered;
	private Readout? downed;
	private int mountRevision;

	// The host applies its scale automatically. Track the inputs without scaling the card twice.
	private readonly record struct Viewport( float Width, float Height, float Scale )
	{
		internal bool Ready => Width > 0 && Height > 0 && Scale > 0 &&
			float.IsFinite( Width ) && float.IsFinite( Height ) && float.IsFinite( Scale );
	}

	private Viewport? CurrentViewport()
	{
		Viewport? viewport = null;
		MeasureViewport( ref viewport );
		return viewport;
	}

	partial void MeasureViewport( ref Viewport? viewport );
	partial void EnsureHudSheet();
#endif

	// A hash calculation alone is not evidence that Razor has built the new pawn's card.
	private void RecordTree( Readout? value )
	{
#if !SERVER
		// A transient turnover can reverse before the next hash. Force a fresh tree then.
		if ( value != (shown ?? downed) ) mountRevision++;
		rendered = value;
#endif
	}

	// The pawn can turn over after hashing but before Razor rebuilds the tree.
	private Readout? CurrentCard()
	{
#if !SERVER
		if ( !TryLocalPawn( out var pawn, out var local ) ) return null;
		if ( pawn.Health == 0 ) return DeathCard( pawn, local );
		if ( shown is { } data && ReferenceEquals( data.Pawn, pawn ) &&
			ReferenceEquals( data.Recipient, local ) && data.RecipientId == local.Id &&
			data.Account == local.SteamId.Value && ReferenceEquals( data.Manager, GameManager.Current ) )
			return data with { ArmorTier = ReadArmorTier(), HidePortrait = PortraitHidden(), Health = (int)pawn.Health, MaxHealth = (int)pawn.MaxHealth,
				Armour = Math.Max( 0, (int)pawn.Armour ), MaxArmour = (int)pawn.MaxArmour };

		return ReadLocal();
#else
		return null;
#endif
	}
	// The mount is client code.
#if SERVER
	private const int CardWidth = 0;
#else
	private const int CardWidth = DrnHudMount.CardWidth;
#endif
	private static int FaceWidth() => CardWidth;
	private static int FaceHeight() => 60; // The shortest card: job line and one bar.
	private const int PayAllowance = 520; // The job, the rows and the hotbar's room, in the card's own units.

	private string CardStyle( DrnTheme.Palette colors )
	{
		var width = FaceWidth();
		var height = FaceHeight();
#if SERVER
		var drawn = 1f;
#else
		var drawn = DrawnScale( screenWidth ) * factor;
#endif
		return FormattableString.Invariant(
			$"width:{width}px;max-width:{width}px;min-height:{height}px;max-height:{height + PayAllowance}px;pointer-events:none;flex-direction:column;transform-origin:0% 100%;transform:scale({drawn:0.###})" );
	}

	// The job's colour, light enough to read on the card.
	private static string Lighten( string color ) => Shade( color, 0.9f, 70, 70, 73 );

	private static string Shade( string color, float scale, int red, int green, int blue )
	{
		int Channel( int i, int add ) => Math.Min( (int)MathF.Round( Convert.ToInt32( color.Substring( i, 2 ), 16 ) * scale ) + add, 255 );
		return $"#{Channel( 1, red ):X2}{Channel( 3, green ):X2}{Channel( 5, blue ):X2}";
	}

	// Money on the card: at most six characters with the $, three figures and K, M, B or T, rounded down
	// ($350, $9.99K, $12.5K, $999K, $1.25M). A debt takes one more for its minus.
	internal static string SixSlots( long amount )
	{
		var sign = amount < 0 ? "-$" : "$";
		var size = amount < 0 ? (ulong)(-(amount + 1)) + 1 : (ulong)amount;
		foreach ( var (unit, suffix) in new (ulong, string)[] { (1_000_000_000_000, "T"), (1_000_000_000, "B"), (1_000_000, "M"), (1_000, "K") } )
		{
			if ( size < unit ) continue;
			var whole = size / unit;
			var hundredths = size / (unit / 100) % 100;
			var part = whole >= 100 || hundredths == 0 ? ""
				: whole >= 10 ? (hundredths >= 10 ? $".{hundredths / 10}" : "")
				: $".{hundredths:00}".TrimEnd( '0' );
			return $"{sign}{whole}{part}{suffix}";
		}
		return $"{sign}{size}";
	}

	private static string Fill( int value,
 int maximum, string color ) => FormattableString.Invariant(
		$"background-color:{color};width:{Math.Clamp( value / (float)Math.Max( maximum, 1 ), 0f, 1f ) * 100:0.#}%" );

	void IHudEvents.OnHudVisibility( ref HudElement hidden )
	{
#if !SERVER
		SuppressStock( ref hidden, shown ?? downed );
		// Only the "weapon" crosshair style keeps the weapon's own reticle; DrnCrosshair draws the dot.
		if ( DrnCrosshair.Chosen != DrnCrosshairStyle.Weapon ) hidden |= HudElement.Crosshair;
#endif
	}

#if !SERVER
	// Layout rectangles are screen pixels before the user transform. ScaleFromScreen
	// converts them to logical pixels. Permit only native edge rounding.
	partial void CheckFace( float scale, ref bool valid );

	private bool ExpectedSize()
	{
		var scale = CurrentViewport()?.Scale ?? 1f;
		if ( !float.IsFinite( scale ) || scale <= 0 ) return false;
		var width = FaceWidth() / scale;
		var height = FaceHeight() / scale;
		var bounds = Card.Box.Rect;
		var valid = Math.Abs( bounds.Width - width ) <= 1.5f &&
			bounds.Height >= height - 1.5f && bounds.Height <= height + PayAllowance / scale + 1.5f;
		if ( valid ) CheckFace( scale, ref valid );
		return valid;
	}

	private void SuppressStock( ref HudElement hidden, Readout? shown )
	{
		// Stock caches this mask per frame. Never clear a preference or another listener's veto.
		if ( (hidden & HudElement.Vitals) != 0 || rendered is not { } data || shown is null ||
			!Panel.IsValid() || Panel.IsDeleting || !Panel.IsVisible ||
			!Card.IsValid() || Card.IsDeleting || !Card.IsVisible || Card.Parent != Panel ||
			!(Card.Box.Rect.Width > 0 && Card.Box.Rect.Height > 0) || !ExpectedSize() ||
			!Eligible( out var player, out var local ) ) return;

		if ( ReferenceEquals( data.Pawn, player ) && ReferenceEquals( data.Recipient, local ) &&
			ReferenceEquals( data.Manager, GameManager.Current ) && data.RecipientId == local.Id &&
			data.Account == local.SteamId.Value && data.Name == local.DisplayName?.Trim() )
			hidden |= HudElement.Vitals;
	}
#endif

	protected override int BuildHash()
	{
#if !SERVER
		EnsureHudSheet();
		downed = TryLocalPawn( out var pawn, out var owner ) && pawn.Health == 0 ? DeathCard( pawn, owner ) : null;
		shown = ReadLocal();
		return HashCode.Combine( HashCode.Combine( shown, downed, DrnThemeSheet.MenuScale, DrnTheme.Revision, mountRevision, CurrentViewport() ), DrnThemeSheet.HighContrast, SurvivalRevision(), EffectsRevision(),
			shown is { } card ? (int)(PayProgress( card.Pay ) * 200) : 0, (screenWidth, factor, SettingBackground, MoneyWaiting) );
#else
		return 0;
#endif
	}

#if !SERVER
	private bool Eligible( out Player player, out Connection local ) =>
		TryLocalPawn( out player, out local ) && (player.Health > 0 ||
			(rendered is { Downed: true } card && ReferenceEquals( card.Pawn, player )));

	// Zero is meaningful once a health range exists. Do not carry armour or pay into death.
	private Readout DeathCard( Player pawn, Connection local )
	{
		Economy pay = default;
		ApplyOptions( ref pay );
		return new Readout( pawn, local, GameManager.Current, local.Id, local.SteamId.Value,
			local.DisplayName.Trim(), null, 0, (int)pawn.MaxHealth, 0, 0, default, true );
	}

	// hotbarOnly: the held weapon may hide the vitals card as long as it keeps the inventory
	// (the camera hides everything else so the player can still switch away from it).
	private bool TryLocalPawn( out Player player, out Connection local, bool hotbarOnly = false )
	{
		player = null;
		local = Connection.Local;
		if ( !Active || GameObject.IsDestroyed || !DrnHudMount.InSession( Scene, local ) ||
			CurrentViewport() is { Ready: false } ||
			Game.IsMainMenuVisible || local.Id == Guid.Empty || string.IsNullOrWhiteSpace( local.DisplayName ) ||
			!ReferenceEquals( Scene.Get<DrnPlayerHud>(), this ) ||
			Components.GetInAncestorsOrSelf<ScreenPanel>() is not { Active: true } ||
			!GamePreferences.DrawHud || (GamePreferences.HiddenHud & HudElement.Vitals) != 0 ||
			(SpawnMenuHost.IsOpen && SpawnMenuHost.GetActiveMode() is not ContextMenuHost) ) return false;

		player = Player.FindLocalPlayer();
		return player.IsValid() && player.Active && player.IsLocalPlayer && !player.GameObject.IsDestroyed &&
			player.Scene == Scene && player.Health >= 0 && player.MaxHealth > 0 && ReferenceEquals( player.Network.Owner, local ) &&
			(player.HiddenHud & (hotbarOnly ? HudElement.Inventory : HudElement.Vitals)) == 0;
	}

	// The client binding reads only the owner snapshot. No value survives an unavailable read.
	static partial void ReadEconomy( ref Economy pay );
	static partial void ApplyOptions( ref Economy pay );

	private Readout? ReadLocal()
	{
		// Use the preference and Player masks directly. The aggregate includes our own
		// suppression, and rebroadcasting IHudEvents here would call listeners twice.
		if ( !TryLocalPawn( out var player, out var local ) || player.Health == 0 ) return null;
		Economy pay = default;
		ReadEconomy( ref pay );
		ApplyOptions( ref pay );
		var duty = ReadDuty();
		return new Readout( player, local, GameManager.Current, local.Id, local.SteamId.Value,
			local.DisplayName.Trim(), duty ?? (DrnDevSession.Active ? DevJobName : null) ?? GameManager.LocalJobTitle ?? PublicTitle( local ), (int)player.Health, (int)player.MaxHealth,
			Math.Max( 0, (int)player.Armour ), (int)player.MaxArmour, pay, OnDuty: duty != null );
	}

	protected override void OnDisabled()
	{
		downed = null;
		shown = null;
		rendered = null;
		mountRevision++;
		base.OnDisabled();
	}
#endif

	// The host's job id for this player picks the icon; on duty the role in the title may pick a staff one.
	private static DrnJobIcons.Look JobLook( Readout data )
	{
#if SERVER
		return DrnJobIcons.For( null );
#else
		var id = data.Recipient is { } local ? PlayerData.For( local )?.PublicJobId : null;
		return DrnJobIcons.For( id, data.OnDuty ? data.JobTitle : null );
#endif
	}
}
