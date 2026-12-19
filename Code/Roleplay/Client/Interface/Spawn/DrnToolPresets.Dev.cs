using System.Linq;
using Sandbox;

#if !SERVER
namespace DarkRPNext.Client;

/// <summary>Editor dev session helper for the preset screen checks (Docs/Team/screenchecks/ui-tools.md shots 15–16):
/// drives the open Tools tab's preset row through its own handlers. Inactive outside the dev session.</summary>
public partial class DrnToolPresets
{
	[ConCmd( "rp_dev_tool_preset", Help = "Editor dev session, Q open on Tools: save <name> | apply <name> | delete (opens the confirm dialog) | defaults." )]
	public static void DevToolPresetCommand( string action = "", string presetName = "" )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_tool_preset works only in the editor dev session (rp_dev_session 1)." ); return; }
		var row = Game.ActiveScene?.Get<SpawnMenuHost>()?.Panel?.Descendants.OfType<DrnToolPresets>().FirstOrDefault( p => p.IsValid() && p.IsVisible );
		if ( row is null ) { Log.Info( "rp_dev_tool_preset: open Q on the Tools tab with a tool that has settings first." ); return; }
		switch ( (action ?? "").Trim().ToLowerInvariant() )
		{
			case "save":
				row.name = string.IsNullOrWhiteSpace( presetName ) ? "Test" : presetName;
				row.Save();
				break;
			case "apply":
				var found = row.presets.FirstOrDefault( p => p.Name == presetName ) ?? row.presets.FirstOrDefault();
				if ( found != null ) row.Apply( found.Id.ToString() );
				break;
			case "delete":
				row.AskDelete( row );
				break;
			case "defaults":
				row.Reset();
				break;
			default:
				Log.Info( "rp_dev_tool_preset save <name> | apply <name> | delete | defaults" );
				return;
		}
		row.StateHasChanged();
	}
}
#endif
