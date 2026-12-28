// P-21 proximity voice (Communication 825d87d, Staff Admin f82d3b25). Voice runs on Sandbox's Voice component on every
// client, so it is pinned as source: the host sends its range to everyone (0 when off or set to map-wide); a speaker
// skips players out of range and a listener drops them too; the staff mute comes first on both ends; range 0 changes
// nothing. Not heard here: real voice between two clients.
internal static class VoiceChecks
{
	private static string Read( string file ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", file ) ).Replace( "\r\n", "\n" );

	private static string Body( string src, string start )
	{
		var a = src.IndexOf( start, StringComparison.Ordinal );
		if ( a < 0 ) return "";
		var b = src.IndexOf( "\n\t}", a, StringComparison.Ordinal );
		return b < 0 ? src[a..] : src[a..b];
	}

	private static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var i = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		var voice = Read( "DrnCommsVoice.cs" );
		var partial = Read( "SandboxVoice.StaffMute.cs" );
		var host = Read( "DrnCommsHost.cs" );
		var staff = Read( "DrnStaffAdmin.cs" );

		// Host → clients.
		var send = Body( host, "private void SendVoiceRange()" );
		check( InOrder( send, "var range = On ? rules.VoiceRange : 0;", "if ( range != voiceSentRange ) { voiceSent.Clear(); voiceSentRange = range; }",
			"Connection.All.Where( c => c is not null && voiceSent.Add( c.Id ) )", "using ( Rpc.FilterInclude( fresh ) )", "ReceiveVoiceRange( range );" ),
			"voice range: Communication off sends 0; every connection gets it once and again when it changes" );
		check( host.Contains( "[Rpc.Broadcast( NetFlags.HostOnly )]\n\tprivate static void ReceiveVoiceRange( int range ) => DrnCommsVoice.Receive( range );" ),
			"voice range: only the host can set it" );
		check( InOrder( Body( voice, "internal static void Receive( int range )" ), "range = Math.Clamp( range, 0, 100_000 );", "if ( range == Range ) return;", "Range = range;" ),
			"voice range: clamped to 0..100000 on arrival" );

		// Range 0 is map-wide; a range limits both ends.
		check( InOrder( Body( voice, "public static bool Hears( Connection speaker )" ),
			"if ( Range <= 0 || speaker is null || ReferenceEquals( speaker, Connection.Local ) ) return true;",
			"if ( PositionOf( speaker ) is not { } from || ListenerPosition() is not { } at ) return false;", "return from.Distance( at ) <= Range + Slack;" ),
			"listener: range 0 hears everyone; otherwise a speaker without a live body, or beyond range + slack, is dropped" );
		check( InOrder( Body( voice, "public static IEnumerable<Connection> OutOfRange()" ), "if ( Range <= 0 ) return Array.Empty<Connection>();",
			"var from = PositionOf( Connection.Local );", "!ReferenceEquals( c, Connection.Local )",
			"(from is not { } f || (!DrnStaffAdmin.IsVoiceListener( c.Id ) && (PositionOf( c ) is not { } p || p.Distance( f ) > Range + Slack)))" ),
			"speaker: range 0 excludes nobody; otherwise everyone beyond range + slack who may not spectate, and everyone when the speaker has no live body" );
		check( voice.Contains( "public const float Slack = 64;" ), "edge slack is a fixed 64 units" );
		check( InOrder( Body( voice, "private void Tick()" ), "if ( range > 0 )", "original.TryAdd( voice, voice.Distance );", "voice.Distance = range;",
			"else if ( original.Remove( voice, out var distance ) ) voice.Distance = distance;" ), "fade: range sets each voice's distance; 0 restores Sandbox's own" );

		// The Sandbox partial: staff mute first, then the player's own mutes, then range.
		check( partial.Contains( "namespace Sandbox;" ) && partial.Contains( "public partial class SandboxVoice\n{" ), "partial of upstream's SandboxVoice, no Sandbox file edited" );
		check( InOrder( Body( partial, "protected override IEnumerable<Connection> ExcludeFilter()" ),
			"if ( Connection.Local is { } me && DrnStaffAdmin.IsVoiceMuted( me.Id ) )", "return Connection.All.ToArray();",
			"(base.ExcludeFilter() ?? Enumerable.Empty<Connection>()).Concat( DrnCommsVoice.OutOfRange() );" ),
			"speaker: a staff-muted speaker sends to nobody; otherwise Sandbox's own exclusions plus everyone out of range" );
		check( InOrder( Body( partial, "protected override bool ShouldHearVoice( Connection connection )" ),
			"if ( connection is not null && DrnStaffAdmin.IsVoiceMuted( connection.Id ) ) return false;",
			"return base.ShouldHearVoice( connection ) && DrnCommsVoice.Hears( connection );" ),
			"listener: a staff-muted speaker is never heard, even if their client skips its check; player mutes and range still apply" );
		check( staff.Contains( "public static bool IsVoiceMuted( Guid connection ) => connection != Guid.Empty && voiceMuted.Contains( connection );" )
			&& InOrder( staff, "[Rpc.Broadcast( NetFlags.HostOnly )]\n\tprivate void VoiceMutes( string ids )", "voiceMuted.Clear();" ),
			"staff voice mutes: the list comes only from the host and replaces the old one" );
	}
}
