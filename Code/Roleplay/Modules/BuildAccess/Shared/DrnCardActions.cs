namespace DarkRPNext;

/// <summary>
/// C card actions Sandbox's providers lack: freeze, unfreeze, colour and material. The menu only offers them; the host
/// checks the caller, the object and the value again before anything changes (DrnCardActions.Server.cs).
/// </summary>
internal static partial class DrnCardActions
{
	internal enum Kind { Freeze, Unfreeze, Colour, Material }

	private static readonly (string Name, Color Value)[] Colours =
	{
		("White (reset)", Color.White), ("Black", Color.Black), ("Red", Color.Red), ("Orange", Color.Orange),
		("Yellow", Color.Yellow), ("Green", Color.Green), ("Blue", Color.Blue), ("Magenta", Color.Magenta),
	};

	private const int Materials = 8;

	[ContextMenu( Order = 140 )]
	static void Build( ContextMenuBuilder menu )
	{
		var target = menu.Target;
		if ( target.Tags.Has( "player" ) || target.Tags.Has( "world" ) || target.FindPlayer().IsValid() ) return;
		if ( target.GetComponent<Ownable>( true ) is null ) return;

		if ( target.GetComponent<Rigidbody>() is { } body )
		{
			if ( body.MotionEnabled ) menu.AddOption( "Freeze", () => Request( target, Kind.Freeze, default, null ), "ac_unit" );
			else menu.AddOption( "Unfreeze", () => Request( target, Kind.Unfreeze, default, null ), "play_arrow" );
		}

		if ( !target.GetComponentsInChildren<ModelRenderer>().Any() ) return;
		if ( DrnToolPolicy.Allows( "ColourTool" ) )
		{
			var colours = menu.AddSubmenu( "Colour", "palette" );
			foreach ( var (name, value) in Colours )
				colours.AddOption( name, () => Request( target, Kind.Colour, value, null ) );
		}
		if ( DrnToolPolicy.Allows( "MaterialTool" ) )
		{
			var materials = menu.AddSubmenu( "Material", "texture" );
			materials.AddOption( "Original (reset)", () => Request( target, Kind.Material, default, "" ) );
			foreach ( var choice in DrnMaterialPolicy.Choices().Take( Materials ) )
			{
				var path = choice.Path;
				materials.AddOption( choice.Title, () => Request( target, Kind.Material, default, path ) );
			}
		}
	}

	[Rpc.Host]
	static void Request( GameObject target, Kind kind, Color colour, string material )
	{
#if SERVER
		Apply( Rpc.Caller, target, kind, colour, material );
#endif
	}
}
