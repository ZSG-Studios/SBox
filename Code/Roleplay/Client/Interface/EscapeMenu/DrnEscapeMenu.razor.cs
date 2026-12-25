using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The Esc menu's actions. Opened by <see cref="DrnEscapeMount"/>; nothing here asks the server for anything.</summary>
public sealed partial class DrnEscapeMenu
{
	private enum Leave { None, Disconnect, Quit }

	private static readonly (string Id, string Text, string Icon)[] Pages =
	{
		("home", "Menu", "home"), ("inventory", "Inventory", "backpack"), ("jobs", "Jobs", "work"),
		("shop", "Shop", "storefront"), ("property", "Property", "apartment"), ("city", "City", "location_city"),
	};

	private Leave confirm;

	private static string ServerTitle => GameManager.ServerName is { Length: > 0 } configured ? configured
		: Networking.ServerName is { } name && !string.IsNullOrWhiteSpace( name ) &&
			!name.Trim().Equals( "Sandbox", StringComparison.OrdinalIgnoreCase ) ? name.Trim() : "DarkRP Next";

	private static string PlayerLine
	{
		get
		{
			var online = Connection.All.Count();
			string job = null;
#if !SERVER
			job = GameManager.LocalJobTitle;
#endif
			var who = string.IsNullOrEmpty( job ) ? Connection.Local?.DisplayName : $"{Connection.Local?.DisplayName} · {job}";
			return $"{who} · {online} {(online == 1 ? "player" : "players")} online";
		}
	}

#if !SERVER
	private const string SheetPath = "/Roleplay/Client/Interface/EscapeMenu/DrnEscapeMenu.razor.scss";
	private Sandbox.UI.Panel sheetRoot;

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		if ( Panel.IsValid() && !ReferenceEquals( sheetRoot, Panel ) )
		{
			sheetRoot = Panel;
			Panel.StyleSheet.Load( SheetPath );
		}
	}

	/// <summary>Opens the menu when nothing else of ours owns the screen. False leaves Escape to the engine.</summary>
	internal static bool TryOpen()
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || ActiveOverlay( scene ) != null || DrnBuilderWheelTools.Showing || !CanOpenGuide( scene ) )
			return false;
		return Switch<DrnEscapeMenu>( "DarkRP Next Esc menu", onlyIfIdle: true ) is not null;
	}

	[ConCmd( "rp_dev_esc", Help = "Editor dev session: open the Esc menu without pressing Escape (for shots)." )]
	private static void DevCommand()
	{
		if ( DrnDevSession.Active ) TryOpen();
	}
#endif

	private protected override bool SessionValid() => !Game.IsOnMenu && Connection.Local != null;

	private void Resume()
	{
		if ( CanInteract() ) Close();
	}

	private void Ask( Leave what )
	{
		if ( !CanInteract() ) return;
		confirm = what;
		StateHasChanged();
	}

	private void Confirm()
	{
		if ( !CanInteract() || confirm == Leave.None ) return;
		var quit = confirm == Leave.Quit;
		Close();
		if ( quit ) Game.Close();
		else Game.Disconnect();
	}

	private void Open( string page, bool controls = false )
	{
		if ( !CanInteract() ) return;
		Close();
#if !SERVER
		DrnEscapeMount.OpenNext( page, controls );
#endif
	}

	private void EngineMenu()
	{
		if ( !CanInteract() ) return;
		Close();
		Game.Overlay.ShowPauseMenu();
	}

	// Escape steps back from a confirmation first, then closes.
	private protected override bool DismissLayer()
	{
		if ( confirm == Leave.None ) return false;
		confirm = Leave.None;
		StateHasChanged();
		return true;
	}

	protected override int BuildHash() => HashCode.Combine( confirm, ServerTitle, PlayerLine );
}
