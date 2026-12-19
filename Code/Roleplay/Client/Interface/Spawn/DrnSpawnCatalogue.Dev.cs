using System;
using System.Linq;
using Sandbox;

#if !SERVER
namespace DarkRPNext.Client;

/// <summary>
/// Editor dev session helpers for screen checks (Docs/Team/screenchecks/ui-spawn.md). They open the Q menu without
/// the key and bring up states a single editor client can't reach: limits (Sandbox enforces them only in
/// multiplayer), Building off, favourites and a saved duplicator copy. Every command does nothing outside the dev
/// session, and the previews only change what this client draws; the host still checks every placement.
/// </summary>
public partial class DrnSpawnCatalogue
{
	private enum DevLimit { Off, Half, Full }

	private static DevLimit devLimits;
	private static bool devBuildingOff;

	private static bool DevLimitsOn => devLimits != DevLimit.Off && DrnDevSession.Active;
	private static bool DevBuildingOff => devBuildingOff && DrnDevSession.Active;
	private static int DevRevision => HashCode.Combine( DevLimitsOn ? (int)devLimits : 0, DevBuildingOff );

	// Stand-in maximums for the limit preview; real ones come from the host's LimitsSystem.
	private static int DevMax( string category ) => category switch
	{
		PropLimit => 60,
		BuilderLimit => 40,
		EntityLimit => 12,
		LightLimit => 6,
		_ => -1,
	};

	private static LimitUse DevUse( string category )
	{
		var max = DevMax( category );
		if ( max < 0 ) return null;
		string label;
		try { label = LocalizedText.Resolve( category ); } catch { label = null; }
		return new LimitUse( category, string.IsNullOrWhiteSpace( label ) ? category.TrimStart( '#' ) : label, devLimits == DevLimit.Full ? max : max / 2, max );
	}

	private static bool Dev( string command )
	{
		if ( DrnDevSession.Active ) return true;
		Log.Info( $"{command} works only in the editor dev session (rp_dev_session 1)." );
		return false;
	}

	private static DrnSpawnCatalogue Live() =>
		Game.ActiveScene?.Get<SpawnMenuHost>()?.Panel?.Descendants.OfType<DrnSpawnCatalogue>().FirstOrDefault( c => c.IsValid() && !c.IsDeleting );

	private static DrnSpawnCatalogue LiveOrSay( string command )
	{
		var cat = Live();
		if ( cat == null ) Log.Info( $"{command}: open the Q menu first (rp_dev_spawn_open)." );
		return cat;
	}

	[ConCmd( "rp_dev_spawn_open", Help = "Editor dev session: open the Q menu pinned (no key) at a section: props, entities, tools, dupes, utilities; optional filter chip id and search text." )]
	public static void DevOpenCommand( string section = "props", string filter = "", string query = "" )
	{
		if ( !Dev( "rp_dev_spawn_open" ) ) return;
		var id = (section ?? "").Trim().ToLowerInvariant();
		if ( Sections.All( s => s.Id != id ) ) { Log.Info( "rp_dev_spawn_open <props|entities|tools|dupes|utilities> [filter] [search]" ); return; }
		if ( Game.ActiveScene?.Get<SpawnMenuHost>() is not { } host ) { Log.Info( "rp_dev_spawn_open: no Q menu in this scene." ); return; }
		if ( !SpawnMenuHost.IsOpen ) host.TogglePin();
		SpawnMenuHost.SwitchMode( nameof( DrnSpawnCatalogue ) );
		if ( Live() is not { } cat ) { Log.Info( "rp_dev_spawn_open: the catalogue isn't mounted yet; run it again in a moment." ); return; }
		if ( cat.section != id ) cat.Go( id );
		if ( !string.IsNullOrWhiteSpace( filter ) ) cat.SetFilter( filter.Trim() );
		cat.SetQuery( query ?? "" );
		Log.Info( $"Q menu: {id}{(string.IsNullOrWhiteSpace( filter ) ? "" : $" · {filter}")}{(string.IsNullOrWhiteSpace( query ) ? "" : $" · \u201c{query}\u201d")}." );
	}

	[ConCmd( "rp_dev_spawn_close", Help = "Editor dev session: unpin and close the Q menu opened by rp_dev_spawn_open." )]
	public static void DevCloseCommand()
	{
		if ( !Dev( "rp_dev_spawn_close" ) ) return;
		if ( SpawnMenuHost.IsOpen && Game.ActiveScene?.Get<SpawnMenuHost>() is { } host ) host.TogglePin();
	}

	[ConCmd( "rp_dev_spawn_place", Help = "Editor dev session: place the first N visible Props or Entities tiles (each is one undo entry and one Recent entry)." )]
	public static void DevPlaceCommand( int count = 3 )
	{
		if ( !Dev( "rp_dev_spawn_place" ) || LiveOrSay( "rp_dev_spawn_place" ) is not { } cat ) return;
		if ( cat.section is not ("props" or "entities") ) { Log.Info( "rp_dev_spawn_place: open Props or Entities first." ); return; }
		var items = cat.VisibleItems().Take( Math.Clamp( count, 1, 40 ) ).ToList();
		foreach ( var item in items ) cat.Place( item );
		Log.Info( $"rp_dev_spawn_place: placing {items.Count}." );
	}

	[ConCmd( "rp_dev_spawn_point", Help = "Editor dev session: show tile N (from 0) of the visible Props or Entities grid in the details pane, as if pointed at." )]
	public static void DevPointCommand( int index = 0 )
	{
		if ( !Dev( "rp_dev_spawn_point" ) || LiveOrSay( "rp_dev_spawn_point" ) is not { } cat ) return;
		var item = cat.VisibleItems().ElementAtOrDefault( Math.Max( 0, index ) );
		if ( item == null ) { Log.Info( "rp_dev_spawn_point: no tile there." ); return; }
		cat.Point( item );
	}

	[ConCmd( "rp_dev_spawn_favorite", Help = "Editor dev session: add the first N visible Props or Entities tiles to Favorites (on this computer, like the star)." )]
	public static void DevFavoriteCommand( int count = 4 )
	{
		if ( !Dev( "rp_dev_spawn_favorite" ) || LiveOrSay( "rp_dev_spawn_favorite" ) is not { } cat ) return;
		var added = 0;
		foreach ( var item in cat.VisibleItems().Take( Math.Clamp( count, 1, 24 ) ).ToList() )
		{
			if ( IsFavorite( item ) ) continue;
			cat.ToggleFavorite( item );
			added++;
		}
		Log.Info( $"rp_dev_spawn_favorite: {added} added." );
	}

	[ConCmd( "rp_dev_spawn_limits", Help = "Editor dev session: preview building limits in the Q menu: off, half (line shown, nothing locked) or full (Props and Entities tiles locked)." )]
	public static void DevLimitsCommand( string mode = "half" )
	{
		if ( !Dev( "rp_dev_spawn_limits" ) ) return;
		devLimits = (mode ?? "").Trim().ToLowerInvariant() switch { "half" => DevLimit.Half, "full" => DevLimit.Full, _ => DevLimit.Off };
		Log.Info( $"Q limit preview: {devLimits.ToString().ToLowerInvariant()} (this client only; the host still decides)." );
	}

	[ConCmd( "rp_dev_spawn_building_off", Help = "Editor dev session: 1 previews the Q menu with Building off (locked tiles and the reason line); 0 shows it as it really is." )]
	public static void DevBuildingOffCommand( int off = 1 )
	{
		if ( !Dev( "rp_dev_spawn_building_off" ) ) return;
		devBuildingOff = off != 0;
		Log.Info( devBuildingOff ? "Q preview: Building off (this client only)." : "Q preview: Building as it really is." );
	}

	[ConCmd( "rp_dev_spawn_dupe", Help = "Editor dev session: save, rename or delete for Q · Dupes. save stores the props near you as a saved copy with its picture; rename and delete open those on the newest copy." )]
	public static void DevDupeCommand( string action = "save" )
	{
		if ( !Dev( "rp_dev_spawn_dupe" ) ) return;
		switch ( (action ?? "").Trim().ToLowerInvariant() )
		{
			case "save": DevSaveDupe(); return;
			case "rename" or "delete":
				if ( LiveOrSay( "rp_dev_spawn_dupe" ) is not { } cat ) return;
				if ( cat.section != "dupes" ) cat.Go( "dupes" );
				if ( cat.SavedDupes().FirstOrDefault() is not { } newest ) { Log.Info( "rp_dev_spawn_dupe: no saved copy yet (rp_dev_spawn_dupe save)." ); return; }
				if ( action.Trim().ToLowerInvariant() == "rename" ) cat.StartRename( newest );
				else cat.DeleteDupe( cat, newest );
				return;
			default: Log.Info( "rp_dev_spawn_dupe <save|rename|delete>" ); return;
		}
	}

	[ConCmd( "rp_dev_spawn_confirm", Help = "Editor dev session: open a Utilities confirm card: undoall or cleanup." )]
	public static void DevConfirmCommand( string which = "undoall" )
	{
		if ( !Dev( "rp_dev_spawn_confirm" ) || LiveOrSay( "rp_dev_spawn_confirm" ) is not { } cat ) return;
		if ( cat.section != "utilities" ) cat.Go( "utilities" );
		if ( (which ?? "").Trim().ToLowerInvariant() == "cleanup" ) { cat.SetFilter( BuildingTools ); cat.CleanupMine( cat ); }
		else { cat.SetFilter( UndoList ); cat.UndoAll( cat ); }
	}

	// The same save as the duplicator tool's (Storage "dupe" entry, dupe.json, packages meta, picture), from the
	// props within a few metres of the player instead of a toolgun selection.
	private static void DevSaveDupe()
	{
		var player = Player.FindLocalPlayer();
		if ( player == null ) { Log.Info( "rp_dev_spawn_dupe save: no local player." ); return; }
		var origin = player.WorldPosition;
		var objects = Game.ActiveScene.GetAllComponents<Prop>().Select( p => p.GameObject )
			.Concat( Game.ActiveScene.GetAllComponents<BuilderProp>().Select( b => b.GameObject ) )
			.Where( o => o.IsValid() && o.Root == o && o.WorldPosition.Distance( origin ) < 600f )
			.Distinct().OrderBy( o => o.WorldPosition.Distance( origin ) ).Take( 8 ).ToList();
		if ( objects.Count == 0 ) { Log.Info( "rp_dev_spawn_dupe save: place a few props near you first (rp_dev_spawn_place 3)." ); return; }

		var data = Json.Serialize( DuplicationData.CreateFromObjects( objects, new Transform( origin, Rotation.FromYaw( player.WorldRotation.Yaw() ) ) ) );
		var storage = Storage.CreateEntry( "dupe" );
		storage.SetMeta( "packages", Cloud.ResolvePrimaryAssetsFromJson( data ).Select( x => x.FullIdent ) );
		storage.SetMeta( "name", $"Dev sample ({objects.Count} props)" );
		storage.Files.WriteAllText( "/dupe.json", data );
		using ( var bitmap = SandboxWorkshop.CreatePreview() )
		{
			DuplicatorTool.RenderIconToBitmap( data, bitmap );
			storage.SetThumbnail( bitmap );
		}
		if ( Live() is { } cat ) { cat.saved = null; cat.StateHasChanged(); }
		Log.Info( $"rp_dev_spawn_dupe save: saved {objects.Count} props as a copy." );
	}
}
#endif
