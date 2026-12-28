using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		/// <summary>
		/// Store sites added by compiled addons at runtime (Stores' <c>DrnStoresApi</c>). Host only. A site is validated
		/// exactly like a site in <c>darkrp/stores/&lt;map&gt;.json</c>, is never saved, loses to a store-file site with the
		/// same ID, counts after the file's sites toward the map cap, and spawns on the next store tick while stores are on.
		/// Staff can't save shelves on an addon site. See Docs/Addons/CityServices.md.
		/// </summary>
		public static class Stores
		{
			/// <summary>
			/// Add or replace the store site <paramref name="id"/> (an area.name ID) for <paramref name="addonId"/> (your
			/// pack ID). <paramref name="products"/> narrows what it sells; null or empty sells everything its kind sells.
			/// On success, dispose <paramref name="registration"/> to remove the site again. On failure
			/// <paramref name="error"/> is an English reason and nothing changed.
			/// </summary>
			public static bool TryRegisterSite( string addonId, string id, DrnStoreKind kind, string title, Vector3 position, float yaw,
				IReadOnlyList<string> products, out IDisposable registration, out string error )
			{
				registration = null;
				error = "Store sites are registered on the dedicated host only.";
				if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu ) return false;

				error = DrnStoresApi.RegisterSite( addonId, id, kind, title, position, yaw, products );
				if ( error is not null ) return false;
				registration = new SiteRegistration( id );
				return true;
			}

			/// <summary>Remove every site <paramref name="addonId"/> registered, when the addon unloads. Returns how many.</summary>
			public static int UnregisterAddon( string addonId ) =>
				Application.IsDedicatedServer && Networking.IsHost ? DrnStoresApi.UnregisterAddon( addonId ) : 0;

			private sealed class SiteRegistration( string id ) : IDisposable
			{
				private string site = id;

				public void Dispose()
				{
					if ( site is null ) return;
					DrnStoresApi.UnregisterSite( site );
					site = null;
				}
			}
		}
	}
}
