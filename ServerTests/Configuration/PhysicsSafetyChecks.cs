using DarkRPNext;
using Sandbox;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>
/// Physics Safety config (7c79196): PhysicsSafetyPolicy.Parse defaults, the shipped examples, every field's type and
/// range from physics-safety.schema.json (both sides of each bound), LagAction and the FreezeThrowAbove rule, schema
/// keys and defaults against the record by reflection, and source checks (Sandbox untouched, ghost pairs never
/// "solid", DrnPropSafety stays local, the two admin commands).
/// </summary>
internal static class PhysicsSafetyChecks
{
	const string Docs = "Docs/Configuration/";
	const BindingFlags RecordMember = BindingFlags.Instance | BindingFlags.Public;

	static DrnPhysicsSafetyRules Parse( string json ) => PhysicsSafetyPolicy.Parse( json );

	static bool Rejects( string json )
	{
		try { PhysicsSafetyPolicy.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}

	static DrnPhysicsSafetyRules Accepts( string json )
	{
		try { return PhysicsSafetyPolicy.Parse( json ); }
		catch ( JsonException ) { return null; }
	}

	internal static void Run( Action<bool,string> check )
	{
		var root = FindRoot();
		check( root != null, "physics safety: repository root with Code/Roleplay found" );
		if ( root == null ) return;
		var docs = Path.Combine( root, Docs );
		var schema = JsonNode.Parse( File.ReadAllText( Path.Combine( docs, "physics-safety.schema.json" ) ) ).AsObject();
		var properties = schema["properties"].AsObject();
		Defaults( docs, properties, check );
		Fields( properties, check );
		CrossRules( check );
		SchemaMatchesRecord( schema, properties, check );
		Sources( root, check );
	}

	// 1. "{}" and the example are the defaults; the build-server example parses to exactly what it says.
	static void Defaults( string docs, JsonObject properties, Action<bool,string> check )
	{
		var defaults = DrnPhysicsSafetyRules.Defaults;
		check( Parse( "{}" ) == defaults, "physics safety: {} parses to the defaults" );
		check( Parse( " { } " ) == defaults && Rejects( "[]" ) && Rejects( "null" ) && Rejects( "true" ) && Rejects( "\"{}\"" ) && Rejects( "" ),
			"physics safety: only a JSON object is accepted at the root" );
		var example = File.ReadAllText( Path.Combine( docs, "physics-safety.example.json" ) );
		check( Accepts( example ) == defaults, "physics safety: physics-safety.example.json equals the defaults" );
		var exampleKeys = JsonNode.Parse( example ).AsObject().Select( p => p.Key ).Order( StringComparer.Ordinal );
		check( exampleKeys.SequenceEqual( properties.Select( p => p.Key ).Order( StringComparer.Ordinal ) ),
			"physics safety: the example lists every schema key" );

		var buildJson = File.ReadAllText( Path.Combine( docs, "physics-safety.build-server.json" ) );
		var build = Accepts( buildJson );
		check( build != null, "physics safety: physics-safety.build-server.json parses" );
		if ( build == null ) return;
		var buildNode = JsonNode.Parse( buildJson ).AsObject();
		var matches = buildNode.Count > 0;
		foreach ( var (key, value) in buildNode )
		{
			var property = typeof( DrnPhysicsSafetyRules ).GetProperty( key, RecordMember );
			matches &= property != null && Equals( ValueOf( property, value ), property.GetValue( build ) );
		}
		// Keys the file leaves out keep the defaults.
		foreach ( var property in RecordProperties().Where( p => !buildNode.ContainsKey( p.Name ) ) )
			matches &= Equals( property.GetValue( build ), property.GetValue( defaults ) );
		check( matches, "physics safety: build-server example sets its keys and keeps the defaults for the rest" );
	}

	// 2 and 3. Every schema field: type, both sides of each bound, quoted numbers, null, fractions, duplicates, case.
	static void Fields( JsonObject properties, Action<bool,string> check )
	{
		foreach ( var (key, node) in properties )
		{
			var spec = node.AsObject();
			var property = typeof( DrnPhysicsSafetyRules ).GetProperty( key, RecordMember );
			check( property != null, "physics safety: schema key is a record property " + key );
			if ( property == null ) continue;
			// MaxThrowSpeed above the default FreezeThrowAbove trips the cross rule; neutralise it so only the range is tested.
			var companion = key == nameof( DrnPhysicsSafetyRules.MaxThrowSpeed ) ? "\"FreezeThrowAbove\":0," : "";
			string Json( string value ) => "{" + companion + "\"" + key + "\":" + value + "}";
			object Read( string value )
			{
				var rules = Accepts( Json( value ) );
				return rules == null ? "rejected" : property.GetValue( rules );
			}
			bool Rejected( string value ) => Rejects( Json( value ) );

			var type = (string)spec["type"];
			string valid;
			if ( type == "boolean" )
			{
				valid = "true";
				check( Equals( Read( "true" ), true ) && Equals( Read( "false" ), false ),
					"physics safety: boolean accepts true and false " + key );
				check( Rejected( "null" ) && Rejected( "1" ) && Rejected( "0" ) && Rejected( "\"true\"" ) && Rejected( "\"false\"" )
					&& Rejected( "[]" ) && Rejected( "{}" ),
					"physics safety: boolean rejects null, numbers, quoted and structured values " + key );
			}
			else if ( type == "integer" )
			{
				var min = spec["minimum"].GetValue<int>();
				var max = spec["maximum"].GetValue<int>();
				valid = min.ToString();
				check( Equals( Read( min.ToString() ), min ) && Equals( Read( max.ToString() ), max ),
					$"physics safety: integer accepts exactly its bounds {key} [{min}, {max}]" );
				check( Rejected( (min - 1).ToString() ) && Rejected( (max + 1).ToString() )
					&& Rejected( ((long)int.MinValue - 1).ToString() ) && Rejected( ((long)int.MaxValue + 1).ToString() ),
					$"physics safety: integer rejects just past each bound {key} [{min}, {max}]" );
				check( Rejected( "\"" + min + "\"" ) && Rejected( "\"" + max + "\"" ) && Rejected( "null" ) && Rejected( "true" )
					&& Rejected( min + ".5" ) && Rejected( (max - 1) + ".5" ) && Rejected( "[" + min + "]" ),
					"physics safety: integer rejects quoted numbers, null, booleans, fractions and arrays " + key );
			}
			else
			{
				var names = spec["enum"]?.AsArray().Select( n => (string)n ).ToArray();
				check( type == null && names != null && property.PropertyType.IsEnum
					&& names.SequenceEqual( Enum.GetNames( property.PropertyType ) ),
					"physics safety: enum field lists exactly the record's enum names " + key );
				if ( names == null ) continue;
				valid = "\"" + names[0] + "\"";
				foreach ( var name in names )
					check( Equals( Read( "\"" + name + "\"" )?.ToString(), name ), "physics safety: enum accepts " + key + " " + name );
				check( Rejected( "null" ) && Rejected( "0" ) && Rejected( "1" ) && Rejected( "\"\"" ) && Rejected( "true" )
					&& names.All( n => Rejected( "\"" + n.ToLowerInvariant() + "\"" ) && Rejected( "\"" + n.ToUpperInvariant() + "\"" )
						&& Rejected( "\" " + n + "\"" ) )
					&& Rejected( "\"Delete\"" ) && Rejected( "[\"" + names[0] + "\"]" ),
					"physics safety: enum rejects null, numbers, wrong case, padding and other names " + key );
			}
			// Duplicates, whether equal or different values, and wrongly cased or unknown keys.
			check( Rejects( "{" + companion + "\"" + key + "\":" + valid + ",\"" + key + "\":" + valid + "}" )
				&& Rejects( "{\"" + key + "\":" + valid + "," + companion + "\"" + key + "\":" + valid + "}" ),
				"physics safety: duplicate key rejected " + key );
			var lower = char.ToLowerInvariant( key[0] ) + key[1..];
			check( Rejects( "{\"" + lower + "\":" + valid + "}" ) && Rejects( "{\"" + key.ToUpperInvariant() + "\":" + valid + "}" )
				&& Rejects( "{\"" + key.ToLowerInvariant() + "\":" + valid + "}" ) && Rejects( "{\"" + key + " \":" + valid + "}" )
				&& Rejects( "{\"" + key + "\":" + valid + ",\"" + lower + "\":" + valid + "}" ),
				"physics safety: wrongly cased or padded key rejected " + key );
		}
		check( Rejects( """{"Unknown":true}""" ) && Rejects( """{"":true}""" ) && Rejects( """{"Enabled":true,"Extra":1}""" )
			&& Rejects( """{"Defaults":{}}""" ) && Rejects( """{"DamageOn":true}""" ) && Rejects( """{"EqualityContract":null}""" ),
			"physics safety: unknown keys and non-config members rejected" );
	}

	// 3. LagAction values and FreezeThrowAbove: 0 or >= MaxThrowSpeed, either key order.
	static void CrossRules( Action<bool,string> check )
	{
		check( Parse( """{"LagAction":"Freeze"}""" ).LagAction == DrnLagAction.Freeze
			&& Parse( """{"LagAction":"Remove"}""" ).LagAction == DrnLagAction.Remove
			&& DrnPhysicsSafetyRules.Defaults.LagAction == DrnLagAction.Freeze
			&& Enum.GetNames<DrnLagAction>().SequenceEqual( ["Freeze", "Remove"] ),
			"physics safety: LagAction is Freeze or Remove, Freeze by default" );
		check( Rejects( """{"LagAction":"freeze"}""" ) && Rejects( """{"LagAction":"Delete"}""" ) && Rejects( """{"LagAction":0}""" )
			&& Rejects( """{"LagAction":1}""" ) && Rejects( """{"LagAction":"0"}""" ) && Rejects( """{"LagAction":"Freeze,Remove"}""" )
			&& Rejects( """{"LagAction":null}""" ),
			"physics safety: LagAction rejects other names, numbers, numeric strings and combined flags" );

		var max = DrnPhysicsSafetyRules.Defaults.MaxThrowSpeed;
		var freeze = DrnPhysicsSafetyRules.Defaults.FreezeThrowAbove;
		check( freeze == 0 || freeze >= max, "physics safety: defaults satisfy FreezeThrowAbove 0 or >= MaxThrowSpeed" );
		check( Accepts( $$"""{"FreezeThrowAbove":{{max}}}""" )?.FreezeThrowAbove == max
			&& Rejects( $$"""{"FreezeThrowAbove":{{max - 1}}}""" ) && Rejects( """{"FreezeThrowAbove":1}""" )
			&& Accepts( """{"FreezeThrowAbove":0}""" )?.FreezeThrowAbove == 0,
			"physics safety: FreezeThrowAbove against default MaxThrowSpeed: 0 and equal accepted, 1 and one below rejected" );
		foreach ( var order in new[] { false, true } )
		{
			string Pair( int speed, int above ) => order
				? $$"""{"FreezeThrowAbove":{{above}},"MaxThrowSpeed":{{speed}}}"""
				: $$"""{"MaxThrowSpeed":{{speed}},"FreezeThrowAbove":{{above}}}""";
			check( Accepts( Pair( 1000, 1000 ) ) is { MaxThrowSpeed: 1000, FreezeThrowAbove: 1000 }
				&& Accepts( Pair( 1000, 1001 ) ) is { FreezeThrowAbove: 1001 } && Accepts( Pair( 10000, 0 ) ) is { FreezeThrowAbove: 0 }
				&& Accepts( Pair( 10000, 50000 ) ) != null && Accepts( Pair( 50, 50 ) ) != null
				&& Rejects( Pair( 1000, 999 ) ) && Rejects( Pair( 1000, 1 ) ) && Rejects( Pair( 10000, 9999 ) ) && Rejects( Pair( 51, 50 ) ),
				"physics safety: FreezeThrowAbove 0 or >= MaxThrowSpeed, both sides, key order " + (order ? "freeze first" : "speed first") );
		}
		check( Accepts( $$"""{"MaxThrowSpeed":{{freeze}}}""" ) != null && Rejects( $$"""{"MaxThrowSpeed":{{freeze + 1}}}""" ),
			"physics safety: raising MaxThrowSpeed past the default FreezeThrowAbove is rejected, equal accepted" );
	}

	// 4. Schema keys are exactly the record's settable public properties; types and defaults match by reflection.
	static void SchemaMatchesRecord( JsonObject schema, JsonObject properties, Action<bool,string> check )
	{
		check( (string)schema["type"] == "object" && schema["additionalProperties"]?.GetValue<bool>() == false
			&& schema["required"] == null,
			"physics safety: schema is a closed object with every field optional" );
		var recordKeys = RecordProperties().Select( p => p.Name ).Order( StringComparer.Ordinal ).ToArray();
		var schemaKeys = properties.Select( p => p.Key ).Order( StringComparer.Ordinal ).ToArray();
		check( recordKeys.Length > 0 && recordKeys.SequenceEqual( schemaKeys ),
			"physics safety: schema keys equal the record's properties (schema only: " + string.Join( ",", schemaKeys.Except( recordKeys ) )
			+ "; record only: " + string.Join( ",", recordKeys.Except( schemaKeys ) ) + ")" );
		var defaults = DrnPhysicsSafetyRules.Defaults;
		foreach ( var property in RecordProperties() )
		{
			var spec = properties[property.Name]?.AsObject();
			if ( spec == null ) continue;
			var type = (string)spec["type"];
			var expectedType = property.PropertyType == typeof( bool ) ? "boolean"
				: property.PropertyType == typeof( int ) ? "integer"
				: property.PropertyType.IsEnum ? null : "unsupported";
			check( type == expectedType && (type != "integer" || (spec["minimum"] != null && spec["maximum"] != null)),
				"physics safety: schema type matches the record's type " + property.Name );
			check( spec["default"] != null && Equals( ValueOf( property, spec["default"] ), property.GetValue( defaults ) ),
				"physics safety: schema default equals DrnPhysicsSafetyRules.Defaults " + property.Name );
			if ( type == "integer" )
			{
				var value = (int)property.GetValue( defaults );
				check( value >= spec["minimum"].GetValue<int>() && value <= spec["maximum"].GetValue<int>(),
					"physics safety: default lies inside the schema range " + property.Name );
			}
		}
		// The schema's defaults, as one file, parse to the defaults.
		var fromSchema = new JsonObject( properties.Select( p => KeyValuePair.Create( p.Key, p.Value["default"]?.DeepClone() ) ) );
		check( Accepts( fromSchema.ToJsonString() ) == defaults, "physics safety: a file of the schema defaults parses to the defaults" );
	}

	// 5. Source checks.
	static void Sources( string root, Action<bool,string> check )
	{
		var code = Path.Combine( root, "Code" );
		var roleplay = Path.Combine( code, "Roleplay" ) + Path.DirectorySeparatorChar;
		var outside = new Regex( @"DrnPhysicsSafety|DrnPropSafety|drn_ghost" );
		var leaks = Directory.EnumerateFiles( code, "*", SearchOption.AllDirectories )
			.Where( f => !f.StartsWith( roleplay, StringComparison.OrdinalIgnoreCase ) )
			.Where( f => !Regex.IsMatch( f, @"[\\/](?:obj|bin)[\\/]" ) )
			.Where( f => outside.IsMatch( File.ReadAllText( f ) ) )
			.Select( f => Path.GetRelativePath( root, f ) ).ToArray();
		check( leaks.Length == 0, "physics safety: nothing under Code/ outside Code/Roleplay names it: " + string.Join( ", ", leaks ) );

		var module = Path.Combine( roleplay, "Modules", "PhysicsSafety" );
		var system = Strip( File.ReadAllText( Path.Combine( module, "Shared", "DrnPhysicsSafety.cs" ) ) );
		var tagsMatch = Regex.Match( system, @"\bplayerTags\s*=\s*\[(?<list>[^\]]*)\]" );
		var tags = Regex.Matches( tagsMatch.Groups["list"].Value, "\"(?<t>[^\"]*)\"" ).Select( m => m.Groups["t"].Value ).ToArray();
		check( tagsMatch.Success && tags.Contains( "player" ) && !tags.Any( t => t.Equals( "solid", StringComparison.OrdinalIgnoreCase ) ),
			"physics safety: ghost pair tags include player and never solid (" + string.Join( ",", tags ) + ")" );
		check( Regex.IsMatch( system, @"\bconst\s+string\s+GhostTag\s*=\s*""drn_ghost""\s*;" ), "physics safety: GhostTag is drn_ghost" );
		// f5ab8ea: city fixtures (business NPCs, counters, shelves) are the one other tag a ghost pairs with: a prop ghosted for
		// pushing a fixture slides through it. Still never solid.
		var fixtures = Strip( File.ReadAllText( Path.Combine( module, "Shared", "DrnPhysicsSafety.Fixtures.cs" ) ) );
		check( Regex.IsMatch( fixtures, @"\bconst\s+string\s+FixtureTag\s*=\s*""drn_fixture""\s*;" ), "physics safety: FixtureTag is drn_fixture" );
		check( Regex.IsMatch( system, @"Pairs\[\s*new\s+CollisionRules\.Pair\(\s*FixtureTag\s*,\s*GhostTag\s*\)\s*\]\s*=\s*CollisionRules\.Result\.Ignore\s*;" ),
			"physics safety: a ghost ignores city fixtures (FixtureTag x GhostTag = Ignore)" );

		// Every collision pair or rule lookup with the ghost tag anywhere in Code/Roleplay pairs it with a playerTags entry or FixtureTag.
		var sites = 0;
		var bad = new List<string>();
		foreach ( var file in Directory.EnumerateFiles( roleplay, "*.cs", SearchOption.AllDirectories ) )
		{
			var text = Strip( File.ReadAllText( file ) );
			foreach ( var line in text.Split( '\n' ) )
			{
				foreach ( Match call in Regex.Matches( line, @"\b(?:CollisionRules\.Pair|GetCollisionRule)\s*\((?<args>[^)]*)\)" ) )
				{
					var args = call.Groups["args"].Value.Split( ',' ).Select( a => a.Trim() ).ToArray();
					if ( !args.Any( a => a is "GhostTag" or "DrnPhysicsSafety.GhostTag" or "\"drn_ghost\"" ) ) continue;
					sites++;
					var other = args.Where( a => a is not ("GhostTag" or "DrnPhysicsSafety.GhostTag" or "\"drn_ghost\"") ).ToArray();
					var fromPlayerTags = other is ["tag"] && Regex.IsMatch( line + Previous( text, line ), @"foreach\s*\(\s*var\s+tag\s+in\s+playerTags\s*\)" );
					var literalPlayer = other.Length == 1 && other[0].StartsWith( '"' ) && tags.Contains( other[0].Trim( '"' ) );
					var fixture = other is ["FixtureTag"] or ["DrnPhysicsSafety.FixtureTag"] or ["\"drn_fixture\""];
					if ( line.Contains( "solid", StringComparison.OrdinalIgnoreCase ) || !(fromPlayerTags || literalPlayer || fixture)
						|| (line.Contains( "Pairs[" ) && !line.Contains( "CollisionRules.Result.Ignore" )) )
						bad.Add( Path.GetFileName( file ) + ": " + line.Trim() );
				}
			}
		}
		check( sites >= 2 && bad.Count == 0, $"physics safety: {sites} ghost collision pairs use only player tags or the fixture tag, never solid: " + string.Join( " | ", bad ) );

		var prop = Strip( File.ReadAllText( Path.Combine( module, "Shared", "DrnPropSafety.cs" ) ) );
		var flags = Regex.Match( prop, @"\bFlags\s*\|=\s*(?<f>[^;]*);" ).Groups["f"].Value;
		check( new[] { "NotNetworked", "NotSaved", "NotCloned" }.All( f => Regex.IsMatch( flags, @"\bComponentFlags\." + f + @"\b" ) )
			&& !Regex.IsMatch( prop, @"\bFlags\s*(?:&=|\^=|=(?!=))" ) && Regex.IsMatch( prop, @"\bOnAwake\s*\(\s*\)[^}]*Flags\s*\|=" ),
			"physics safety: DrnPropSafety keeps NotNetworked | NotSaved | NotCloned from OnAwake and never clears flags" );

		var allSources = Directory.EnumerateFiles( code, "*.cs", SearchOption.AllDirectories )
			.Where( f => !Regex.IsMatch( f, @"[\\/](?:obj|bin)[\\/]" ) ).Select( f => Strip( File.ReadAllText( f ) ) ).ToArray();
		foreach ( var command in new[] { "rp_physics_reload", "rp_physics_status" } )
		{
			var declared = new Regex( @"\[\s*Con(?:Cmd|Var)\s*\(\s*""" + command + @"""\s*(?:,\s*(?<flags>[^,)\]]*))?" );
			var matches = allSources.SelectMany( s => declared.Matches( s ) ).ToArray();
			var flagSet = matches.Length == 1
				? matches[0].Groups["flags"].Value.Split( '|' ).Select( f => f.Trim() ).Order( StringComparer.Ordinal ).ToArray()
				: [];
			check( matches.Length == 1 && flagSet.SequenceEqual( ["ConVarFlags.Admin", "ConVarFlags.Server"] ),
				$"physics safety: {command} is declared once with ConVarFlags.Server | ConVarFlags.Admin ({matches.Length} found)" );
		}
		var reload = typeof( PhysicsSafetyPolicy ).GetMethod( "ReloadCommand", BindingFlags.Static | BindingFlags.NonPublic )
			?.GetCustomAttribute<ConCmdAttribute>();
		check( reload is { Name: "rp_physics_reload", Flags: ConVarFlags.Server | ConVarFlags.Admin },
			"physics safety: compiled rp_physics_reload attribute is Server | Admin" );
	}

	static IEnumerable<PropertyInfo> RecordProperties() =>
		typeof( DrnPhysicsSafetyRules ).GetProperties( RecordMember ).Where( p => p.SetMethod is not null );

	static object ValueOf( PropertyInfo property, JsonNode node )
	{
		if ( node == null ) return null;
		try
		{
			if ( property.PropertyType == typeof( bool ) ) return node.GetValue<bool>();
			if ( property.PropertyType == typeof( int ) ) return node.GetValue<int>();
			if ( property.PropertyType.IsEnum && Enum.TryParse( property.PropertyType, node.GetValue<string>(), false, out var e )
				&& Enum.IsDefined( property.PropertyType, e ) ) return e;
		}
		catch ( Exception e ) when ( e is InvalidOperationException or FormatException ) { }
		return "unreadable";
	}

	// The two lines before a line, so a call can be matched to the foreach that feeds it.
	static string Previous( string text, string line )
	{
		var lines = text.Split( '\n' );
		var index = Array.IndexOf( lines, line );
		return index <= 0 ? "" : string.Join( "\n", lines[Math.Max( 0, index - 2 )..index] );
	}

	// Drop // comments (doc comments too) so prose such as 'Never "solid"' is not read as code.
	static string Strip( string source ) => Regex.Replace( source.Replace( "\r\n", "\n" ), @"(?m)//.*$", "" );

	static string FindRoot()
	{
		for ( var dir = new DirectoryInfo( Directory.GetCurrentDirectory() ); dir != null; dir = dir.Parent )
			if ( Directory.Exists( Path.Combine( dir.FullName, "Code", "Roleplay" ) ) ) return dir.FullName;
		return null;
	}
}

namespace DarkRPNext
{
	/// <summary>Double: the two members PhysicsSafetyPolicy.Reload uses; the real system needs the engine scene.</summary>
	internal static class DrnPhysicsSafety
	{
		internal static string RulesSource { get; set; } = "defaults";
		internal static DrnPhysicsSafetyRules Rules { get; private set; } = DrnPhysicsSafetyRules.Defaults;
		internal static void Apply( DrnPhysicsSafetyRules next ) => Rules = next ?? DrnPhysicsSafetyRules.Defaults;
	}
}
