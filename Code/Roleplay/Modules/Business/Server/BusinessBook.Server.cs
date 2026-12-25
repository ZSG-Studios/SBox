using System.Text.Json;

namespace DarkRPNext;

/// <summary>One role of one business. Starts as the type template's and is edited by the owner.</summary>
internal sealed record BusinessRole( string Id, string Name, int Rank, DrnBusinessPermission Permissions,
	int CutPercent, int Wage, int Seats, string JobId );

/// <summary>A hired member. The owner is not a member row: they hold the rank-0 role through <see cref="BusinessRecord.Owner"/>. The one
/// exception is the appointed head of a city department, a member row holding the rank-0 role (<see cref="BusinessRecord.Head"/>).</summary>
internal sealed record BusinessMember( long Account, string RoleId, string Name );

/// <summary>
/// One business, as stored. <paramref name="Owner"/> 0 means the city owns it (government bodies, unsold sites).
/// <paramref name="Account"/> is its ledger account number. Every change is a new <paramref name="Revision"/>.
/// </summary>
internal sealed record BusinessRecord( int Version, string Id, string Name, string Type, long Account, long Owner, string OwnerName,
	string Premises, bool Founded, int MarkupPercent, bool Open, BusinessRole[] Roles, BusinessMember[] Members, long Revision,
	Dictionary<string, int> Fees = null )
{
	internal const int CurrentVersion = 1;

	internal bool CityOwned => Owner == 0;
	internal BusinessRole Role( string id ) => Roles.FirstOrDefault( r => r.Id == id );
	internal BusinessRole OwnerRole => Roles.First( r => r.Rank == DrnBusinessRules.OwnerRank );
	internal BusinessMember Member( long account ) => Members.FirstOrDefault( m => m.Account == account );
	internal int Filled( string roleId ) => Members.Count( m => m.RoleId == roleId );

	internal bool Valid => Version == CurrentVersion && BusinessPolicy.ValidId( Id ) && DrnBusinessRules.CleanName( Name ) == Name
		&& BusinessPolicy.ValidId( Type ) && BusinessAccounts.Valid( Account ) && Account != BusinessAccounts.Treasury
		&& Owner >= 0 && (Premises is "" || BusinessPolicy.ValidId( Premises )) && MarkupPercent is >= 0 and <= 200 && Revision > 0
		&& Roles is { Length: >= 1 and <= DrnBusinessRules.MaxRoles } && Roles.Count( r => r.Rank == 0 ) == 1
		&& Roles.Select( r => r.Id ).Distinct().Count() == Roles.Length
		&& Roles.All( r => r.CutPercent is >= 0 and <= 100 && r.Wage >= 0 && r.Seats is >= 1 and <= DrnBusinessRules.MaxSeats
			&& r.Rank is >= 0 and < DrnBusinessRules.MaxRoles )
		&& Members is not null && Members.Select( m => m.Account ).Distinct().Count() == Members.Length
		&& Members.All( m => m.Account > 0 && m.Account != Owner && Role( m.RoleId ) is { } r && (r.Rank > 0 || Owner == 0) )
		&& Members.Count( m => Role( m.RoleId )?.Rank == DrnBusinessRules.OwnerRank ) <= 1
		&& (Fees is null || Fees.Count <= BusinessPolicy.MaxServices && Fees.All( f => BusinessPolicy.ValidServiceId( f.Key ) && f.Value is >= 0 and <= BusinessPolicy.MaxFee ));

	/// <summary>The fee this business charges for <paramref name="service"/>: its own, kept within the type's bounds, else the type default.</summary>
	internal int FeeFor( BusinessServiceTemplate service ) =>
		Fees is not null && Fees.TryGetValue( service.Id, out var fee ) ? Math.Clamp( fee, service.MinFee, service.MaxFee ) : service.Fee;

	/// <summary>The Mayor's appointed head of a city department: the one member holding the rank-0 role, or null.</summary>
	internal BusinessMember Head => Members.FirstOrDefault( m => Role( m.RoleId )?.Rank == DrnBusinessRules.OwnerRank );
}

/// <summary>An open offer to join.</summary>
internal sealed record BusinessInvite( string Business, long Target, string RoleId, long From, string FromName, long Expires );

/// <summary>
/// Storage for business records: <c>drn_business/&lt;id&gt;/&lt;revision&gt;.json</c>, create-only. A business loads from its
/// highest revision; a newer file that does not parse makes that business unavailable rather than rolling it back.
/// </summary>
internal sealed class BusinessStore(
	Func<string, IEnumerable<string>> directories,
	Func<string, IEnumerable<string>> files,
	Func<string, string> read,
	Action<string, byte[]> create )
{
	internal const string Root = "drn_business";
	private static readonly JsonSerializerOptions Options = new() { RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false };

	internal static string PathFor( string id, long revision ) => $"{Root}/{id}/{revision}.json";

	internal static byte[] Encode( BusinessRecord record ) => JsonSerializer.SerializeToUtf8Bytes( record, Options );

	internal static BusinessRecord Decode( string json )
	{
		try { return JsonSerializer.Deserialize<BusinessRecord>( json, Options ); }
		catch ( JsonException ) { return null; }
	}

	/// <summary>Every stored business at its newest revision. Ids whose newest file is unreadable are listed in <paramref name="broken"/>.</summary>
	internal IReadOnlyList<BusinessRecord> LoadAll( out IReadOnlyList<string> broken )
	{
		var list = new List<BusinessRecord>();
		var bad = new List<string>();
		foreach ( var directory in directories( Root ) )
		{
			var id = directory.Replace( '\\', '/' ).Split( '/' ).Last();
			if ( !BusinessPolicy.ValidId( id ) ) continue;
			var newest = files( $"{Root}/{id}" )
				.Select( f => f.Replace( '\\', '/' ).Split( '/' ).Last() )
				.Select( f => f.EndsWith( ".json", StringComparison.Ordinal ) && long.TryParse( f[..^5], out var n ) && n > 0 ? n : 0 )
				.DefaultIfEmpty( 0 ).Max();
			if ( newest == 0 ) continue;
			var record = Decode( read( PathFor( id, newest ) ) );
			if ( record?.Valid == true && record.Id == id && record.Revision == newest ) list.Add( record );
			else bad.Add( id );
		}
		broken = bad;
		return list;
	}

	/// <summary>Write a new revision. False when that revision already exists (another writer got there first).</summary>
	internal bool TryWrite( BusinessRecord record )
	{
		if ( record?.Valid != true ) return false;
		try
		{
			create( PathFor( record.Id, record.Revision ), Encode( record ) );
			return true;
		}
		catch ( System.IO.IOException ) { return false; }
	}
}

/// <summary>
/// The live set of businesses on the host: records, invites, who is on duty and the activity log. Pure: the
/// caller passes the clock and does every Sandbox-side check (actor, range, premises) and every money post.
/// Each mutation writes a new revision through <see cref="BusinessStore"/> before it becomes visible.
/// </summary>
internal sealed class BusinessBook( BusinessStore store, Func<double> realNow )
{
	internal const int LogRows = 100;

	private readonly Dictionary<string, BusinessRecord> records = new( StringComparer.Ordinal );
	private readonly HashSet<string> broken = new( StringComparer.Ordinal );
	private readonly List<BusinessInvite> invites = new();
	private readonly Dictionary<string, Dictionary<long, double>> duty = new( StringComparer.Ordinal );
	private readonly Dictionary<string, double> lastStaffLeft = new( StringComparer.Ordinal );
	private readonly Dictionary<string, LinkedList<DrnBusinessLogRow>> logs = new( StringComparer.Ordinal );
	private readonly Dictionary<string, (long Day, long Amount)> salesToday = new( StringComparer.Ordinal );
	private readonly Dictionary<string, (double X, double Y, double Z, int Radius)> sites = new( StringComparer.Ordinal );
	private long nextAccount = BusinessAccounts.First;

	internal bool Loaded { get; private set; }
	internal IEnumerable<BusinessRecord> All => records.Values.OrderBy( r => r.Id, StringComparer.Ordinal );
	internal BusinessRecord Get( string id ) => id is not null && records.TryGetValue( id, out var r ) ? r : null;
	internal bool IsBroken( string id ) => broken.Contains( id );
	internal IReadOnlyCollection<BusinessInvite> Invites => invites;

	/// <summary>What a saved premises id is called now (units that became part of a building). Set before Load.</summary>
	internal Func<string, string> Renamed { get; set; } = id => id;

	/// <summary>Load every stored record. Safe to call once; later calls do nothing.</summary>
	internal void Load()
	{
		if ( Loaded ) return;
		var loaded = store.LoadAll( out var bad );
		foreach ( var record in loaded )
		{
			records[record.Id] = record;
			nextAccount = Math.Max( nextAccount, record.Account + 1 );
		}
		foreach ( var id in bad ) broken.Add( id );
		// A founded business keeps its owner, staff and money and has no premises: its unit's title is paid back, and
		// following the unclaimed building would take the business from them. Its owner moves it in again (MoveIn).
		// A built-in one goes to the building and follows its title as after any sale. One per building: a second
		// keeps its old id.
		foreach ( var record in records.Values.OrderByDescending( r => r.Owner != 0 ).ThenBy( r => r.Id, StringComparer.Ordinal ).ToArray() )
		{
			var now = record.Premises is "" ? "" : Renamed( record.Premises );
			if ( now == record.Premises ) continue;
			if ( record.Founded && record.Owner != 0 ) records[record.Id] = record with { Premises = "" };
			else if ( records.Values.All( r => r.Premises != now ) ) records[record.Id] = record with { Premises = now };
		}
		Loaded = true;
	}

	private static BusinessRole[] RolesFrom( BusinessTypeTemplate type ) =>
		type.Roles.Select( r => new BusinessRole( r.Id, r.Name, r.Rank, r.Rank == 0 ? DrnBusinessPermission.All : r.Permissions,
			r.CutPercent, r.Wage, r.Seats, r.JobId ?? "" ) ).ToArray();

	private bool Commit( BusinessRecord before, BusinessRecord after )
	{
		after = after with { Revision = (before?.Revision ?? 0) + 1 };
		if ( !after.Valid || !store.TryWrite( after ) ) return false;
		records[after.Id] = after;
		nextAccount = Math.Max( nextAccount, after.Account + 1 );
		return true;
	}

	/// <summary>Create a business if it doesn't exist (seeds, store sites). Existing records keep their owner, roles and staff.</summary>
	internal DrnBusinessRefusal Ensure( string id, string name, BusinessTypeTemplate type, string premises, BusinessPolicy policy, long unix )
	{
		if ( !Loaded ) return DrnBusinessRefusal.Unavailable;
		if ( broken.Contains( id ) ) return DrnBusinessRefusal.Unavailable;
		if ( !string.IsNullOrEmpty( premises ) ) premises = Renamed( premises );
		if ( records.TryGetValue( id, out var existing ) )
		{
			if ( existing.Type != type?.Id ) return DrnBusinessRefusal.NotAllowedType;
			// A role with no job takes the job its template names now (a job added after the business was stored, e.g.
			// drn.police); a job already set is never changed.
			var roles = existing.Roles.Select( r => string.IsNullOrEmpty( r.JobId ) && type.Roles.FirstOrDefault( t => t.Id == r.Id )?.JobId is { Length: > 0 } job
				? r with { JobId = job } : r ).ToArray();
			var after = roles.Where( ( r, i ) => !ReferenceEquals( r, existing.Roles[i] ) ).Any() ? existing with { Roles = roles } : existing;
			// The same for premises: a site that gained its building after the business was stored takes it; never changed once set.
			if ( existing.Premises is "" && !(existing.Founded && existing.Owner != 0) && !string.IsNullOrEmpty( premises ) && BusinessPolicy.ValidId( premises )
				&& records.Values.All( r => r.Premises != premises ) )
				after = after with { Premises = premises };
			if ( !ReferenceEquals( after, existing ) && !Commit( existing, after ) ) return DrnBusinessRefusal.Unavailable;
			return DrnBusinessRefusal.None;
		}
		if ( type is null || !BusinessPolicy.ValidId( id ) ) return DrnBusinessRefusal.NoBusiness;
		if ( DrnBusinessRules.CleanName( name ) != name ) return DrnBusinessRefusal.InvalidName;
		var record = new BusinessRecord( BusinessRecord.CurrentVersion, id, name, type.Id, nextAccount, 0, "", premises ?? "", false,
			type.Group == DrnBusinessGroup.Store ? policy.CityMarkupPercent : 0, true, RolesFrom( type ), Array.Empty<BusinessMember>(), 0 );
		return Commit( null, record ) ? DrnBusinessRefusal.None : DrnBusinessRefusal.Unavailable;
	}

	/// <summary>Businesses <paramref name="account"/> owns or works for.</summary>
	internal IEnumerable<BusinessRecord> MembershipsOf( long account ) =>
		All.Where( r => r.Owner == account || r.Member( account ) is not null );

	internal int FoundedBy( long account ) => records.Values.Count( r => r.Founded && r.Owner == account );

	/// <summary>
	/// The role <paramref name="account"/> holds: the owner role for the owner; for a city-owned business that is not a
	/// store, the owner role for <paramref name="cityHead"/> (the Mayor); otherwise their member role, or null.
	/// </summary>
	internal BusinessRole RoleOf( BusinessRecord record, long account, long cityHead )
	{
		if ( record is null || account <= 0 ) return null;
		if ( record.Owner == account ) return record.OwnerRole;
		if ( record.CityOwned && cityHead == account && IsGovernmentHeaded( record ) ) return record.OwnerRole;
		return record.Member( account ) is { } member ? record.Role( member.RoleId ) : null;
	}

	/// <summary>City-owned non-store businesses (Hospital, EMS, Police, City Hall, city services) are headed by the Mayor.</summary>
	internal bool IsGovernmentHeaded( BusinessRecord record ) => record.CityOwned && !(GroupOf?.Invoke( record.Type ) is DrnBusinessGroup.Store);

	/// <summary>A city department: its account is filled by the city budget alone (B-26).</summary>
	internal bool IsDepartment( BusinessRecord record ) => record is not null && GroupOf?.Invoke( record.Type ) is DrnBusinessGroup.Government;

	/// <summary>Set by the host so the book can tell a store from other types without holding the policy.</summary>
	internal Func<string, DrnBusinessGroup?> GroupOf { get; set; }

	// ---------------------------------------------------------------- ownership

	/// <summary>Change the owner (a building sold or released, a founding). Staff, invites and duty are cleared; markup resets.</summary>
	internal DrnBusinessRefusal SetOwner( string id, long owner, string ownerName, BusinessPolicy policy, long unix, bool founded = false )
	{
		if ( Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		if ( owner < 0 ) return DrnBusinessRefusal.InvalidAmount;
		// Government departments stay the city's: a premises title bought by a player never makes one private.
		if ( owner != 0 && GroupOf?.Invoke( record.Type ) is DrnBusinessGroup.Government ) return DrnBusinessRefusal.NotAllowedType;
		if ( record.Owner == owner ) return DrnBusinessRefusal.None;
		var store = GroupOf?.Invoke( record.Type ) is DrnBusinessGroup.Store;
		var after = record with
		{
			Owner = owner,
			OwnerName = owner == 0 ? "" : DrnBusinessRules.CleanName( ownerName ) ?? "Owner",
			Members = Array.Empty<BusinessMember>(),
			Founded = founded || (record.Founded && owner != 0),
			MarkupPercent = store ? (owner == 0 ? policy.CityMarkupPercent : policy.OwnerMarkupDefault) : record.MarkupPercent,
			Open = true
		};
		if ( !Commit( record, after ) ) return DrnBusinessRefusal.Unavailable;
		invites.RemoveAll( i => i.Business == id );
		if ( duty.Remove( id ) ) lastStaffLeft[id] = realNow();
		Log( id, DrnBusinessLogKind.OwnerChanged, 0, owner, after.OwnerName, "", unix );
		return DrnBusinessRefusal.None;
	}

	/// <summary>Give a founded business without premises a building. The caller checked that its owner owns it.</summary>
	internal bool MoveIn( string id, long owner, string premises )
	{
		if ( Get( id ) is not { Founded: true, Premises: "" } record || record.Owner != owner || owner == 0
			|| !BusinessPolicy.ValidId( premises ) || records.Values.Any( r => r.Premises == premises ) ) return false;
		return Commit( record, record with { Premises = premises } );
	}

	/// <summary>A founded business with no counter to place moves into the first free building its owner holds.</summary>
	internal void MoveInWaiting( long owner, string premises )
	{
		var waiting = records.Values.FirstOrDefault( r => r.Founded && r.Owner == owner && r.Premises is ""
			&& GroupOf?.Invoke( r.Type ) is not DrnBusinessGroup.Store );
		if ( waiting is not null ) MoveIn( waiting.Id, owner, premises );
	}

	/// <summary>Register a custom business. The caller checked the fee was paid and that the founder owns the premises.</summary>
	internal DrnBusinessRefusal CanFound( long founder, string name, BusinessTypeTemplate type, string premises, BusinessPolicy policy )
	{
		if ( !Loaded ) return DrnBusinessRefusal.Unavailable;
		if ( type is null || !type.Foundable || type.Group == DrnBusinessGroup.Government ) return DrnBusinessRefusal.NotAllowedType;
		if ( FoundedBy( founder ) >= policy.MaxFoundedPerPlayer ) return DrnBusinessRefusal.OverCap;
		if ( MembershipsOf( founder ).Count() >= policy.MaxMembershipsPerPlayer ) return DrnBusinessRefusal.AlreadyEmployed;
		if ( DrnBusinessRules.CleanName( name ) != name || records.Values.Any( r => string.Equals( r.Name, name, StringComparison.OrdinalIgnoreCase ) ) )
			return DrnBusinessRefusal.InvalidName;
		if ( !BusinessPolicy.ValidId( premises ) || records.Values.Any( r => r.Premises == premises ) ) return DrnBusinessRefusal.NotPropertyOwner;
		return DrnBusinessRefusal.None;
	}

	/// <summary>A fresh id for a founded business: "biz.b&lt;account&gt;".</summary>
	internal string NextFoundedId => $"biz.b{nextAccount}";

	internal DrnBusinessRefusal Found( long founder, string founderName, string name, BusinessTypeTemplate type, string premises,
		BusinessPolicy policy, long unix, out string id )
	{
		id = null;
		var refusal = CanFound( founder, name, type, premises, policy );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		id = NextFoundedId;
		var record = new BusinessRecord( BusinessRecord.CurrentVersion, id, name, type.Id, nextAccount, founder,
			DrnBusinessRules.CleanName( founderName ) ?? "Owner", premises, true,
			type.Group == DrnBusinessGroup.Store ? policy.OwnerMarkupDefault : 0, true, RolesFrom( type ), Array.Empty<BusinessMember>(), 0 );
		if ( !Commit( null, record ) ) { id = null; return DrnBusinessRefusal.Unavailable; }
		Log( id, DrnBusinessLogKind.Founded, 0, founder, record.OwnerName, type.Name, unix );
		return DrnBusinessRefusal.None;
	}

	// ---------------------------------------------------------------- staff

	private DrnBusinessRefusal Actor( string id, long actor, long cityHead, DrnBusinessPermission needed, out BusinessRecord record, out BusinessRole role )
	{
		record = Get( id );
		role = null;
		if ( !Loaded ) return DrnBusinessRefusal.Unavailable;
		if ( record is null ) return broken.Contains( id ?? "" ) ? DrnBusinessRefusal.Unavailable : DrnBusinessRefusal.NoBusiness;
		role = RoleOf( record, actor, cityHead );
		if ( role is null ) return record.CityOwned && needed != DrnBusinessPermission.None ? DrnBusinessRefusal.CityOwned : DrnBusinessRefusal.NotMember;
		return needed == DrnBusinessPermission.None || DrnBusinessRules.Has( role.Permissions, needed )
			? DrnBusinessRefusal.None : DrnBusinessRefusal.NoPermission;
	}

	internal DrnBusinessRefusal Invite( string id, long actor, string actorName, long cityHead, long target, string roleId,
		BusinessPolicy policy, long unix )
	{
		var refusal = Actor( id, actor, cityHead, DrnBusinessPermission.Hire, out var record, out var mine );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( record.Role( roleId ) is not { } role || role.Rank == DrnBusinessRules.OwnerRank ) return DrnBusinessRefusal.InvalidRole;
		if ( !DrnBusinessRules.Outranks( mine.Rank, role.Rank ) ) return DrnBusinessRefusal.NoPermission;
		if ( target <= 0 || target == actor ) return DrnBusinessRefusal.NotOnline;
		if ( RoleOf( record, target, cityHead ) is not null ) return DrnBusinessRefusal.AlreadyEmployed;
		if ( MembershipsOf( target ).Count() >= policy.MaxMembershipsPerPlayer ) return DrnBusinessRefusal.AlreadyEmployed;
		if ( record.Filled( roleId ) >= role.Seats ) return DrnBusinessRefusal.RoleFull;
		invites.RemoveAll( i => i.Business == id && i.Target == target );
		invites.Add( new( id, target, roleId, actor, DrnBusinessRules.CleanName( actorName ) ?? "", unix + policy.InviteSeconds ) );
		return DrnBusinessRefusal.None;
	}

	internal BusinessInvite OpenInvite( string id, long target, long unix ) =>
		invites.FirstOrDefault( i => i.Business == id && i.Target == target && i.Expires > unix );

	internal void ExpireInvites( long unix ) => invites.RemoveAll( i => i.Expires <= unix || !records.ContainsKey( i.Business ) );

	internal DrnBusinessRefusal Accept( string id, long target, string targetName, long cityHead, BusinessPolicy policy, long unix )
	{
		if ( OpenInvite( id, target, unix ) is not { } invite ) return DrnBusinessRefusal.NoInvite;
		invites.Remove( invite );
		if ( Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		if ( RoleOf( record, target, cityHead ) is not null || MembershipsOf( target ).Count() >= policy.MaxMembershipsPerPlayer )
			return DrnBusinessRefusal.AlreadyEmployed;
		// The inviter must still be allowed to hire into that role now.
		if ( RoleOf( record, invite.From, cityHead ) is not { } from || !DrnBusinessRules.Has( from.Permissions, DrnBusinessPermission.Hire )
			|| record.Role( invite.RoleId ) is not { } role || !DrnBusinessRules.Outranks( from.Rank, role.Rank ) ) return DrnBusinessRefusal.NoInvite;
		if ( record.Filled( role.Id ) >= role.Seats ) return DrnBusinessRefusal.RoleFull;
		var name = DrnBusinessRules.CleanName( targetName ) ?? "Employee";
		if ( !Commit( record, record with { Members = record.Members.Append( new BusinessMember( target, role.Id, name ) ).ToArray() } ) )
			return DrnBusinessRefusal.Unavailable;
		Log( id, DrnBusinessLogKind.Hired, 0, target, name, role.Name, unix );
		return DrnBusinessRefusal.None;
	}

	/// <summary>
	/// Join a city-owned business's open role (<paramref name="openRole"/>, from its type) without an invite, within its
	/// seats and the membership cap. NotAllowedType once a player owns the business: then hiring is the owner's.
	/// </summary>
	internal DrnBusinessRefusal Join( string id, long target, string targetName, long cityHead, string openRole, BusinessPolicy policy, long unix )
	{
		if ( Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		if ( !record.CityOwned ) return DrnBusinessRefusal.NotAllowedType;
		if ( string.IsNullOrEmpty( openRole ) || record.Role( openRole ) is not { } role || role.Rank == DrnBusinessRules.OwnerRank )
			return DrnBusinessRefusal.InvalidRole;
		if ( target <= 0 ) return DrnBusinessRefusal.NotOnline;
		if ( RoleOf( record, target, cityHead ) is not null || MembershipsOf( target ).Count() >= policy.MaxMembershipsPerPlayer )
			return DrnBusinessRefusal.AlreadyEmployed;
		if ( record.Filled( role.Id ) >= role.Seats ) return DrnBusinessRefusal.RoleFull;
		var name = DrnBusinessRules.CleanName( targetName ) ?? "Employee";
		if ( !Commit( record, record with { Members = record.Members.Append( new BusinessMember( target, role.Id, name ) ).ToArray() } ) )
			return DrnBusinessRefusal.Unavailable;
		invites.RemoveAll( i => i.Business == id && i.Target == target );
		Log( id, DrnBusinessLogKind.Hired, 0, target, name, role.Name, unix );
		return DrnBusinessRefusal.None;
	}

	internal DrnBusinessRefusal Decline( string id, long target, long unix )
	{
		if ( OpenInvite( id, target, unix ) is not { } invite ) return DrnBusinessRefusal.NoInvite;
		invites.Remove( invite );
		return DrnBusinessRefusal.None;
	}

	private DrnBusinessRefusal Remove( BusinessRecord record, long target, DrnBusinessLogKind kind, long actor, long unix )
	{
		var member = record.Member( target );
		if ( !Commit( record, record with { Members = record.Members.Where( m => m.Account != target ).ToArray() } ) )
			return DrnBusinessRefusal.Unavailable;
		SetDuty( record.Id, target, false, realNow(), unix );
		Log( record.Id, kind, 0, target, member?.Name ?? "", "", unix );
		return DrnBusinessRefusal.None;
	}

	internal DrnBusinessRefusal Fire( string id, long actor, long cityHead, long target, long unix )
	{
		var refusal = Actor( id, actor, cityHead, DrnBusinessPermission.Fire, out var record, out var mine );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( record.Member( target ) is not { } member ) return DrnBusinessRefusal.NotMember;
		if ( !DrnBusinessRules.Outranks( mine.Rank, record.Role( member.RoleId ).Rank ) ) return DrnBusinessRefusal.NoPermission;
		return Remove( record, target, DrnBusinessLogKind.Fired, actor, unix );
	}

	internal DrnBusinessRefusal Quit( string id, long actor, long unix )
	{
		if ( Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		if ( record.Member( actor ) is null ) return record.Owner == actor ? DrnBusinessRefusal.InvalidRole : DrnBusinessRefusal.NotMember;
		return Remove( record, actor, DrnBusinessLogKind.Quit, actor, unix );
	}

	internal DrnBusinessRefusal SetRole( string id, long actor, long cityHead, long target, string roleId, long unix )
	{
		var refusal = Actor( id, actor, cityHead, DrnBusinessPermission.Hire, out var record, out var mine );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( record.Member( target ) is not { } member ) return DrnBusinessRefusal.NotMember;
		if ( record.Role( roleId ) is not { } role || role.Rank == DrnBusinessRules.OwnerRank ) return DrnBusinessRefusal.InvalidRole;
		if ( !DrnBusinessRules.Outranks( mine.Rank, role.Rank ) || !DrnBusinessRules.Outranks( mine.Rank, record.Role( member.RoleId ).Rank ) )
			return DrnBusinessRefusal.NoPermission;
		if ( member.RoleId == roleId ) return DrnBusinessRefusal.None;
		if ( record.Filled( roleId ) >= role.Seats ) return DrnBusinessRefusal.RoleFull;
		var members = record.Members.Select( m => m.Account == target ? m with { RoleId = roleId } : m ).ToArray();
		if ( !Commit( record, record with { Members = members } ) ) return DrnBusinessRefusal.Unavailable;
		Log( id, DrnBusinessLogKind.RoleChanged, 0, target, member.Name, role.Name, unix );
		return DrnBusinessRefusal.None;
	}

	// ---------------------------------------------------------------- department heads

	internal const string CityHallType = "gov.cityhall";

	/// <summary>
	/// The Mayor appoints <paramref name="target"/> head of a city department (its rank-0 role, held next to the Mayor).
	/// A member of the department is promoted; a sitting head is replaced. The head survives a new Mayor, who may dismiss them.
	/// </summary>
	internal DrnBusinessRefusal Appoint( string id, long mayor, long cityHead, long target, string targetName, BusinessPolicy policy, long unix )
	{
		if ( !Loaded ) return DrnBusinessRefusal.Unavailable;
		if ( Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		if ( mayor <= 0 || mayor != cityHead ) return DrnBusinessRefusal.NotMayor;
		// City Hall's head role is the Mayor's own office: nobody is appointed to it.
		if ( !IsGovernmentHeaded( record ) || record.Type == CityHallType ) return DrnBusinessRefusal.NotAllowedType;
		if ( target <= 0 || target == mayor ) return DrnBusinessRefusal.AlreadyEmployed;
		var current = record.Head;
		if ( current?.Account == target ) return DrnBusinessRefusal.None;
		var promoted = record.Member( target );
		if ( promoted is null && MembershipsOf( target ).Count() >= policy.MaxMembershipsPerPlayer ) return DrnBusinessRefusal.AlreadyEmployed;
		var head = record.OwnerRole;
		var name = DrnBusinessRules.CleanName( targetName ) ?? promoted?.Name ?? "Head";
		var members = record.Members.Where( m => m.Account != target && m.Account != current?.Account )
			.Append( new BusinessMember( target, head.Id, name ) ).ToArray();
		if ( !Commit( record, record with { Members = members } ) ) return DrnBusinessRefusal.Unavailable;
		if ( current is not null )
		{
			SetDuty( id, current.Account, false, realNow(), unix );
			Log( id, DrnBusinessLogKind.Fired, 0, current.Account, current.Name, $"{head.Name} (replaced by the Mayor)", unix );
		}
		Log( id, promoted is null ? DrnBusinessLogKind.Hired : DrnBusinessLogKind.RoleChanged, 0, target, name, $"{head.Name} (appointed by the Mayor)", unix );
		return DrnBusinessRefusal.None;
	}

	/// <summary>The Mayor removes a department's appointed head (they leave the department; the Mayor heads it alone).</summary>
	internal DrnBusinessRefusal Dismiss( string id, long mayor, long cityHead, long unix )
	{
		if ( !Loaded ) return DrnBusinessRefusal.Unavailable;
		if ( Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		if ( mayor <= 0 || mayor != cityHead ) return DrnBusinessRefusal.NotMayor;
		if ( !IsGovernmentHeaded( record ) ) return DrnBusinessRefusal.NotAllowedType;
		if ( record.Head is not { } head ) return DrnBusinessRefusal.NotMember;
		return Remove( record, head.Account, DrnBusinessLogKind.Fired, mayor, unix );
	}

	internal const int MaxWage = 100_000;

	internal DrnBusinessRefusal EditRole( string id, long actor, long cityHead, string roleId, int cutPercent, int wage, int seats, long unix )
	{
		var refusal = Actor( id, actor, cityHead, DrnBusinessPermission.Roles, out var record, out var mine );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( record.Role( roleId ) is not { } role ) return DrnBusinessRefusal.InvalidRole;
		// The head role of a city department is the Mayor's to pay (one seat, for the appointed head); every other
		// rank-0 role is the owner's own and carries no wage.
		var headPay = role.Rank == DrnBusinessRules.OwnerRank && IsGovernmentHeaded( record ) && actor == cityHead && cityHead > 0;
		if ( role.Rank == DrnBusinessRules.OwnerRank && !headPay ) return DrnBusinessRefusal.InvalidRole;
		if ( !headPay && !DrnBusinessRules.Outranks( mine.Rank, role.Rank ) ) return DrnBusinessRefusal.NoPermission;
		if ( headPay && seats != 1 ) return DrnBusinessRefusal.OutOfBounds;
		if ( cutPercent is < 0 or > 100 || wage is < 0 or > MaxWage || seats < Math.Max( 1, record.Filled( roleId ) ) || seats > DrnBusinessRules.MaxSeats )
			return DrnBusinessRefusal.OutOfBounds;
		var roles = record.Roles.Select( r => r.Id == roleId ? r with { CutPercent = cutPercent, Wage = wage, Seats = seats } : r ).ToArray();
		if ( !Commit( record, record with { Roles = roles } ) ) return DrnBusinessRefusal.Unavailable;
		Log( id, DrnBusinessLogKind.RoleEdited, 0, actor, "", $"{role.Name}: {cutPercent}% cut, ${wage} wage, {seats} seats", unix );
		return DrnBusinessRefusal.None;
	}

	/// <summary>Markup (stores, owned only, within the owner bounds) and open or closed.</summary>
	internal DrnBusinessRefusal Settings( string id, long actor, long cityHead, int markupPercent, bool open, BusinessPolicy policy, long unix )
	{
		var refusal = Actor( id, actor, cityHead, DrnBusinessPermission.Settings, out var record, out _ );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		var store = GroupOf?.Invoke( record.Type ) is DrnBusinessGroup.Store;
		if ( store && record.CityOwned && markupPercent != record.MarkupPercent ) return DrnBusinessRefusal.CityOwned;
		if ( store && !record.CityOwned && (markupPercent < policy.OwnerMarkupMin || markupPercent > policy.OwnerMarkupMax) )
			return DrnBusinessRefusal.OutOfBounds;
		if ( !store && markupPercent != record.MarkupPercent ) return DrnBusinessRefusal.OutOfBounds;
		if ( markupPercent == record.MarkupPercent && open == record.Open ) return DrnBusinessRefusal.None;
		if ( !Commit( record, record with { MarkupPercent = markupPercent, Open = open } ) ) return DrnBusinessRefusal.Unavailable;
		Log( id, DrnBusinessLogKind.Settings, 0, actor, "", $"{(open ? "Open" : "Closed")}, {markupPercent}% markup", unix );
		return DrnBusinessRefusal.None;
	}

	/// <summary>Set the fee of one of the type's services, within its bounds (Prices permission).</summary>
	internal DrnBusinessRefusal SetFee( string id, long actor, long cityHead, BusinessTypeTemplate type, string serviceId, int fee, long unix )
	{
		var refusal = Actor( id, actor, cityHead, DrnBusinessPermission.Prices, out var record, out _ );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( type?.Service( serviceId ) is not { } service ) return DrnBusinessRefusal.NotAllowedType;
		if ( fee < service.MinFee || fee > service.MaxFee ) return DrnBusinessRefusal.OutOfBounds;
		if ( record.FeeFor( service ) == fee ) return DrnBusinessRefusal.None;
		var fees = new Dictionary<string, int>( record.Fees ?? new Dictionary<string, int>(), StringComparer.Ordinal ) { [service.Id] = fee };
		foreach ( var stale in fees.Keys.Where( k => type.Service( k ) is null ).ToArray() ) fees.Remove( stale );
		if ( !Commit( record, record with { Fees = fees } ) ) return DrnBusinessRefusal.Unavailable;
		Log( id, DrnBusinessLogKind.Settings, 0, actor, "", $"{service.Name} fee ${fee}", unix );
		return DrnBusinessRefusal.None;
	}

	/// <summary>Permission check without a change, for sales, services, stock and withdrawals.</summary>
	internal DrnBusinessRefusal Check( string id, long actor, long cityHead, DrnBusinessPermission needed, out BusinessRecord record, out BusinessRole role ) =>
		Actor( id, actor, cityHead, needed, out record, out role );

	// ---------------------------------------------------------------- duty

	internal bool OnDuty( string id, long account ) => duty.TryGetValue( id, out var set ) && set.ContainsKey( account );
	internal IReadOnlyCollection<long> OnDutyIn( string id ) => duty.TryGetValue( id, out var set ) ? set.Keys : Array.Empty<long>();
	internal IEnumerable<(string Business, long Account)> AllOnDuty() => duty.SelectMany( d => d.Value.Keys.Select( a => (d.Key, a) ) );

	/// <summary>Set duty. The caller checked membership, premises and that the business is open.</summary>
	internal bool SetDuty( string id, long account, bool on, double real, long unix )
	{
		if ( on )
		{
			if ( !duty.TryGetValue( id, out var set ) ) duty[id] = set = new();
			if ( !set.TryAdd( account, real ) ) return false;
			Log( id, DrnBusinessLogKind.OnDuty, 0, account, NameOf( id, account ), "", unix );
			return true;
		}
		if ( !duty.TryGetValue( id, out var current ) || !current.Remove( account ) ) return false;
		if ( current.Count == 0 ) { duty.Remove( id ); lastStaffLeft[id] = real; }
		Log( id, DrnBusinessLogKind.OffDuty, 0, account, NameOf( id, account ), "", unix );
		return true;
	}

	/// <summary>
	/// True when a committed change to <paramref name="job"/> ends a shift whose role's job is <paramref name="roleJob"/>
	/// (null when the role has none): any other job does, Citizen included. Only the role's own job keeps the shift.
	/// </summary>
	internal static bool JobChangeEndsDuty( string roleJob, string job ) => job != roleJob;

	/// <summary>
	/// True when being marked away ends a shift. A worker still holding the role's own job keeps it: Activities returns away
	/// players to Citizen (which ends the shift) unless the server owner's settings let that job stay.
	/// </summary>
	internal static bool AwayEndsDuty( string roleJob, string job ) => roleJob is null || job != roleJob;

	/// <summary>Take <paramref name="account"/> off duty everywhere (disconnect, death, job change).</summary>
	internal void EndDuty( long account, double real, long unix )
	{
		foreach ( var id in duty.Where( d => d.Value.ContainsKey( account ) ).Select( d => d.Key ).ToArray() )
			SetDuty( id, account, false, real, unix );
	}

	internal string NameOf( string id, long account ) => Get( id ) is { } r
		? (r.Owner == account ? r.OwnerName : r.Member( account )?.Name ?? "") : "";

	/// <summary>Who serves customers: staff on duty, the grace period after the last left, the NPC, or nobody.</summary>
	internal DrnBusinessStaffing Staffing( BusinessRecord record, BusinessTypeTemplate type, double real, int graceSeconds )
	{
		if ( record is null || !record.Open ) return DrnBusinessStaffing.Closed;
		if ( OnDutyIn( record.Id ).Count > 0 ) return DrnBusinessStaffing.Staff;
		if ( lastStaffLeft.TryGetValue( record.Id, out var left ) && real - left < graceSeconds ) return DrnBusinessStaffing.Grace;
		return type?.NpcFallback == true ? DrnBusinessStaffing.Npc : DrnBusinessStaffing.Closed;
	}

	// ---------------------------------------------------------------- sites

	/// <summary>Where staff go on duty and customers find the business (Stores, Server or config place it).</summary>
	internal void SetSite( string id, double x, double y, double z, int radius ) => sites[id] = (x, y, z, radius);
	internal bool TryGetSite( string id, out (double X, double Y, double Z, int Radius) site ) => sites.TryGetValue( id, out site );
	internal void ClearSite( string id ) => sites.Remove( id );

	// ---------------------------------------------------------------- log

	internal void Log( string id, DrnBusinessLogKind kind, long amount, long actor, string actorName, string detail, long unix )
	{
		if ( id is null ) return;
		if ( !logs.TryGetValue( id, out var list ) ) logs[id] = list = new();
		list.AddFirst( new DrnBusinessLogRow( kind, amount, actor, DrnBusinessWire.Text( actorName ?? "" ), DrnBusinessWire.Text( detail ?? "" ), unix ) );
		while ( list.Count > LogRows ) list.RemoveLast();
		if ( kind is DrnBusinessLogKind.Sale or DrnBusinessLogKind.Service or DrnBusinessLogKind.NpcSale && amount > 0 )
		{
			var day = unix / 86400;
			var current = salesToday.GetValueOrDefault( id );
			salesToday[id] = (day, (current.Day == day ? current.Amount : 0) + amount);
		}
	}

	internal IReadOnlyList<DrnBusinessLogRow> LogOf( string id, int count ) =>
		logs.TryGetValue( id ?? "", out var list ) ? list.Take( Math.Clamp( count, 0, LogRows ) ).ToArray() : Array.Empty<DrnBusinessLogRow>();

	internal long SalesToday( string id, long unix ) =>
		salesToday.TryGetValue( id ?? "", out var s ) && s.Day == unix / 86400 ? s.Amount : 0;
}
