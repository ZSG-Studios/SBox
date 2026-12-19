using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Live server settings for the staff page. Settings v2 owns the values, ranges and the file
/// (<c>RpConfig</c>); this only adapts its staff whitelist (<c>RpConfig.LiveSettings</c>) and writes through
/// <c>RpConfig.TryApplyLive</c>, which validates the range, saves and reloads. The staff capability, rank and
/// audit are checked by <see cref="DrnStaffAdmin"/> before this is called.
/// </summary>
internal static class StaffLiveSettings
{
	internal static DrnStaffSettings Read()
	{
		var rows = RpConfig.LiveSettings()
			.Select( s => new DrnStaffSetting( s.Key, s.Label, s.IsModule, s.Value, s.Min, s.Max ) ).ToArray();
		return new DrnStaffSettings( rows.Length > 0, rows );
	}

	internal static bool TryApply( string key, int value, out int previous, out string error )
	{
		var current = RpConfig.LiveSettings().FirstOrDefault( s => s.Key == key );
		previous = current?.Value ?? 0;
		if ( current is null ) { error = "That setting can't be changed live."; return false; }
		if ( current.Value == value ) { error = "That's already the value."; return false; }
		return RpConfig.TryApplyLive( key, value, out error );
	}
}

/// <summary>
/// Maps staff may switch to: <c>darkrp/staff-maps.json</c> (a JSON array of package ids) on the host, plus the
/// map that is running now. Without the file it is the project's map list. Only the host console edits the file.
/// </summary>
internal static class StaffMaps
{
	internal const string Path = "darkrp/staff-maps.json";
	/// <summary>The project's startup scene, which loads <see cref="LaunchArguments.Map"/>.</summary>
	internal const string StartupScene = "scenes/minimal.scene";
	private static readonly string[] Defaults = ["thieves.rpdowntown3t"];

	/// <summary>Write the server's map list (already normalised and limited by the caller).</summary>
	internal static bool TrySave( string[] maps )
	{
		try
		{
			FileSystem.Data.CreateDirectory( "darkrp" );
			FileSystem.Data.WriteAllText( Path, JsonSerializer.Serialize( maps ) );
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

	internal static string[] Allowed( string current )
	{
		var list = new List<string>();
		try
		{
			if ( FileSystem.Data.FileExists( Path ) )
				list.AddRange( JsonSerializer.Deserialize<string[]>( FileSystem.Data.ReadAllText( Path ) ) ?? [] );
			else list.AddRange( Defaults );
		}
		catch ( Exception )
		{
			Log.Warning( "Could not read the staff map list; using the project's maps." );
			list.AddRange( Defaults );
		}
		if ( !string.IsNullOrEmpty( current ) ) list.Insert( 0, current );
		return list.Select( RpConfig.NormalizeMapId ).Where( id => id.Length > 0 ).Distinct().Take( 32 ).ToArray();
	}
}
