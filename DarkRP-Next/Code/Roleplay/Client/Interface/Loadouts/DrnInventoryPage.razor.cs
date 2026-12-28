using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// M menu · Inventory: equipment slots, item grid, item details and the three hotbars on one page.
// Every change is a request the host validates (equipment RPCs, DrnLoadout layout ops); this page only shows the answer.
public partial class DrnInventoryPage
{
	public enum Zone { Item, Weapon, Equip, Hotbar, Ground }

	/// <summary>One tile on the page: an inventory row, a carried weapon, an equipment slot or a hotbar cell.</summary>
	public sealed record Cell( Zone Zone, string Id, int Index = -1 );

	private const float GhostHalf = 46f; // half of $drn-item-box (92)

	// Tiles fill their cells (razor.scss), so the page sizes cells to the width it has instead of fixed tile sizes.
	// Item and equipment cells: as many columns of at least $drn-item-box as fit, stretched to fill the row exactly.
	// Hotbar cells: ten per bar sharing the row (flex). The measured cell width picks the tile's corner marks and glyph size.
	private const float TileMin = 92f;      // $drn-item-box
	private const float GridGap = 10f;      // $drn-inline-gap, .drn-item-grid
	private const float CompactBelow = 80f; // under this a cell uses Theme's Compact glyph and marks
	private const float MiniBelow = 54f;    // $drn-item-box-compact; under this, Mini
	private const float TileRoomy = 116f;   // item tiles when the page is large, so the items use its height too
	private const float RoomyWidth = 1400f; // page size from which they fit: 16:9 at 100% and wider
	private const float RoomyHeight = 1000f;
	private const float WideWidth = 2300f;  // 32:9: hotbars and items side by side
	private const float BigBarCell = 136f;  // hotbar cells from here take the large glyph
	private float tileSize = TileMin;
	private float hotbarCell = TileMin;
	private float equipCell = TileMin;
	private Panel equipZone = null;

	private string query = "", category = "";
	private DrnInventorySort sort;
	private double queryDue, retryAt;
	private int queuedOffset = -1, failedGeneration = -1;
	private bool itemsRequested;
	private int inventorySession;

	// Equipment mirror (GameManager.ReadEquipment / EquipmentReply).
	private long equipRevision = -1;
	private IReadOnlyList<DrnEquipmentSlotView> slots = Array.Empty<DrnEquipmentSlotView>();
	private Guid equipPending;
	private double equipDeadline;
	private bool equipStarted;
	private string equipNotice = "";
	private DrnDragCell groundCell = null;
	private DrnLayout blockedLayout;

	private Cell selected;
	// The selection whose detail view was left with Back (small screens).
	private Cell viewDismissed;
	private string confirmClear = ""; // "", "bar" (Clear bar N) or "all" (Reset all): which destructive hotbar action waits for its confirm

	// Drag state.
	private Cell dragging;
	private Cell hover;
	private DrnItemVisual dragLook;
	private Sandbox.Texture dragTexture;
	private Panel ghostLayer = null;
	private Panel ghost = null;
	private Panel itemsZone = null;
	private Panel hotbarZone = null;
	// Editor checks drive drags through sbox-cli with no real mouse: a script sets this screen point. Null in play.
	private Vector2? pointerOverride = null;
	private Vector2 Pointer => pointerOverride ?? Mouse.Position;

	public DrnInventoryPage()
	{
		AddClass( "drn-shell-page" );
		DrnInventoryBrowser.BindSession();
		inventorySession = DrnInventoryBrowser.Session;
		query = DrnInventoryBrowser.Query;
		category = DrnInventoryBrowser.Category;
		if ( category == DrnInventoryFilters.Equippable || category.StartsWith( DrnInventoryFilters.SlotPrefix ) ) category = "";
		sort = DrnInventoryBrowser.Sort;
	}

	// Clear the page's own mirrors as well as the shared rows. An already mounted page must
	// request the new owner's inventory even if both sessions used the default filter.
	private bool SyncSession()
	{
		var ready = DrnInventoryBrowser.BindSession();
		if ( inventorySession == DrnInventoryBrowser.Session ) return ready;
		inventorySession = DrnInventoryBrowser.Session;
		itemsRequested = equipStarted = swapEnds = false;
		blockedLayout = null;
		query = category = confirmClear = equipNotice = "";
		sort = default;
		queuedOffset = failedGeneration = -1;
		queryDue = retryAt = equipDeadline = capacityDeadline = nextCapacityRequest = consumeDeadline = 0;
		selected = dragging = hover = null;
		carry = pendingFirst = pendingLast = -1;
		equipRevision = -1;
		slots = Array.Empty<DrnEquipmentSlotView>();
		equipPending = consumePending = capacityRequest = Guid.Empty;
		capacityGeneration = capacityUsed = capacityLimit = -1;
		return ready;
	}

	private bool Allowed() => this.IsValid() && !IsDeleting && IsVisible && (CanAct?.Invoke() ?? true)
		&& DrnInventoryBrowser.BindSession() && inventorySession == DrnInventoryBrowser.Session;

	public override void Tick()
	{
		base.Tick();
		DrnInventoryBrowser.Tick();
		if ( !SyncSession() ) return;
		if ( !Allowed() ) { if ( dragging != null ) EndDrag( false ); return; }

		if ( !equipStarted ) { equipStarted = true; SubscribeEquipment(); ReadEquipment(); }
		if ( equipPending != Guid.Empty && RealTime.NowDouble >= equipDeadline )
		{
			equipPending = Guid.Empty;
			EquipmentFailed( DrnNotifyKind.Error, "The server didn't answer · Reload" );
		}

		if ( !DrnInventoryBrowser.Busy )
		{
			// The host reports categories across the entire inventory, even for filtered pages.
			if ( DrnInventoryBrowser.Available && DrnInventoryBrowser.Category == category
				&& DrnItemCategories.All.Contains( category ) && !DrnInventoryBrowser.Categories.Contains( category ) )
			{
				category = "";
				if ( queuedOffset > 0 ) queuedOffset = 0;
				selected = null;
			}
			var foreign = DrnInventoryBrowser.Available &&
				(DrnInventoryBrowser.Category != category || DrnInventoryBrowser.Sort != sort);
			if ( queuedOffset >= 0 )
			{
				if ( RealTime.NowDouble >= retryAt ) RequestItems( queuedOffset );
			}
			else if ( queryDue > 0 )
			{
				if ( RealTime.NowDouble >= queryDue )
				{
					queryDue = 0;
					if ( !itemsRequested || foreign || SearchChanged() ) RequestItems( 0 );
				}
			}
			else if ( failedGeneration != DrnInventoryBrowser.Generation )
			{
				if ( !itemsRequested || foreign ) RequestItems( 0 );
				else if ( DrnInventoryBrowser.Available && DrnInventoryBrowser.Offset > 0
					&& DrnInventoryBrowser.Offset >= DrnInventoryBrowser.Total && DrnInventoryBrowser.Rows.Count == 0 )
				{
					var size = DrnInventoryBrowser.PageSize;
					RequestItems( Math.Max( 0, DrnInventoryBrowser.Total - 1 ) / size * size );
				}
			}
		}

		FitTiles();
		KeyboardEdit();
		DrnItemDrops.Expire();
		TickCapacity();
		if ( dragging != null ) MoveGhost();
	}

	// ---------- Keyboard editing ----------
	// The same rebindable hotbar keys as the HUD's quick management (DrnControls, Settings · Controls · Hotbars):
	// cursor left/right walk the selected cell through all three bars, clear empties it (Settings 85a1832), swap starts or cancels carrying the selected
	// shortcut, and pick puts it down on the cell under the cursor (move into an empty cell, swap with a full one).
	private int carry = -1;

	// Slot indices and destructive confirmations belong to the displayed layout.
	private DrnLayout editorLayout;

	// The cell the keys last moved or cleared: that edit's own new layout keeps the cursor there.
	private int keptCursor = -1;

	private void SyncHotbarEditor()
	{
		var current = DrnLoadout.Ready ? DrnLoadout.Layout : null;
		if ( current != null && ReferenceEquals( current, editorLayout ) ) return;
		editorLayout = current;
		carry = -1;
		confirmClear = "";
		if ( selected?.Zone == Zone.Hotbar && selected.Index != keptCursor ) selected = null;
		if ( current != null ) keptCursor = -1;
	}

	private void ResetHotbars( DrnLayout shown, string scope, bool confirm )
	{
		if ( !Allowed() || !DrnLoadout.Ready || !ReferenceEquals( shown, DrnLoadout.Layout ) ) return;
		if ( !confirm )
		{
			confirmClear = scope;
			return;
		}
		if ( confirmClear != scope ) return;
		confirmClear = "";
		if ( scope == "bar" ) SendLayout( "reset", shown.Active );
		else if ( scope == "all" ) SendLayout( "reset-all", 0 );
	}

	// Polled: keys reach Input only while no control on the page has focus.
	private void KeyboardEdit() => EditHotbar( DrnControls.Pressed( DrnControl.HotbarCursorLeft ), DrnControls.Pressed( DrnControl.HotbarCursorRight ),
		DrnControls.Pressed( DrnControl.HotbarBarUp ), DrnControls.Pressed( DrnControl.HotbarBarDown ), DrnControls.Pressed( DrnControl.HotbarClear ) );

	// A clicked cell keeps focus, and a focused control gets the keys instead of Input. While a hotbar cell is selected
	// the hotbar keys are taken here, before the menu turns the arrows into focus moves.
	public override void OnButtonTyped( ButtonEvent e )
	{
		if ( selected?.Zone == Zone.Hotbar && !e.HasCtrl && InputFocus.Current is not TextEntry && !DrnKeyCapture.HoldsKeys
			&& EditHotbar( Typed( DrnControl.HotbarCursorLeft, e ), Typed( DrnControl.HotbarCursorRight, e ),
				Typed( DrnControl.HotbarBarUp, e ), Typed( DrnControl.HotbarBarDown, e ), Typed( DrnControl.HotbarClear, e ) ) )
		{
			e.StopPropagation = true;
			return;
		}
		base.OnButtonTyped( e );
	}

	private static bool Typed( DrnControl control, ButtonEvent e )
	{
		if ( DrnControls.State( control ) != DrnControlState.Ready ) return false;
		var chord = DrnControls.Binding( control );
		// A typed key names arrows and Delete differently from the bindings ("left" or "leftarrow" for LEFTARROW).
		var key = (e.Button ?? "").ToUpperInvariant() switch
		{
			"LEFT" => "LEFTARROW", "RIGHT" => "RIGHTARROW", "UP" => "UPARROW", "DOWN" => "DOWNARROW", "DELETE" => "DEL",
			"PAGEUP" => "PGUP", "PAGEDOWN" => "PGDN", "INSERT" => "INS", var other => other,
		};
		return chord.Alt == e.HasAlt && string.Equals( chord.Key, key, StringComparison.OrdinalIgnoreCase );
	}

	/// <summary>True when one of the hotbar keys was among them and the bars could take it.</summary>
	private bool EditHotbar( bool left, bool right, bool swap, bool pick, bool clear )
	{
		SyncHotbarEditor();
		if ( editorLayout == null || dragging != null ) return false;
		if ( !left && !right && !swap && !pick && !clear ) return false;
		var total = DrnLayout.Bars * DrnLayout.Width;
		var at = selected?.Zone == Zone.Hotbar ? selected.Index : -1;
		if ( at < 0 )
		{
			// Nothing on the bars selected yet: the first cursor key lands on the active bar's first cell.
			if ( left || right ) selected = new Cell( Zone.Hotbar, null, DrnLoadout.Layout.Active * DrnLayout.Width );
		}
		else if ( left || right ) selected = new Cell( Zone.Hotbar, null, (at + (left ? total - 1 : 1)) % total );
		else if ( swap ) carry = carry >= 0 ? -1 : DrnLoadout.Layout[at] != "" ? at : -1;
		else if ( clear )
		{
			// Clears the shortcut under the cursor (never the item itself); a carried shortcut is let go first.
			carry = -1;
			if ( DrnLoadout.Layout[at] != "" ) { keptCursor = at; SendLayout( "clear", at ); }
		}
		else if ( pick && carry >= 0 )
		{
			if ( carry != at ) { keptCursor = at; SendLayout( "swap", carry, at ); }
			carry = -1;
		}
		confirmClear = "";
		StateHasChanged();
		return true;
	}

	/// <summary>One caption line under the bars while a hotbar cell is selected: the player's own keys, or "" when they are off.</summary>
	// The bag limit only matters once it is getting full: below three quarters the line is just the count.
	private string ItemsLine( int items, int weapons ) => Reached( 75 )
		? ItemsSubtitle( items, weapons ) : ItemCount( items, weapons );

	private string KeyHint()
	{
		var move = string.Join( " or ", new[] { DrnControls.Label( DrnControl.HotbarCursorLeft ), DrnControls.Label( DrnControl.HotbarCursorRight ) }.Where( k => k.Length > 0 ) );
		var swap = DrnControls.Label( DrnControl.HotbarBarUp );
		var pick = DrnControls.Label( DrnControl.HotbarBarDown );
		var parts = new List<string>();
		if ( move.Length > 0 ) parts.Add( $"{move} to move" );
		if ( carry >= 0 ) { if ( pick.Length > 0 ) parts.Add( $"{pick} to put it here" ); if ( swap.Length > 0 ) parts.Add( $"{swap} to cancel" ); }
		else if ( swap.Length > 0 ) parts.Add( $"{swap} to pick up" );
		if ( carry < 0 && DrnControls.Label( DrnControl.HotbarClear ) is { Length: > 0 } clear ) parts.Add( $"{clear} to clear" );
		return parts.Count == 0 ? "" : $"Keyboard: {string.Join( ", ", parts )}";
	}

	/// <summary>Drop look while a shortcut is carried by keys: the cell under the cursor is where it would land.</summary>
	private DrnItemTile.Drop HotbarDrop( Cell cell ) =>
		carry >= 0 && cell.Index != carry && IsSelected( cell ) ? DrnItemTile.Drop.Valid : DropFor( cell );

	// ---------- Hotbar cell states (UI-Plan §14) ----------
	// Pending: a layout change touching this cell waits for the host. Restricted: the item is not allowed here.
	// Unavailable / out of stock: the host's stock view says it can't be used now. Each also explains itself in the tooltip.
	private int pendingFirst = -1, pendingLast = -1;

	private bool CellPending( int index ) => DrnLoadout.Busy && index >= pendingFirst && index <= pendingLast;

	private void MarkPending( string op, int a, int b )
	{
		(pendingFirst, pendingLast) = op switch
		{
			"assign" or "clear" => (a, a),
			"swap" => (Math.Min( a, b ), Math.Max( a, b )),
			"reset" => (a * DrnLayout.Width, a * DrnLayout.Width + DrnLayout.Width - 1),
			"reset-all" => (0, DrnLayout.Bars * DrnLayout.Width - 1),
			_ => (-1, -1),
		};
		// A swap marks only its two ends.
		swapEnds = op == "swap";
	}

	private bool swapEnds;

	private bool IsPending( int index ) => ForcedSlot( index ) == "pending"
		|| CellPending( index ) && (!swapEnds || index == pendingFirst || index == pendingLast);

	private static bool Restricted( string key ) =>
		key.StartsWith( "i:", StringComparison.Ordinal ) && DrnInventoryBrowser.Find( key[2..] ) is { } row && (row.Flags & DrnItemFlags.Restricted) != 0;

	// Availability can change independently of the saved layout or the filtered inventory.
	private static int GearHash()
	{
		var hash = 0;
		var layout = DrnLoadout.Layout;
		if ( !DrnLoadout.Ready ) return hash;
		for ( var i = 0; i < DrnLayout.Size; i++ )
			if ( layout[i].StartsWith( "g:", StringComparison.Ordinal ) )
				hash = HashCode.Combine( hash, i, DrnLoadout.Availability( i ) );
		return hash;
	}

	private static bool OutOfStock( int index, string key ) =>
		ForcedSlot( index ) == "warning" || DrnLoadout.Stock( index ) is { } stock && (stock.Count == 0 || !stock.Usable);

	private static DrnItemTile.State HotbarStatus( int index, string key, char gear ) =>
		key == "" ? DrnItemTile.State.None
		: gear == 'r' || Restricted( key ) || ForcedSlot( index ) == "blocked" ? DrnItemTile.State.Blocked
		: gear == '-' || OutOfStock( index, key ) ? DrnItemTile.State.Warning
		: DrnItemTile.State.None;

	private string HotbarTooltip( int index, string key, char gear )
	{
		var text = SlotTooltip( index, key );
		if ( key == "" ) return text;
		if ( IsPending( index ) ) return text + " · Saving…";
		if ( carry == index ) return text + " · Moving: pick a cell";
		if ( gear == 'r' || Restricted( key ) || ForcedSlot( index ) == "blocked" ) return text + " · Restricted here";
		if ( gear == 'e' ) return text + " · Equipped";
		if ( gear == '-' ) return text + " · Shortcut unavailable";
		if ( gear == '?' ) return text + " · ?";
		if ( !OutOfStock( index, key ) ) return text;
		return DrnLoadout.Stock( index ) is { Hint: { Length: > 0 } hint } ? text + " · " + hint : text + " · None left";
	}

	// A state the editor dev session forces on a hotbar cell for screen checks (rp_dev_hotbar_state), else null.
	private static string ForcedSlot( int index )
	{
		string state = null;
#if !SERVER
		DevSlotState( index, ref state );
#endif
		return state;
	}

#if !SERVER
	static partial void DevSlotState( int index, ref string state );
#endif

	private void FitTiles()
	{
		// The page's own box, never the item zone's: a scrollbar narrows the zone, which would flip the sizes back and forth.
		var pageWidth = Box.Rect.Width * ScaleFromScreen;
		var roomy = pageWidth >= RoomyWidth && Box.Rect.Height * ScaleFromScreen >= RoomyHeight;
		SetClass( "inv-roomy", roomy );
		SetClass( "inv-wide", pageWidth >= WideWidth );
		SetClass( "inv-big-bars", hotbarCell >= BigBarCell );
		if ( itemsZone.IsValid() && itemsZone.Box.Rect.Width > 0 )
		{
			var width = itemsZone.Box.Rect.Width * ScaleFromScreen;
			var columns = Math.Max( 1, (int)((width + GridGap) / ((roomy ? TileRoomy : TileMin) + GridGap)) );
			// Each tile snaps to whole screen pixels, so leave a little per column: the last one never wraps and leaves a blank strip.
			var size = MathF.Floor( (width - (columns - 1) * GridGap) / columns ) - 2f;
			if ( MathF.Abs( size - tileSize ) >= 1f ) tileSize = size;
		}
		hotbarCell = CellWidth( hotbarZone, hotbarCell );
		equipCell = CellWidth( equipZone, equipCell );
	}

	private float CellWidth( Panel zone, float last )
	{
		var cell = zone.IsValid() ? zone.Descendants.OfType<DrnDragCell>().FirstOrDefault() : null;
		if ( cell == null || cell.Box.Rect.Width <= 0 ) return last;
		return MathF.Round( cell.Box.Rect.Width * ScaleFromScreen );
	}

	private static int SizeClass( float cell ) => cell < MiniBelow ? 2 : cell < CompactBelow ? 1 : 0;

	public override void OnDeleted()
	{
		base.OnDeleted();
		UnsubscribeEquipment();
		UnsubscribeCapacity();
	}

	// ---------- Inventory ----------

	private IReadOnlyList<DrnTabs.Tab> CategoryTabs()
	{
		var present = DrnInventoryBrowser.Categories;
		var list = new List<DrnTabs.Tab> { new( "", "All", DrnInventoryBrowser.CategoryIcon( "" ) ),
			new( DrnInventoryFilters.Favorites, DrnInventoryBrowser.CategoryLabel( DrnInventoryFilters.Favorites ), DrnInventoryBrowser.CategoryIcon( DrnInventoryFilters.Favorites ) ) };
		foreach ( var id in DrnItemCategories.All )
			if ( present.Contains( id ) )
				list.Add( new( id, DrnInventoryBrowser.CategoryLabel( id ), DrnInventoryBrowser.CategoryIcon( id ) ) );
		return list;
	}

	// Match the browser's wire query, including while a paced read is still queued.
	private bool SearchChanged()
	{
		var term = query.Trim();
		if ( term.Length > 64 ) term = term[..64];
		return term != DrnInventoryBrowser.Query;
	}

	private void RequestItems( int offset )
	{
		// A new search always starts on page one, even when Reload or the pager beats debounce.
		if ( SearchChanged() ) offset = 0;
		queryDue = 0;
		itemsRequested = true;
		var generation = DrnInventoryBrowser.Generation;
		var sent = DrnInventoryBrowser.Read( offset, query, category, sort );
		if ( !sent && generation == DrnInventoryBrowser.Generation )
		{
			// Busy or inside the browser's 150 ms window. Keep only the latest intent.
			queuedOffset = offset;
			retryAt = RealTime.NowDouble + 0.16;
			return;
		}
		queuedOffset = -1;
		failedGeneration = sent ? -1 : DrnInventoryBrowser.Generation;
	}

	private void SetCategory( string id )
	{
		if ( !Allowed() || DrnInventoryBrowser.Busy || category == (id ?? "") ) return;
		category = id ?? "";
		selected = null;
		RequestItems( 0 );
	}

	private void EditSearch( string value )
	{
		if ( !Allowed() ) return;
		query = value ?? "";
		queuedOffset = -1;
		queryDue = RealTime.NowDouble + 0.4;
	}

	private void CycleSort()
	{
		if ( !Allowed() || DrnInventoryBrowser.Busy ) return;
		sort = sort switch
		{
			DrnInventorySort.Name => DrnInventorySort.QuantityDescending,
			DrnInventorySort.QuantityDescending => DrnInventorySort.Category,
			_ => DrnInventorySort.Name,
		};
		RequestItems( 0 );
	}

	private static string SortLabel( DrnInventorySort value ) => value switch
	{
		DrnInventorySort.QuantityDescending => "Most held",
		DrnInventorySort.Category => "Category",
		_ => "Name",
	};

	private void GoToPage( int offset )
	{
		if ( !Allowed() || !DrnInventoryBrowser.Available ) return;
		RequestItems( Math.Max( 0, offset ) );
	}

	private void Reload()
	{
		if ( !Allowed() ) return;
		equipNotice = "";
		RequestItems( DrnInventoryBrowser.Offset );
		ReadEquipment();
		DrnLoadout.QueueRefresh();
	}

	private DrnPage.Status PageState => DrnInventoryBrowser.Available ? DrnPage.Status.Ready
		: DrnInventoryBrowser.Busy || !itemsRequested ? DrnPage.Status.Loading : DrnPage.Status.Error;

	private static string ItemName( DrnInventoryRow row ) =>
		row == null ? "" : string.IsNullOrWhiteSpace( row.Name ) ? DrnItemPresentation.Name( row.Id ) : row.Name;

	private static string ProductName( string product, string hostName ) =>
		!string.IsNullOrWhiteSpace( hostName ) ? hostName : DrnInventoryBrowser.Find( product ) is { } row ? ItemName( row ) : DrnItemPresentation.Name( product );

	/// <summary>Hotbar key for an item: a weapon item is "w:prefab", equippable gear "g:", anything else "i:". Null when it can't go on a hotbar.</summary>
	private static string ShortcutKey( DrnInventoryRow row )
	{
		if ( row == null ) return null;
		// A weapon item is carried: its weapon goes on a hotbar as the ordinary "w:<prefab>" key.
		if ( !string.IsNullOrWhiteSpace( row.Weapon ) ) return DrnLayout.ReferenceValid( "w:" + row.Weapon ) ? "w:" + row.Weapon : null;
		if ( (row.Actions & global::DarkRPNext.DrnItemActions.Hotbar) == 0 ) return null;
		return ((row.Actions & global::DarkRPNext.DrnItemActions.Equip) != 0 ? "g:" : "i:") + row.Id;
	}

	// The hotbar key (one digit, 1–9 or 0) a shortcut sits on: the active bar first, else the first bar that has it; null when on no bar.
	private static string HotbarMark( string key )
	{
		if ( key == null ) return null;
		var layout = DrnLoadout.Layout;
		for ( var step = 0; step < DrnLayout.Bars; step++ )
		{
			var bar = (layout.Active + step) % DrnLayout.Bars;
			for ( var col = 0; col < DrnLayout.Width; col++ )
				if ( layout[bar * DrnLayout.Width + col] == key ) return ((col + 1) % DrnLayout.Width).ToString();
		}
		return null;
	}

	// One corner mark for a grid row: can't use it here, then locked against discard, then equipped.
	private static DrnItemTile.State RowStatus( DrnInventoryRow row ) =>
		(row.Flags & DrnItemFlags.Restricted) != 0 ? DrnItemTile.State.Blocked
		: (row.Flags & (DrnItemFlags.Protected | DrnItemFlags.ServerProtected)) != 0 ? DrnItemTile.State.Locked
		: row.Equipped > 0 ? DrnItemTile.State.Equipped
		: DrnItemTile.State.None;

	// Equipment slot mark: not allowed for this job, or nearly worn out (under a quarter).
	private static DrnItemTile.State SlotStatus( DrnEquipmentSlotView view ) =>
		view.Instance == Guid.Empty ? DrnItemTile.State.None
		: view.Restricted ? DrnItemTile.State.Blocked
		: view.MaxCondition > 0 && view.Condition * 4 < view.MaxCondition ? DrnItemTile.State.Warning
		: DrnItemTile.State.None;

	// Carried weapons are not inventory rows; they show first under All and Weapons so they can go on a hotbar.
	private IEnumerable<BaseCombatWeapon> CarriedWeapons()
	{
		if ( category != "" && category != DrnItemCategories.Weapons ) yield break;
		var bag = DrnLoadout.Inventory;
		if ( !bag.IsValid() ) yield break;
		var term = DrnInventoryBrowser.Query;
		foreach ( var weapon in bag.Weapons )
		{
			if ( !weapon.IsValid() || weapon.GameObject.IsDestroyed || !ReferenceEquals( weapon.Inventory, bag ) ) continue;
			var key = DrnShortcuts.Weapon( weapon );
			if ( key == "" ) continue;
			// A weapon its item row already shows (row.Weapon) appears once, as that row.
			if ( DrnInventoryBrowser.Rows.Any( r => !string.IsNullOrWhiteSpace( r.Weapon ) && string.Equals( "w:" + r.Weapon, key, StringComparison.OrdinalIgnoreCase ) ) ) continue;
			if ( term.Length > 0 && !DrnLoadout.Label( key ).Contains( term, StringComparison.OrdinalIgnoreCase ) ) continue;
			yield return weapon;
		}
	}

	// ---------- Equipment ----------

	// Equipment is gear only (Armor, plus Special and Job when the host reports them): weapons live on the hotbars.
	// Older hosts may still report the retired weapon slots; the page never shows or targets them.
	private static bool WeaponSlot( string slot ) => slot is "primary" or "secondary" or "melee";

	private IEnumerable<DrnEquipmentSlotView> VisibleSlots => slots.Where( s => s.Visible && !WeaponSlot( s.Slot ) );

	private DrnEquipmentSlotView SlotView( string slot ) => slots.FirstOrDefault( s => s.Slot == slot );

	internal static string SlotLabel( string slot ) => DrnItemLook.SlotName( slot );

	private void ReadEquipment()
	{
		if ( !Allowed() || equipPending != Guid.Empty ) return;
		var request = Guid.NewGuid();
		WaitEquipment( request );
		if ( !GameManager.ReadEquipment( request ) ) EquipmentUnsent( request );
	}

	private void Equip( string slot, string product )
	{
		if ( !Allowed() || equipPending != Guid.Empty || equipRevision < 0 ) return;
		var request = Guid.NewGuid();
		WaitEquipment( request );
		if ( !GameManager.RequestEquip( request, equipRevision, slot, product, Guid.Empty ) ) EquipmentUnsent( request );
	}

	private void Unequip( string slot )
	{
		if ( !Allowed() || equipPending != Guid.Empty || equipRevision < 0 ) return;
		var request = Guid.NewGuid();
		WaitEquipment( request );
		if ( !GameManager.RequestUnequip( request, equipRevision, slot ) ) EquipmentUnsent( request );
	}

	// Wait first: a local host (the editor dev session) replies inside the call.
	private void WaitEquipment( Guid request )
	{
		equipPending = request;
		equipDeadline = RealTime.NowDouble + 6;
		equipNotice = "";
	}

	private void EquipmentUnsent( Guid request )
	{
		if ( equipPending == request ) equipPending = Guid.Empty;
		EquipmentFailed( DrnNotifyKind.Warning, "Equipment unavailable · Try again" );
	}

	// With no equipment to show, the reason is the card's error state; otherwise it is the result of an action.
	private void EquipmentFailed( DrnNotifyKind kind, string text )
	{
		if ( equipRevision < 0 ) equipNotice = text;
		else DrnNotify.Show( kind, text, key: "equipment" );
	}

	private void ReceiveEquipment( Guid request, long revision, IReadOnlyList<DrnEquipmentSlotView> nextSlots,
		IReadOnlyList<DrnTrackedUnitView> stored, string result )
	{
		if ( !this.IsValid() || IsDeleting ) return;
		if ( !SyncSession() ) return;
		// Guid.Empty is a host push after spawn, death, job or inventory change.
		if ( request != Guid.Empty && request != equipPending ) return;
		var answered = request != Guid.Empty;
		if ( answered ) equipPending = Guid.Empty;
		equipRevision = revision;
		slots = revision < 0 ? Array.Empty<DrnEquipmentSlotView>() : nextSlots ?? Array.Empty<DrnEquipmentSlotView>();
		result ??= "";
		var ok = revision >= 0 && result is "" or "Equipped" or "Unequipped";
		if ( answered ) equipNotice = "";
		if ( answered && !ok ) EquipmentFailed( DrnNotifyKind.Warning, result.Length > 0 ? result : "Equipment unavailable · Reload" );
		// Equipped counts changed: refresh the grid.
		if ( answered && ok && result.Length > 0 ) DrnInventoryBrowser.Reload();
		StateHasChanged();
	}

	// ---------- Hotbars ----------

	private void SendLayout( string op, int a, int b = 0, string id = "" )
	{
		if ( !Allowed() ) return;
		if ( !DrnLoadout.Ready )
		{
			HotbarFailed( DrnNotifyKind.Warning, DrnLoadout.Busy ? "Saving · Try again in a moment" : "Hotbars unavailable · Reload" );
			return;
		}
		// A decoded reply replaces the layout even when its keys did not change.
		if ( ReferenceEquals( blockedLayout, DrnLoadout.Layout ) ) return;
		blockedLayout = null;
		MarkPending( op, a, b );
		var session = inventorySession;
		var owner = DrnLoadout.Inventory;
		if ( !DrnLoadout.Send( op, a, b, id, result => Answered( session, owner ) ) )
			HotbarFailed( DrnNotifyKind.Warning, DrnLoadout.Presentation.Text is { Length: > 0 } text ? text : "Hotbars unavailable · Reload" );
	}

	private static void HotbarFailed( DrnNotifyKind kind, string text ) => DrnNotify.Show( kind, text, key: "hotbar" );

	private void Answered( int session, PlayerInventory owner )
	{
		if ( !this.IsValid() || IsDeleting || !SyncSession() || session != inventorySession
			|| !ReferenceEquals( owner, DrnLoadout.Inventory ) ) return;
		var feedback = DrnLoadout.Presentation;
		if ( feedback.Kind is not (DrnLoadout.FeedbackKind.Confirmed or DrnLoadout.FeedbackKind.Current) && feedback.Text is { Length: > 0 } )
			HotbarFailed( feedback.Kind == DrnLoadout.FeedbackKind.Unconfirmed ? DrnNotifyKind.Error : DrnNotifyKind.Warning, feedback.Text );
		// A conflict or an unconfirmed save: read the layout again before the next edit.
		if ( feedback.Kind is DrnLoadout.FeedbackKind.Conflict or DrnLoadout.FeedbackKind.Unconfirmed )
		{
			blockedLayout = DrnLoadout.Layout;
			DrnLoadout.QueueRefresh();
		}
		StateHasChanged();
	}

	private static DrnItemVisual SlotLook( string key, out Sandbox.Texture texture )
	{
		var look = DrnItemLook.Shortcut( key );
		texture = key.StartsWith( "w:", StringComparison.Ordinal ) ? DrnItemLook.WeaponTexture( look, DrnShortcuts.Owned( DrnLoadout.Inventory, key )?.DisplayIcon ) : null;
		return look;
	}

	private static string SlotTooltip( int slot, string key ) =>
		$"Bar {slot / DrnLayout.Width + 1} · Key {(slot + 1) % DrnLayout.Width} · {(key == "" ? "Empty" : KeyName( key ))}";

	/// <summary>Item keys use the server's display name when the row is loaded; weapons and tools keep the loadout label.</summary>
	private static string KeyName( string key ) =>
		key.Length > 2 && (key[0] == 'i' || key[0] == 'g') && DrnInventoryBrowser.Find( key[2..] ) is { } row ? ItemName( row ) : DrnLoadout.Label( key );

	// ---------- Selection and clicks ----------

	private void Select( Cell cell )
	{
		if ( !Allowed() ) return;
		confirmClear = "";
		carry = -1;
		// Click-to-assign: an item or weapon chosen, then a hotbar cell.
		if ( cell.Zone == Zone.Hotbar && selected != null && selected.Zone != Zone.Hotbar )
		{
			if ( KeyOf( selected ) is { } key ) { SendLayout( "assign", cell.Index, 0, key ); selected = null; return; }
		}
		// Hotbar cell then another hotbar cell: move or swap.
		if ( cell.Zone == Zone.Hotbar && selected?.Zone == Zone.Hotbar && selected.Index != cell.Index )
		{
			if ( DrnLoadout.Layout[selected.Index] != "" ) { SendLayout( "swap", selected.Index, cell.Index ); selected = null; return; }
		}
		// The same tile again after Back reopens its detail view; it does not clear the selection.
		if ( selected == cell && viewDismissed == cell ) viewDismissed = null;
		else selected = selected == cell ? null : cell;
	}

	private bool IsSelected( Cell cell ) => selected == cell;

	/// <summary>The hotbar key a cell would put on a bar, or null.</summary>
	private static string KeyOf( Cell cell ) => cell?.Zone switch
	{
		Zone.Item => ShortcutKey( DrnInventoryBrowser.Find( cell.Id ) ),
		Zone.Weapon => cell.Id,
		Zone.Equip => null,
		Zone.Hotbar => DrnLoadout.Layout[cell.Index] is { Length: > 0 } key ? key : null,
		_ => null,
	};

	// ---------- Drag and drop ----------

	private void BeginDrag( DrnDragCell from )
	{
		if ( !Allowed() || from?.Target == null ) return;
		var cell = from.Target;
		dragTexture = null;
		switch ( cell.Zone )
		{
			case Zone.Item:
				var row = DrnInventoryBrowser.Find( cell.Id );
				if ( row == null ) return;
				dragLook = DrnItemLook.Row( row );
				break;
			case Zone.Weapon:
				dragLook = SlotLook( cell.Id, out dragTexture );
				break;
			case Zone.Equip:
				var view = SlotView( cell.Id );
				if ( view == null || view.Instance == Guid.Empty ) return;
				dragLook = DrnItemLook.Product( view.Product );
				break;
			case Zone.Hotbar:
				var key = DrnLoadout.Layout[cell.Index];
				if ( key == "" ) return;
				dragLook = SlotLook( key, out dragTexture );
				break;
		}
		dragging = cell;
		hover = null;
		confirmClear = "";
		MoveGhost();
		StateHasChanged();
	}

	private void DragMoved( DrnDragCell from )
	{
		if ( dragging == null ) return;
		MoveGhost();
	}

	private void DragEnded( DrnDragCell from )
	{
		if ( dragging == null ) return;
		EndDrag( Allowed() );
	}

	private void MoveGhost()
	{
		var mouse = Pointer;
		var target = CellAt( mouse );
		if ( target != hover ) { hover = target; StateHasChanged(); }
		// Hovering the drop zone (bottom of the page) must not scroll the page under it.
		if ( hover?.Zone != Zone.Ground ) EdgeScroll( mouse );
		if ( !ghost.IsValid() || !ghostLayer.IsValid() ) return;
		var origin = ghostLayer.Box.Rect;
		ghost.Style.Left = Length.Pixels( (mouse.x - origin.Left) * ScaleFromScreen - GhostHalf );
		ghost.Style.Top = Length.Pixels( (mouse.y - origin.Top) * ScaleFromScreen - GhostHalf );
	}

	private const float EdgeBand = 48f; // layout units at the page body's top and bottom that scroll during a drag
	private RealTimeSince sinceEdgeScroll = 0;

	/// <summary>While dragging near the top or bottom of the scrolling page body, scroll it one notch at a time so every target can be reached.</summary>
	private void EdgeScroll( Vector2 mouse )
	{
		if ( sinceEdgeScroll < 0.08f ) return;
		var body = Descendants.FirstOrDefault( d => d.HasClass( "drn-page-body" ) );
		if ( !body.IsValid() ) return;
		var rect = body.Box.Rect;
		if ( mouse.x < rect.Left || mouse.x > rect.Right ) return;
		var band = EdgeBand * ScaleToScreen;
		var direction = mouse.y < rect.Top + band ? -1f : mouse.y > rect.Bottom - band ? 1f : 0f;
		if ( direction == 0f ) return;
		// A wheel event repaints the scroller; setting ScrollOffset alone does not.
		body.OnMouseWheel( new Vector2( 0, direction ) );
		sinceEdgeScroll = 0;
	}

	private Cell CellAt( Vector2 mouse )
	{
		// The drop zone floats over the page: it wins over the tiles under it.
		if ( groundCell.IsValid() && groundCell.IsVisible && groundCell.Target != null && groundCell.Box.Rect.IsInside( mouse ) ) return groundCell.Target;
		foreach ( var cell in Descendants.OfType<DrnDragCell>() )
		{
			if ( cell.Target == null || !cell.IsVisible ) continue;
			if ( cell.Box.Rect.IsInside( mouse ) ) return cell.Target;
		}
		return null;
	}

	private static bool Inside( Panel zone, Vector2 mouse ) => zone.IsValid() && zone.Box.Rect.IsInside( mouse );

	/// <summary>Target state for a tile while a drag is on: every cell that would take the item highlights, every one that would refuse it dims.</summary>
	private DrnItemTile.Drop DropFor( Cell cell )
	{
		if ( dragging == null || cell == dragging ) return DrnItemTile.Drop.None;
		return Accepts( dragging, cell ) switch
		{
			true => DrnItemTile.Drop.Valid,
			false => DrnItemTile.Drop.Invalid,
			null => DrnItemTile.Drop.None,
		};
	}

	/// <summary>True: the drop does something; false: a target that refuses this source; null: not a target for it.</summary>
	private bool? Accepts( Cell source, Cell target )
	{
		switch ( target.Zone )
		{
			case Zone.Equip:
				if ( source.Zone != Zone.Item ) return false;
				var row = DrnInventoryBrowser.Find( source.Id );
				return row != null && row.Slot == target.Id && !WeaponSlot( row.Slot ) && (row.Actions & global::DarkRPNext.DrnItemActions.Equip) != 0 &&
					(row.Flags & DrnItemFlags.Restricted) == 0 && row.Free > 0;
			case Zone.Hotbar:
				if ( source.Zone == Zone.Hotbar ) return source.Index != target.Index;
				if ( source.Zone == Zone.Equip )
					return SlotView( source.Id ) is { } view && view.Instance != Guid.Empty;
				return KeyOf( source ) != null;
			case Zone.Ground:
				return CanDropToGround( source );
			default:
				// Over the grid: an equipped slot comes off; anything else has no meaning here.
				return source.Zone == Zone.Equip ? true : null;
		}
	}

	private void EndDrag( bool drop )
	{
		var source = dragging;
		var mouse = Pointer;
		var target = drop ? CellAt( mouse ) : null;
		dragging = null;
		hover = null;
		StateHasChanged();
		if ( !drop || source == null ) return;

		if ( target != null && target != source && Accepts( source, target ) == true )
		{
			switch ( target.Zone )
			{
				case Zone.Equip: Equip( target.Id, source.Id ); return;
				case Zone.Hotbar:
					if ( source.Zone == Zone.Hotbar ) SendLayout( "swap", source.Index, target.Index );
					else if ( source.Zone == Zone.Equip ) SendLayout( "assign", target.Index, 0, "g:" + SlotView( source.Id ).Product );
					else SendLayout( "assign", target.Index, 0, KeyOf( source ) );
					return;
				case Zone.Ground: DropToGround( source ); return;
				default:
					if ( source.Zone == Zone.Equip ) Unequip( source.Id );
					return;
			}
		}
		// An equipped item dropped on the grid area comes off.
		if ( source.Zone == Zone.Equip && target == null && Inside( itemsZone, mouse ) ) { Unequip( source.Id ); return; }
		// A hotbar shortcut dragged off the hotbars is cleared.
		if ( source.Zone == Zone.Hotbar && target?.Zone != Zone.Hotbar && !Inside( hotbarZone, mouse ) )
			SendLayout( "clear", source.Index );
		// A droppable item released off the page (over the rail, outside the menu) drops like the drop zone.
		else if ( target == null && CanDropToGround( source ) && !Box.Rect.IsInside( mouse ) )
			DropToGround( source );
	}

	// ---------- Dropping into the world ----------

	private static bool CanDropToGround( Cell cell ) =>
		cell?.Zone == Zone.Item && DrnItemDrops.Droppable( DrnInventoryBrowser.Find( cell.Id ) );

	/// <summary>A dragged stack drops all its unequipped units, at most the host's per-request limit; the details' Drop picks an amount.</summary>
	private void DropToGround( Cell source )
	{
		var row = DrnInventoryBrowser.Find( source.Id );
		DrnItemDrops.Send( row, DrnItemDrops.Most( row ), ok =>
		{
			if ( ok && selected == source ) selected = null;
			if ( this.IsValid() ) StateHasChanged();
		} );
	}
}

// The reply event exists only in client builds; Razor files can't carry #if blocks through the editor generator.
public partial class DrnInventoryPage
{
#if !SERVER
	private bool equipSubscribed, consumeSubscribed;
#endif

	private void SubscribeConsume()
	{
#if !SERVER
		if ( consumeSubscribed ) return;
		consumeSubscribed = true;
		GameManager.ConsumeReply += ReceiveConsume;
#endif
	}

	private void SubscribeEquipment()
	{
#if !SERVER
		if ( equipSubscribed ) return;
		equipSubscribed = true;
		GameManager.EquipmentReply += ReceiveEquipment;
#endif
	}

	private void UnsubscribeEquipment()
	{
#if !SERVER
		if ( consumeSubscribed ) { consumeSubscribed = false; GameManager.ConsumeReply -= ReceiveConsume; }
		if ( !equipSubscribed ) return;
		equipSubscribed = false;
		GameManager.EquipmentReply -= ReceiveEquipment;
#endif
	}
}

// Details card for the selected tile.
public partial class DrnInventoryPage
{
	private sealed record Detail( string Product, string Name, string Line, DrnItemVisual Look, Sandbox.Texture Texture, int Amount,
		List<(string Text, DrnBadge.Tone Tone)> Badges, List<string> Effects, DrnInventoryRow Row,
		bool CanUse, string EquipSlot, string UnequipSlot, int HotbarSlot );

	private static string ItemCount( int items, int weapons )
	{
		var total = DrnInventoryBrowser.Total + weapons;
		return total == 1 ? "1 item" : $"{DrnFormat.Number( total )} items";
	}

	private static List<string> EffectLines( string raw ) =>
		DrnItemEffects.Parse( raw ).Select( e => DrnItemEffects.Describe( e.Kind, e.Value ) ).Where( t => t.Length > 0 ).ToList();

	private static List<(string Text, DrnBadge.Tone Tone)> BadgesFor( DrnInventoryRow row )
	{
		var list = new List<(string, DrnBadge.Tone)>();
		if ( row == null ) return list;
		if ( row.Equipped > 0 ) list.Add( (row.Equipped == row.Quantity ? "Equipped" : $"{row.Equipped} equipped", DrnBadge.Tone.Accent) );
		if ( (row.Flags & DrnItemFlags.Restricted) != 0 ) list.Add( ("Restricted for your job", DrnBadge.Tone.Warning) );
		if ( (row.Flags & DrnItemFlags.Protected) != 0 ) list.Add( ("Protected", DrnBadge.Tone.Neutral) );
		if ( (row.Flags & DrnItemFlags.ServerProtected) != 0 ) list.Add( ("Can't be discarded", DrnBadge.Tone.Neutral) );
		if ( (row.Flags & DrnItemFlags.Delisted) != 0 ) list.Add( ("No longer sold", DrnBadge.Tone.Warning) );
		return list;
	}

	private Detail ForRow( DrnInventoryRow row, int hotbarSlot )
	{
		var canEquip = (row.Actions & global::DarkRPNext.DrnItemActions.Equip) != 0 && !string.IsNullOrEmpty( row.Slot ) && !WeaponSlot( row.Slot ) &&
			(row.Flags & DrnItemFlags.Restricted) == 0 && row.Free > 0 && SlotView( row.Slot ) is { Visible: true };
		var usable = (row.Flags & DrnItemFlags.Usable) != 0 && (DrnConsumables.TryGet( row.Id, out _ ) || Preview != null);
		var line = $"{DrnInventoryBrowser.CategoryLabel( row.Category )} · Held {DrnFormat.Number( row.Quantity )}";
		var effects = EffectLines( row.Effects );
		if ( RestoreLine( row.Id ) is { } restores ) effects.Insert( 0, restores );
		return new( row.Id, ItemName( row ), line, DrnItemLook.Row( row ), null, row.Quantity, BadgesFor( row ), effects,
			row, usable, canEquip ? row.Slot : null, row.Equipped > 0 && !canEquip ? row.Slot : null, hotbarSlot );
	}

	private Detail Details()
	{
		var cell = selected;
		if ( cell == null ) return null;
		switch ( cell.Zone )
		{
			case Zone.Item:
				var row = DrnInventoryBrowser.Find( cell.Id );
				return row == null ? null : ForRow( row, -1 );
			case Zone.Weapon:
			{
				var weapon = DrnShortcuts.Owned( DrnLoadout.Inventory, cell.Id );
				if ( !weapon.IsValid() ) return null;
				var inHand = ReferenceEquals( weapon, DrnLoadout.Inventory?.ActiveWeapon );
				return new( null, DrnLoadout.Label( cell.Id ), $"Carried weapon · {KeyFact( cell.Id )}", DrnItemLook.Shortcut( cell.Id ), DrnItemLook.WeaponTexture( DrnItemLook.Shortcut( cell.Id ), weapon.DisplayIcon ), 1,
					inHand ? new List<(string, DrnBadge.Tone)> { ("In hand", DrnBadge.Tone.Accent) } : new List<(string, DrnBadge.Tone)>(),
					new(), null, false, null, null, -1 );
			}
			case Zone.Equip:
			{
				var view = SlotView( cell.Id );
				if ( view == null ) return null;
				if ( view.Instance == Guid.Empty )
					return new( null, SlotLabel( view.Slot ), "Empty slot", new( null, DrnItemLook.SlotIcon( view.Slot ), DrnItemTile.Category.Other ),
						null, 1, new(), new(), null, false, null, null, -1 );
				var condition = view.MaxCondition > 0 ? $" · Condition {view.Condition} / {view.MaxCondition}" : "";
				var badges = view.Restricted ? new List<(string, DrnBadge.Tone)> { ("Restricted for your job", DrnBadge.Tone.Warning) } : new();
				return new( view.Product, ProductName( view.Product, view.Name ), $"{SlotLabel( view.Slot )}{condition}",
					DrnInventoryBrowser.Find( view.Product ) is { } carried ? DrnItemLook.Row( carried ) : DrnItemLook.Product( view.Product ),
					null, 1, badges, EffectLines( view.Effects ), null, false, null, view.Slot, -1 );
			}
			case Zone.Hotbar:
			{
				var key = DrnLoadout.Layout[cell.Index];
				if ( key == "" ) return null;
				var product = key[0] is 'i' or 'g' ? key[2..] : null;
				if ( product != null && DrnInventoryBrowser.Find( product ) is { } held ) return ForRow( held, cell.Index );
				var weapon = key[0] == 'w' ? DrnShortcuts.Owned( DrnLoadout.Inventory, key ) : null;
				return new( product, DrnLoadout.Label( key ), $"Bar {cell.Index / DrnLayout.Width + 1} · Key {(cell.Index + 1) % DrnLayout.Width}",
					DrnItemLook.Shortcut( key ), DrnItemLook.WeaponTexture( DrnItemLook.Shortcut( key ), weapon?.DisplayIcon ), DrnLoadout.Stock( cell.Index )?.Count ?? 1, new(), new(), null, false, null, null, cell.Index );
			}
		}
		return null;
	}

	/// <summary>The hotbar key the selected tile would go on: items and weapons by their shortcut, a filled slot as gear, a hotbar cell as itself.</summary>
	private string DetailKey()
	{
		if ( selected?.Zone == Zone.Equip )
			return SlotView( selected.Id ) is { } view && view.Instance != Guid.Empty ? "g:" + view.Product : null;
		return KeyOf( selected );
	}

	/// <summary>Where a key sits on the active bar, or -1.</summary>
	private static int OnActiveBar( string key )
	{
		if ( key == null ) return -1;
		var layout = DrnLoadout.Layout;
		var start = layout.Active * DrnLayout.Width;
		for ( var col = 0; col < DrnLayout.Width; col++ )
			if ( layout[start + col] == key ) return start + col;
		return -1;
	}

	/// <summary>The first empty key on the active bar, or -1 when it is full.</summary>
	private static int FirstFree()
	{
		var layout = DrnLoadout.Layout;
		var start = layout.Active * DrnLayout.Width;
		for ( var col = 0; col < DrnLayout.Width; col++ )
			if ( layout[start + col] == "" ) return start + col;
		return -1;
	}

	private static string KeyLabel( int index ) => $"key {(index + 1) % DrnLayout.Width} of bar {index / DrnLayout.Width + 1}";

	/// <summary>"On key 4 of bar 1" (the active bar first) or "Not on a hotbar", for the details fact line.</summary>
	private static string KeyFact( string key )
	{
		var layout = DrnLoadout.Layout;
		for ( var step = 0; step < DrnLayout.Bars; step++ )
		{
			var bar = (layout.Active + step) % DrnLayout.Bars;
			for ( var col = 0; col < DrnLayout.Width; col++ )
				if ( layout[bar * DrnLayout.Width + col] == key ) return "On " + KeyLabel( bar * DrnLayout.Width + col );
		}
		return "Not on a hotbar";
	}

	/// <summary>"+15 Food · +5 Water" from the built-in table; the host's values decide what really restores.</summary>
	private static string RestoreLine( string product )
	{
		if ( !DrnConsumables.TryGet( product, out var item ) ) return null;
		var parts = new List<string>();
		if ( item.Food > 0 ) parts.Add( $"+{item.Food} Food" );
		if ( item.Water > 0 ) parts.Add( $"+{item.Water} Water" );
		if ( item.Stamina > 0 ) parts.Add( $"+{item.Stamina} Stamina" );
		return parts.Count == 0 ? null : string.Join( " · ", parts );
	}

	private Guid consumePending;
	private double consumeDeadline;

	// Food and drink go to Survival's eat/drink request; other usable items to the shell's review, when it gives one.
	private void Use( Detail detail )
	{
		if ( !Allowed() || detail?.Product == null ) return;
		if ( DrnConsumables.TryGet( detail.Product, out _ ) )
		{
			if ( consumePending != Guid.Empty && RealTime.NowDouble < consumeDeadline ) return;
			SubscribeConsume();
			var request = Guid.NewGuid();
			consumePending = request;
			consumeDeadline = RealTime.NowDouble + 6;
			if ( !GameManager.RequestConsume( request, detail.Product ) )
			{
				consumePending = Guid.Empty;
				DrnNotify.Show( DrnNotifyKind.Warning, "Can't use this now · Try again", key: "inventory-use" );
			}
			return;
		}
		Preview?.Invoke( detail.Product );
	}

	private void ReceiveConsume( Guid request, string product, string status )
	{
		if ( !this.IsValid() || IsDeleting || !SyncSession() || request == Guid.Empty || request != consumePending ) return;
		consumePending = Guid.Empty;
		if ( !string.IsNullOrEmpty( status ) ) DrnNotify.Show( DrnNotifyKind.Info, status, key: "inventory-use" );
		DrnInventoryBrowser.Reload();
		StateHasChanged();
	}
}
