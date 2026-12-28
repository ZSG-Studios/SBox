#if SERVER
using System;
using Sandbox;

namespace DarkRPNext.Api
{
	/// <summary>Confirmed salary credit. Net equals gross less tax. Keep account and receipt private.</summary>
	public readonly record struct SalaryPaid( long Account, Guid Receipt, string JobId, int Gross, int Tax, int Net );

	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Observe confirmed salary payments in the active dedicated scene. Dispose on module unload.</summary>
			public static bool TryObserveSalaryPayments( Scene scene, string listenerId, int order,
				Action<SalaryPaid> observer, out IDisposable subscription )
				=> SalaryEvents.TryObserve( scene, listenerId, order, observer, out subscription );
		}
	}
}

namespace DarkRPNext
{
	using DarkRPNext.Api;

	internal sealed class SalaryEvents : GameObjectSystem<SalaryEvents>
	{
		private readonly PostCommitEvents<SalaryPaid>.Publisher publisher = new();
		private bool disposed;
		private bool publishing;

		public SalaryEvents( Scene scene ) : base( scene ) { }

		private static SalaryEvents For( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
				|| scene != Game.ActiveScene ) return null;

			var system = Get( scene );
			return system != null && !system.disposed && system.Scene == scene ? system : null;
		}

		internal static bool TryObserve( Scene scene, string listenerId, int order,
			Action<SalaryPaid> observer, out IDisposable subscription )
		{
			subscription = null;
			var system = For( scene );
			if ( system is null || observer is null ) return false;

			return system.publisher.Events.TrySubscribe( listenerId, order, fact =>
			{
				if ( For( scene ) == system ) observer( fact );
			}, out subscription );
		}

		/// <summary>Publish on the game thread only after confirming the committed salary receipt and net credit.</summary>
		internal static void Publish( Scene scene, SalaryPaid fact )
		{
			var system = For( scene );
			if ( system is null || system.publishing || fact.Account <= 0 || fact.Receipt == Guid.Empty
				|| !AddonMetadata.ValidId( fact.JobId ) || fact.Gross <= 0 || fact.Tax < 0
				|| fact.Net <= 0 || fact.Gross - fact.Tax != fact.Net ) return;

			system.publishing = true;
			try
			{
				foreach ( var listener in system.publisher.Publish( fact ) )
					Log.Warning( $"Salary observer {listener} failed after commit." );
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
