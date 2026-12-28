using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DarkRPNext;

// U4-11 property access from the M menu (Server APIs): who holds Use or Lock on each property the caller owns on the
// current map, with grant and revoke, without aiming at a door. Same model and checks as rp_access / rp_access_list
// (PropertyTitleLookup): owner only, grants obey the sharing policy, a new grant needs the recipient online.

/// <summary>One account's rights on one property. <paramref name="Name"/> is the character name when online, else "Offline player".</summary>
public readonly record struct DrnAccessHolder( long Account, string Name, bool Online, bool Use, bool Lock );

/// <summary>
/// One owned property: <paramref name="Property"/> is its group id (send it back to change access), <paramref name="Title"/>
/// its display name. <paramref name="CanGrantUse"/>/<paramref name="CanGrantLock"/> are false when the server disallows new
/// grants of that right (revoking always works).
/// </summary>
public sealed record DrnPropertyAccess( string Property, string Title, bool CanGrantUse, bool CanGrantLock, IReadOnlyList<DrnAccessHolder> Holders );

/// <summary>How the host answered the list request.</summary>
public enum DrnPropertyAccessStatus : byte
{
	Ok = 0,
	/// <summary>Asked again within the request interval.</summary>
	Busy = 1,
	/// <summary>Property or Characters off, titles not recovered, or no ready profile.</summary>
	Unavailable = 2,
	/// <summary>The server turned the access list off (sharing policy ShowAccessList).</summary>
	Disabled = 3
}

/// <summary>Which right a change is about.</summary>
public enum DrnAccessRight : byte { Use = 0, Lock = 1 }

/// <summary>Outcome of one grant or revoke.</summary>
public enum DrnPropertyAccessResult : byte
{
	Done = 0,
	Busy = 1,
	Unavailable = 2,
	/// <summary>The caller does not own that property (any more).</summary>
	NotOwner = 3,
	/// <summary>New grants of this right are off on this server.</summary>
	GrantsDisabled = 4,
	/// <summary>A new grant needs the recipient online with a ready profile.</summary>
	RecipientOffline = 5,
	/// <summary>Bad account (yourself, not a SteamID64) or unknown property.</summary>
	Invalid = 6,
	/// <summary>The title changed during the write; list again before retrying.</summary>
	Unconfirmed = 7
}

internal static class DrnPropertyAccessWire
{
	internal const double RequestInterval = 0.5;
	internal const int MaxProperties = 16, MaxHolders = 32;

	private static string F( string value, int max ) => GameManager.ListingField( value, max );

	internal static string Pack( IEnumerable<DrnPropertyAccess> properties )
	{
		var lines = new List<string>();
		foreach ( var p in properties.Take( MaxProperties ) )
		{
			lines.Add( $"P\t{F( p.Property, 65 )}\t{F( p.Title, 64 )}\t{(p.CanGrantUse ? 1 : 0)}\t{(p.CanGrantLock ? 1 : 0)}" );
			foreach ( var h in (p.Holders ?? Array.Empty<DrnAccessHolder>()).Take( MaxHolders ) )
				lines.Add( $"H\t{h.Account.ToString( CultureInfo.InvariantCulture )}\t{F( h.Name, 48 )}\t{(h.Online ? 1 : 0)}\t{(h.Use ? 1 : 0)}\t{(h.Lock ? 1 : 0)}" );
		}
		return string.Join( "\n", lines );
	}

	internal static IReadOnlyList<DrnPropertyAccess> Unpack( string text )
	{
		var result = new List<DrnPropertyAccess>();
		if ( string.IsNullOrEmpty( text ) || text.Length > 65536 ) return result;
		string property = null, title = null;
		bool use = false, lck = false;
		List<DrnAccessHolder> holders = null;
		void Flush()
		{
			if ( property is not null && result.Count < MaxProperties ) result.Add( new( property, title, use, lck, holders ) );
			property = null;
		}
		foreach ( var line in text.Split( '\n' ) )
		{
			var f = line.Split( '\t' );
			if ( f.Length == 5 && f[0] == "P" && f[1].Length > 0 && f[3] is "0" or "1" && f[4] is "0" or "1" )
			{
				Flush();
				property = f[1]; title = f[2]; use = f[3] == "1"; lck = f[4] == "1";
				holders = new List<DrnAccessHolder>();
			}
			else if ( f.Length == 6 && f[0] == "H" && property is not null && holders.Count < MaxHolders
				&& long.TryParse( f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var account ) && account > 0
				&& f[3] is "0" or "1" && f[4] is "0" or "1" && f[5] is "0" or "1" )
				holders.Add( new( account, f[2], f[3] == "1", f[4] == "1", f[5] == "1" ) );
		}
		Flush();
		return result;
	}
}
