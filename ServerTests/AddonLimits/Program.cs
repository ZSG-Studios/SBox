using System.Diagnostics;
using System.Reflection;
using DarkRPNext;

// With a step name: one server start on the folder given. Without: every step in order, each in a new process.
if ( args.Length == 2 )
{
	FileSystem.Data = new( args[1] );
	Game.ActiveScene = new Scene();
	_ = new DrnAddonLimitWriter( Game.ActiveScene );
	try { Steps.All[args[0]](); }
	catch ( Exception e ) { Console.WriteLine( $"FAIL {args[0]}: {e.Message}\n  log: {string.Join( "\n  log: ", Log.Lines )}" ); return 1; }
	Console.WriteLine( $"ok   {args[0]} ({Steps.Checks} checks)" );
	return 0;
}

var root = Path.Combine( AppContext.BaseDirectory, "made-up-data" );
if ( Directory.Exists( root ) ) Directory.Delete( root, true );
var failed = 0;
foreach ( var step in Steps.All.Keys )
{
	// "import/2 ..." runs on the data "import/1 ..." left behind.
	var folder = Path.Combine( root, step.Split( '/' )[0] );
	Directory.CreateDirectory( folder );
	using var start = Process.Start( new ProcessStartInfo( Environment.ProcessPath,
		// Started as "dotnet AddonLimits.dll" the process is dotnet, which needs the DLL again.
		Path.GetFileNameWithoutExtension( Environment.ProcessPath ) == "dotnet" ? [typeof( Steps ).Assembly.Location, step, folder] : [step, folder] ) );
	start.WaitForExit();
	if ( start.ExitCode != 0 ) failed++;
}
Console.WriteLine( failed == 0 ? $"AddonLimits passed all {Steps.All.Count} starts" : $"AddonLimits FAILED {failed} of {Steps.All.Count} starts" );
return failed == 0 ? 0 : 1;

static class Steps
{
	internal static int Checks;
	static readonly PropertyInfo old = typeof( DrnAddonLimits ).GetProperty( "ExtenderSettings", BindingFlags.NonPublic | BindingFlags.Static );

	static void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		Checks++;
	}

	static SafeguardHost Ledger => Game.ActiveScene.Ledger;
	static StackPolicy Stack => StackServerHost.Now;
	static BlueprintPolicy Blueprint => BlueprintPolicy.Current();
	static void Frame( double seconds = 0.02 ) { RealTime.NowDouble += seconds; Game.ActiveScene.Frame(); }

	// As the Extender wrote it.
	static void Old( params (string Id, string Value)[] pairs ) =>
		old.SetValue( null, string.Join( "&", pairs.Select( p => $"{Uri.EscapeDataString( p.Id )}={Uri.EscapeDataString( p.Value )}" ) ) );

	static void Set( string id, string value ) =>
		Check( DrnAddonLimits.TrySet( id, value, out _, out _, out var error ), $"{id} = '{value}' is saved ({error})" );

	static string Refused( string id, string value ) =>
		DrnAddonLimits.TrySet( id, value, out _, out _, out var error ) ? throw new Exception( $"{id} = '{value}' was accepted" ) : error;

	static DrnStaffAddonSetting Seen( string id ) => DrnAddonLimits.View().Rows.FirstOrDefault( r => r.Id == id );
	static int Logged( string part ) => Log.Lines.Count( l => l.Contains( part ) );

	static readonly (string, string)[] Sample =
	[
		("stack.max_per_stack", "12"), ("stack.stacks_per_minute", "lots"), ("blueprint.paste_cooldown", "2.5"), ("blueprint.original_position", "off"),
		("blueprint.max_objects", "-4"), ("safeguard.maxthrowspeed", "3000"), ("safeguard.freezethrowabove", "4000"), ("safeguard.picking", "0"),
		("safeguard.pushspeed", "99999"), ("circuit.web_anyone", "1"), ("circuit.health.wire", "5"), ("someone.else", "a=b&c")
	];

	internal static readonly Dictionary<string, Action> All = new()
	{
		["import/1 first start takes the old values over"] = () =>
		{
			var attribute = old.GetCustomAttribute<ConVarAttribute>();
			Check( attribute is { Name: "extender_settings_data", Flags: ConVarFlags.Protected | ConVarFlags.Saved | ConVarFlags.Hidden }, "declared under the Extender's name and flags" );
			Old( Sample );
			var before = old.GetValue( null );
			Frame();
			Check( Stack.MaxPerStack == 12 && Blueprint.PasteCooldown == 2.5f && !Blueprint.AllowOriginalPosition, "Stack and Blueprint have the old values" );
			Check( Ledger.Physics.Rules is { MaxThrowSpeed: 3000, FreezeThrowAbove: 4000 } && !Ledger.LockPicking, "Safeguard too, the two throw speeds in the order that fits" );
			Check( Stack.MaxStacksPerMinute == 30 && Blueprint.MaxObjects == 500 && Ledger.Physics.Rules.PushSpeed == 40, "an unusable value leaves the add-on's default" );
			for ( var i = 0; i < 500; i++ ) Frame();
			Check( Logged( "stack.stacks_per_minute" ) == 1 && Logged( "blueprint.max_objects" ) == 1 && Logged( "safeguard.pushspeed" ) == 1 && Logged( "Warning" ) == 3, "one log line for each unusable value and none for the removed features" );
			Check( Logged( "took over 6" ) == 1 && Equals( old.GetValue( null ), before ), "the import is logged once; the old text is unchanged" );
			Check( Seen( "stack.max_per_stack" ) is { Value: "12", Default: "50" } && Seen( "blueprint.paste_cooldown" ) is { Value: "2.5", Default: "1" }
				&& Seen( "safeguard.picking" ) is { Value: "0", Default: "1" } && Seen( "stack.stacks_per_minute" ) is { Value: null, Default: "30" }, "the page shows the values and the add-ons' own defaults" );
			Check( !DrnAddonLimits.View().Rows.Any( r => r.Id.StartsWith( "circuit." ) || r.Id.StartsWith( "someone." ) ), "nothing of the removed features" );
			Set( "stack.max_per_stack", "20" );
			Set( "blueprint.paste_cooldown", "" );
		},
		["import/2 second start keeps what staff changed"] = () =>
		{
			Old( Sample );
			Frame();
			Check( Stack.MaxPerStack == 20 && Seen( "stack.max_per_stack" ).Value == "20", "the changed limit is not overwritten by the old one" );
			Check( Blueprint.PasteCooldown == 1f && Seen( "blueprint.paste_cooldown" ).Value is null, "a limit staff cleared stays cleared" );
			Check( !Blueprint.AllowOriginalPosition && Ledger.Physics.Rules.MaxThrowSpeed == 3000, "the rest of the import is still there" );
			Check( Logged( "took over" ) == 0 && Log.Lines.Count == 0, "no second import, no old warnings" );
		},
		["import/3 a start without the old text"] = () =>
		{
			Frame();
			Check( Stack.MaxPerStack == 20 && !Ledger.LockPicking, "our own store is enough" );
		},
		["late/1 no old text writes nothing"] = () =>
		{
			Frame();
			Check( Stack.MaxPerStack == 50 && !FileSystem.Data.FindFile( "", "*", true ).Any(), "add-on defaults, no file" );
		},
		["late/2 an old text that turns up later is taken over"] = () =>
		{
			Old( ("stack.max_per_stack", "7") );
			Frame();
			Check( Stack.MaxPerStack == 7 && FileSystem.Data.FindFile( "", "*.limits", true ).Any(), "imported and saved" );
		},
		["busy another server still holds the data folder"] = () =>
		{
			DrnWriterLock.Free = false;
			Old( ("stack.max_per_stack", "7") );
			Frame();
			for ( var i = 0; i < 3; i++ ) Frame( 6 );
			Check( Stack.MaxPerStack == 7 && Logged( "not saved yet" ) == 1 && Logged( "took over" ) == 0, "the values count at once, one line in the log" );
			Check( Refused( "stack.max_per_stack", "9" ) == "That couldn't be saved." && Stack.MaxPerStack == 7, "a change that can't be saved is refused" );
			DrnWriterLock.Free = true;
			Frame( 6 );
			Check( Logged( "took over 1" ) == 1, "saved once the folder is free" );
			Set( "stack.max_per_stack", "9" );
			Frame();
			Check( Stack.MaxPerStack == 9, "and then staff can change it" );
		},
		["damaged/1 two saves"] = () => { Frame(); Set( "stack.max_per_stack", "8" ); Set( "stack.max_per_stack", "9" ); },
		["damaged/2 one damaged save falls back to the other"] = () =>
		{
			FileSystem.Data.WriteAllText( FileSystem.Data.FindFile( "", "0.limits", true ).Single(), "broken" );
			Old( ("stack.max_per_stack", "7") );
			Frame();
			Check( Stack.MaxPerStack == 8 && Logged( "took over" ) == 0, "the save before it counts, not the old text" );
		},
		["damaged/3 an unreadable store is never overwritten"] = () =>
		{
			var files = FileSystem.Data.FindFile( "", "*.limits", true ).ToArray();
			foreach ( var file in files ) FileSystem.Data.WriteAllText( file, "broken" );
			Old( ("stack.max_per_stack", "7") );
			Frame();
			Frame( 6 );
			Check( Stack.MaxPerStack == 50 && Logged( "can't be read" ) == 1, "defaults, no import over it, one line" );
			Check( Refused( "stack.max_per_stack", "9" ) == "That couldn't be saved." && files.Length == 2 && files.All( f => FileSystem.Data.ReadAllText( f ) == "broken" ), "and no change is written" );
		},
		["staff/1 checks and live effect"] = () =>
		{
			Check( Refused( "stack.max_per_stack", "5" ) == "That setting can't be changed.", "nothing can be set before the add-on is there" );
			Frame();
			Check( Refused( "circuit.web_anyone", "1" ) == "That setting can't be changed." && Refused( null, "1" ) == "That setting can't be changed.", "unknown ids" );
			foreach ( var bad in new[] { "abc", "-1", "1.5", "NaN", "1e99", new string( '9', 300 ) } )
				Check( Refused( "stack.max_per_stack", bad ) == "Use a whole number from 0 to 1000000000.", $"refused: {bad}" );
			Check( Refused( "safeguard.maxthrowspeed", "49" ) == "Use a whole number from 50 to 10000." && Refused( "safeguard.picking", "2" ) == "Use 1 for on or 0 for off.", "Safeguard's own bounds" );
			Check( Refused( "safeguard.maxthrowspeed", "2600" ).StartsWith( "The freeze speed" ), "a speed cap above the freeze speed" );

			Set( "stack.max_per_stack", " 25 " );
			Set( "blueprint.paste_cooldown", "0.1" );
			Set( "safeguard.pushspeed", "90" );
			Frame();
			Check( Stack.MaxPerStack == 25 && Blueprint.PasteCooldown == 0.1f && Ledger.Physics.Rules.PushSpeed == 90, "each change counts in the next frame" );

			var writes = Ledger.Writes;
			for ( var i = 0; i < 100; i++ ) Frame();
			Check( Ledger.Writes == writes, "Safeguard's rules are not written again without a change" );
			Ledger.SetSavedRule( "PushSpeed", 70 );
			Set( "safeguard.surfspeed", "80" );
			Frame();
			Check( Ledger.Physics.Rules is { PushSpeed: 70, SurfSpeed: 80 }, "a rule staff changed until the restart survives another saved change" );

			StackServerHost.Now = new();
			Blueprint.Reset();
			Frame();
			Check( Stack.MaxPerStack == 25 && Blueprint.PasteCooldown == 0.1f, "a script reload that puts the defaults back is undone in one frame" );
			DrnAddonLimits.Settings = new();
			Frame();
			Check( Ledger.Physics.Rules.PushSpeed == 90, "after a settings reload the saved limits go over them again" );
			Game.ActiveScene.Ledger = new();
			Frame();
			Check( Ledger.Physics.Rules is { PushSpeed: 90, SurfSpeed: 80 }, "a new map's ledger gets them too" );

			Set( "stack.max_per_stack", "" );
			Set( "safeguard.pushspeed", "" );
			Frame();
			Check( Stack.MaxPerStack == 50 && Ledger.Physics.Rules.PushSpeed == 40, "an empty box gives the add-on's default back" );
			Stack.MaxPerStack = 33;
			Frame();
			Check( Stack.MaxPerStack == 33, "a limit nobody set is left alone" );
			Set( "stack.max_total_server", "900" );
		},
		["staff/2 after a crash"] = () =>
		{
			Frame();
			Check( Stack.MaxTotalPropsServer == 900 && Ledger.Physics.Rules.SurfSpeed == 80 && Stack.MaxPerStack == 50, "changes were on disk at once: the last start never shut down cleanly" );
		},
		["sharing/1 a saved sharing limit"] = () =>
		{
			Frame();
			Set( "safeguard.limit", "20" );
			Frame();
			Check( Ledger.Limit == 20, "used while sharing is on" );
		},
		["sharing/2 the server settings turned sharing off"] = () =>
		{
			Ledger.Limit = 0;
			Frame();
			Check( Ledger.Limit == 0 && Logged( "prop sharing is off" ) == 1, "stays off, one line" );
		},
		["client nothing happens off a dedicated server"] = () =>
		{
			Application.IsDedicatedServer = false;
			Old( ("stack.max_per_stack", "7") );
			Frame();
			Check( Stack.MaxPerStack == 50 && !FileSystem.Data.FindFile( "", "*", true ).Any(), "defaults, no file" );
		}
	};
}
