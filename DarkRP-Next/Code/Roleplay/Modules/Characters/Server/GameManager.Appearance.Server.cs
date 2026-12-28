#if SERVER
using DarkRPNext;

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal double NextPaletteStatusRead;
	}

	private const int MaxAppearanceWaitMilliseconds = 10_000;

	private static bool AppearanceChangesEnabled( out bool lightOnly, out bool basePaletteOnly, out RpSettings settings )
	{
		lightOnly = basePaletteOnly = false;
		var loaded = RpConfig.EnsureLoaded();
		settings = RpConfig.Current;
		if ( !loaded || !settings.Enabled( "Characters" ) || !settings.Enabled( "Appearance" ) ) return false;
		lightOnly = !settings.Enabled( "FullStrengthTints" );
		basePaletteOnly = !settings.Enabled( "ExtendedTints" );
		return true;
	}

	private static string BasePaletteHint( bool french ) =>
		french ? "Palette limitée au bleu ciel, au vert sauge et à la terre cuite."
			: "Palette limited to sky blue, sage and terracotta.";

	private static string LightTintHint( bool french ) =>
		french ? "Seules les teintes légères sont autorisées." : "Only light tints are allowed.";

	private static int AppearanceWaitMilliseconds( double deadline, double now )
	{
		// The accepted change owns its deadline, even after a policy reload.
		if ( now >= deadline ) return 0;
		var whole = (int)Math.Min( (deadline - now) * 1000d, MaxAppearanceWaitMilliseconds );
		// Compare in clock seconds so adding 100 ms does not display 101 ms through subtraction noise.
		return whole < MaxAppearanceWaitMilliseconds && now + whole / 1000d < deadline ? whole + 1 : whole;
	}

	private static string AppearanceRestoreHint( bool french ) =>
		french ? "Retour à la teinte d’origine toujours possible." : "Original tint can always be restored.";

	private bool CurrentAppearanceOwner( Connection caller, object session, Player pawn, object expectedData )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !ProfileReady( caller ) || Scene.IsEditor || !ReferenceEquals( sessions[caller.Id], session )
			|| !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller ) || !Connection.All.Contains( caller )
			|| !pawn.IsValid() || !pawn.Active || !(pawn.Health > 0) || !ReferenceEquals( pawn.Network.Owner, caller )
			|| !ReferenceEquals( FindLivePlayer( caller ), pawn ) ) return false;

		var data = pawn.PlayerData;
		return ReferenceEquals( data, expectedData ) && IsCurrentPlayerData( data, caller )
			&& ReferenceEquals( data.Network.Owner, caller );
	}

	private static bool AppearancePermitted( int id, bool enabled, bool lightOnly, bool basePaletteOnly, RpSettings settings ) =>
		id == Appearance.Original || (enabled && Appearance.Valid( id )
			&& (!basePaletteOnly || !ExtendedAppearanceTint( id )) && (!lightOnly || Appearance.Light( id ))
			&& settings.AllowsClothingHue( id ));

	private void SendJobLookReadiness( Connection caller, string job, int preset, Guid request ) =>
		ReadJobLookSnapshot( caller, job, preset, null, 0, request );

	private void SendSavedJobLooks( Connection caller, string first, int firstTint, string second, int secondTint, Guid request )
	{
		if ( first == second || !NamespacedId.IsValid( first ) || !NamespacedId.IsValid( second )
			|| secondTint <= 0 || !Appearance.Valid( secondTint ) ) return;
		ReadJobLookSnapshot( caller, first, firstTint, second, secondTint, request );
	}

	private void ReadJobLookSnapshot( Connection caller, string job, int preset, string second, int secondTint, Guid request )
	{
		if ( request == Guid.Empty || job is not { Length: >= 1 and <= 65 } || preset <= 0 || !Appearance.Valid( preset )
			|| Current != this || !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( caller ) ) return;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		var pawn = FindLivePlayer( caller );
		var data = pawn.IsValid() ? pawn.PlayerData : null;
		if ( profile is null || data is null || !CurrentAppearanceOwner( caller, session, pawn, data ) ) return;
		var readTime = Time.NowDouble;
		if ( !double.IsFinite( readTime ) || readTime < session.NextRequest ) return;
		session.NextRequest = readTime + 0.25;

		var worn = data.ClothingPreset;
		var deadline = session.NextAppearance;
		if ( !Appearance.Valid( worn ) || !double.IsFinite( deadline ) ) return;
		var pair = second is not null;
		var initialSettings = RpConfig.Current;
		string currentJob = null;
		if ( pair && !DarkRPNext.Api.Rp.Jobs.TryGetCurrent( caller, out currentJob ) ) return;
		var enabled = AppearanceChangesEnabled( out var lightOnly, out var basePaletteOnly, out var settings );
		bool StillCurrent() => Current == this && !admitting && CurrentAppearanceOwner( caller, session, pawn, data )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) ) && ReferenceEquals( settings, RpConfig.Current )
			&& data.ClothingPreset == worn && session.NextAppearance == deadline;

		// Job resolution can load policy. Confirm the same approved role and outfit before replying.
		if ( !StillCurrent() || (pair && !ReferenceEquals( settings, initialSettings )) ) return;
		if ( !pair && (!DarkRPNext.Api.Rp.Jobs.TryGetCurrent( caller, out currentJob ) || !StillCurrent()) ) return;
		var sampled = RealTime.NowDouble;
		if ( !double.IsFinite( sampled ) ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			// The final job lookup can itself refresh policy. Check the captured owner and wardrobe on both sides.
			if ( !StillCurrent() || !DarkRPNext.Api.Rp.Jobs.TryGetCurrent( caller, out var confirmedJob )
				|| currentJob != confirmedJob || !StillCurrent() ) return;
			var slot = job == confirmedJob ? 1 : pair && second == confirmedJob ? 2 : 0;
			var permitted = (!pair || slot != 0) && AppearancePermitted( slot == 2 ? secondTint : preset,
				enabled, lightOnly, basePaletteOnly, settings );
			var now = RealTime.NowDouble;
			if ( !double.IsFinite( now ) || now < sampled ) return;
			var wait = AppearanceWaitMilliseconds( deadline, now );
			if ( pair ) ReceiveSavedJobLooks( caller.Id, request, slot, permitted, wait );
			else ReceiveJobLookReadiness( caller.Id, request, slot == 1, permitted, wait );
		}
	}

	private void ApplyRoleTint( Connection caller, string expectedJob, int expectedWorn, int chosenTint, bool french ) =>
		ApplyRequestedRoleTint( caller, expectedJob, expectedWorn, chosenTint, french, Guid.Empty );

	private void ApplyRequestedRoleTint( Connection caller, string expectedJob, int expectedWorn, int chosenTint, bool french, Guid request )
	{
		if ( Current != this || !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( caller )
			|| expectedJob is not { Length: >= 1 and <= 65 } || !Appearance.Valid( expectedWorn )
			|| chosenTint <= 0 || !Appearance.Valid( chosenTint ) ) return;

		var admission = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		var pawn = FindLivePlayer( caller );
		var data = pawn.IsValid() ? pawn.PlayerData : null;
		bool CurrentOwner() => Current == this && !admitting && data is not null
			&& CurrentAppearanceOwner( caller, admission, pawn, data ) && ReferenceEquals( profile, Accounts.Get( caller.Id ) );

		if ( !CurrentOwner() ) return;
		bool TryApply()
		{
			var now = Time.NowDouble;
			if ( !double.IsFinite( now ) || now < admission.NextRequest ) return false;
			admission.NextRequest = now + 0.25;
			if ( !RpConfig.EnsureLoaded() || !CurrentOwner() ) return false;
			var settings = RpConfig.Current;

			// Job lookup can load built-in policy. Check the same outfit again after it returns.
			bool StillMatches() => CurrentOwner() && DarkRPNext.Api.Rp.Jobs.TryGetCurrent( caller, out var job )
				&& job == expectedJob && CurrentOwner() && ReferenceEquals( settings, RpConfig.Current )
				&& data.ClothingPreset == expectedWorn;

			if ( !StillMatches() )
			{
				if ( CurrentOwner() )
					ReplyIfCurrent( caller, french ? "Vérifiez à nouveau votre métier et votre tenue avant de changer de teinte."
						: "Check your current job and outfit again before changing tint.", CurrentOwner );
				return false;
			}
			return ApplyAppearanceCore( caller, pawn, chosenTint, french, StillMatches );
		}

		var accepted = TryApply();
		if ( request == Guid.Empty || !CurrentOwner() ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentOwner() ) return;
			ReceiveRoleTintResult( caller.Id, request, accepted && data.ClothingPreset == chosenTint );
		}
	}

	private void ApplyCurrentUniform( Connection caller, string expectedJob, int expectedTint, bool french ) =>
		ApplyUniformCore( caller, expectedJob, expectedTint, null, french );

	private void ApplyReviewedUniform( Connection caller, string job, int tint, int expectedWorn, bool french )
	{
		if ( !Appearance.Valid( expectedWorn ) ) return;
		ApplyUniformCore( caller, job, tint, expectedWorn, french );
	}

	private void ApplyUniformCore( Connection caller, string expectedJob, int expectedTint, int? expectedWorn, bool french, Guid request = default )
	{
		if ( Current != this || !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller )
			|| expectedJob is not { Length: >= 1 and <= 65 } || expectedTint == Appearance.Original
			|| !Appearance.Valid( expectedTint ) ) return;

		var admission = sessions[caller.Id];
		var pawn = FindLivePlayer( caller );
		var data = pawn.IsValid() ? pawn.PlayerData : null;
		if ( data is null || !CurrentAppearanceOwner( caller, admission, pawn, data ) ) return;

		var initialTint = data.ClothingPreset;
		var profile = Accounts.Get( caller.Id );
		if ( request != Guid.Empty && (admitting || profile is null || expectedWorn is not int wornPreset
			|| !Appearance.Valid( wornPreset )) ) return;

		bool CheckPreview( bool approved )
		{
			if ( Current != this || !CurrentAppearanceOwner( caller, admission, pawn, data )
				|| !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) ) return false;
			var observed = data.ClothingPreset;
			bool SamePreviewOwner() => CurrentRecipient() && data.ClothingPreset == observed;
			if ( expectedWorn is int worn && (initialTint != worn || observed != worn) )
			{
				ReplyIfCurrent( caller, french ? "Votre tenue a changé. Vérifiez à nouveau l’aperçu de l’uniforme."
					: "Your outfit changed. Preview the uniform again.", SamePreviewOwner );
				return false;
			}
			if ( approved ) return true;
			ReplyIfCurrent( caller, french ? "Uniforme indisponible ou modifié. Vérifiez à nouveau la suggestion."
				: "Uniform unavailable or changed. Check the suggestion again.", SamePreviewOwner );
			return false;
		}

		var accepted = false;
		void ApplyReviewed( string job, int tint, Func<bool> stillApproved )
		{
			if ( !CheckPreview( job == expectedJob && tint == expectedTint ) ) return;
			// The final approval lookup may itself run policy callbacks. Check the wardrobe afterwards.
			bool StillReviewed() => CheckPreview( stillApproved() );
			accepted = ApplyAppearanceCore( caller, pawn, tint, french, expectedWorn.HasValue ? StillReviewed : stillApproved );
		}

		ReadJobBriefCore( caller, null, french, Guid.Empty, currentUniform: true, applyUniform: ApplyReviewed );
		bool CurrentRecipient() => Current == this && !admitting && CurrentAppearanceOwner( caller, admission, pawn, data )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) );
		if ( request == Guid.Empty || !CurrentRecipient() ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentRecipient() ) return;
			ReceiveReviewedUniformResult( caller.Id, request, accepted && data.ClothingPreset == expectedTint );
		}
	}

	private void ReplyCurrentUniform( Connection caller, object admission, string jobId, int suggested, bool french, Func<bool> currentSuggestion )
	{
		bool CurrentCaller() => Current == this && ProfileReady( caller ) && caller.IsActive
			&& ReferenceEquals( sessions[caller.Id], admission ) && ReferenceEquals( Connection.Find( caller.Id ), caller )
			&& Connection.All.Contains( caller );

		if ( !CurrentCaller() ) return;
		var profile = Accounts.Get( caller.Id );
		var pawn = FindLivePlayer( caller );
		var data = pawn.IsValid() ? pawn.PlayerData : null;
		var worn = data?.ClothingPreset;
		var hasSuggestion = suggested != Appearance.Original && Appearance.Valid( suggested );
		var settings = RpConfig.Current;
		var lightOnly = false;
		var basePaletteOnly = false;
		var enabled = hasSuggestion && AppearanceChangesEnabled( out lightOnly, out basePaletteOnly, out settings );
		if ( !CurrentCaller() ) return;

		// A missing suggestion can follow a job change. Bind even that reply to the role observed now.
		var hasRole = DarkRPNext.Api.Rp.Jobs.TryGetCurrent( caller, out var role );
		if ( !CurrentCaller() || !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) ) return;
		var owned = data is not null && CurrentAppearanceOwner( caller, admission, pawn, data );
		bool StillCurrent()
		{
			if ( !CurrentCaller() ) return false;
			var found = DarkRPNext.Api.Rp.Jobs.TryGetCurrent( caller, out var current );
			if ( hasSuggestion && !currentSuggestion() ) return false;
			return CurrentCaller() && found == hasRole && (!found || current == role)
				&& ReferenceEquals( profile, Accounts.Get( caller.Id ) ) && ReferenceEquals( settings, RpConfig.Current )
				&& ReferenceEquals( pawn, FindLivePlayer( caller ) )
				&& ReferenceEquals( data, pawn.IsValid() ? pawn.PlayerData : null )
				&& owned == (data is not null && CurrentAppearanceOwner( caller, admission, pawn, data ))
				&& data?.ClothingPreset == worn;
		}

		string message;
		if ( !hasSuggestion || !hasRole || role != jobId || !owned || worn is not int preset || !Appearance.Valid( preset ) )
			message = french ? "Uniforme indisponible." : "Uniform unavailable.";
		else if ( preset == suggested )
			message = french ? "Votre teinte correspond à l’uniforme suggéré." : "Your tint matches the suggested uniform.";
		else if ( !AppearancePermitted( suggested, enabled, lightOnly, basePaletteOnly, settings ) )
			message = french ? "La teinte suggérée est actuellement indisponible." : "The suggested tint is currently unavailable.";
		else
		{
			var currentTint = AppearanceTintName( preset, french );
			var suggestedTint = AppearanceTintName( suggested, french );
			message = french
				? $"Teinte actuelle : {currentTint} (#{preset}) | Teinte suggérée : {suggestedTint} (#{suggested}). Pour correspondre à l’uniforme suggéré, changez de teinte manuellement."
				: $"Current tint: {currentTint} (#{preset}) | Suggested tint: {suggestedTint} (#{suggested}). Change your tint manually to match the suggested uniform.";
		}
		ReplyIfCurrent( caller, message, StillCurrent );
	}

	private void ShowMyCharacterCard( Connection caller, bool french, Guid request = default )
	{
		if ( Current != this || Game.IsOnMenu || Scene.IsEditor || !BeginCharacterNameRequest( caller, out _ ) ) return;
		var session = sessions[caller.Id];
		var settings = RpConfig.Current;
		var profile = Accounts.Get( caller.Id );
		bool CurrentCard() => Current == this && ProfileReady( caller ) && caller.IsActive
			&& ReferenceEquals( sessions[caller.Id], session ) && ReferenceEquals( Connection.Find( caller.Id ), caller )
			&& Connection.All.Contains( caller ) && ReferenceEquals( profile, Accounts.Get( caller.Id ) )
			&& ReferenceEquals( settings, RpConfig.Current );

		var snapshotPawn = FindLivePlayer( caller );
		var snapshotData = snapshotPawn?.PlayerData;
		var hasJob = DarkRPNext.Api.Rp.Jobs.TryGetCurrent( caller, out var job );
		bool SamePlayer() => CurrentCard() && ReferenceEquals( snapshotPawn, FindLivePlayer( caller ) )
			&& ReferenceEquals( snapshotData, snapshotPawn?.PlayerData );
		if ( !SamePlayer() ) return;

		int CurrentTint() => settings.Enabled( "Appearance" ) && snapshotData is not null && snapshotPawn.IsValid()
			&& CurrentAppearanceOwner( caller, session, snapshotPawn, snapshotData )
			&& Appearance.Valid( snapshotData.ClothingPreset ) ? snapshotData.ClothingPreset : -1;
		var applied = CurrentTint();
		var showName = characterNamePolicy.Enabled;
		var rpName = showName ? characterNames.Get( caller.Id ) : null;
		bool StillCurrent()
		{
			if ( !SamePlayer() ) return false;
			var stillHasJob = DarkRPNext.Api.Rp.Jobs.TryGetCurrent( caller, out var confirmedJob );
			return SamePlayer() && stillHasJob == hasJob && (!hasJob || job == confirmedJob)
				&& applied == CurrentTint() && showName == characterNamePolicy.Enabled
				&& (!showName || rpName == characterNames.Get( caller.Id ));
		}

		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !StillCurrent() ) return;
				ReceiveCharacterSnapshot( caller.Id, request, rpName ?? "", hasJob ? job : "", applied );
			}
			return;
		}

		var rows = new List<string>( 3 );
		if ( showName )
		{
			var name = rpName ?? (french ? "Sans nom" : "Unnamed");
			rows.Add( french ? $"Nom RP : {name}" : $"RP name: {name}" );
		}
		if ( hasJob ) rows.Add( french ? $"Métier : {job}" : $"Job: {job}" );

		if ( applied >= 0 )
		{
			var preset = applied;
			var tint = AppearanceTintName( preset, french );
			if ( preset != Appearance.Original && !AppearancePermitted( preset, true,
				!settings.Enabled( "FullStrengthTints" ), !settings.Enabled( "ExtendedTints" ), settings ) )
			{
				tint += french ? " — Cette teinte n’est plus disponible. Vous pouvez rétablir la teinte d’origine."
					: " — This tint is no longer available. You can restore the original tint.";
			}
			rows.Add( french ? $"Teinte des vêtements : {tint}" : $"Clothing tint: {tint}" );
		}

		if ( !CurrentCard() ) return;
		Func<bool> approved = null;
		string uniform = null;
		if ( hasJob && applied >= 0 && settings.Enabled( "Jobs" ) && !admitting )
		{
			ResolveJobBrief( caller, session, job, french, Guid.Empty, true, (role, suggested, current) =>
			{
				if ( role != job || suggested == Appearance.Original || !Appearance.Valid( suggested ) ) return;
				var label = AppearanceTintName( suggested, french );
				string status;
				if ( applied == suggested )
					status = french ? "porté" : "worn";
				else if ( AppearancePermitted( suggested, true, !settings.Enabled( "FullStrengthTints" ),
					!settings.Enabled( "ExtendedTints" ), settings ) )
					status = french ? "non porté, disponible" : "not worn, available";
				else
					status = french ? "non porté, indisponible" : "not worn, unavailable";
				uniform = french ? $"Uniforme suggéré : {label} ({status})" : $"Suggested uniform: {label} ({status})";
				approved = current;
			}, characterCard: true );
		}

		if ( !CurrentCard() ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !StillCurrent() ) return;
			if ( approved is not null )
			{
				var include = approved();
				if ( !SamePlayer() || CurrentTint() != applied || showName != characterNamePolicy.Enabled
					|| (showName && rpName != characterNames.Get( caller.Id )) ) return;
				if ( include ) rows.Add( uniform );
			}
			var message = rows.Count > 0 ? string.Join( "\n", rows )
				: (french ? "Fiche de personnage indisponible." : "Character card unavailable.");
			ReceiveMyCharacterCard( caller.Id, message );
		}
	}

	private static string AppearanceTintName( int preset, bool french )
	{
		var tint = Appearance.Hue( preset ) switch
		{
			1 => french ? "bleu ciel" : "sky blue",
			2 => french ? "vert sauge" : "sage",
			3 => french ? "terre cuite" : "terracotta",
			8 => french ? "prune" : "plum",
			9 => french ? "ambre" : "amber",
			10 => "rose",
			_ => french ? "d’origine" : "original"
		};
		if ( Appearance.Light( preset ) ) tint += french ? " (légère)" : " (light)";
		return tint;
	}

	private static bool ExtendedAppearanceTint( int preset ) => Appearance.Hue( preset ) is 8 or 9 or 10;

	private void ShowAppearanceStatus( Connection caller, bool french, int selected = Appearance.Original, Guid request = default, bool optionsOnly = false, int? secondTint = null, bool paletteStatus = false )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Scene.IsEditor
			|| !ProfileReady( caller ) || !caller.IsActive || caller.Id == Guid.Empty ) return;

		var session = sessions[caller.Id];
		var readTime = Time.NowDouble;
		ref var nextRead = ref ( paletteStatus && request != Guid.Empty
			? ref session.NextPaletteStatusRead : ref session.NextRequest );
		if ( !double.IsFinite( readTime ) || readTime < nextRead ) return;
		nextRead = readTime + 0.25;

		var pawn = FindLivePlayer( caller );
		if ( !pawn.IsValid() ) return;
		var data = pawn.PlayerData;
		if ( !CurrentAppearanceOwner( caller, session, pawn, data ) ) return;
		var profile = Accounts.Get( caller.Id );
		var preset = data.ClothingPreset;
		var deadline = session.NextAppearance;
		if ( !optionsOnly && (!Appearance.Valid( preset ) || !double.IsFinite( deadline )) ) return;

		var enabled = AppearanceChangesEnabled( out var lightOnly, out var basePaletteOnly, out var settings );
		bool StillCurrent() => Current == this && !admitting && CurrentAppearanceOwner( caller, session, pawn, data )
			&& profile is not null && ReferenceEquals( profile, Accounts.Get( caller.Id ) )
			&& ReferenceEquals( settings, RpConfig.Current ) && data.ClothingPreset == preset
			&& session.NextAppearance == deadline;
		if ( !StillCurrent() ) return;
		bool Permitted( int id ) => AppearancePermitted( id, enabled, lightOnly, basePaletteOnly, settings );
		if ( optionsOnly || paletteStatus )
		{
			if ( request == Guid.Empty ) return;
			var mask = 1 << Appearance.Original;
			foreach ( var hue in Appearance.Hues )
			{
				if ( Permitted( hue ) ) mask |= 1 << hue;
				var light = Appearance.WithStrength( hue, true );
				if ( Permitted( light ) ) mask |= 1 << light;
			}
			var sampledAt = paletteStatus ? RealTime.NowDouble : 0d;
			if ( !double.IsFinite( sampledAt ) || sampledAt < 0 ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !StillCurrent() ) return;
				if ( paletteStatus )
				{
					var delivery = RealTime.NowDouble;
					if ( !double.IsFinite( delivery ) || delivery < sampledAt ) return;
					ReceiveTintPaletteStatus( caller.Id, request, mask, AppearanceWaitMilliseconds( deadline, delivery ) );
				}
				else ReceiveTintOptions( caller.Id, request, mask );
			}
			return;
		}

		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) ) return;
		if ( secondTint is int other && (request == Guid.Empty || !ValidFavoritePair( selected, other )) ) return;
		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !StillCurrent() ) return;
				var deliveryTime = RealTime.NowDouble;
				if ( !double.IsFinite( deliveryTime ) || deliveryTime < now ) return;
				var remaining = selected == Appearance.Original ? 0 : AppearanceWaitMilliseconds( deadline, deliveryTime );
				var permitted = Permitted( selected );
				if ( secondTint is int second )
				{
					var allowedMask = (permitted ? 1 : 0) | (Permitted( second ) ? 2 : 0);
					ReceiveTintPairReadiness( caller.Id, request, selected, second, allowedMask, remaining );
				}
				else ReceiveTintReadiness( caller.Id, request, selected, permitted, remaining );
			}
			return;
		}

		string RenderStatus()
		{
			var sample = RealTime.NowDouble;
			if ( now < 0 || !double.IsFinite( sample ) || sample < now ) return null;
			var wait = AppearanceWaitMilliseconds( deadline, sample );
			var tint = AppearanceTintName( preset, french );
			var state = !enabled ? (french ? "désactivé" : "disabled")
				: wait > 0 ? (french ? $"attendre {wait} ms" : $"wait {wait} ms")
				: (french ? "disponible" : "available");
			if ( basePaletteOnly ) state += $" | {BasePaletteHint( french )}";
			if ( lightOnly ) state += $" | {LightTintHint( french )}";
			return french
				? $"Teinte actuelle : {tint} | Changement : {state} | {AppearanceRestoreHint( french )}"
				: $"Current tint: {tint} | Changes: {state} | {AppearanceRestoreHint( french )}";
		}
		ReplyDeferredIfCurrent( caller, RenderStatus, StillCurrent );
	}

	internal void ApplyAppearance( Connection caller, Player pawn, int preset ) =>
		ApplyAppearance( caller, pawn, preset, false );

	internal void ApplyAppearance( Connection caller, Player pawn, int preset, bool french ) =>
		ApplyAppearanceCore( caller, pawn, preset, french, null );

	internal void ApplyReviewedAppearance( Connection caller, Player pawn, int preset, int expectedWorn, bool french )
	{
		if ( !Appearance.Valid( expectedWorn ) ) return;
		ApplyAppearanceCore( caller, pawn, preset, french, null, expectedWorn );
	}

	internal void ApplyReviewedAppearance( Connection caller, Player pawn, int preset, int expectedWorn, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || admitting || caller is null || !ProfileReady( caller ) || !pawn.IsValid()
			|| !Appearance.Valid( preset ) || !Appearance.Valid( expectedWorn ) ) return;
		var admission = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		var data = pawn.PlayerData;
		bool CurrentOwner() => Current == this && !admitting && profile is not null && data is not null
			&& CurrentAppearanceOwner( caller, admission, pawn, data ) && ReferenceEquals( profile, Accounts.Get( caller.Id ) );

		if ( !CurrentOwner() ) return;
		var refusal = DrnAppearanceRefusal.None;
		var waitMs = 0;
		var accepted = ApplyAppearanceCore( caller, pawn, preset, french, null, expectedWorn, ( code, wait ) => (refusal, waitMs) = (code, wait) );
		if ( !CurrentOwner() ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentOwner() ) return;
			var applied = accepted && data.ClothingPreset == preset;
			// The reason first, so the card can show it with the refused result (same request).
			if ( !applied ) ReceiveReviewedAppearanceRefusal( caller.Id, request,
				(int)(refusal == DrnAppearanceRefusal.None ? DrnAppearanceRefusal.Unavailable : refusal), Math.Max( 0, waitMs ) );
			ReceiveReviewedAppearanceResult( caller.Id, request, applied );
		}
	}

	// refused: why a change was not applied (the reviewed request turns it into ReviewedAppearanceRefusal).
	private bool ApplyAppearanceCore( Connection caller, Player pawn, int preset, bool french, Func<bool> stillApproved,
		int? expectedWorn = null, Action<DrnAppearanceRefusal, int> refused = null )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !Appearance.Valid( preset ) || !ProfileReady( caller ) || Scene.IsEditor
			|| !caller.IsActive || caller.Id == Guid.Empty || !pawn.IsValid() ) return false;

		var session = sessions[caller.Id];
		var data = pawn.PlayerData;
		var profile = Accounts.Get( caller.Id );
		bool CurrentOwner() => CurrentAppearanceOwner( caller, session, pawn, data )
			&& (!expectedWorn.HasValue || (Current == this && !admitting && profile is not null
				&& ReferenceEquals( profile, Accounts.Get( caller.Id ) )));

		bool CurrentTint( int worn ) => Current == this && !admitting && CurrentOwner()
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) ) && data.ClothingPreset == worn;

		bool MatchesReview()
		{
			if ( !expectedWorn.HasValue || data.ClothingPreset == expectedWorn.Value ) return true;
			var observed = data.ClothingPreset;
			refused?.Invoke( DrnAppearanceRefusal.OutfitChanged, 0 );
			ReplyIfCurrent( caller, french ? "Votre tenue a changé. Vérifiez à nouveau la teinte portée."
				: "Your outfit changed. Check your current tint again.", () => CurrentOwner() && data.ClothingPreset == observed );
			return false;
		}

		if ( !CurrentOwner() ) return false;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) ) return false;
		if ( !MatchesReview() ) return false;
		// A job that requires its uniform refuses every other tint while the player holds it (GameManager.JobUniform.Server.cs).
		if ( RequiredUniform( caller ) is int uniform && preset != uniform )
		{
			var worn = data.ClothingPreset;
			refused?.Invoke( DrnAppearanceRefusal.UniformRequired, 0 );
			ReplyIfCurrent( caller, french ? "Votre métier exige son uniforme." : "Your job requires its uniform.", () => CurrentTint( worn ) );
			return false;
		}
		var previous = data.ClothingPreset;
		if ( previous == preset )
		{
			refused?.Invoke( DrnAppearanceRefusal.Unchanged, 0 );
			ReplyIfCurrent( caller, french ? "Teinte inchangée." : "Clothing tint unchanged.", () => CurrentTint( previous ) );
			return false;
		}

		// Restoring the original clothing remains available during cooldown and when customization is off.
		if ( preset != Appearance.Original )
		{
			var deadline = session.NextAppearance;
			var enabled = AppearanceChangesEnabled( out var lightOnly, out var basePaletteOnly, out var settings );
			if ( stillApproved is not null && !stillApproved() ) return false;
			now = RealTime.NowDouble;
			if ( !double.IsFinite( now ) || !CurrentOwner() || !MatchesReview() || data.ClothingPreset != previous
				|| !ReferenceEquals( settings, RpConfig.Current ) || session.NextAppearance != deadline || !double.IsFinite( deadline ) ) return false;
			bool CurrentRefusal() => CurrentTint( previous ) && ReferenceEquals( settings, RpConfig.Current );
			if ( !enabled )
			{
				var disabled = french ? "Personnalisation désactivée." : "Appearance changes are disabled.";
				refused?.Invoke( DrnAppearanceRefusal.Disabled, 0 );
				ReplyIfCurrent( caller, $"{disabled} {AppearanceRestoreHint( french )}", CurrentRefusal );
				return false;
			}

			if ( basePaletteOnly && ExtendedAppearanceTint( preset ) )
			{
				refused?.Invoke( DrnAppearanceRefusal.BasePaletteOnly, 0 );
				ReplyIfCurrent( caller, $"{BasePaletteHint( french )} {AppearanceRestoreHint( french )}", CurrentRefusal );
				return false;
			}

			if ( lightOnly && !Appearance.Light( preset ) )
			{
				refused?.Invoke( DrnAppearanceRefusal.LightOnly, 0 );
				ReplyIfCurrent( caller, $"{LightTintHint( french )} {AppearanceRestoreHint( french )}", CurrentRefusal );
				return false;
			}

			if ( !settings.AllowsClothingHue( preset ) )
			{
				var refusal = french ? "Cette couleur de vêtement est désactivée." : "This clothing color is disabled.";
				refused?.Invoke( DrnAppearanceRefusal.ColourOff, 0 );
				ReplyIfCurrent( caller, $"{refusal} {AppearanceRestoreHint( french )}", CurrentRefusal );
				return false;
			}

			if ( now < deadline )
			{
				var wait = AppearanceWaitMilliseconds( deadline, now );
				var feedback = french
					? $"Patientez avant de changer de teinte. Délai restant : {wait} ms."
					: $"Wait before changing your clothing tint again. Remaining wait: {wait} ms.";
				bool CurrentWait()
				{
					if ( !CurrentRefusal() || session.NextAppearance != deadline ) return false;
					var sample = RealTime.NowDouble;
					return double.IsFinite( sample ) && sample >= now && sample < deadline
						&& AppearanceWaitMilliseconds( deadline, sample ) == wait;
				}
				refused?.Invoke( DrnAppearanceRefusal.Cooldown, wait );
				ReplyIfCurrent( caller, $"{feedback} {AppearanceRestoreHint( french )}", CurrentWait );
				return false;
			}
		}

		// Restoring the original needs no loaded settings. Use the historical default in that case.
		var cooldown = RpConfig.Current?.AppearanceCooldownMilliseconds ?? 500;
		if ( expectedWorn.HasValue && (!CurrentOwner() || !MatchesReview()) ) return false;
		session.NextAppearance = now + cooldown / 1000d;
		data.ClothingPreset = preset;
		if ( !CurrentOwner() || data.ClothingPreset != preset ) return false;
		ReplyIfCurrent( caller, preset == Appearance.Original
			? (french ? "Teinte d’origine rétablie." : "Original clothing tint restored.")
			: (french ? "Teinte appliquée." : "Clothing tint applied."), () => CurrentTint( preset ) );
		return true;
	}
}
#endif
