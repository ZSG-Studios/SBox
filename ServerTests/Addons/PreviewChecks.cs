internal sealed class GameManager( Scene scene )
{
	internal static GameManager Current;
	internal Scene Scene { get; } = scene;
}
namespace Sandbox
{
	public sealed class Connection
	{
		public Guid Id { get; init; } = Guid.NewGuid();
		public bool IsActive = true;
		public static Connection Host = new();
		public static Connection Local = new();
		public static Connection[] All = [Host, Local];
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	}
}

namespace PreviewFixture
{
	using DarkRPNext;
	using Sandbox.UI;
	using System.Text.Json;

	public static class Checks
	{
		public static void Run( string pineJson, string ashJson )
		{
			var pine = JsonSerializer.Deserialize<NoticeboardResource>( pineJson );
			var ash = JsonSerializer.Deserialize<NoticeboardResource>( ashJson );
			var both = new[] { pine, ash };
			ResourceLibrary.Mounted = both;
			var scene = Game.ActiveScene = new Scene();
			void ReplaceManager() => GameManager.Current = new( scene );
			void ReplaceLocal()
			{
				Connection.Local = new() { Id = Connection.Local?.Id ?? Guid.NewGuid() };
				Connection.All = [Connection.Local];
			}
			ReplaceManager();
			ReplaceLocal();
			Application.IsDedicatedServer = true;
			using var server = new NoticeboardPreviewSystem( scene );
			Application.IsDedicatedServer = false;
			using var editor = new NoticeboardPreviewSystem( new Scene { IsEditor = true } );
			if ( server.Tick != null || server.Finish != null || editor.Tick != null || editor.Finish != null )
				throw new Exception( "Unexpected preview hooks" );
			server.Dispose();
			Networking.IsActive = false;
			using var render = new NoticeboardPreviewSystem( scene );
			using var p = new PineStepsReader( scene );
			using var a = new AshPierReader( scene );
			var lines = scene.Camera.Lines;
			bool preview = true, card = false;
			void Frame( string label, NoticeboardResource expected, bool multiple = true, bool reverse = false,
				bool cycle = false, Action beforeFinish = null, int emptyScans = 0, bool fresh = true )
			{
				var scans = ResourceLibrary.Scans;
				lines.Clear();
				if ( card ) NoticeInput.Open( "card" );
				else if ( fresh && preview ) NoticeInput.Open( "preview" );
				if ( cycle ) NoticeInput.Run( "rp_notice_next" );
				render.Tick();
				if ( reverse ) a.Tick?.Invoke();
				p.Tick?.Invoke();
				if ( !reverse ) a.Tick?.Invoke();
				beforeFinish?.Invoke();
				render.Finish();
				var hint = multiple ? "rp_notice_next for the next · rp_notice_preview closes" : "Run rp_notice_preview again to close";
				if ( ResourceLibrary.Scans - scans != (expected != null ? 2 : emptyScans) ||
					(expected == null ? lines.Count != 0 : !lines.SequenceEqual( new[] { expected.Heading, expected.Message, hint } )) )
					throw new Exception( "Preview " + label );
			}

			NoticeboardPresentation.CloseAll();
			Frame( "offline listeners dormant", null );
			Networking.IsActive = true;
			Connection.Host.IsActive = false;
			Frame( "waiting for host", null );
			Connection.Host.IsActive = true;
			Connection.Local.IsActive = false;
			Frame( "waiting for local", null );
			Connection.Local.IsActive = true;
			Frame( "host departure", null, beforeFinish: () => Connection.Host.IsActive = false );
			Connection.Host.IsActive = true;
			Frame( "held through reconnect", null, fresh: false );
			Frame( "sorted first", ash );
			Frame( "continue without new press", ash, fresh: false );
			NoticeInput.Replies = true;
			Frame( "private replies suppress preview", null, fresh: false );
			NoticeInput.Replies = false;
			Frame( "held after private replies", null, fresh: false );
			Frame( "fresh after private replies", ash );
			Frame( "select Pine before enumeration failure", pine, cycle: true );
			ResourceLibrary.Mounted = ResourceLibrary.Interrupted( ash );
			Frame( "interrupted after Ash drops entire frame", null, emptyScans: 1, fresh: false );
			ResourceLibrary.Mounted = both;
			Frame( "restored mount while held stays blank", null, fresh: false );
			Frame( "fresh preview resets selection to Ash", ash );
			IEnumerable<NoticeboardResource> DuringScan( Action replace )
			{
				yield return ash;
				replace();
				yield return pine;
			}
			foreach ( var replace in new Action[] { ReplaceManager, ReplaceLocal } )
			{
				Frame( "choose Pine before audience change", pine, cycle: true );
				Frame( "old submissions rejected " + replace.Method.Name, null, beforeFinish: replace );
				Frame( "new audience resets selection", ash );
				ResourceLibrary.Mounted = DuringScan( replace );
				Frame( "replacement during discovery", null, emptyScans: 2 );
				ResourceLibrary.Mounted = both;
				Frame( "fresh submission in changed frame", pine, false, beforeFinish: () => { replace(); p.Tick(); } );
				Frame( "fresh selection retained", pine );
				Frame( "restore initial selection", ash, cycle: true );
			}
			Frame( "departure before finish", null, beforeFinish: () => Connection.All = [] );
			ReplaceLocal();
			Frame( "fresh after departure", ash );
			Frame( "reverse and repeat", ash, reverse: true, beforeFinish: p.Tick );
			Frame( "cycle", pine, cycle: true );
			Frame( "retain", pine, reverse: true );
			Frame( "wrap", ash, cycle: true );
			ResourceLibrary.Mounted = new[] { pine };
			Frame( "selected asset removed", pine, false );
			ResourceLibrary.Mounted = both;
			Frame( "remount", pine );
			ResourceLibrary.Mounted = new[] { pine, ash, pine };
			Frame( "duplicate excluded", ash, false );
			ResourceLibrary.Mounted = Array.Empty<NoticeboardResource>();
			Frame( "unmount all", null, emptyScans: 2 );
			ResourceLibrary.Mounted = both;
			Frame( "reset", ash );
			Frame( "select before release", pine, cycle: true );
			preview = false;
			NoticeInput.Run( "rp_notice_preview" );
			Frame( "release", null );
			preview = true;
			Frame( "fresh hold", ash );
			card = true;
			Frame( "card takes precedence", null );
			card = false;
			Frame( "focus pending", null, beforeFinish: () => InputFocus.Next = new object() );
			InputFocus.Next = null;
			Frame( "scene switch", null, beforeFinish: () => Game.ActiveScene = new Scene() );
			Game.ActiveScene = scene;
			Frame( "interrupted frame", null, beforeFinish: render.Tick );
			Frame( "only surviving submission after disposal", pine, false, beforeFinish: a.Dispose );
			Frame( "reader removed", pine, false );
			p.Dispose();
			Frame( "all removed", null );
			NoticeboardPresentation.CloseAll();
		}
	}
}
