using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Puts <see cref="DrnToolPanel"/> and <see cref="DrnUtilityPanel"/> on the Q menu's Tools and Utilities tabs in place of
/// Sandbox's lists and panes, and adds the Cleanup tab. The order is Tools, Circuit, Cleanup, then Utilities last, which only
/// staff who may change live settings see. The Tools tab itself stays, so it still saves the tool's settings when hidden;
/// the bar's search button is hidden, because our panels and the Circuit rail have their own search.
///
/// Sandbox makes a tab for every type it finds, once, so this takes away all but the ones named here and adds an add-on's
/// tab when its scripts load later. DrnSpawnHide.scss keeps the whole half hidden until that is done. This only hides:
/// the host refuses what a player may not do.
/// </summary>
public sealed class DrnToolPanelMount : GameObjectSystem<DrnToolPanelMount>
{
	private DrnToolPanel tools;
	private DrnUtilityPanel utilities;
	private DrnCleanupPanel cleanup;
	private Tab cleanupTab;
	private TabPanel spawnTabs;
	private RealTimeSince looked = 1f;
	private readonly HashSet<Type> broken = new();

	/// <summary>Set once only our tabs are left; the hide sheet shows the tab half from then on.</summary>
	private const string Sorted = "drn-sorted";

	// The tabs of this half, left to right. An add-on's tab must be named here to be seen.
	private static readonly string[] Order = [nameof( Sandbox.ToolsTab ), "CircuitTab", nameof( DrnCleanupPanel ), nameof( Sandbox.UtilityTab )];

	public DrnToolPanelMount( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 21, Update, "DarkRP Next tool panel" );
	}

	/// <summary>True when this menu lists the tab holding a panel of this type.</summary>
	internal static bool Ours( string tab ) => (tab == nameof( PropsPage ) || Order.Contains( tab )) && DrnSpawnHooks.Allows( "tab", tab );

	private void Update()
	{
		if ( Application.IsDedicatedServer || Scene.IsEditor || !ReferenceEquals( Scene, Game.ActiveScene ) ) return;
		TrimSpawnTabs();

		var menu = Scene.Get<SpawnMenuHost>()?.ToolsMenu;
		if ( menu is null || !menu.IsValid() ) return;

		RemoveOthers( menu.TabBar );
		AddMissing( menu );
		AddCleanupTab( menu );
		Arrange( menu.TabBar );
		Mount<Sandbox.ToolsTab, DrnToolPanel>( menu, ref tools );
		Mount<Sandbox.UtilityTab, DrnUtilityPanel>( menu, ref utilities );
		if ( SpawnMenuHost.IsOpen || !menu.HasClass( Sorted ) )
		{
			ShowSettingsTab( menu );
			DrnCircuitLook.Apply( menu );
		}

		foreach ( var button in menu.TabBar.Children.Where( x => x.HasClass( "search-toggle" ) ) )
			button.Style.Display = DisplayMode.None;
		menu.AddClass( Sorted );
	}

	// Our browser stands in for this half, so only Sandbox's Props tab stays, behind it: with no tab left at all Sandbox
	// would make them all again. Every frame: the half can be rebuilt.
	private void TrimSpawnTabs()
	{
		if ( !spawnTabs.IsValid() || spawnTabs.IsDeleting )
			spawnTabs = Scene.Get<SpawnMenuHost>()?.Panel?.Descendants.OfType<TabPanel>().FirstOrDefault( p => p.HasClass( "spawnmenuleft" ) );
		if ( !spawnTabs.IsValid() ) return;
		spawnTabs.TabBar.Style.Display = DisplayMode.None;
		Keep( spawnTabs.TabBar, name => name == nameof( PropsPage ) );
	}

	private static void RemoveOthers( TabBar bar ) => Keep( bar, name => Order.Contains( name ) && Ours( name ) );

	// Takes away every tab whose page is not wanted, and the page with it. The selection moves first, so no page about to
	// go is shown on the way.
	private static void Keep( TabBar bar, Func<string, bool> wanted )
	{
		bool Wanted( Tab tab ) => tab.UserData is Panel page && wanted( page.GetType().Name );

		var tabs = bar.Tabs;
		if ( tabs.All( Wanted ) ) return;
		if ( (bar.SelectedTab is not { } selected || !Wanted( selected )) && tabs.FirstOrDefault( Wanted ) is { } first ) bar.SelectTab( first );
		foreach ( var tab in tabs )
			if ( !Wanted( tab ) ) bar.RemoveTab( tab );
	}

	// Sandbox looks for tab types once. This adds one whose scripts came later, or that a tab rule allows again.
	private void AddMissing( TabPanel menu )
	{
		if ( looked < 0.5f ) return;
		looked = 0;

		foreach ( var name in Order )
		{
			if ( name == nameof( DrnCleanupPanel ) || !Ours( name ) || menu.TabBar.Tabs.Any( t => t.UserData?.GetType().Name == name ) ) continue;
			var type = Game.TypeLibrary.GetTypes<IUtilityTab>().FirstOrDefault( t => !t.IsAbstract && t.TargetType.Name == name );
			if ( type is null || broken.Contains( type.TargetType ) ) continue;

			Panel page = null;
			try { page = type.Create<Panel>(); }
			catch ( Exception e ) { Log.Warning( e, $"DarkRP Next could not make the menu tab {name}." ); }
			if ( page is null ) { broken.Add( type.TargetType ); continue; }

			var settings = page is Sandbox.UtilityTab;
			var tab = menu.AddTab( settings ? null : type.Title, page, type.Icon );
			tab.UserData = page;
			tab.Tooltip = settings ? type.Title : null;
			if ( settings ) tab.Style.ColumnGap = 0;
		}
	}

	// Tabs in our order, ahead of the bar's own buttons; a new tab lands after those.
	private static void Arrange( TabBar bar )
	{
		var place = 0;
		foreach ( var name in Order )
		{
			if ( bar.Tabs.FirstOrDefault( t => t.UserData?.GetType().Name == name ) is not { } tab ) continue;
			if ( bar.GetChildIndex( tab ) != place ) bar.SetChildIndex( tab, place );
			place++;
		}
	}

	private static void Mount<TTab, TPanel>( Panel menu, ref TPanel panel ) where TTab : Panel where TPanel : Panel, new()
	{
		if ( !panel.IsValid() || panel.IsDeleting || !panel.Parent.IsValid() )
		{
			var tab = menu.Descendants.OfType<TTab>().FirstOrDefault();
			if ( tab is null ) return;
			panel?.Delete( true );
			panel = tab.AddChild<TPanel>();
		}

		// Inline, so no theme rule can show Sandbox's parts again, and again after the tab rebuilds.
		foreach ( var child in panel.Parent.Children )
			if ( child != panel && child.Style.Display != DisplayMode.None ) child.Style.Display = DisplayMode.None;
	}

	private void AddCleanupTab( TabPanel menu )
	{
		var bar = menu.TabBar;
		if ( !Ours( nameof( DrnCleanupPanel ) ) ) return;
		if ( cleanupTab.IsValid() && !cleanupTab.IsDeleting && cleanupTab.Parent == bar && cleanup.IsValid() ) return;

		if ( cleanupTab.IsValid() && cleanupTab.Parent == bar ) bar.RemoveTab( cleanupTab );
		cleanup = new DrnCleanupPanel();
		cleanupTab = menu.AddTab( "Cleanup", cleanup, "cleaning_services" );
		cleanupTab.UserData = cleanup;
		cleanupTab.Tooltip = null;
	}

	// Building and prop safety settings are for high-level staff; players set what concerns them in the C card and the
	// city menu. Read again each time, so a rank change shows at once. Hiding is no permission: the host checks each change.
	private static void ShowSettingsTab( TabPanel menu )
	{
		var bar = menu.TabBar;
		var settings = bar.Tabs.FirstOrDefault( t => t.UserData is Sandbox.UtilityTab );
		if ( settings is null ) return;

		// The tab has no title, and its empty label still takes the gap after the icon, which puts the icon off centre.
		// Out of the flow: the bar sets the label's display again every frame.
		foreach ( var label in settings.Children.OfType<Label>() )
			if ( label.HasClass( "tab-title" ) && string.IsNullOrEmpty( label.Text ) ) label.Style.Position = PositionMode.Absolute;

		var allowed = DrnStaffAdminAccess.Has( DrnStaffCapability.Settings );
		settings.Style.Display = allowed ? null : DisplayMode.None;

		// A remembered or first-picked selection must not leave a player on it.
		if ( !allowed && bar.SelectedTab == settings && bar.Tabs.FirstOrDefault( t => t != settings && t.Style.Display != DisplayMode.None ) is { } other )
			bar.SelectTab( other );
	}

	public override void Dispose()
	{
		if ( tools.IsValid() ) tools.Delete( true );
		if ( utilities.IsValid() ) utilities.Delete( true );
		if ( cleanupTab.IsValid() && cleanupTab.Parent is TabBar bar ) bar.RemoveTab( cleanupTab );
		tools = null;
		utilities = null;
		cleanup = null;
		cleanupTab = null;
		base.Dispose();
	}
}
