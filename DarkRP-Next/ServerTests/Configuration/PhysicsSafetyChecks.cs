using DarkRPNext;
using Sandbox;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// World pickup bounds, legacy-file compatibility and schema defaults.
internal static class PhysicsSafetyChecks
{
	const string Docs = "Docs/Configuration/";
	const BindingFlags RecordMember = BindingFlags.Instance | BindingFlags.Public;

	static WorldPickupRules Parse( string json ) => WorldPickupPolicy.Parse( json );

	static bool Rejects( string json )
	{
		try { WorldPickupPolicy.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}

	static WorldPickupRules Accepts( string json )
	{
		try { return WorldPickupPolicy.Parse( json ); }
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
		check( Parse( """{"Ghosting":false,"LagAction":"Freeze","PickupLifetime":95}""" )
			== WorldPickupRules.Defaults with { PickupLifetime = 95 }, "old prop keys cannot change pickup policy" );
		SchemaMatchesRecord( schema, properties, check );
	}

	// 1. "{}" and the example are the defaults; the build-server example parses to exactly what it says.
	static void Defaults( string docs, JsonObject properties, Action<bool,string> check )
	{
		var defaults = WorldPickupRules.Defaults;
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
			var property = typeof( WorldPickupRules ).GetProperty( key, RecordMember );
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
			var property = typeof( WorldPickupRules ).GetProperty( key, RecordMember );
			check( property != null, "physics safety: schema key is a record property " + key );
			if ( property == null ) continue;

			const string companion = "";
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
		var defaults = WorldPickupRules.Defaults;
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
				"physics safety: schema default equals WorldPickupRules.Defaults " + property.Name );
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

	static IEnumerable<PropertyInfo> RecordProperties() =>
		typeof( WorldPickupRules ).GetProperties( RecordMember ).Where( p => p.SetMethod is not null );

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

	static string FindRoot()
	{
		for ( var dir = new DirectoryInfo( Directory.GetCurrentDirectory() ); dir != null; dir = dir.Parent )
			if ( Directory.Exists( Path.Combine( dir.FullName, "Code", "Roleplay" ) ) ) return dir.FullName;
		return null;
	}
}

namespace DarkRPNext
{
	/// <summary>Double: the two members WorldPickupPolicy.Reload uses; the real system needs the engine scene.</summary>
	internal static class DrnWorldPickups
	{
		internal static string RulesSource { get; set; } = "defaults";
		internal static WorldPickupRules Rules { get; private set; } = WorldPickupRules.Defaults;
		internal static void Apply( WorldPickupRules next ) => Rules = next ?? WorldPickupRules.Defaults;
	}
}
