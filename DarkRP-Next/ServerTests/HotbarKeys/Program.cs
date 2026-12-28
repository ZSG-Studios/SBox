// U2-26: a rebound bar switch or manage key is the one the hotbar answers to, and the old one stops.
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

	Connection.Local = new Connection { SteamId = new SteamIdValue { Value = 76561198000000004 } };
	Game.ActiveScene = new Scene();
	void Hold( params string[] keys )
	{
		Input.Held.Clear();
		foreach ( var key in keys ) Input.Held.Add( key );
	}
	bool Rebind( DrnControl control, DrnChord chord )
	{
		var draft = DrnPlayerSettings.Begin( () => true );
		var saved = draft.SetChord( control, chord ) && DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved;
		DrnPlayerSettings.Cancel( draft );
		return saved;
	}

	for ( var bar = 0; bar < 3; bar++ )
	{
		var control = Bar.BarControl( bar );
		var digit = (bar + 1).ToString();
		Hold( "ALT", digit );
		Check( DrnControls.Pressed( control ), $"Alt+{digit} switches to bar {digit} by default" );
		Hold( digit );
		Check( !DrnControls.Pressed( control ), $"a plain {digit} is not a bar switch" );

		// A bar switch takes Alt plus a digit, or Off: nothing else is offered in Settings.
		Check( !Rebind( control, new DrnChord( "K", false ) ), $"bar {digit} refuses a plain letter" );
		var other = (bar + 5).ToString();
		Check( Rebind( control, new DrnChord( other, true ) ), $"bar {digit} rebinds to Alt+{other}" );
		Hold( "ALT", other );
		Check( DrnControls.Pressed( control ), $"Alt+{other} now switches to bar {digit}" );
		Hold( "ALT", digit );
		Check( !DrnControls.Pressed( control ), $"Alt+{digit} no longer does" );
		Hold( other );
		Check( !DrnControls.Pressed( control ), "the digit alone still does not" );
		InputFocus.Current = new TextEntry();
		Hold( "ALT", other );
		Check( !DrnControls.Pressed( control ), "typing switches nothing" );
		InputFocus.Current = null;
		Check( Rebind( control, DrnChord.Off ), $"bar {digit} can be turned off" );
		Check( !DrnControls.Pressed( control ), "Off switches nothing" );
		Check( Rebind( control, new DrnChord( digit, true ) ), "and put back" );
	}

	Hold( "H" );
	Check( Bar.ManageKey() == "H" && Bar.ManageHeld(), "H manages the hotbars by default" );
	Check( Rebind( DrnControl.HotbarManage, new DrnChord( "K", false ) ), "the manage key rebinds to K" );
	Hold( "H" );
	Check( Bar.ManageKey() == "K" && !Bar.ManageHeld(), "H stops managing" );
	Hold( "K" );
	Check( Bar.ManageHeld(), "K manages" );
	Check( Rebind( DrnControl.HotbarManage, DrnChord.Off ) && Bar.ManageKey() is null && !Bar.ManageHeld(), "Off leaves no manage key" );

	Console.WriteLine( $"HotbarKeys passed {checks} checks" );
} );
