using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

// Parties: shared types, reason codes, the wire snapshot and the pure rules that both the dedicated host
// (GameManager.Parties.Server.cs) and the editor dev session (GameManager.Parties.Dev.cs) use.
// Nothing here touches Sandbox, so offline suites can compile it as it is. Design: Docs/Parties.md.

/// <summary>A permission one account gives others over its builds, doors and vehicles. Saved per account.</summary>
[Flags]
public enum DrnPartyPermission : int
{
	None = 0,
	/// <summary>Pick up, move and freeze my props with the physics gun.</summary>
	Physgun = 1,
	/// <summary>Use DarkRP Next build actions (axis locks, collisions, our tool paths) on my props.</summary>
	Tool = 2,
	/// <summary>Use my props (buttons, seats, dispensers).</summary>
	Use = 4,
	/// <summary>Open, lock and unlock the doors of property I own.</summary>
	Doors = 8,
	/// <summary>Enter and drive vehicles I own.</summary>
	Vehicles = 16,
	/// <summary>Remove my props.</summary>
	Delete = 32,
	/// <summary>Copy my props with the duplicator.</summary>
	Duplicate = 64,
	All = Physgun | Tool | Use | Doors | Vehicles | Delete | Duplicate
}

/// <summary>Who a grant row is for.</summary>
public enum DrnPartyGrantTarget : byte
{
	/// <summary>One player, by SteamID64.</summary>
	Player = 1,
	/// <summary>My own friends list (saved with my grants).</summary>
	Friends = 2
}

/// <summary>What a request asks the host to do.</summary>
public enum DrnPartyAction : byte
{
	State = 0,
	Create = 1,
	Invite = 2,
	Accept = 3,
	Decline = 4,
	Leave = 5,
	Kick = 6,
	Promote = 7,
	Disband = 8,
	Rename = 9,
	/// <summary>Leader: the permissions every member gets from every other member.</summary>
	PartyPermissions = 10,
	/// <summary>My grant to one player (flags 0 removes the row).</summary>
	Grant = 11,
	/// <summary>My grant to my friends list.</summary>
	GrantFriends = 12,
	/// <summary>Whether I give my party the party set.</summary>
	ShareWithParty = 13,
	AddFriend = 14,
	RemoveFriend = 15,
	CancelInvite = 16,
	/// <summary>Every grant row and friends tick off, and no sharing with my party.</summary>
	ClearGrants = 17
}

/// <summary>Why the host refused a party request. Sent as a byte; the client shows <see cref="DrnPartyText.Reason"/>.</summary>
public enum DrnPartyRefusal : byte
{
	None = 0,
	Unavailable = 1,
	Disabled = 2,
	Busy = 3,
	NotInParty = 4,
	AlreadyInParty = 5,
	NotLeader = 6,
	PartyFull = 7,
	NoInvite = 8,
	InviteExpired = 9,
	PlayerOffline = 10,
	PlayerInParty = 11,
	Self = 12,
	BadName = 13,
	NotMember = 14,
	InviteLimit = 15,
	GrantLimit = 16,
	FriendLimit = 17,
	BadTarget = 18,
	AlreadyInvited = 19
}

/// <summary>Short English messages for refusals and permission names.</summary>
public static class DrnPartyText
{
	public static string Reason( DrnPartyRefusal refusal ) => refusal switch
	{
		DrnPartyRefusal.None => "Done.",
		DrnPartyRefusal.Unavailable => "Parties are unavailable right now. Try again shortly.",
		DrnPartyRefusal.Disabled => "Parties are turned off on this server.",
		DrnPartyRefusal.Busy => "Slow down a moment.",
		DrnPartyRefusal.NotInParty => "You're not in a party.",
		DrnPartyRefusal.AlreadyInParty => "You're already in a party. Leave it first.",
		DrnPartyRefusal.NotLeader => "Only the party leader can do that.",
		DrnPartyRefusal.PartyFull => "The party is full.",
		DrnPartyRefusal.NoInvite => "That invite is no longer open.",
		DrnPartyRefusal.InviteExpired => "That invite has expired.",
		DrnPartyRefusal.PlayerOffline => "That player isn't online.",
		DrnPartyRefusal.PlayerInParty => "That player is already in a party.",
		DrnPartyRefusal.Self => "You can't do that to yourself.",
		DrnPartyRefusal.BadName => "Party names are 1 to 24 letters, digits or spaces.",
		DrnPartyRefusal.NotMember => "That player isn't in your party.",
		DrnPartyRefusal.InviteLimit => "Too many open invites. Wait for some to expire.",
		DrnPartyRefusal.GrantLimit => "Your permission list is full. Remove someone first.",
		DrnPartyRefusal.FriendLimit => "Your friends list is full.",
		DrnPartyRefusal.BadTarget => "That player can't be found.",
		DrnPartyRefusal.AlreadyInvited => "That player already has an invite.",
		_ => "Refused."
	};

	public static string Name( DrnPartyPermission permission ) => permission switch
	{
		DrnPartyPermission.Physgun => "Physgun",
		DrnPartyPermission.Tool => "Tools",
		DrnPartyPermission.Use => "Use",
		DrnPartyPermission.Doors => "Doors and keys",
		DrnPartyPermission.Vehicles => "Vehicles",
		DrnPartyPermission.Delete => "Delete",
		DrnPartyPermission.Duplicate => "Duplicate",
		_ => permission.ToString()
	};

	/// <summary>The single flags, in grid column order.</summary>
	public static readonly DrnPartyPermission[] Columns =
	{
		DrnPartyPermission.Physgun, DrnPartyPermission.Tool, DrnPartyPermission.Use, DrnPartyPermission.Doors, DrnPartyPermission.Vehicles,
		DrnPartyPermission.Delete, DrnPartyPermission.Duplicate
	};
}

/// <summary>Pure rules shared by host and dev session.</summary>
public static class DrnPartyRules
{
	public const int MaxNameLength = 24;
	public const int MaxPlayerName = 32;

	/// <summary>Trimmed, single-spaced name, or null when it isn't 1–24 letters, digits, spaces, - or '.</summary>
	public static string CleanName( string name )
	{
		if ( name is null ) return null;
		var clean = string.Join( ' ', name.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) );
		if ( clean.Length is < 1 or > MaxNameLength ) return null;
		return clean.All( c => char.IsLetterOrDigit( c ) || c is ' ' or '-' or '\'' ) ? clean : null;
	}

	/// <summary>A display name safe to store and show: control characters removed, at most 32 characters.</summary>
	public static string CleanPlayerName( string name )
	{
		var clean = new string( (name ?? "").Where( c => !char.IsControl( c ) ).ToArray() ).Trim();
		if ( clean.Length > MaxPlayerName ) clean = clean[..MaxPlayerName];
		return clean.Length == 0 ? "Player" : clean;
	}

	public static DrnPartyPermission Valid( DrnPartyPermission flags ) => flags & DrnPartyPermission.All;

	public static bool ValidAccount( long account ) => account > 0;
}

// ---------------------------------------------------------------------- client view (wire)

// Cash: carried money only (never the bank), sent to the same party alone; null = not shown (offline, banking or parties off).
public sealed record DrnPartyMember( long Account, string Name, bool Online, bool Leader, long JoinedUnix, int? Cash = null );

public sealed record DrnPartyView( string Id, string Name, long Leader, DrnPartyPermission Permissions, int MaxMembers,
	IReadOnlyList<DrnPartyMember> Members, IReadOnlyList<DrnPartyOutgoingInvite> Invites, long CreatedUnix = 0 );

public sealed record DrnPartyOutgoingInvite( long Account, string Name, long ExpiresUnix );

public sealed record DrnPartyInvite( string PartyId, string PartyName, long From, string FromName, int Members, long ExpiresUnix );

public sealed record DrnPartyGrantRow( DrnPartyGrantTarget Target, long Account, string Name, DrnPartyPermission Permissions, bool Online );

public sealed record DrnPartyFriend( long Account, string Name, bool Online );

/// <summary>An online player the page can invite, grant or befriend.</summary>
public sealed record DrnPartyPlayer( long Account, string Name, bool InParty );

/// <summary>Everything the Party page and HUD need for the local player, pushed by the host on every change.</summary>
public sealed class DrnPartyState
{
	public bool Enabled { get; set; } = true;
	public int MaxMembers { get; set; }
	public bool FriendlyFire { get; set; } = true;
	public DrnPartyPermission DefaultPermissions { get; set; }
	public long ServerUnix { get; set; }
	public DrnPartyView Party { get; set; }
	public List<DrnPartyInvite> Invites { get; set; } = new();
	public bool ShareWithParty { get; set; } = true;
	public DrnPartyPermission FriendsPermissions { get; set; }
	public List<DrnPartyGrantRow> Grants { get; set; } = new();
	public List<DrnPartyFriend> Friends { get; set; } = new();
	public List<DrnPartyPlayer> Players { get; set; } = new();

	private static readonly JsonSerializerOptions options = new() { MaxDepth = 8 };

	public string Encode() => JsonSerializer.Serialize( this, options );

	public static DrnPartyState Decode( string json )
	{
		if ( string.IsNullOrEmpty( json ) || json.Length > 256_000 ) return null;
		try { return JsonSerializer.Deserialize<DrnPartyState>( json, options ); }
		catch ( JsonException ) { return null; }
		catch ( NotSupportedException ) { return null; }
	}
}
