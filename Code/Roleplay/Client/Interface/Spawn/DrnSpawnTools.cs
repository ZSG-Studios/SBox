using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// The Q catalogue's view of approved tool modes. <see cref="DrnToolPolicy"/> is the only list;
/// this class groups it for display and routes selection to the Sandbox toolgun. The server
/// revalidates every tool selection and action, so nothing here grants a right.
/// </summary>
internal static class DrnSpawnTools
{
	internal sealed record Group( string Title, string[] Modes );

	// Plan Part IX's approved modes, without SelectTool: it works only through Sandbox's pips, which DarkRP Next hides
	// (DrnSpawnHide.scss). C selection comes from DrnPickLayer instead.
	internal static readonly Group[] Groups =
	{
		new( "Construction", ["BuilderTool"] ),
		new( "Structural", ["WeldTool", "RopeTool", "BallSocketTool", "SliderTool", "ElasticTool", "NoCollideTool"] ),
		new( "Editing", ["RemoverTool", "ColourTool", "MaterialTool", "InflatorTool"] ),
		new( "Utilities", ["LightTool", "ButtonTool", "CameraTool"] ),
		new( "Duplication", ["DuplicatorTool"] ),
	};

	internal static TypeDescription Find( string mode )
	{
		if ( string.IsNullOrWhiteSpace( mode ) || !DrnToolPolicy.Allows( mode ) ) return null;
		return Game.TypeLibrary.GetTypes<ToolMode>()
			.FirstOrDefault( t => !t.IsAbstract && t.TargetType.Name == mode );
	}

	/// <summary>Approved modes that exist in this build, in display order.</summary>
	internal static IEnumerable<(Group Group, TypeDescription Type)> Available()
	{
		foreach ( var group in Groups )
			foreach ( var mode in group.Modes )
				if ( Find( mode ) is { } type ) yield return (group, type);
	}

	private static bool acknowledged;

	/// <summary>
	/// True once the host has answered with its projected tool list (Protection's building
	/// policy, carried by the private layout reply). Before that nothing is greyed out.
	/// </summary>
	internal static bool Known
	{
		get
		{
			if ( DrnLoadout.Ready ) acknowledged = true;
			return acknowledged;
		}
	}

	/// <summary>
	/// The host lists the approved modes whenever Building is on, toolgun or not (choosing one grants the toolgun),
	/// so an acknowledged empty list means Building is off.
	/// </summary>
	internal static bool NoBuilding => Known && DrnLoadout.ToolNames.Length == 0;

	/// <summary>Advice only: the host still checks every selection and every tool action.</summary>
	internal static bool Approved( string mode ) =>
		DrnToolPolicy.Allows( mode ) && (!Known || DrnLoadout.ToolNames.Contains( mode, StringComparer.Ordinal ));

	/// <summary>One short reason for a dimmed tool or prop.</summary>
	internal static string Unavailable => NoBuilding ? "Building is off right now" : "Not available in this city";

	/// <summary>Changes whenever the projected list changes, for render hashes.</summary>
	internal static int PolicyRevision => HashCode.Combine( Known, string.Join( '|', DrnLoadout.ToolNames ) );

	internal static string Title( TypeDescription type ) => LocalizedText.Resolve( type?.Title ?? "" );

	/// <summary>The tool's own description, or null when it only inherits the engine's generic component text.</summary>
	internal static string Description( TypeDescription type )
	{
		var text = type?.Description;
		if ( string.IsNullOrWhiteSpace( text ) || text == Game.TypeLibrary.GetType<Component>()?.Description ) return null;
		return LocalizedText.Resolve( text );
	}

	internal static ToolMode Current => Player.FindLocalPlayer()?.GetWeapon<Toolgun>()?.GetCurrentMode();

	internal static bool IsCurrent( string mode ) => Current?.GetType().Name == mode;

	/// <summary>Requests a tool mode through the same path as the Sandbox tools tab.</summary>
	internal static bool Select( string mode )
	{
		var type = Find( mode );
		var inventory = Player.FindLocalPlayer()?.GetComponent<PlayerInventory>();
		if ( type is null || !inventory.IsValid() || !Approved( mode ) ) return false;
		if ( Game.ActiveScene?.Get<SpawnMenuHost>() is { } host ) host.InspectingSelection = false;
		inventory.SetToolMode( type.ClassName );
		return true;
	}
}
