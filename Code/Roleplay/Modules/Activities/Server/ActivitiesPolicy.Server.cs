using System.Text.Json;
using System.Text.Json.Serialization;

namespace DarkRPNext;

/// <summary>
/// Reads <c>darkrp/activities.json</c> into <see cref="DrnActivitiesRules"/>. Every field is optional. A missing file means
/// the defaults; a section left out keeps its defaults, and a section without "List" keeps the default list. Unknown
/// fields, wrong types and out-of-range values are refused: the first load then keeps the defaults and a reload keeps
/// the last good rules. See Docs/Configuration/Activities.md.
/// </summary>
internal static class ActivitiesPolicy
{
	internal const string Path = "darkrp/activities.json";

	private static readonly JsonSerializerOptions options = new()
	{
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		MaxDepth = 16,
	};

	// Every field the file may hold, per object. Anything else is refused, so a typo never silently does nothing.
	private static readonly string[] rootFields = ["Enabled", "PaySource", "Emotes", "Afk", "Challenges", "Events", "Draws"];
	private static readonly string[] emoteFields = ["Enabled", "CooldownSeconds", "CancelDistance", "FaceSeconds", "Allowed"];
	private static readonly string[] afkFields = ["Enabled", "WarnSeconds", "ActionSeconds", "Action", "ExemptAdmins", "KickMinPlayers", "MovementTolerance", "ReturnToCitizen", "KeepJobs"];
	private static readonly string[] sectionFields = ["Enabled", "List"];
	private static readonly string[] challengeFields = ["Id", "Title", "Jobs", "Period", "Metric", "Goal", "Reward"];
	private static readonly string[] eventFields = ["Id", "Title", "Description", "EveryMinutes", "OffsetMinutes", "DurationMinutes", "Jobs", "Metric", "Goal", "Reward", "TopPrizes", "ChallengeBonusPercent", "RegistrationMinutes", "MaxRegistrations", "AttendancePercent", "AttendanceReward"];
	private static readonly string[] drawFields = ["Id", "Title", "EveryMinutes", "OffsetMinutes", "OpenMinutes", "Prize", "Winners", "MinEntrants", "MinPlayMinutes", "Jobs"];

	private static void Known( JsonElement element, string where, string[] fields, (string Name, Action<JsonElement, string> Check)[] children = null )
	{
		if ( element.ValueKind != JsonValueKind.Object ) throw new JsonException( $"{where} must be an object." );
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in element.EnumerateObject() )
		{
			if ( !fields.Contains( field.Name ) ) throw new JsonException( $"Unknown field {where}{field.Name}." );
			if ( !seen.Add( field.Name ) ) throw new JsonException( $"Repeated field {where}{field.Name}." );
			foreach ( var (name, check) in children ?? [] )
				if ( name == field.Name && field.Value.ValueKind != JsonValueKind.Null ) check( field.Value, $"{where}{field.Name}." );
		}
	}

	private static Action<JsonElement, string> Section( string[] itemFields ) => ( section, where ) =>
		Known( section, where, sectionFields, [("List", ( list, at ) =>
		{
			if ( list.ValueKind != JsonValueKind.Array ) throw new JsonException( $"{at.TrimEnd( '.' )} must be an array." );
			var i = 0;
			foreach ( var item in list.EnumerateArray() ) Known( item, $"{at.TrimEnd( '.' )}[{i++}].", itemFields );
		} )] );

	/// <summary>Parse and validate. Throws <see cref="JsonException"/> with a plain-English reason when the file is unusable.</summary>
	internal static DrnActivitiesRules Parse( string json )
	{
		using var document = JsonDocument.Parse( json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true } );
		var root = document.RootElement;
		if ( root.ValueKind != JsonValueKind.Object ) throw new JsonException( "Expected an object." );
		Known( root, "", rootFields,
		[
			("Emotes", ( e, at ) => Known( e, at, emoteFields )),
			("Afk", ( e, at ) => Known( e, at, afkFields )),
			("Challenges", Section( challengeFields )),
			("Events", Section( eventFields )),
			("Draws", Section( drawFields )),
		] );
		var parsed = JsonSerializer.Deserialize<DrnActivitiesRules>( json, options ) ?? throw new JsonException( "Empty file." );

		var defaults = DrnActivitiesRules.Defaults;
		if ( !Has( root, nameof( parsed.Emotes ) ) ) parsed.Emotes = defaults.Emotes;
		if ( !Has( root, nameof( parsed.Afk ) ) ) parsed.Afk = defaults.Afk;
		if ( !Has( root, nameof( parsed.Challenges ) ) ) parsed.Challenges = defaults.Challenges;
		else if ( !Has( root.GetProperty( nameof( parsed.Challenges ) ), "List" ) ) parsed.Challenges.List = defaults.Challenges.List;
		if ( !Has( root, nameof( parsed.Events ) ) ) parsed.Events = defaults.Events;
		else if ( !Has( root.GetProperty( nameof( parsed.Events ) ), "List" ) ) parsed.Events.List = defaults.Events.List;
		if ( !Has( root, nameof( parsed.Draws ) ) ) parsed.Draws = defaults.Draws;
		else if ( !Has( root.GetProperty( nameof( parsed.Draws ) ), "List" ) ) parsed.Draws.List = defaults.Draws.List;
		parsed.Challenges.List ??= [];
		parsed.Events.List ??= [];
		parsed.Draws.List ??= [];

		if ( parsed.Validate() is { } error ) throw new JsonException( error );
		return parsed;
	}

	private static bool Has( JsonElement element, string name ) =>
		element.ValueKind == JsonValueKind.Object && element.TryGetProperty( name, out var value ) && value.ValueKind != JsonValueKind.Null;

	/// <summary>Read the file and apply it. False with a reason when it is missing-after-load, unreadable or invalid.</summary>
	internal static bool Load( out string message )
	{
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				DrnActivitiesHost.Apply( DrnActivitiesRules.Defaults, "defaults (no " + Path + ")", out _ );
				message = $"No {Path}; using the defaults.";
				return true;
			}
			var rules = Parse( data.ReadAllText( Path ) ?? "" );
			if ( !DrnActivitiesHost.Apply( rules, Path, out var error ) )
			{
				message = $"Invalid {Path}: {error}";
				return false;
			}
			message = $"Loaded {Path}.";
			return true;
		}
		catch ( Exception e ) when ( e is JsonException or InvalidOperationException or FormatException or NotSupportedException )
		{
			message = $"Invalid {Path}: {e.Message} Kept the rules in force ({DrnActivitiesHost.RulesSource}).";
			return false;
		}
	}
}
