using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Host: which building tools this city offers, and to which jobs. The operator's optional <c>darkrp/building-tools.json</c>
/// is read when the server starts and on each settings reload. It can only take tools away: <see cref="DrnToolPolicy"/>
/// stays the list of tools that exist. Asked for every selection and every tool action (DrnBuildAccess) and for the tool
/// list a player is shown.
/// </summary>
internal static class DrnToolAccess
{
	internal const string File = "darkrp/building-tools.json";

	internal sealed record Rule( bool Enabled, HashSet<string> OnlyJobs, HashSet<string> BlockedJobs );

	internal sealed class Choices
	{
		public Dictionary<string, Rule> Tools { get; } = new( StringComparer.Ordinal );
		/// <summary>Signs one player may have at once. They count towards MaxProps as well.</summary>
		public int SignsPerPlayer { get; set; } = 10;
		/// <summary>Characters in one line of a sign (a sign has at most 8 lines).</summary>
		public int SignLineLength { get; set; } = 64;
	}

	private static Choices current = new();
	private static object applied;

	/// <summary>The choices in force. Settings are a new object after each load, which is when the file is read again.</summary>
	internal static Choices Current
	{
		get
		{
			if ( RpConfig.EnsureLoaded() && !ReferenceEquals( RpConfig.Current, applied ) )
			{
				applied = RpConfig.Current;
				// A file that can't be read keeps what was in force, so a typing error never opens a closed tool.
				current = !FileSystem.Data.FileExists( File ) ? new() : Parse( FileSystem.Data.ReadAllText( File ) ) ?? current;
			}
			return current;
		}
	}

	internal static bool Allows( string tool, Connection who ) => Check( tool, who ) == DrnBuildRefusal.None;

	/// <summary>None when this player may use the tool now, otherwise the reason to tell them.</summary>
	internal static DrnBuildRefusal Check( string tool, Connection who )
	{
		if ( tool is null || !Current.Tools.TryGetValue( tool, out var rule ) ) return DrnBuildRefusal.None;
		if ( !rule.Enabled ) return DrnBuildRefusal.ToolNotApproved;
		if ( rule.OnlyJobs.Count == 0 && rule.BlockedJobs.Count == 0 ) return DrnBuildRefusal.None;
		// A player whose job isn't known yet waits.
		return Api.Rp.Jobs.TryGetCurrent( who, out var job ) && !rule.BlockedJobs.Contains( job )
			&& (rule.OnlyJobs.Count == 0 || rule.OnlyJobs.Contains( job )) ? DrnBuildRefusal.None : DrnBuildRefusal.ToolJob;
	}

	/// <summary>Null for text that is not a JSON object. One wrong entry is reported and left out; the rest applies.</summary>
	internal static Choices Parse( string json )
	{
		var read = new Choices();
		try
		{
			using var document = JsonDocument.Parse( json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true } );
			foreach ( var item in document.RootElement.EnumerateObject() )
			{
				if ( item.Name == "Tools" && item.Value.ValueKind == JsonValueKind.Object )
				{
					foreach ( var tool in item.Value.EnumerateObject() )
					{
						if ( !DrnToolPolicy.Allows( tool.Name ) ) Log.Warning( $"{File}: '{tool.Name}' is not one of the city's tools; ignored." );
						else if ( ReadRule( tool.Value ) is { } rule ) read.Tools[tool.Name] = rule;
						else
						{
							// Something was meant to be restricted here. Off until it is corrected.
							read.Tools[tool.Name] = new( false, [], [] );
							Log.Warning( $"{File}: '{tool.Name}' takes Enabled (true or false), OnlyJobs and BlockedJobs (lists of job IDs). The tool is off until this is corrected." );
						}
					}
				}
				else if ( item.Name == "SignsPerPlayer" && Whole( item.Value, 1, 200, out var signs ) ) read.SignsPerPlayer = signs;
				else if ( item.Name == "SignLineLength" && Whole( item.Value, 1, 128, out var length ) ) read.SignLineLength = length;
				else Log.Warning( $"{File}: '{item.Name}' is unknown or out of range; ignored." );
			}
			return read;
		}
		catch ( Exception e ) when ( e is JsonException or InvalidOperationException )
		{
			Log.Warning( $"{File} is not a JSON object; the choices already in force stay." );
			return null;
		}
	}

	private static Rule ReadRule( JsonElement value )
	{
		if ( value.ValueKind != JsonValueKind.Object ) return null;
		var enabled = true;
		HashSet<string> only = [], blocked = [];
		foreach ( var item in value.EnumerateObject() )
		{
			if ( item.Name == "Enabled" && (item.Value.ValueKind is JsonValueKind.True or JsonValueKind.False) ) enabled = item.Value.GetBoolean();
			else if ( item.Name == "OnlyJobs" && Jobs( item.Value, only ) ) continue;
			else if ( item.Name == "BlockedJobs" && Jobs( item.Value, blocked ) ) continue;
			else return null;
		}
		return new( enabled, only, blocked );
	}

	private static bool Jobs( JsonElement value, HashSet<string> into )
	{
		if ( value.ValueKind != JsonValueKind.Array ) return false;
		foreach ( var job in value.EnumerateArray() )
		{
			if ( job.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace( job.GetString() ) ) return false;
			into.Add( job.GetString() );
		}
		return true;
	}

	private static bool Whole( JsonElement value, int min, int max, out int number )
	{
		number = 0;
		return value.ValueKind == JsonValueKind.Number && value.TryGetInt32( out number ) && number >= min && number <= max;
	}
}
