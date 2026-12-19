#if SERVER
using System;
using Sandbox;

namespace DarkRPNext.Api
{
	public enum CustodyOutcome
	{
		Detained = 1,
		Released = 2,
		Expired = 3
	}

	/// <summary>Committed change for the affected account. Duration is the new term in seconds, zero when ended.</summary>
	public readonly record struct CustodyChanged( long Account, CustodyOutcome Outcome, int DurationSeconds );

	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Observe committed custody changes on the dedicated game thread. Dispose on unload.</summary>
			public static bool TryObserveCustodyChanges( Scene scene, string listenerId, int order,
				Action<CustodyChanged> observer, out IDisposable subscription )
				=> CustodyEvents.TryObserve( scene, listenerId, order, observer, out subscription );
		}
	}
}

namespace DarkRPNext
{
	using DarkRPNext.Api;

	internal sealed class CustodyEvents : GameObjectSystem<CustodyEvents>
	{
		private readonly PostCommitEvents<CustodyChanged>.Publisher publisher = new();
		private bool disposed;
		private bool publishing;

		public CustodyEvents( Scene scene ) : base( scene ) { }

		private static CustodyEvents For( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| !scene.IsValid() || scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene ) return null;

			var system = Get( scene );
			return system != null && !system.disposed && system.Scene == scene ? system : null;
		}

		internal static bool TryObserve( Scene scene, string listenerId, int order,
			Action<CustodyChanged> observer, out IDisposable subscription )
		{
			subscription = null;
			var system = For( scene );
			if ( system is null || observer is null ) return false;

			return system.publisher.Events.TrySubscribe( listenerId, order, fact =>
			{
				if ( For( scene ) == system ) observer( fact );
			}, out subscription );
		}

		/// <summary>Only the transition owner may emit a new committed change, once on the game thread.</summary>
		internal static void Publish( Scene scene, CustodyChanged fact )
		{
			var system = For( scene );
			if ( system is null || system.publishing || fact.Account <= 0 ) return;

			var valid = fact.Outcome switch
			{
				CustodyOutcome.Detained => fact.DurationSeconds is >= 1 and <= 900,
				CustodyOutcome.Released or CustodyOutcome.Expired => fact.DurationSeconds == 0,
				_ => false
			};
			if ( !valid ) return;

			system.publishing = true;
			try
			{
				foreach ( var listener in system.publisher.Publish( fact ) )
					Log.Warning( $"Custody observer {listener} failed after commit." );
			}
			finally
			{
				system.publishing = false;
			}
		}

		public override void Dispose()
		{
			disposed = true;
			publisher.Clear();
			base.Dispose();
		}
	}
}
#endif
