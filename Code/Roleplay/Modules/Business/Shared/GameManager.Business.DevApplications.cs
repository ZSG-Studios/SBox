using DarkRPNext;

// Editor dev session for job applications (see GameManager.Business.Dev.cs): one pending applicant at the Dev General
// Store, and the local player's own applications. In memory only; never compiled with SERVER.
public sealed partial class GameManager
{
#if !SERVER
	private const long DevBizApplicant = 1000000000000003;
	private List<DrnBusinessApplicationRow> devApplications;

	private List<DrnBusinessApplicationRow> DevApplications()
	{
		if ( devApplications is not null ) return devApplications;
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var me = DevLocalAccount;
		var myName = Connection.Local?.DisplayName ?? "You";
		devApplications = new()
		{
			new( Guid.NewGuid(), DevBizStore, "Dev General Store", DevBizApplicant, "Test Applicant", true, "clerk", "Clerk", now - 900,
				"I ran a corner shop before and can work evenings.", DrnApplicationState.Pending ),
			new( Guid.NewGuid(), DevBizHospital, "City Hospital", me, myName, true, "nurse", "Nurse", now - 3600, "", DrnApplicationState.Pending ),
			new( Guid.NewGuid(), DevBizStore, "Dev General Store", DevBizNurse, "Test Nurse", false, "clerk", "Clerk", now - 7200, "", DrnApplicationState.Declined )
		};
		return devApplications;
	}

	private IEnumerable<DrnBusinessApplicationRow> DevApplicationRows( string business, out DrnBusinessRefusal refusal )
	{
		refusal = DrnBusinessRefusal.None;
		if ( string.IsNullOrEmpty( business ) ) return DevApplications().Where( a => a.Applicant == DevLocalAccount );
		if ( DevFind( business ) is not { } b ) { refusal = DrnBusinessRefusal.NoBusiness; return null; }
		if ( DevRole( b ) is not { } role ) { refusal = DrnBusinessRefusal.NotMember; return null; }
		if ( !DrnBusinessRules.Has( role.Permissions, DrnBusinessPermission.Hire ) ) { refusal = DrnBusinessRefusal.NoPermission; return null; }
		return DevApplications().Where( a => a.BusinessId == business );
	}

	private DrnBusinessRefusal DevApplicationDo( DrnBusinessAction kind, string business, string roleId, string text )
	{
		var list = DevApplications();
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		if ( kind == DrnBusinessAction.Apply )
		{
			if ( DevFind( business ) is not { } b ) return DrnBusinessRefusal.NoBusiness;
			if ( b.Roles.FirstOrDefault( r => r.Id == roleId ) is not { Id: not null } role || role.Rank == DrnBusinessRules.OwnerRank ) return DrnBusinessRefusal.InvalidRole;
			if ( DevRole( b ) is not null ) return DrnBusinessRefusal.AlreadyEmployed;
			if ( DrnApplicationRules.CleanNote( text ) is not { } note ) return DrnBusinessRefusal.InvalidName;
			list.RemoveAll( a => a.BusinessId == b.Id && a.Applicant == DevLocalAccount && a.State == DrnApplicationState.Pending );
			list.Insert( 0, new( Guid.NewGuid(), b.Id, b.Name, DevLocalAccount, Connection.Local?.DisplayName ?? "You", true, role.Id, role.Name, now, note,
				DrnApplicationState.Pending ) );
			return DrnBusinessRefusal.None;
		}
		var at = Guid.TryParse( text, out var id ) ? list.FindIndex( a => a.Id == id ) : -1;
		if ( at < 0 || list[at].State != DrnApplicationState.Pending ) return DrnBusinessRefusal.NoInvite;
		var app = list[at];
		if ( kind == DrnBusinessAction.ApplicationWithdraw )
		{
			if ( app.Applicant != DevLocalAccount ) return DrnBusinessRefusal.NoPermission;
			list[at] = app with { State = DrnApplicationState.Withdrawn };
			return DrnBusinessRefusal.None;
		}
		if ( DevFind( app.BusinessId ) is not { } biz || DevRole( biz ) is not { } mine || !DrnBusinessRules.Has( mine.Permissions, DrnBusinessPermission.Hire ) )
			return DrnBusinessRefusal.NoPermission;
		if ( kind == DrnBusinessAction.ApplicationAccept )
		{
			if ( biz.Staff.Any( s => s.Account == app.Applicant ) ) return DrnBusinessRefusal.AlreadyEmployed;
			biz.Staff.Add( (app.Applicant, app.ApplicantName, app.RoleId) );
			biz.Log.Insert( 0, new( DrnBusinessLogKind.Hired, 0, app.Applicant, app.ApplicantName, app.RoleName, now ) );
		}
		list[at] = app with { State = kind == DrnBusinessAction.ApplicationAccept ? DrnApplicationState.Accepted : DrnApplicationState.Declined };
		return DrnBusinessRefusal.None;
	}
#endif
}
