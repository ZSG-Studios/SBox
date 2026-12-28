var count = 0;
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }

return GuardedRunner.Run( () =>
{
	Probe Press( bool workspace, bool home = true, bool moving = false, bool pressed = true )
	{
		var probe = new Probe { workspaceVisit = workspace ? new object() : null, atHome = home, Moving = moving };
		DrnMenuKeys.Pressed = pressed;
		DrnMenuKeys.Toggles = 0;
		probe.HandleShortcut();
		return probe;
	}
	Press( workspace: true );
	Check( DrnMenuKeys.Toggles == 1, "the menu key closes the menu from a Build page" );
	var held = Press( workspace: true, pressed: false );
	Check( DrnMenuKeys.Toggles == 0 && held.WorkspaceFrames == 1, "without it the Build page keeps the frame" );
	Press( workspace: true, moving: true );
	Check( DrnMenuKeys.Toggles == 0, "typing, chat or a moving focus keeps the menu open" );
	Press( workspace: false );
	Check( DrnMenuKeys.Toggles == 1, "Home still closes once, not twice" );
	Console.WriteLine( $"MenuKey passed {count} checks" );
} );

public partial class Probe
{
	public object workspaceVisit;
	public bool atHome, Moving;
	public object Scene = new();
	public int WorkspaceFrames;
	private bool HomeInputMoving( object destination ) => Moving;
	private bool HandleWorkspace()
	{
		if ( workspaceVisit == null ) return false;
		WorkspaceFrames++;
		return true;
	}
}

static class DrnMenuKeys
{
	public static bool Pressed;
	public static int Toggles;
	public static bool TryToggle( object scene, Probe guide )
	{
		if ( Pressed ) Toggles++;
		return Pressed;
	}
}
