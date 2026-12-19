namespace DarkRPNext.Api;

/// <summary>One enacted rule, detached from the addon and the host's mutable list.</summary>
public sealed record LawInfo( string Id, string Text );

public static partial class Rp
{
	/// <summary>Compiled server integrations can read active laws without enacting or repealing them.</summary>
	public static class Laws
	{
		/// <summary>Snapshot in enactment order. Unavailable scenes return an empty list.</summary>
		public static IReadOnlyList<LawInfo> GetAll( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene )
				return Array.Empty<LawInfo>();

			var manager = GameManager.Get( scene );
			if ( manager is null ) return Array.Empty<LawInfo>();
			return Array.AsReadOnly( manager.SnapshotLaws()
				.Select( item => new LawInfo( item.Id, item.SuggestedText ) ).ToArray() );
		}

		/// <summary>Look up the exact namespaced ID in the current scene.</summary>
		public static bool TryGet( Scene scene, string id, out LawInfo law )
		{
			law = GetAll( scene ).FirstOrDefault( item => item.Id == id );
			return law is not null;
		}
	}
}
