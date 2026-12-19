using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Party settings (<c>darkrp/parties.json</c>). Every field is optional; a missing file means the defaults.
/// Docs: Docs/Configuration/Parties.md.
/// </summary>
internal sealed class PartyPolicy
{
	internal static PartyPolicy Defaults { get; } = new();

	internal bool Enabled { get; private set; } = true;
	/// <summary>Members per party, the leader included.</summary>
	internal int MaxMembers { get; private set; } = 6;
	internal int InviteSeconds { get; private set; } = 60;
	/// <summary>Open invites one party may have at once.</summary>
	internal int MaxOpenInvites { get; private set; } = 6;
	/// <summary>When true, members give each other the party set (unless a member turns ShareWithParty off).</summary>
	internal bool MembersGetPermissions { get; private set; } = true;
	/// <summary>The party set a new party starts with.</summary>
	internal DrnPartyPermission DefaultPartyPermissions { get; private set; } = DrnPartyPermission.Physgun | DrnPartyPermission.Tool | DrnPartyPermission.Use;
	/// <summary>When false, members of one party can't damage each other.</summary>
	internal bool FriendlyFire { get; private set; } = true;
	/// <summary>Player rows one account may keep in its permission list.</summary>
	internal int MaxGrantRows { get; private set; } = 32;
	internal int MaxFriends { get; private set; } = 64;
	/// <summary>Milliseconds between requests from one player.</summary>
	internal int RequestIntervalMs { get; private set; } = 250;

	private static bool Bool( JsonElement value, string name ) =>
		value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw new JsonException( $"{name} must be true or false." );

	private static int Int( JsonElement value, string name, int min, int max ) =>
		value.ValueKind == JsonValueKind.Number && value.TryGetInt32( out var v ) && v >= min && v <= max ? v
		: throw new JsonException( $"{name} must be a whole number from {min} to {max}." );

	private static DrnPartyPermission Permissions( JsonElement value, string name )
	{
		if ( value.ValueKind != JsonValueKind.Array ) throw new JsonException( $"{name} must be a list such as [\"Physgun\", \"Tool\"]." );
		var result = DrnPartyPermission.None;
		foreach ( var item in value.EnumerateArray() )
		{
			var text = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
			if ( text is null || text is "None" or "All" || !Enum.TryParse<DrnPartyPermission>( text, false, out var p )
				|| !Enum.IsDefined( typeof( DrnPartyPermission ), p ) )
				throw new JsonException( $"{name}: unknown permission {text}. Use Physgun, Tool, Use, Doors or Vehicles." );
			result |= p;
		}
		return result;
	}

	internal static PartyPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object ) throw new JsonException( "Expected a settings object." );
		var p = new PartyPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var f in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( f.Name ) ) throw new JsonException( $"Duplicate field {f.Name}." );
			switch ( f.Name )
			{
				case nameof( Enabled ): p.Enabled = Bool( f.Value, f.Name ); break;
				case nameof( MaxMembers ): p.MaxMembers = Int( f.Value, f.Name, 2, 32 ); break;
				case nameof( InviteSeconds ): p.InviteSeconds = Int( f.Value, f.Name, 10, 600 ); break;
				case nameof( MaxOpenInvites ): p.MaxOpenInvites = Int( f.Value, f.Name, 1, 32 ); break;
				case nameof( MembersGetPermissions ): p.MembersGetPermissions = Bool( f.Value, f.Name ); break;
				case nameof( DefaultPartyPermissions ): p.DefaultPartyPermissions = Permissions( f.Value, f.Name ); break;
				case nameof( FriendlyFire ): p.FriendlyFire = Bool( f.Value, f.Name ); break;
				case nameof( MaxGrantRows ): p.MaxGrantRows = Int( f.Value, f.Name, 0, 128 ); break;
				case nameof( MaxFriends ): p.MaxFriends = Int( f.Value, f.Name, 0, 256 ); break;
				case nameof( RequestIntervalMs ): p.RequestIntervalMs = Int( f.Value, f.Name, 0, 5000 ); break;
				default: throw new JsonException( $"Unknown field {f.Name}." );
			}
		}
		return p;
	}
}

/// <summary>Scene-local reader for <c>darkrp/parties.json</c>. Publishes only complete, valid replacements.</summary>
internal sealed class PartyConfig
{
	internal const string Path = "darkrp/parties.json";
	internal PartyPolicy Current { get; private set; } = PartyPolicy.Defaults;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != PartyPolicy.Defaults )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}
			Current = PartyPolicy.Parse( data.ReadAllText( Path ) );
			error = null;
			return true;
		}
		catch ( JsonException e ) { error = $"Invalid {Path}: {e.Message} Party settings unchanged."; }
		catch ( Exception ) { error = $"Cannot read {Path}. Party settings unchanged."; }
		return false;
	}
}
