using System;
using System.Collections.Generic;
using DarkRPNext;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Offer the Bindery bookmark to the host catalog. Only operator prices enable sales.</summary>
internal static class BinderyBusiness
{
	internal static bool TryRegister( out IDisposable registration, out string error )
	{
		var products = new List<ProductDefinition>();
		BinderyProducts.Register( products );
		if ( products.Count != 1 || products[0].Id != "bindery.bookmark" )
		{
			registration = null;
			error = "Expected only bindery.bookmark.";
			return false;
		}

		return Rp.Server.TryRegisterProduct( products[0], out registration, out error );
	}
}

#if !PRESS_BINDERY_MANUAL
/// <summary>Keep the registration for the dedicated scene. The host refreshes after all addons load.</summary>
internal sealed class BinderyStartup : GameObjectSystem<BinderyStartup>, ISceneStartup
{
	private IDisposable registration;

	public BinderyStartup( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( registration is not null || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !Scene.IsValid() || Scene.IsDestroyed || Scene.IsEditor || Scene != Game.ActiveScene ) return;

		if ( !BinderyBusiness.TryRegister( out registration, out var error ) )
		{
			Log.Warning( $"Bindery registration failed. {error}" );
			return;
		}

		Log.Info( "Registered bindery.bookmark. Review host prices before running rp_shop_refresh." );
	}

	public override void Dispose()
	{
		registration?.Dispose();
		registration = null;
		base.Dispose();
	}
}
#endif
