using System.Text.RegularExpressions;

// Places & NPCs pins (B-32 f885e1e, e33831e, 4500de3, ae6b5b9), read as source because each is engine-bound: a business
// NPC greets only the living player in front (100 degrees, 180 units, 96 up or down), privately through Rpc.FilterInclude
// and never the engine speech panel, with lines of at most 96 characters; the City's ATM list leaves out the teller desk
// ATM; the post system has no legacy greeter stand-down left.
static class Greetings
{
	static string Read( string root, string file ) => File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules/Npcs", file ) ).ReplaceLineEndings( "\n" );

	static string Body( string src, string start )
	{
		var a = src.IndexOf( start, StringComparison.Ordinal );
		if ( a < 0 ) return "";
		var b = src.IndexOf( "\n\t}", a, StringComparison.Ordinal );
		return b < 0 ? src[a..] : src[a..b];
	}

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var i = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check, string root )
	{
		var npc = Read( root, "Shared/DrnBusinessNpc.cs" );
		check( npc.Contains( "public float GreetDistance { get; set; } = 180f;" ) && npc.Contains( "private const float FrontAngle = 100f;" ),
			"greeting: within 180 units and a 100 degree angle from the NPC's facing" );
		check( InOrder( Body( npc, "private GameObject NearestCustomer()" ), "if ( !(GreetDistance > 0f) ) return null;",
				"var cosFront = MathF.Cos( FrontAngle * MathF.PI / 180f );", "if ( !player.IsValid() || !player.Active || player.Health <= 0 ) continue;",
				"if ( MathF.Abs( offset.z ) > 96f ) continue;", "if ( distance > GreetDistance || distance >= bestDistance ) continue;",
				"if ( distance > 1f && Vector3.Dot( flat / distance, facing ) < cosFront ) continue;" ),
			"greeting: only the nearest living player in front of the NPC, in range, on the same floor" );
		check( InOrder( Body( npc, "private void Greet( GameObject who )" ), "if ( string.IsNullOrWhiteSpace( line ) || line.Length > 96 ) return;",
				"since < RegreetSeconds ) return;", "if ( who.Components.Get<Player>()?.Network.Owner is not { } owner || !Connection.All.Contains( owner ) ) return;",
				"using ( Rpc.FilterInclude( owner ) ) SendGreeting( line );" ),
			"greeting: at most 96 characters, not repeated too soon, sent only to the greeted player (Rpc.FilterInclude)" );
		check( npc.Contains( "[Rpc.Broadcast( NetFlags.HostOnly )]\n\tprivate void SendGreeting( string line )" )
			&& Body( npc, "private void SendGreeting( string line )" ).Contains( "if ( Application.IsDedicatedServer || string.IsNullOrWhiteSpace( line ) || line.Length > 96 ) return;" ),
			"greeting: only the host sends it; a client drops a blank or over-long line" );
		check( !Regex.IsMatch( npc, @"Speech\s*\??\.\s*TrySay|\bTrySay\s*\(" ), "greeting: never through the engine speech panel (Speech.TrySay)" );
		var defaults = Body( npc, "public static string DefaultGreeting( string role ) => role switch" );
		var lines = Regex.Matches( defaults, @"=> ""([^""]*)""" ).Select( m => m.Groups[1].Value ).ToArray();
		check( lines.Length >= 8 && lines.All( l => l.Length <= 96 ) && defaults.Contains( "_ => \"\"" ),
			$"greeting: every default line fits 96 characters and an unknown role says nothing ({lines.Length} lines)" );

		var places = Read( root, "Shared/DrnPlaces.cs" );
		check( places.Contains( "DrnAtm.In( scene ).Where( x => x.GameObject.Parent?.Components.Get<DrnNpcPost>() is null )" ),
			"places: the City's ATM list leaves out the teller desk ATM (its parent is an NPC post)" );

		var system = Read( root, "Shared/DrnNpcPostsSystem.cs" );
		check( !system.Contains( "LegacyGreeter" ) && !system.Contains( "drn_city_greeter" ), "posts: no legacy greeter stand-down is left (ae6b5b9)" );

		// H1-14 (Docs/Configuration/ModuleChecks.md): NPC posts are on by default (the built-in list); a map file with
		// { "Posts": [] } turns them off on that map, and a broken file places none rather than the built-ins.
		var file = Read( root, "Server/DrnNpcPostsSystem.Server.cs" );
		check( DarkRPNext.DrnNpcPostRules.Parse( "{\"Posts\":[]}", out var none ) is { Count: 0 } && none is null
			&& system.Contains( "return posts ?? DrnNpcPostRules.BuiltIn( map );" ) && file.Contains( "if ( !Application.IsDedicatedServer || string.IsNullOrEmpty( map ) ) return;" )
			&& InOrder( file, "if ( FileSystem.Data.FileExists( path ) ) text = FileSystem.Data.ReadAllText( path ) ?? \"\";", "if ( text is null ) filePosts = null;",
				"filePosts = DrnNpcPostRules.Parse( text, out var error );", "filePosts = Array.Empty<DrnNpcPostSpec>();", "if ( filePosts is not null ) posts = filePosts;" ),
			"off switch: no post file means the built-in posts; a file with no posts (or a broken one) places none on that map" );
	}
}
