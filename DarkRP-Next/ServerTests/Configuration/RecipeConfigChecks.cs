using DarkRPNext;
using Sandbox;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>
/// Processing recipes (Settings d1f073c3, P-11): darkrp/processing-recipes.json through RecipeConfig.Parse, Current and TryReload.
/// The built-in list applies while the file is absent, a file replaces it ([] means none), and an invalid file is refused whole
/// with the last good list kept. The documented example must pass both Parse and processing-recipes.schema.json.
/// </summary>
internal static class RecipeConfigChecks
{
	static bool Rejects( string json )
	{
		try { RecipeConfig.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}

	const string Good = """{"Id":"drn.toast","Station":"stove","Inputs":[{"Product":"drn.bread","Quantity":1}],"Output":"drn.toast","OutputQuantity":1,"Seconds":10}""";

	// One recipe with a single field replaced (or removed when value is null).
	static string With( string field, string value )
	{
		var node = JsonNode.Parse( Good ).AsObject();
		if ( value is null ) node.Remove( field ); else node[field] = JsonNode.Parse( value );
		return "[" + node.ToJsonString() + "]";
	}

	static string Input( string product, int quantity ) => $$"""{"Product":"{{product}}","Quantity":{{quantity}}}""";

	internal static void Run( Action<bool, string> check )
	{
		check( RecipeConfig.MaxRecipes == 256 && RecipeConfig.MaxInputs == 4 && RecipeConfig.MaxQuantity == 64
			&& RecipeConfig.MaxSeconds == 3600 && RecipeConfig.MaxJobs == 16, "recipes: limits 256 recipes, 4 inputs, 64 units, 3600 s, 16 jobs" );
		check( RecipeConfig.BuiltIn.Count == 2 && RecipeConfig.BuiltIn.All( r => r.Station == "stove" && r.Jobs is null ),
			"recipes: two built-in stove recipes, open to every job" );

		var parsed = RecipeConfig.Parse( "[" + Good + "]" );
		check( parsed.Count == 1 && parsed[0] is { Id: "drn.toast", Station: "stove", Output: "drn.toast", OutputQuantity: 1, Seconds: 10f, Jobs: null }
			&& parsed[0].Inputs.Single() == new DrnRecipeItem( "drn.bread", 1 ), "recipes: a valid recipe parses field for field" );
		check( RecipeConfig.Parse( "[]" ).Count == 0, "recipes: [] means no recipes" );
		check( RecipeConfig.Parse( With( "Jobs", "null" ) )[0].Jobs is null && RecipeConfig.Parse( With( "Jobs", null ) )[0].Jobs is null
			&& RecipeConfig.Parse( With( "Jobs", """["drn.cook","drn.chef"]""" ) )[0].Jobs.SequenceEqual( new[] { "drn.cook", "drn.chef" } ),
			"recipes: Jobs null or absent means anyone; a list keeps its order" );

		// Root and recipe level.
		check( Rejects( "{}" ) && Rejects( "[" + Good + ",3]" ), "recipes: a non-array root and a non-object recipe are refused" );
		string Many( int n ) => "[" + string.Join( ",", Enumerable.Range( 0, n ).Select( i => Good.Replace( "\"drn.toast\",\"Station\"", $"\"r{i}\",\"Station\"" ) ) ) + "]";
		check( RecipeConfig.Parse( Many( 256 ) ).Count == 256 && Rejects( Many( 257 ) ), "recipes: 256 allowed, 257 refused" );
		foreach ( var id in new[] { "\"\"", "\"Drn.toast\"", "\"_toast\"", "\"toast toast\"", "\"" + new string( 'a', 65 ) + "\"", "3", "null" } )
			check( Rejects( With( "Id", id ) ), $"recipes: Id {id} refused" );
		check( !Rejects( With( "Id", "\"" + new string( 'a', 64 ) + "\"" ) ) && Rejects( "[" + Good + "," + Good + "]" ),
			"recipes: a 64-character Id is allowed and a duplicate Id is refused" );
		foreach ( var station in new[] { "\"\"", "\"Stove\"", "\"stove.top\"", "\"" + new string( 'a', 33 ) + "\"" } )
			check( Rejects( With( "Station", station ) ), $"recipes: Station {station} refused" );
		check( !Rejects( With( "Station", "\"work_bench-2\"" ) ) && Rejects( With( "Station", null ) ), "recipes: Station allows a-z, 0-9, _ and -, and is required" );

		// Inputs.
		var four = string.Join( ",", Enumerable.Range( 0, 4 ).Select( i => Input( $"drn.i{i}", 1 ) ) );
		var five = string.Join( ",", Enumerable.Range( 0, 5 ).Select( i => Input( $"drn.i{i}", 1 ) ) );
		check( RecipeConfig.Parse( With( "Inputs", "[" + four + "]" ) )[0].Inputs.Count == 4 && Rejects( With( "Inputs", "[" + five + "]" ) )
			&& Rejects( With( "Inputs", "[]" ) ) && Rejects( With( "Inputs", null ) ), "recipes: 1-4 inputs" );
		check( Rejects( With( "Inputs", "[" + Input( "drn.bread", 1 ) + "," + Input( "drn.bread", 2 ) + "]" ) ), "recipes: a duplicate input product is refused" );
		foreach ( var product in new[] { "bread", "drn.Bread", "drn.bread.crust", ".bread", "drn.", "1drn.bread" } )
			check( Rejects( With( "Inputs", "[" + Input( product, 1 ) + "]" ) ), $"recipes: input product '{product}' refused" );
		check( Rejects( With( "Inputs", "[" + Input( "drn.bread", 0 ) + "]" ) ) && Rejects( With( "Inputs", "[" + Input( "drn.bread", 65 ) + "]" ) )
			&& !Rejects( With( "Inputs", "[" + Input( "drn.bread", 64 ) + "]" ) ), "recipes: input quantity 1-64 (0 and 65 refused)" );

		// Output and Seconds.
		check( Rejects( With( "Output", "\"toast\"" ) ) && Rejects( With( "Output", null ) ), "recipes: a bad or missing Output is refused" );
		check( Rejects( With( "OutputQuantity", "0" ) ) && Rejects( With( "OutputQuantity", "65" ) ) && Rejects( With( "OutputQuantity", "1.5" ) )
			&& !Rejects( With( "OutputQuantity", "64" ) ), "recipes: OutputQuantity is a whole number 1-64" );
		check( Rejects( With( "Seconds", "0.5" ) ) && Rejects( With( "Seconds", "3601" ) )
			&& RecipeConfig.Parse( With( "Seconds", "1" ) )[0].Seconds == 1f && RecipeConfig.Parse( With( "Seconds", "3600" ) )[0].Seconds == 3600f
			&& RecipeConfig.Parse( With( "Seconds", "2.5" ) )[0].Seconds == 2.5f, "recipes: Seconds 1-3600, fractions allowed (0.5 and 3601 refused)" );

		// Jobs.
		var sixteen = "[" + string.Join( ",", Enumerable.Range( 0, 16 ).Select( i => $"\"drn.j{i}\"" ) ) + "]";
		var seventeen = "[" + string.Join( ",", Enumerable.Range( 0, 17 ).Select( i => $"\"drn.j{i}\"" ) ) + "]";
		check( RecipeConfig.Parse( With( "Jobs", sixteen ) )[0].Jobs.Count == 16 && Rejects( With( "Jobs", seventeen ) ), "recipes: up to 16 jobs" );
		foreach ( var jobs in new[] { "[\"cook\"]", "[\"drn.cook\",\"drn.cook\"]", "[3]", "[null]", "\"drn.cook\"" } )
			check( Rejects( With( "Jobs", jobs ) ), $"recipes: Jobs {jobs} refused" );

		// File handling: absent = built-in, a file replaces, an invalid file keeps the last good list.
		var data = FileSystem.Data;
		data.Files.Remove( RecipeConfig.Path );
		check( RecipeConfig.TryReload( out var none ) && none == null && ReferenceEquals( RecipeConfig.Current, RecipeConfig.BuiltIn ),
			"recipes: without the file the built-in recipes apply" );
		data.Files[RecipeConfig.Path] = "[" + Good + "]";
		check( RecipeConfig.TryReload( out _ ) && RecipeConfig.Current.Single().Id == "drn.toast", "recipes: a file replaces the built-in list" );
		data.Files[RecipeConfig.Path] = With( "Seconds", "0" );
		check( !RecipeConfig.TryReload( out var invalid ) && invalid.Contains( RecipeConfig.Path, StringComparison.Ordinal )
			&& invalid.EndsWith( "The last good recipes stay.", StringComparison.Ordinal ) && RecipeConfig.Current.Single().Id == "drn.toast",
			"recipes: an invalid file is refused whole and the last good list stays" );
		// A string where a number belongs (Settings 4c4bf398): Parse refuses it as JSON, and the warning names the field.
		foreach ( var (field, value, named) in new[] { ("Seconds", "\"10\"", "Seconds is 1-3600."), ("OutputQuantity", "\"1\"", "OutputQuantity is 1-64."),
			("Inputs", "[{\"Product\":\"drn.bread\",\"Quantity\":\"1\"}]", "Quantity is 1-64.") } )
		{
			data.Files[RecipeConfig.Path] = With( field, value );
			check( Rejects( With( field, value ) ) && !RecipeConfig.TryReload( out var typed )
				&& typed.StartsWith( $"Invalid {RecipeConfig.Path}: Recipe drn.toast: {named}", StringComparison.Ordinal )
				&& RecipeConfig.Current.Single().Id == "drn.toast", $"recipes: a string {field} is a JSON refusal naming the field, and the last good list stays" );
		}
		data.Files[RecipeConfig.Path] = "[]";
		check( RecipeConfig.TryReload( out _ ) && RecipeConfig.Current.Count == 0, "recipes: a file with [] turns every recipe off" );
		IReadOnlyList<DrnRecipe> served = null;
		GameManager.ReadRecipesForTest( ref served );
		check( served is { Count: 0 }, "recipes: the host reads RecipeConfig.Current through ReadProcessingRecipes" );
		data.Files.Remove( RecipeConfig.Path );
		RecipeConfig.TryReload( out _ );

		// The documented example: accepted by Parse, and valid against the schema, whose bounds match the parser.
		var docs = Path.Combine( "Docs", "Configuration" );
		var example = File.ReadAllText( Path.Combine( docs, "processing-recipes.example.json" ) );
		var schema = JsonNode.Parse( File.ReadAllText( Path.Combine( docs, "processing-recipes.schema.json" ) ) ).AsObject();
		check( RecipeConfig.Parse( example ).Count == 3, "recipes: processing-recipes.example.json parses (3 recipes)" );
		var errors = SchemaErrors( JsonNode.Parse( example ), schema );
		check( errors.Count == 0, "recipes: processing-recipes.example.json validates against processing-recipes.schema.json: " + string.Join( "; ", errors ) );
		var item = schema["items"]!;
		var props = item["properties"]!;
		check( schema["maxItems"]!.GetValue<int>() == RecipeConfig.MaxRecipes && props["Inputs"]!["maxItems"]!.GetValue<int>() == RecipeConfig.MaxInputs
			&& props["Inputs"]!["minItems"]!.GetValue<int>() == 1 && props["OutputQuantity"]!["maximum"]!.GetValue<int>() == RecipeConfig.MaxQuantity
			&& props["Inputs"]!["items"]!["properties"]!["Quantity"]!["maximum"]!.GetValue<int>() == RecipeConfig.MaxQuantity
			&& props["Seconds"]!["minimum"]!.GetValue<int>() == 1 && props["Seconds"]!["maximum"]!.GetValue<int>() == RecipeConfig.MaxSeconds
			&& props["Jobs"]!["maxItems"]!.GetValue<int>() == RecipeConfig.MaxJobs && props["Jobs"]!["uniqueItems"]!.GetValue<bool>(),
			"recipes: the schema's bounds match the parser's" );
		// Every recipe that breaks one schema rule is also refused by the parser.
		foreach ( var (field, value) in new[] { ("Id", "\"Bad\""), ("Station", "\"Stove\""), ("Output", "\"toast\""), ("OutputQuantity", "65"), ("Seconds", "3601"), ("Jobs", "[\"cook\"]") } )
		{
			var json = With( field, value );
			check( SchemaErrors( JsonNode.Parse( json ), schema ).Count > 0 && Rejects( json ), $"recipes: schema and parser both refuse {field} {value}" );
		}
	}

	// A small JSON Schema reader for the keywords processing-recipes.schema.json uses.
	static List<string> SchemaErrors( JsonNode value, JsonObject root )
	{
		var errors = new List<string>();
		void Walk( JsonNode node, JsonNode rule, string at )
		{
			if ( rule["$ref"] is { } reference ) rule = root["$defs"]![reference.GetValue<string>().Split( '/' ).Last()]!;
			if ( rule["type"] is { } type )
			{
				var kinds = type is JsonArray list ? list.Select( x => x!.GetValue<string>() ).ToArray() : new[] { type.GetValue<string>() };
				var kind = node switch { null => "null", JsonArray => "array", JsonObject => "object", _ => node.GetValueKind() switch
				{
					JsonValueKind.String => "string", JsonValueKind.Number => "number", JsonValueKind.True or JsonValueKind.False => "boolean", _ => "?"
				} };
				var whole = kind == "number" && node!.GetValue<double>() % 1 == 0;
				if ( !kinds.Contains( kind ) && !(whole && kinds.Contains( "integer" )) || kinds.Contains( "integer" ) && kind == "number" && !whole )
				{ errors.Add( $"{at}: {kind} is not {string.Join( "|", kinds )}" ); return; }
			}
			switch ( node )
			{
				case JsonArray array:
					if ( rule["minItems"] is { } min && array.Count < min.GetValue<int>() ) errors.Add( $"{at}: fewer than {min}" );
					if ( rule["maxItems"] is { } max && array.Count > max.GetValue<int>() ) errors.Add( $"{at}: more than {max}" );
					if ( rule["uniqueItems"]?.GetValue<bool>() == true && array.Select( x => x?.ToJsonString() ).Distinct().Count() != array.Count ) errors.Add( $"{at}: repeated items" );
					if ( rule["items"] is { } items ) for ( var i = 0; i < array.Count; i++ ) Walk( array[i], items, $"{at}[{i}]" );
					break;
				case JsonObject obj:
					var properties = rule["properties"] as JsonObject;
					foreach ( var name in (rule["required"] as JsonArray)?.Select( x => x!.GetValue<string>() ) ?? [] )
						if ( !obj.ContainsKey( name ) ) errors.Add( $"{at}: {name} missing" );
					foreach ( var (name, child) in obj )
					{
						if ( properties?[name] is { } sub ) Walk( child, sub, $"{at}.{name}" );
						else if ( rule["additionalProperties"]?.GetValue<bool>() == false ) errors.Add( $"{at}: {name} not allowed" );
					}
					break;
				case JsonValue leaf when leaf.GetValueKind() == JsonValueKind.String:
					if ( rule["pattern"] is { } pattern && !Regex.IsMatch( leaf.GetValue<string>(), pattern.GetValue<string>() ) ) errors.Add( $"{at}: pattern" );
					break;
				case JsonValue number when number.GetValueKind() == JsonValueKind.Number:
					if ( rule["minimum"] is { } low && number.GetValue<double>() < low.GetValue<double>() ) errors.Add( $"{at}: below {low}" );
					if ( rule["maximum"] is { } high && number.GetValue<double>() > high.GetValue<double>() ) errors.Add( $"{at}: above {high}" );
					break;
			}
		}
		Walk( value, root, "$" );
		return errors;
	}
}

// The host declares ReadProcessingRecipes in Modules/Production (not compiled here); RecipeConfig implements it.
public sealed partial class GameManager
{
	static partial void ReadProcessingRecipes( ref IReadOnlyList<DrnRecipe> recipes );
	internal static void ReadRecipesForTest( ref IReadOnlyList<DrnRecipe> recipes ) => ReadProcessingRecipes( ref recipes );
}
