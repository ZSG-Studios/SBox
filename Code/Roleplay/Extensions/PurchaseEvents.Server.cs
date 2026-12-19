using System;
using Sandbox;

namespace DarkRPNext.Api
{
	/// <summary>Confirmed one-unit purchase. HeldCount is the quantity after commit. Keep account and receipt private.</summary>
	public readonly record struct ProductPurchased( long Account, Guid Receipt, string ProductId, int Cost, int HeldCount );

	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Observe confirmed purchases in the active dedicated scene. Dispose on module unload.</summary>
			public static bool TryObservePurchases( Scene scene, string listenerId, int order,
				Action<ProductPurchased> observer, out IDisposable subscription )
				=> PurchaseEvents.TryObserve( scene, listenerId, order, observer, out subscription );
		}
	}
}

namespace DarkRPNext
{
	using DarkRPNext.Api;

	internal sealed class PurchaseEvents : GameObjectSystem<PurchaseEvents>
	{
		private readonly PostCommitEvents<ProductPurchased>.Publisher publisher = new();
		private bool disposed;
		private bool publishing;

		public PurchaseEvents( Scene scene ) : base( scene ) { }

		private static PurchaseEvents For( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
				|| scene != Game.ActiveScene ) return null;

			var system = Get( scene );
			return system != null && !system.disposed && system.Scene == scene ? system : null;
		}

		internal static bool TryObserve( Scene scene, string listenerId, int order,
			Action<ProductPurchased> observer, out IDisposable subscription )
		{
			subscription = null;
			var system = For( scene );
			if ( system is null || observer is null ) return false;

			return system.publisher.Events.TrySubscribe( listenerId, order, fact =>
			{
				if ( For( scene ) == system ) observer( fact );
			}, out subscription );
		}

		/// <summary>Publish on the game thread only after confirming the committed receipt and inventory.</summary>
		internal static void Publish( Scene scene, ProductPurchased fact )
		{
			var system = For( scene );
			if ( system is null || system.publishing || fact.Account <= 0 || fact.Receipt == Guid.Empty
				|| fact.Cost <= 0 || fact.HeldCount <= 0 || !AddonMetadata.ValidId( fact.ProductId ) ) return;

			system.publishing = true;
			try
			{
				foreach ( var listener in system.publisher.Publish( fact ) )
					Log.Warning( $"Purchase observer {listener} failed after commit." );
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
