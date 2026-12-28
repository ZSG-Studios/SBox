namespace DarkRPNext.Api;

public static partial class Rp
{
	/// <summary>Read operator-approved social text without sending a chat message.</summary>
	public static class Emotes
	{
		/// <summary>Look up one exact ID. Both outputs are null when unavailable.</summary>
		public static bool TryGet( Scene scene, string id, bool french, out string label, out string action )
		{
			label = action = null;
			var manager = CurrentManager( scene );
			if ( manager is null || !manager.TryReadEmote( id, french, out var title, out var text ) )
				return false;

			label = title;
			action = text;
			return true;
		}

		/// <summary>Read a one-based menu position in operator order. All outputs are null on failure.</summary>
		public static bool TryGetAt( Scene scene, int index, bool french, out string id, out string label, out string action )
		{
			id = label = action = null;
			if ( index < 1 ) return false;

			var manager = CurrentManager( scene );
			if ( manager is null || !manager.TryReadEmoteAt( index, french, out var key, out var title, out var text ) )
				return false;

			id = key;
			label = title;
			action = text;
			return true;
		}

		private static GameManager CurrentManager( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene )
				return null;

			return GameManager.Get( scene );
		}
	}
}
