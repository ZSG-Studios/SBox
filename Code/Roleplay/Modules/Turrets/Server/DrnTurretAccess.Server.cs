using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Host: who may place a Kestrel turret, whichever way it is made. High-level admins always may. The operator's optional
/// <c>darkrp/turrets.json</c> opens it to everyone or to named jobs. Read when the server starts and on each settings reload.
/// </summary>
public static class DrnTurretAccess
{
	internal const string File = "darkrp/turrets.json";

	/// <summary>Null jobs and not everyone: admins only.</summary>
	internal sealed record Choice( bool Everyone, HashSet<string> Jobs );

	private static readonly Choice admins = new( false, null );
	private static Choice current = admins;
	private static object applied;

	/// <summary>The choice in force. Settings are a new object after each load, which is when the file is read again.</summary>
	internal static Choice Current
	{
		get
		{
			if ( RpConfig.EnsureLoaded() && !ReferenceEquals( RpConfig.Current, applied ) )
			{
				applied = RpConfig.Current;
				// A file that can't be read keeps what was in force, so a typing error never opens the turret.
				current = !FileSystem.Data.FileExists( File ) ? admins : Parse( FileSystem.Data.ReadAllText( File ) ) ?? current;
			}
			return current;
		}
	}

	internal static bool Allows( Connection who )
	{
		if ( who is null ) return false;
		if ( Permissions.Has( who, Permissions.Admin ) ) return true;
		var choice = Current;
		// A player whose job isn't known yet waits.
		return choice.Everyone || (choice.Jobs is { Count: > 0 } jobs && Api.Rp.Jobs.TryGetCurrent( who, out var job ) && jobs.Contains( job ));
	}

	/// <summary>True when this player may place a turret now. Tells them when not. Asked by our Buildkit host script too.</summary>
	public static bool MayPlace( Connection who )
	{
		if ( Allows( who ) ) return true;
		if ( who is not null ) DrnBuildRefusals.Send( who, DrnBuildRefusal.TurretNotAllowed );
		return false;
	}

	/// <summary>Null for text that is not a JSON object. A wrong value is reported and leaves it to admins.</summary>
	internal static Choice Parse( string json )
	{
		try
		{
			using var document = JsonDocument.Parse( json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true } );
			var read = admins;
			foreach ( var item in document.RootElement.EnumerateObject() )
			{
				if ( item.Name != "WhoMayPlace" ) Log.Warning( $"{File}: '{item.Name}' is unknown; ignored." );
				else if ( ReadChoice( item.Value ) is { } choice ) read = choice;
				else
				{
					read = admins;
					Log.Warning( $"{File}: WhoMayPlace takes \"admins\", \"everyone\" or a list of job IDs. Only admins may place turrets until this is corrected." );
				}
			}
			return read;
		}
		catch ( Exception e ) when ( e is JsonException or InvalidOperationException )
		{
			Log.Warning( $"{File} is not a JSON object; the choice already in force stays." );
			return null;
		}
	}

	private static Choice ReadChoice( JsonElement value )
	{
		if ( value.ValueKind == JsonValueKind.String )
			return value.GetString() switch { "admins" => admins, "everyone" => new( true, null ), _ => null };
		if ( value.ValueKind != JsonValueKind.Array ) return null;
		var jobs = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var job in value.EnumerateArray() )
		{
			if ( job.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace( job.GetString() ) ) return null;
			jobs.Add( job.GetString() );
		}
		return new( false, jobs );
	}
}
