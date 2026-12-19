using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

// Host requests: the permitted palette and wait (TintPaletteStatusReply), the reviewed apply
// (Player.RequestReviewedAppearance → ReviewedAppearanceResult) and the current job's uniform tint
// (CurrentUniformTintReply). The host decides every change; this card only previews and asks.
public partial class DrnAppearanceCard
{
	private const double ReplySeconds = 6;

	// A swatch is data: only its background colour is set here; Theme's drn-swatch draws the frame.
	private static string SwatchStyle( int id )
	{
		var c = Appearance.Swatch( id );
		return $"background-color: rgb({(int)(c.r * 255)}, {(int)(c.g * 255)}, {(int)(c.b * 255)});";
	}

	// The permitted hues as "#RRGGBB" for Theme's DrnColorPicker; Original stays its own row.
	private static string Hex( int id )
	{
		var c = Appearance.Swatch( id );
		return $"#{(int)(c.r * 255):X2}{(int)(c.g * 255):X2}{(int)(c.b * 255):X2}";
	}

	private List<string> HueHexes()
	{
		var list = new List<string>();
		foreach ( var hue in Hues() )
			if ( hue != Appearance.Original ) list.Add( Hex( hue ) );
		return list;
	}

	// Same order as HueHexes, so the picker's tooltips read "Sky blue", not a hex code.
	private List<string> HueNames()
	{
		var list = new List<string>();
		foreach ( var hue in Hues() )
			if ( hue != Appearance.Original ) list.Add( HueName( hue ) );
		return list;
	}

	private string ChosenHex => choice > 0 ? Hex( Appearance.Hue( choice ) ) : null;

	private void PickHex( string hex )
	{
		foreach ( var hue in Hues() )
			if ( hue != Appearance.Original && string.Equals( Hex( hue ), hex, StringComparison.OrdinalIgnoreCase ) ) { ChooseHue( hue ); return; }
	}

	private View State { get; set; } = View.Loading;
	// A refusal from the last Apply, kept until the player picks again.
	private string refusal { get; set; }
	// The current job's uniform tint (0 when the job has none) and the job it was read for.
	private int uniform { get; set; }
	private string job { get; set; } = "";

	// Required uniform for the job held when it was set, so the lock lifts when the job changes: set up front by
	// CurrentUniformRequiredReply, or by a UniformRequired refusal. Static like Undo, so reopening the page keeps it.
#if !SERVER
	private static string lockedJob;

	private static bool Locked => lockedJob != null && lockedJob == (GameManager.LocalJobTitle ?? "");
#else
	private static bool Locked => false;
#endif

	// While locked only the uniform tint itself may be picked.
	private bool Allowed( int id ) => !Locked || (uniform > 0 && id == uniform);

	// One step of Undo per session: the tint worn before the last accepted Apply, while that Apply is still worn.
#if !SERVER
	private static Guid undoOwner;
	private static int undoTintStored = -1;
#endif
	private static int undoAfterStored = -1;

	private int undoTint
	{
		get
		{
#if !SERVER
			return Connection.Local is { } local && local.Id == undoOwner ? undoTintStored : -1;
#else
			return -1;
#endif
		}
	}

#if !SERVER
	private IDisposable paletteRequest;
	private double paletteDeadline;
	private Guid applyRequest;
	private double applyDeadline;
	private int applyWorn;
	private bool applyIsUndo;
	private Guid uniformRequest;
	private Guid requiredRequest;
	private string refusalReason;
	private bool subscribed;
	private int devRevision = DrnDevPageState.Revision;
#endif

	private bool Busy
	{
		get
		{
#if !SERVER
			return applyRequest != Guid.Empty || paletteRequest != null;
#else
			return false;
#endif
		}
	}

	private int Worn
	{
		get
		{
#if !SERVER
			var pawn = Player.FindLocalPlayer();
			return pawn.IsValid() && pawn.PlayerData.IsValid() ? pawn.PlayerData.ClothingPreset : -1;
#else
			return -1;
#endif
		}
	}

	// Original is always permitted: the host lets anyone restore their own colours.
	private bool Permitted( int id )
	{
		if ( id == Appearance.Original ) return true;
		foreach ( var preset in allowed )
			if ( preset.Id == id ) return true;
		return false;
	}

	// Original, then every hue the server permits at either strength.
	private List<int> Hues()
	{
		var hues = new List<int> { Appearance.Original };
		foreach ( var hue in Appearance.Hues )
			if ( Permitted( hue ) || Permitted( Appearance.WithStrength( hue, true ) ) ) hues.Add( hue );
		return hues;
	}

	private bool CanApply => State == View.Ready && !Busy && choice >= 0 && choice != Worn && Permitted( choice ) && Allowed( choice );

	private bool CanUndo
	{
		get
		{
			var before = undoTint;
			return before >= 0 && State == View.Ready && !Busy && Worn == undoAfterStored && Permitted( before ) && Allowed( before );
		}
	}

	// Saved per account in player preferences (Settings a895a91) and restored on every join.
	private static int FavouriteRevision => DrnPlayerSettings.Revision;

	private static int Favourite( bool second ) => DrnPlayerSettings.AppearanceFavorite( second ? 2 : 1 );

	private void SaveFavourite( bool second )
	{
#if !SERVER
		if ( choice <= 0 ) return;
		var slot = second ? 2 : 1;
		// Saving a colour already in the other slot moves it, so the two favourites stay distinct.
		if ( Favourite( !second ) == choice ) DrnPlayerSettings.SetAppearanceFavorite( second ? 1 : 2, 0 );
		var saved = DrnPlayerSettings.SetAppearanceFavorite( slot, choice );
		if ( saved ) MirrorFavourites();
		status = saved ? $"Saved {TintName( choice )} as favourite {slot}." : "Couldn't save the favourite right now.";
		StateHasChanged();
#endif
	}

#if !SERVER
	// Keep the session slots that Api.AppearancePresets reads for addons in step with the saved ones.
	private static void MirrorFavourites()
	{
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !pawn.PlayerData.IsValid() || Connection.Local is not { } local ) return;
		var data = pawn.PlayerData;
		var owner = new CityOverlay.Audience( GameManager.Current, local, local.Id );
		foreach ( var second in new[] { false, true } )
		{
			var saved = Favourite( second );
			if ( saved == data.FavoriteTint( second ) ) continue;
			if ( saved > 0 ) data.KeepFavoriteTint( owner, saved, second );
			else data.ClearFavoriteTint( second );
		}
	}
#endif

	private string UniformTitle() => string.IsNullOrEmpty( job ) ? "No job uniform" : $"{job} uniform";

	private string UniformDetail()
	{
		if ( State != View.Ready ) return "";
		if ( uniform <= 0 ) return string.IsNullOrEmpty( job ) ? "Take a job to see its uniform colour." : "This job has no uniform colour.";
		if ( !Permitted( uniform ) ) return $"{TintName( uniform )} · not allowed on this server right now";
		return Worn == uniform ? $"{TintName( uniform )} · you're wearing it" : TintName( uniform );
	}

	private void Read()
	{
#if !SERVER
		if ( !this.IsValid() || IsDeleting ) return;
		paletteRequest?.Dispose();
		paletteRequest = null;
		status = "";
		// Editor dev session (R-24): rp_dev_page_state character loading|error. A forced load sends nothing; a forced error
		// fails at once, and Retry fails again until the force is lifted. Always None outside the dev session.
		switch ( DrnDevPageState.For( "character" ) )
		{
			case DrnDevPageState.Forced.Loading: State = View.Loading; StateHasChanged(); return;
			case DrnDevPageState.Forced.Error: State = View.Error; status = "No reply from the server."; StateHasChanged(); return;
		}
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !pawn.PlayerData.IsValid() )
		{
			State = View.Error;
			status = "Not connected to a server.";
			StateHasChanged();
			return;
		}
		if ( !pawn.HasTintableClothing() )
		{
			State = View.NoOutfit;
			StateHasChanged();
			return;
		}
		Subscribe();
		ReadUniform();
		State = allowed.Count > 0 ? View.Ready : View.Loading;
		paletteDeadline = RealTime.NowDouble + ReplySeconds;
		if ( !Api.AppearancePresets.TryRequestPaletteStatus( ReceivePalette, out var request ) )
		{
			State = View.Error;
			status = "The colour list can't be read right now.";
		}
		// A local host can reply inside the call; keep the handle only while it is still waiting.
		else if ( paletteDeadline > 0 ) paletteRequest = request;
		StateHasChanged();
#else
		State = View.Error;
#endif
	}

#if !SERVER
	private void Subscribe()
	{
		if ( subscribed ) return;
		subscribed = true;
		GameManager.ReviewedAppearanceResult += ReceiveApply;
		GameManager.CurrentUniformTintReply += ReceiveUniform;
		GameManager.CurrentUniformRequiredReply += ReceiveRequired;
		GameManager.ReviewedAppearanceRefusal += ReceiveRefusal;
	}

	private void ReadUniform()
	{
		job = GameManager.LocalJobTitle ?? "";
		uniformRequest = Guid.NewGuid();
		GameManager.ReadCurrentUniformTint( uniformRequest, false );
		requiredRequest = Guid.NewGuid();
		GameManager.RequestCurrentUniformRequired( requiredRequest );
	}

	// Server APIs b1ad83f: whether the current job locks its uniform, read up front with the uniform itself. Unknown
	// (host busy or not ready) keeps the last state; the host still refuses other tints with UniformRequired.
	private void ReceiveRequired( Guid request, bool known, bool required, int preset )
	{
		if ( !this.IsValid() || IsDeleting || request != requiredRequest ) return;
		requiredRequest = Guid.Empty;
		if ( !known ) return;
		lockedJob = required ? GameManager.LocalJobTitle ?? "" : null;
		if ( required && preset > 0 ) uniform = preset;
		StateHasChanged();
	}

	private void ReceiveUniform( Guid request, int preset )
	{
		if ( !this.IsValid() || IsDeleting || request != uniformRequest ) return;
		uniformRequest = Guid.Empty;
		uniform = preset > 0 && Appearance.Valid( preset ) ? preset : 0;
		StateHasChanged();
	}

	private void ReceivePalette( IReadOnlyList<Api.AppearancePreset> permitted, int wait )
	{
		if ( !this.IsValid() || IsDeleting ) return;
		paletteRequest = null;
		paletteDeadline = 0;
		allowed = permitted ?? Array.Empty<Api.AppearancePreset>();
		MirrorFavourites();
		var worn = Worn;
		if ( wantedTint is { } wanted && Permitted( wanted ) ) choice = wanted;
		wantedTint = null;
		if ( choice < 0 || !Permitted( choice ) ) choice = worn;
		State = View.Ready;
		status = refusal ?? "";
		if ( wait > 0 ) status = $"You can change colour again in {Math.Ceiling( wait / 1000.0 )} s.";
		StateHasChanged();
	}
#endif

	private void Apply() => Send( choice, false );

	private void Undo()
	{
		if ( !CanUndo ) return;
		choice = undoTint;
		Send( choice, true );
	}

	private void Send( int preset, bool undo )
	{
#if !SERVER
		if ( State != View.Ready || Busy || preset < 0 || preset == Worn || !Permitted( preset ) ) return;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !pawn.PlayerData.IsValid() ) return;
		Subscribe();
		var request = Guid.NewGuid();
		applyRequest = request;
		applyWorn = pawn.PlayerData.ClothingPreset;
		applyIsUndo = undo;
		applyDeadline = RealTime.NowDouble + ReplySeconds;
		status = "";
		refusal = null;
		pawn.RequestReviewedAppearance( preset, applyWorn, false, request );
		StateHasChanged();
#endif
	}

#if !SERVER
	// Sent just before the refused ReviewedAppearanceResult for the same request (Server 74ed911).
	private void ReceiveRefusal( Guid request, DrnAppearanceRefusal code, int waitMs )
	{
		if ( !this.IsValid() || IsDeleting || request != applyRequest ) return;
		refusalReason = RefusalText( code, waitMs );
		if ( code == DrnAppearanceRefusal.UniformRequired ) lockedJob = GameManager.LocalJobTitle ?? "";
	}

	internal static string RefusalText( DrnAppearanceRefusal code, int waitMs ) => code switch
	{
		DrnAppearanceRefusal.Disabled => "Colour changes are off on this server. You can still go back to Original.",
		DrnAppearanceRefusal.LightOnly => "Only light colours are allowed on this server.",
		DrnAppearanceRefusal.BasePaletteOnly => "This colour isn't allowed on this server.",
		DrnAppearanceRefusal.ColourOff => "This colour is turned off on this server.",
		DrnAppearanceRefusal.Cooldown => $"Wait {Math.Max( 1, (int)Math.Ceiling( waitMs / 1000.0 ) )} s before changing colour again.",
		DrnAppearanceRefusal.OutfitChanged => "Your outfit changed. Pick the colour again.",
		DrnAppearanceRefusal.Unchanged => "You're already wearing this colour.",
		DrnAppearanceRefusal.UniformRequired => "Your job requires its uniform. Leave the job to pick another colour.",
		_ => "The server couldn't change your colour right now. Try again in a moment.",
	};

	private void ReceiveApply( Guid request, bool accepted )
	{
		if ( !this.IsValid() || IsDeleting || request != applyRequest ) return;
		applyRequest = Guid.Empty;
		if ( accepted )
		{
			// Undo offers the tint worn before this change; undoing clears it (one step).
			undoOwner = Connection.Local?.Id ?? Guid.Empty;
			undoTintStored = applyIsUndo ? -1 : applyWorn;
			undoAfterStored = applyIsUndo ? -1 : choice;
		}
		refusal = accepted ? null : refusalReason ?? "The server refused this colour. Try again in a moment.";
		refusalReason = null;
		// The worn tint and wait changed either way; read the palette again.
		Read();
		status = refusal ?? (accepted ? $"Now wearing {TintName( choice )}." : "");
		StateHasChanged();
	}
#endif

	private void Expire()
	{
#if !SERVER
		var now = RealTime.NowDouble;
		if ( paletteRequest != null && now >= paletteDeadline )
		{
			paletteRequest.Dispose();
			paletteRequest = null;
			if ( allowed.Count == 0 ) State = View.Error;
			status = "No reply from the server.";
			StateHasChanged();
		}
		if ( applyRequest != Guid.Empty && now >= applyDeadline )
		{
			applyRequest = Guid.Empty;
			status = "No reply from the server.";
			StateHasChanged();
		}
		// A dev page-state force changed: read again so Retry and the lifted force are seen working.
		if ( devRevision != DrnDevPageState.Revision ) { devRevision = DrnDevPageState.Revision; Read(); }
		// A job change while the page is open: read the new job's uniform.
		var title = GameManager.LocalJobTitle ?? "";
		if ( subscribed && title != job ) ReadUniform();
#endif
	}

	private void Retire()
	{
#if !SERVER
		paletteRequest?.Dispose();
		paletteRequest = null;
		applyRequest = Guid.Empty;
		uniformRequest = Guid.Empty;
		requiredRequest = Guid.Empty;
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.ReviewedAppearanceResult -= ReceiveApply;
		GameManager.CurrentUniformTintReply -= ReceiveUniform;
		GameManager.CurrentUniformRequiredReply -= ReceiveRequired;
		GameManager.ReviewedAppearanceRefusal -= ReceiveRefusal;
#endif
	}
}
