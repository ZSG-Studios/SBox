using DarkRPNext;

// Open positions for the Jobs page, and applying for one: the read lists non-head roles with free seats at open
// businesses; Apply records an application (pending a day) and tells whoever may hire into that role; a hirer accepts
// (hiring through Invite then Accept) or declines it on the Staff tab, and the applicant can withdraw it.
public sealed partial class GameManager
{

	internal IEnumerable<DrnBusinessOpeningRow> BusinessOpeningRows()
	{
		if ( businessBook?.Loaded != true ) yield break;
		var policy = businessConfig.Current;
		foreach ( var b in businessBook.All.Where( b => b.Open ).OrderBy( b => b.Name, StringComparer.OrdinalIgnoreCase ) )
		{
			var type = policy.Type( b.Type );
			var open = b.CityOwned ? type?.Open?.Id : null;
			var contact = b.CityOwned ? "City" : b.OwnerName ?? "";
			foreach ( var r in b.Roles.Where( r => r.Rank != DrnBusinessRules.OwnerRank ).OrderBy( r => r.Rank ) )
			{
				var free = r.Seats - b.Filled( r.Id );
				if ( free <= 0 ) continue;
				yield return new DrnBusinessOpeningRow( b.Id, b.Name, type?.Group ?? DrnBusinessGroup.Store, r.Id, r.Name, r.Wage, r.CutPercent,
					free, r.Id == open, contact );
			}
		}
	}

	/// <summary>
	/// Apply: the role must be a non-head role with a free seat; the applicant may not already hold a role there. Every online
	/// member, owner or Mayor who may hire into that role is told. NotOnline when nobody who can hire is online.
	/// </summary>
	private readonly BusinessApplicationBook businessApplications = new();

	/// <summary>Apply: the application is recorded (pending for a day) and whoever may hire into that role and is online is told.</summary>
	private DrnBusinessRefusal ApplyForRole( BusinessBook book, long account, string name, string id, string roleId, string note, long head, long unix )
	{
		if ( book.Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		if ( !record.Open ) return DrnBusinessRefusal.Closed;
		if ( record.Role( roleId ) is not { } role || role.Rank == DrnBusinessRules.OwnerRank ) return DrnBusinessRefusal.InvalidRole;
		if ( book.RoleOf( record, account, head ) is not null ) return DrnBusinessRefusal.AlreadyEmployed;
		if ( record.Filled( role.Id ) >= role.Seats ) return DrnBusinessRefusal.RoleFull;
		var refusal = businessApplications.Apply( record.Id, account, name, role.Id, note, unix, out _ );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		foreach ( var hirer in Connection.All.Where( c => c.SteamId.Value != account
			&& book.RoleOf( record, c.SteamId.Value, head ) is { } r
			&& DrnBusinessRules.Has( r.Permissions, DrnBusinessPermission.Hire ) && DrnBusinessRules.Outranks( r.Rank, role.Rank ) ) )
			Reply( hirer, $"{name} applied to work as {role.Name} at {record.Name}. See Applications on the Staff tab of the Business page." );
		return DrnBusinessRefusal.None;
	}

	/// <summary>Accept (hire through Invite then Accept, with their seat, rank and cap checks), decline, or withdraw an application.</summary>
	private DrnBusinessRefusal AnswerApplication( Connection caller, long account, string name, DrnBusinessAction kind, string text, long head, long unix )
	{
		var book = businessBook;
		if ( !Guid.TryParse( text, out var appId ) || businessApplications.Pending( appId, unix ) is not { } app ) return DrnBusinessRefusal.NoInvite;
		var businessName = book.Get( app.Business )?.Name ?? "the business";
		if ( kind == DrnBusinessAction.ApplicationWithdraw )
		{
			if ( app.Applicant != account ) return DrnBusinessRefusal.NoPermission;
			businessApplications.Close( appId, DrnApplicationState.Withdrawn, unix );
			return DrnBusinessRefusal.None;
		}
		var refusal = book.Check( app.Business, account, head, DrnBusinessPermission.Hire, out var record, out _ );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( kind == DrnBusinessAction.ApplicationDecline )
		{
			businessApplications.Close( appId, DrnApplicationState.Declined, unix );
			if ( OnlineAccount( app.Applicant ) is { } applicant ) Reply( applicant, $"{businessName} declined your application." );
			return DrnBusinessRefusal.None;
		}
		var policy = businessConfig.Current;
		refusal = book.Invite( record.Id, account, name, head, app.Applicant, app.RoleId, policy, unix );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		refusal = book.Accept( record.Id, app.Applicant, app.ApplicantName, head, policy, unix );
		if ( refusal != DrnBusinessRefusal.None )
		{
			book.Decline( record.Id, app.Applicant, unix );
			return refusal;
		}
		businessApplications.Close( appId, DrnApplicationState.Accepted, unix );
		if ( OnlineAccount( app.Applicant ) is { } hired )
		{
			Reply( hired, $"{businessName} hired you as {record.Role( app.RoleId )?.Name ?? app.RoleId}." );
			PushMyBusinesses( hired, unix );
		}
		return DrnBusinessRefusal.None;
	}

	/// <summary>Applications: with no business, the caller's own; with a business, its applications for a member with Hire.</summary>
	private IEnumerable<DrnBusinessApplicationRow> ApplicationRows( long account, string business, out DrnBusinessRefusal refusal )
	{
		refusal = DrnBusinessRefusal.None;
		var unix = BusinessUnix;
		businessApplications.Expire( unix );
		IEnumerable<BusinessApplication> list;
		if ( string.IsNullOrEmpty( business ) ) list = businessApplications.OfApplicant( account );
		else
		{
			refusal = businessBook.Check( business, account, CityHead, DrnBusinessPermission.Hire, out _, out _ );
			if ( refusal != DrnBusinessRefusal.None ) return null;
			list = businessApplications.OfBusiness( business );
		}
		return list.Select( a =>
		{
			var b = businessBook.Get( a.Business );
			return new DrnBusinessApplicationRow( a.Id, a.Business, b?.Name ?? a.Business, a.Applicant, a.ApplicantName, OnlineAccount( a.Applicant ) is not null,
				a.RoleId, b?.Role( a.RoleId )?.Name ?? a.RoleId, a.Applied, a.Note, a.State );
		} ).ToArray();
	}

	/// <summary>Pending applications at a business (the Staff tab count); 0 off the host.</summary>
	internal int PendingApplications( string business ) => businessApplications.PendingIn( business ?? "" );
}
