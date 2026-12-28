// The arrival screen a joined client keeps until it has a body. Runs the real DrnArrival.cs.
// Not covered: the real view's layout and the engine's own loading overlay above it.
global using Sandbox;
global using Sandbox.UI;
using DarkRPNext.Client;

var count = 0;
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }

return GuardedRunner.Run( () =>
{
	var w = New();
	Check( w.Shown, "a joining client with no body gets the screen" );
	var screen = w.Screen;
	var panel = (ScreenPanel)screen.All.Single();
	var view = (DrnJoiningView)panel.Root.Children.Single();
	Check( panel.ZIndex == 500 && view.Arriving && view.UseWordmark && view.Style.PointerEvents == PointerEvents.None, "it shows the arriving view and takes no input" );
	Check( screen.Flags.HasFlag( GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked ), "the screen is never saved or networked" );
	w.Load();
	Check( w.Scene.Objects.Count == 1, "a second load event adds no second screen" );
	w.Run( 19 );
	Check( w.Shown, "it stays while there is no body" );
	Player.Local = new() { Scene = w.Scene };
	w.System.Tick();
	Check( !w.Shown, "it goes as soon as the player has a body and a complete HUD" );
	Player.Local = null;
	w.Load();
	Check( !w.Shown, "it never comes back in the same scene" );

	w = New();
	LoadingScreen.IsVisible = true;
	w.Run( 60 );
	Check( w.Shown, "time under the engine overlay does not count" );
	LoadingScreen.IsVisible = false;
	w.Run( 19 );
	Check( w.Shown, "the limit starts when the screen can be seen" );
	w.Run( 2 );
	Check( !w.Shown && Log.Warnings.Count == 1, "it gives up after twenty visible seconds and says so" );

	w = New();
	Player.Local = new() { Scene = new Scene() };
	w.System.Tick();
	Check( w.Shown, "a body left in the old scene does not count" );
	Player.Local = new() { Scene = w.Scene, Active = false };
	w.System.Tick();
	Check( w.Shown, "a disabled body does not count" );

	w = New();
	DrnHudMount.HudComplete = false;
	Player.Local = new() { Scene = w.Scene };
	w.System.Tick();
	w.Run( 1 );
	Check( w.Shown, "it stays while the HUD waits for its first values" );
	DrnHudMount.HudComplete = true;
	w.System.Tick();
	Check( !w.Shown, "it goes when the HUD is complete" );

	w = New();
	DrnHudMount.HudComplete = false;
	Player.Local = new() { Scene = w.Scene };
	w.System.Tick();
	w.Run( 3 );
	Check( w.Shown, "an incomplete HUD still holds it after three seconds" );
	w.Run( 2 );
	Check( !w.Shown && Log.Warnings.Count == 0, "a HUD that stays incomplete holds it for four seconds at most" );

	w = New( load: false );
	DrnHudMount.HudComplete = false;
	Player.Local = new() { Scene = w.Scene };
	w.Load();
	Check( w.Shown, "a player who already has a body gets it while the HUD is incomplete" );

	w = New();
	Game.IsOnMenu = true;
	w.System.Tick();
	Check( !w.Shown, "returning to the menu removes it" );
	Game.IsOnMenu = false;

	w = New();
	var left = w.Screen;
	w.System.Dispose();
	Check( left.IsDestroyed, "destroying the scene removes it" );

	ScreenPanel.NotReady = true;
	w = New();
	var late = (ScreenPanel)w.Screen.All.Single();
	ScreenPanel.NotReady = false;
	w.System.Tick(); w.System.Tick();
	Check( late.Root.Children.Count == 1, "a panel that is not ready yet is mounted once on a later frame" );

	NoScreen( "the host", () => Networking.IsClient = false );
	NoScreen( "the dedicated server", () => Application.IsDedicatedServer = true );
	NoScreen( "the main menu", () => Game.IsOnMenu = true );
	NoScreen( "the editor scene", null, editor: true );
	NoScreen( "a player who already has a body and a complete HUD", null, body: true );
	var other = New( load: false );
	other.Load( new Scene() );
	Check( !other.Shown, "no screen for another scene's load" );

	Console.WriteLine( $"Arrival passed {count} checks" );
} );

void NoScreen( string who, Action setup, bool editor = false, bool body = false )
{
	var w = New( load: false, setup: setup, editor: editor );
	if ( body ) Player.Local = new() { Scene = w.Scene };
	w.Load();
	Check( w.Scene.Objects.Count == 0, $"no screen for {who}" );
}

World New( bool load = true, Action setup = null, bool editor = false )
{
	Application.IsDedicatedServer = false; Networking.IsClient = true; Game.IsOnMenu = false;
	LoadingScreen.IsVisible = false; Player.Local = null; Log.Warnings.Clear(); DrnHudMount.HudComplete = true;
	setup?.Invoke();
	var scene = Game.ActiveScene = new Scene { IsEditor = editor };
	var world = new World( scene, new DrnArrival( scene ) );
	if ( load ) world.Load();
	return world;
}

sealed record World( Scene Scene, DrnArrival System )
{
	public GameObject Screen => Scene.Objects.LastOrDefault( o => !o.IsDestroyed );
	public bool Shown => Screen is not null;
	public void Load( Scene loaded = null ) => ((ISceneLoadingEvents)System).AfterLoad( loaded ?? Scene );
	public void Run( int seconds ) { for ( var i = 0; i < seconds; i++ ) { Clock.Now += 1; System.Tick?.Invoke(); } }
}
