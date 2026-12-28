using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Permits held per account (SteamID64), saved as one JSON file. Expiry is wall-clock Unix seconds (0 = no expiry), so
/// it survives restarts. Pure bookkeeping: callers check who may grant, revoke or buy. Host game thread only.
/// </summary>
internal sealed class PermitBook
{
	internal const string Path = "drn_government/permits.json";
	/// <summary>Where permits were saved before ruling R-55; read once when <see cref="Path"/> does not exist yet, never written.</summary>
	internal const string LegacyPath = "darkrp/government/permits.json";

	private sealed record Row( long Account, string Permit, long Expires, long Issuer, long Issued );

	private readonly Dictionary<(long Account, string Permit), Row> rows = new();
	private readonly Func<string> read;
	private readonly Action<string> write;

	internal PermitBook( Func<string> read, Action<string> write )
	{
		this.read = read;
		this.write = write;
	}

	internal void Load()
	{
		rows.Clear();
		var text = read();
		if ( string.IsNullOrEmpty( text ) ) return;
		var list = JsonSerializer.Deserialize<Row[]>( text ) ?? Array.Empty<Row>();
		foreach ( var row in list.Where( r => r is not null && r.Account > 0 && !string.IsNullOrEmpty( r.Permit ) ) )
			rows[(row.Account, row.Permit)] = row;
	}

	/// <summary>True when <paramref name="account"/> holds <paramref name="permit"/> at <paramref name="unix"/>.</summary>
	internal bool Has( long account, string permit, long unix ) =>
		rows.TryGetValue( (account, permit), out var row ) && (row.Expires == 0 || unix < row.Expires);

	/// <summary>Expiry of a held permit (0 = never), or null when not held.</summary>
	internal long? ExpiresAt( long account, string permit, long unix ) =>
		Has( account, permit, unix ) ? rows[(account, permit)].Expires : null;

	internal bool Grant( long account, string permit, int minutes, long issuer, long unix )
	{
		if ( account <= 0 || string.IsNullOrEmpty( permit ) || minutes < 0 || Has( account, permit, unix ) ) return false;
		var before = rows.GetValueOrDefault( (account, permit) );
		rows[(account, permit)] = new Row( account, permit, minutes == 0 ? 0 : unix + minutes * 60L, issuer, unix );
		if ( Save() ) return true;
		if ( before is null ) rows.Remove( (account, permit) ); else rows[(account, permit)] = before;
		return false;
	}

	internal bool Revoke( long account, string permit, long unix )
	{
		if ( !Has( account, permit, unix ) ) return false;
		var before = rows[(account, permit)];
		rows.Remove( (account, permit) );
		if ( Save() ) return true;
		rows[(account, permit)] = before;
		return false;
	}

	/// <summary>Drop expired rows. Returns how many went.</summary>
	internal int Prune( long unix )
	{
		var gone = rows.Values.Where( r => r.Expires != 0 && unix >= r.Expires ).ToArray();
		foreach ( var r in gone ) rows.Remove( (r.Account, r.Permit) );
		if ( gone.Length > 0 ) Save();
		return gone.Length;
	}

	private bool Save()
	{
		try
		{
			write( JsonSerializer.Serialize( rows.Values.OrderBy( r => r.Account ).ThenBy( r => r.Permit, StringComparer.Ordinal ).ToArray() ) );
			return true;
		}
		catch ( Exception ) { return false; }
	}
}
