// U1-30: what the player picks in Settings is what the HUD code draws with.
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;
using Bar = DarkRPNext.Client.DrnBarOptions;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	const long first = 76561198000000011, second = 76561198000000012;
	var scene = new Scene();
	Game.ActiveScene = scene;
	GameManager.Current = new GameManager();
	void Join( long id ) => Connection.Local = new Connection { SteamId = new SteamIdValue { Value = id } };
	// Settings reads are sampled a few times a second.
	void Later() { RealTime.NowDouble += 1; Application.FrameCount += 60; }

	var hud = new DrnPlayerHud { Scene = scene };

	// ---- Interface size: the one size of the HUD (DrnThemeSheet.MenuScale) ----
	Join( first );
	SettingsScreen screen;
	hud.Frame();
	Check( hud.Card().Contains( "transform:scale(1)" ), "at 100% interface size the card is at 100%" );
	foreach ( var (size, css) in new[] { (1.3f, "scale(1.3)"), (0.8f, "scale(0.8)") } )
	{
		DrnThemeSheet.MenuScale = size;
		hud.Frame();
		Check( hud.Card().Contains( "transform:" + css ), $"the card follows the interface size: {css}" );
	}
	Check( DrnHudMount.PieceScale( 1920, 1.3f ) == 1.3f, "a 1920 screen has room for 130%" );
	DrnThemeSheet.MenuScale = 1f;

	// ---- Portrait, wallet, salary (hud.portrait / wallet / salary) ----
	Game.Cookies.Store.Clear();
	Join( first );
	screen = new SettingsScreen();
	screen.Open();
	var start = hud.Read();
	Check( start is { Wallet: "$500", Bank: "$2.5K", Salary: "$75", HidePortrait: false }, $"by default the card has everything: {start}" );
	foreach ( var id in new[] { "hud.portrait", "hud.wallet", "hud.salary" } )
		Check( screen.Editable( id ) && screen.Shown( id ) == "on", $"{id} is an editable switch, on" );

	screen.Choose( "hud.portrait", "off" );
	var card = hud.Read();
	Check( card.HidePortrait && card.Wallet == "$500" && card.Salary != null, "Show portrait off previews: only the portrait goes" );
	screen.Choose( "hud.portrait", "on" );
	Check( !hud.Read().HidePortrait, "and on brings it back" );

	screen.Choose( "hud.wallet", "off" );
	card = hud.Read();
	Check( card is { Wallet: null, Bank: null, HidePortrait: false } && card.Salary != null, "Show wallet off hides cash and bank, not salary" );
	screen.Choose( "hud.wallet", "on" );

	screen.Choose( "hud.salary", "off" );
	card = hud.Read();
	Check( card is { Salary: null, Wallet: "$500", Bank: "$2.5K" }, "Show salary off hides the salary line only" );
	screen.Choose( "hud.salary", "on" );

	screen.Choose( "hud.salary", "off" );
	screen.PressDiscard();
	Check( hud.Read().Salary != null, "Discard restores the salary line" );
	screen = new SettingsScreen();
	screen.Open();
	foreach ( var (id, value) in new[] { ("hud.portrait", "off"), ("hud.wallet", "off"), ("hud.salary", "off") } )
		screen.Choose( id, value );
	screen.PressApply();
	Check( hud.Read() is { Wallet: null, Bank: null, Salary: null, HidePortrait: true }, "Apply keeps all three" );
	Join( second );
	Check( hud.Read() is { HidePortrait: false } && hud.Read().Salary != null, "another account keeps its own card" );
	Join( first );
	Check( hud.Read() is { Wallet: null, Salary: null, HidePortrait: true }, "rejoining restores the three choices" );
	screen = new SettingsScreen();
	screen.Open();
	screen.PressReset();
	screen.PressApply();
	Check( hud.Read() is { Wallet: "$500", HidePortrait: false } && hud.Read().Salary != null, "Reset shows everything again" );

	// ---- Hotbar size, visibility, numbers, indicator (hotbar.*) through the saved record to the drawn bar ----
	var actor = Connection.Local;
	var player = new Player { Scene = scene };
	player.Network.Owner = actor;
	Player.Local = player;
	var records = new Dictionary<string, string>();
	var session = new object();
	DrnBarDisplayStore store = new( _ => session, ( string key, out string value ) => { records.TryGetValue( key, out value ); return true; },
		( key, value ) => records[key] = value );
	var provider = new DrnBarPreferences( first, session, ( _, _ ) => true,
		new DrnBarPreferences.Support( new Bar.Values( "Always", true, true, 100 ), true, true, true, true, true ), store );
	var parent = new Panel();
	parent.Box.ClipRect = new Rect { Width = 1920, Height = 1080 };
	var mount = new DrnHudMount
	{
		Scene = scene, manager = GameManager.Current, recipient = actor, recipientId = actor.Id, account = first,
		pawn = player, bar = new DrnWeaponBar { Parent = parent },
	};
	var detach = mount.AttachBarDisplay( GameManager.Current, actor, first, ( _, _, _ ) => provider.Read() );
	Check( detach != null, "the mount reads the player's saved bar choices" );
	mount.Draw( parent );
	Check( mount.bar.Style.Text.Contains( "scale(1)" ) && mount.bar.Style.Opacity == 1f && mount.bar.Numbers && mount.bar.Indicator,
		"a new player: full size, shown, numbers and indicator" );

	// What Settings' hotbar editor calls on Apply.
	void Publish( Bar.Values next )
	{
		bool? accepted = null;
		provider.Publish( provider.Read(), next, ok => accepted = ok );
		Check( accepted == true, $"saved {next}" );
		Application.FrameCount++;
	}
	// The slots are part of the HUD piece: its size is the HUD size, whatever an older saved hotbar size says.
	Publish( new( "Always", true, true, 150 ) );
	mount.Draw( parent );
	Check( mount.bar.Style.Text.Contains( "scale(1)" ), "a saved hotbar size does not break the piece apart" );
	Publish( new( "Always", false, true, 100 ) );
	mount.Draw( parent );
	Check( !mount.bar.Numbers && mount.bar.Indicator, "Shortcut numbers off reaches the bar" );
	Publish( new( "Always", true, false, 100 ) );
	mount.Draw( parent );
	Check( mount.bar.Numbers && !mount.bar.Indicator, "Active bar indicator off reaches the bar" );
	Publish( new( "On selection", true, true, 100 ) );
	mount.Draw( parent );
	Check( mount.bar.Style.Opacity == 1f, "On selection shows the bar when the choice arrives" );
	RealTime.NowDouble += 3;
	mount.Draw( parent );
	Check( mount.bar.Style.Opacity == 0f, "and hides it afterwards" );
	mount.Draw( parent, managing: true );
	Check( mount.bar.Style.Opacity == 1f, "managing the hotbars shows it" );
	Publish( new( "Always", true, true, 100 ) );
	mount.Draw( parent );
	Check( mount.bar.Style.Opacity == 1f && mount.bar.Style.Text.Contains( "scale(1)" ), "Always brings it back" );
	Check( records.Keys.SequenceEqual( new[] { $"drn.ui.hotbar.v1.{first}" } ), "one record, under this account" );
	Check( !mount.detached, "the bar stayed mounted" );

	AlertChecks.Run( Check, Later );

	Console.WriteLine( $"HudSettings passed {checks} checks" );
} );
