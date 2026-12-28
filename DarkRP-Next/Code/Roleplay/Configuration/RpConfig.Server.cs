using Sandbox;
using System;

namespace DarkRPNext;

/// <summary>Server configuration. Access on the game thread.</summary>
public static partial class RpConfig
{
	private const string Path = "darkrp/settings.json";
	// Null permits pre-lifecycle operator reads. Empty blocks both pending and invalid maps.
	private static string selectedMap;
	private static bool awaitingMap;
	private static bool loadedOnce;
	private static object latestReload;
	private static bool latestReloadAccepted;
	private static int? vehicleLimitAtReload;

	/// <summary>Last validated snapshot for the selected map, null while unavailable.</summary>
	public static RpSettings Current { get; private set; }

	// Operator-only startup settings are not a validated map snapshot.
	internal static RpSettings ActiveMapSettings => string.IsNullOrEmpty( selectedMap ) ? null : Current;

	/// <summary>Return the accepted snapshot only for the selected map, without loading or selecting it.</summary>
	internal static RpSettings SettingsForMap( string mapId ) =>
		ActiveMapSettings is { } settings && selectedMap == NormalizeMapId( mapId ) ? settings : null;

	/// <summary>For decisions requiring the latest reload to have succeeded. A pending or rejected
	/// reload leaves inspection settings available but cannot supply fresh authorization.</summary>
	internal static RpSettings ValidatedSettingsForMap( string mapId ) =>
		latestReloadAccepted ? SettingsForMap( mapId ) : null;

	/// <summary>Load once. Returns false on failure and retries on the next call.</summary>
	public static bool EnsureLoaded() => Current is not null || Reload();

	/// <summary>Retire the previous map and any pending publication until startup supplies a loaded map.</summary>
	internal static void DeferMapSelection()
	{
		latestReload = new object();
		latestReloadAccepted = false;
		Current = null;
		selectedMap = "";
		awaitingMap = true;
	}

	/// <summary>
	/// Select a trusted package ID or decimal Workshop ID before starting map gameplay.
	/// Returns false on a failed read or invalid ID. A changed ID invalidates the old snapshot.
	/// </summary>
	public static bool SelectMap( string mapId )
	{
		if ( string.IsNullOrEmpty( mapId ) )
		{
			DeferMapSelection();
			return false;
		}
		var next = NormalizeMapId( mapId );
		awaitingMap = false;
		if ( next != selectedMap ) Current = null;
		selectedMap = next;
		return Reload();
	}

	internal static string NormalizeMapId( string id )
	{
		if ( string.IsNullOrEmpty( id ) || id.Length > 127 ) return "";
		int dot = id.IndexOf( '.' );
		if ( dot < 0 )
		{
			foreach ( char c in id )
				if ( c < '0' || c > '9' ) return "";
			return id[0] != '0' && ulong.TryParse( id, out _ ) ? id : "";
		}

		if ( dot is < 2 or > 63 || (id.Length - dot - 1) is < 2 or > 63 ) return "";
		for ( int i = 0; i < id.Length; i++ )
		{
			if ( i == dot ) continue;
			if ( id[i] is not ( (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_' ) )
				return "";
		}

		var normalized = id.ToLowerInvariant();
		var org = normalized.Substring( 0, dot );
		if ( org is "con" or "prn" or "aux" or "nul" ) return "";
		if ( org.Length == 4 && org[3] is >= '0' and <= '9' && org.Substring( 0, 3 ) is "com" or "lpt" ) return "";
		return normalized;
	}

	/// <summary>Host console entry point. A failed reload preserves the previous snapshot.</summary>
	[ConCmd( "rp_settings_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Validate and reload operator and selected map settings" )]
	public static void ReloadCommand( Connection caller )
	{
		if ( caller?.IsHost != true ) return;
		if ( awaitingMap ) Log.Info( "Waiting for the loaded launch map." );
		else if ( Reload() ) Log.Info( "DarkRP settings reloaded." );
	}

	/// <summary>Report effective changes and candidate restrictions without applying either settings layer.</summary>
	[ConCmd( "rp_settings_preview", ConVarFlags.Server | ConVarFlags.Admin, Help = "Preview effective changes and candidate restrictions without applying settings" )]
	public static void PreviewCommand( Connection caller )
	{
		if ( caller?.IsHost != true ) return;
		if ( PreviewText() is { } text ) Log.Info( text );
	}

	/// <summary>Validate the files and describe the pending changes (validate and diff). Null when the files can't be read or are invalid; the reason is logged on the host.</summary>
	internal static string PreviewText()
	{
		if ( !TryReadCandidate( preview: true, out var candidate ) ) return null;

		var active = Current;
		var changes = active?.ChangesTo( candidate );
		var header = changes is null ? "Valid settings. No active snapshot to compare."
			: changes.Count == 0 ? "Valid settings. No effective changes."
			: "Valid settings. Pending changes (active -> file)";

		// Keep the ordered file diff separate from live and candidate advisories.
		var notes = candidate.DiagnoseModules( previewFrom: active );
		var grantRestriction = candidate.GarageGrantRestriction();
		if ( active is not null )
		{
			if ( active.TintRestrictionsTo( candidate ) is { } tints )
				header += " | Candidate — " + tints;
			if ( active.InventoryTighteningTo( candidate ) is { } inventory )
				header += " | Candidate — " + inventory;
			if ( active.DiscardProtectionPreview( candidate ) is { Length: > 0 } protection )
				header += " | Candidate —" + protection;
			if ( candidate.MaxPersonalInventoryLocks < active.MaxPersonalInventoryLocks )
				header += " | Candidate — Lower personal inventory lock limit applies to additions only. Existing locks and removals are preserved.";
			if ( candidate.MaxDiscardUnitsPerAction < active.MaxDiscardUnitsPerAction )
				header += " | Candidate — Lower MaxDiscardUnitsPerAction applies only to new manual discard requests.";
			header += ParkingPreview( active, candidate );
			var lowerGrantLimit = candidate.MaxGarageGrantsPerAdmission < active.MaxGarageGrantsPerAdmission;
			if ( lowerGrantLimit )
				header += grantRestriction is null
					? " | Candidate — Lowering MaxGarageGrantsPerAdmission preserves existing passes. Owners at or above the new limit cannot issue more passes during this admission."
					: " | Candidate — Owners at or above the lower MaxGarageGrantsPerAdmission cannot issue more passes during this admission.";
			var optIn = candidate.Enabled( "GarageIncomingOptIn" );
			if ( active.Enabled( "GarageIncomingOptIn" ) != optIn )
			{
				var direction = optIn ? "allow -> decline" : "decline -> allow";
				header += $" | Candidate — Incoming driver pass default {direction} only for players following the server default this session.";
				header += grantRestriction is null && !lowerGrantLimit
					? " Personal preferences, active breaks and existing passes stay unchanged."
					: " Personal preferences and active breaks stay unchanged.";
			}
		}
		if ( candidate.DiscardRestriction() is { } restriction )
			header += " | Candidate — " + restriction;
		else if ( active?.DiscardRestriction() is not null )
			header += " | Candidate — Deliberate discard, inventory reads and protection controls enabled by settings.";
		if ( grantRestriction is not null )
			header += " | Candidate — " + grantRestriction;
		else if ( active?.GarageGrantRestriction() is not null )
			header += " | Candidate — New session and timed guest driver grants enabled by settings.";
		if ( notes.Count > 0 )
			header += " | Candidate warnings — " + string.Join( " | ", notes );

		return changes is { Count: > 0 } ? header + "\n" + string.Join( "\n", changes ) : header;
	}

	private static string ParkingPreview( RpSettings active, RpSettings candidate )
	{
		// The sandbox limit changes independently. Only the file limit is pending.
		var live = GarageLimitPreview.Current();
		var notice = "";
		if ( live is >= 0 && vehicleLimitAtReload is int previous && (previous < 0 || live.Value < previous) )
		{
			var before = previous < 0 ? "unlimited" : previous.ToString();
			notice = $" | Live — sandbox.limit.vehicles fell from {before} to {live.Value} since settings reload. Parking at last reload {active.ParkingLimit( previous )}.";
		}
		var currentParking = active.ParkingLimit( live ?? -1 );
		var proposedParking = candidate.ParkingLimit( live ?? -1 );
		if ( proposedParking < currentParking )
			notice += proposedParking == 0
				? " | Candidate — MaxParkedVehicles = 0 blocks new parking."
				: " | Candidate — The lower MaxParkedVehicles limit applies only to new parking.";
		if ( notice.Length == 0 ) return "";
		notice += " Existing parked vehicles are retained. Retrieval still requires active capacity and placement checks.";
		if ( live.HasValue )
		{
			var cap = live.Value < 0 ? "unlimited" : live.Value.ToString();
			notice += $" Effective parking now {currentParking}, after reload {proposedParking} (active cap {cap}).";
		}
		return notice;
	}

	static partial void DiagnoseReports();
	static partial void DiagnoseStaffMessages();
	static partial void DiagnosePrices( string productId );
	static partial void DiagnoseVehicles( string modelId );
	static partial void DiagnoseNames( string example );
	static partial void DiagnoseBuiltinJobs( RpSettings settings, ref string summary );

	/// <summary>Inspect active settings or preview operator files.</summary>
	[ConCmd( "rp_settings_doctor", ConVarFlags.Server | ConVarFlags.Admin, Help = "Inspect active prerequisites, appearance [preset|preview], inventory [pack.product|preview], garage [preview] or moderation [preview], or check names [quoted example], reports, prices [pack.product] or vehicles [pack.vehicle] including budget order. Use rp_settings_doctor staff-messages before rp_staff_messages_reload." )]
	public static void DoctorCommand( Connection caller, string topic = "", string productId = null )
	{
		if ( caller?.IsHost != true ) return;
		var activeScope = topic is "appearance" or "inventory" or "garage" or "moderation" or "bank";
		if ( productId == "preview" && topic is ("appearance" or "inventory" or "moderation") )
		{
			if ( TryReadCandidate( preview: true, out var candidate ) )
				Log.Info( topic switch
				{
					"moderation" => candidate.DescribeModerationPreview( Current ),
					"inventory" => candidate.DescribeInventoryPreview( Current ),
					_ => candidate.DescribeAppearancePreview( Current )
				} );
			return;
		}
		var inventoryProduct = topic == "inventory" && AddonMetadata.ValidId( productId );
		int? appearancePreset = null;
		if ( topic == "appearance" && productId != null )
		{
			if ( productId.Length > 10 || !int.TryParse( productId, out var preset ) || preset < 0 || preset.ToString() != productId )
			{
				Log.Info( "Usage: rp_settings_doctor appearance [preset]. Use an unsigned decimal ID without leading zeros." );
				return;
			}
			appearancePreset = preset;
		}
		else if ( (productId != null && !inventoryProduct) || (!activeScope && !string.IsNullOrEmpty( topic )) )
		{
			if ( topic == "reports" && productId is null ) DiagnoseReports();
			else if ( topic == "garage" && productId == "preview" ) DiagnoseGaragePreview();
			else if ( topic == "staff-messages" && productId is null ) DiagnoseStaffMessages();
			else if ( topic == "names" ) DiagnoseNames( productId );
			else if ( topic == "prices" ) DiagnosePrices( productId );
			else if ( topic == "vehicles" ) DiagnoseVehicles( productId );
			else Log.Info( "Usage: rp_settings_doctor [appearance|inventory|garage|bank|moderation|names|reports|staff-messages|prices [pack.product]|vehicles [pack.vehicle]]" );
			return;
		}

		var settings = Current;
		if ( settings is null )
		{
			Log.Info( "No active settings. Check host initialization and rp_settings_status." );
			return;
		}
		if ( activeScope )
		{
			Log.Info( topic switch
			{
				"garage" => settings.DescribeGarage(),
				"bank" => settings.DescribeBank() + $" · {AtmSites.Count} in use on this map",
				"moderation" => settings.DescribeModeration(),
				"inventory" when inventoryProduct => settings.DescribeInventoryDiscard( productId ),
				"inventory" => settings.DescribeInventory(),
				"appearance" when appearancePreset is int id => settings.DescribeAppearancePreset( id ),
				_ => settings.DescribeAppearance()
			} );
			return;
		}
		var notes = settings.DiagnoseModules();
		var summary = notes.Count == 0
			? "No conflicts found in the checked module prerequisites and limits."
			: "Active settings restrictions (may be intentional)\n" + string.Join( "\n", notes );
		DiagnoseBuiltinJobs( settings, ref summary );
		Log.Info( summary );
	}

	static partial void AppendReportStatus( ref string summary );

	/// <summary>Show active server rules and module switches without accessing disk.</summary>
	[ConCmd( "rp_settings_status", ConVarFlags.Server | ConVarFlags.Admin, Help = "Show active settings, module switches and the last report policy reload" )]
	public static void StatusCommand( Connection caller )
	{
		if ( caller?.IsHost != true ) return;
		Log.Info( StatusText() );
	}

	/// <summary>Active settings, module switches and the selected map, as rp_settings_status prints them.</summary>
	internal static string StatusText()
	{
		var summary = awaitingMap ? "Waiting for the loaded launch map."
			: Current?.Summary() ?? "No active settings. Check rp_settings_preview before loading.";
		AppendReportStatus( ref summary );
		return selectedMap is null || awaitingMap ? summary : $"Map = {(selectedMap == "" ? "invalid" : selectedMap)}\n{summary}";
	}

	private static void DiagnoseGaragePreview()
	{
		if ( !TryReadCandidate( preview: true, out var candidate ) ) return;
		var attempt = latestReload;
		var active = Current;
		var limit = GarageLimitPreview.Current();
		if ( !ReferenceEquals( attempt, latestReload ) || !ReferenceEquals( active, Current ) ) return;
		Log.Info( candidate.DescribeGaragePreview( active, limit ) );
	}

	private static bool TryReadCandidate( bool preview, out RpSettings candidate )
	{
		candidate = null;
		if ( awaitingMap )
		{
			if ( preview ) Log.Info( "Waiting for the loaded launch map." );
			return false;
		}
		var map = selectedMap;
		var mapPath = string.IsNullOrEmpty( map ) ? null : $"darkrp/maps/{map}.json";

		// A newer reload owns all further reads and diagnostics, including during preview.
		var attempt = latestReload;
		bool Superseded() => !ReferenceEquals( latestReload, attempt );

		bool Reject( string reason )
		{
			if ( Superseded() ) return false;
			var source = mapPath is null ? Path : $"{Path} and {mapPath}";
			var action = preview ? "preview" : "load";
			Log.Warning( $"Cannot {action} {source}. {reason}" );
			return false;
		}

		if ( map == "" ) return Reject( "Select a valid map ID." );
		const string readFailure = "Read failed. Check the settings files.";
		const string createFailure = "Cannot create defaults. Check server write access.";
		var storageFailure = readFailure;
		try
		{
			var data = FileSystem.Data;
			var present = data.FileExists( Path );
			if ( Superseded() ) return false;
			if ( !present )
			{
				if ( preview || loadedOnce ) return Reject( "Missing settings file." );
				storageFailure = createFailure;
				data.CreateDirectory( "darkrp" );
				if ( Superseded() ) return false;

				// A callback may have supplied operator settings. Never truncate a late arrival.
				storageFailure = readFailure;
				var exists = data.FileExists( Path );
				if ( Superseded() ) return false;
				if ( !exists )
				{
					storageFailure = createFailure;
					var bytes = System.Text.Encoding.UTF8.GetBytes( RpSettings.DefaultJson() );
					using var stream = data.OpenWrite( Path, System.IO.FileMode.CreateNew );
					storageFailure = "Default settings write interrupted. Check darkrp/settings.json for incomplete data. Repair or restore it if needed, then run rp_settings_preview and rp_settings_reload.";
					stream.Write( bytes, 0, bytes.Length );
					stream.Flush();
				}
				if ( Superseded() ) return false;
				storageFailure = readFailure;
			}

			var settings = data.ReadAllText( Path );
			if ( Superseded() ) return false;
			if ( settings is null ) return Reject( storageFailure );
			string overrides = null;
			var hasOverride = mapPath is not null && data.FileExists( mapPath );
			if ( Superseded() ) return false;
			if ( hasOverride )
			{
				overrides = data.ReadAllText( mapPath );
				if ( Superseded() ) return false;
				if ( overrides is null ) return Reject( storageFailure );
			}

			candidate = RpSettings.ForMap( settings, overrides );
			return true;
		}
		// Never relay parser input, submitted field names or storage exception messages.
		catch ( System.Text.Json.JsonException error )
		{
			return Reject( error.LineNumber is long line
				? $"Invalid JSON near line {line + 1}."
				: "Invalid settings. Check field names, duplicates, types and limits." );
		}
		catch ( Exception )
		{
			return Reject( storageFailure );
		}
	}

	private static bool Reload()
	{
		if ( awaitingMap ) return false;
		// A storage callback can select another map or reload this one before the read returns.
		var attempt = new object();
		latestReload = attempt;
		latestReloadAccepted = false;
		if ( !TryReadCandidate( preview: false, out var candidate ) || !ReferenceEquals( latestReload, attempt ) )
			return false;
		// SelectMap clears Current on a map change. Base-only loads have no map continuity.
		if ( ActiveMapSettings is { } previous ) candidate.InheritDiscardContinuity( previous );
		var limit = GarageLimitPreview.Current();
		if ( !ReferenceEquals( latestReload, attempt ) ) return false;
		vehicleLimitAtReload = limit;
		Current = candidate;
		latestReloadAccepted = true;
		loadedOnce = true;
		RaiseApplied();
		return true;
	}
}

internal static partial class GarageLimitPreview
{
	internal static int? Current()
	{
		int? limit = null;
		Sample( ref limit );
		return limit;
	}

	static partial void Sample( ref int? limit );
}
