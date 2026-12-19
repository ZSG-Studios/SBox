using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Staff runtime data on the host, under <c>drn_staff/</c> in the server's data folder (runtime data stays out of the
/// operator's <c>darkrp/</c> config, R-55). An older file at a legacy path is read once and copied here; the
/// original is left as it was.
/// </summary>
internal static class StaffStore
{
	internal const string Root = "drn_staff";

	internal static T Read<T>( string name, string legacyPath = null ) where T : class
	{
		var path = $"{Root}/{name}";
		try
		{
			var data = FileSystem.Data;
			if ( data.FileExists( path ) ) return JsonSerializer.Deserialize<T>( data.ReadAllText( path ) );
			// Read-once migration: copy the old file into drn_staff and leave the original untouched.
			if ( legacyPath is not null && data.FileExists( legacyPath ) )
			{
				var text = data.ReadAllText( legacyPath );
				var value = JsonSerializer.Deserialize<T>( text );
				if ( value is not null ) Write( name, value );
				Log.Info( $"Staff data: moved {legacyPath} to {path} (the old file is kept)." );
				return value;
			}
		}
		catch ( Exception )
		{
			Log.Warning( $"Could not read {path}; starting empty." );
		}
		return null;
	}

	internal static bool Write<T>( string name, T value )
	{
		var path = $"{Root}/{name}";
		try
		{
			FileSystem.Data.CreateDirectory( Root );
			FileSystem.Data.WriteAllText( path, JsonSerializer.Serialize( value ) );
			return true;
		}
		catch ( Exception )
		{
			Log.Warning( $"Could not save {path}." );
			return false;
		}
	}
}

/// <summary>
/// Staff sanctions on the host (R-40): warnings, kicks, timed mutes and timed or permanent bans, kept in
/// <c>drn_staff/sanctions.json</c> with who issued them and who lifted them. Bans are enforced when a player
/// connects (<see cref="DrnStaffAdmin"/> as a network listener); mutes through <see cref="IsMuted"/>, which the chat
/// and voice code ask. Nothing is ever deleted: a lifted sanction stays in the history with <c>RevokedBy</c>.
/// </summary>
internal static class StaffSanctions
{
	internal const int Limit = 5000;
	internal const int MaxMuteMinutes = 7 * 24 * 60;
	internal const int MaxBanMinutes = 365 * 24 * 60;

	internal sealed class Entry
	{
		public string Id { get; set; } = "";
		public string Account { get; set; } = "";
		public string Name { get; set; } = "";
		public DrnSanctionKind Kind { get; set; }
		public string Reason { get; set; } = "";
		public string Issuer { get; set; } = "";
		public string IssuerAccount { get; set; } = "";
		public long At { get; set; }
		public long Until { get; set; }
		public string RevokedBy { get; set; }
		public long RevokedAt { get; set; }
	}

	private static List<Entry> entries;

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private static List<Entry> All => entries ??= StaffStore.Read<List<Entry>>( "sanctions.json" ) ?? new();

	internal static bool IsActive( Entry e ) => e.RevokedBy is null && e.Kind switch
	{
		DrnSanctionKind.Mute => e.Until > Now,
		DrnSanctionKind.Ban => e.Until == 0 || e.Until > Now,
		_ => false
	};

	internal static Entry ActiveBan( long account ) =>
		All.LastOrDefault( e => e.Kind == DrnSanctionKind.Ban && e.Account == account.ToString() && IsActive( e ) );

	internal static Entry ActiveMute( long account ) =>
		All.LastOrDefault( e => e.Kind == DrnSanctionKind.Mute && e.Account == account.ToString() && IsActive( e ) );

	/// <summary>Host only: is this player muted now (text chat and voice)? For the chat and voice code.</summary>
	public static bool IsMuted( Connection connection ) => connection is not null && ActiveMute( connection.SteamId.Value ) is not null;

	internal static IEnumerable<Entry> For( long account ) => All.Where( e => e.Account == account.ToString() );

	internal static Entry Find( string id ) => All.FirstOrDefault( e => e.Id == id );

	internal static Entry Add( long account, string name, DrnSanctionKind kind, int minutes, string reason, Connection issuer )
	{
		var e = new Entry
		{
			Id = Guid.NewGuid().ToString( "N" )[..12],
			Account = account.ToString(),
			Name = Clip( name, 64 ),
			Kind = kind,
			Reason = Clip( reason, 200 ),
			Issuer = issuer?.DisplayName ?? "Server console",
			IssuerAccount = issuer is null ? "" : issuer.SteamId.Value.ToString(),
			At = Now,
			Until = kind is DrnSanctionKind.Mute or DrnSanctionKind.Ban && minutes > 0 ? Now + minutes * 60L : 0
		};
		All.Add( e );
		if ( All.Count > Limit ) All.RemoveRange( 0, All.Count - Limit );
		StaffStore.Write( "sanctions.json", All );
		return e;
	}

	internal static void Revoke( Entry e, Connection by )
	{
		e.RevokedBy = by?.DisplayName ?? "Server console";
		e.RevokedAt = Now;
		StaffStore.Write( "sanctions.json", All );
	}

	internal static string Remaining( Entry e )
	{
		if ( e.Until == 0 ) return "permanently";
		var left = Math.Max( 60, e.Until - Now );
		return left >= 86400 ? $"for {left / 86400} more days" : left >= 3600 ? $"for {left / 3600} more hours" : $"for {left / 60} more minutes";
	}

	internal static DrnStaffSanction View( Entry e, bool revocable ) =>
		new( e.Id, e.Account, e.Name, e.Kind, e.Reason, e.Issuer, e.At, e.Until, IsActive( e ), e.RevokedBy ?? "", revocable && IsActive( e ) );

	private static string Clip( string text, int max ) => text is null ? "" : text.Length > max ? text[..max] : text;
}

/// <summary>
/// Players the server has seen (R-41): SteamID64, last name, first and last visit, visit count, in
/// <c>drn_staff/players.json</c> (newest 10,000). Recorded when a player becomes active; lets staff look up
/// people who are offline.
/// </summary>
internal static class StaffPlayers
{
	internal const int Limit = 10_000;

	internal sealed class Seen
	{
		public string Account { get; set; } = "";
		public string Name { get; set; } = "";
		public long First { get; set; }
		public long Last { get; set; }
		public int Visits { get; set; }
	}

	private static Dictionary<string, Seen> seen;
	private static bool dirty;
	private static RealTimeSince sinceChange;

	private static Dictionary<string, Seen> All => seen ??= (StaffStore.Read<List<Seen>>( "players.json" ) ?? new())
		.Where( s => s?.Account is { Length: 17 } ).GroupBy( s => s.Account ).ToDictionary( g => g.Key, g => g.Last() );

	internal static void Record( Connection c )
	{
		if ( c is null || c.SteamId.Value <= 0 ) return;
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var key = c.SteamId.Value.ToString();
		if ( !All.TryGetValue( key, out var s ) ) All[key] = s = new Seen { Account = key, First = now };
		s.Name = c.DisplayName ?? s.Name;
		s.Last = now;
		s.Visits++;
		if ( All.Count > Limit )
			foreach ( var old in All.Values.OrderBy( x => x.Last ).Take( All.Count - Limit ).ToList() ) All.Remove( old.Account );
		dirty = true;
		sinceChange = 0;
	}

	internal static Seen Get( string account ) => All.GetValueOrDefault( account ?? "" );

	/// <summary>Up to <paramref name="max"/> players whose last name contains <paramref name="text"/>, most recent first.</summary>
	internal static IEnumerable<Seen> ByName( string text, int max ) =>
		All.Values.Where( s => s.Name.Contains( text, StringComparison.OrdinalIgnoreCase ) ).OrderByDescending( s => s.Last ).Take( max );

	internal static void Flush( bool now = false )
	{
		if ( !dirty || (!now && sinceChange < 5) ) return;
		dirty = false;
		StaffStore.Write( "players.json", All.Values.ToList() );
	}
}
