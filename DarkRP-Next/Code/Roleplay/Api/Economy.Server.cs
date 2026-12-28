using System;
using Sandbox;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		/// <summary>
		/// Money and products for compiled server modules, in one place. Each forwards to the owning module (Banking,
		/// Commerce); the same calls stay on <c>Rp.Server</c> and <c>Rp.Banking</c>. Host only. Read-only for balances:
		/// charges go through Business's journaled calls (Docs/Addons/CityServices.md).
		/// </summary>
		public static class Economy
		{
			/// <summary>A ready player's carried cash and bank balance.</summary>
			public static bool TryGetBalances( Connection actor, out long cash, out long bank ) => Banking.TryGetBalances( actor, out cash, out bank );

			/// <summary>The products the shop sells now, with the host's approvals applied.</summary>
			public static bool TryGetApprovedProducts( Scene scene, out ProductCatalog products ) => Server.TryGetApprovedProducts( scene, out products );

			/// <summary>Offer a compiled product to the catalogue; it sells once the host prices it. Dispose to withdraw.</summary>
			public static bool TryRegisterProduct( ProductDefinition product, out IDisposable registration, out string error )
				=> Server.TryRegisterProduct( product, out registration, out error );

			/// <summary>A rule that may refuse a purchase before it is charged (return true to deny).</summary>
			public static bool TryRegisterPurchaseRule( Scene scene, string ruleId, int order, Predicate<PurchaseAdmission> denies, out IDisposable registration )
				=> Server.TryRegisterPurchaseRule( scene, ruleId, order, denies, out registration );
		}
	}
}
