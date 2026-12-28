using System;
using Sandbox;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		/// <summary>
		/// Past-tense city events for compiled server modules, in one place. Each forwards to the owning module's observer
		/// (the same calls are still on <c>Rp.Server</c>). Host only. Observers run after the change committed, in
		/// <c>order</c> then <c>listenerId</c>; a failing observer is logged and skipped. Dispose the subscription to stop.
		/// </summary>
		public static class Events
		{
			/// <summary>A player's job changed.</summary>
			public static bool TryObserveJobChanged( Scene scene, string listenerId, int order, Action<JobChanged> observer, out IDisposable subscription )
				=> Server.TryObserveJobChanges( scene, listenerId, order, observer, out subscription );

			/// <summary>A salary was paid (gross, tax, net, receipt).</summary>
			public static bool TryObserveSalaryPaid( Scene scene, string listenerId, int order, Action<SalaryPaid> observer, out IDisposable subscription )
				=> Server.TryObserveSalaryPayments( scene, listenerId, order, observer, out subscription );

			/// <summary>A shop product was bought.</summary>
			public static bool TryObserveProductPurchased( Scene scene, string listenerId, int order, Action<ProductPurchased> observer, out IDisposable subscription )
				=> Server.TryObservePurchases( scene, listenerId, order, observer, out subscription );

			/// <summary>A player entered or left custody.</summary>
			public static bool TryObserveCustodyChanged( Scene scene, string listenerId, int order, Action<CustodyChanged> observer, out IDisposable subscription )
				=> Server.TryObserveCustodyChanges( scene, listenerId, order, observer, out subscription );

			/// <summary>A courier delivery was completed.</summary>
			public static bool TryObserveDeliveryCompleted( Scene scene, string listenerId, int order, Action<DeliveryCompleted> observer, out IDisposable subscription )
				=> Server.TryObserveDeliveries( scene, listenerId, order, observer, out subscription );

			/// <summary>The Mayor changed: previous and current SteamID64 (0 = none).</summary>
			public static IDisposable ObserveMayorChanged( Action<long, long> changed ) => CityOffice.ObserveMayor( changed );
		}
	}
}
