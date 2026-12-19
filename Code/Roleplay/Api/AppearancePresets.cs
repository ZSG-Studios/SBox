using System;
using System.Collections.Generic;

namespace DarkRPNext.Api;

/// <summary>Stable preset ID, language-independent hue key and tint intensity (0, 0.5 or 1).</summary>
public readonly record struct AppearancePreset( int Id, string Hue, float Intensity );

/// <summary>Built-in clothing choices for addon menus. Availability still depends on the current outfit.</summary>
public static class AppearancePresets
{
	/// <summary>Original followed by each palette's full and light tints. IDs 4, 11 and 15 are reserved.</summary>
	public static IReadOnlyList<AppearancePreset> GetAll()
	{
		var presets = new List<AppearancePreset>();
		// Keep the original seven positions stable for existing menus.
		foreach ( var id in new[] { 0, 1, 2, 3, 5, 6, 7, 8, 9, 10, 12, 13, 14 } )
			if ( TryGet( id, out var preset ) ) presets.Add( preset );
		return presets.AsReadOnly();
	}

	/// <summary>Keep light or full tints in input order, including Original only if supplied.
	/// Only the first exact catalog match for each ID is retained. Null input yields an empty list.</summary>
	public static IReadOnlyList<AppearancePreset> FilterByStrength( IReadOnlyList<AppearancePreset> presets, bool light )
	{
		if ( presets is null ) return Array.Empty<AppearancePreset>();

		var result = new List<AppearancePreset>();
		foreach ( var preset in presets )
		{
			if ( !TryGet( preset.Id, out var canonical ) || preset != canonical ) continue;
			if ( preset.Id != Appearance.Original && Appearance.Light( preset.Id ) != light ) continue;
			if ( !result.Contains( preset ) ) result.Add( preset );
		}
		return result.AsReadOnly();
	}

	/// <summary>Find the first exact catalog match in the supplied palette. Position is
	/// one-based in the original list, or zero if the list is null or no match exists.</summary>
	public static bool TryGetVisiblePosition( IReadOnlyList<AppearancePreset> visible, int id, out int position )
	{
		position = 0;
		if ( visible is null || !TryGet( id, out var canonical ) ) return false;

		for ( int i = 0; i < visible.Count; i++ )
		{
			if ( visible[i] != canonical ) continue;
			position = i + 1;
			return true;
		}
		return false;
	}

	/// <summary>Resolve either tint ID to both strengths of its hue. Original, reserved
	/// and unsupported IDs return false with both outputs cleared.</summary>
	public static bool TryGetPair( int id, out AppearancePreset full, out AppearancePreset light )
	{
		full = light = default;
		if ( id == Appearance.Original || !Appearance.Valid( id ) ) return false;

		var hue = Appearance.Hue( id );
		if ( !TryGet( Appearance.WithStrength( hue, false ), out var strong )
			|| !TryGet( Appearance.WithStrength( hue, true ), out var subtle ) ) return false;

		full = strong;
		light = subtle;
		return true;
	}

	/// <summary>Return the other strength of the same hue without previewing or applying it.
	/// Original and unsupported IDs return false with the output cleared.</summary>
	public static bool TryGetPairedStrength( int id, out AppearancePreset opposite )
	{
		opposite = default;
		if ( !TryGetPair( id, out var full, out var light ) ) return false;

		opposite = id == full.Id ? light : full;
		return true;
	}

	/// <summary>Suggest the opposite strength of the same hue only when the supplied palette
	/// contains that exact preset and omits the requested one. Uses only the supplied snapshot.</summary>
	public static bool TryGetPermittedAlternative( int id, IReadOnlyList<AppearancePreset> visible,
		out AppearancePreset alternative )
	{
		alternative = default;
		if ( !TryGetPairedStrength( id, out var opposite )
			|| TryGetVisiblePosition( visible, id, out _ )
			|| !TryGetVisiblePosition( visible, opposite.Id, out _ ) ) return false;

		alternative = opposite;
		return true;
	}

	/// <summary>ID 0 restores the original clothing colors. Unsupported IDs return false.</summary>
	public static bool TryGet( int id, out AppearancePreset preset )
	{
		preset = default;
		if ( !Appearance.Valid( id ) ) return false;

		var hue = Appearance.Hue( id ) switch
		{
			1 => "sky_blue",
			2 => "sage",
			3 => "terracotta",
			8 => "plum",
			9 => "amber",
			10 => "rose",
			_ => "original"
		};
		var intensity = id == Appearance.Original ? 0f : Appearance.Light( id ) ? 0.5f : 1f;
		preset = new AppearancePreset( id, hue, intensity );
		return true;
	}

#if !SERVER
	private static ReadinessRequest pendingReadiness;
	private static PairRequest pendingPair;
	private static JobLookRequest pendingJobLook;
	private static OptionsRequest pendingOptions;
	private static PaletteStatusRequest pendingPaletteStatus;

	/// <summary>Read permitted presets in catalog order and the remaining wait in milliseconds.
	/// Requires a current outfit. Only one status read can be pending. Dispose on timeout
	/// or leaving the menu. A snapshot never previews or applies a tint.</summary>
	public static bool TryRequestPaletteStatus( Action<IReadOnlyList<AppearancePreset>, int> receive, out IDisposable request )
	{
		request = null;
		return receive != null && RequestPaletteStatus( false, row => receive( row.Allowed, row.Wait ), out request );
	}

	// The editor consumes the validated mask directly and owns its timeout and close handle.
	internal static bool TryRequestPaletteStatus( bool editor, Action<int, int> receive, out IDisposable request )
	{
		request = null;
		return receive != null && RequestPaletteStatus( editor, row => receive( row.Mask, row.Wait ), out request );
	}

	private static bool RequestPaletteStatus( bool editor,
		Action<(int Mask, IReadOnlyList<AppearancePreset> Allowed, int Wait)> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || !TryGetLocalData( out var data ) ) return false;
		var pawn = Player.FindLocalPlayer();
		// The old native editor is gone: editor-mode requests have no visit to belong to.
		if ( editor || !pawn.IsValid() || !pawn.HasTintableClothing() ) return false;
		if ( pendingPaletteStatus is { } pending )
		{
			if ( pending.SameVisit( data ) ) return false;
			pending.Dispose();
		}
		return new PaletteStatusRequest( data, pawn.CaptureTintWardrobe(), receive ).TrySend( out request );
	}

	private sealed class PaletteStatusRequest( PlayerData data,
		Func<bool> sameWardrobe, Action<(int Mask, IReadOnlyList<AppearancePreset> Allowed, int Wait)> callback )
		: AppearanceRequest<(int, IReadOnlyList<AppearancePreset>, int)>( data, callback )
	{
		internal bool SameVisit( PlayerData current ) => Current( current ) && sameWardrobe();

		protected override void Send( Guid token )
		{
			pendingPaletteStatus = this;
			GameManager.TintPaletteStatusReply += Reply;
			GameManager.ReadTintPaletteStatus( token );
		}

		protected override void Unsubscribe()
		{
			GameManager.TintPaletteStatusReply -= Reply;
			if ( ReferenceEquals( pendingPaletteStatus, this ) ) pendingPaletteStatus = null;
		}

		private void Reply( Guid token, int mask, int wait )
		{
			if ( !Matches( token ) ) return;
			if ( wait is < 0 or > 10_000 || !DrnFocus.Has || !TryGetLocalData( out var current )
				|| !SameVisit( current )
				|| !ReferenceEquals( pendingPaletteStatus, this ) || !TryDecodeOptions( mask, out var allowed ) )
			{
				Dispose();
				return;
			}
			Complete( (mask, allowed, wait) );
		}
	}

	/// <summary>Read permitted tints in catalog order, including Original. This snapshot says
	/// nothing about the cooldown or outfit. Dispose on leaving
	/// the menu even if the host never replies. A second concurrent palette request is refused.</summary>
	public static bool TryRequestPermittedPresets( Action<IReadOnlyList<AppearancePreset>> receive, out IDisposable request )
	{
		request = null;
		return receive != null && RequestOptions( false, row => receive( row.Allowed ), out request );
	}

	// Preserve the host's exact preset bits after the same validation as the public list.
	internal static bool TryRequestPermittedPresets( bool editor, Action<int> receive, out IDisposable request )
	{
		request = null;
		return receive != null && RequestOptions( editor, row => receive( row.Mask ), out request );
	}

	private static bool RequestOptions( bool editor, Action<(int Mask, IReadOnlyList<AppearancePreset> Allowed)> receive,
		out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || !TryGetLocalData( out var data ) ) return false;
		if ( editor ) return false;
		if ( pendingOptions is { } pending )
		{
			if ( pending.SameVisit( data ) ) return false;
			pending.Dispose();
		}
		return new OptionsRequest( data, receive ).TrySend( out request );
	}

	internal static bool TryDecodeOptions( int mask, out IReadOnlyList<AppearancePreset> allowed )
	{
		allowed = null;
		if ( (mask & 1) == 0 ) return false;
		var result = new List<AppearancePreset>();
		foreach ( var preset in GetAll() )
		{
			int bit = 1 << preset.Id;
			if ( (mask & bit) == 0 ) continue;
			result.Add( preset );
			mask &= ~bit;
		}
		if ( mask != 0 ) return false;
		allowed = result.AsReadOnly();
		return true;
	}

	private sealed class OptionsRequest( PlayerData data,
		Action<(int Mask, IReadOnlyList<AppearancePreset> Allowed)> callback )
		: AppearanceRequest<(int, IReadOnlyList<AppearancePreset>)>( data, callback )
	{
		internal bool SameVisit( PlayerData current ) => Current( current );

		protected override void Send( Guid token )
		{
			pendingOptions = this;
			GameManager.TintOptionsReply += Reply;
			GameManager.RequestTintOptions( token );
		}

		protected override void Unsubscribe()
		{
			GameManager.TintOptionsReply -= Reply;
			if ( ReferenceEquals( pendingOptions, this ) ) pendingOptions = null;
		}

		private void Reply( Guid token, int mask )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || !TryGetLocalData( out var current )
				|| !SameVisit( current )
				|| !ReferenceEquals( pendingOptions, this ) || !TryDecodeOptions( mask, out var allowed ) )
			{
				Dispose();
				return;
			}
			Complete( (mask, allowed) );
		}
	}

	/// <summary>Check an exact preset, including Original. The callback receives policy permission
	/// and remaining milliseconds. Only one check can be pending.
	/// Dispose on changing selection or leaving the menu, even when no reply arrives.</summary>
	public static bool TryRequestTintReadiness( int preset, Action<bool, int> receive, out IDisposable request ) =>
		TryRequestTintReadiness( preset, false, receive, out request );

	// The editor disposes its handle on selection change, timeout and close.
	internal static bool TryRequestTintReadiness( int preset, bool editor, Action<bool, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !Appearance.Valid( preset ) || !DrnFocus.Has
			|| !TryGetLocalData( out var data ) ) return false;
		if ( editor ) return false;
		if ( pendingReadiness is { } pending )
		{
			if ( pending.SameVisit( data ) ) return false;
			pending.Dispose();
		}
		return new ReadinessRequest( preset, data, result => receive( result.Permitted, result.Wait ) )
			.TrySend( out request );
	}

	/// <summary>Check the two distinct saved tint IDs in slot order. The callback returns
	/// each permission independently and the shared wait in milliseconds. Reordering or
	/// replacing either favorite invalidates the reply. Dispose on leaving the view.</summary>
	public static bool TryRequestTintPairReadiness( int first, int second, Action<bool, bool, int> receive,
		out IDisposable request ) => TryRequestTintPairReadiness( first, second, false, receive, out request );

	internal static bool TryRequestTintPairReadiness( int first, int second, bool editor,
		Action<bool, bool, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || first == second || first == Appearance.Original || second == Appearance.Original
			|| !Appearance.Valid( first ) || !Appearance.Valid( second ) || !DrnFocus.Has
			|| !TryGetLocalData( out var data ) || EditorOpen() != editor
			|| data.FavoriteTint() != first || data.FavoriteTint( true ) != second ) return false;
		if ( pendingPair is { } pending )
		{
			if ( pending.SamePair( data ) ) return false;
			pending.Dispose();
		}
		return new PairRequest( first, second, data, editor, row =>
			receive( (row.Mask & 1) != 0, (row.Mask & 2) != 0, row.Wait ) ).TrySend( out request );
	}

	private sealed class PairRequest( int first, int second, PlayerData owner, bool editor,
		Action<(int Mask, int Wait)> receive ) : AppearanceRequest<(int, int)>( owner, receive )
	{
		private readonly int revision = owner.FavoriteRevision;

		internal bool SamePair( PlayerData data ) => Current( data ) && data.FavoriteRevision == revision
			&& data.FavoriteTint() == first && data.FavoriteTint( true ) == second;

		protected override void Send( Guid nonce )
		{
			pendingPair = this;
			GameManager.TintPairReadinessReply += Reply;
			GameManager.RequestTintPairReadiness( first, second, nonce );
		}

		protected override void Unsubscribe()
		{
			GameManager.TintPairReadinessReply -= Reply;
			if ( ReferenceEquals( pendingPair, this ) ) pendingPair = null;
		}

		private void Reply( Guid nonce, int left, int right, int mask, int wait )
		{
			if ( !Matches( nonce ) || left != first || right != second ) return;
			if ( mask is < 0 or > 3 || wait is < 0 or > 10_000 || !DrnFocus.Has
				|| !TryGetLocalData( out var data ) || !SamePair( data ) || EditorOpen() != editor
				|| !ReferenceEquals( pendingPair, this ) )
			{
				Dispose();
				return;
			}
			Complete( (mask, wait) );
		}
	}

	/// <summary>Check job match, tint policy and remaining wait in milliseconds independently.
	/// One request per visit may be outstanding. Dispose when leaving the menu or timing out.
	/// A reply never applies a tint.</summary>
	public static bool TryRequestJobLookReadiness( string job, int preset, Action<bool, bool, int> receive,
		out IDisposable request ) => TryRequestJobLookReadiness( job, preset, false, receive, out request );

	internal static bool TryRequestJobLookReadiness( string job, int preset, bool editor,
		Action<bool, bool, int> receive, out IDisposable request )
	{
		request = null;
		return receive != null && RequestJobLooks( job, preset, null, 0, editor,
			(slot, permitted, wait) => receive( slot == 1, permitted, wait ), out request );
	}

	/// <summary>Check two distinct job looks in one snapshot. Slot 0 means neither, 1 or 2
	/// identifies the matching input. Policy and wait in milliseconds are separate. Dispose on
	/// replacing either input or leaving the view. No look is previewed or worn.</summary>
	public static bool TryRequestSavedJobLooks( string first, int firstTint, string second, int secondTint,
		Action<int, bool, int> receive, out IDisposable request ) =>
		TryRequestSavedJobLooks( first, firstTint, second, secondTint, false, receive, out request );

	internal static bool TryRequestSavedJobLooks( string first, int firstTint, string second, int secondTint,
		bool editor, Action<int, bool, int> receive, out IDisposable request )
	{
		request = null;
		if ( first == second || !AddonMetadata.ValidId( second ) || secondTint <= 0 || !Appearance.Valid( secondTint ) ) return false;
		return RequestJobLooks( first, firstTint, second, secondTint, editor, receive, out request );
	}

	private static bool RequestJobLooks( string job, int preset, string second, int secondTint, bool editor,
		Action<int, bool, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !AddonMetadata.ValidId( job ) || preset <= 0 || !Appearance.Valid( preset )
			|| !DrnFocus.Has || !TryGetLocalData( out var data ) || EditorOpen() != editor ) return false;
		var visit = JobActions.CaptureCurrentJobVisit();
		if ( !visit() ) return false;
		if ( pendingJobLook is { } pending )
		{
			if ( pending.SameVisit( data ) ) return false;
			pending.Dispose();
		}
		return new JobLookRequest( job, preset, second, secondTint, data, editor, visit,
			row => receive( row.Slot, row.Permitted, row.Wait ) ).TrySend( out request );
	}

	private sealed class JobLookRequest( string job, int preset, string second, int secondTint,
		PlayerData owner, bool editor, Func<bool> visit,
		Action<(int Slot, bool Permitted, int Wait)> receive ) : AppearanceRequest<(int, bool, int)>( owner, receive )
	{
		internal bool SameVisit( PlayerData data ) => Current( data ) && visit() && EditorOpen() == editor;

		protected override void Send( Guid nonce )
		{
			pendingJobLook = this;
			if ( second != null )
			{
				GameManager.SavedJobLooksReply += ReceiveLooks;
				GameManager.ReadSavedJobLooks( job, preset, second, secondTint, nonce );
				return;
			}
			GameManager.JobLookReadinessReply += Reply;
			GameManager.ReadJobLookReadiness( job, preset, nonce );
		}

		protected override void Unsubscribe()
		{
			if ( second != null ) GameManager.SavedJobLooksReply -= ReceiveLooks;
			else GameManager.JobLookReadinessReply -= Reply;
			if ( ReferenceEquals( pendingJobLook, this ) ) pendingJobLook = null;
		}

		private void Reply( Guid nonce, bool matches, bool permitted, int wait ) =>
			ReceiveLooks( nonce, matches ? 1 : 0, permitted, wait );

		private void ReceiveLooks( Guid nonce, int slot, bool permitted, int wait )
		{
			if ( !Matches( nonce ) ) return;
			if ( slot is < 0 or > 2 || (second != null && slot == 0 && permitted)
				|| wait is < 0 or > 10_000 || !DrnFocus.Has || !TryGetLocalData( out var data )
				|| !SameVisit( data ) || !ReferenceEquals( pendingJobLook, this ) )
			{
				Dispose();
				return;
			}
			Complete( (slot, permitted, wait) );
		}
	}

	// The old native editor overlay is retired; tints are chosen on Character's Appearance card,
	// which uses the public requests. Kept so editor-mode callers stay refused.
	private static bool EditorOpen() => false;

	internal static void RetireEditorRequests()
	{
		pendingReadiness?.Dispose();
		pendingPair?.Dispose();
		pendingJobLook?.Dispose();
		pendingOptions?.Dispose();
		pendingPaletteStatus?.Dispose();
	}

	private abstract class AppearanceRequest<T>( PlayerData data, Action<T> receive )
		: InventoryActions.InventoryLookup<T>( receive )
	{
		private readonly Player pawn = Player.FindLocalPlayer();
		private readonly Connection local = Connection.Local;
		private readonly Guid session = Connection.Local.Id;
		private readonly long account = Connection.Local.SteamId.Value;
		private readonly GameManager manager = GameManager.Current;

		internal bool Current( PlayerData current ) => ReferenceEquals( data, current )
			&& ReferenceEquals( manager, GameManager.Current ) && ReferenceEquals( pawn, Player.FindLocalPlayer() )
			&& ReferenceEquals( local, Connection.Local ) && local.Id == session && local.SteamId.Value == account;
	}

	private sealed class ReadinessRequest( int preset, PlayerData data,
		Action<(bool Permitted, int Wait)> receive )
		: AppearanceRequest<(bool, int)>( data, receive )
	{
		internal int Preset => preset;
		internal bool SameVisit( PlayerData current ) => Current( current );

		protected override void Send( Guid token )
		{
			pendingReadiness = this;
			GameManager.TintReadinessReply += Reply;
			GameManager.RequestTintReadiness( preset, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.TintReadinessReply -= Reply;
			if ( ReferenceEquals( pendingReadiness, this ) ) pendingReadiness = null;
		}

		private void Reply( Guid token, int selected, bool permitted, int remaining )
		{
			if ( !Matches( token ) || selected != preset ) return;
			if ( remaining is < 0 or > 10_000 || !DrnFocus.Has || !TryGetLocalData( out var current )
				|| !SameVisit( current )
				|| !ReferenceEquals( pendingReadiness, this ) )
			{
				Dispose();
				return;
			}
			Complete( (permitted, remaining) );
		}
	}

	/// <summary>Ask privately whether the applied tint matches the caller's current job.
	/// True only validates the local visit. This neither requests a preview nor changes clothing.</summary>
	public static bool TryRequestCurrentJobUniform( bool french )
	{
		if ( !DrnFocus.Has || !TryGetLocalData( out _ ) ) return false;
		GameManager.ReadCurrentJobUniform( french );
		return true;
	}

	/// <summary>Request the applied tint and change eligibility in a private reply.
	/// True means the local visit passed validation. The host decides eligibility.</summary>
	public static bool TryRequestStatus( bool french )
	{
		if ( !DrnFocus.Has || !TryGetLocalData( out _ ) ) return false;
		GameManager.ReadAppearanceStatus( french );
		return true;
	}

	/// <summary>
	/// Read the current local character's host-replicated preset, independent of outfit or preview.
	/// Returns true for original colors (ID 0). On false discard the result and read again after spawn.
	/// </summary>
	public static bool TryGetApplied( out AppearancePreset preset )
	{
		preset = default;
		return TryGetLocalData( out var data ) && TryGet( data.ClothingPreset, out preset );
	}

	/// <summary>Read this session's saved personal tint for an exact job ID. Always false: the menu no longer
	/// keeps per-job tints (the old appearance editor did). Kept for compatibility.</summary>
	public static bool TryGetSavedJobTint( string job, out AppearancePreset preset ) =>
		TryGetSavedLook( job, out preset, out _ );

	// Per-job personal tints were kept by the retired appearance editor (AppearanceRecall), which nothing in
	// the menu writes any more. The API stays, and reports that no tint is saved for any job.
	private static bool TryGetSavedLook( string job, out AppearancePreset preset, out object saved )
	{
		preset = default;
		saved = null;
		return false;
	}

	/// <summary>Always false now that no per-job tint is saved (see TryGetSavedJobTint). Kept for compatibility.
	/// Formerly: on a deliberate click, preview the exact personal tint shown for a current job.
	/// Supply a local resolver for the private character snapshot. Return null when the original
	/// job visit, pawn or selection has expired. No job lookup, save or wear is sent.</summary>
	public static bool TryPreviewSavedJobTint( string job, AppearancePreset expected, Func<string> currentJob )
	{
		if ( currentJob is null || !TryGetSavedLook( job, out var shown, out var saved ) || shown != expected ) return false;
		var visit = JobActions.CaptureCurrentJobVisit();
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !visit() ) return false;
		var data = pawn.PlayerData;
		string activeJob;
		try { activeJob = currentJob(); }
		catch ( Exception ) { return false; }

		return activeJob == job && visit() && ReferenceEquals( pawn, Player.FindLocalPlayer() )
			&& pawn.IsValid() && ReferenceEquals( pawn.PlayerData, data )
			&& TryGetSavedLook( job, out var latest, out var current ) && ReferenceEquals( saved, current )
			&& latest == expected && TryPreview( latest.Id );
	}

	/// <summary>Read this connection's first saved tint including strength. It may differ from the applied tint.</summary>
	public static bool TryGetPreferred( out AppearancePreset preset ) => TryGetPreferred( 1, out preset );

	/// <summary>Read favorite slot 1 or 2. Empty, invalid and retired slots return false.</summary>
	public static bool TryGetPreferred( int slot, out AppearancePreset preset )
	{
		preset = default;
		if ( slot is not (1 or 2) || !TryGetLocalData( out var data ) ) return false;
		var id = data.FavoriteTint( slot == 2 );
		return id != Appearance.Original && TryGet( id, out preset );
	}

	/// <summary>Read both distinct session favorites in slot order without a status request.
	/// Both outputs are cleared if either slot is missing or the owner or revision changes.</summary>
	public static bool TryGetSavedFavorites( out AppearancePreset first, out AppearancePreset second )
	{
		first = second = default;
		return TryGetLocalData( out var data ) && TryReadFavorites( data, out first, out second, out _ );
	}

	private static bool TryReadFavorites( PlayerData data, out AppearancePreset first, out AppearancePreset second, out int revision )
	{
		first = second = default;
		revision = data.FavoriteRevision;
		var firstId = data.FavoriteTint();
		var secondId = data.FavoriteTint( true );
		if ( firstId == secondId || firstId == Appearance.Original || secondId == Appearance.Original
			|| !TryGet( firstId, out var left ) || !TryGet( secondId, out var right )
			|| !TryGetLocalData( out var current ) || !ReferenceEquals( current, data )
			|| current.FavoriteTint() != firstId || current.FavoriteTint( true ) != secondId
			|| current.FavoriteRevision != revision ) return false;

		first = left;
		second = right;
		return true;
	}

	/// <summary>Display both distinct saved looks and bind swap to a deliberate click.
	/// Capture again after any attempt, language change or favorite edit, even if the pair
	/// looks unchanged. Discard on menu close. Swapping neither previews nor applies.</summary>
	public static bool TryCapturePreferredSwap( out AppearancePreset first, out AppearancePreset second, out Func<bool> swap )
	{
		first = second = default;
		swap = null;
		if ( !DrnFocus.Has || !TryGetLocalData( out var data ) || EditorOpen() ) return false;
		var manager = GameManager.Current;
		var local = Connection.Local;
		var session = local.Id;
		var account = local.SteamId.Value;
		var language = Game.Language?.SelectedCode;
		var pawn = Player.FindLocalPlayer();
		if ( !TryReadFavorites( data, out first, out second, out var revision ) ) return false;
		var firstId = first.Id;
		var secondId = second.Id;
		bool used = false;
		swap = () =>
		{
			if ( used ) return false;
			used = true;
			return DrnFocus.Has && TryGetLocalData( out var current ) && ReferenceEquals( current, data )
				&& ReferenceEquals( manager, GameManager.Current ) && ReferenceEquals( local, Connection.Local )
				&& local.Id == session && local.SteamId.Value == account && Game.Language?.SelectedCode == language
				&& current.FavoriteRevision == revision
				&& ReferenceEquals( pawn, Player.FindLocalPlayer() ) && !EditorOpen()
				&& current.TrySwapFavoriteTints( firstId, secondId, revision );
		};
		return true;
	}

	/// <summary>Preview the current favorite by opening Character with it picked (see TryPreview). Never saves or applies.</summary>
	public static bool TryPreviewPreferred() => TryGetPreferred( out var preset ) && TryPreview( preset.Id );

	/// <summary>For a labeled button, refuse a cleared or changed favorite, including a strength change.</summary>
	public static bool TryPreviewPreferred( AppearancePreset expected ) =>
		TryPreviewPreferred( 1, expected );

	/// <summary>Preview the exact tint shown on a slot 1 or 2 button. A changed or cleared
	/// favorite leaves the menu closed. Applying remains an explicit click on the Appearance card.</summary>
	public static bool TryPreviewPreferred( int slot, AppearancePreset expected ) =>
		TryGetPreferred( slot, out var preset ) && preset == expected && TryPreview( preset.Id );

	/// <summary>Preview the opposite strength of the favorite shown for slot 1 or 2 by opening Character with it picked.
	/// Pass the displayed favorite as expected. A changed or empty slot leaves the menu closed.
	/// This neither replaces the favorite nor applies the preview.</summary>
	public static bool TryPreviewPreferredOpposite( int slot, AppearancePreset expected ) =>
		TryGetPreferred( slot, out var preset ) && preset == expected
		&& TryGetPairedStrength( preset.Id, out var opposite ) && TryPreview( opposite.Id );

	private static bool TryGetLocalData( out PlayerData current )
	{
		current = null;
		var local = Connection.Local;
		var manager = GameManager.Current;
		if ( local is null || !Networking.IsActive || Game.IsOnMenu
			|| !DarkRPNext.Client.CityOverlay.HasSession( manager, local.Id ) ) return false;

		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) return false;
		var data = pawn.PlayerData;
		// The player pointer can outlive its roster entry during teardown. Recheck after enumeration.
		if ( !data.IsValid() || !ReferenceEquals( PlayerData.For( local ), data )
			|| !ReferenceEquals( Connection.Local, local ) || !Networking.IsActive || Game.IsOnMenu
			|| !DarkRPNext.Client.CityOverlay.HasSession( manager, local.Id ) ) return false;
		if ( !pawn.IsValid() || !ReferenceEquals( pawn, Player.FindLocalPlayer() )
			|| !pawn.IsLocalPlayer || !pawn.Active || !(pawn.Health > 0)
			|| pawn.Scene != manager.Scene || pawn.GameObject.IsDestroyed
			|| !ReferenceEquals( pawn.Network.Owner, local ) ) return false;

		if ( !data.IsValid() || !data.Active || data.GameObject.IsDestroyed || data.Scene != manager.Scene
			|| !ReferenceEquals( data.Network.Owner, local ) || !ReferenceEquals( pawn.PlayerData, data ) ) return false;

		current = data;
		return true;
	}

	/// <summary>Preview an exact catalog hue key at light or full strength.
	/// Original and unknown keys have no strength pair. Only Apply on the Appearance card changes a tint.</summary>
	public static bool TryPreview( string hue, bool light )
	{
		foreach ( var id in Appearance.Hues )
		{
			if ( TryGet( Appearance.WithStrength( id, light ), out var preset ) && preset.Hue == hue )
				return TryPreview( preset.Id );
		}
		return false;
	}

	/// <summary>Open the M menu on Character (its Appearance card) when idle. Does not select or apply a tint.</summary>
	public static bool TryOpenEditor() => DarkRPNext.Client.DrnAppearanceCard.TryOpen();

	/// <summary>
	/// Open the M menu on Character with this tint picked on its Appearance card once the host's permitted list
	/// arrives (including ID 0 for original colors). The model is not previewed. Returns false for an unsupported ID
	/// or when the menu cannot open from idle. Only the player can press Apply, and the host still decides.
	/// </summary>
	public static bool TryPreview( int id ) => DarkRPNext.Client.DrnAppearanceCard.TryOpen( id );
#endif
}
