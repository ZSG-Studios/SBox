// U1-36: chat, then dialogs, then the open menu, then building and held-weapon input, then the hotbar.
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var scene = new Scene();
	Game.ActiveScene = scene;
	var hotbar = new Hotbar { Scene = scene };
	BaseCombatWeapon Give( int column )
	{
		var weapon = new BaseCombatWeapon { Inventory = hotbar.inventory };
		hotbar.inventory.Weapons.Add( weapon );
		hotbar.sources[column] = weapon;
		DarkRPNext.Client.DrnLoadout.Layout.Slots[column] = $"w:{column}";
		return weapon;
	}
	var first = Give( 0 );
	var second = Give( 1 );

	void Idle()
	{
		Input.Now.Clear();
		Input.Held.Clear();
		Input.EscapePressed = Input.Suppressed = false;
		DrnControls.Now.Clear();
		InputFocus.Current = InputFocus.Next = null;
		Game.IsMainMenuVisible = false;
		SpawnMenuHost.IsOpen = DarkRPNext.Client.Inventory.IsOpen = false;
		Hud.Visible = DrnFocus.Has = true;
		scene.Components.Clear();
		Application.FrameCount += 10;
	}
	// Press the second slot's key once; true when the hotbar equipped it.
	bool Digit()
	{
		Application.FrameCount++;
		hotbar.inventory.ActiveWeapon = first;
		Input.Now.Add( "Slot2" );
		hotbar.Read();
		Input.Now.Remove( "Slot2" );
		return hotbar.inventory.ActiveWeapon == second;
	}

	// ---- Hotbar (6) yields to every layer above it ----
	Idle();
	Check( hotbar.Open() && Digit(), "with nothing above it, 2 equips slot 2" );
	var layers = new (string Name, Action Take)[]
	{
		("the main menu (platform)", () => Game.IsMainMenuVisible = true),
		("Escape", () => Input.EscapePressed = true),
		("a game without focus", () => DrnFocus.Has = false),
		("the chat key", () => Input.Now.Add( "Chat" )),
		("a focused text field", () => InputFocus.Current = new TextEntry()),
		("a text field about to take focus", () => InputFocus.Next = new TextEntry()),
		("a private reply reader", () => scene.Components.Add( new PrivateReplies { HandlesInput = true } )),
		("a focused dialog button", () => InputFocus.Current = new Panel()),
		("an open DarkRP menu", () => scene.Components.Add( new DrnMenuShell() )),
		("input a menu already took this frame", () => Input.Suppressed = true),
		("the player list", () => scene.Components.Add( new DrnScoreboard() )),
		("the held Score key", () => Input.Held.Add( "Score" )),
		("the inventory", () => DarkRPNext.Client.Inventory.IsOpen = true),
		("the build menu", () => SpawnMenuHost.IsOpen = true),
		("the held Q menu key", () => Input.Held.Add( "SpawnMenu" )),
		("the held tool wheel key", () => Input.Held.Add( "ToolMenu" )),
		("the held inspect key", () => Input.Held.Add( "InspectMenu" )),
		("a hidden hotbar", () => Hud.Visible = false),
		("the menu key", () => DrnControls.Now.Add( DrnControl.City )),
		("the second menu key", () => DrnControls.Now.Add( DrnControl.CityAlternate )),
		("the inventory key", () => DrnControls.Now.Add( DrnControl.Inventory )),
		("the player list key", () => DrnControls.Now.Add( DrnControl.ScoreboardToggle )),
		("the replies key", () => DrnControls.Now.Add( DrnControl.PrivateReplies )),
		("the second replies key", () => DrnControls.Now.Add( DrnControl.PrivateRepliesAlternate )),
	};
	foreach ( var (name, take) in layers )
	{
		Idle();
		take();
		Check( !hotbar.Open() && !Digit(), $"{name} takes the press before the hotbar" );
		Idle();
		Check( Digit(), $"after {name} the hotbar answers again" );
	}

	// ---- Held-weapon input (5) is above the hotbar (6) ----
	foreach ( var action in new[] { "attack1", "attack2", "use" } )
	{
		Idle();
		Input.Held.Add( action );
		Check( !Digit(), $"while {action} is held the weapon keeps the input" );
		Idle();
		Check( Digit(), $"after {action} the hotbar answers again" );
	}

	// ---- Chat (2) is above the menu (4) ----
	DrnMenuShell Open()
	{
		Idle();
		var menu = new DrnMenuShell { Scene = scene };
		scene.Components.Add( menu );
		return menu;
	}
	var menu = Open();
	Input.EscapePressed = true;
	Input.Now.Add( "Chat" );
	menu.Frame();
	Check( !menu.Closed && Input.EscapePressed && !Input.Suppressed, "on the chat key the menu leaves every press alone" );
	menu = Open();
	scene.Components.Add( new PrivateReplies { HandlesInput = true } );
	Input.EscapePressed = true;
	menu.Frame();
	Check( !menu.Closed && Input.EscapePressed, "an open reply reader keeps Escape from the menu under it" );
	menu = Open();
	InputFocus.Current = new TextEntry();
	Input.EscapePressed = true;
	Input.Now.Add( "key:M" );
	menu.Frame();
	Check( !menu.Closed && menu.Shortcuts == 0 && Input.EscapePressed, "text typed outside the menu is not the menu's" );
	
	// ---- Menu (4) is above the hotbar and play (6, 7) ----
	menu = Open();
	menu.Frame();
	Check( Input.Suppressed, "an open menu takes the frame's input from play" );
	menu = Open();
	menu.Layer = true;
	Input.EscapePressed = true;
	menu.Frame();
	Check( !menu.Closed && !menu.Layer && !Input.EscapePressed, "Escape closes the menu's inner layer first" );
	Application.FrameCount++;
	Input.EscapePressed = true;
	menu.Frame();
	Check( menu.Closed && !Input.EscapePressed, "then the menu itself, and the pause screen never sees it" );
	menu = Open();
	Input.Now.Add( "key:RIGHTARROW" );
	menu.Frame();
	Check( menu.Pages == 1 && Input.Suppressed, "arrow keys page the menu, not the game" );
	// A press the menu owns does not reach the hotbar later in the same frame.
	menu = Open();
	menu.Frame();
	scene.Components.Clear();
	Check( !Digit(), "even as the menu goes, its frame's input does not reach the hotbar" );

	// ---- Dialog (3) is above the menu (4): Theme's real dialog layer ----
	(DrnMenuShell, Dialog) WithDialog()
	{
		var menu = Open();
		var root = new Panel();
		menu.Panel.Parent = root;
		var opener = new Panel { Parent = menu.Panel };
		var dialog = new Dialog();
		Check( dialog.Attach( opener, true ), "the dialog opens over its menu" );
		return (menu, dialog);
	}
	var (under, top) = WithDialog();
	Input.EscapePressed = true;
	Input.Now.Add( "key:M" );
	under.Frame();
	Check( !under.Closed && under.Shortcuts == 0 && Input.EscapePressed, "menu first in the frame: it leaves the keys to the dialog" );
	top.Tick();
	Check( top.IsDeleting && !Input.EscapePressed && !under.Closed, "Escape closes the dialog only" );
	(under, top) = WithDialog();
	Input.EscapePressed = true;
	top.Tick();
	// The engine may still report the key to the menu in the same frame.
	Input.EscapePressed = true;
	under.Frame();
	Check( top.IsDeleting && !under.Closed, "dialog first in the frame: the same Escape does not also close the menu" );
	Application.FrameCount++;
	Input.EscapePressed = true;
	under.Frame();
	Check( under.Closed, "the next Escape closes the menu" );
	(under, top) = WithDialog();
	var newer = new Dialog();
	newer.Attach( top.Source, true );
	Check( top.IsDeleting && !newer.IsDeleting, "one dialog at a time: the newer one replaces the older" );

	// ---- The player list never opens over chat, building, inventory, a menu or replies ----
	Idle();
	Check( Roster.Blocked( scene ) == null, "nothing blocks the player list by default" );
	foreach ( var (reason, take) in new (string, Action)[]
	{
		("chat", () => Input.Now.Add( "Chat" )),
		("build menu", () => SpawnMenuHost.IsOpen = true),
		("build menu", () => Input.Held.Add( "ToolMenu" )),
		("inventory", () => DarkRPNext.Client.Inventory.IsOpen = true),
		("city overlay", () => scene.Components.Add( new DrnMenuShell() )),
		("replies", () => scene.Components.Add( new PrivateReplies { CoversEditor = true } )),
	} )
	{
		Idle();
		take();
		Check( Roster.Blocked( scene ) == reason, $"the player list yields to {reason}" );
	}

	// ---- Construction (5) and play (7) keys yield to every layer above them, the same as the hotbar ----
	var emote = new EmoteKey { Scene = scene };
	var care = new CareKeys();
	var drop = new DropKey();
	var builder = new Player { Scene = scene };
	(bool Wheel, bool Emote, bool Care, bool Drop) Keys()
	{
		Application.FrameCount++;
		var opened = emote.Opened;
		var answered = GameManager.Answers;
		DrnControls.Now.Add( DrnControl.Emotes );
		DrnControls.Now.Add( DrnControl.MedicalAccept );
		emote.Frame();
		care.Frame();
		DrnControls.Now.Remove( DrnControl.Emotes );
		DrnControls.Now.Remove( DrnControl.MedicalAccept );
		var dropped = GameManager.Drops;
		Input.Now.Add( "Drop" );
		drop.Frame( scene );
		var taken = !Input.Now.Contains( "Drop" );
		Check( taken, "the drop press is taken before Sandbox can read it" );
		return (DrnBuilderWheel.Opens( builder ), emote.Opened > opened, GameManager.Answers > answered, GameManager.Drops > dropped);
	}
	Idle();
	Check( Keys() == (true, true, true, true), "with nothing above them the tool wheel, emote wheel, offer and drop keys answer" );
	foreach ( var (name, take) in new (string, Action)[]
	{
		("the main menu (platform)", () => Game.IsMainMenuVisible = true),
		("Escape", () => Input.EscapePressed = true),
		("the chat key", () => Input.Now.Add( "Chat" )),
		("a focused text field", () => InputFocus.Current = new TextEntry()),
		("a text field about to take focus", () => InputFocus.Next = new TextEntry()),
		("a private reply reader", () => scene.Components.Add( new PrivateReplies { HandlesInput = true } )),
		("a focused dialog button", () => InputFocus.Current = new Panel()),
		("an open DarkRP menu", () => scene.Components.Add( new DrnMenuShell() )),
		("input a menu already took this frame", () => Input.Suppressed = true),
		("the build menu", () => SpawnMenuHost.IsOpen = true),
		("the inventory", () => DarkRPNext.Client.Inventory.IsOpen = true),
		("the held Score key", () => Input.Held.Add( "Score" )),
	} )
	{
		Idle();
		take();
		var got = Keys();
		Check( !got.Wheel, $"{name} is above the tool wheel" );
		Check( !got.Emote, $"{name} is above the emote wheel" );
		Check( !got.Care, $"{name} is above the medical offer keys" );
		Check( !got.Drop, $"{name} is above the drop key" );
		Idle();
		Check( Keys() == (true, true, true, true), $"after {name} they answer again" );
	}

	Console.WriteLine( $"InputOrder passed {checks} checks" );
} );
