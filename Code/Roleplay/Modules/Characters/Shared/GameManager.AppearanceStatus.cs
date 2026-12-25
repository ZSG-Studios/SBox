public sealed partial class GameManager
{
#if !SERVER
	private Connection reviewedAppearanceOwner;
	// Weak: whatever holds the manager after its scene must not keep the pawn, and through it that scene.
	private System.WeakReference<Player> reviewedAppearancePawnRef;
	private Player reviewedAppearancePawn
	{
		get => reviewedAppearancePawnRef is { } held && held.TryGetTarget( out var value ) ? value : null;
		set => reviewedAppearancePawnRef = value is null ? null : new( value );
	}
	private PlayerData reviewedAppearanceData;
	private Guid reviewedAppearanceRequest;
	internal static event Action<Guid, bool> ReviewedAppearanceResult;

	private bool OwnsAppearanceRequest( Player pawn, PlayerData data, Connection owner ) =>
		Current == this && owner is not null && ReferenceEquals( Connection.Local, owner ) && HasLocalRecipient( owner.Id )
		&& pawn.IsValid() && ReferenceEquals( pawn, Player.FindLocalPlayer() ) && ReferenceEquals( pawn.Network.Owner, owner )
		&& data.IsValid() && ReferenceEquals( pawn.PlayerData, data ) && ReferenceEquals( data.Network.Owner, owner );

	internal bool BeginReviewedAppearance( Player pawn, Guid request )
	{
		if ( request == Guid.Empty || request == reviewedAppearanceRequest || !pawn.IsValid() ) return false;
		var owner = Connection.Local;
		var data = pawn.PlayerData;
		if ( !OwnsAppearanceRequest( pawn, data, owner ) ) return false;
		reviewedAppearanceRequest = request;
		reviewedAppearanceOwner = owner;
		reviewedAppearancePawn = pawn;
		reviewedAppearanceData = data;
		return true;
	}
#endif

#if !SERVER
	/// <summary>
	/// Why a reviewed appearance change was refused: request, code, and the remaining wait in milliseconds for
	/// <see cref="DarkRPNext.DrnAppearanceRefusal.Cooldown"/> (else 0). Raised just before <see cref="ReviewedAppearanceResult"/>
	/// reports the same request as refused; never for an accepted change.
	/// </summary>
	internal static event Action<Guid, DarkRPNext.DrnAppearanceRefusal, int> ReviewedAppearanceRefusal;
#endif

	// Separate from ReceiveReviewedAppearanceResult so its signature, callers and test doubles stay the same.
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewedAppearanceRefusal( Guid recipient, Guid request, int code, int waitMs )
	{
#if !SERVER
		if ( request == Guid.Empty || request != reviewedAppearanceRequest || reviewedAppearanceOwner?.Id != recipient
			|| !Enum.IsDefined( (DarkRPNext.DrnAppearanceRefusal)code ) || code == 0 || waitMs < 0 ) return;
		if ( OwnsAppearanceRequest( reviewedAppearancePawn, reviewedAppearanceData, reviewedAppearanceOwner ) )
			ReviewedAppearanceRefusal?.Invoke( request, (DarkRPNext.DrnAppearanceRefusal)code, waitMs );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewedAppearanceResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( request == Guid.Empty || request != reviewedAppearanceRequest || reviewedAppearanceOwner?.Id != recipient ) return;
		var current = OwnsAppearanceRequest( reviewedAppearancePawn, reviewedAppearanceData, reviewedAppearanceOwner );
		reviewedAppearanceOwner = null;
		reviewedAppearancePawn = null;
		reviewedAppearanceData = null;
		if ( current ) ReviewedAppearanceResult?.Invoke( request, accepted );
#endif
	}

#if !SERVER
	private Connection jobLookOwner;
	private Guid jobLookRequest;
	internal static event Action<Guid, bool, bool, int> JobLookReadinessReply;
#endif

	internal static void ReadJobLookReadiness( string job, int preset, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.jobLookRequest
			|| job is not { Length: >= 1 and <= 65 } || preset <= 0 || !DarkRPNext.Appearance.Valid( preset )
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.jobLookOwner = local;
		manager.jobLookRequest = request;
		manager.FetchJobLookReadiness( job, preset, request );
#endif
	}

	[Rpc.Host]
	private void FetchJobLookReadiness( string job, int preset, Guid request )
	{
#if SERVER
		SendJobLookReadiness( Rpc.Caller, job, preset, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveJobLookReadiness( Guid recipient, Guid request, bool matches, bool permitted, int waitMs )
	{
#if !SERVER
		if ( Current != this || !HasLocalRecipient( recipient ) || jobLookOwner is null
			|| !ReferenceEquals( jobLookOwner, Connection.Local ) || request == Guid.Empty || request != jobLookRequest
			|| waitMs is < 0 or > 10_000 ) return;
		jobLookOwner = null;
		JobLookReadinessReply?.Invoke( request, matches, permitted, waitMs );
#endif
	}

#if !SERVER
	private Connection savedJobLooksOwner;
	private Guid savedJobLooksRequest;
	internal static event Action<Guid, int, bool, int> SavedJobLooksReply;
#endif

	internal static void ReadSavedJobLooks( string first, int firstTint, string second, int secondTint, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.savedJobLooksRequest || first == second
			|| first is not { Length: >= 3 and <= 65 } || second is not { Length: >= 3 and <= 65 }
			|| firstTint <= 0 || secondTint <= 0 || !DarkRPNext.Appearance.Valid( firstTint ) || !DarkRPNext.Appearance.Valid( secondTint )
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.savedJobLooksOwner = local;
		manager.savedJobLooksRequest = request;
		manager.FetchSavedJobLooks( first, firstTint, second, secondTint, request );
#endif
	}

	[Rpc.Host]
	private void FetchSavedJobLooks( string first, int firstTint, string second, int secondTint, Guid request )
	{
#if SERVER
		SendSavedJobLooks( Rpc.Caller, first, firstTint, second, secondTint, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveSavedJobLooks( Guid recipient, Guid request, int matchingSlot, bool allowed, int waitMs )
	{
#if !SERVER
		if ( Current != this || !HasLocalRecipient( recipient ) || savedJobLooksOwner is null
			|| !ReferenceEquals( savedJobLooksOwner, Connection.Local ) || request == Guid.Empty || request != savedJobLooksRequest
			|| matchingSlot is < 0 or > 2 || (matchingSlot == 0 && allowed) || waitMs is < 0 or > 10_000 ) return;
		savedJobLooksOwner = null;
		SavedJobLooksReply?.Invoke( request, matchingSlot, allowed, waitMs );
#endif
	}

	/// <summary>Wear a personal tint only for the job and outfit the player reviewed.</summary>
	public static void ApplyRoleTint( string expectedJob, int expectedWorn, int chosenTint, bool french ) =>
		Current?.RequestRoleTint( expectedJob, expectedWorn, chosenTint, french );

	[Rpc.Host]
	private void RequestRoleTint( string expectedJob, int expectedWorn, int chosenTint, bool french )
	{
#if SERVER
		ApplyRoleTint( Rpc.Caller, expectedJob, expectedWorn, chosenTint, french );
#endif
	}

#if !SERVER
	private Connection roleTintOwner;
	private Guid roleTintRequest;
	internal static event Action<Guid, bool> RoleTintResult;
#endif

	internal static void ApplyRoleTint( string expectedJob, int expectedWorn, int chosenTint, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.roleTintRequest
			|| expectedJob is not { Length: >= 1 and <= 65 } || !DarkRPNext.Appearance.Valid( expectedWorn )
			|| chosenTint <= 0 || !DarkRPNext.Appearance.Valid( chosenTint )
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.roleTintOwner = local;
		manager.roleTintRequest = request;
		manager.RequestRoleTintResult( expectedJob, expectedWorn, chosenTint, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestRoleTintResult( string expectedJob, int expectedWorn, int chosenTint, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ApplyRequestedRoleTint( Rpc.Caller, expectedJob, expectedWorn, chosenTint, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveRoleTintResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != roleTintRequest || !HasLocalRecipient( recipient )
			|| roleTintOwner is null || !ReferenceEquals( roleTintOwner, Connection.Local ) ) return;
		roleTintOwner = null;
		RoleTintResult?.Invoke( request, accepted );
#endif
	}

	/// <summary>Apply the reviewed uniform only while the job, suggestion and worn tint still match.</summary>
	public static void ApplyReviewedUniform( string job, int tint, int expectedWorn, bool french ) =>
		Current?.RequestReviewedUniform( job, tint, expectedWorn, french );

	[Rpc.Host]
	private void RequestReviewedUniform( string job, int tint, int expectedWorn, bool french )
	{
#if SERVER
		ApplyReviewedUniform( Rpc.Caller, job, tint, expectedWorn, french );
#endif
	}

#if !SERVER
	private Connection reviewedUniformOwner;
	private Guid reviewedUniformRequest;
	internal static event Action<Guid, bool> ReviewedUniformResult;
#endif

	internal static void ApplyReviewedUniform( string job, int tint, int expectedWorn, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reviewedUniformRequest
			|| job is not { Length: >= 1 and <= 65 } || !DarkRPNext.Appearance.Valid( expectedWorn )
			|| tint <= 0 || !DarkRPNext.Appearance.Valid( tint )
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reviewedUniformOwner = local;
		manager.reviewedUniformRequest = request;
		manager.RequestReviewedUniformResult( job, tint, expectedWorn, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewedUniformResult( string job, int tint, int expectedWorn, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ApplyUniformCore( Rpc.Caller, job, tint, expectedWorn, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewedUniformResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reviewedUniformRequest || !HasLocalRecipient( recipient )
			|| reviewedUniformOwner is null || !ReferenceEquals( reviewedUniformOwner, Connection.Local ) ) return;
		reviewedUniformOwner = null;
		ReviewedUniformResult?.Invoke( request, accepted );
#endif
	}

	/// <summary>Apply only the exact uniform reviewed for the caller's current job.</summary>
	public static void ApplyCurrentUniform( string expectedJob, int expectedTint, bool french ) =>
		Current?.RequestCurrentUniformApply( expectedJob, expectedTint, french );

	[Rpc.Host]
	private void RequestCurrentUniformApply( string expectedJob, int expectedTint, bool french )
	{
#if SERVER
		ApplyCurrentUniform( Rpc.Caller, expectedJob, expectedTint, french );
#endif
	}

	/// <summary>Compare the caller's applied clothing with their current optional job's suggested tint.</summary>
	public static void ReadCurrentJobUniform( bool french ) => Current?.RequestCurrentJobUniform( french );

	[Rpc.Host]
	private void RequestCurrentJobUniform( bool french )
	{
#if SERVER
		ReadJobBriefCore( Rpc.Caller, null, french, Guid.Empty, currentUniform: true );
#endif
	}

#if !SERVER
	private Connection tintPaletteStatusOwner;
	private Guid tintPaletteStatusRequest;

	/// <summary>Bit N permits preset N. The wait in milliseconds applies to new tints, never Original.</summary>
	internal static event Action<Guid, int, int> TintPaletteStatusReply;
#endif

	internal static void ReadTintPaletteStatus( Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.tintPaletteStatusRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.tintPaletteStatusOwner = local;
		manager.tintPaletteStatusRequest = request;
		manager.FetchTintPaletteStatus( request );
#endif
	}

	[Rpc.Host]
	private void FetchTintPaletteStatus( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowAppearanceStatus( Rpc.Caller, false, request: request, paletteStatus: true );
#else
		DevTintPaletteStatus( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTintPaletteStatus( Guid recipient, Guid request, int mask, int waitMilliseconds )
	{
#if !SERVER
		if ( Current != this || tintPaletteStatusOwner is null || !HasLocalRecipient( recipient ) || !ReferenceEquals( tintPaletteStatusOwner, Connection.Local )
			|| request == Guid.Empty || request != tintPaletteStatusRequest ) return;
		tintPaletteStatusOwner = null;
		TintPaletteStatusReply?.Invoke( request, mask, waitMilliseconds );
#endif
	}

#if !SERVER
	private Connection tintOptionsOwner;
	private Guid tintOptionsRequest;

	/// <summary>Bit N permits preset N under current policy, independent of cooldown.</summary>
	internal static event Action<Guid, int> TintOptionsReply;
#endif

	internal static void RequestTintOptions( Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.tintOptionsRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.tintOptionsOwner = local;
		manager.tintOptionsRequest = request;
		manager.FetchTintOptions( request );
#endif
	}

	[Rpc.Host]
	private void FetchTintOptions( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowAppearanceStatus( Rpc.Caller, false, request: request, optionsOnly: true );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTintOptions( Guid recipient, Guid request, int mask )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( tintOptionsOwner, Connection.Local )
			|| request == Guid.Empty || request != tintOptionsRequest ) return;
		tintOptionsOwner = null;
		TintOptionsReply?.Invoke( request, mask );
#endif
	}

#if !SERVER
	private Connection tintReadinessOwner;
	private Guid tintReadinessRequest;
	private int tintReadinessPreset;

	/// <summary>Request, selected preset, policy permission and remaining wait in milliseconds.</summary>
	internal static event Action<Guid, int, bool, int> TintReadinessReply;
#endif

	internal static void RequestTintReadiness( int preset, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.tintReadinessRequest
			|| !DarkRPNext.Appearance.Valid( preset ) || Connection.Local is not { } local
			|| !manager.HasLocalRecipient( local.Id ) ) return;
		manager.tintReadinessOwner = local;
		manager.tintReadinessRequest = request;
		manager.tintReadinessPreset = preset;
		manager.FetchTintReadiness( preset, request );
#endif
	}

	[Rpc.Host]
	private void FetchTintReadiness( int preset, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && DarkRPNext.Appearance.Valid( preset ) )
			ShowAppearanceStatus( Rpc.Caller, false, preset, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTintReadiness( Guid recipient, Guid request, int preset, bool permitted, int remaining )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( tintReadinessOwner, Connection.Local )
			|| request == Guid.Empty || request != tintReadinessRequest || preset != tintReadinessPreset ) return;
		tintReadinessOwner = null;
		TintReadinessReply?.Invoke( request, preset, permitted, remaining );
#endif
	}

	private static bool ValidFavoritePair( int first, int second ) =>
		first != second && first != DarkRPNext.Appearance.Original && second != DarkRPNext.Appearance.Original
		&& DarkRPNext.Appearance.Valid( first ) && DarkRPNext.Appearance.Valid( second );

#if !SERVER
	private Connection tintPairOwner;
	private Guid tintPairRequest;
	private int tintPairFirst, tintPairSecond;

	/// <summary>Policy bits 1 and 2 follow the requested order. Both favorites share one change cooldown.</summary>
	internal static event Action<Guid, int, int, int, int> TintPairReadinessReply;
#endif

	internal static void RequestTintPairReadiness( int first, int second, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.tintPairRequest
			|| !ValidFavoritePair( first, second ) || Connection.Local is not { } local
			|| !manager.HasLocalRecipient( local.Id ) ) return;
		manager.tintPairOwner = local;
		manager.tintPairRequest = request;
		manager.tintPairFirst = first;
		manager.tintPairSecond = second;
		manager.FetchTintPairReadiness( first, second, request );
#endif
	}

	[Rpc.Host]
	private void FetchTintPairReadiness( int first, int second, Guid request )
	{
#if SERVER
		if ( Current == this && request != Guid.Empty && ValidFavoritePair( first, second ) )
			ShowAppearanceStatus( Rpc.Caller, false, first, request, secondTint: second );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTintPairReadiness( Guid recipient, Guid request, int first, int second, int allowedMask, int waitMs )
	{
#if !SERVER
		if ( Current != this || !HasLocalRecipient( recipient ) || tintPairOwner is null
			|| !ReferenceEquals( tintPairOwner, Connection.Local ) || request == Guid.Empty || request != tintPairRequest
			|| first != tintPairFirst || second != tintPairSecond || allowedMask is < 0 or > 3 || waitMs is < 0 or > 10_000 ) return;
		tintPairOwner = null;
		TintPairReadinessReply?.Invoke( request, first, second, allowedMask, waitMs );
#endif
	}
	/// <summary>Privately check the live clothing tint and change cooldown.</summary>
	public static void ReadAppearanceStatus( bool french ) => Current?.RequestAppearanceStatus( french );

	[Rpc.Host]
	private void RequestAppearanceStatus( bool french )
	{
#if SERVER
		ShowAppearanceStatus( Rpc.Caller, french );
#endif
	}

#if !SERVER
	private Connection currentUniformOwner;
	private Guid currentUniformRequest;

	/// <summary>Current job suggestion for the supplied request. Zero means unavailable.</summary>
	public static event Action<Guid, int> CurrentUniformTintReply;
#endif

	/// <summary>Request the current job's uniform tint without applying or previewing it.</summary>
	public static void ReadCurrentUniformTint( Guid request, bool french )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.currentUniformRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.currentUniformOwner = local;
		manager.currentUniformRequest = request;
		manager.RequestCurrentUniformTint( request, french );
#endif
	}

	[Rpc.Host]
	private void RequestCurrentUniformTint( Guid request, bool french )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadJobBriefCore( Rpc.Caller, null, french, request, currentUniform: true );
#else
		DevCurrentUniformTint( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCurrentUniformTint( Guid recipient, Guid request, int preset )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( currentUniformOwner, Connection.Local )
			|| request == Guid.Empty || request != currentUniformRequest || !DarkRPNext.Appearance.Valid( preset ) ) return;
		currentUniformOwner = null;
		CurrentUniformTintReply?.Invoke( request, preset );
#endif
	}

#if !SERVER
	private Connection characterSnapshotOwner;
	private Guid characterSnapshotRequest;

	/// <summary>Request, RP name, canonical job and applied preset. Missing fields are empty or -1.</summary>
	internal static event Action<Guid, string, string, int> CharacterSnapshotReply;
#endif

	internal static void ReadCharacterSnapshot( Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.characterSnapshotRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.characterSnapshotOwner = local;
		manager.characterSnapshotRequest = request;
		manager.FetchCharacterSnapshot( request );
#endif
	}

	[Rpc.Host]
	private void FetchCharacterSnapshot( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowMyCharacterCard( Rpc.Caller, false, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCharacterSnapshot( Guid recipient, Guid request, string rpName, string job, int tint )
	{
#if !SERVER
		if ( Current != this || !HasLocalRecipient( recipient ) || characterSnapshotOwner is null
			|| !ReferenceEquals( characterSnapshotOwner, Connection.Local ) || request == Guid.Empty
			|| request != characterSnapshotRequest || (tint != -1 && !DarkRPNext.Appearance.Valid( tint )) ) return;
		characterSnapshotOwner = null;
		CharacterSnapshotReply?.Invoke( request, rpName, job, tint );
#endif
	}

	/// <summary>Read your own current character details privately.</summary>
	public static void ReadMyCharacterCard( bool french ) => Current?.RequestMyCharacterCard( french );

	[Rpc.Host]
	private void RequestMyCharacterCard( bool french )
	{
#if SERVER
		ShowMyCharacterCard( Rpc.Caller, french );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveMyCharacterCard( Guid recipient, string message )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, false );
#endif
	}

#if !SERVER
	partial void DevTintPaletteStatus( Connection caller, Guid request );
	partial void DevCurrentUniformTint( Connection caller, Guid request );
#endif
}

namespace DarkRPNext
{
	/// <summary>Why the host refused a reviewed appearance change (GameManager.ReviewedAppearanceRefusal).</summary>
	public enum DrnAppearanceRefusal
	{
		None = 0,
		/// <summary>Appearance changes are off on this server (restoring the original tint still works).</summary>
		Disabled = 1,
		/// <summary>Only light tints are allowed.</summary>
		LightOnly = 2,
		/// <summary>Only the base palette is allowed.</summary>
		BasePaletteOnly = 3,
		/// <summary>This clothing colour is turned off by the server.</summary>
		ColourOff = 4,
		/// <summary>Too soon after the last change; the event carries the remaining wait in milliseconds.</summary>
		Cooldown = 5,
		/// <summary>The worn tint changed since the review; read it again.</summary>
		OutfitChanged = 6,
		/// <summary>That tint is already worn.</summary>
		Unchanged = 7,
		/// <summary>Not applied for another reason (not spawned, profile not ready, request superseded).</summary>
		Unavailable = 8,
		/// <summary>The player's job requires its uniform tint while they hold it (job-briefs UniformRequired, city jobs).</summary>
		UniformRequired = 9,
	}
}
