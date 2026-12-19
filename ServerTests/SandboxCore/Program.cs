using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

// Sandbox Core suite: the Sandbox patch hooks (Tools/SandboxCore/patches) behave as Docs/Team/SandboxUpdate.md
// "Patches" says, every listed mutant of them is caught, and Update-Sandbox Check accepts exactly the listed patches.
return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0, caught = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var root = typeof( Suite ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
	// Run from a HEAD export, the checks read the export, not the shared working tree.
	if ( File.Exists( Path.Combine( Environment.CurrentDirectory, "Code/Components/Ownable.cs" ) ) )
		root = Environment.CurrentDirectory;
	string Read( string path ) => File.ReadAllText( Path.Combine( root, path ) );
	var fixture = Path.Combine( root, "ServerTests/SandboxCore/Fixture" );
	var stubs = File.ReadAllText( Path.Combine( fixture, "Stubs.cs" ) );
	var ownableDriver = File.ReadAllText( Path.Combine( fixture, "Ownable.Driver.cs" ) );
	var lobbyDriver = File.ReadAllText( Path.Combine( fixture, "Lobby.Driver.cs" ) );
	var ownable = Read( "Code/Components/Ownable.cs" );
	var gameManager = Read( "Code/GameLoop/GameManager.cs" );
	var copyDriver = File.ReadAllText( Path.Combine( fixture, "Copy.Driver.cs" ) );
	var duplicator = Read( "Code/Weapons/ToolGun/Modes/Duplicator/DuplicatorTool.cs" );
	var wiringDriver = File.ReadAllText( Path.Combine( fixture, "Wiring.Driver.cs" ) );
	var wiring = Read( "Code/Signals/SignalSystem.Wiring.cs" );

	// Patch 0001: the real patched Ownable.cs.
	foreach ( var (pass, label) in Suite.RunFixture( "ownable", stubs, ownableDriver, ownable ) )
		Check( pass, "patch 0001: " + label );

	// Patch 0002: GameManager.OnHostInitialize and the patch's types, taken from the real file.
	foreach ( var (pass, label) in Suite.RunFixture( "lobby", stubs, lobbyDriver, Suite.LobbySource( gameManager ) ) )
		Check( pass, "patch 0002: " + label );

	// Patch 0003: DuplicatorTool.MakeCopy and the patch's types, taken from the real file.
	foreach ( var (pass, label) in Suite.RunFixture( "copy", stubs, copyDriver, Suite.CopySource( duplicator ) ) )
		Check( pass, "patch 0003: " + label );

	// Patch 0004: SignalSystem's wiring RPCs, WiringRefused and the patch's types, taken from the real file.
	foreach ( var (pass, label) in Suite.RunFixture( "wiring", stubs, wiringDriver, Suite.WiringSource( wiring ) ) )
		Check( pass, "patch 0004: " + label );

	// Mutants: each anchor must exist once in the real source, the mutant must compile, and a check must fail.
	// The name's first four characters say which patch (and so which source and fixture) it breaks.
	var mutants = new (string Name, string From, string To)[]
	{
		("0001 raised on clients", "if ( !Networking.IsHost || caller is null ) return false;", "if ( caller is null ) return false;"),
		("0001 revocable grant", "public bool Granted { get; private set; }", "public bool Granted { get; set; }"),
		("0001 asked for the owner too", "if ( owner is null || owner == caller ) return true;", "if ( owner is null ) return true;"),
		("0001 event never raised", "Scene?.RunEvent<IOwnableAccessEvents>( x => x.OnAccessDenied( e ) );", ";"),
		("0001 grants by default", "return e.Granted;", "return true;"),
		("0001 HasAccess skips the owner rule and hook", "return !ownable.IsValid() || ownable.CallerHasAccess( caller );", "return true;"),
		("0002 veto ignored", "if ( !e.Cancelled && !Networking.IsActive )", "if ( !Networking.IsActive )"),
		("0002 supplied config ignored", "Networking.CreateLobby( e.Config );",
			"Networking.CreateLobby( new Sandbox.Network.LobbyConfig() { Privacy = Sandbox.Network.LobbyPrivacy.Public, MaxPlayers = 32, Name = \"Sandbox\", DestroyWhenHostLeaves = false } );"),
		("0002 event never raised", "Scene.RunEvent<IHostLobbyEvents>( x => x.OnCreatingLobby( e ) );", ";"),
		("0002 revocable veto", "public bool Cancelled { get; private set; }", "public bool Cancelled { get; set; }"),
		("0003 veto ignored", "if ( e.Cancelled ) return;", ";"),
		("0003 event never raised", "Scene.RunEvent<IDuplicatorCopyEvents>( x => x.OnCopying( e ) );", ";"),
		("0003 raised on clients", "if ( Networking.IsHost && obj.IsValid() )", "if ( obj.IsValid() )"),
		("0003 scans with the held builder", "var scan = new LinkedGameObjectBuilder { RejectPlayers = true };", "var scan = builder;"),
		("0003 revocable veto", "public bool Cancelled { get; private set; }", "public bool Cancelled { get; set; }"),
		("0003 names the pointed-at child", "Target = obj.Root,", "Target = obj,"),
		("0004 link veto ignored", "if ( WiringRefused( source, target, true ) ) return;", "WiringRefused( source, target, true );"),
		("0004 set veto ignored", "if ( WiringRefused( source, target, connected ) ) return;", "WiringRefused( source, target, connected );"),
		("0004 unlink veto ignored", "if ( WiringRefused( source, target, false ) ) return;", "WiringRefused( source, target, false );"),
		("0004 event never raised", "source.Scene?.RunEvent<ISignalWiringEvents>( x => x.OnWiring( e ) );", ";"),
		("0004 raised on clients", "if ( !Networking.IsHost ) return false;", ";"),
		("0004 revocable veto", "public bool Cancelled { get; private set; }", "public bool Cancelled { get; set; }"),
		("0004 always says connecting", "Connecting = connecting", "Connecting = true"),
		("0004 ends swapped", "Source = source, Target = target", "Source = target, Target = source"),
		("0004 link asked after HasAccess",
			"if ( WiringRefused( source, target, true ) ) return; // DarkRP Next patch 0004\n\t\tif ( !source.GameObject.HasAccess( Rpc.Caller ) || !target.GameObject.HasAccess( Rpc.Caller ) ) return;",
			"if ( !source.GameObject.HasAccess( Rpc.Caller ) || !target.GameObject.HasAccess( Rpc.Caller ) ) return;\n\t\tif ( WiringRefused( source, target, true ) ) return;"),
		("0004 unlink asked after HasAccess",
			"if ( WiringRefused( source, target, false ) ) return; // DarkRP Next patch 0004\n\t\tif ( !source.GameObject.HasAccess( Rpc.Caller ) || !target.GameObject.HasAccess( Rpc.Caller ) ) return;",
			"if ( !source.GameObject.HasAccess( Rpc.Caller ) || !target.GameObject.HasAccess( Rpc.Caller ) ) return;\n\t\tif ( WiringRefused( source, target, false ) ) return;"),
	};
	foreach ( var m in mutants )
	{
		var patch = m.Name[..4];
		var source = patch switch { "0001" => ownable, "0002" => gameManager, "0003" => duplicator, _ => wiring };
		var from = source.Contains( "\r\n" ) ? m.From.Replace( "\n", "\r\n" ) : m.From;
		var at = source.IndexOf( from, StringComparison.Ordinal );
		Check( at >= 0 && source.IndexOf( from, at + 1, StringComparison.Ordinal ) < 0, $"mutant {m.Name}: its anchor is in the source exactly once" );
		var mutated = source[..at] + m.To + source[(at + from.Length)..];
		var rows = patch switch
		{
			"0001" => Suite.RunFixture( "ownable-mutant", stubs, ownableDriver, mutated ),
			"0002" => Suite.RunFixture( "lobby-mutant", stubs, lobbyDriver, Suite.LobbySource( mutated ) ),
			"0003" => Suite.RunFixture( "copy-mutant", stubs, copyDriver, Suite.CopySource( mutated ) ),
			_ => Suite.RunFixture( "wiring-mutant", stubs, wiringDriver, Suite.WiringSource( mutated ) ),
		};
		Check( rows.Any( r => !r.Pass ), $"mutant {m.Name} is caught" );
		caught++;
	}

	// Patch 0001 routes (U6-29 / D-55): every Sandbox ownership refusal on a host RPC reaches HasAccess, and so the hook.
	var sandbox = AccessRoutes.Load( root );
	var routeProblems = AccessRoutes.Problems( sandbox );
	Check( routeProblems.Count == 0, "patch 0001 routes:\n  " + string.Join( "\n  ", routeProblems ) );
	var routeMutants = new (string Name, string File, string From, string To)[]
	{
		("remover skips CanTarget", "Code/Weapons/ToolGun/Modes/RemoverTool.cs", "if ( !CanTarget( go ) ) return;", ";"),
		("CanTarget skips HasAccess", "Code/Weapons/ToolGun/ToolMode.cs", "=> !go.IsValid() || go.HasAccess( Rpc.Caller );", "=> go.IsValid();"),
		("physgun freeze refuses on its own owner check", "Code/Weapons/PhysGun/Physgun.cs", "if ( !CanFreeze( body ) || !AllowsGrab( body.GameObject ) ) return;",
			"if ( !CanFreeze( body ) || !AllowsGrab( body.GameObject ) ) return;\n\t\tif ( body.GetComponent<Ownable>()?.Owner != Rpc.Caller ) return;"),
		("dupe copy refuses on its own owner check", "Code/Weapons/ToolGun/Modes/Duplicator/DuplicatorTool.cs", "builder.AddConnected( obj );",
			"if ( obj.GetComponent<Ownable>()?.OwnedBy( Rpc.Caller.Id ) == false ) return;\n\t\tbuilder.AddConnected( obj );"),
		("inspector reads CallerHasAccess directly", "Code/GameLoop/GameManager.ContextMenu.cs", "SetPropBreakable( Prop prop, bool breakable )\n\t{\n\t\tif ( !prop.IsValid() || prop.IsProxy ) return;\n\t\tif ( !prop.GameObject.HasAccess( Rpc.Caller ) ) return;",
			"SetPropBreakable( Prop prop, bool breakable )\n\t{\n\t\tif ( !prop.IsValid() || prop.IsProxy ) return;\n\t\tif ( prop.GetComponent<Ownable>()?.CallerHasAccess( Rpc.Caller ) == false ) return;"),
	};
	foreach ( var m in routeMutants )
	{
		var from = sandbox[m.File].Contains( "\r\n" ) ? m.From.Replace( "\n", "\r\n" ) : m.From;
		var mutated = AccessRoutes.Mutate( sandbox, m.File, from, m.To );
		Check( AccessRoutes.Problems( mutated ).Count > 0, $"route mutant {m.Name} is caught" );
		caught++;
	}

	// H1-10: nothing in DarkRP Next reaches Sandbox's world save, and no new Sandbox route to it appears unreviewed.
	var saves = SaveRoutes.Load( root );
	var saveProblems = SaveRoutes.Problems( saves );
	Check( saveProblems.Count == 0, "H1-10 save routes:\n  " + string.Join( "\n  ", saveProblems ) );
	var saveMutants = new (string Name, string File, string Text)[]
	{
		("DarkRP Next loads a world", "Code/Roleplay/Server/SaveMutant.cs", "class M { void F() => SaveSystem.Current?.Load( \"x\" ); }"),
		("DarkRP Next mounts the save menu", "Code/Roleplay/Client/SaveMutant.razor", "<SaveMenu />"),
		("Sandbox grows a new save caller", "Code/GameLoop/SaveMutant.cs", "class M { void F() => SaveSystem.Current?.Save( \"x\" ); }"),
	};
	foreach ( var m in saveMutants )
	{
		var mutated = new Dictionary<string, string>( saves ) { [m.File] = m.Text };
		Check( SaveRoutes.Problems( mutated ).Count > 0, $"save mutant {m.Name} is caught" );
		caught++;
	}
	var commentOnly = new Dictionary<string, string>( saves ) { ["Code/Roleplay/Client/Note.cs"] = "// SaveSystem is unreachable\nclass N { }" };
	Check( SaveRoutes.Problems( commentOnly ).Count == 0, "H1-10: a comment naming SaveSystem is not a route" );

	// Update-Sandbox Check: exactly the listed patches pass, any other edit fails.
	checks += Suite.CheckScript( root, Check );

	Console.WriteLine( $"SandboxCore passed {checks} checks ({caught} mutants caught)" );
}

static class Suite
{
	// Compiles the stand-ins, the scenario driver and the Sandbox source under test, then runs Fixture.Run().
	internal static List<(bool Pass, string Label)> RunFixture( string name, params string[] sources )
	{
		var trees = sources.Select( s => CSharpSyntaxTree.ParseText( s, new CSharpParseOptions( LanguageVersion.Preview ) ) );
		var references = ((string)AppContext.GetData( "TRUSTED_PLATFORM_ASSEMBLIES" )).Split( Path.PathSeparator )
			.Select( p => MetadataReference.CreateFromFile( p ) );
		var compilation = CSharpCompilation.Create( name, trees, references, new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary ) );
		using var image = new MemoryStream();
		var emitted = compilation.Emit( image );
		if ( !emitted.Success )
		{
			var errors = emitted.Diagnostics.Where( d => d.Severity == DiagnosticSeverity.Error ).Take( 5 ).Select( d => d.ToString() );
			throw new Exception( $"{name}: the fixture does not compile:\n  " + string.Join( "\n  ", errors ) );
		}
		image.Position = 0;
		var context = new AssemblyLoadContext( name, isCollectible: true );
		try
		{
			var run = context.LoadFromStream( image ).GetType( "Fixture" ).GetMethod( "Run" );
			return (List<(bool, string)>)run.Invoke( null, null );
		}
		finally { context.Unload(); }
	}

	// The patched OnHostInitialize method wrapped in a stand-in GameManager, plus the patch 0002 types.
	internal static string LobbySource( string gameManager )
	{
		const string head = "void ISceneStartup.OnHostInitialize()";
		var start = gameManager.IndexOf( head, StringComparison.Ordinal );
		if ( start < 0 ) throw new Exception( "GameManager.cs has no ISceneStartup.OnHostInitialize" );
		var open = gameManager.IndexOf( '{', start );
		int depth = 0, end = open;
		for ( ; end < gameManager.Length; end++ )
		{
			if ( gameManager[end] == '{' ) depth++;
			else if ( gameManager[end] == '}' && --depth == 0 ) break;
		}
		var method = gameManager[start..(end + 1)];
		var marker = gameManager.IndexOf( "/// DarkRP Next patch 0002. Host only", StringComparison.Ordinal );
		if ( marker < 0 ) throw new Exception( "GameManager.cs has no patch 0002 types" );
		var types = gameManager[gameManager.LastIndexOf( "/// <summary>", marker, StringComparison.Ordinal )..];
		return "public sealed class GameManager : ISceneStartup\n{\n\tpublic Scene Scene { get; set; }\n\t" + method + "\n}\n" + types;
	}

	// The patched MakeCopy method wrapped in a stand-in DuplicatorTool (holder, held selection, what was kept and sent),
	// plus the patch 0003 types.
	internal static string CopySource( string duplicator )
	{
		const string head = "private void MakeCopy( GameObject obj, Transform selectionAngle, bool additive, int request )";
		var start = duplicator.IndexOf( head, StringComparison.Ordinal );
		if ( start < 0 ) throw new Exception( "DuplicatorTool.cs has no MakeCopy( obj, selectionAngle, additive, request )" );
		var open = duplicator.IndexOf( '{', start );
		int depth = 0, end = open;
		for ( ; end < duplicator.Length; end++ )
		{
			if ( duplicator[end] == '{' ) depth++;
			else if ( duplicator[end] == '}' && --depth == 0 ) break;
		}
		var method = duplicator[start..(end + 1)];
		var marker = duplicator.IndexOf( "/// DarkRP Next patch 0003. Host only", StringComparison.Ordinal );
		if ( marker < 0 ) throw new Exception( "DuplicatorTool.cs has no patch 0003 types" );
		var types = duplicator[duplicator.LastIndexOf( "/// <summary>", marker, StringComparison.Ordinal )..];
		return """
			public sealed class DuplicatorTool
			{
				public Scene Scene { get; set; }
				public NetworkInfo Network { get; } = new();
				internal LinkedGameObjectBuilder builder = new() { RejectPlayers = true };
				public readonly List<string> Held = new();
				public readonly List<string> Sent = new();
				void SetFullCopy( string json, DuplicationData dupe = null, int? request = null ) => Held.Add( json );
				void ReceiveCopy( string json, int request ) => Sent.Add( json );
				public void Copy( GameObject obj, bool additive ) => MakeCopy( obj, default, additive, 1 );

			""" + method + "\n}\n" + types;
	}

	// The patched wiring RPCs and the patch 0004 helper wrapped in a stand-in SignalSystem (the driver's other part
	// supplies ports and wires), plus the patch 0004 types.
	internal static string WiringSource( string wiring )
	{
		string Method( string head )
		{
			var start = wiring.IndexOf( head, StringComparison.Ordinal );
			if ( start < 0 ) throw new Exception( "SignalSystem.Wiring.cs has no " + head );
			var open = wiring.IndexOf( '{', start );
			int depth = 0, end = open;
			for ( ; end < wiring.Length; end++ )
			{
				if ( wiring[end] == '{' ) depth++;
				else if ( wiring[end] == '}' && --depth == 0 ) break;
			}
			return wiring[start..(end + 1)];
		}
		var methods = new[]
		{
			"internal static void ClearPort( Component component, string portId, bool isOutput )",
			"private static void UnlinkOnHost( WireInfo wire )",
			"private static void CreateLinkRpc( Component source, string outputId, Component target, string inputId )",
			"private static void SetConnectionRpc( Component source, string outputId, Component target, string inputId, bool connected )",
			"private static bool WiringRefused( Component source, Component target, bool connecting )",
		}.Select( Method );
		var marker = wiring.IndexOf( "/// DarkRP Next patch 0004. Host only", StringComparison.Ordinal );
		if ( marker < 0 ) throw new Exception( "SignalSystem.Wiring.cs has no patch 0004 types" );
		var types = wiring[wiring.LastIndexOf( "/// <summary>", marker, StringComparison.Ordinal )..];
		return "internal sealed partial class SignalSystem\n{\n\t" + string.Join( "\n\n\t", methods ) + "\n}\n" + types;
	}

	// Runs Tools/Update-Sandbox.ps1 Check in a temporary repository holding the four patched files, one unpatched
	// upstream file, the listed patches and a manifest for those five files.
	internal static int CheckScript( string root, Action<bool, string> check )
	{
		var count = 0;
		void Check( bool pass, string label ) { check( pass, "Update-Sandbox Check: " + label ); count++; }
		var files = new[] { "Code/Components/Ownable.cs", "Code/GameLoop/GameManager.cs", "Code/Weapons/ToolGun/Modes/Duplicator/DuplicatorTool.cs", "Code/Signals/SignalSystem.Wiring.cs", "Code/Components/ICarryEvent.cs" };
		var temp = Path.Combine( Path.GetTempPath(), "drn-sandboxcore-suite-" + Guid.NewGuid().ToString( "N" ) );
		try
		{
			string In( string path ) => Path.Combine( temp, path );
			void Copy( string path ) { Directory.CreateDirectory( Path.GetDirectoryName( In( path ) ) ); File.Copy( Path.Combine( root, path ), In( path ) ); }
			Copy( "Tools/Update-Sandbox.ps1" );
			var patches = Directory.GetFiles( Path.Combine( root, "Tools/SandboxCore/patches" ), "*.patch" ).Select( p => "Tools/SandboxCore/patches/" + Path.GetFileName( p ) ).ToArray();
			foreach ( var p in patches ) Copy( p );
			foreach ( var f in files ) Copy( f );
			var manifest = File.ReadAllLines( Path.Combine( root, "Tools/SandboxCore/upstream.manifest" ) )
				.Where( l => l.StartsWith( '#' ) || files.Any( f => l.EndsWith( "  " + f, StringComparison.Ordinal ) ) ).ToArray();
			Check( manifest.Count( l => !l.StartsWith( '#' ) ) == files.Length, "the manifest lists the five test files" );
			File.WriteAllLines( In( "Tools/SandboxCore/test.manifest" ), manifest );
			Run( temp, "git", "init -q" );

			int Sandbox( out string output ) => Run( temp, "powershell.exe",
				$"-NoProfile -ExecutionPolicy Bypass -File \"{In( "Tools/Update-Sandbox.ps1" )}\" -Manifest \"{In( "Tools/SandboxCore/test.manifest" )}\" -Source \"{In( "no-steam" )}\"", out output );
			void Expect( bool pass, string label )
			{
				var code = Sandbox( out var output );
				Check( pass ? code == 0 : code != 0, label + (pass ? " passes" : " fails") + $" (exit {code}){(code == 0 == pass ? "" : ":\n" + output)}" );
			}
			void Edit( string path, Func<string, string> change ) => File.WriteAllText( In( path ), change( File.ReadAllText( In( path ) ) ) );
			var saved = files.ToDictionary( f => f, f => File.ReadAllBytes( In( f ) ) );
			void Restore() { foreach ( var (f, bytes) in saved ) File.WriteAllBytes( In( f ), bytes ); }

			Expect( true, $"upstream plus the {patches.Length} listed patches" );
			Edit( "Code/Components/Ownable.cs", s => s.Replace( "Tracks the current owner of this object.", "Tracks the owner." ) );
			Expect( false, "an edit outside a patch" );
			Restore();
			Edit( "Code/Components/Ownable.cs", s => s.Replace( "public void Grant() => Granted = true;", "public void Grant() => Granted = !Granted;" ) );
			Expect( false, "an edit inside a patched hunk" );
			Restore();
			Edit( "Code/Components/ICarryEvent.cs", s => s + "\r\n// edited\r\n" );
			Expect( false, "an edit to an unpatched Sandbox file" );
			Restore();
			Run( temp, "git", "apply -R --whitespace=nowarn \"Tools/SandboxCore/patches/0001-ownable-access-hook.patch\"" );
			Expect( false, "a listed patch that is not applied" );
			Restore();
			var lobby = In( "Tools/SandboxCore/patches/0002-host-lobby-hook.patch" );
			File.Move( lobby, lobby + ".off" );
			Expect( false, "a patched file whose patch is not listed" );
			File.Move( lobby + ".off", lobby );
			File.WriteAllText( In( "Code/Components/Extra.cs" ), "// not upstream\r\n" );
			Expect( false, "a file added to the Sandbox code area" );
			File.Delete( In( "Code/Components/Extra.cs" ) );
			Expect( true, "the restored tree" );

			// R-69: the Steam package stamp. The same package as the manifest: no warning. Another one: Check still
			// passes, and its [sandbox] line (which PreReport shows) carries the same-day Apply warning.
			var recorded = manifest.Select( l => System.Text.RegularExpressions.Regex.Match( l, @"package sha256 ([0-9a-f]{64})" ) ).First( x => x.Success ).Groups[1].Value;
			var stamp = In( "no-steam/.bin/package.facepunch.sandbox.sha256" );
			Directory.CreateDirectory( Path.GetDirectoryName( stamp ) );
			const string warning = "WARNING: Steam has a newer Sandbox upstream";
			File.WriteAllBytes( stamp, Convert.FromHexString( recorded ) );
			var same = Sandbox( out var sameOut );
			Check( same == 0 && !sameOut.Contains( warning ), "R-69: the manifest's own package raises no warning" );
			var newer = Convert.FromHexString( recorded );
			newer[0] ^= 0xff;
			File.WriteAllBytes( stamp, newer );
			var changed = Sandbox( out var changedOut );
			Check( changed == 0 && changedOut.Split( '\n' ).Any( l => System.Text.RegularExpressions.Regex.IsMatch( l, @"^\[sandbox\] \d+ edited" ) /* the line PreReport shows */ && l.Contains( warning ) && l.Contains( "Update-Sandbox -Mode Apply" ) && l.Contains( Convert.ToHexString( newer ).ToLowerInvariant()[..12] ) ),
				"R-69: a newer Steam package warns on the [sandbox] line, names it and asks for Apply, and Check still passes" + (changed == 0 ? "" : ":\n" + changedOut) );
		}
		finally
		{
			try { Directory.Delete( temp, true ); } catch { }
		}
		return count;
	}

	static int Run( string dir, string exe, string args ) => Run( dir, exe, args, out _ );
	static int Run( string dir, string exe, string args, out string output )
	{
		var info = new ProcessStartInfo( exe, args ) { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
		info.Environment.Remove( "GIT_LITERAL_PATHSPECS" );
		using var p = Process.Start( info );
		var stdout = p.StandardOutput.ReadToEndAsync();
		var stderr = p.StandardError.ReadToEndAsync();
		p.WaitForExit();
		output = stdout.Result + stderr.Result;
		return p.ExitCode;
	}
}
