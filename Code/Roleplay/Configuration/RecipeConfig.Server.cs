using DarkRPNext;
using System.Text.Json;

namespace DarkRPNext
{
	/// <summary>
	/// Processing recipes (P-11) from <c>darkrp/processing-recipes.json</c>: an array of recipes Server's processing stations run. Loaded on
	/// first use and with <c>rp_processing_recipes_reload</c>. Without the file the built-in recipes apply; a file replaces them (an empty array means none). An invalid file is refused whole and the last good list stays (the built-in recipes at first).
	/// Mirrors the host's own checks so a bad file is reported here rather than half-applied there. Host only.
	/// </summary>
	internal static class RecipeConfig
	{
		internal const string Path = "darkrp/processing-recipes.json";
		internal const int MaxRecipes = 256;
		internal const int MaxInputs = 4;
		internal const int MaxQuantity = 64;
		internal const int MaxSeconds = 3600;
		internal const int MaxJobs = 16;

		/// <summary>Built-in recipes from shop food (drn.bread, drn.apple, drn.sandwich, drn.burger), used while the file is absent.</summary>
		internal static readonly IReadOnlyList<DrnRecipe> BuiltIn = new[]
		{
			new DrnRecipe( "drn.sandwich", "stove", new[] { new DrnRecipeItem( "drn.bread", 1 ), new DrnRecipeItem( "drn.apple", 1 ) }, "drn.sandwich", 1, 20f ),
			new DrnRecipe( "drn.burger", "stove", new[] { new DrnRecipeItem( "drn.bread", 1 ), new DrnRecipeItem( "drn.sandwich", 1 ) }, "drn.burger", 1, 30f ),
		};

		private static IReadOnlyList<DrnRecipe> active = BuiltIn;
		private static bool loaded;

		internal static IReadOnlyList<DrnRecipe> Current
		{
			get
			{
				if ( !loaded ) TryReload( out _ );
				return active;
			}
		}

		/// <summary>Read and validate the whole file, then swap. A missing file means the built-in recipes.</summary>
		internal static bool TryReload( out string error )
		{
			error = null;
			loaded = true;
			try
			{
				active = FileSystem.Data.FileExists( Path ) ? Parse( FileSystem.Data.ReadAllText( Path ) ) : BuiltIn;
				return true;
			}
			catch ( JsonException e )
			{
				error = $"Invalid {Path}: {e.Message} The last good recipes stay.";
			}
			catch ( Exception )
			{
				error = $"{Path} can't be read. The last good recipes stay.";
			}
			Log.Warning( error );
			return false;
		}

		internal static IReadOnlyList<DrnRecipe> Parse( string json )
		{
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Array ) throw new JsonException( "Use an array of recipes." );
			if ( document.RootElement.GetArrayLength() > MaxRecipes ) throw new JsonException( $"Up to {MaxRecipes} recipes." );
			var result = new List<DrnRecipe>();
			var ids = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var element in document.RootElement.EnumerateArray() )
			{
				if ( element.ValueKind != JsonValueKind.Object ) throw new JsonException( "Each recipe is an object." );
				var id = Text( element, "Id" );
				if ( !ValidRecipeId( id ) || !ids.Add( id ) ) throw new JsonException( "Each Id is unique: a lowercase letter or digit, then up to 63 of a-z, 0-9, '_', '.', '-'." );
				var where = $"Recipe {id}:";
				var station = Text( element, "Station" );
				if ( station is null || station.Length is < 1 or > 32 || !station.All( c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-' ) )
					throw new JsonException( $"{where} Station is a station kind such as \"workbench\" (1-32 lowercase characters)." );

				if ( !element.TryGetProperty( "Inputs", out var inputsElement ) || inputsElement.ValueKind != JsonValueKind.Array
					|| inputsElement.GetArrayLength() is < 1 or > MaxInputs )
					throw new JsonException( $"{where} Inputs lists 1-{MaxInputs} items." );
				var inputs = new List<DrnRecipeItem>();
				foreach ( var input in inputsElement.EnumerateArray() )
				{
					if ( input.ValueKind != JsonValueKind.Object ) throw new JsonException( $"{where} each input is {{ \"Product\", \"Quantity\" }}." );
					var product = Text( input, "Product" );
					if ( !ValidProduct( product ) || inputs.Any( i => i.Product == product ) ) throw new JsonException( $"{where} inputs are distinct pack.product IDs." );
					inputs.Add( new DrnRecipeItem( product, Quantity( input, "Quantity", where ) ) );
				}

				var output = Text( element, "Output" );
				if ( !ValidProduct( output ) ) throw new JsonException( $"{where} Output is a pack.product ID." );
				var outputQuantity = Quantity( element, "OutputQuantity", where );

				if ( !element.TryGetProperty( "Seconds", out var secondsElement ) || secondsElement.ValueKind != JsonValueKind.Number || !secondsElement.TryGetDouble( out var seconds )
					|| seconds < 1 || seconds > MaxSeconds )
					throw new JsonException( $"{where} Seconds is 1-{MaxSeconds}." );

				List<string> jobs = null;
				if ( element.TryGetProperty( "Jobs", out var jobsElement ) && jobsElement.ValueKind != JsonValueKind.Null )
				{
					if ( jobsElement.ValueKind != JsonValueKind.Array || jobsElement.GetArrayLength() > MaxJobs ) throw new JsonException( $"{where} Jobs lists up to {MaxJobs} job IDs." );
					jobs = new List<string>();
					foreach ( var job in jobsElement.EnumerateArray() )
					{
						var jobId = job.ValueKind == JsonValueKind.String ? job.GetString() : null;
						if ( jobId is null || !JobLoadoutConfig.ValidJobId( jobId ) || jobs.Contains( jobId ) ) throw new JsonException( $"{where} Jobs are unique job IDs (pack.name)." );
						jobs.Add( jobId );
					}
				}

				result.Add( new DrnRecipe( id, station, inputs.AsReadOnly(), output, outputQuantity, (float)seconds, jobs?.AsReadOnly() ) );
			}
			return result.AsReadOnly();
		}

		private static string Text( JsonElement element, string name ) =>
			element.TryGetProperty( name, out var value ) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

		private static int Quantity( JsonElement element, string name, string where )
		{
			if ( !element.TryGetProperty( name, out var value ) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32( out var number ) || number is < 1 or > MaxQuantity )
				throw new JsonException( $"{where} {name} is 1-{MaxQuantity}." );
			return number;
		}

		/// <summary>^[a-z0-9][a-z0-9_.-]{0,63}$</summary>
		internal static bool ValidRecipeId( string id )
		{
			if ( string.IsNullOrEmpty( id ) || id.Length > 64 || id[0] is not ((>= 'a' and <= 'z') or (>= '0' and <= '9')) ) return false;
			foreach ( var c in id )
				if ( c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '.' or '-') ) return false;
			return true;
		}

		/// <summary>pack.product, each part 1-32 characters: a lowercase letter, then lowercase letters, digits or underscores
		/// (the same rule as the shop's product IDs).</summary>
		internal static bool ValidProduct( string id )
		{
			if ( id is null || id.Length is < 3 or > 65 ) return false;
			var dot = id.IndexOf( '.' );
			return dot > 0 && id.IndexOf( '.', dot + 1 ) < 0 && JobLoadoutConfig.ValidJobId( id );
		}
	}
}

public sealed partial class GameManager
{
	static partial void ReadProcessingRecipes( ref IReadOnlyList<DrnRecipe> recipes ) => recipes = RecipeConfig.Current;

	[ConCmd( "rp_processing_recipes_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload darkrp/processing-recipes.json (processing recipes)." )]
	public static void ReloadRecipesCommand( Connection caller )
	{
		if ( caller?.IsHost != true ) return;
		if ( RecipeConfig.TryReload( out _ ) ) Log.Info( $"Recipes reloaded: {RecipeConfig.Current.Count}. New processing starts use them; running jobs finish as started." );
	}
}
