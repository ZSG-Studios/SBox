using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Preferences for new grants, the owner list and self-only rights inspection. Never gate revocation or existing access on these values.</summary>
internal sealed class PropertySharingConfig
{
	internal const string Path = "darkrp/property-sharing.json";

	private sealed record Snapshot( bool AllowUseGrants, bool AllowLockGrants, bool ShowAccessList, bool ShowMyRights );
	private static readonly Snapshot defaults = new( true, true, true, true );
	private Snapshot current;
	private bool loading;
	private bool interrupted;

	internal bool AllowUseGrants => !loading && (current ?? defaults).AllowUseGrants;
	internal bool AllowLockGrants => !loading && (current ?? defaults).AllowLockGrants;
	internal bool ShowAccessList => (current ?? defaults).ShowAccessList;
	internal bool ShowMyRights => (current ?? defaults).ShowMyRights;

	/// <summary>Check the result before using defaults. Only initial absence is a successful missing-file read.</summary>
	internal bool TryReload( out string error )
	{
		// Reentrant initialization must not let an older read reopen grants.
		if ( loading )
		{
			interrupted = true;
			error = $"Already loading {Path}.";
			return false;
		}

		loading = true;
		interrupted = false;
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			var exists = data.FileExists( Path );
			if ( interrupted ) return false;
			if ( !exists )
			{
				if ( current is not null )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( interrupted || json is null ) return false;

			error = $"Invalid {Path}. Use boolean AllowUseGrants, AllowLockGrants, ShowAccessList and ShowMyRights at most once each.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? use = null;
			bool? locks = null;
			bool? showList = null;
			bool? showMine = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
				switch ( field.Name )
				{
					case nameof( AllowUseGrants ) when !use.HasValue:
						use = field.Value.GetBoolean();
						break;
					case nameof( AllowLockGrants ) when !locks.HasValue:
						locks = field.Value.GetBoolean();
						break;
					case nameof( ShowAccessList ) when !showList.HasValue:
						showList = field.Value.GetBoolean();
						break;
					case nameof( ShowMyRights ) when !showMine.HasValue:
						showMine = field.Value.GetBoolean();
						break;
					default:
						return false;
				}
			}

			current = new Snapshot( use ?? defaults.AllowUseGrants, locks ?? defaults.AllowLockGrants,
				showList ?? defaults.ShowAccessList, showMine ?? defaults.ShowMyRights );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
		finally
		{
			loading = false;
		}
	}
}
