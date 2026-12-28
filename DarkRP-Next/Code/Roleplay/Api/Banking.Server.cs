using DarkRPNext;
using Sandbox;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		/// <summary>
		/// Player balances for compiled server addons. Read-only: charging goes through Business's journaled calls
		/// (see Docs/Addons/CityServices.md). Banking owns the read (GameManager.TryReadBankBalances).
		/// </summary>
		public static class Banking
		{
			/// <summary>
			/// Read the ready session's carried cash and bank balance on the dedicated host game thread. With separate
			/// balances off (Modules.Bank), cash is 0 and bank is the single balance. Failure clears both outputs.
			/// Never writes or reserves money.
			/// </summary>
			public static bool TryGetBalances( Connection actor, out long cash, out long bank )
			{
				cash = bank = 0;
				if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
					|| !Game.ActiveScene.IsValid() || Game.ActiveScene.IsDestroyed || actor is null
					|| Connection.Find( actor.Id ) != actor || !Connection.All.Contains( actor ) ) return false;

				var manager = GameManager.Current;
				if ( manager == null || manager.Scene != Game.ActiveScene
					|| !manager.TryReadBankBalances( actor, out var carried, out var banked ) ) return false;

				cash = carried;
				bank = banked;
				return true;
			}
		}
	}
}
