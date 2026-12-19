using DarkRPNext;
using DarkRPNext.Api;

// City departments (city-owned businesses that are not stores) on the dedicated host: the Mayor's appointed heads,
// served to Rp.CityOffice, and the public pay rows for the City budget page.
public sealed partial class GameManager
{
	private IDisposable cityAppointments;

	/// <summary>Every city department and its head. The Mayor heads each one too; an appointed head is optional.</summary>
	internal IEnumerable<CityDepartmentInfo> CityDepartments() =>
		businessBook?.Loaded != true ? Enumerable.Empty<CityDepartmentInfo>()
			: businessBook.All.Where( businessBook.IsGovernmentHeaded ).OrderBy( b => b.Name, StringComparer.OrdinalIgnoreCase )
				.Select( b => new CityDepartmentInfo( b.Id, b.Name, b.OwnerRole.Id, b.OwnerRole.Name, b.Head?.Account ?? 0, b.Head?.Name ?? "" ) );

	/// <summary>Public salaries in a budget: (department, role) -> wage per pay.</summary>
	internal static Dictionary<(string, string), int> SalaryLines( IEnumerable<(string Target, int PerTick)> lines )
	{
		var map = new Dictionary<(string, string), int>();
		foreach ( var (target, perTick) in lines )
			if ( DrnBusinessRules.TryWageLine( target, out var b, out var r ) ) map[(b, r)] = Math.Max( 0, perTick );
		return map;
	}

	/// <summary>The wage a role earns per pay: at a city department, the Mayor's salary line when the budget in force has
	/// one (B-29); otherwise, and at every other business, the role's own wage.</summary>
	internal int PublicWage( BusinessRecord b, BusinessRole role, Dictionary<(string, string), int> salaries )
	{
		if ( b is null || role is null ) return 0;
		return businessBook.IsGovernmentHeaded( b ) && salaries.TryGetValue( (b.Id, role.Id), out var wage ) ? wage : role.Wage;
	}

	/// <summary>Public pay: one row per role of each city department, head role first.</summary>
	internal IEnumerable<DrnCityPayRow> CityPayRows()
	{
		if ( businessBook?.Loaded != true ) yield break;
		var policy = businessConfig.Current;
		var salaries = SalaryLines( EffectiveBudget().Lines );
		foreach ( var b in businessBook.All.Where( businessBook.IsGovernmentHeaded ).OrderBy( b => b.Name, StringComparer.OrdinalIgnoreCase ) )
		{
			var group = policy.Type( b.Type )?.Group ?? DrnBusinessGroup.Government;
			foreach ( var r in b.Roles.OrderBy( r => r.Rank ) )
			{
				var isHead = r.Rank == DrnBusinessRules.OwnerRank;
				yield return new DrnCityPayRow( b.Id, b.Name, group, r.Id, r.Name, PublicWage( b, r, salaries ), r.CutPercent, r.Seats, b.Filled( r.Id ),
					isHead, isHead ? b.Head?.Account ?? 0 : 0, isHead ? b.Head?.Name ?? "" : "" );
			}
		}
	}

	/// <summary>A business's paid services and current fees (public: customers see them too).</summary>
	internal IEnumerable<DrnBusinessServiceRow> BusinessServiceRows( BusinessRecord b ) =>
		(businessConfig.Current.Type( b.Type )?.ServiceList ?? Array.Empty<BusinessServiceTemplate>())
			.Select( s => new DrnBusinessServiceRow( s.Id, s.Name, b.FeeFor( s ), s.MinFee, s.MaxFee ) );

	internal DrnBusinessRefusal AppointDepartmentHead( long mayor, string id, Connection target )
	{
		if ( LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
		if ( !businessConfig.Current.Enabled ) return DrnBusinessRefusal.Disabled;
		if ( target is null || !ProfileReady( target ) ) return DrnBusinessRefusal.NotOnline;
		var before = book.Get( id )?.Head?.Account ?? 0;
		var wasOnDuty = before != 0 && book.OnDuty( id, before );
		var refusal = book.Appoint( id, mayor, CityHead, target.SteamId.Value, target.DisplayName, businessConfig.Current, BusinessUnix );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( wasOnDuty && before != target.SteamId.Value ) DarkRPNext.Businesses.RaiseDuty( id, before, false );
		Reply( target, $"The Mayor appointed you {book.Get( id )?.OwnerRole.Name} of {book.Get( id )?.Name}." );
		PushMyBusinesses( target, BusinessUnix );
		if ( before != 0 && OnlineAccount( before ) is { } replaced ) PushMyBusinesses( replaced, BusinessUnix );
		return DrnBusinessRefusal.None;
	}

	internal DrnBusinessRefusal DismissDepartmentHead( long mayor, string id )
	{
		if ( LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
		if ( !businessConfig.Current.Enabled ) return DrnBusinessRefusal.Disabled;
		var head = book.Get( id )?.Head?.Account ?? 0;
		var wasOnDuty = head != 0 && book.OnDuty( id, head );
		var refusal = book.Dismiss( id, mayor, CityHead, BusinessUnix );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( wasOnDuty ) DarkRPNext.Businesses.RaiseDuty( id, head, false );
		if ( OnlineAccount( head ) is { } dismissed )
		{
			Reply( dismissed, $"The Mayor dismissed you as head of {book.Get( id )?.Name}." );
			PushMyBusinesses( dismissed, BusinessUnix );
		}
		return DrnBusinessRefusal.None;
	}

	/// <summary>Business's side of <see cref="Rp.CityOffice.SetAppointments"/>; the office has already checked the Mayor.</summary>
	private sealed class CityAppointments( GameManager host ) : ICityAppointments
	{
		public IEnumerable<CityDepartmentInfo> Departments() => host.CityDepartments().ToArray();

		public DrnBusinessRefusal Appoint( long mayor, string businessId, Connection target ) =>
			host.AppointDepartmentHead( mayor, businessId, target );

		public DrnBusinessRefusal Dismiss( long mayor, string businessId ) => host.DismissDepartmentHead( mayor, businessId );
	}
}
