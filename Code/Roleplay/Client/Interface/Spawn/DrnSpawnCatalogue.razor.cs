using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The DarkRP Next Q menu: Props, Entities, Tools, Dupes and Utilities. It is a <see cref="SpawnMenuHost"/> mode, so the
/// host keeps owning hold/toggle input and the selection outline; this panel is only the presentation. Placement and
/// tool selection go through the same Sandbox calls as before, and the server still decides every one of them.
/// </summary>
public partial class DrnSpawnCatalogue
{
	internal sealed record Item( string Ident, string Title, string Group, bool Builder );

	internal const string SectionKey = "drn.ui.spawn.tab";
	private const string MaterialKey = "builder.material"; // Shared with Sandbox's builder tool.
	internal const string All = "all", Favorites = "favorites", Recent = "recent";

	internal static readonly DrnTabs.Tab[] Sections =
	{
		new( "props", "Props", "view_in_ar" ),
		new( "entities", "Entities", "category" ),
		new( "tools", "Tools", "handyman" ),
		new( "dupes", "Dupes", "content_copy" ),
		new( "utilities", "Utilities", "tune" ),
	};

	// The curated spawnlists shipped with the gamemode. No workshop browsing.
	private static readonly string[] SetPaths =
	{
		"spawnlists/sandbox/steel_structures.spawn",
		"spawnlists/sandbox/gears.spawn",
		"spawnlists/sandbox/wheels.spawn",
		"spawnlists/sandbox/robotics.spawn",
	};

	private string section = ReadSection();
	private string query = "", filter = All;
	private bool narrow, tight;
	private Material builderMaterial;
	private string builderMaterialPath;

	private static string ReadSection()
	{
		string value;
		try { value = Game.Cookies.Get( SectionKey, "props" ); }
		catch { value = "props"; }
		return Sections.Any( s => s.Id == value ) ? value : "props";
	}

	private void Go( string next )
	{
		if ( section == next || Sections.All( s => s.Id != next ) ) return;
		section = next;
		filter = next == "utilities" ? UndoList : All;
		query = "";
		renameId = null;
		if ( next == "utilities" ) DrnSpawnUndo.Request();
		saved = null;
		pickingMaterial = false;
		pointed = null;
		shownLimit = PageSize;
		try { Game.Cookies.Set( SectionKey, next ); } catch { }
		StateHasChanged();
	}

	private void SetFilter( string value ) { filter = value; shownLimit = PageSize; StateHasChanged(); }
	private void SetQuery( string value ) { query = value ?? ""; shownLimit = PageSize; StateHasChanged(); }

	// The grid draws one page of tiles at a time; "Show more" under the last row adds the next page, so every
	// item stays reachable from All without drawing hundreds of previews at once.
	private const int PageSize = 400;
	private int shownLimit = PageSize;
	private int hiddenItems;

	private void ShowMore() { shownLimit += PageSize; StateHasChanged(); }

	// ── Props ────────────────────────────────────────────────────────────────

	private static IEnumerable<SpawnlistResource> Sets() =>
		SetPaths.Select( path => ResourceLibrary.Get<SpawnlistResource>( path ) ).Where( list => list != null );

	private string MaterialPath()
	{
		string path;
		try { path = Game.Cookies.Get( MaterialKey, BuilderCatalog.DefaultMaterial ); }
		catch { path = BuilderCatalog.DefaultMaterial; }
		// A saved choice the host's rule refuses (or no longer finds) falls back to the default.
		if ( string.IsNullOrWhiteSpace( path ) || !DrnMaterialPolicy.Allows( path ) ) path = BuilderCatalog.DefaultMaterial;
		if ( path != builderMaterialPath )
		{
			builderMaterialPath = path;
			try { builderMaterial = Material.Load( path ); } catch { builderMaterial = null; }
		}
		return path;
	}

	private IEnumerable<Item> Shapes()
	{
		var material = MaterialPath();
		foreach ( var piece in BuilderCatalog.All )
		{
			if ( piece == null || string.IsNullOrWhiteSpace( piece.Id ) ) continue;
			yield return new Item( $"builder:{BuilderSpawner.MakeData( piece.Id, material )}", piece.Id, piece.Category, true );
		}
	}

	private static IEnumerable<Item> SetItems()
	{
		foreach ( var list in Sets() )
		{
			foreach ( var entry in list.Items ?? new() )
			{
				if ( entry == null || entry.Kind != SpawnlistItemKind.Item ) continue;
				var ident = entry.GetIdent();
				if ( string.IsNullOrWhiteSpace( ident ) ) continue;
				var title = !string.IsNullOrWhiteSpace( entry.Title ) ? LocalizedText.Resolve( entry.Title )
					: System.IO.Path.GetFileNameWithoutExtension( SpawnlistItem.ParseIdent( ident ).Path ?? ident ).Replace( '_', ' ' );
				yield return new Item( ident, title, list.DisplayName, false );
			}
		}
	}

	private IEnumerable<Item> PropItems() => Shapes().Concat( SetItems() );

	// The Props sub-menu: one chip per view with its item count.
	private DrnTabs.Tab[] PropFilters()
	{
		var items = PropItems().ToList();
		int CountOf( string group ) => items.Count( i => i.Group == group );
		return new DrnTabs.Tab[]
			{
				new( All, "All", Count: items.Count ),
				new( Favorites, "Favorites", "star", Count: DrnSpawnShelf.Favorites.Count( e => ShelfItem( e ) != null ) ),
				new( Recent, "Recent", "history", Count: DrnSpawnShelf.Recent.Count( e => ShelfItem( e ) != null ) ),
			}
			.Concat( BuilderCatalog.Categories.Select( c => new DrnTabs.Tab( c, c, Count: CountOf( c ) ) ) )
			.Concat( Sets().Select( s => new DrnTabs.Tab( s.DisplayName, s.DisplayName, Count: CountOf( s.DisplayName ) ) ) )
			.Where( t => t.Id is All or Favorites or Recent || t.Count > 0 )
			.ToArray();
	}

	// ── Entities ─────────────────────────────────────────────────────────────

	/// <summary>
	/// The entities DarkRP Next offers in Q: seats, lights and the TV. Pickups (free ammo and health), NPCs,
	/// weapons and effect volumes are left out. Presentation only: the host inspects every placed prefab.
	/// </summary>
	internal static readonly HashSet<string> EntityAllowlist = new( StringComparer.OrdinalIgnoreCase )
	{
		"entities/sents/chairs/car-seat.sent",
		"entities/sents/chairs/dentist-chair.sent",
		"entities/sents/chairs/kickstool.sent",
		"entities/sents/chairs/ladder.sent",
		"entities/sents/chairs/office-chair.sent",
		"entities/sents/chairs/plastic-chair.sent",
		"entities/sents/chairs/toilet.sent",
		"entities/sents/chairs/trolley.sent",
		"entities/sents/chairs/wooden-chair.sent",
		"entities/sents/lights/bulblight.sent",
		"entities/sents/lights/spotlight.sent",
		"entities/sents/tv/tv.sent",
	};

	private static bool Spawnable( ScriptedEntity e ) =>
		e != null && !e.IsRemote && e.IsMountAvailable && !string.IsNullOrWhiteSpace( e.ResourcePath ) &&
		EntityAllowlist.Contains( e.ResourcePath.Replace( '\\', '/' ).TrimStart( '/' ) );

	private static string EntityTitle( ScriptedEntity e )
	{
		string title = null;
		try { title = LocalizedText.Resolve( e.Title ); } catch { }
		return string.IsNullOrWhiteSpace( title ) ? System.IO.Path.GetFileNameWithoutExtension( e.ResourcePath ) : title;
	}

	private static IEnumerable<Item> EntityItems()
	{
		IEnumerable<ScriptedEntity> all;
		try { all = ResourceLibrary.GetAll<ScriptedEntity>().Where( Spawnable ).ToList(); }
		catch { yield break; }
		foreach ( var e in all.OrderBy( EntityTitle, StringComparer.CurrentCultureIgnoreCase ) )
			yield return new Item( $"entity:{e.ResourcePath}", EntityTitle( e ), SpawnMenuCategory.Root( e.Category ), false );
	}

	private static DrnTabs.Tab[] EntityFilters()
	{
		List<Item> items;
		try { items = EntityItems().ToList(); }
		catch { items = new(); }
		var groups = items.Select( i => i.Group ).Distinct( StringComparer.OrdinalIgnoreCase ).ToList();
		return new DrnTabs.Tab[] { new( All, "All", Count: items.Count ) }
			.Concat( SpawnMenuCategory.OrderByCategory( groups, g => g ).Select( g => new DrnTabs.Tab( g, GroupTitle( g ),
				Count: items.Count( i => string.Equals( i.Group, g, StringComparison.OrdinalIgnoreCase ) ) ) ) )
			.ToArray();
	}

	private static string GroupTitle( string group )
	{
		try { var t = LocalizedText.Resolve( SpawnMenuCategory.Title( group ) ); if ( !string.IsNullOrWhiteSpace( t ) ) return t; } catch { }
		return string.IsNullOrWhiteSpace( group ) ? "Other" : group;
	}

	// ── Shared grid ──────────────────────────────────────────────────────────

	private DrnTabs.Tab[] Filters() => section switch
	{
		"props" => PropFilters(),
		"entities" => EntityFilters(),
		_ => Array.Empty<DrnTabs.Tab>()
	};

	private List<Item> VisibleItems()
	{
		IEnumerable<Item> items = section switch
		{
			"props" => filter switch
			{
				Favorites => DrnSpawnShelf.Favorites.Select( ShelfItem ).Where( i => i != null ),
				Recent => DrnSpawnShelf.Recent.Select( ShelfItem ).Where( i => i != null ),
				All => PropItems(),
				_ => PropItems().Where( i => i.Group == filter )
			},
			"entities" => EntityItems().Where( i => filter == All || string.Equals( i.Group, filter, StringComparison.OrdinalIgnoreCase ) ),
			_ => Enumerable.Empty<Item>()
		};
		var search = query?.Trim();
		if ( !string.IsNullOrWhiteSpace( search ) )
			items = items.Where( i => i.Title.Contains( search, StringComparison.OrdinalIgnoreCase ) ||
				i.Group.Contains( search, StringComparison.OrdinalIgnoreCase ) );
		var all = items.ToList();
		hiddenItems = Math.Max( 0, all.Count - shownLimit );
		return hiddenItems > 0 ? all.Take( shownLimit ).ToList() : all;
	}

	private Item ShelfItem( DrnSpawnShelf.Entry entry )
	{
		if ( entry?.Ident == null ) return null;
		if ( entry.Ident.StartsWith( "builder:", StringComparison.Ordinal ) )
		{
			var id = entry.Ident[8..].Split( '|' )[0];
			var piece = BuilderCatalog.Find( id );
			// Shapes follow the current material, like the Shapes list.
			return piece == null ? null : new Item( $"builder:{BuilderSpawner.MakeData( piece.Id, MaterialPath() )}", piece.Id, piece.Category, true );
		}
		// Only entries still in this build's catalogue.
		return PropItems().Concat( EntityItems() ).FirstOrDefault( i => i.Ident == entry.Ident );
	}

	private static string ShelfKey( Item item ) =>
		item.Builder ? "builder:" + item.Ident[8..].Split( '|' )[0] : item.Ident;

	private static bool IsFavorite( Item item ) =>
		DrnSpawnShelf.Favorites.Any( e => e.Ident == item.Ident || (item.Builder && e.Ident.StartsWith( ShelfKey( item ), StringComparison.Ordinal )) );

	// Empty and no-match states are one muted line at the top of the pane.
	private string EmptyLine() => !string.IsNullOrWhiteSpace( query ) ? $"Nothing matches \u201c{query.Trim()}\u201d." :
		filter == Favorites ? "No favorites yet. Right-click a prop to keep it here." :
		filter == Recent ? "Nothing placed yet." : "Nothing here.";

	private async void Place( Item item )
	{
		if ( item == null || string.IsNullOrWhiteSpace( item.Ident ) ) return;
		DrnSpawnShelf.Remember( ShelfKey( item ), item.Title );
		var (type, path, _) = SpawnlistItem.ParseIdent( item.Ident );
		string metadata = null;
		try { metadata = await ISpawner.ResolveMetadata( type, path ); }
		catch ( Exception ) { Log.Warning( "DarkRP Next catalogue could not prepare a placement." ); return; }
		if ( !IsValid || !SpawnMenuHost.IsOpen ) return;
		// The host validates the actor, Building, model policy, limits and ownership, and sends a reason on refusal.
		DrnSpawnUndo.Placed( item.Ident, item.Title );
		GameManager.Spawn( item.Ident, metadata );
	}

	private void ToggleFavorite( Item item )
	{
		if ( item == null ) return;
		var key = ShelfKey( item );
		var existing = DrnSpawnShelf.Favorites.FirstOrDefault( e => e.Ident == key || e.Ident == item.Ident );
		DrnSpawnShelf.ToggleFavorite( existing?.Ident ?? key, item.Title );
		StateHasChanged();
	}

	// ── Tools ────────────────────────────────────────────────────────────────

	// The Tools tab body is UI Tools' DrnSpawnToolsPage. Dupes still selects the duplicator through the same call.
	private void UseTool( string mode )
	{
		if ( DrnSpawnTools.Select( mode ) ) DrnSpawnShelf.Remember( "tool:" + mode, DrnSpawnTools.Title( DrnSpawnTools.Find( mode ) ) );
		StateHasChanged();
	}

	// ── Dupes ────────────────────────────────────────────────────────────────

	internal sealed record Saved( Storage.Entry Entry, string Title, DateTimeOffset? Created, bool Named );

	private List<Saved> saved;

	/// <summary>Saved copies on this computer, newest first. Read once per visit and after a save or delete.</summary>
	private List<Saved> SavedDupes()
	{
		if ( saved != null ) return saved;
		saved = new();
		IEnumerable<Storage.Entry> entries;
		try { entries = Storage.GetAll( "dupe" ).ToArray(); }
		catch { return saved; }
		foreach ( var entry in entries )
		{
			if ( entry == null || string.IsNullOrWhiteSpace( entry.Id ) ) continue;
			string title = null;
			DateTimeOffset? created = null;
			try { title = entry.GetMeta<string>( "name" ); } catch { }
			try { created = entry.Created; } catch { }
			saved.Add( new Saved( entry, string.IsNullOrWhiteSpace( title ) ? "Saved copy" : title.Trim(), created, !string.IsNullOrWhiteSpace( title ) ) );
		}
		saved = saved.OrderByDescending( s => s.Created ?? DateTimeOffset.MinValue ).ToList();
		return saved;
	}

	private List<Saved> VisibleDupes()
	{
		var search = query?.Trim();
		var all = SavedDupes();
		return string.IsNullOrWhiteSpace( search ) ? all : all.Where( s => s.Title.Contains( search, StringComparison.OrdinalIgnoreCase ) ).ToList();
	}

	private static Texture Thumbnail( Saved s )
	{
		try { return s.Entry.Thumbnail; } catch { return null; }
	}

	private static string Created( Saved s ) =>
		s.Created is { } at ? at.ToLocalTime().ToString( "d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture ) : null;

	private void SaveDupe( DuplicatorTool dupe )
	{
		if ( !dupe.IsValid() || string.IsNullOrEmpty( dupe.CopiedJson ) ) return;
		var before = SavedDupes().Select( s => s.Entry.Id ).ToHashSet();
		dupe.Save();
		saved = null;
		// Sandbox saves without a name: offer one straight away for the copy that just appeared.
		var made = SavedDupes().FirstOrDefault( s => !before.Contains( s.Entry.Id ) );
		if ( made != null ) StartRename( made );
		StateHasChanged();
	}

	// ── Rename (local saved copies; the name is the same "name" meta Sandbox's duplicator spawner reads) ──

	private const int RenameMax = 48;
	private string renameId, renameText = "";
	private int renamedRevision;

	private Saved Renaming() => renameId == null ? null : SavedDupes().FirstOrDefault( s => s.Entry.Id == renameId );

	private void StartRename( Saved s )
	{
		if ( s?.Entry == null ) return;
		renameId = s.Entry.Id;
		renameText = s.Named ? s.Title : "";
		StateHasChanged();
	}

	private void FinishRename( bool keep )
	{
		var target = Renaming();
		var name = (renameText ?? "").Trim();
		if ( name.Length > RenameMax ) name = name[..RenameMax];
		if ( keep && target != null && name.Length > 0 )
		{
			try { target.Entry.SetMeta( "name", name ); saved = null; renamedRevision++; }
			catch ( Exception ) { Log.Warning( "DarkRP Next could not rename a saved copy." ); }
		}
		renameId = null;
		renameText = "";
		StateHasChanged();
	}

	private void LoadDupe( Saved s )
	{
		if ( s?.Entry == null ) return;
		// Selects the duplicator through PlayerInventory.SetToolMode; the host checks the selection and every paste.
		try { DuplicatorTool.FromStorage( s.Entry ); }
		catch ( Exception ) { Log.Warning( "DarkRP Next could not load a saved copy." ); }
		StateHasChanged();
	}

	// Theme's confirm dialog asks first; Cancel, Escape or a click outside keeps the copy.
	private void DeleteDupe( Panel from, Saved s )
	{
		if ( s?.Entry == null ) return;
		DrnConfirm.Open( from ?? this, $"Delete \u201c{s.Title}\u201d?", "The saved copy is removed from this computer. This can't be undone.", "Delete", () =>
		{
			if ( !IsValid ) return;
			try { s.Entry.Delete(); } catch ( Exception ) { Log.Warning( "DarkRP Next could not delete a saved copy." ); }
			saved = null;
			renamedRevision++;
			StateHasChanged();
		} );
	}

	// ── Utilities ────────────────────────────────────────────────────────────

	internal const string UndoList = "undo", BuildingTools = "building";
	private bool wasOpen;

	// Utilities sub-menu: the undo list (default) and clean up plus building help.
	private static DrnTabs.Tab[] UtilityFilters() => new DrnTabs.Tab[]
	{
		new( UndoList, "Undo", "undo", Count: DrnSpawnUndo.Rows().Count ),
		new( BuildingTools, "My builds", "cleaning_services" ),
	};

	private List<DrnSpawnUndo.Row> VisibleUndo()
	{
		var search = query?.Trim();
		var rows = DrnSpawnUndo.Rows();
		return string.IsNullOrWhiteSpace( search ) ? rows.ToList()
			: rows.Where( r => r.Title.Contains( search, StringComparison.OrdinalIgnoreCase ) ).ToList();
	}

	private static string UndoHint()
	{
		string key = null;
		try { key = Input.GetButtonOrigin( "Undo" )?.Trim(); } catch { }
		return string.IsNullOrWhiteSpace( key ) ? "Newest first. Undo any one entry, or all of them."
			: $"Newest first. {key.ToUpperInvariant()} undoes the newest; undo any one entry here.";
	}

	// The host undoes only entries on the caller's own stack; Protection can still veto one.
	private void UndoOne( DrnSpawnUndo.Row row )
	{
		if ( row == null ) return;
		DrnSpawnUndo.Undo( row.Id );
		StateHasChanged();
	}

	private void UndoAll( Panel from )
	{
		var count = DrnSpawnUndo.Rows().Count;
		if ( count == 0 ) return;
		DrnConfirm.Open( from ?? this, "Undo everything in this list?", $"Removes {DrnFormat.Count( count, "entry", "entries" )} you spawned or built. This can't be undone.",
			"Undo all", () =>
			{
				if ( !IsValid ) return;
				DrnSpawnUndo.UndoAll();
				StateHasChanged();
			} );
	}

	private void CleanupMine( Panel from ) =>
		DrnConfirm.Open( from ?? this, "Clean up all your props?", "Removes every prop and build you own in the city. This can't be undone.", "Clean up", () =>
		{
			if ( !IsValid ) return;
			CleanupSystem.RpcCleanUpMine();
			StateHasChanged();
		} );

	// Lets go of the Q menu so a city menu page can take input. False when a city panel is already up.
	private static bool ReleaseForCity()
	{
		var scene = Game.ActiveScene;
		var host = scene.IsValid() && !scene.IsDestroyed ? scene.Get<SpawnMenuHost>() : null;
		if ( host is null || !SpawnMenuHost.IsOpen || CityOverlay.ActiveOverlay( scene ) != null || CityOverlay.ReportOpen( scene ) ) return false;
		// Only Sandbox's public input API: no inherited ToolsMenu calls.
		Input.ReleaseAction( "spawnmenu" );
		Input.ReleaseAction( "inspectmenu" );
		Input.ReleaseAction( "attack1" );
		Input.ReleaseAction( "attack2" );
		InputFocus.Clear();
		Popup.CloseAll();
		return true;
	}

	// Page numbers follow DrnBuild.Page (client only): 0 Guide, 2 Physics, 3 Tool shortcuts.
	private void OpenBuild( int page )
	{
		if ( !ReleaseForCity() ) return;
#if !SERVER
		DrnBuild.TryOpen( (DrnBuild.Page)page );
#endif
	}

	public override void Tick()
	{
		base.Tick();
		TickMaterialThumbs();
		// Each time Q opens on Utilities, ask the host for the undo history once; later spawns and undos push it.
		var open = SpawnMenuHost.IsOpen;
		if ( open && !wasOpen && section == "utilities" ) DrnSpawnUndo.Request();
		wasOpen = open;
		var scale = ScaleFromScreen;
		var rect = Box.Rect;
		if ( rect.Width <= 0 || !float.IsFinite( scale ) || scale <= 0 ) return;
		var isNarrow = rect.Width * scale < 1180;
		var isTight = rect.Width * scale < 860 || rect.Height * scale < 600;
		if ( isNarrow != narrow || isTight != tight )
		{
			narrow = isNarrow;
			tight = isTight;
			StateHasChanged();
		}
	}

	protected override int BuildHash() => HashCode.Combine( section, query, filter, HashCode.Combine( DrnSpawnShelf.Revision, pointed?.Ident ),
		DrnSpawnTools.Current, DrnTheme.Revision, HashCode.Combine( narrow, tight, builderMaterialPath, DrnSpawnTools.PolicyRevision,
			HashCode.Combine( saved?.Count ?? -1, renameId, renameText, renamedRevision,
				section is "props" or "entities" ? LimitsRevision() : 0 ), (DrnSpawnTools.Current as DuplicatorTool)?.CopiedJson?.Length ?? 0,
			(DrnSpawnTools.Current as DuplicatorTool)?.PreferredDupeId, HashCode.Combine( pickingMaterial, materialThumbsReady, shownLimit,
				// The undo list redraws on history changes, and every 5 s for its "how long ago" text.
				section == "utilities" ? HashCode.Combine( DrnSpawnUndo.Revision, (int)(RealTime.Now / 5f) ) : 0 ) ) );
}
