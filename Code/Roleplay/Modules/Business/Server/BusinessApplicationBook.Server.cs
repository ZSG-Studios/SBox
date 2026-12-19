using DarkRPNext;

/// <summary>One job application on the host.</summary>
internal sealed record BusinessApplication( Guid Id, string Business, long Applicant, string ApplicantName, string RoleId, string Note,
	long Applied, DrnApplicationState State, long Closed );

/// <summary>
/// Job applications (Jobs page Apply → Staff tab Applications). Pure: the caller checks the business, role and the hirer,
/// and hires through BusinessBook (Invite then Accept) before calling <see cref="Close"/>. Kept in memory like invites:
/// pending applications end with a host restart.
/// </summary>
internal sealed class BusinessApplicationBook
{
	internal const long ExpireSeconds = 24 * 3600;
	internal const long KeepClosedSeconds = 24 * 3600;
	internal const int MaxPendingPerApplicant = 5;
	internal const int MaxPendingPerBusiness = 50;

	private readonly Dictionary<Guid, BusinessApplication> applications = new();

	internal BusinessApplication Get( Guid id ) => applications.TryGetValue( id, out var a ) ? a : null;

	internal IEnumerable<BusinessApplication> OfBusiness( string business ) =>
		applications.Values.Where( a => a.Business == business ).OrderByDescending( a => a.Applied );

	internal IEnumerable<BusinessApplication> OfApplicant( long applicant ) =>
		applications.Values.Where( a => a.Applicant == applicant ).OrderByDescending( a => a.Applied );

	internal int PendingIn( string business ) => applications.Values.Count( a => a.Business == business && a.State == DrnApplicationState.Pending );

	/// <summary>
	/// Record an application. A pending one for the same business is replaced (new role or note); Busy when the same
	/// business and role was applied for under a minute ago; OverCap past the pending caps; InvalidName for a bad note.
	/// </summary>
	internal DrnBusinessRefusal Apply( string business, long applicant, string applicantName, string roleId, string note, long unix, out Guid id )
	{
		id = Guid.Empty;
		if ( string.IsNullOrEmpty( business ) || applicant <= 0 || string.IsNullOrEmpty( roleId ) ) return DrnBusinessRefusal.InvalidRole;
		var clean = DrnApplicationRules.CleanNote( note );
		if ( clean is null ) return DrnBusinessRefusal.InvalidName;
		Expire( unix );
		var prior = applications.Values.FirstOrDefault( a => a.Business == business && a.Applicant == applicant && a.State == DrnApplicationState.Pending );
		if ( prior is not null && prior.RoleId == roleId && unix - prior.Applied < 60 ) return DrnBusinessRefusal.Busy;
		if ( prior is null && (applications.Values.Count( a => a.Applicant == applicant && a.State == DrnApplicationState.Pending ) >= MaxPendingPerApplicant
			|| PendingIn( business ) >= MaxPendingPerBusiness) ) return DrnBusinessRefusal.OverCap;
		if ( prior is not null ) applications.Remove( prior.Id );
		id = Guid.NewGuid();
		applications[id] = new BusinessApplication( id, business, applicant, DrnBusinessRules.CleanName( applicantName ) ?? "Player", roleId, clean,
			unix, DrnApplicationState.Pending, 0 );
		return DrnBusinessRefusal.None;
	}

	/// <summary>A pending application, or null (expired ones are closed first).</summary>
	internal BusinessApplication Pending( Guid id, long unix )
	{
		Expire( unix );
		return Get( id ) is { State: DrnApplicationState.Pending } a ? a : null;
	}

	/// <summary>Close a pending application as accepted, declined or withdrawn.</summary>
	internal bool Close( Guid id, DrnApplicationState state, long unix )
	{
		if ( Get( id ) is not { State: DrnApplicationState.Pending } a || state == DrnApplicationState.Pending ) return false;
		applications[id] = a with { State = state, Closed = unix };
		return true;
	}

	/// <summary>Pending applications past a day expire; closed ones are dropped a day later.</summary>
	internal void Expire( long unix )
	{
		foreach ( var a in applications.Values.ToArray() )
		{
			if ( a.State == DrnApplicationState.Pending && a.Applied + ExpireSeconds <= unix )
				applications[a.Id] = a with { State = DrnApplicationState.Expired, Closed = unix };
			else if ( a.State != DrnApplicationState.Pending && a.Closed + KeepClosedSeconds <= unix )
				applications.Remove( a.Id );
		}
	}

	/// <summary>The applicant was hired or joined another way: their pending application there is closed as accepted.</summary>
	internal void Hired( string business, long applicant, long unix )
	{
		foreach ( var a in applications.Values.Where( a => a.Business == business && a.Applicant == applicant && a.State == DrnApplicationState.Pending ).ToArray() )
			applications[a.Id] = a with { State = DrnApplicationState.Accepted, Closed = unix };
	}
}
