#if SERVER
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace DarkRPNext
{
	/// <summary>U6-18: console command hints are for players who typed a command, never for a screen action.</summary>
	internal static class DrnReplyHints
	{
		private static readonly Regex Command = new( @"\brp(_[a-z]| [a-z])", RegexOptions.CultureInvariant );
		private static readonly Regex Break = new( @"(?<=[.?!])[ \t]+", RegexOptions.CultureInvariant );

		/// <summary>The message without the sentences and lines that name an rp command; empty when nothing is left.</summary>
		internal static string Strip( string message )
		{
			if ( string.IsNullOrEmpty( message ) || !Command.IsMatch( message ) ) return message;
			var lines = message.Split( '\n' )
				.Select( line => string.Join( " ", Break.Split( line ).Where( part => !Command.IsMatch( part ) ) ).Trim() )
				.Where( line => line.Length > 0 );
			return string.Join( "\n", lines );
		}
	}
}

public sealed partial class GameManager
{
	// Screen requests are handled synchronously on the host, so a depth count covers every reply one of them causes.
	private int screenReplies;

	private ScreenRequest ScreenReplies() => new( this );

	private string ScreenSafe( string message ) => screenReplies > 0 ? DarkRPNext.DrnReplyHints.Strip( message ) : message;

	// For a reply rendered later in the same request. Nothing left means nothing is sent.
	private Func<string> ScreenSafe( Func<string> render ) => () =>
	{
		var message = render();
		var safe = ScreenSafe( message );
		return safe is { Length: 0 } && message is { Length: > 0 } ? null : safe;
	};

	private readonly struct ScreenRequest : IDisposable
	{
		private readonly GameManager manager;

		public ScreenRequest( GameManager manager )
		{
			this.manager = manager;
			manager.screenReplies++;
		}

		public void Dispose() => manager.screenReplies--;
	}
}
#endif
