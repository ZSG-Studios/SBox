using System.Text.Json;

namespace DarkRPNext;

internal sealed partial class GarageBindings
{
	private sealed record StartupRule( string Key, long Account, string ModelId );
	private sealed record Slot( GarageVehicleMarker Marker, FourWheelVehicle Car, Guid Id );
	private sealed record StartupPlan( MapInstance Map, string MapId, StartupRule[] Rules, Dictionary<string, Slot> Slots );
	private sealed record StartupSource( MapInstance Map, string MapId, Dictionary<string, Slot> Markers );
	private StartupPlan pending;
	private StartupSource recovery;

	partial void PrepareStartupAssignments()
	{
		bindingBusy = true;
		try
		{
			var map = LaunchMap();
			var mapId = RpConfig.NormalizeMapId( map?.MapName );
			if ( mapId.Length == 0 ) return;
			// A failed read may be corrected, but a later vehicle or map cannot replace the startup source.
			recovery = new( map, mapId, CaptureMarkers() );
			pending = ReadPlan( recovery, out var disabled );
			if ( disabled ) recovery = null;
			if ( pending is null ) return;
			// Map settings and vehicle discovery also run in OnHostInitialize, in unspecified order.
			Listen( Stage.StartUpdate, -1, ApplyStartupAssignments, "Garage startup assignments" );
		}
		catch ( Exception )
		{
			pending = null;
			Log.Warning( "Garage startup file rejected. Check unique keys, SteamID64 strings and model IDs. Manual bind remains available." );
		}
		finally { bindingBusy = false; }
	}

	private StartupPlan ReadPlan( StartupSource source, out bool disabled )
	{
		var rules = ReadAssignmentFile( source.MapId, out var error );
		disabled = error is null && (rules is null || rules.Length == 0);
		if ( error is not null ) Log.Warning( $"Garage startup rejected: {error}" );
		if ( disabled || error is not null ) return null;
		var slots = ResolveSlots( source.MapId, rules, source.Markers );
		return slots is null ? null : new StartupPlan( source.Map, source.MapId, rules, slots );
	}

	[ConCmd( "rp_garage_apply", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Retry a failed garage startup file once corrected. Never replaces an applied or manually changed garage." )]
	public static void Apply( Connection caller )
	{
		var registry = IdleHost( caller );
		if ( registry is null ) return;
		registry.RetryStartup( caller );
	}

	private void RetryStartup( Connection caller )
	{
		bindingBusy = true;
		try
		{
			var source = recovery;
			if ( source is null || pending is not null || manualChange || assigned.Count != 0
				|| LaunchMap() != source.Map || RpConfig.NormalizeMapId( source.Map.MapName ) != source.MapId )
			{
				Log.Warning( "No failed startup plan is eligible for repair on this map. Check rp_garage_list 1." );
				return;
			}

			var settings = RpConfig.ValidatedSettingsForMap( source.MapId );
			var plan = ReadPlan( source, out _ );
			if ( plan is null || settings is null || !ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( source.MapId ) )
				|| !HostConsole( caller ) || !TryApply( plan, caller ) )
			{
				Log.Warning( "Garage repair rejected. Check rp_garage_preview, approvals, empty seats and vehicle limits." );
				return;
			}
			Log.Info( $"Garage repair applied {plan.Rules.Length} assignments." );
		}
		catch ( Exception )
		{
			Log.Warning( "Garage repair failed. Check file access, JSON and current scene availability." );
		}
		finally { bindingBusy = false; }
	}

	private MapInstance LaunchMap()
	{
		MapInstance result = null;
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || !map.Active || map.Scene != Scene || !map.UseMapFromLaunch || !map.IsLoaded ) continue;
			if ( result is not null ) return null;
			result = map;
		}
		return result;
	}

	private static StartupRule[] ReadAssignmentFile( string mapId, out string error )
	{
		error = null;
		var path = $"darkrp/garage-assignments/{mapId}.json";
		var data = FileSystem.Data;
		if ( !data.FileExists( path ) ) return null;
		var json = data.ReadAllText( path );
		if ( json is null || json.Length > 65536 ) throw new JsonException();
		using var document = JsonDocument.Parse( json );
		var rules = new List<StartupRule>();
		var keys = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var row in document.RootElement.EnumerateObject() )
		{
			if ( rules.Count >= 128 || !AddonMetadata.ValidId( row.Name ) ) throw new JsonException();
			if ( !keys.Add( row.Name ) )
			{
				error = $"Duplicate configuration key at entry {rules.Count + 1}.";
				return null;
			}
			error = $"Invalid fields for {row.Name}. Check Account and ModelId strings.";
			string account = null, model = null;
			foreach ( var field in row.Value.EnumerateObject() )
			{
				if ( field.Value.ValueKind != JsonValueKind.String ) return null;
				switch ( field.Name )
				{
					case "Account" when account is null: account = field.Value.GetString(); break;
					case "ModelId" when model is null: model = field.Value.GetString(); break;
					default: return null;
				}
			}
			const long individualBase = 0x0110000100000000L;
			if ( account?.Length != 17 || account.Any( c => c is < '0' or > '9' ) || !long.TryParse( account, out var owner )
				|| owner <= individualBase || owner > individualBase + uint.MaxValue ) return null;
			if ( !AddonMetadata.ValidId( model ) )
			{
				error = $"Invalid ModelId for {row.Name}.";
				return null;
			}
			error = null;
			rules.Add( new( row.Name, owner, model ) );
		}
		return rules.ToArray();
	}

	private Dictionary<string, Slot> CaptureMarkers()
	{
		// Include disabled duplicates so enabling one later cannot silently redirect a key.
		var markers = new Dictionary<string, Slot>( StringComparer.Ordinal );
		foreach ( var marker in Scene.GetComponentsInChildren<GarageVehicleMarker>( true ) )
		{
			if ( !marker.IsValid() || marker.Scene != Scene || !AddonMetadata.ValidId( marker.VehicleKey ) ) continue;
			var root = marker.GameObject;
			var car = authored.GetValueOrDefault( root.Id );
			if ( !markers.TryAdd( marker.VehicleKey, new( marker, car, root.Id ) ) ) markers[marker.VehicleKey] = null;
		}
		return markers;
	}

	private static string SlotIssue( string mapId, string key, Dictionary<string, Slot> markers, out Slot slot )
	{
		if ( !markers.TryGetValue( key, out slot ) ) return "missing marker";
		if ( slot is null ) return "duplicate marker";
		var (marker, car, id) = slot;
		if ( !marker.IsValid() || !marker.Enabled || marker.MapId != mapId || marker.VehicleKey != key
			|| !car.IsValid() || marker.GameObject != car.GameObject || car.GameObject.Id != id
			|| car.GameObject.GetComponentsInChildren<GarageVehicleMarker>( true ).Count() != 1 )
			return "check map, enabled root and unique vehicle marker";
		return null;
	}

	private Dictionary<string, Slot> ResolveSlots( string mapId, StartupRule[] rules, Dictionary<string, Slot> markers )
	{
		var slots = new Dictionary<string, Slot>( StringComparer.Ordinal );
		foreach ( var rule in rules )
		{
			var issue = SlotIssue( mapId, rule.Key, markers, out var slot );
			if ( issue is not null || !slot.Marker.Active )
			{
				Log.Warning( $"Garage startup rejected: {issue ?? "inactive marker"} for {rule.Key}." );
				return null;
			}
			slots.Add( rule.Key, slot );
		}
		return slots;
	}

	private void ApplyStartupAssignments()
	{
		var plan = pending;
		if ( plan is null || bindingBusy ) return;
		bindingBusy = true;
		pending = null;
		try
		{
			if ( !TryApply( plan ) )
				Log.Warning( "Garage startup rejected. Check current map, marker identity, vehicle approvals, occupancy and quota. Manual bind remains available." );
		}
		catch ( Exception )
		{
			Log.Warning( "Garage startup unavailable. Check the scene and vehicle catalog. Manual bind remains available." );
		}
		finally { bindingBusy = false; }
	}

	private bool TryApply( StartupPlan plan, Connection caller = null )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Game.ActiveScene != Scene
			|| !Scene.IsValid() || Scene.IsDestroyed || Scene.IsEditor || Get( Scene ) != this ) return false;
		var settings = RpConfig.ValidatedSettingsForMap( plan.MapId );
		if ( settings is null ) return false;
		if ( !settings.Enabled( "Vehicles" ) || manualChange || assigned.Count != 0 ) return false;
		var listings = VehicleListings.Get( Scene );
		IReadOnlyList<VehicleModel> catalog = null;
		var models = listings?.InspectGarage( out catalog );
		if ( manualChange || models is null || LaunchMap() != plan.Map || RpConfig.NormalizeMapId( plan.Map.MapName ) != plan.MapId
			|| !ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( plan.MapId ) ) ) return false;
		var slots = ResolveSlots( plan.MapId, plan.Rules, CaptureMarkers() );
		if ( slots is null ) return false;

		var candidate = new Dictionary<FourWheelVehicle, Assignment>( assigned );
		foreach ( var rule in plan.Rules )
		{
			var slot = slots[rule.Key];
			if ( slot != plan.Slots[rule.Key] || !TryBind( candidate, slot.Car, slot.Id, rule.Account, rule.ModelId, models, rule.Key ) )
				return false;
		}
		if ( manualChange || !ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( plan.MapId ) )
			|| (caller is not null && !HostConsole( caller )) || Game.ActiveScene != Scene || Get( Scene ) != this
			|| VehicleListings.Get( Scene ) != listings || !listings.IsCurrentInspection( catalog ) )
			return false;
		assigned = candidate;
		MembershipRevision++;
		recovery = null;
		return true;
	}
}
