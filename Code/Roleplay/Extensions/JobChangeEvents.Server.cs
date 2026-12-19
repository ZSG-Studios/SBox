using System;
using Sandbox;

namespace DarkRPNext.Api
{
	/// <summary>One committed server session job transition. Keep the account on the server.</summary>
	public readonly record struct JobChanged( long Account, string PreviousJobId, string CurrentJobId );

	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Observe committed changes in the active dedicated scene. Dispose on module unload.</summary>
			public static bool TryObserveJobChanges( Scene scene, string listenerId, int order,
				Action<JobChanged> observer, out IDisposable subscription )
				=> JobChangeEvents.TryObserve( scene, listenerId, order, observer, out subscription );
		}
	}
}

namespace DarkRPNext
{
	using DarkRPNext.Api;

	internal sealed class JobChangeEvents : GameObjectSystem<JobChangeEvents>
	{
		private readonly PostCommitEvents<JobChanged>.Publisher publisher = new();
		private bool disposed;
		private bool publishing;

		public JobChangeEvents( Scene scene ) : base( scene ) { }

		private static JobChangeEvents For( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
				|| scene != Game.ActiveScene ) return null;

			var system = Get( scene );
			return system != null && !system.disposed && system.Scene == scene ? system : null;
		}

		internal static bool TryObserve( Scene scene, string listenerId, int order,
			Action<JobChanged> observer, out IDisposable subscription )
		{
			subscription = null;
			var system = For( scene );
			if ( system is null || observer is null ) return false;

			return system.publisher.Events.TrySubscribe( listenerId, order, change =>
			{
				if ( For( scene ) == system ) observer( change );
			}, out subscription );
		}

		/// <summary>Call once on the game thread after a committed job change. Nested notifications are dropped.</summary>
		internal static void Publish( Scene scene, JobChanged change )
		{
			var system = For( scene );
			if ( system is null || system.publishing || change.Account <= 0
				|| change.PreviousJobId == change.CurrentJobId
				|| !AddonMetadata.ValidId( change.PreviousJobId ) || !AddonMetadata.ValidId( change.CurrentJobId ) ) return;

			system.publishing = true;
			try
			{
				foreach ( var listener in system.publisher.Publish( change ) )
					Log.Warning( $"Job change observer {listener} failed after commit." );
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
