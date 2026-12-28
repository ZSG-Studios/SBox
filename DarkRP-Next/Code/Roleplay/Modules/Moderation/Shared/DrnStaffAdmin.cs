using System;

namespace DarkRPNext;

/// <summary>
/// Staff administration link (UI-Plan §31). One request RPC to the host and private replies to the caller only.
/// The host checks the caller's capability and rank for every request, at execution, and writes each one to the
/// staff audit log, refused or not (<c>DrnStaffAdmin.Server.cs</c>). Clients only render what the host sends.
/// </summary>
public sealed partial class DrnStaffAdmin : GameObjectSystem<DrnStaffAdmin>
{
	public DrnStaffAdmin( Scene scene ) : base( scene ) => Start();

	/// <summary>Host side setup (frame listener for diagnostics, camera rechecks and the audit save).</summary>
	partial void Start();

	/// <summary>Longest text a request argument may carry.</summary>
	internal const int ArgumentLimit = 4096;

#if !SERVER
	/// <summary>Reply to one request: request id, accepted, short English message, JSON payload (may be empty).</summary>
	internal static event Action<Guid, bool, string, string> Replied;
	/// <summary>The host granted or ended a staff camera: mode and the spectated connection (empty for free cam).</summary>
	internal static event Action<DrnStaffView, Guid> ViewGranted;
	/// <summary>A diagnostics sample (JSON <see cref="DrnStaffDiagnostics"/>), or null when the host stopped them.</summary>
	internal static event Action<string> DiagnosticsReceived;
	/// <summary>Your staff access changed on the host: read it again and close what you no longer hold.</summary>
	internal static event Action AccessChanged;

	/// <summary>Send one request. False when there is no host to ask.</summary>
	internal static bool Send( Guid request, string op, string first = "", string second = "", int value = 0 )
	{
		if ( request == Guid.Empty || string.IsNullOrEmpty( op ) || Current is not { } link || !Networking.IsActive ) return false;
		link.Request( request, op, Clip( first ), Clip( second ), value );
		return true;
	}

	private static string Clip( string text ) =>
		text is null ? "" : text.Length > ArgumentLimit ? text[..ArgumentLimit] : text;

	private static bool ForMe( Guid recipient ) =>
		recipient != Guid.Empty && !Application.IsDedicatedServer && Connection.Local is { } local && local.Id == recipient;
#endif

	[Rpc.Host]
	private void Request( Guid request, string op, string first, string second, int value )
	{
#if SERVER
		Handle( Rpc.Caller, request, op ?? "", first ?? "", second ?? "", value );
#endif
	}

#if SERVER
	partial void Handle( Connection caller, Guid request, string op, string first, string second, int value );
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void Reply( Guid recipient, Guid request, bool ok, string message, string json )
	{
#if !SERVER
		if ( !ForMe( recipient ) || request == Guid.Empty ) return;
		Replied?.Invoke( request, ok, message ?? "", json ?? "" );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void Grant( Guid recipient, int mode, Guid target )
	{
#if !SERVER
		if ( !ForMe( recipient ) || mode is < 0 or > 2 ) return;
		ViewGranted?.Invoke( (DrnStaffView)mode, target );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	private void Sample( Guid recipient, string json )
	{
#if !SERVER
		if ( !ForMe( recipient ) ) return;
		DiagnosticsReceived?.Invoke( string.IsNullOrEmpty( json ) ? null : json );
#endif
	}

	private static readonly System.Collections.Generic.HashSet<Guid> voiceMuted = new();

	/// <summary>
	/// True while the host says this connection is staff-muted. Read by <c>SandboxVoice</c> on every client: listeners
	/// drop that speaker and the muted speaker sends to nobody. Text chat is refused on the host instead.
	/// </summary>
	public static bool IsVoiceMuted( Guid connection ) => connection != Guid.Empty && voiceMuted.Contains( connection );

	/// <summary>The host's full list of staff-muted connections (comma-separated ids), sent to everyone on any change and on join.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void VoiceMutes( string ids )
	{
		voiceMuted.Clear();
		foreach ( var part in (ids ?? "").Split( ',', StringSplitOptions.RemoveEmptyEntries ) )
			if ( Guid.TryParse( part, out var id ) && id != Guid.Empty ) voiceMuted.Add( id );
	}

	private static readonly System.Collections.Generic.HashSet<Guid> voiceListeners = new();

	/// <summary>
	/// True while the host says this connection may spectate. Speakers keep sending it their voice at any range, so that
	/// its own client can listen where it is watching. The list says who MAY spectate, never who is, or whom.
	/// </summary>
	public static bool IsVoiceListener( Guid connection ) => connection != Guid.Empty && voiceListeners.Contains( connection );

	/// <summary>The host's full list of connections holding drn.spectate, sent to everyone on any change and on join.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void VoiceListeners( string ids )
	{
		voiceListeners.Clear();
		foreach ( var part in (ids ?? "").Split( ',', StringSplitOptions.RemoveEmptyEntries ) )
			if ( Guid.TryParse( part, out var id ) && id != Guid.Empty ) voiceListeners.Add( id );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void Changed( Guid recipient )
	{
#if !SERVER
		if ( !ForMe( recipient ) ) return;
		AccessChanged?.Invoke();
#endif
	}

#if !SERVER
	// The editor dev session has no host code (*.Server.cs is not in the client build). Its stand-in
	// (Client/Interface/Staff/DrnStaffAdminDev) raises the same events through these.
	internal static void DevReply( Guid request, bool ok, string message, string json ) => Replied?.Invoke( request, ok, message, json );
	internal static void DevGrant( DrnStaffView mode, Guid target ) => ViewGranted?.Invoke( mode, target );
	internal static void DevSample( string json ) => DiagnosticsReceived?.Invoke( json );
	internal static void DevChanged() => AccessChanged?.Invoke();
#endif
}
