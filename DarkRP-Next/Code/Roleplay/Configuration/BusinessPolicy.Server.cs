using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>One role of a business type template. Rank 0 is the owner role (CEO, Chief, Owner).</summary>
internal sealed record BusinessRoleTemplate( string Id, string Name, int Rank, DrnBusinessPermission Permissions,
	int CutPercent, int Wage, int Seats, string JobId );

/// <summary>A paid service of a business type (treatment, revive, repair, fare). The owner sets the fee within Min..Max.</summary>
internal sealed record BusinessServiceTemplate( string Id, string Name, int Fee, int MinFee, int MaxFee );

/// <summary>A business type: group, roles, paid services and what the city does for it.</summary>
internal sealed record BusinessTypeTemplate( string Id, string Name, DrnBusinessGroup Group, bool Foundable, bool NpcFallback,
	string NpcOutfit, bool CityFundable, IReadOnlyList<BusinessRoleTemplate> Roles, IReadOnlyList<string> Offers,
	IReadOnlyList<BusinessServiceTemplate> Services = null, string OpenRole = null )
{
	/// <summary>The role a player may join without an invite while the city owns the business (couriers, drivers); null for none.</summary>
	internal BusinessRoleTemplate Open => string.IsNullOrEmpty( OpenRole ) ? null : Roles.FirstOrDefault( r => r.Id == OpenRole && r.Rank != DrnBusinessRules.OwnerRank );

	internal BusinessRoleTemplate Owner => Roles.First( r => r.Rank == DrnBusinessRules.OwnerRank );
	internal IReadOnlyList<BusinessServiceTemplate> ServiceList => Services ?? Array.Empty<BusinessServiceTemplate>();
	internal BusinessServiceTemplate Service( string id ) => ServiceList.FirstOrDefault( s => s.Id == id );
}

/// <summary>A business the server always has (Hospital, Police...). Premises is a property group ("pack.group") or empty.</summary>
internal sealed record BusinessSeed( string Id, string Name, string Type, string Premises );

/// <summary>
/// Business settings (<c>darkrp/business.json</c>): business types and their default roles, cuts and wages, the
/// city-run businesses, markups, the NPC grace period, founding fee and caps. Every field is optional; a type or
/// seed given in the file replaces the default with the same id, and adds a new one otherwise.
/// </summary>
internal sealed class BusinessPolicy
{
	/// <summary>
	/// The built-in policy (no darkrp/business.json). Built on first use, never in a static initializer: static fields
	/// initialise in text order, so an instance made here would read <see cref="DefaultTypes"/> and <see cref="DefaultSeeds"/>
	/// (declared below) as null; that was the "Businesses unavailable" start-up null on a fresh dedicated server.
	/// </summary>
	internal static BusinessPolicy Defaults => defaults ??= new();
	private static BusinessPolicy defaults;

	internal bool Enabled { get; private set; } = true;
	/// <summary>An NPC in an unowned store sells at base + this percent; the markup goes to the city treasury.</summary>
	internal int CityMarkupPercent { get; private set; } = 25;
	internal int OwnerMarkupMin { get; private set; } = 0;
	internal int OwnerMarkupMax { get; private set; } = 75;
	/// <summary>The markup a newly owned store starts with.</summary>
	internal int OwnerMarkupDefault { get; private set; } = 25;
	/// <summary>Seconds after the last staff member leaves duty before the NPC returns.</summary>
	internal int GraceSeconds { get; private set; } = 60;
	internal int RegistrationFee { get; private set; } = 5000;
	/// <summary>Custom businesses one player may found.</summary>
	internal int MaxFoundedPerPlayer { get; private set; } = 1;
	/// <summary>Businesses one player may work for at once (owning counts).</summary>
	internal int MaxMembershipsPerPlayer { get; private set; } = 2;
	internal int InviteSeconds { get; private set; } = 120;
	/// <summary>How far from a business site a player may go on duty, in world units.</summary>
	internal int DutyRadius { get; private set; } = 1200;
	/// <summary>Seconds between pay ticks for wages and funding. 0 follows the salary interval (300 when there is none).</summary>
	internal int PayIntervalSeconds { get; private set; } = 0;
	/// <summary>Seconds between requests from one player.</summary>
	internal int RequestIntervalMs { get; private set; } = 250;

	internal IReadOnlyList<BusinessTypeTemplate> Types { get; private set; } = DefaultTypes;
	internal IReadOnlyList<BusinessSeed> Seeds { get; private set; } = DefaultSeeds;

	internal BusinessTypeTemplate Type( string id ) => Types.FirstOrDefault( t => t.Id == id );

	private const DrnBusinessPermission Manager = DrnBusinessPermission.Sell | DrnBusinessPermission.Serve | DrnBusinessPermission.Stock
		| DrnBusinessPermission.Prices | DrnBusinessPermission.Hire | DrnBusinessPermission.Fire | DrnBusinessPermission.ViewAccount
		| DrnBusinessPermission.Build;
	private const DrnBusinessPermission Clerk = DrnBusinessPermission.Sell;
	private const DrnBusinessPermission Medic = DrnBusinessPermission.Serve;

	private static BusinessRoleTemplate R( string id, string name, int rank, DrnBusinessPermission p, int cut, int wage, int seats, string job = "" ) =>
		new( id, name, rank, rank == 0 ? DrnBusinessPermission.All : p, cut, wage, seats, job );

	private static BusinessServiceTemplate S( string id, string name, int fee, int min, int max ) => new( id, name, fee, min, max );

	private static BusinessTypeTemplate Store( string id, string name, string outfit, params string[] offers ) =>
		new( id, name, DrnBusinessGroup.Store, true, true, outfit, false, new[]
		{
			R( "owner", "Owner", 0, DrnBusinessPermission.All, 0, 0, 1 ),
			R( "manager", "Manager", 1, Manager, 15, 0, 2 ),
			R( "clerk", "Clerk", 2, Clerk, 10, 0, 6 )
		}, offers );

	internal static readonly IReadOnlyList<BusinessTypeTemplate> DefaultTypes = new[]
	{
		Store( "store.gun", "Gun dealer", "clerk", "weapons" ),
		Store( "store.car", "Car dealer", "clerk", "vehicles" ),
		Store( "store.general", "General store", "clerk", "food", "drink", "goods" ),
		Store( "store.hardware", "Hardware store", "clerk", "tools", "goods" ),
		Store( "store.armour", "Armour store", "clerk", "armor" ),
		new BusinessTypeTemplate( "medical.hospital", "Hospital", DrnBusinessGroup.Medical, false, true, "doctor", true, new[]
		{
			R( "ceo", "CEO", 0, DrnBusinessPermission.All, 0, 0, 1 ),
			R( "doctor", "Doctor", 1, Medic | DrnBusinessPermission.Prices, 40, 60, 4 ),
			R( "nurse", "Nurse", 2, Medic, 30, 40, 6 ),
			R( "receptionist", "Receptionist", 3, Clerk, 10, 25, 2 )
		}, new[] { "heal", "revive", "treat" },
			new[] { S( "heal", "Heal", 50, 10, 250 ), S( "treat", "Treatment", 100, 25, 500 ), S( "revive", "Revive", 250, 50, 1000 ) }, "nurse" ),
		new BusinessTypeTemplate( "medical.ems", "EMS", DrnBusinessGroup.Medical, false, true, "paramedic", true, new[]
		{
			R( "chief", "Chief", 0, DrnBusinessPermission.All, 0, 0, 1 ),
			R( "paramedic", "Paramedic", 1, Medic, 40, 40, 6 )
		}, new[] { "revive", "callout" },
			new[] { S( "callout", "Call-out", 150, 25, 750 ), S( "revive", "Revive", 250, 50, 1000 ) }, "paramedic" ),
		new BusinessTypeTemplate( "gov.police", "Police Department", DrnBusinessGroup.Government, false, false, "", true, new[]
		{
			R( "chief", "Chief of Police", 0, DrnBusinessPermission.All, 0, 0, 1, "drn.police" ),
			R( "officer", "Officer", 1, Medic, 0, 60, 8, "drn.police" )
		}, new[] { "patrol", "fines" } ),
		new BusinessTypeTemplate( "gov.cityhall", "City Hall", DrnBusinessGroup.Government, false, true, "greeter", true, new[]
		{
			R( "mayor", "Mayor", 0, DrnBusinessPermission.All, 0, 0, 1 ),
			R( "staff", "Mayor's staff", 1, Medic, 0, 40, 3 )
		}, new[] { "permits" } ),
		new BusinessTypeTemplate( "service.mechanic", "Mechanic", DrnBusinessGroup.Service, true, true, "mechanic", true, new[]
		{
			R( "owner", "Owner", 0, DrnBusinessPermission.All, 0, 0, 1 ),
			R( "manager", "Manager", 1, Manager, 20, 0, 1 ),
			R( "mechanic", "Mechanic", 2, Medic, 35, 0, 4 )
		}, new[] { "repair", "refuel" }, new[] { S( "repair", "Repair", 200, 50, 1000 ), S( "refuel", "Refuel", 40, 10, 300 ) }, "mechanic" ),
		new BusinessTypeTemplate( "service.taxi", "Taxi company", DrnBusinessGroup.Service, true, false, "", true, new[]
		{
			R( "owner", "Owner", 0, DrnBusinessPermission.All, 0, 0, 1 ),
			R( "dispatcher", "Dispatcher", 1, Manager, 10, 0, 1 ),
			R( "driver", "Driver", 2, Medic, 60, 0, 6 )
		}, new[] { "fare" }, new[] { S( "fare", "Fare", 50, 10, 300 ) }, "driver" ),
		new BusinessTypeTemplate( "service.courier", "Courier company", DrnBusinessGroup.Service, true, true, "dispatcher", true, new[]
		{
			R( "owner", "Owner", 0, DrnBusinessPermission.All, 0, 0, 1 ),
			R( "dispatcher", "Dispatcher", 1, Manager, 10, 0, 1 ),
			R( "courier", "Courier", 2, Medic, 50, 0, 8, "drn.courier" )
		}, new[] { "delivery" }, new[] { S( "delivery", "Delivery", 75, 10, 400 ) }, "courier" ),
	};

	internal static readonly IReadOnlyList<BusinessSeed> DefaultSeeds = new[]
	{
		new BusinessSeed( "drn.hospital", "City Hospital", "medical.hospital", "" ),
		new BusinessSeed( "drn.ems", "City EMS", "medical.ems", "" ),
		new BusinessSeed( "drn.police", "Police Department", "gov.police", "" ),
		new BusinessSeed( "drn.cityhall", "City Hall", "gov.cityhall", "" ),
		new BusinessSeed( "drn.mechanic", "Downtown Garage", "service.mechanic", "" ),
		new BusinessSeed( "drn.taxi", "City Cabs", "service.taxi", "" ),
		new BusinessSeed( "drn.courier", "City Couriers", "service.courier", "" ),
	};

	internal static bool ValidId( string id ) => id is { Length: >= 3 and <= 48 }
		&& id.Split( '.' ) is [var pack, var name]
		&& new[] { pack, name }.All( p => p.Length is >= 1 and <= 24 && p[0] is >= 'a' and <= 'z'
			&& p.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' ) );

	internal static bool ValidServiceId( string id ) => ValidRoleId( id );

	private static bool ValidRoleId( string id ) => id is { Length: >= 1 and <= 24 } && id[0] is >= 'a' and <= 'z'
		&& id.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' );

	private static string Text( JsonElement value, string name, int max )
	{
		if ( value.ValueKind != JsonValueKind.String || value.GetString() is not { } text || !PolicyValidation.Plain( text, 1, max ) )
			throw new JsonException( $"{name} must be text of 1 to {max} characters." );
		return text;
	}

	private static bool Bool( JsonElement value, string name ) =>
		value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw new JsonException( $"{name} must be a boolean." );

	private static int Int( JsonElement value, string name, int min, int max ) =>
		value.ValueKind == JsonValueKind.Number && value.TryGetInt32( out var v ) && v >= min && v <= max ? v
		: throw new JsonException( $"{name} must be an integer from {min} to {max}." );

	private static IEnumerable<JsonProperty> Fields( JsonElement value, string what )
	{
		if ( value.ValueKind != JsonValueKind.Object ) throw new JsonException( $"Expected a {what} object." );
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in value.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( $"Duplicate {what} field {field.Name}." );
			yield return field;
		}
	}

	private static DrnBusinessPermission Permissions( JsonElement value )
	{
		if ( value.ValueKind != JsonValueKind.Array ) throw new JsonException( "Permissions must be a list of names." );
		var result = DrnBusinessPermission.None;
		foreach ( var item in value.EnumerateArray() )
		{
			var name = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
			if ( name is null || name == nameof( DrnBusinessPermission.None ) || !Enum.TryParse<DrnBusinessPermission>( name, false, out var p )
				|| !Enum.IsDefined( typeof( DrnBusinessPermission ), p ) ) throw new JsonException( $"Unknown permission {name}." );
			result |= p;
		}
		return result;
	}

	private static BusinessRoleTemplate ParseRole( JsonElement value )
	{
		string id = null, name = null, job = "";
		int? rank = null;
		int cut = 0, wage = 0, seats = 1;
		var permissions = DrnBusinessPermission.None;
		foreach ( var f in Fields( value, "role" ) )
			switch ( f.Name )
			{
				case "Id": id = f.Value.GetString(); if ( !ValidRoleId( id ) ) throw new JsonException( "Role Id must be lowercase letters, digits or _." ); break;
				case "Name": name = Text( f.Value, "Role Name", DrnBusinessRules.MaxNameLength ); break;
				case "Rank": rank = Int( f.Value, "Rank", 0, DrnBusinessRules.MaxRoles - 1 ); break;
				case "Permissions": permissions = Permissions( f.Value ); break;
				case "CutPercent": cut = Int( f.Value, "CutPercent", 0, 100 ); break;
				case "Wage": wage = Int( f.Value, "Wage", 0, 100_000 ); break;
				case "Seats": seats = Int( f.Value, "Seats", 1, DrnBusinessRules.MaxSeats ); break;
				case "JobId": job = f.Value.ValueKind == JsonValueKind.String && AddonMetadata.ValidId( f.Value.GetString() ) ? f.Value.GetString()
					: throw new JsonException( "JobId must be a job id such as drn.courier." ); break;
				default: throw new JsonException( $"Unknown role field {f.Name}." );
			}
		if ( id is null || name is null || rank is null ) throw new JsonException( "A role needs Id, Name and Rank." );
		return R( id, name, rank.Value, permissions, cut, wage, rank == 0 ? 1 : seats, job );
	}

	private static BusinessTypeTemplate ParseType( JsonElement value )
	{
		string id = null, name = null, outfit = "", open = null;
		DrnBusinessGroup? group = null;
		bool foundable = false, npc = false, fundable = false;
		BusinessRoleTemplate[] roles = null;
		string[] offers = Array.Empty<string>();
		BusinessServiceTemplate[] services = Array.Empty<BusinessServiceTemplate>();
		foreach ( var f in Fields( value, "business type" ) )
			switch ( f.Name )
			{
				case "Id": id = f.Value.GetString(); if ( !ValidId( id ) ) throw new JsonException( "Type Id must look like store.gun." ); break;
				case "Name": name = Text( f.Value, "Type Name", DrnBusinessRules.MaxNameLength ); break;
				case "Group":
					group = f.Value.ValueKind == JsonValueKind.String && Enum.TryParse<DrnBusinessGroup>( f.Value.GetString(), false, out var g )
						&& Enum.IsDefined( typeof( DrnBusinessGroup ), g ) ? g : throw new JsonException( "Group must be Store, Medical, Service or Government." );
					break;
				case "Foundable": foundable = Bool( f.Value, "Foundable" ); break;
				case "NpcFallback": npc = Bool( f.Value, "NpcFallback" ); break;
				case "NpcOutfit": outfit = f.Value.ValueKind == JsonValueKind.String && f.Value.GetString() is { Length: <= 32 } o ? o : throw new JsonException( "NpcOutfit must be short text." ); break;
				case "CityFundable": fundable = Bool( f.Value, "CityFundable" ); break;
				case "Roles":
					if ( f.Value.ValueKind != JsonValueKind.Array ) throw new JsonException( "Roles must be a list." );
					roles = f.Value.EnumerateArray().Select( ParseRole ).ToArray();
					break;
				case "Offers":
					if ( f.Value.ValueKind != JsonValueKind.Array ) throw new JsonException( "Offers must be a list of words." );
					offers = f.Value.EnumerateArray().Select( x => x.ValueKind == JsonValueKind.String && ValidRoleId( x.GetString() ) ? x.GetString()
						: throw new JsonException( "Each offer is a lowercase word." ) ).Distinct().ToArray();
					break;
				case "Services":
					if ( f.Value.ValueKind != JsonValueKind.Array ) throw new JsonException( "Services must be a list." );
					services = f.Value.EnumerateArray().Select( ParseService ).ToArray();
					if ( services.Length > MaxServices || services.Select( s => s.Id ).Distinct().Count() != services.Length )
						throw new JsonException( $"Services: at most {MaxServices}, each with its own Id." );
					break;
				case "OpenRole": open = f.Value.ValueKind == JsonValueKind.String && ValidRoleId( f.Value.GetString() ) ? f.Value.GetString()
					: throw new JsonException( "OpenRole must be a role id such as courier." ); break;
				default: throw new JsonException( $"Unknown business type field {f.Name}." );
			}
		if ( id is null || name is null || group is null || roles is null ) throw new JsonException( "A business type needs Id, Name, Group and Roles." );
		if ( roles.Length is < 1 or > DrnBusinessRules.MaxRoles || roles.Count( r => r.Rank == 0 ) != 1
			|| roles.Select( r => r.Id ).Distinct().Count() != roles.Length )
			throw new JsonException( $"Type {id} needs 1 to {DrnBusinessRules.MaxRoles} roles with unique ids and exactly one Rank 0 role." );
		if ( group == DrnBusinessGroup.Government && foundable ) throw new JsonException( "Government types can't be foundable." );
		if ( open is not null && !roles.Any( r => r.Id == open && r.Rank != 0 ) ) throw new JsonException( $"Type {id}: OpenRole must name one of its roles other than Rank 0." );
		return new( id, name, group.Value, foundable, npc, outfit, fundable, roles.OrderBy( r => r.Rank ).ToArray(), offers, services, open );
	}

	internal const int MaxServices = 8, MaxFee = 100_000;

	private static BusinessServiceTemplate ParseService( JsonElement value )
	{
		string id = null, name = null;
		int? fee = null;
		int min = 0, max = MaxFee;
		foreach ( var f in Fields( value, "service" ) )
			switch ( f.Name )
			{
				case "Id": id = f.Value.GetString(); if ( !ValidRoleId( id ) ) throw new JsonException( "Service Id must be lowercase letters, digits or _." ); break;
				case "Name": name = Text( f.Value, "Service Name", DrnBusinessRules.MaxNameLength ); break;
				case "Fee": fee = Int( f.Value, "Fee", 0, MaxFee ); break;
				case "MinFee": min = Int( f.Value, "MinFee", 0, MaxFee ); break;
				case "MaxFee": max = Int( f.Value, "MaxFee", 0, MaxFee ); break;
				default: throw new JsonException( $"Unknown service field {f.Name}." );
			}
		if ( id is null || name is null || fee is null ) throw new JsonException( "A service needs Id, Name and Fee." );
		if ( min > max || fee < min || fee > max ) throw new JsonException( $"Service {id}: MinFee <= Fee <= MaxFee." );
		return S( id, name, fee.Value, min, max );
	}

	private static BusinessSeed ParseSeed( JsonElement value )
	{
		string id = null, name = null, type = null, premises = "";
		foreach ( var f in Fields( value, "business" ) )
			switch ( f.Name )
			{
				case "Id": id = f.Value.GetString(); if ( !ValidId( id ) ) throw new JsonException( "Business Id must look like drn.hospital." ); break;
				case "Name": name = Text( f.Value, "Business Name", DrnBusinessRules.MaxNameLength ); break;
				case "Type": type = f.Value.GetString(); break;
				case "Premises": premises = f.Value.ValueKind == JsonValueKind.String && (f.Value.GetString() is "" || ValidId( f.Value.GetString() ))
					? f.Value.GetString() : throw new JsonException( "Premises must be a property group such as downtown.clinic, or empty." ); break;
				default: throw new JsonException( $"Unknown business field {f.Name}." );
			}
		if ( id is null || name is null || type is null ) throw new JsonException( "A business needs Id, Name and Type." );
		return new( id, name, type, premises );
	}

	private static IReadOnlyList<T> Merge<T>( IReadOnlyList<T> defaults, IEnumerable<T> given, Func<T, string> key )
	{
		var list = defaults.ToList();
		foreach ( var item in given )
		{
			var at = list.FindIndex( x => key( x ) == key( item ) );
			if ( at >= 0 ) list[at] = item; else list.Add( item );
		}
		return list;
	}

	internal static BusinessPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		var p = new BusinessPolicy();
		var typeIds = new HashSet<string>( StringComparer.Ordinal );
		var seedIds = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var f in Fields( document.RootElement, "business policy" ) )
			switch ( f.Name )
			{
				case nameof( Enabled ): p.Enabled = Bool( f.Value, f.Name ); break;
				case nameof( CityMarkupPercent ): p.CityMarkupPercent = Int( f.Value, f.Name, 0, 200 ); break;
				case nameof( OwnerMarkupMin ): p.OwnerMarkupMin = Int( f.Value, f.Name, 0, 200 ); break;
				case nameof( OwnerMarkupMax ): p.OwnerMarkupMax = Int( f.Value, f.Name, 0, 200 ); break;
				case nameof( OwnerMarkupDefault ): p.OwnerMarkupDefault = Int( f.Value, f.Name, 0, 200 ); break;
				case nameof( GraceSeconds ): p.GraceSeconds = Int( f.Value, f.Name, 0, 3600 ); break;
				case nameof( RegistrationFee ): p.RegistrationFee = Int( f.Value, f.Name, 0, DrnBusinessRules.MaxAmount ); break;
				case nameof( MaxFoundedPerPlayer ): p.MaxFoundedPerPlayer = Int( f.Value, f.Name, 0, 16 ); break;
				case nameof( MaxMembershipsPerPlayer ): p.MaxMembershipsPerPlayer = Int( f.Value, f.Name, 1, 16 ); break;
				case nameof( InviteSeconds ): p.InviteSeconds = Int( f.Value, f.Name, 10, 3600 ); break;
				case nameof( DutyRadius ): p.DutyRadius = Int( f.Value, f.Name, 64, 20000 ); break;
				case nameof( PayIntervalSeconds ): p.PayIntervalSeconds = Int( f.Value, f.Name, 0, 86400 ); break;
				case nameof( RequestIntervalMs ): p.RequestIntervalMs = Int( f.Value, f.Name, 0, 5000 ); break;
				case nameof( Types ):
					if ( f.Value.ValueKind != JsonValueKind.Array ) throw new JsonException( "Types must be a list." );
					var types = f.Value.EnumerateArray().Select( ParseType ).ToArray();
					if ( types.Any( t => !typeIds.Add( t.Id ) ) ) throw new JsonException( "Duplicate business type id." );
					p.Types = Merge( DefaultTypes, types, t => t.Id );
					break;
				case nameof( Seeds ):
					if ( f.Value.ValueKind != JsonValueKind.Array ) throw new JsonException( "Seeds must be a list." );
					var seeds = f.Value.EnumerateArray().Select( ParseSeed ).ToArray();
					if ( seeds.Any( s => !seedIds.Add( s.Id ) ) ) throw new JsonException( "Duplicate business id." );
					p.Seeds = Merge( DefaultSeeds, seeds, s => s.Id );
					break;
				default: throw new JsonException( $"Unknown business policy field {f.Name}." );
			}
		if ( p.OwnerMarkupMin > p.OwnerMarkupMax || p.OwnerMarkupDefault < p.OwnerMarkupMin || p.OwnerMarkupDefault > p.OwnerMarkupMax )
			throw new JsonException( "Need OwnerMarkupMin <= OwnerMarkupDefault <= OwnerMarkupMax." );
		foreach ( var seed in p.Seeds )
			if ( p.Type( seed.Type ) is null ) throw new JsonException( $"Business {seed.Id} names unknown type {seed.Type}." );
		return p;
	}
}

/// <summary>Scene-local reader for <c>darkrp/business.json</c>. Publishes only complete, valid replacements.</summary>
internal sealed class BusinessConfig
{
	internal const string Path = "darkrp/business.json";
	internal BusinessPolicy Current { get; private set; } = BusinessPolicy.Defaults;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != BusinessPolicy.Defaults )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}
			Current = BusinessPolicy.Parse( data.ReadAllText( Path ) );
			error = null;
			return true;
		}
		catch ( JsonException e ) { error = $"Invalid {Path}: {e.Message} Business settings unchanged."; }
		catch ( Exception ) { error = $"Cannot read {Path}. Business settings unchanged."; }
		return false;
	}
}
