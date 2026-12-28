namespace DarkRPNext;

internal sealed partial class GarageBindings
{

	[ConCmd( "rp_garage_preview", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Check this map's startup assignment file against the current scene and approvals without applying it." )]
	public static void Preview( Connection caller )
	{
		var registry = IdleHost( caller );
		if ( registry is null ) return;
		registry.bindingBusy = true;
		try
		{
			string report;
			try { report = registry.PreviewFile(); }
			catch ( Exception ) { report = "Garage preview failed. Check file access, JSON and scene availability."; }
			if ( HostConsole( caller ) && Get( Game.ActiveScene ) == registry ) Log.Info( report );
		}
		finally { registry.bindingBusy = false; }
	}

	private string PreviewFile()
	{
		var map = LaunchMap();
		var mapId = RpConfig.NormalizeMapId( map?.MapName );
		if ( !initialized || mapId.Length == 0 ) return "Garage preview requires one loaded launch map.";
		var settings = RpConfig.ValidatedSettingsForMap( mapId );
		var rules = ReadAssignmentFile( mapId, out var error );
		if ( !SameMap() ) return "Garage preview cancelled. The map or settings changed.";
		if ( error is not null ) return $"Garage preview rejected. {error}";
		if ( rules is null ) return "Garage preview: no file, 0 startup assignments.";
		if ( rules.Length == 0 ) return "Garage preview: empty file object, 0 startup assignments.";
		if ( settings?.Enabled( "Vehicles" ) != true )
			return $"Garage preview: {rules.Length} entries unchecked. Check map settings and Vehicles.";

		var listings = VehicleListings.Get( Scene );
		var models = listings?.InspectGarage( out _ );
		if ( !SameMap() || VehicleListings.Get( Scene ) != listings ) return "Garage preview cancelled. Scene changed.";
		if ( models is null ) return $"Garage preview: {rules.Length} entries unchecked. Check rp_vehicles_refresh.";
		var markers = CaptureMarkers();
		var limit = LimitsSystem.MaxVehicles;
		var cap = limit < 0 ? 32 : Math.Min( limit, 32 );
		var counts = new Dictionary<long, int>();
		var details = new List<string>();
		int failed = 0, parked = 0;
		foreach ( var rule in rules )
		{
			var count = counts.GetValueOrDefault( rule.Account ) + 1;
			counts[rule.Account] = count;
			var issue = SlotIssue( mapId, rule.Key, markers, out var slot );
			if ( issue is null )
			{
				var car = slot.Car;
				if ( ApprovedModel( car, models, out _ ) != rule.ModelId ) issue = "model missing, mismatched or unapproved";
				else if ( count > cap ) issue = "vehicle limit exceeded";
				else if ( GameManager.Current?.IsGarageParked( Scene, slot.Id, car ) == true ) parked++;
				else if ( !slot.Marker.Active || !Available( car, slot.Id ) ) issue = "vehicle currently ineligible";
			}
			if ( issue is null ) continue;
			failed++;
			if ( details.Count < 8 ) details.Add( $"{rule.Key} · {issue}" );
		}

		var summary = $"Garage preview: {rules.Length} entries, {rules.Length - failed - parked} ready, {parked} parked (recheck at startup), {failed} failed.";
		if ( failed > details.Count ) details.Add( $"{failed - details.Count} more failures." );
		return details.Count == 0 ? summary : summary + "\n" + string.Join( "\n", details );

		bool SameMap() => Game.ActiveScene == Scene && Get( Scene ) == this && LaunchMap() == map
			&& map.IsValid() && RpConfig.NormalizeMapId( map.MapName ) == mapId
			&& ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( mapId ) );
	}
}
