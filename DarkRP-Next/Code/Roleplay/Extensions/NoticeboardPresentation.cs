namespace DarkRPNext
{
	using Sandbox;
	using Sandbox.UI;

	/// <summary>One-frame local previews for Bell Square and opt-in scripted packs.</summary>
	public static partial class NoticeboardPresentation
	{
		/// <summary>Draw a fixed mounted asset on the focused gameplay camera while the card is open (rp_notice_card).</summary>
		public static void Draw( Scene scene, string boardId ) => DrawBell<GameObjectSystem>( scene, boardId, null, true );

		/// <summary>Continue a Bell Square card only while its registered reader draws each frame.</summary>
		public static bool TryDrawHeld<TReader>( Scene scene, string boardId, TReader reader, bool continuing )
			where TReader : GameObjectSystem =>
			reader is not null && reader.Scene == scene && DrawBell( scene, boardId, reader, continuing );

		private static bool DrawBell<TReader>( Scene scene, string boardId, TReader reader, bool continuing )
			where TReader : GameObjectSystem
		{
			bool Current() => CanPreview( scene ) && IsOpen( Card ) && scene.Camera.IsValid()
				&& (reader is null || ReferenceEquals( scene.GetSystem<TReader>(), reader ));
			if ( boardId != "bellsquare.club" || scene is null || !Current()
				|| (!continuing && !OpenedThisFrame( Card )) ) return false;

			var local = Connection.Local;
			var host = Connection.Host;
			const string path = "bellsquare/club.drnboard";
			NoticeboardResource board;
			try
			{
				if ( !ResourceLibrary.TryGet<NoticeboardResource>( path, out board )
					|| board is null || board.BoardId != boardId || board.SchemaVersion != 1
					|| !NoticeboardCatalog.Plain( board.Prompt, 48 ) || !NoticeboardCatalog.Plain( board.Heading, 32 )
					|| !NoticeboardCatalog.Plain( board.Message, 96 )
					|| !ResourceLibrary.TryGet<NoticeboardResource>( path, out var current ) || !ReferenceEquals( board, current )
					|| !ReferenceEquals( local, Connection.Local ) || !ReferenceEquals( host, Connection.Host ) || !Current() ) return false;
			}
			catch ( System.Exception ) { return false; }

			Paint( scene, board.Heading, board.Message, "Run rp_notice_card again to close" );
			return true;
		}

		private static bool CanPreview( Scene scene ) =>
			!Application.IsDedicatedServer && Networking.IsClient
			&& Connection.Local is { IsActive: true } && Connection.Host is { IsActive: true }
			&& DrnFocus.Has && scene.IsValid() && scene == Game.ActiveScene
			&& !scene.IsEditor && InputFocus.Current == null && InputFocus.Next == null && !DarkRPNext.Client.DrnControls.AnyHeld();

		/// <summary>The player's palette, supplied by NoticeboardPresentation.Theme.cs.</summary>
		static partial void Theme( ref Color fill, ref Color title, ref Color ink );

		private static void Paint( Scene scene, string heading, string message, string hint )
		{
			using var painter = scene.Camera.BeginHud();
			var bounds = painter.Bounds;
			if ( bounds.Width < 320 || bounds.Height < 240 ) return;
			var width = System.MathF.Min( 500, bounds.Width - 32 );
			var left = (bounds.Width - width) / 2;
			var top = (bounds.Height - 184) / 2;
			var fill = new Color( 0.04f, 0.10f, 0.14f, 0.97f );
			var title = new Color( 1, 0.82f, 0.48f );
			var ink = Color.White;
			Theme( ref fill, ref title, ref ink );
			painter.Fill = fill;
			painter.Rect( new Rect( left, top, width, 184 ), 10 );
			painter.TextStyle = new TextStyle { FontSize = 20, FontWeight = 700, Color = title, Alignment = TextFlag.Center | TextFlag.WordWrap };
			painter.Text( heading, new Rect( left + 16, top + 8, width - 32, 52 ) );
			painter.TextStyle = new TextStyle { FontSize = 16, Color = ink, Alignment = TextFlag.Center | TextFlag.WordWrap };
			painter.Text( message, new Rect( left + 16, top + 60, width - 32, 84 ) );
			painter.TextStyle = new TextStyle { FontSize = 14, Alignment = TextFlag.Center, Color = ink.WithAlpha( 0.8f ) };
			painter.Text( hint, new Rect( left + 16, top + 146, width - 32, 26 ) );
		}
	}
}
