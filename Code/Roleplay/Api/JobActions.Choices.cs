#if !SERVER
using System;
using System.Collections.Generic;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class JobActions
{
	public readonly record struct JobChoice( string Id, string Label );
	private static ChoicePage currentChoices;

	/// <summary>Request one private page. A new request replaces the previous page.
	/// Dispose on menu or locale change even if no reply arrives. True means local dispatch only.</summary>
	public static bool TryRequestChoices( int page, bool french, Action<ChoicePage> receive, out ChoicePage request ) =>
		RequestChoices( page, french, false, receive, out request );

	/// <summary>Request a private page filtered by free seats. Shares the latest request
	/// with TryRequestChoices. A listed opening neither reserves a seat nor guarantees admission.</summary>
	public static bool TryRequestOpenChoices( int page, bool french, Action<ChoicePage> receive, out ChoicePage request ) =>
		RequestChoices( page, french, true, receive, out request );

	private static bool RequestChoices( int page, bool french, bool openingsOnly, Action<ChoicePage> receive,
		out ChoicePage request )
	{
		request = null;
		if ( page is < 1 or > 9999 || receive is null || !Networking.IsActive || Game.IsOnMenu
			|| Connection.Local is not { } local ) return false;
		var audience = new CityOverlay.Audience( GameManager.Current, local, local.Id );
		if ( !audience.IsCurrent ) return false;

		currentChoices?.Dispose();
		var next = new ChoicePage( page, openingsOnly, audience, receive );
		request = currentChoices = next;
		try
		{
			next.Send( french );
			return true;
		}
		catch
		{
			next.Dispose();
			request = null;
			return false;
		}
	}

	/// <summary>Decode a private ordered page. Empty or malformed input returns zero rows.</summary>
	public static IReadOnlyList<JobChoice> ParseChoices( string payload )
	{
		var empty = Array.Empty<JobChoice>();
		if ( payload is not { Length: >= 1 and <= 344 } ) return empty;
		var rows = new List<JobChoice>( 3 );
		foreach ( var line in payload.Split( '\n' ) )
		{
			var fields = line.Split( '\t' );
			if ( rows.Count == 3 || fields.Length != 2 || !ValidOptionalId( fields[0] )
				|| (rows.Count > 0 && string.CompareOrdinal( rows[^1].Id, fields[0] ) >= 0) ) return empty;
			var label = fields[1];
			if ( label.Length is < 1 or > 48 || label != label.Trim() ) return empty;
			// Brief labels can contain repeated spaces. Validate the words and retain the literal label.
			foreach ( var word in label.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) )
				if ( !AddonMetadata.Plain( word, 48 ) ) return empty;
			rows.Add( new JobChoice( fields[0], label ) );
		}
		return rows.AsReadOnly();
	}

	public sealed class ChoicePage : IDisposable
	{
		private readonly Guid token = Guid.NewGuid();
		private readonly Scene scene = Game.ActiveScene;
		private readonly CityOverlay.Audience audience;
		private Action<ChoicePage> callback;
		public int Page { get; }
		public bool OpeningsOnly { get; }
		public IReadOnlyList<JobChoice> Rows { get; private set; } = Array.Empty<JobChoice>();

		internal ChoicePage( int page, bool openingsOnly, CityOverlay.Audience owner, Action<ChoicePage> receive )
		{
			Page = page;
			OpeningsOnly = openingsOnly;
			audience = owner;
			callback = receive;
		}

		internal void Send( bool french )
		{
			GameManager.JobChoicesReply += Reply;
			if ( OpeningsOnly ) GameManager.ReadOpenJobChoices( Page, token, french );
			else GameManager.ReadJobChoices( Page, token, french );
		}

		private bool Active => ReferenceEquals( currentChoices, this ) && ReferenceEquals( Game.ActiveScene, scene )
			&& Networking.IsActive && !Game.IsOnMenu && audience.IsCurrent;

		/// <summary>Match an exact ID on this visit only. No application or reservation.</summary>
		public bool TrySelect( string id, out JobChoice choice )
		{
			choice = default;
			if ( !Active ) return false;
			foreach ( var row in Rows )
			{
				if ( row.Id != id ) continue;
				choice = row;
				return true;
			}
			return false;
		}

		private void Reply( Guid request, int page, string payload )
		{
			if ( callback is null || request != token || page != Page ) return;
			if ( !Active ) { Dispose(); return; }
			var deliver = callback;
			Unsubscribe();
			Rows = ParseChoices( payload );
			try { deliver( this ); }
			catch ( Exception ) { Dispose(); } // Keep other reply listeners independent.
		}

		private void Unsubscribe()
		{
			if ( callback is null ) return;
			callback = null;
			GameManager.JobChoicesReply -= Reply;
		}

		public void Dispose()
		{
			Unsubscribe();
			Rows = Array.Empty<JobChoice>();
			if ( ReferenceEquals( currentChoices, this ) ) currentChoices = null;
		}
	}
}
#endif
