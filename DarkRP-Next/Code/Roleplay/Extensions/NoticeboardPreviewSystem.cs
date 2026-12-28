namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using Sandbox;

	public static partial class NoticeboardPresentation
	{
		/// <summary>Register one board for this scene update. Call during StartUpdate while previews are open (rp_notice_preview).</summary>
		public static void DrawPreview( Scene scene, string boardId )
		{
			if ( CanRead( scene ) && AddonMetadata.ValidId( boardId ) )
				scene.GetSystem<NoticeboardPreviewSystem>()?.Register( boardId );
		}

		/// <summary>Withdraw this frame's request if its exact reader leaves the scene before rendering.</summary>
		public static void DrawPreview<TReader>( Scene scene, string boardId, TReader reader )
			where TReader : GameObjectSystem => Submit( scene, boardId, reader, false );

		/// <summary>Start on a fresh rp_notice_preview and continue only an uninterrupted scene preview.</summary>
		public static void DrawHeldPreview<TReader>( Scene scene, string boardId, TReader reader )
			where TReader : GameObjectSystem => Submit( scene, boardId, reader, true );

		private static void Submit<TReader>( Scene scene, string boardId, TReader reader, bool requirePress )
			where TReader : GameObjectSystem
		{
			if ( reader is null || reader.Scene != scene || !CanRead( scene ) || !AddonMetadata.ValidId( boardId )
				|| !ReferenceEquals( scene.GetSystem<TReader>(), reader ) ) return;

			scene.GetSystem<NoticeboardPreviewSystem>()?.Register( boardId, reader, static s => s.GetSystem<TReader>(), requirePress );
		}

		internal static bool CanRead( Scene scene ) =>
			scene is not null && CanPreview( scene ) && IsOpen( Preview );

		internal static void PaintPreview( Scene scene, NoticeboardDefinition board, bool multiple ) =>
			Paint( scene, board.Heading, board.Message, multiple ? "rp_notice_next for the next · rp_notice_preview closes" : "Run rp_notice_preview again to close" );
	}

	/// <summary>One selection per scene, independent of the order of script callbacks.</summary>
	internal sealed partial class NoticeboardPreviewSystem : GameObjectSystem
	{
		private readonly HashSet<(string Id, GameObjectSystem Reader, Func<Scene, GameObjectSystem> Lookup)> submissions = new();
		private readonly Dictionary<string, NoticeboardResource> requests = new( StringComparer.Ordinal );
		private readonly List<NoticeboardDefinition> available = new();
		private string selected;

		public NoticeboardPreviewSystem( Scene scene ) : base( scene )
		{
			if ( Application.IsDedicatedServer || scene.IsEditor ) return;
			Listen( Stage.StartUpdate, int.MinValue, () => { NoticeboardPresentation.AdvanceFrame(); submissions.Clear(); }, "Reset noticeboard requests" );
			Listen( Stage.FinishUpdate, 0, Render, "Noticeboard preview" );
		}

		// The standalone presentation SDK has no game manager. The game supplies its session boundary.
		partial void CheckSession( ref bool ready );
		partial void ReleaseSession();

		private bool SessionReady()
		{
			var ready = true;
			CheckSession( ref ready );
			return ready;
		}

		internal void Register( string id, GameObjectSystem reader = null, Func<Scene, GameObjectSystem> lookup = null,
			bool requirePress = false )
		{
			if ( !SessionReady() || (requirePress && selected is null && !NoticeboardPresentation.OpenedThisFrame( NoticeboardPresentation.Preview )) ) return;
			submissions.Add( (id, reader, lookup) );
		}

		private void CollectCurrent()
		{
			requests.Clear();
			foreach ( var (id, reader, lookup) in submissions )
			{
				if ( lookup is null || (reader.Scene == Scene && ReferenceEquals( lookup( Scene ), reader )) )
					requests.TryAdd( id, null );
			}
		}

		private bool CanRender() => NoticeboardPresentation.CanRead( Scene ) && Scene.Camera.IsValid()
			&& ReferenceEquals( Scene.GetSystem<NoticeboardPreviewSystem>(), this )
			&& SessionReady() && submissions.Count > 0;

		private void Render()
		{
			var previous = selected;
			selected = null;
			try
			{
				if ( submissions.Count == 0 || !CanRender() ) return;

				CollectCurrent();
				if ( requests.Count == 0 ) return;
				try { NoticeboardCatalog.DiscoverPreviews( requests, available ); }
				catch ( Exception )
				{
					// A mount refresh can interrupt enumeration. Discard the entire frame.
					return;
				}

				// Resource enumeration may retire a reader. Keep an ID if any current submission still owns it.
				if ( available.Count == 0 || !CanRender() ) return;
				CollectCurrent();
				available.RemoveAll( board => !requests.ContainsKey( board.Id ) );
				if ( available.Count == 0 ) return;

				available.Sort( ( a, b ) => StringComparer.Ordinal.Compare( a.Id, b.Id ) );
				var index = available.FindIndex( x => x.Id == previous );
				if ( index < 0 ) index = 0;
				else if ( NoticeboardPresentation.NextThisFrame ) index = (index + 1) % available.Count;
				selected = available[index].Id;
				NoticeboardPresentation.PaintPreview( Scene, available[index], available.Count > 1 );
			}
			finally
			{
				submissions.Clear();
				requests.Clear();
				available.Clear();
				if ( selected is null ) ReleaseSession();
			}
		}
	}
}
