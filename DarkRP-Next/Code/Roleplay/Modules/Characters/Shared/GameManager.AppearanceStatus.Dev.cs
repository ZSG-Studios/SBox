#if !SERVER
using DarkRPNext;

public sealed partial class Player
{
	partial void DevReviewedAppearance( Connection caller, int preset, int expectedWorn, Guid request )
	{
		if ( DrnDevSession.Active )
			GameManager.Current?.DevApplyReviewedAppearance( caller, this, preset, expectedWorn, request );
	}
}

// Editor host only. No profile writes. The same PlayerData drives both the card and RenderClothing.
public sealed partial class GameManager
{
	private PlayerData devTintData;
	private double devTintReadAt, devTintChangeAt;

	private bool DevTintOwner( Connection caller, Player pawn, out PlayerData data )
	{
		data = null;
		if ( !DrnDevSession.Active || Connection.Local is not { IsActive: true } owner ||
			!ReferenceEquals( caller ?? owner, owner ) || !pawn.IsValid() ||
			!OwnsAppearanceRequest( pawn, pawn.PlayerData, owner ) || Scene != Game.ActiveScene ||
			pawn.Scene != Scene || pawn.PlayerData.Scene != Scene || !pawn.Active || !pawn.PlayerData.Active ) return false;
		data = pawn.PlayerData;
		if ( !ReferenceEquals( devTintData, data ) )
		{
			devTintData = data;
			devTintReadAt = devTintChangeAt = 0;
		}
		return true;
	}

	private int DevTintWait( double now ) =>
		(int)Math.Clamp( Math.Ceiling( (devTintChangeAt - now) * 1000 ), 0, 500 );

	partial void DevTintPaletteStatus( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || request != tintPaletteStatusRequest || tintPaletteStatusOwner == null ||
			!ReferenceEquals( tintPaletteStatusOwner, Connection.Local ) || DevSessionFor( caller ) == null ) return;
		var pawn = Player.FindLocalPlayer();
		var now = RealTime.NowDouble;
		if ( !DevTintOwner( caller, pawn, out _ ) || !pawn.HasTintableClothing() ||
			!double.IsFinite( now ) || now < devTintReadAt ) return;
		devTintReadAt = now + 0.25;
		var mask = 1 << Appearance.Original;
		foreach ( var hue in Appearance.Hues )
			mask |= (1 << hue) | (1 << Appearance.WithStrength( hue, true ));
		using ( Rpc.FilterInclude( tintPaletteStatusOwner ) )
			ReceiveTintPaletteStatus( tintPaletteStatusOwner.Id, request, mask, DevTintWait( now ) );
	}

	partial void DevCurrentUniformTint( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || request != currentUniformRequest || currentUniformOwner == null ||
			!ReferenceEquals( currentUniformOwner, Connection.Local ) || DevSessionFor( caller ) is not { } dev ||
			!DevTintOwner( caller, Player.FindLocalPlayer(), out _ ) ) return;
		using ( Rpc.FilterInclude( currentUniformOwner ) )
			ReceiveCurrentUniformTint( currentUniformOwner.Id, request, dev.JobId == "dev.medic" ? 1 : 0 );
	}

	internal void DevApplyReviewedAppearance( Connection caller, Player pawn, int preset, int expectedWorn, Guid request )
	{
		var owner = reviewedAppearanceOwner;
		if ( request == Guid.Empty || request != reviewedAppearanceRequest || owner == null ||
			!ReferenceEquals( owner, Connection.Local ) || !ReferenceEquals( pawn, reviewedAppearancePawn ) ||
			DevSessionFor( caller ) is not { } dev || !DevTintOwner( caller, pawn, out var data ) ||
			!ReferenceEquals( data, reviewedAppearanceData ) ) return;

		var now = RealTime.NowDouble;
		var reason = DrnAppearanceRefusal.None;
		if ( !double.IsFinite( now ) || now < 0 || !pawn.HasTintableClothing() ||
			!Appearance.Valid( preset ) || !Appearance.Valid( expectedWorn ) )
			reason = DrnAppearanceRefusal.Unavailable;
		else if ( data.ClothingPreset != expectedWorn ) reason = DrnAppearanceRefusal.OutfitChanged;
		else if ( dev.JobId == "dev.medic" && preset != 1 ) reason = DrnAppearanceRefusal.UniformRequired;
		else if ( preset == expectedWorn ) reason = DrnAppearanceRefusal.Unchanged;
		else if ( preset != Appearance.Original && now < devTintChangeAt ) reason = DrnAppearanceRefusal.Cooldown;
		else
		{
			data.ClothingPreset = preset;
			if ( data.ClothingPreset != preset ) reason = DrnAppearanceRefusal.Unavailable;
			else devTintChangeAt = now + 0.5;
		}

		if ( !OwnsAppearanceRequest( pawn, data, owner ) || request != reviewedAppearanceRequest ) return;
		using ( Rpc.FilterInclude( owner ) )
		{
			if ( reason != DrnAppearanceRefusal.None )
				ReceiveReviewedAppearanceRefusal( owner.Id, request, (int)reason,
					reason == DrnAppearanceRefusal.Cooldown ? DevTintWait( now ) : 0 );
			ReceiveReviewedAppearanceResult( owner.Id, request, reason == DrnAppearanceRefusal.None && data.ClothingPreset == preset );
		}
	}
}
#endif
