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
	// The current job's uniform tint (0 when the job has none) and the job it was read for.
	private int uniform { get; set; }
	private string job { get; set; } = "";
#if !SERVER
	private object visit;
#else
	// Shared Razor reads this value, but the dedicated server has no local viewer.
	private static object visit => null;
#endif

	private bool CurrentVisit( object shown )
	{
#if !SERVER
		return shown != null && ReferenceEquals( shown, visit ) && ReferenceEquals( jobRevision, GameManager.LocalJobRevision ) &&
			job == (GameManager.LocalJobTitle ?? "") && ViewerBound && this.IsValid() && !IsDeleting;
#else
		return false;
#endif
	}

	// Required uniform for the job held when it was set, so the lock lifts when the job changes: set up front by
	// CurrentUniformRequiredReply, or by a UniformRequired refusal. Static like Undo, so reopening the page keeps it.
#if !SERVER
	private CityOverlay.Audience audience;
	private Player viewerPawn;
	private long viewerAccount;
	private object paletteToken;
	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void ForgetScene() => session = null;

	private static CityOverlay.Audience session;
	private static long sessionAccount;

	private bool ViewerBound => audience?.IsBound == true && audience.Local.SteamId.Value == viewerAccount &&
		viewerPawn.IsValid() && ReferenceEquals( viewerPawn, Player.FindLocalPlayer() ) &&
		ReferenceEquals( viewerPawn.Network.Owner, audience.Local ) && viewerPawn.PlayerData.IsValid();

	private void DropViewer()
	{
		Retire();
		audience = null;
		viewerPawn = null;
		jobRevision = visit = applyVisit = null;
		job = status = "";
		refusalReason = null;
		wantedTint = null;
		choice = -1;
		uniform = 0;
		allowed = Array.Empty<Api.AppearancePreset>();
		State = View.Error;
		status = "Not connected to a server.";
		StateHasChanged();
	}

	private object jobRevision, applyVisit;
	private static object lockedRevision;
	private static string lockedJob;

	private static bool Locked => session?.IsBound == true && session.Local.SteamId.Value == sessionAccount && ReferenceEquals( lockedRevision, GameManager.LocalJobRevision ) && lockedJob != null && lockedJob == (GameManager.LocalJobTitle ?? "");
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
			return session?.IsBound == true && session.Local.SteamId.Value == sessionAccount && session.Id == undoOwner ? undoTintStored : -1;
#else
			return -1;
#endif
		}
	}

#if !SERVER
	private IDisposable paletteRequest;
	private double paletteDeadline, paletteRetryAt;
	private Func<bool> paletteRetryCurrent;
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
		DrnNotify.Show( saved ? DrnNotifyKind.Success : DrnNotifyKind.Error,
			saved ? $"Saved {TintName( choice )} as favourite {slot}." : "Couldn't save the favourite right now.", key: "appearance" );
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
		if ( audience != null && !ViewerBound ) { DropViewer(); return; }
		CancelPalette();
		status = "";
		// Editor dev session (R-24): rp_dev_page_state character loading|error. A forced load sends nothing; a forced error
		// fails at once, and Retry fails again until the force is lifted. Always None outside the dev session.
		switch ( DrnDevPageState.For( "character" ) )
		{
			case DrnDevPageState.Forced.Loading: State = View.Loading; StateHasChanged(); return;
			case DrnDevPageState.Forced.Error: State = View.Error; status = "The server didn't answer."; StateHasChanged(); return;
		}
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !pawn.PlayerData.IsValid() || Connection.Local is not { } local ||
			!ReferenceEquals( pawn.Network.Owner, local ) || !CityOverlay.HasSession( GameManager.Current, local.Id ) )
		{
			wantedTint = null;
			State = View.Error;
			status = "Not connected to a server.";
			StateHasChanged();
			return;
		}
		if ( audience == null )
		{
			audience = new CityOverlay.Audience( GameManager.Current, local, local.Id );
			viewerPawn = pawn;
			viewerAccount = local.SteamId.Value;
			if ( session?.IsBound != true || sessionAccount != viewerAccount )
			{
				lockedJob = null;
				lockedRevision = null;
				undoOwner = Guid.Empty;
				undoTintStored = undoAfterStored = -1;
			}
			session = audience;
			sessionAccount = viewerAccount;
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
		// A rapid reopen or post-Apply read can fall inside the host's 250 ms read limit.
		var now = RealTime.NowDouble;
		paletteDeadline = now + ReplySeconds;
		paletteRetryAt = now + 0.5;
		var reading = visit;
		var data = pawn.PlayerData;
		var sameWardrobe = pawn.CaptureTintWardrobe();
		paletteRetryCurrent = () => CurrentVisit( reading ) && ReferenceEquals( pawn.PlayerData, data ) && sameWardrobe();
		RequestPalette();
#else
		State = View.Error;
#endif
	}

#if !SERVER
	private void CancelPalette()
	{
		paletteRetryCurrent = null;
		paletteToken = null;
		paletteRequest?.Dispose();
		paletteRequest = null;
	}

	private void RequestPalette()
	{
		var token = paletteToken = new object();
		if ( !Api.AppearancePresets.TryRequestPaletteStatus( ( rows, wait ) =>
		{
			if ( !ReferenceEquals( token, paletteToken ) || !ViewerBound ) return;
			paletteRetryCurrent = null;
			paletteToken = null;
			ReceivePalette( rows, wait );
		}, out var request ) )
		{
			paletteRetryCurrent = null;
			paletteToken = null;
			State = View.Error;
			status = "The colour list can't be read right now.";
		}
		// A local host can reply inside the call; keep the handle only while it is still waiting.
		else if ( ReferenceEquals( token, paletteToken ) && paletteDeadline > 0 ) paletteRequest = request;
		StateHasChanged();
	}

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
		var title = GameManager.LocalJobTitle ?? "";
		if ( !ReferenceEquals( jobRevision, GameManager.LocalJobRevision ) || job != title )
		{
			if ( visit != null )
			{
				choice = Worn;
				wantedTint = null;
				refusalReason = null;
				status = "";
			}
			uniform = 0;
			jobRevision = GameManager.LocalJobRevision;
			job = title;
			visit = new object();
		}
		uniformRequest = Guid.NewGuid();
		GameManager.ReadCurrentUniformTint( uniformRequest, false );
		requiredRequest = Guid.NewGuid();
		GameManager.RequestCurrentUniformRequired( requiredRequest );
	}

	// Server APIs b1ad83f: whether the current job locks its uniform, read up front with the uniform itself. Unknown
	// (host busy or not ready) keeps the last state; the host still refuses other tints with UniformRequired.
	private void ReceiveRequired( Guid request, bool known, bool required, int preset )
	{
		if ( !CurrentVisit( visit ) || request == Guid.Empty || request != requiredRequest ) return;
		requiredRequest = Guid.Empty;
		if ( !known ) return;
		lockedRevision = jobRevision;
		lockedJob = required ? GameManager.LocalJobTitle ?? "" : null;
		if ( required && preset > 0 ) uniform = preset;
		StateHasChanged();
	}

	private void ReceiveUniform( Guid request, int preset )
	{
		if ( !CurrentVisit( visit ) || request == Guid.Empty || request != uniformRequest ) return;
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
		status = wait > 0 ? $"You can change colour again in {Math.Ceiling( wait / 1000.0 )} s." : "";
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
		if ( !CurrentVisit( visit ) || !Allowed( preset ) || State != View.Ready || Busy || preset < 0 || preset == Worn || !Permitted( preset ) ) return;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !pawn.PlayerData.IsValid() ) return;
		Subscribe();
		var request = Guid.NewGuid();
		applyVisit = visit;
		applyRequest = request;
		refusalReason = null;
		applyWorn = pawn.PlayerData.ClothingPreset;
		applyIsUndo = undo;
		applyDeadline = RealTime.NowDouble + ReplySeconds;
		status = "";
		pawn.RequestReviewedAppearance( preset, applyWorn, false, request );
		StateHasChanged();
#endif
	}

#if !SERVER
	// Sent just before the refused ReviewedAppearanceResult for the same request.
	private void ReceiveRefusal( Guid request, DrnAppearanceRefusal code, int waitMs )
	{
		if ( !CurrentVisit( applyVisit ) || request == Guid.Empty || request != applyRequest ) return;
		refusalReason = RefusalText( code, waitMs );
		if ( code == DrnAppearanceRefusal.UniformRequired ) { lockedRevision = jobRevision; lockedJob = job; }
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
		if ( !this.IsValid() || IsDeleting || !ViewerBound || request == Guid.Empty || request != applyRequest ) return;
		applyRequest = Guid.Empty;
		if ( !CurrentVisit( applyVisit ) ) { refusalReason = null; return; }
		if ( accepted )
		{
			// Undo offers the tint worn before this change; undoing clears it (one step).
			undoOwner = Connection.Local?.Id ?? Guid.Empty;
			undoTintStored = applyIsUndo ? -1 : applyWorn;
			undoAfterStored = applyIsUndo ? -1 : choice;
		}
		DrnNotify.Show( accepted ? DrnNotifyKind.Success : DrnNotifyKind.Warning,
			accepted ? $"Now wearing {TintName( choice )}." : refusalReason ?? "The server refused this colour. Try again in a moment.", key: "appearance" );
		refusalReason = null;
		// The worn tint and wait changed either way; read the palette again.
		Read();
		StateHasChanged();
	}
#endif

	private void Expire()
	{
#if !SERVER
		if ( audience != null && !ViewerBound ) { DropViewer(); return; }
		var now = RealTime.NowDouble;
		if ( paletteRequest != null && now >= paletteDeadline )
		{
			CancelPalette();
			if ( allowed.Count == 0 ) State = View.Error;
			status = "The server didn't answer.";
			StateHasChanged();
		}
		else if ( paletteRequest != null && paletteRetryCurrent is { } current && now >= paletteRetryAt )
		{
			paletteRetryCurrent = null;
			if ( current() && DrnFocus.Has && devRevision == DrnDevPageState.Revision )
			{
				CancelPalette();
				RequestPalette();
			}
		}
		if ( applyRequest != Guid.Empty && now >= applyDeadline )
		{
			applyRequest = Guid.Empty;
			DrnNotify.Show( DrnNotifyKind.Error, "The server didn't answer.", key: "appearance" );
			StateHasChanged();
		}
		// A dev page-state force changed: read again so Retry and the lifted force are seen working.
		if ( devRevision != DrnDevPageState.Revision ) { devRevision = DrnDevPageState.Revision; Read(); }
		// A job change while the page is open: read the new job's uniform.
		var title = GameManager.LocalJobTitle ?? "";
		if ( subscribed && (title != job || !ReferenceEquals( jobRevision, GameManager.LocalJobRevision )) ) ReadUniform();
#endif
	}

	private void Retire()
	{
#if !SERVER
		CancelPalette();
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
