using DarkRPNext;
using DarkRPNext.Api;

/// <summary>
/// U4-03 job notices on the host (Server APIs). Other host code calls these; nothing here is reachable from a client.
/// <list type="bullet">
/// <item><see cref="JobNoticeLeft"/>: Server's ReturnToCitizen hook (Demoted with its reason; LeftJob when the reason is
/// empty, as for AFK). To the player only.</item>
/// <item><see cref="JobNoticeAgendasLoaded"/>: Server's LoadJobAgendas hook after a successful approval reload. Sends
/// AgendaChanged to the current holders of each job whose approved English agenda text changed. The first load only
/// records the texts.</item>
/// <item><see cref="SendJobAlert"/> and <see cref="SendPlayerAlert"/>: Government (or any host code) for banner alerts, to one player, one job's holders or to
/// everyone.</item>
/// </list>
/// </summary>
public sealed partial class GameManager
{
	private readonly Dictionary<string, string> agendaNoticeTexts = new( StringComparer.Ordinal );
	private bool agendaNoticeBaseline;

	// Server's hooks (dc088f89): ReturnToCitizen and LoadJobAgendas.
	partial void JobReturnedToCitizen( Connection owner, string previousJobId, string reason ) => JobNoticeLeft( owner, previousJobId, reason );
	partial void JobAgendasApproved( IReadOnlyList<JobAgenda> agendas ) => JobNoticeAgendasLoaded( agendas );

	/// <summary>Tell <paramref name="owner"/> they no longer hold <paramref name="previousJobId"/>.</summary>
	internal void JobNoticeLeft( Connection owner, string previousJobId, string reason )
	{
		if ( !Networking.IsHost || owner is null || string.IsNullOrEmpty( previousJobId ) || previousJobId == "drn.citizen" ) return;
		var label = JobNoticeLabel( previousJobId );
		var why = reason?.Trim() ?? "";
		if ( why.Length > 0 )
			SendJobNotice( owner, DrnJobNoticeKind.Demoted, "You were demoted to Citizen", why, previousJobId );
		else
			SendJobNotice( owner, DrnJobNoticeKind.LeftJob, "You are now a Citizen", $"You no longer work as {label}.", previousJobId );
	}

	/// <summary>Compare the approved English agendas with the last load and notify the holders of changed jobs.</summary>
	internal void JobNoticeAgendasLoaded( IReadOnlyList<JobAgenda> agendas )
	{
		if ( !Networking.IsHost || agendas is null ) return;
		var texts = new Dictionary<string, string>( StringComparer.Ordinal );
		foreach ( var agenda in agendas )
		{
			if ( agenda is null || string.IsNullOrEmpty( agenda.JobId ) || texts.ContainsKey( agenda.JobId ) ) continue;
			var text = agendaApprovals.GetApprovedText( agenda.JobId, agenda.Instructions, false );
			if ( !string.IsNullOrWhiteSpace( text ) ) texts[agenda.JobId] = text.Trim();
		}
		if ( agendaNoticeBaseline )
		{
			foreach ( var (jobId, text) in texts )
			{
				if ( agendaNoticeTexts.TryGetValue( jobId, out var before ) && before == text ) continue;
				var label = JobNoticeLabel( jobId );
				foreach ( var holder in JobNoticeHolders( jobId ) )
					SendJobNotice( holder, DrnJobNoticeKind.AgendaChanged, $"New agenda: {label}", text, jobId );
			}
		}
		agendaNoticeTexts.Clear();
		foreach ( var (jobId, text) in texts ) agendaNoticeTexts[jobId] = text;
		agendaNoticeBaseline = true;
	}

	/// <summary>A banner alert to the holders of <paramref name="jobId"/>, or to every ready player when it is empty.</summary>
	internal void SendJobAlert( string jobId, string title, string text )
	{
		if ( !Networking.IsHost || (string.IsNullOrWhiteSpace( title ) && string.IsNullOrWhiteSpace( text )) ) return;
		var targets = string.IsNullOrEmpty( jobId )
			? Connection.All.Where( c => c.IsActive && ProfileReady( c ) ).ToArray()
			: JobNoticeHolders( jobId );
		foreach ( var target in targets ) SendJobNotice( target, DrnJobNoticeKind.Alert, title, text, jobId ?? "" );
	}

	/// <summary>A banner alert to one player only (e.g. a demotion vote's starter or target).</summary>
	internal void SendPlayerAlert( Connection to, string title, string text )
	{
		if ( !Networking.IsHost || (string.IsNullOrWhiteSpace( title ) && string.IsNullOrWhiteSpace( text )) ) return;
		SendJobNotice( to, DrnJobNoticeKind.Alert, title, text, "" );
	}

	private Connection[] JobNoticeHolders( string jobId ) =>
		Connection.All.Where( c => c.IsActive && ProfileReady( c ) && sessions.TryGetValue( c.Id, out var session )
			&& Accounts.Get( c.Id ) is { } profile && SessionJobId( profile, session ) == jobId ).ToArray();

	private void SendJobNotice( Connection to, DrnJobNoticeKind kind, string title, string text, string jobId )
	{
		if ( to is null || !to.IsActive || !ProfileReady( to ) ) return;
		var max = kind == DrnJobNoticeKind.AgendaChanged ? DrnJobNotice.AgendaMax : DrnJobNotice.TextMax;
		using ( Rpc.FilterInclude( to ) )
			ReceiveJobNotice( to.Id, (byte)kind, ListingField( title, DrnJobNotice.TitleMax ), ListingField( text, max ),
				ListingField( jobId, DrnJobNotice.JobIdMax ) );
	}

	private static string JobNoticeLabel( string id )
	{
		var known = Rp.Jobs.GetAll().FirstOrDefault( j => Rp.Jobs.GetCanonicalId( j.Id ) == id );
		if ( known is not null && !string.IsNullOrWhiteSpace( known.Name ) ) return known.Name;
		var tail = (id ?? "").Split( '.' ).Last().Replace( '_', ' ' );
		return tail.Length == 0 ? "your job" : char.ToUpperInvariant( tail[0] ) + tail[1..];
	}
}
