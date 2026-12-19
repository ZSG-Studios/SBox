using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Mounted by DrnHudMount. The stock veto requires a measured local card.</summary>
public sealed partial class DrnPlayerHud : PanelComponent, IHudEvents
{
	[Property, Range( 0.5f, 1.5f )] public float HudScale { get; set; } = 1f;

	private readonly record struct Readout( Player Pawn, Connection Recipient, GameManager Manager, Guid RecipientId, long Account, string Name, string JobTitle, int Health, int MaxHealth, int Armour, int MaxArmour, Economy Pay, bool Compact, bool Downed = false, bool OnDuty = false )
	{
		// Not an auto-property: the s&box generator copies auto-property initializers of
		// simple types into [DefaultValue(...)], which rejects a method call (CS0182).
		private readonly bool hidePortrait = PortraitHidden();
		internal bool HidePortrait { get => hidePortrait; init => hidePortrait = value; }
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
			? French ? $"Solde {amount} $" : DrnFormat.Money( amount )
			: null;

		// The bank row is the amount alone beside its own icon (no words, so no translation).
		public string Savings => Bank is long amount ? DrnFormat.Money( amount ) : null;

		public bool Empty => Wallet == null && Bank == null && Gross == null;

		public string Rate => Gross is long amount && Seconds is int seconds && seconds > 0
			? French ? $"{amount} $ brut / {seconds} s" : $"{DrnFormat.MoneyChange( amount )} every {DrnFormat.Duration( seconds )}"
			: null;
	}
	private Panel Card { get; set; }
#if SERVER
	private Readout? shown => null;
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
			return data with { HidePortrait = PortraitHidden(), Health = (int)pawn.Health, MaxHealth = (int)pawn.MaxHealth,
				Armour = Math.Max( 0, (int)pawn.Armour ), MaxArmour = (int)pawn.MaxArmour };

		return ReadLocal();
#else
		return null;
#endif
	}
	private static int FaceWidth( bool compact ) => compact ? 240 : 260;
	private static int FaceHeight( bool compact ) => 60; // The shortest card: name, line and health.
	private const int PayAllowance = 150; // Armour, food, water and stamina bars on top of the shortest card.

	private string CardStyle( DrnTheme.Palette colors, bool compact )
	{
		var width = FaceWidth( compact );
		var height = FaceHeight( compact );
		return FormattableString.Invariant(
			$"width:{width}px;max-width:{width}px;min-height:{height}px;max-height:{height + PayAllowance}px;overflow:hidden;pointer-events:none;flex-direction:column;transform-origin:0% 100%;background-color:{colors.Background};color:{colors.Text};transform:scale({Math.Clamp( HudScale, 0.5f, 1.5f ):0.###});border:{(DrnThemeSheet.HighContrast ? 2 : 0)}px solid {DrnTheme.Mix( colors.Raised, colors.Text, 55 )}" );
	}

	private static string Fill( int value, int maximum, string color ) => FormattableString.Invariant(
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
	partial void CheckFace( bool compact, float scale, ref bool valid );

	private bool ExpectedSize( bool compact )
	{
		var scale = CurrentViewport()?.Scale ?? 1f;
		if ( !float.IsFinite( scale ) || scale <= 0 || !float.IsFinite( HudScale ) ) return false;
		var width = FaceWidth( compact ) / scale;
		var height = FaceHeight( compact ) / scale;
		var bounds = Card.Box.Rect;
		var valid = Math.Abs( bounds.Width - width ) <= 1.5f &&
			bounds.Height >= height - 1.5f && bounds.Height <= height + PayAllowance / scale + 1.5f;
		if ( valid ) CheckFace( compact, scale, ref valid );
		return valid;
	}

	private void SuppressStock( ref HudElement hidden, Readout? shown )
	{
		// Stock caches this mask per frame. Never clear a preference or another listener's veto.
		if ( (hidden & HudElement.Vitals) != 0 || rendered is not { } data || shown is null ||
			!Panel.IsValid() || Panel.IsDeleting || !Panel.IsVisible ||
			!Card.IsValid() || Card.IsDeleting || !Card.IsVisible || Card.Parent != Panel ||
			!(Card.Box.Rect.Width > 0 && Card.Box.Rect.Height > 0) || !ExpectedSize( data.Compact ) ||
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
		return HashCode.Combine( HashCode.Combine( shown, downed, HudScale, DrnTheme.Revision, mountRevision, CurrentViewport() ), DrnThemeSheet.HighContrast, SurvivalRevision(), EffectsRevision() );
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
		var compact = false;
		ApplyOptions( ref pay, ref compact );
		return new Readout( pawn, local, GameManager.Current, local.Id, local.SteamId.Value,
			local.DisplayName.Trim(), null, 0, (int)pawn.MaxHealth, 0, 0, default, compact, true );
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
	static partial void ApplyOptions( ref Economy pay, ref bool compact );

	private Readout? ReadLocal()
	{
		// Use the preference and Player masks directly. The aggregate includes our own
		// suppression, and rebroadcasting IHudEvents here would call listeners twice.
		if ( !TryLocalPawn( out var player, out var local ) || player.Health == 0 ) return null;
		Economy pay = default;
		ReadEconomy( ref pay );
		var compact = false;
		ApplyOptions( ref pay, ref compact );
		var duty = ReadDuty();
		return new Readout( player, local, GameManager.Current, local.Id, local.SteamId.Value,
			local.DisplayName.Trim(), duty ?? GameManager.LocalJobTitle, (int)player.Health, (int)player.MaxHealth,
			Math.Max( 0, (int)player.Armour ), (int)player.MaxArmour, pay, compact, OnDuty: duty != null );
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

	private static string PortraitKey( long account )
	{
#if SERVER
		return null;
#else
		var key = account.ToString( System.Globalization.CultureInfo.InvariantCulture );
		return DarkRPNext.Api.PropertyActions.IsIndividualAccount( key ) ? key : null;
#endif
	}
}
