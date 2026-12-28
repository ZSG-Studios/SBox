#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

/// <summary>
/// DarkRP Next's starting weapons (user decision 2026-12-18): physics gun and tool gun only. No guns, no
/// camera, no crowbar. Applied on the host through Sandbox's <c>Global.IPlayerEvents.OnPlayerLoadout</c>,
/// never by editing <c>player.prefab</c>. Jobs and bought weapon items still give their own weapons.
/// </summary>
internal static class DrnStartingLoadout
{
	/// <summary>Built-in list: weapon prefab resource paths, in hotbar order.</summary>
	internal static IReadOnlyList<string> Default { get; } = new[]
	{
		"weapons/physgun/physgun.prefab",
		"weapons/toolgun/toolgun.prefab",
	};

	/// <summary>
	/// The list to give for these settings (<c>RpSettings.StartingLoadout</c>, Settings 0704a2a), or null to leave
	/// Sandbox's own starting items untouched (<c>StartingLoadoutEnabled</c> off). No settings loaded: the built-in list.
	/// </summary>
	internal static IReadOnlyList<string> For( RpSettings settings ) => settings is null ? Default : settings.StartingLoadout;

	/// <summary>Compare prefab paths the way the engine reports them: no leading slash, any case.</summary>
	internal static string Key( string path ) => (path ?? "").Trim().TrimStart( '/' ).ToLowerInvariant();
}
#endif
