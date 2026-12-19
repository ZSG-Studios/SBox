using DarkRPNext;

public sealed partial class GameManager
{
	private readonly List<LawTemplate> activeLaws = new();
	private readonly LawConfig lawLimits = new();
	// City event and HUD banner for a staff enactment or repeal (Government.Server.cs); compiles away where not implemented.
	partial void LawChanged( string title, string body );
	private double? lastEnactment;

	internal LawTemplate[] SnapshotLaws() => RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Law" )
		&& RpConfig.Current.Enabled( "Characters" ) ? activeLaws.ToArray() : [];

	private static bool IsLawHost( Connection caller ) => Application.IsDedicatedServer && Networking.IsHost
		&& caller?.IsHost == true && !Game.IsOnMenu && Current != null;

	private static bool TryApprovedLawTemplates( out IEnumerable<LawTemplate> approved, out string error )
	{
		approved = null;
		var approvals = new LawTemplateApprovals();
		if ( !LawTemplateCatalog.TryDiscover( out var templates, out error )
			|| !approvals.TryReload( templates.Select( law => (law.Id, law.SuggestedText) ), out error ) ) return false;
		// Discovery supplies ordinal ID order. Filter only after validating the entire approval file.
		approved = templates.Where( law => approvals.IsAllowed( law.Id, law.SuggestedText ) );
		return true;
	}

	[ConCmd( "rp_law_templates", ConVarFlags.Server | ConVarFlags.Admin, Help = "List approved law IDs in order. Usage: rp_law_templates [page]. Check eligibility with rp_law_check <id>." )]
	public static void ListLawTemplates( Connection caller, int page = 1 )
	{
		if ( !IsLawHost( caller ) ) return;
		var manager = Current;
		if ( !manager.OwnsActiveScene() ) return;
		if ( RpConfig.Current is not { } settings || !settings.Enabled( "Characters" ) || !settings.Enabled( "Law" ) )
		{
			Log.Warning( "Law templates unavailable. Check active Characters and Law settings." );
			return;
		}
		var scene = manager.Scene;
		var valid = TryApprovedLawTemplates( out var approved, out _ );
		if ( !IsLawHost( caller ) || !manager.OwnsActiveScene() || manager.Scene != scene
			|| !ReferenceEquals( settings, RpConfig.Current ) ) return;
		if ( !valid )
		{
			Log.Warning( "Law templates unavailable. Check mounted templates and exact wording approvals." );
			return;
		}

		const int size = 8;
		var rows = approved.ToArray();
		var pages = Math.Max( 1, (rows.Length + size - 1) / size );
		if ( page < 1 || page > pages )
		{
			Log.Warning( $"Choose a law template page from 1 to {pages}." );
			return;
		}
		if ( rows.Length == 0 )
		{
			Log.Info( "No approved law templates." );
			return;
		}
		Log.Info( $"Approved law templates · {rows.Length} total · Page {page}/{pages} · Check eligibility with rp_law_check <id>." );
		foreach ( var row in rows.Skip( (page - 1) * size ).Take( size ) )
		{
			var enacted = manager.activeLaws.FirstOrDefault( law => law.Id == row.Id );
			var status = enacted is null ? "Not enacted"
				: enacted.SuggestedText == row.SuggestedText ? "Enacted" : "Enacted with different wording";
			Log.Info( $"{row.Id} · {status}" );
		}
	}

	[ConCmd( "rp_law_enact", ConVarFlags.Server | ConVarFlags.Admin, Help = "Enact one approved law by exact template ID for this scene." )]
	public static void EnactLaw( Connection caller, string id ) => EvaluateLaw( caller, id, enact: true );

	[ConCmd( "rp_law_check", ConVarFlags.Server | ConVarFlags.Admin, Help = "Check current eligibility without enacting or announcing a law. Usage: rp_law_check <id>." )]
	public static void CheckLaw( Connection caller, string id ) => EvaluateLaw( caller, id, enact: false );

	private static void EvaluateLaw( Connection caller, string id, bool enact )
	{
		if ( !IsLawHost( caller ) ) return;
		var manager = Current;
		if ( enact && !RpConfig.EnsureLoaded() ) return;
		if ( RpConfig.Current is not { } settings || !settings.Enabled( "Characters" ) || !settings.Enabled( "Law" ) )
		{
			if ( !enact ) Log.Warning( "Law check unavailable. Check active Characters and Law settings." );
			return;
		}
		if ( manager.OwnsActiveScene() && IsLawHost( caller ) )
			manager.EvaluateLawCandidate( caller, id, enact, settings );
	}

	private void EvaluateLawCandidate( Connection caller, string id, bool enact, RpSettings settings )
	{
		var scene = Scene;
		var config = enact ? lawLimits : lawLimits.ForPreview();
		if ( !config.TryReload( out var error ) || !TryApprovedLawTemplates( out var templates, out error ) )
		{
			Log.Warning( $"Law unavailable. {error}" );
			return;
		}
		var law = templates.FirstOrDefault( item => item.Id == id );
		var limits = config.Current;
		if ( !IsLawHost( caller ) || Scene != scene || !OwnsActiveScene() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		if ( law is null || !limits.IsValidText( law.SuggestedText ) )
		{
			Log.Warning( "Law missing, unapproved or outside the text limits." );
			return;
		}
		if ( !limits.HasRoom( activeLaws.Count ) || activeLaws.Any( item => item.Id == id || item.SuggestedText == law.SuggestedText ) )
		{
			Log.Warning( "Law already active or active law limit reached." );
			return;
		}
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || lastEnactment is double last && !limits.CooldownElapsed( now - last ) )
		{
			Log.Warning( "Wait for the law cooldown." );
			return;
		}
		if ( !enact )
		{
			Log.Info( "Law eligible now. No law enacted. rp_law_enact checks eligibility again." );
			return;
		}
		activeLaws.Add( law );
		lastEnactment = now;
		if ( limits.AnnounceEnactment ) Notify( $"Law enacted: {id}. Enter rp_laws {activeLaws.Count} to read it." );
		LawChanged( "New law", $"{law.Id}: {law.SuggestedText}" );
	}

	[ConCmd( "rp_law_active", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List enacted IDs and rp_laws numbers, including laws from removed packs. Usage: rp_law_active [page]." )]
	public static void ListActiveLaws( Connection caller, int page = 1 )
	{
		// Repeal needs only the Law switch. Never bootstrap settings or rediscover templates for this read.
		if ( !IsLawHost( caller ) || RpConfig.Current?.Enabled( "Law" ) != true ) return;
		var manager = Current;
		if ( !manager.OwnsActiveScene() ) return;

		const int size = 8;
		var laws = manager.activeLaws;
		var pages = Math.Max( 1, (laws.Count + size - 1) / size );
		if ( page < 1 || page > pages )
		{
			Log.Warning( $"Choose an active law page from 1 to {pages}." );
			return;
		}
		if ( laws.Count == 0 )
		{
			Log.Info( "No active laws." );
			return;
		}

		var start = (page - 1) * size;
		var end = Math.Min( start + size, laws.Count );
		Log.Info( $"Active laws · {laws.Count} total · Page {page}/{pages} · Repeal with rp_law_repeal <id>." );
		for ( var index = start; index < end; index++ )
			Log.Info( $"{laws[index].Id} · rp_laws {index + 1}" );
	}

	[ConCmd( "rp_law_repeal", ConVarFlags.Server | ConVarFlags.Admin, Help = "Repeal an active law by exact ID." )]
	public static void RepealLaw( Connection caller, string id )
	{
		if ( !IsLawHost( caller ) || !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Law" ) ) return;
		var manager = Current;
		var law = manager.activeLaws.FirstOrDefault( item => item.Id == id );
		if ( law is null ) { Log.Warning( "Law is not active." ); return; }
		manager.activeLaws.Remove( law );
		manager.Notify( $"Law repealed: {law.Id}." );
		manager.LawChanged( "Law repealed", $"{law.Id}: {law.SuggestedText}" );
	}

	private bool BeginLawRead( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller )
			|| !Connection.All.Contains( caller ) ) return false;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return false;
		session.NextRequest = now + 0.25;
		return RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Characters" ) && RpConfig.Current.Enabled( "Law" );
	}

	private void ShowLawChoices( Connection caller, int page, Guid request )
	{
		if ( request == Guid.Empty || page is < 1 or > 9999 || caller is null || !Application.IsDedicatedServer
			|| !Networking.IsHost || Game.IsOnMenu || RpConfig.Current is not { } settings || !ProfileReady( caller ) ) return;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var session = sessions[recipient];
		var scene = Scene;
		if ( !BeginLawRead( caller ) ) return;
		bool CurrentReader() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& Scene == scene && OwnsActiveScene() && ReferenceEquals( settings, RpConfig.Current )
			&& caller.Id == recipient && caller.SteamId.Value == account && caller.IsActive
			&& ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller )
			&& ProfileReady( caller ) && ReferenceEquals( sessions[recipient], session );
		if ( !CurrentReader() ) return;

		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentReader() ) return;
			var start = (page - 1) * 3;
			string Choice( int offset ) => start + offset < activeLaws.Count ? activeLaws[start + offset].Id : string.Empty;
			ReceiveLawChoices( recipient, request, Choice( 0 ), Choice( 1 ), Choice( 2 ) );
		}
	}

	private Func<bool> BeginLawTextRead( Connection caller )
	{
		if ( caller is null || !ProfileReady( caller ) ) return null;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var admission = sessions[recipient];
		var scene = Scene;
		var settings = RpConfig.Current;
		if ( !BeginLawRead( caller ) ) return null;
		settings ??= RpConfig.Current;

		// Immutable entries pin both the displayed order and the boundaries used by fallback replies.
		var laws = activeLaws.ToArray();
		bool CurrentText() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& Scene == scene && OwnsActiveScene() && ReferenceEquals( settings, RpConfig.Current )
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Law" )
			&& caller.Id == recipient && caller.SteamId.Value == account && caller.IsActive
			&& ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller )
			&& ProfileReady( caller ) && ReferenceEquals( sessions[recipient], admission )
			&& activeLaws.SequenceEqual( laws );
		return CurrentText() ? CurrentText : null;
	}

	private void ShowLawIndex( Connection caller, int page )
	{
		var current = BeginLawTextRead( caller );
		if ( current is null ) return;
		const int size = 4;
		var pages = (activeLaws.Count + size - 1) / size;
		if ( page < 1 || page > pages )
		{
			ReplyIfCurrent( caller, pages == 0 ? "No active laws." : $"Use rp_law_index 1 through {pages}.", current );
			return;
		}

		var start = (page - 1) * size;
		var rows = activeLaws.Skip( start ).Take( size )
			.Select( (law, offset) => $"{start + offset + 1}. {law.Id}" );
		var next = page < pages ? $" Next: rp_law_index {page + 1}." : "";
		ReplyIfCurrent( caller, $"Law index {page}/{pages}: {string.Join( ", ", rows )}.{next}", current );
	}

	private void ShowLawById( Connection caller, string id )
	{
		var current = BeginLawTextRead( caller );
		if ( current is null ) return;
		var index = activeLaws.FindIndex( law => law.Id == id );
		if ( index < 0 )
		{
			ReplyIfCurrent( caller, "Law is not active.", current );
			return;
		}
		ReplyLaw( caller, index, current );
	}

	private void ShowLaw( Connection caller, int page )
	{
		var current = BeginLawTextRead( caller );
		if ( current is null ) return;
		if ( page < 1 || page > activeLaws.Count )
		{
			ReplyIfCurrent( caller, activeLaws.Count == 0 ? "No active laws." : $"Use rp_laws 1 through {activeLaws.Count}.", current );
			return;
		}
		ReplyLaw( caller, page - 1, current );
	}

	private void ReplyLaw( Connection caller, int index, Func<bool> current )
	{
		var law = activeLaws[index];
		var count = activeLaws.Count;
		bool CurrentDetail() => current() && activeLaws.Count == count && ReferenceEquals( activeLaws[index], law );
		ReplyReader( caller, $"Law {index + 1}/{count} ({law.Id})", law.SuggestedText, CurrentDetail );
	}
}
