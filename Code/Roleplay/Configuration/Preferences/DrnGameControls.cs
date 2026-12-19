using System;
using System.Collections.Generic;
using System.Linq;
#if !SERVER
using Sandbox;
#endif

namespace DarkRPNext.Client;

/// <param name="Action">The s&amp;box input action, as named in ProjectSettings/Input.config.</param>
/// <param name="Group">Settings · Controls group: Menus, Building, World, Driving, Movement, Combat.</param>
/// <param name="Label">English label for the settings screen.</param>
/// <param name="Purpose">One sentence on what it does in DarkRP Next.</param>
public sealed record DrnGameControlDefinition( string Action, string Group, string Label, string Purpose );

/// <summary>
/// s&amp;box game actions that stay on the engine's own bindings because a DarkRP Next key can't hold them: mouse buttons
/// (attacks, tool settings) and Enter (chat). Mouse-wheel slot switching and Mouse4 (last weapon) are not listed and also stay
/// on the engine (Coordinator ruling, 2026-12-18). The player
/// rebinds these in the game's own controls, which s&amp;box saves per player and restores on every join. Settings · Controls
/// lists them with their current key (<see cref="Key"/>). Every other DarkRP Next key, the engine keys Q, C, Tab, E, 1–0,
/// driving, sprint, walk, crouch and the rest included, is a <see cref="DrnControl"/> in <see cref="DrnControlCatalog.Every"/>.
/// </summary>
public static class DrnGameControls
{
	public static IReadOnlyList<DrnGameControlDefinition> All { get; } = Array.AsReadOnly( new[]
	{
		new DrnGameControlDefinition( "ToolMenu", "Building", "Tool settings", "Opens the current tool's settings." ),
		new DrnGameControlDefinition( "Chat", "Menus", "Chat", "Opens chat." ),
		new DrnGameControlDefinition( "attack1", "Combat", "Primary attack", "Fires or uses the item in your hands." ),
		new DrnGameControlDefinition( "attack2", "Combat", "Secondary attack", "Aims or uses the item's second action." ),
	} );

	/// <summary>Groups in screen order, DarkRP Next shortcut groups first (see <see cref="DrnControlCatalog"/>).</summary>
	public static IReadOnlyList<string> Groups { get; } = Array.AsReadOnly( new[] { "Menus", "Building", "World", "Driving", "Movement", "Combat" } );

	/// <summary>
	/// The key the player has bound to <paramref name="action"/> right now, for display ("Q", "Mouse 3"); empty when
	/// unbound or unreadable. Read it each time the screen opens: the player can change it in the game's controls.
	/// </summary>
	public static string Key( string action )
	{
#if SERVER
		return "";
#else
		try
		{
			var origin = Input.GetButtonOrigin( action, false );
			return string.IsNullOrWhiteSpace( origin ) ? "" : origin.ToUpperInvariant();
		}
		catch ( Exception ) { return ""; }
#endif
	}

	public static DrnGameControlDefinition Find( string action ) =>
		All.FirstOrDefault( d => string.Equals( d.Action, action, StringComparison.OrdinalIgnoreCase ) );
}
