using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal double NextUniformTintRead;
	}

	private void SendJobChoices( Connection caller, int page, Guid request, bool french, bool openOnly = false )
	{
		const int size = 3;
		if ( page is < 1 or > 9999 || request == Guid.Empty || !Application.IsDedicatedServer || !Networking.IsHost
			|| admitting || !ProfileReady( caller ) || !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		var profile = Accounts.Get( caller.Id );
		bool CurrentReader() => Current == this && !admitting && ProfileReady( caller ) && caller.IsActive
			&& ReferenceEquals( session, sessions[caller.Id] ) && ReferenceEquals( Connection.Find( caller.Id ), caller )
			&& Connection.All.Contains( caller ) && ReferenceEquals( profile, Accounts.Get( caller.Id ) );

		void Answer( string payload = "", Func<bool> currentPage = null )
		{
			if ( !CurrentReader() ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentReader() || (currentPage is not null && (!currentPage() || !CurrentReader())) ) return;
				ReceiveJobChoices( caller.Id, request, page, payload );
			}
		}

		if ( !RpConfig.EnsureLoaded() || !CurrentReader() )
		{
			Answer();
			return;
		}
		var settings = RpConfig.Current;
		var startup = JobCatalogStartup.For( Scene );
		var catalog = AddonJobCatalog.Current;
		if ( !settings.Enabled( "Characters" ) || !settings.Enabled( "Jobs" ) || startup?.ActiveJobIds() is not { } approved )
		{
			Answer();
			return;
		}

		var seats = openOnly ? CountOpenJobOccupants() : null;
		var skip = (page - 1) * size;
		var selected = new List<(string Id, string Name, object Approval)>( size );
		foreach ( var job in catalog )
		{
			if ( job.Id is "drn.citizen" or "drn.courier" || !approved.Contains( job.Id ) ) continue;
			if ( openOnly && !startup.Lookup( job.Id ).HasRoom( seats.GetValueOrDefault( job.Id ) ) ) continue;
			if ( skip-- > 0 ) continue;
			if ( JobCatalogStartup.ApprovalIdentity( Scene, job.Id ) is not { } approval )
			{
				Answer();
				return;
			}
			selected.Add( (job.Id, job.DisplayName, approval) );
			if ( selected.Count == size ) break;
		}
		if ( selected.Count == 0 )
		{
			Answer();
			return;
		}

		var briefs = new JobBriefConfig();
		var loaded = briefs.TryReload( approved, out _ );
		if ( !CurrentReader() ) return;
		bool CurrentPage()
		{
			// Approval and occupancy changes before this page can shift its rows.
			if ( !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( startup, JobCatalogStartup.For( Scene ) )
				|| !ReferenceEquals( catalog, AddonJobCatalog.Current ) || startup.ActiveJobIds() is not { } current
				|| !approved.SetEquals( current ) ) return false;

			if ( openOnly )
			{
				var after = CountOpenJobOccupants();
				if ( seats.Count != after.Count || seats.Any( pair => after.GetValueOrDefault( pair.Key ) != pair.Value ) )
					return false;
			}

			return selected.All( row => ReferenceEquals( row.Approval, JobCatalogStartup.ApprovalIdentity( Scene, row.Id ) ) );
		}
		if ( !CurrentPage() )
		{
			Answer();
			return;
		}

		var rows = new List<string>( size );
		foreach ( var row in selected )
		{
			var label = loaded ? briefs.GetPickerLabel( row.Id, french ) ?? row.Name : row.Name;
			rows.Add( $"{row.Id}\t{label}" );
		}
		Answer( string.Join( "\n", rows ), CurrentPage );
	}

	private void ShowJobBrief( Connection caller, string id, bool french ) =>
		ReadJobBriefCore( caller, id, french, Guid.Empty );

	private static AppearancePreset? AllowedUniformTint( RpSettings settings, int? tint )
	{
		if ( !settings.Enabled( "Characters" ) || !settings.Enabled( "Jobs" ) || !settings.Enabled( "Appearance" )
			|| tint is not int id || !settings.AllowsClothingHue( id ) || !AppearancePresets.TryGet( id, out var candidate )
			|| (candidate.Intensity != 0.5f && !settings.Enabled( "FullStrengthTints" )) ) return null;
		return candidate.Hue switch
		{
			"sky_blue" or "sage" or "terracotta" => candidate,
			"plum" or "amber" or "rose" when settings.Enabled( "ExtendedTints" ) => candidate,
			_ => null
		};
	}

	private void ReadJobBriefCore( Connection caller, string id, bool french, Guid request, bool currentUniform = false,
		Action<string, int, Func<bool>> applyUniform = null )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( caller )
			|| !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;

		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		ref var nextRead = ref ( currentUniform && applyUniform is null && request != Guid.Empty
			? ref session.NextUniformTintRead : ref session.NextRequest );
		if ( !double.IsFinite( now ) || now < nextRead ) return;
		nextRead = now + 0.25;
		ResolveJobBrief( caller, session, id, french, request, currentUniform, applyUniform );
	}

	// Both the brief and character card have already charged the session request throttle.
	private void ResolveJobBrief( Connection caller, Session session, string id, bool french, Guid request,
		bool currentUniform, Action<string, int, Func<bool>> onUniform, bool characterCard = false )
	{
		var profile = Accounts.Get( caller.Id );
		bool CurrentReader() => Current == this && !admitting && ProfileReady( caller )
			&& sessions[caller.Id] == session && caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) );

		// Only the private card compares a configured tint that can no longer be selected.
		AppearancePreset? UniformTint( RpSettings policy, int? configured )
		{
			if ( characterCard && currentUniform && onUniform is not null && request == Guid.Empty
				&& policy.Enabled( "Appearance" ) && configured is int tint && tint != 0
				&& AppearancePresets.TryGet( tint, out var candidate ) ) return candidate;
			return AllowedUniformTint( policy, configured );
		}

		void AnswerTint( int preset = 0, RpSettings source = null, Func<bool> approved = null )
		{
			if ( !CurrentReader() ) return;
			if ( currentUniform && preset != 0 && (!Rp.Jobs.TryGetCurrent( caller, out var role ) || role != id) )
				preset = 0;
			// A role lookup can load policy. Never deliver a suggestion from a retired snapshot.
			if ( preset != 0 && !ReferenceEquals( source, RpConfig.Current ) ) preset = 0;
			if ( !CurrentReader() || !Connection.All.Contains( caller ) ) return;
			if ( currentUniform )
			{
				if ( onUniform is not null )
				{
					bool StillApproved() => CurrentReader() && Rp.Jobs.TryGetCurrent( caller, out var current ) && current == id
						&& ReferenceEquals( source, RpConfig.Current ) && approved?.Invoke() == true && CurrentReader();
					if ( preset != 0 && approved?.Invoke() != true ) preset = 0;
					onUniform( id, preset, StillApproved );
					return;
				}
			}

			bool CurrentAnswer()
			{
				if ( !CurrentReader() || !Connection.All.Contains( caller ) ) return false;
				if ( preset == 0 ) return true;
				if ( source is null || !ReferenceEquals( source, RpConfig.Current ) ) return false;
				if ( (currentUniform || id is "drn.citizen" or "drn.courier")
					&& (!Rp.Jobs.TryGetCurrent( caller, out var activeJob ) || activeJob != id) ) return false;
				return ReferenceEquals( source, RpConfig.Current ) && approved?.Invoke() == true
					&& ReferenceEquals( source, RpConfig.Current ) && CurrentReader() && Connection.All.Contains( caller );
			}

			if ( request == Guid.Empty )
			{
				if ( currentUniform ) ReplyCurrentUniform( caller, session, id, preset, french, CurrentAnswer );
				return;
			}
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentAnswer() ) return;
				if ( currentUniform ) ReceiveCurrentUniformTint( caller.Id, request, preset );
				else ReceiveSuggestedTint( caller.Id, request, id, preset );
			}
		}

		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) )
		{
			AnswerTint();
			return;
		}
		if ( !CurrentReader() ) return;
		var settings = RpConfig.Current;
		if ( !settings.Enabled( "Jobs" ) )
		{
			if ( currentUniform || request != Guid.Empty ) AnswerTint();
			else Reply( caller, french ? "Les métiers sont désactivés." : "Jobs are disabled." );
			return;
		}

		if ( currentUniform && !Rp.Jobs.TryGetCurrent( caller, out id ) )
		{
			AnswerTint();
			return;
		}

		if ( (currentUniform || request != Guid.Empty) && (id is "drn.citizen" or "drn.courier") )
		{
			// Citizen does not normally load the built-in policy. Its optional tint still requires a valid snapshot.
			if ( !CurrentReader() ) return;
			if ( !builtinJobsAttempted ) LoadBuiltinJobs();
			if ( !CurrentReader() ) return;
			var policy = builtinJobs.Current;
			if ( !builtinJobsReady || !ReferenceEquals( settings, RpConfig.Current )
				|| !Rp.Jobs.TryGetCurrent( caller, out var active ) || active != id
				|| !ReferenceEquals( policy, builtinJobs.Current ) )
			{
				AnswerTint();
				return;
			}
			var configured = id == "drn.citizen" ? policy.CitizenTint : policy.CourierTint;
			AnswerTint( UniformTint( settings, configured )?.Id ?? 0, settings,
				() => builtinJobsReady && ReferenceEquals( policy, builtinJobs.Current ) );
			return;
		}

		if ( id is null || id.Length > 65 || !Rp.Server.TryGetApprovedJob( Scene, id, out var job, out var limit ) )
		{
			if ( currentUniform || request != Guid.Empty ) AnswerTint();
			else Reply( caller, french ? "Métier indisponible." : "Job unavailable." );
			return;
		}

		var startup = JobCatalogStartup.For( Scene );
		var approval = JobCatalogStartup.ApprovalIdentity( Scene, id );
		if ( approval is null || startup?.ActiveJobIds() is not { } approvedIds )
		{
			AnswerTint();
			return;
		}
		var catalog = AddonJobCatalog.Current;
		var briefs = new JobBriefConfig();
		var loaded = briefs.TryReload( approvedIds, out _ );
		if ( !CurrentReader() ) return;
		bool ApprovedJob() => ReferenceEquals( startup, JobCatalogStartup.For( Scene ) )
			&& ReferenceEquals( catalog, AddonJobCatalog.Current )
			&& ReferenceEquals( approval, JobCatalogStartup.ApprovalIdentity( Scene, id ) );
		if ( !ReferenceEquals( settings, RpConfig.Current ) || !ApprovedJob() )
		{
			AnswerTint();
			return;
		}

		var text = loaded ? briefs.Get( id, french ) : null;
		var suggestion = text is null ? null : UniformTint( settings, briefs.GetSuggestedTint( id ) );

		if ( currentUniform || request != Guid.Empty )
		{
			AnswerTint( suggestion?.Id ?? 0, settings, ApprovedJob );
			return;
		}

		var summary = $"{job.DisplayName} ({Occupancy( id )}/{limit})";
		if ( text is not null ) summary += $" — {text}";
		if ( suggestion is { } preset )
		{
			var light = preset.Intensity == 0.5f;
			summary += french
				? $"\nTeinte facultative de l’uniforme : {preset.Hue} ({(light ? "légère" : "pleine intensité")})"
				: $"\nOptional uniform tint: {preset.Hue} ({(light ? "light" : "full")})";
		}
		if ( JobRejoinNotice( profile.Account, id, french ) is { } notice ) summary += $"\n{notice}";
		Reply( caller, summary );
	}
}
