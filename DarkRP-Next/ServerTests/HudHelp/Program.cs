// U3-48: the tool helper card says what the tool in hand does and leaves when other UI needs the keys; notices show as
// at most four cards, identical ones counted.
return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		checks++;
	}

	// ---- Tool instructions ----
	var scene = Game.ActiveScene = new Scene();
	var me = Connection.Local = new Connection();
	var player = Player.Local = new Player { Scene = scene };
	player.Network.Owner = me;
	player.Inventory.Network.Owner = me;
	var gun = new Toolgun { Scene = scene };
	var mode = gun.Mode = new ToolMode { Scene = scene, Toolgun = gun, Player = player };
	player.Inventory.ActiveWeapon = gun;
	var guide = new DrnToolGuide { Parent = scene.Layer.Canvas };
	string Look() { guide.Tick(); return guide.Title; }

	Check( Look() == "Weld" && guide.Keys.SequenceEqual( ["Weld"] ), "the tool in hand is named with its key hints" );
	var redraws = guide.Redraws;
	Look();
	Check( guide.Redraws == redraws, "nothing changed, nothing redrawn" );
	mode.All = [new( "Weld", ["attack1"] ), new( "", ["attack2"] ), new( "Broken", [] ), new( "Also broken", [""] ), new( "Snap", ["walk", "attack1"] )];
	Check( Look() == "Weld" && guide.Keys.SequenceEqual( ["Weld", "Snap"] ) && guide.Redraws > redraws, "a new hint redraws; unusable hints are dropped" );
	mode.Status = new ToolStatus( "Pick the second object" );
	Check( Look() == "Weld" && guide.Readout?.Primary == "Pick the second object", "the tool's status line shows" );
	Check( guide.Place == "top:108px;max-height:476px;", "placed down the side, ending above the middle" );
	guide.PickupClearance = 400;
	Check( Look() == null, "no room: hidden" );
	guide.PickupClearance = 0;

	void Hidden( Action on, Action off, string what )
	{
		on(); var gone = Look() == null; off();
		Check( gone && Look() == "Weld", what );
	}
	Hidden( () => SpawnMenuHost.IsOpen = true, () => SpawnMenuHost.IsOpen = false, "not over the Q menu" );
	Hidden( () => Inventory.IsOpen = true, () => Inventory.IsOpen = false, "not over the inventory" );
	Hidden( () => CityOverlay.Open = new object(), () => CityOverlay.Open = null, "not over a menu" );
	Hidden( () => InputFocus.Current = new Panel(), () => InputFocus.Current = null, "not while typing" );
	Hidden( () => Input.Held.Add( "Score" ), () => Input.Held.Clear(), "not over the scoreboard" );
	Hidden( () => scene.Replies.Add( new() { HandlesInput = true } ), () => scene.Replies.Clear(), "not over private replies" );
	Hidden( () => player.Health = 0, () => player.Health = 100, "not while dead" );
	Hidden( () => GamePreferences.DrawHud = false, () => GamePreferences.DrawHud = true, "HUD off" );
	Hidden( () => Hud.Off.Add( HudElement.ToolInfo ), () => Hud.Off.Clear(), "tool info off" );
	Hidden( () => DrnToolPolicy.Allowed = false, () => DrnToolPolicy.Allowed = true, "a tool the city doesn't allow is not explained" );
	var near = new Panel(); near.Classes.UnionWith( ["drn-downtown-service", "near"] );
	Hidden( () => scene.Layer.Canvas.Children.Add( near ), () => scene.Layer.Canvas.Children.Clear(), "a nearby service's Open prompt takes the keys" );
	near.Classes.Remove( "near" );
	scene.Layer.Canvas.Children.Add( near );
	Check( Look() == "Weld", "a far pointer doesn't" );
	player.Inventory.ActiveWeapon = new BaseCombatWeapon { Scene = scene };
	Check( Look() == null, "a weapon with no instructions shows nothing" );
	player.IsDriving = true; player.DriveInfo = new Drive();
	Check( Look() == "Vehicle" && guide.Driving && guide.Keys.SequenceEqual( ["Handbrake"] ), "driving shows the vehicle's keys" );
	player.IsDriving = false; player.Inventory.ActiveWeapon = gun;
	Check( Look() == "Weld" && !guide.Driving, "back to the tool" );

	// ---- Notices ----
	var stack = Notices.Current.Panel;
	var cards = new DrnNotices();
	NoticePanel Add( string text, string icon = "info", Color? tint = null )
	{
		var notice = new NoticePanel();
		var glyph = new Label { Text = icon }; glyph.Classes.Add( "icon" ); glyph.Style.FontColor = tint;
		var copy = new Label { Text = text }; copy.Classes.Add( "text" );
		notice.Children.AddRange( [glyph, copy] );
		stack.Children.Add( notice );
		return notice;
	}
	string[] Texts() { cards.Tick(); return cards.Cards.Select( c => c.Title ).ToArray(); }
	void Later() => RealTime.NowDouble += 1;

	Check( Texts().Length == 0 && stack.Style.Opacity == 0, "no notices: nothing, and the stock panel is invisible" );
	var first = Add( "Saved" );
	Check( Texts().SequenceEqual( ["Saved"] ) && cards.Cards[0] is { Kind: DrnNotifyKind.Info, Count: 1, Seconds: 4, Icon: "info" }, "a Sandbox notice becomes a card with its own time" );
	Check( Texts().Length == 1 && cards.Cards[0].Count == 1, "a notice is taken once" );
	Later();
	Add( "You can't build here", "block", new Color( 1, 0, 0 ) );
	var held = Add( "Low food", "warning", new Color( 1, 1, 0 ) ); held.Manual = true;
	Texts();
	Check( cards.Cards[1].Kind == DrnNotifyKind.Error, "a red notice is a refusal" );
	Check( cards.Cards[2] is { Kind: DrnNotifyKind.Warning, Seconds: 0 }, "a warning that stays has no timer bar" );
	held.Children.OfType<Label>().Last().Text = "Very low food";
	Check( Texts().SequenceEqual( ["Saved", "You can't build here", "Very low food"] ), "a held notice's new words replace its card" );
	Later();
	Add( "Saved" );
	Check( Texts().SequenceEqual( ["You can't build here", "Very low food", "Saved"] ) && cards.Cards[2].Count == 2, "a repeat counts up and moves to newest" );
	Later(); Add( "Three" ); Add( "Four" ); Later(); Add( "Five" );
	Check( Texts().SequenceEqual( ["Very low food", "Three", "Four", "Five"] ), "the newest four; the held one outlasts timed ones" );
	stack.Children.Clear();
	Check( Texts().SequenceEqual( ["Three", "Four", "Five"] ), "a held card leaves with its notice" );
	RealTime.NowDouble += 20;
	Check( Texts().Length == 0, "timed cards expire" );
	Add( "Saved" ); Add( "Gone" ).IsDead = true; Add( "Leaving" ).IsDeleting = true; Add( "  " );
	Check( Texts().SequenceEqual( ["Saved"] ), "dying and empty notices are skipped" );
	Add( "Refused", "block", new Color( 1, 0, 0 ) );
	Texts();
	GamePreferences.DrawHud = false;
	Check( Texts().Length == 0 && stack.Style.Opacity == 0, "HUD off: nothing from either" );
	DrnMenu.Open = true;
	Check( Texts().SequenceEqual( ["Refused"] ), "an open menu still shows why a request was refused" );
	DrnMenu.Open = false;
	GamePreferences.DrawHud = true;
	Hud.Off.Add( HudElement.Notices );
	Check( Texts().Length == 0, "notices hidden by the game" );
	Hud.Off.Clear();

	Console.WriteLine( $"HudHelp: {checks} checks passed" );
} );
