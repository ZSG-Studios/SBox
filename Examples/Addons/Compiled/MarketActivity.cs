namespace CityExamples
{
	using System;
	using DarkRPNext;

	/// <summary>Public business status captured after a successful change.</summary>
	public readonly record struct ShopStatusChanged( string ShopId, bool IsOpen );

	/// <summary>Local display state for one market stall. Unknown until a matching event arrives.</summary>
	public sealed class MarketActivity
	{
		public bool? IsBakeryOpen { get; private set; }

		public bool TryAttach( PostCommitEvents<ShopStatusChanged> events, out IDisposable subscription )
			=> events.TrySubscribe( "quayside.bakery_sign", 10, OnStatusChanged, out subscription );

		private void OnStatusChanged( ShopStatusChanged change )
		{
			if ( change.ShopId == "quayside.bakery" )
				IsBakeryOpen = change.IsOpen;
		}
	}
}
