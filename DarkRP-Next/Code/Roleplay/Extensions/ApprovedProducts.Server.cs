#if SERVER
using Sandbox;
using System.Linq;

namespace DarkRPNext.Api;

public static partial class Rp
{
	public static partial class Server
	{
		/// <summary>Read fresh approved product metadata on the dedicated game thread. An empty catalog is valid.</summary>
		public static bool TryGetApprovedProducts( Scene scene, out ProductCatalog products )
		{
			products = null;
			if ( !TryReadProducts( scene, out var shop, out var snapshot ) ) return false;

			// Retain only opaque listing identities, never the scene or its shop.
			var identities = new object[snapshot.Products.Count];
			for ( var i = 0; i < identities.Length; ++i )
			{
				identities[i] = shop.ApprovalIdentity( snapshot.Products[i].Id );
				if ( identities[i] is null ) return false;
			}
			snapshot.CheckVendorApprovals = original => StillApproved( original, identities );
			products = snapshot;
			return true;
		}

		private static bool StillApproved( ProductCatalog original, object[] identities )
		{
			if ( !TryReadProducts( Game.ActiveScene, out var shop, out var current )
				|| !current.Products.SequenceEqual( original.Products ) ) return false;

			for ( var i = 0; i < identities.Length; ++i )
				if ( !ReferenceEquals( identities[i], shop.ApprovalIdentity( original.Products[i].Id ) ) ) return false;
			return true;
		}

		private static bool TryReadProducts( Scene scene, out ShopStartup shop, out ProductCatalog snapshot )
		{
			shop = null;
			snapshot = null;
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene )
				return false;

			shop = ShopStartup.Get( scene );
			return shop is not null && shop.TryGetApprovedProducts( out snapshot ) && snapshot is not null
				&& scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor
				&& !Game.IsOnMenu && Networking.IsHost && Application.IsDedicatedServer && ShopStartup.Get( scene ) == shop;
		}
	}
}
#endif
