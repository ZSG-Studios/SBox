using Sandbox;
using Sandbox.UI;
using DarkRPNext;

namespace CityExamples;

/// <summary>Compile this optional adapter into the parent game. Players open it with rp_notice_toggle alder (bindable).</summary>
public static class AlderYardPresentation
{
	public static void Draw( Scene scene, string boardId ) => TryDraw<GameObjectSystem>( scene, boardId, null, true );

	private static bool CanRead( Scene scene ) =>
		!Application.IsDedicatedServer && Networking.IsClient
		&& Connection.Local is { IsActive: true } && Connection.Host is { IsActive: true }
		&& Application.IsFocused && scene.IsValid() && scene == Game.ActiveScene && !scene.IsEditor
		&& InputFocus.Current == null && InputFocus.Next == null && NoticeboardPresentation.IsOpen( "alder" )
		&& !DarkRPNext.Client.DrnControls.AnyHeld()
		&& scene.Camera.IsValid();

	/// <summary>Continue only a card drawn on the previous update of this reader.</summary>
	public static bool TryDrawHeld<TReader>( Scene scene, string boardId, TReader reader, bool continuing )
		where TReader : GameObjectSystem =>
		reader is not null && reader.Scene == scene && TryDraw( scene, boardId, reader, continuing );

	private static bool TryDraw<TReader>( Scene scene, string boardId, TReader reader, bool continuing )
		where TReader : GameObjectSystem
	{
		bool Current() => reader is null || ReferenceEquals( scene.GetSystem<TReader>(), reader );
		if ( boardId != "alderyard.prints" || scene is null || !CanRead( scene )
			|| (!continuing && !NoticeboardPresentation.OpenedThisFrame( "alder" )) || !Current() ) return false;

		var local = Connection.Local;
		var host = Connection.Host;
		NoticeboardResource board;
		string heading, message;
		try
		{
			if ( !ResourceLibrary.TryGet<NoticeboardResource>( "alderyard/prints.drnboard", out board )
				|| board is null || board.BoardId != boardId || board.SchemaVersion != 1
				|| !Plain( board.Prompt, 48 ) || !Plain( board.Heading, 32 ) || !Plain( board.Message, 96 ) ) return false;

			var mounted = ResourceLibrary.GetAll<NoticeboardResource>();
			if ( mounted is null ) return false;
			var matches = 0;
			foreach ( var entry in mounted )
			{
				if ( entry?.BoardId != board.BoardId ) continue;
				if ( !ReferenceEquals( board, entry ) || ++matches > 1 ) return false;
			}
			if ( matches != 1 ) return false;

			(heading, message) = ReadCard( board );
			if ( !ResourceLibrary.TryGet<NoticeboardResource>( "alderyard/prints.drnboard", out var current )
				|| !ReferenceEquals( current, board ) ) return false;
		}
		catch ( System.Exception ) { return false; }

		if ( !CanRead( scene ) || !ReferenceEquals( local, Connection.Local ) || !ReferenceEquals( host, Connection.Host )
			|| !Current() ) return false;

		using var hud = scene.Camera.BeginHud();
		var bounds = hud.Bounds;
		if ( bounds.Width < 320 || bounds.Height < 240 ) return false;
		var width = System.MathF.Min( 500, bounds.Width - 32 );
		var left = (bounds.Width - width) / 2;
		var top = (bounds.Height - 160) / 2;
		hud.Fill = new Color( 0.06f, 0.14f, 0.16f, 0.97f );
		hud.Rect( new Rect( left, top, width, 160 ), 10 );
		hud.TextStyle = new TextStyle { FontSize = 20, FontWeight = 700, Color = new Color( 1, 0.83f, 0.52f ), Alignment = TextFlag.Center | TextFlag.WordWrap };
		hud.Text( heading, new Rect( left + 16, top + 8, width - 32, 50 ) );
		hud.TextStyle = new TextStyle { FontSize = 16, Alignment = TextFlag.Center | TextFlag.WordWrap, Color = Color.White };
		hud.Text( message, new Rect( left + 16, top + 58, width - 32, 94 ) );
		return true;
	}

	private static (string Heading, string Message) ReadCard( NoticeboardResource board )
	{
		const string path = "alderyard/prints.lang";
		try
		{
			var code = Language.SelectedCode;
			if ( !string.IsNullOrEmpty( code ) && code[0] != '@'
				&& ResourceLibrary.TryGet<LanguageResource>( path, out var language )
				&& language?.Prefix == "alderyard.prints" && language.Tokens != null )
			{
				var title = Language.GetPhrase( "alderyard.prints.heading" );
				var body = Language.GetPhrase( "alderyard.prints.message" );
				if ( ResourceLibrary.TryGet<LanguageResource>( path, out var current )
					&& ReferenceEquals( language, current ) && Language.SelectedCode == code
					&& Matches( language, code, "heading", title, 32 )
					&& Matches( language, code, "message", body, 96 ) )
					return (title, body);
			}
		}
		catch ( System.Exception )
		{
			// An interrupted language refresh invalidates both lines together.
		}
		return (board.Heading, board.Message);
	}

	private static bool Matches( LanguageResource language, string code, string token, string text, int limit ) =>
		text != "alderyard.prints." + token && Plain( text, limit )
		&& language.Tokens.TryGetValue( token, out var translations ) && translations != null
		&& translations.TryGetValue( code, out var local ) && local == text;

	private static bool Plain( string text, int limit )
	{
		if ( string.IsNullOrWhiteSpace( text ) || text.Length > limit || text != text.Trim() ) return false;
		foreach ( var c in text )
		{
			if ( c is '<' or '>' or '{' or '}' || char.IsControl( c ) || char.IsSurrogate( c )
				|| (char.IsWhiteSpace( c ) && c != ' ') || char.GetUnicodeCategory( c ) == System.Globalization.UnicodeCategory.Format )
				return false;
		}
		return true;
	}
}
