using System;
using System.Globalization;
using DarkRPNext.Api;

namespace CityExamples;

/// <summary>Counts notifications for one binding on the dedicated game thread.</summary>
public sealed class CourierCounter : IDisposable
{
	private IDisposable subscription;
	private bool disposed;

	public long Count { get; private set; }

	/// <summary>Read on demand without binding a counter or starting a challenge.</summary>
	public static string ReadChallengeRules( Scene scene ) => ReadChallengeRules( scene, false );

	public static string ReadChallengeRules( Scene scene, bool french )
	{
		if ( !Rp.CourierChallenges.TryGetRules( scene, out var target, out var duration, out var interval ) )
			return null;

		// Largest hundredth of a second per delivery that finishes strictly before the deadline.
		var hundredths = (duration * 100 - 1) / target;
		var pace = (hundredths / 100m).ToString( "0.00", CultureInfo.InvariantCulture );
		if ( french )
		{
			var goal = target == 1 ? "1 livraison" : $"{target} livraisons";
			return $"{goal} en moins de {duration} s. Visez {pace.Replace( '.', ',' )} s ou moins par livraison en moyenne. "
				+ $"Le délai minimum entre deux débuts de défi est de {interval} s.";
		}

		var deliveries = target == 1 ? "1 delivery" : $"{target} deliveries";
		return $"Finish {deliveries} in under {duration} s. Aim for {pace} s or less per delivery on average. "
			+ $"Minimum time between challenge starts is {interval} s.";
	}

	public bool TryBind( Scene scene )
	{
		if ( disposed ) return false;
		subscription?.Dispose();
		subscription = null;
		Count = 0;

		return scene is not null && scene == Game.ActiveScene &&
			Rp.Server.TryObserveDeliveries( scene, "couriercounter.total", 100,
				_ => Count++, out subscription );
	}

	public void Dispose()
	{
		disposed = true;
		subscription?.Dispose();
		subscription = null;
	}
}
