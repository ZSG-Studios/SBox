using System;
using System.Collections.Generic;

namespace DarkRPNext.Api;

public static partial class Rp
{
	/// <summary>Read the host's validated settings on the game thread without loading or changing files.</summary>
	public static class Settings
	{
		/// <summary>Immutable settings for the selected map, or null when unavailable. Capture once per operation.</summary>
		public static RpSettings Current => RpConfig.ActiveMapSettings;

		/// <summary>Returns false when unavailable or unknown. A known disabled switch returns true and outputs false.</summary>
		public static bool TryGetModule( string module, out bool enabled )
		{
			enabled = false;
			return Current?.TryGetModule( module, out enabled ) == true;
		}

		/// <summary>Detached switches in ordinal name order, or an empty list when unavailable.</summary>
		public static IReadOnlyList<KeyValuePair<string, bool>> GetModules() =>
			Current?.GetModules() ?? Array.Empty<KeyValuePair<string, bool>>();

		/// <summary>
		/// An addon's own Bool setting (declared in its .drnsettings): the map value, else the operator value, else the addon
		/// default. False when settings are unavailable or the addon doesn't declare a Bool with that key.
		/// </summary>
		public static bool TryGetAddonBool( string pack, string key, out bool value )
		{
			value = false;
			if ( Current?.TryGetAddon( pack, key, out var setting ) != true || setting.Value is not bool flag ) return false;
			value = flag;
			return true;
		}

		/// <summary>An addon's own Int setting, always within its declared Min..Max. Same layering as <see cref="TryGetAddonBool"/>.</summary>
		public static bool TryGetAddonInt( string pack, string key, out int value )
		{
			value = 0;
			if ( Current?.TryGetAddon( pack, key, out var setting ) != true || setting.Value is not int number ) return false;
			value = number;
			return true;
		}

		/// <summary>An addon's own Text setting (one plain line, up to 256 characters). Same layering as <see cref="TryGetAddonBool"/>.</summary>
		public static bool TryGetAddonText( string pack, string key, out string value )
		{
			value = null;
			if ( Current?.TryGetAddon( pack, key, out var setting ) != true || setting.Value is not string text ) return false;
			value = text;
			return true;
		}

		/// <summary>Every declared addon setting with its effective value and where it came from (addon, operator or map).</summary>
		public static IReadOnlyList<AddonSettingValue> GetAddonSettings() =>
			Current?.AddonSettings() ?? Array.Empty<AddonSettingValue>();
	}
}
