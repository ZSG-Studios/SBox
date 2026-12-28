// R-38: one left column for the objective, Activities' chips and the party card. It takes no input, steps aside under the C
// menu, stays above the vitals card and starts at the screen-edge margin.
using System.Text.RegularExpressions;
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
	string Ui( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "ui", name ) );

	var stack = new DrnLeftStack();
	Check( stack.Style.PointerEvents == PointerEvents.None, "the column takes no pointer input" );

	stack.Tick();
	Check( !stack.HasClass( "covered" ), "shown while no menu is up" );
	SpawnMenuHost.IsOpen = true;
	stack.Tick();
	Check( !stack.HasClass( "covered" ), "shown under the Q menu" );
	SpawnMenuHost.Mode = new ContextMenuHost();
	stack.Tick();
	Check( stack.HasClass( "covered" ), "hidden under the C menu" );
	SpawnMenuHost.IsOpen = false;
	stack.Tick();
	Check( !stack.HasClass( "covered" ), "back once the C menu closes" );

	var sheet = Ui( "DrnLeftStack.scss" );
	foreach ( var rule in new[] { "position: absolute;", "flex-direction: column;", "gap: $drn-hud-pad;", "overflow: hidden;", "pointer-events: none;", "top: $drn-hud-edge;" } )
		Check( sheet.Contains( rule ), "the column is one stacked flow: " + rule );
	// 55 % of the height from the top; the vitals card stays inside the bottom 45 % (notes in DrnLeftStack.cs).
	Check( Regex.IsMatch( sheet, @"max-height: 55%;" ), "the column stops above the vitals card" );

	var mount = Ui( "DrnHudMount.World.cs" );
	var order = Regex.Matches( mount, @"ReconcileHint\(ref (\w+), leftStack, true\);" ).Select( m => m.Groups[1].Value ).ToList();
	Check( order.SequenceEqual( new[] { "objective", "mailMark", "party", "voiceCard" } ), "in the column, top to bottom: " + string.Join( ", ", order ) );

	Console.WriteLine( $"HudLeftStack passed {checks} checks" );
} );

namespace Sandbox
{
	public static class SpawnMenuHost
	{
		public static bool IsOpen;
		public static object Mode = new();
		public static object GetActiveMode() => Mode;
	}
	public sealed class ContextMenuHost { }
}

namespace Sandbox.UI
{
	public enum PointerEvents { All, None }
	public sealed class Styles { public PointerEvents? PointerEvents; }
	public sealed class StyleSheets { public void Load( string path ) { } }
	public class Panel
	{
		public readonly Styles Style = new();
		public readonly StyleSheets StyleSheet = new();
		private readonly HashSet<string> classes = new();
		public bool HasClass( string name ) => classes.Contains( name );
		public void SetClass( string name, bool on ) { if ( on ) classes.Add( name ); else classes.Remove( name ); }
		public bool IsValid() => true;
		public virtual void Tick() { }
	}
}
