using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DarkRPNext;

/// <summary>One setting staff may change live from the staff page. A module has Value 0 or 1, Min 0, Max 1.</summary>
internal sealed record LiveSetting( string Key, string Label, bool IsModule, int Value, int Min, int Max );

/// <summary>
/// Live settings for the staff page (Staff Admin, UI-Plan section 31): a short whitelist of darkrp/settings.json fields
/// that staff can change without editing the file. The caller checks the staff capability (drn.settings.live), the role
/// hierarchy and writes the audit entry; this only validates the key and range, writes that one field and reloads.
/// </summary>
public static partial class RpConfig
{
	private static readonly (string Key, string Label)[] liveValues =
	{
		( nameof( RpSettings.MaxProps ), "Props per player" ),
		( nameof( RpSettings.MaxProperties ), "Properties per player" ),
		( nameof( RpSettings.PropShareSeconds ), "Prop sharing time (seconds)" ),
		( nameof( RpSettings.VoteDurationSeconds ), "Vote length (seconds)" ),
		( nameof( RpSettings.VoteQuorumPercent ), "Vote quorum (%)" ),
		( nameof( RpSettings.DeliveryPay ), "Delivery pay" ),
		( nameof( RpSettings.DisconnectGraceSeconds ), "Disconnect grace (seconds)" ),
		( nameof( RpSettings.CashDropOnDeathPercent ), "Cash dropped on death (%)" ),
	};

	private static readonly (string Key, string Label)[] liveModules =
	{
		( "Building", "Building" ),
		( "Voting", "Voting" ),
		( "Communication", "Communication" ),
		( "Vehicles", "Vehicles" ),
		( "Bank", "Bank and ATMs" ),
	};

	/// <summary>The staff-editable settings with their active values. Empty while settings aren't loaded.</summary>
	internal static IReadOnlyList<LiveSetting> LiveSettings()
	{
		if ( Current is not { } settings ) return Array.Empty<LiveSetting>();
		var list = new List<LiveSetting>();
		foreach ( var (key, label) in liveValues )
			if ( RpSettings.Rules.TryGetValue( key, out var rule ) )
				list.Add( new LiveSetting( key, label, false, settings.ValueOf( key ), rule.Min, rule.Max ) );
		foreach ( var (key, label) in liveModules )
			list.Add( new LiveSetting( key, label, true, settings.Enabled( key ) ? 1 : 0, 0, 1 ) );
		return list.AsReadOnly();
	}

	/// <summary>
	/// Write one whitelisted field into darkrp/settings.json and reload. A key outside the whitelist, a value outside its
	/// range, a map file that overrides the field, or a failed reload changes nothing: the previous file is restored and
	/// <paramref name="error"/> says why in short English. Host only; no permission check here.
	/// </summary>
	internal static bool TryApplyLive( string key, int value, out string error )
	{
		error = null;
		if ( !Networking.IsHost ) { error = "Only the host can change settings."; return false; }
		if ( Current is null ) { error = "Settings aren't loaded yet."; return false; }
		var isModule = liveModules.Any( m => m.Key == key );
		if ( !isModule && !liveValues.Any( v => v.Key == key ) ) { error = "That setting can't be changed live."; return false; }
		if ( isModule ? value is not (0 or 1) : !RpSettings.Rules.TryGetValue( key, out var rule ) || value < rule.Min || value > rule.Max )
		{
			error = isModule ? "Use 0 (off) or 1 (on)." : $"Use a value from {RpSettings.Rules[key].Min} to {RpSettings.Rules[key].Max}.";
			return false;
		}

		string before;
		string after;
		try
		{
			before = FileSystem.Data.FileExists( Path ) ? FileSystem.Data.ReadAllText( Path ) : null;
			if ( before is null ) { error = "darkrp/settings.json is missing."; return false; }
			if ( JsonNode.Parse( before ) is not JsonObject root ) { error = "darkrp/settings.json isn't a JSON object."; return false; }
			if ( isModule )
			{
				if ( root["Modules"] is not JsonObject modules )
				{
					if ( root["Modules"] is not null ) { error = "Modules in darkrp/settings.json isn't an object."; return false; }
					root["Modules"] = modules = new JsonObject();
				}
				modules[key] = value == 1;
			}
			else root[key] = value;
			after = root.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );
			RpSettings.Parse( after );
		}
		catch ( JsonException )
		{
			error = "darkrp/settings.json is invalid. Fix it, then try again.";
			return false;
		}
		catch ( Exception )
		{
			error = "darkrp/settings.json can't be read.";
			return false;
		}

		try
		{
			FileSystem.Data.WriteAllText( Path, after );
			if ( !Reload() ) return Restore( before, "The new settings didn't load. Nothing changed.", out error );
			var applied = isModule ? (Current.Enabled( key ) ? 1 : 0) : Current.ValueOf( key );
			if ( applied != value )
				return Restore( before, "This map's settings file sets this value. Change darkrp/maps/<map>.json instead.", out error );
			Log.Info( $"[drn.settings] live: {key} = {value}" );
			return true;
		}
		catch ( Exception )
		{
			return Restore( before, "darkrp/settings.json can't be written. Nothing changed.", out error );
		}
	}

	/// <summary>
	/// Reload darkrp/settings.json and the selected map file for the staff page (rp_settings_reload). Validates the whole
	/// candidate first; on failure the active settings stay and <paramref name="error"/> says to check the preview.
	/// Host only; the caller checks drn.settings.live and writes the audit entry.
	/// </summary>
	internal static bool TryReloadForStaff( out string error )
	{
		error = null;
		if ( !Networking.IsHost ) { error = "Only the host can reload settings."; return false; }
		if ( awaitingMap ) { error = "Waiting for the launch map. Try again in a moment."; return false; }
		if ( Reload() ) return true;
		error = "The settings files didn't load. Nothing changed. Check the preview for the reason.";
		return false;
	}

	/// <summary>Every module switch and whether it is on, in name order. Empty while settings aren't loaded.</summary>
	internal static IReadOnlyList<KeyValuePair<string, bool>> ModuleList() =>
		Current?.GetModules() ?? Array.Empty<KeyValuePair<string, bool>>();

	private static bool Restore( string before, string reason, out string error )
	{
		error = reason;
		try
		{
			FileSystem.Data.WriteAllText( Path, before );
			Reload();
		}
		catch ( Exception )
		{
			error = reason + " Restoring darkrp/settings.json also failed: check it by hand.";
			Log.Warning( "[drn.settings] live change failed and darkrp/settings.json could not be restored." );
		}
		return false;
	}
}

public sealed partial class RpSettings
{
	/// <summary>The active value of a numeric setting from <see cref="Rules"/>; 0 for an unknown key.</summary>
	internal int ValueOf( string key ) => values.TryGetValue( key, out var value ) ? value : 0;
}
