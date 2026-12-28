namespace DarkRPNext.Api;

/// <summary>Confirmed courier credit. Delivery notifications are local to this server scene.</summary>
public readonly record struct DeliveryCompleted( long Account, Guid Receipt, int Amount );

public static partial class Rp
{
	/// <summary>Compiled server extensions only. Dispose subscriptions on scene exit or reload.</summary>
	public static partial class Server
	{
		/// <summary>Observe completed deliveries without access to the reward writer.</summary>
		public static bool TryObserveDeliveries( Scene scene, string listenerId, int order,
			Action<DeliveryCompleted> observer, out IDisposable subscription )
		{
			subscription = null;
			if ( !scene.IsValid() || !Application.IsDedicatedServer ) return false;
			var manager = GameManager.Get( scene );
			return manager is not null && manager.DeliveryEvents.TrySubscribe( listenerId, order, observer, out subscription );
		}
	}
}
