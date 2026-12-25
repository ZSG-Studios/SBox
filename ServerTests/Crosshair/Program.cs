// D-43 crosshair options: dot (default), the weapon's own reticle or none, with colour, size and opacity, chosen in
// Settings, saved per account and drawn by the HUD.
using DarkRPNext.Client;
using Sandbox;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); checks++; }
	void Join( long id ) => Connection.Local = id == 0 ? null : new Connection { SteamId = new SteamIdValue { Value = id } };
	const long first = 76561198000000001, second = 76561198000000002;
	var hud = new DrnCrosshair();
	var pistol = new Weapon();
	Player.Local = new Player { Inventory = new() { ActiveWeapon = pistol } };
	bool StockHidden() => StockReticle.Hide( HudElement.None ).HasFlag( HudElement.Crosshair );

	// The Settings page offers exactly what the setting accepts.
	string[] Choices( string id ) => DrnSettingsCatalog.Find( id ).Choices.ToArray();
	Check( CrosshairPage.Styles.Select( s => s.Id ).SequenceEqual( new[] { "dot", "weapon", "none" } ) && Choices( "crosshair.style" ).SequenceEqual( new[] { "dot", "weapon", "none" } ), "three styles" );
	Check( CrosshairPage.Swatches.Select( s => s.Id ).Order().SequenceEqual( Choices( "crosshair.color" ).Order() ), "every colour has a swatch" );
	Check( CrosshairPage.SizeSteps.SequenceEqual( Choices( "crosshair.size" ) ) && CrosshairPage.OpacitySteps.SequenceEqual( Choices( "crosshair.opacity" ) ), "every size and opacity step is offered" );

	// A new player gets the DarkRP Next dot.
	Join( first );
	Check( DrnCrosshair.Chosen == DrnCrosshairStyle.Dot && hud.Shown && StockHidden(), "default: our dot, the stock reticle hidden" );
	Check( hud.Draw() is var plain && plain.Contains( "width:6px;height:6px" ) && plain.Contains( "background-color:#FFFFFF" ) && plain.Contains( "opacity:1;" ), "default: 6 px, white, opaque" );

	// Every choice reaches the screen, previewed while editing and after Apply.
	var draft = DrnPlayerSettings.Begin( () => true );
	foreach ( var colour in Choices( "crosshair.color" ) )
	{
		draft.Set( "crosshair.color", colour );
		var expect = colour == "accent" ? "#ACCENT" : DrnCrosshairPreference.Tint.Value.Hex;
		Check( hud.Draw().Contains( $"background-color:{expect};" ), $"colour {colour} is drawn" );
	}
	Check( Choices( "crosshair.color" ).Where( c => c != "accent" ).Select( c => { draft.Set( "crosshair.color", c ); return DrnCrosshairPreference.Tint.Value.Hex; } ).Distinct().Count() == 6, "the six named colours differ" );
	foreach ( var (size, px) in new[] { ("50", 3), ("75", 4), ("100", 6), ("150", 9), ("200", 12) } )
	{
		draft.Set( "crosshair.size", size );
		Check( hud.Draw().Contains( $"width:{px}px;height:{px}px" ), $"size {size}% is {px} px" );
	}
	foreach ( var (value, drawn) in new[] { ("25", "0.25"), ("50", "0.5"), ("75", "0.75"), ("100", "1") } )
	{
		draft.Set( "crosshair.opacity", value );
		Check( hud.Draw().Contains( $"opacity:{drawn};" ), $"opacity {value}% is drawn" );
	}
	// The style, as the HUD reads it once saved (the menu covers the HUD while an edit is still open).
	void Save( string id, string value )
	{
		draft.Set( id, value );
		Check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved, "Apply saves " + id );
		DrnPlayerSettings.Cancel( draft );
		draft = DrnPlayerSettings.Begin( () => true );
	}
	draft.Set( "crosshair.color", "green" ); draft.Set( "crosshair.size", "150" ); draft.Set( "crosshair.opacity", "50" );
	Save( "crosshair.style", "weapon" );
	Check( DrnCrosshair.Chosen == DrnCrosshairStyle.Weapon && !hud.Shown && !StockHidden(), "weapon's own: the stock reticle stays, so spread, lock-on and throw cues stay" );
	Save( "crosshair.style", "none" );
	Check( DrnCrosshair.Chosen == DrnCrosshairStyle.None && !hud.Shown && StockHidden(), "none: neither reticle" );
	DrnPlayerSettings.Cancel( draft );

	// Saved per account and back on the next join.
	Join( second );
	Check( DrnCrosshair.Chosen == DrnCrosshairStyle.Dot && hud.Draw().Contains( "width:6px" ), "another account keeps the default" );
	Join( first );
	var record = Game.Cookies.Store[DrnPlayerSettings.Key( first )];
	Check( DrnPlayerSettings.Key( first ).StartsWith( "drn.ui." ) && record.Contains( "crosshair.style=none" ) && record.Contains( "crosshair.color=green" )
		&& record.Contains( "crosshair.size=150" ) && record.Contains( "crosshair.opacity=50" ), "the account's drn.ui record holds all four" );
	Check( DrnCrosshair.Chosen == DrnCrosshairStyle.None && hud.Draw() is var back && back.Contains( "width:9px" ) && back.Contains( "#5BFF5B" ) && back.Contains( "opacity:0.5;" ), "joining again restores them" );

	// The dot only shows while playing with a weapon out.
	draft = DrnPlayerSettings.Begin( () => true );
	Save( "crosshair.style", "dot" );
	Check( hud.Shown && StockHidden(), "dot shows with a weapon" );
	bool HiddenWhen( Action on, Action off ) { on(); var hidden = !hud.Shown; off(); return hidden && hud.Shown; }
	Check( HiddenWhen( () => Mouse.Active = true, () => Mouse.Active = false ), "not over menus" );
	Check( HiddenWhen( () => GamePreferences.DrawCrosshair = false, () => GamePreferences.DrawCrosshair = true ), "the game's crosshair switch is honoured" );
	Check( HiddenWhen( () => Player.Local.Health = 0, () => Player.Local.Health = 100 ), "not while dead" );
	Check( HiddenWhen( () => Player.Local.Inventory.ActiveWeapon = null, () => Player.Local.Inventory.ActiveWeapon = pistol ), "not without a weapon" );
	Check( HiddenWhen( () => Player.Local.Inventory.ActiveWeapon = new SniperWeapon { IsScoped = true }, () => Player.Local.Inventory.ActiveWeapon = pistol ), "not while scoped" );
	Check( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "mount.cs" ) ).Contains( "ReconcileHint(ref crosshair, canvas, true);" ), "the HUD mounts it" );
	Console.WriteLine( $"Crosshair passed {checks} checks" );
} );
