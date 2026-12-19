using System;
using DarkRPNext;

/// <summary>
/// The server's optional display name (<c>ServerName</c> in <c>darkrp/settings.json</c> or a map override), read-only on
/// clients. A client asks the host when it reads <see cref="ServerName"/>; the host answers that client only.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>Longest server name shown, after trimming. Matches the settings rule.</summary>
	public const int ServerNameMaxLength = 48;

	/// <summary>
	/// The server's display name, or null when it is unset, blank or not known yet (editor, listen host, no reply).
	/// Read-only. On a client the first read asks the host, then the name is checked again every minute so a settings reload
	/// reaches open screens. Callers show their own fallback while it is null.
	/// </summary>
	public static string ServerName
	{
		get
		{
#if SERVER
			return RpConfig.Current?.ServerName;
#else
			var now = RealTime.NowDouble;
			if ( now >= nextServerNameAsk && Current is { } manager && Connection.Local is not null )
			{
				nextServerNameAsk = now + (serverNameKnown ? 60 : 5);
				manager.RequestServerName();
			}
			return serverName;
#endif
		}
	}

#if !SERVER
	private static string serverName;
	private static bool serverNameKnown;
	private static double nextServerNameAsk;
#endif

	[Rpc.Host]
	private void RequestServerName()
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( caller is null || !Application.IsDedicatedServer || Scene != Game.ActiveScene ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveServerName( caller.Id, RpConfig.Current?.ServerName ?? "" );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveServerName( Guid recipient, string name )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		serverNameKnown = true;
		serverName = CleanServerName( name );
#endif
	}

	/// <summary>Trimmed, at most <see cref="ServerNameMaxLength"/> characters, no control characters; null when blank.</summary>
	internal static string CleanServerName( string name )
	{
		if ( string.IsNullOrWhiteSpace( name ) ) return null;
		var text = name.Trim();
		if ( text.Length > ServerNameMaxLength ) text = text[..ServerNameMaxLength].TrimEnd();
		foreach ( var c in text )
			if ( char.IsControl( c ) ) return null;
		return text.Length == 0 ? null : text;
	}
}
